#include <forge/platform/host/file_transaction_journal.hpp>
#include <forge/core/recovery.hpp>
#include <forge/core/journal_codec.hpp>
#include <forge/core/recovery_executor.hpp>

#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <iostream>
#include <memory>
#include <span>
#include <string>
#include <utility>
#include <vector>

namespace {

/// Collects file-backed journal assertions and reports concise diagnostics.
class TestContext {
public:
    /// Records a failed assertion without aborting later test cases.
    void expect(bool condition, const char* message) {
        if (!condition) {
            ++failures_;
            std::cerr << "FAILED: " << message << '\n';
        }
    }

    /// Returns the number of failed assertions.
    [[nodiscard]] int failures() const noexcept {
        return failures_;
    }

private:
    int failures_{0};
};

/// Provides deterministic in-memory storage while preserving the Platform filesystem contract.
class MemoryFileSystem final : public forge::platform::IFileSystem {
public:
    /// Reads the single seeded file while enforcing the requested maximum byte count.
    [[nodiscard]] forge::platform::PlatformResult<std::vector<std::uint8_t>> read_file(
        const forge::platform::ProjectPath&,
        const std::uint64_t max_bytes) const override {
        if (!present_) {
            return forge::platform::PlatformResult<std::vector<std::uint8_t>>::failure(
                {forge::platform::PlatformErrorCode::NotFound, 0, {}, "File not found."});
        }
        if (bytes_.size() > max_bytes) {
            return forge::platform::PlatformResult<std::vector<std::uint8_t>>::failure(
                {forge::platform::PlatformErrorCode::ResourceExhausted, 0, {}, "Read limit exceeded."});
        }
        return forge::platform::PlatformResult<std::vector<std::uint8_t>>::success(bytes_);
    }

    /// Replaces the in-memory file only when the replacement fits its configured size bound.
    [[nodiscard]] forge::platform::PlatformResult<void> write_file_atomic(
        const forge::platform::ProjectPath&,
        const std::span<const std::uint8_t> bytes,
        const std::uint64_t max_file_bytes = UINT64_MAX) override {
        if (bytes.size() > max_file_bytes) {
            return forge::platform::PlatformResult<void>::failure(
                {forge::platform::PlatformErrorCode::ResourceExhausted, 0, {}, "Write limit exceeded."});
        }
        bytes_.assign(bytes.begin(), bytes.end());
        present_ = true;
        return forge::platform::PlatformResult<void>::success();
    }

    /// Appends bytes durably or injects a partial-write failure for recovery testing.
    [[nodiscard]] forge::platform::PlatformResult<void> append_file_durable(
        const forge::platform::ProjectPath&,
        const std::span<const std::uint8_t> bytes,
        const std::uint64_t max_file_bytes = UINT64_MAX) override {
        if (bytes_.size() > max_file_bytes || bytes.size() > max_file_bytes - bytes_.size()) {
            return forge::platform::PlatformResult<void>::failure(
                {forge::platform::PlatformErrorCode::ResourceExhausted, 0, {}, "Append limit exceeded."});
        }
        if (fail_after_partial_write_) {
            const std::size_t partial_size = std::min<std::size_t>(bytes.size(), 20);
            bytes_.insert(bytes_.end(), bytes.begin(), bytes.begin() + static_cast<std::ptrdiff_t>(partial_size));
            present_ = true;
            auto error = forge::platform::PlatformError{
                forge::platform::PlatformErrorCode::IoError, 5, {}, "Injected partial durable append failure."};
            error.state_may_have_changed = true;
            return forge::platform::PlatformResult<void>::failure(std::move(error));
        }
        bytes_.insert(bytes_.end(), bytes.begin(), bytes.end());
        present_ = true;
        return forge::platform::PlatformResult<void>::success();
    }

    /// Reports whether the in-memory journal file exists.
    [[nodiscard]] forge::platform::PlatformResult<bool> exists(
        const forge::platform::ProjectPath&) const override {
        return forge::platform::PlatformResult<bool>::success(present_);
    }

    /// Accepts directory creation because directory behavior is outside this journal adapter probe.
    [[nodiscard]] forge::platform::PlatformResult<void> create_directory(
        const forge::platform::ProjectPath&) override {
        return forge::platform::PlatformResult<void>::success();
    }

    /// Removes the seeded file and reports a stable not-found error when it is absent.
    [[nodiscard]] forge::platform::PlatformResult<void> remove_file(
        const forge::platform::ProjectPath&) override {
        if (!present_) {
            return forge::platform::PlatformResult<void>::failure(
                {forge::platform::PlatformErrorCode::NotFound, 0, {}, "File not found."});
        }
        bytes_.clear();
        present_ = false;
        return forge::platform::PlatformResult<void>::success();
    }

    /// Returns an empty bounded listing because the adapter uses direct file operations only.
    [[nodiscard]] forge::platform::PlatformResult<std::vector<forge::platform::FileEntry>>
    enumerate_directory(const forge::platform::ProjectPath&, std::size_t) const override {
        return forge::platform::PlatformResult<std::vector<forge::platform::FileEntry>>::success({});
    }

    /// Seeds arbitrary bytes to simulate an existing journal after process restart.
    void seed(std::vector<std::uint8_t> bytes) {
        bytes_ = std::move(bytes);
        present_ = true;
    }

    /// Makes the next durable append write a torn prefix and then report an uncertain failure.
    void fail_after_partial_write() noexcept {
        fail_after_partial_write_ = true;
    }

private:
    std::vector<std::uint8_t> bytes_;
    bool present_{false};
    bool fail_after_partial_write_{false};
};

/// Builds a transaction-level record with a stable ID and supplied lifecycle event.
forge::core::JournalEntry transaction_record(
    const forge::core::Uuid& transaction_id,
    const std::uint64_t sequence,
    const forge::core::JournalEvent event) {
    forge::core::JournalEntry entry{};
    entry.sequence = sequence;
    entry.transaction_id = transaction_id;
    entry.event = event;
    entry.diagnostic_id = forge::core::Uuid::generate_v7();
    return entry;
}


/// Builds a command record with the stable identity fields required by recovery validation.
forge::core::JournalEntry command_record(
    const forge::core::Uuid& transaction_id,
    const forge::core::Uuid& command_id,
    const std::uint64_t sequence,
    const forge::core::JournalEvent event) {
    forge::core::JournalEntry entry{};
    entry.sequence = sequence;
    entry.transaction_id = transaction_id;
    entry.command_id = command_id;
    entry.command_type = "test.write";
    entry.command_schema_version = 1;
    entry.event = event;
    entry.diagnostic_id = forge::core::Uuid::generate_v7();
    if (event == forge::core::JournalEvent::CommandPrepared) {
        entry.command_payload = {0x01};
        entry.rollback_data = {0x00};
    }
    return entry;
}

/// Parses the test journal path once and reports a clear assertion on failure.
forge::platform::ProjectPath journal_path(TestContext& context) {
    const auto parsed = forge::platform::ProjectPath::parse("journal/engine.fjnl");
    context.expect(parsed.has_value(), "The file-backed journal path parses as a project-relative path.");
    if (parsed) {
        return *parsed.path;
    }
    const auto fallback = forge::platform::ProjectPath::parse("fallback.fjnl");
    return *fallback.path;
}


/// Restores a prior integer value from a file-journal recovery payload.
class FileJournalRecoveryCommand final : public forge::core::IRecoveryCommand {
public:
    /// Retains the state modified by the interrupted operation.
    explicit FileJournalRecoveryCommand(int& state) : state_(state) {}

    /// Restores the serialized prior integer value.
    [[nodiscard]] forge::core::Result<void> restore(
        const std::span<const std::uint8_t> command_payload,
        const std::span<const std::uint8_t> rollback_data) override {
        if (command_payload.size() != 1 || rollback_data.size() != 1) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::InvalidArgument, "test.file_recovery", "Invalid recovery payload."});
        }
        prior_value_ = rollback_data[0];
        return forge::core::Result<void>::success();
    }

    /// Reapplies the prior state; repeated invocation is safe.
    [[nodiscard]] forge::core::Result<void> rollback() noexcept override {
        state_ = prior_value_;
        return forge::core::Result<void>::success();
    }

private:
    int& state_;
    int prior_value_{0};
};

/// Creates recovery command instances bound to the simulated interrupted application state.
class FileJournalRecoveryFactory final : public forge::core::IRecoveryCommandFactory {
public:
    /// Retains the state that must be restored by recovery.
    explicit FileJournalRecoveryFactory(int& state) : state_(state) {}

    /// Returns the stable command type in the seeded journal.
    [[nodiscard]] std::string_view command_type() const noexcept override {
        return "test.write";
    }

    /// Returns the schema version in the seeded journal.
    [[nodiscard]] std::uint32_t schema_version() const noexcept override {
        return 1;
    }

    /// Creates a fresh recovery command for the journal record.
    [[nodiscard]] forge::core::Result<std::unique_ptr<forge::core::IRecoveryCommand>> create() const override {
        std::unique_ptr<forge::core::IRecoveryCommand> command =
            std::make_unique<FileJournalRecoveryCommand>(state_);
        return forge::core::Result<std::unique_ptr<forge::core::IRecoveryCommand>>::success(
            std::move(command));
    }

private:
    int& state_;
};

/// Verifies append/flush/reopen behavior and independent transaction sequence spaces.
void test_multiple_transactions_round_trip(TestContext& context) {
    MemoryFileSystem filesystem;
    auto opened = forge::platform::host::FileTransactionJournal::open(filesystem, journal_path(context));
    context.expect(opened.has_value(), "An empty file-backed journal opens successfully.");
    if (!opened) {
        return;
    }

    const auto first_id = forge::core::Uuid::generate_v7();
    const auto second_id = forge::core::Uuid::generate_v7();
    auto& journal = *opened.value();

    const auto first_start = transaction_record(
        first_id, 1, forge::core::JournalEvent::TransactionStarted);
    const auto first_command = forge::core::Uuid::generate_v7();
    const std::vector<forge::core::JournalEntry> first_history{
        first_start,
        command_record(first_id, first_command, 2, forge::core::JournalEvent::CommandPrepared),
        transaction_record(first_id, 3, forge::core::JournalEvent::TransactionPrepared),
        command_record(first_id, first_command, 4, forge::core::JournalEvent::CommandApplied),
        transaction_record(first_id, 5, forge::core::JournalEvent::TransactionCommitted)
    };
    for (const auto& entry : first_history) {
        context.expect(journal.append(entry).has_value(), "A first-transaction lifecycle record is staged.");
        context.expect(journal.flush().has_value(), "A first-transaction lifecycle record is durably appended.");
    }

    const auto second_start = transaction_record(
        second_id, 1, forge::core::JournalEvent::TransactionStarted);
    context.expect(journal.append(second_start).has_value(),
                   "An independent transaction may begin at sequence one in the same journal.");
    context.expect(journal.flush().has_value(), "The independent transaction start is durably appended.");

    const auto records = journal.read_all();
    context.expect(records.has_value() && records.value().size() == 6,
                   "The journal reads all durable records in append order.");
    if (records && records.value().size() == 6) {
        context.expect(records.value()[0].sequence == 1 &&
                           records.value()[4].sequence == 5 &&
                           records.value()[5].sequence == 1,
                       "The persisted stream retains independent per-transaction sequence numbers.");
    }

    auto reopened = forge::platform::host::FileTransactionJournal::open(filesystem, journal_path(context));
    context.expect(reopened.has_value(), "A valid journal can be reopened and its sequence state reconstructed.");
    if (reopened) {
        const auto reopened_records = reopened.value()->read_all();
        context.expect(reopened_records.has_value() && reopened_records.value().size() == 6,
                       "A reopened journal returns the same validated history.");
        const auto blocked = reopened.value()->append(transaction_record(
            forge::core::Uuid::generate_v7(), 1, forge::core::JournalEvent::TransactionStarted));
        context.expect(!blocked.has_value() && blocked.error().code == forge::core::ErrorCode::InvalidState,
                       "An unresolved transaction blocks new transaction writes after reopen.");
    }
}


/// Provides one reversible command to exercise the real TransactionManager through the file adapter.
class IncrementCommand final : public forge::core::ICommand {
public:
    /// Retains the caller-owned integer state for one reversible increment.
    explicit IncrementCommand(int& state) : state_(state) {}

    /// Returns the stable command type used in the recovery journal.
    [[nodiscard]] std::string_view command_type() const noexcept override {
        return "test.increment";
    }

    /// Returns the version of the serialized increment payload.
    [[nodiscard]] std::uint32_t schema_version() const noexcept override {
        return 1;
    }

    /// Validates the test command without mutating state.
    [[nodiscard]] forge::core::Result<void> validate() const override {
        return forge::core::Result<void>::success();
    }

    /// Serializes the increment amount as a one-byte versioned payload.
    [[nodiscard]] forge::core::Result<std::vector<std::uint8_t>> serialize_payload() const override {
        return forge::core::Result<std::vector<std::uint8_t>>::success({1});
    }

    /// Captures the prior value needed to reverse the increment.
    [[nodiscard]] forge::core::Result<void> prepare() override {
        prior_value_ = state_;
        return forge::core::Result<void>::success();
    }

    /// Serializes the captured prior value as opaque rollback data.
    [[nodiscard]] forge::core::Result<std::vector<std::uint8_t>> serialize_rollback_data() const override {
        return forge::core::Result<std::vector<std::uint8_t>>::success(
            {static_cast<std::uint8_t>(prior_value_)});
    }

    /// Applies the increment after the manager has durably recorded preparation.
    [[nodiscard]] forge::core::Result<void> execute() override {
        ++state_;
        return forge::core::Result<void>::success();
    }

    /// Restores the prior value if the manager requests rollback.
    [[nodiscard]] forge::core::Result<void> rollback() noexcept override {
        state_ = prior_value_;
        return forge::core::Result<void>::success();
    }

private:
    int& state_;
    int prior_value_{0};
};

/// Verifies TransactionManager commit/flush phases persist and reopen through the file adapter.
void test_transaction_manager_integration(TestContext& context) {
    MemoryFileSystem filesystem;
    auto opened = forge::platform::host::FileTransactionJournal::open(filesystem, journal_path(context));
    context.expect(opened.has_value(), "The file adapter opens before TransactionManager integration.");
    if (!opened) {
        return;
    }

    int state = 10;
    IncrementCommand command(state);
    forge::core::TransactionManager manager(*opened.value());
    const auto committed = manager.execute({&command});
    context.expect(committed.has_value() && state == 11,
                   "TransactionManager commits a command through the file-backed journal.");

    const auto records = opened.value()->read_all();
    context.expect(records.has_value() && records.value().size() == 5,
                   "The file-backed journal persists all five one-command transaction phases.");
    if (records && records.value().size() == 5) {
        context.expect(records.value().front().event == forge::core::JournalEvent::TransactionStarted &&
                           records.value().back().event == forge::core::JournalEvent::TransactionCommitted,
                       "The durable transaction history begins and ends with the expected lifecycle markers.");
        const auto plan = forge::core::build_recovery_plan(records.value());
        context.expect(plan.has_value() && plan.value().size() == 1 &&
                           plan.value()[0].disposition == forge::core::RecoveryDisposition::Committed,
                       "The reopened-compatible history is classified as committed by the recovery planner.");
    }
}

/// Verifies that a partial durable append poisons the adapter and torn-tail reopening fails closed.
void test_partial_append_failure(TestContext& context) {
    MemoryFileSystem filesystem;
    auto opened = forge::platform::host::FileTransactionJournal::open(filesystem, journal_path(context));
    context.expect(opened.has_value(), "A fresh journal opens before failure injection.");
    if (!opened) {
        return;
    }

    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto start = transaction_record(
        transaction_id, 1, forge::core::JournalEvent::TransactionStarted);
    context.expect(opened.value()->append(start).has_value(), "A start record is staged before the injected failure.");

    filesystem.fail_after_partial_write();
    const auto flushed = opened.value()->flush();
    context.expect(!flushed.has_value(), "A partial durable append reports an I/O failure.");

    const auto blocked = opened.value()->append(transaction_record(
        transaction_id, 2, forge::core::JournalEvent::TransactionRollbackFailed));
    context.expect(!blocked.has_value() && blocked.error().code == forge::core::ErrorCode::InvalidState,
                   "A poisoned journal rejects all subsequent writes in the current process.");

    const auto reopened = forge::platform::host::FileTransactionJournal::open(filesystem, journal_path(context));
    context.expect(!reopened.has_value() && reopened.error().code == forge::core::ErrorCode::IoError,
                   "A torn trailing record prevents reopening and further append.");
}


/// Verifies an interrupted durable history remains readable but blocks new transactions after reopen.
void test_unresolved_history_blocks_new_writes(TestContext& context) {
    MemoryFileSystem filesystem;
    const auto path = journal_path(context);
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto start = transaction_record(
        transaction_id, 1, forge::core::JournalEvent::TransactionStarted);
    const auto encoded = forge::core::encode_journal_entry(start);
    context.expect(encoded.has_value(), "A valid interrupted transaction start can be encoded.");
    if (!encoded) {
        return;
    }
    filesystem.seed(encoded.value());

    auto opened = forge::platform::host::FileTransactionJournal::open(filesystem, path);
    context.expect(opened.has_value(), "An interrupted but structurally valid journal can be opened for inspection.");
    if (!opened) {
        return;
    }
    const auto records = opened.value()->read_all();
    context.expect(records.has_value() && records.value().size() == 1,
                   "An unresolved journal remains readable for startup recovery planning.");
    const auto blocked = opened.value()->append(transaction_record(
        forge::core::Uuid::generate_v7(), 1, forge::core::JournalEvent::TransactionStarted));
    context.expect(!blocked.has_value() && blocked.error().code == forge::core::ErrorCode::InvalidState,
                   "New transactions are blocked until the unresolved history is recovered.");
}



/// Verifies reopened interrupted transactions accept only rollback recovery records.
void test_reopened_journal_allows_recovery_writes(TestContext& context) {
    MemoryFileSystem filesystem;
    const auto path = journal_path(context);
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto command_id = forge::core::Uuid::generate_v7();
    const std::vector<forge::core::JournalEntry> interrupted{
        transaction_record(transaction_id, 1, forge::core::JournalEvent::TransactionStarted),
        command_record(transaction_id, command_id, 2, forge::core::JournalEvent::CommandPrepared),
        transaction_record(transaction_id, 3, forge::core::JournalEvent::TransactionPrepared),
        command_record(transaction_id, command_id, 4, forge::core::JournalEvent::CommandApplied)
    };
    std::vector<std::uint8_t> bytes;
    for (const auto& entry : interrupted) {
        const auto encoded = forge::core::encode_journal_entry(entry);
        context.expect(encoded.has_value(), "An interrupted transaction record encodes for recovery testing.");
        if (!encoded) {
            return;
        }
        bytes.insert(bytes.end(), encoded.value().begin(), encoded.value().end());
    }
    filesystem.seed(std::move(bytes));

    auto opened = forge::platform::host::FileTransactionJournal::open(filesystem, path);
    context.expect(opened.has_value(), "An interrupted journal reopens for recovery.");
    if (!opened) {
        return;
    }
    auto& journal = *opened.value();

    const auto forbidden = journal.append(command_record(
        transaction_id, command_id, 5, forge::core::JournalEvent::CommandApplied));
    context.expect(!forbidden.has_value() && forbidden.error().code == forge::core::ErrorCode::InvalidState,
                   "A reopened transaction cannot resume normal command execution.");

    context.expect(journal.append(transaction_record(
        transaction_id, 5, forge::core::JournalEvent::TransactionRollingBack)).has_value(),
        "A reopened transaction may append its rollback-start marker.");
    context.expect(journal.flush().has_value(), "The rollback-start marker becomes durable.");
    context.expect(journal.append(command_record(
        transaction_id, command_id, 6, forge::core::JournalEvent::CommandRolledBack)).has_value(),
        "A reopened transaction may append its command rollback result.");
    context.expect(journal.flush().has_value(), "The command rollback result becomes durable.");
    context.expect(journal.append(transaction_record(
        transaction_id, 7, forge::core::JournalEvent::TransactionRolledBack)).has_value(),
        "A reopened transaction may append its terminal rollback marker.");
    context.expect(journal.flush().has_value(), "The terminal rollback marker becomes durable.");

    const auto next_id = forge::core::Uuid::generate_v7();
    context.expect(journal.append(transaction_record(
        next_id, 1, forge::core::JournalEvent::TransactionStarted)).has_value(),
        "New transactions are unblocked after all unresolved history is rolled back.");
}


/// Verifies RecoveryExecutor can recover an opened file journal and then unblock new transactions.
void test_recovery_executor_file_journal_integration(TestContext& context) {
    MemoryFileSystem filesystem;
    const auto path = journal_path(context);
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto command_id = forge::core::Uuid::generate_v7();
    std::vector<forge::core::JournalEntry> interrupted{
        transaction_record(transaction_id, 1, forge::core::JournalEvent::TransactionStarted),
        command_record(transaction_id, command_id, 2, forge::core::JournalEvent::CommandPrepared),
        transaction_record(transaction_id, 3, forge::core::JournalEvent::TransactionPrepared),
        command_record(transaction_id, command_id, 4, forge::core::JournalEvent::CommandApplied)
    };
    interrupted[1].command_payload = {0x01};
    interrupted[1].rollback_data = {42};
    std::vector<std::uint8_t> bytes;
    for (const auto& entry : interrupted) {
        const auto encoded = forge::core::encode_journal_entry(entry);
        context.expect(encoded.has_value(), "The interrupted file-journal history encodes.");
        if (!encoded) {
            return;
        }
        bytes.insert(bytes.end(), encoded.value().begin(), encoded.value().end());
    }
    filesystem.seed(std::move(bytes));

    auto opened = forge::platform::host::FileTransactionJournal::open(filesystem, path);
    context.expect(opened.has_value(), "The interrupted file journal opens for recovery.");
    if (!opened) {
        return;
    }

    int state = 99;
    forge::core::RecoveryCommandRegistry registry;
    const auto unavailable = forge::core::RecoveryExecutor::recover(*opened.value(), registry);
    context.expect(!unavailable.has_value() &&
                       unavailable.error().code == forge::core::ErrorCode::Unsupported &&
                       state == 99,
                   "A missing factory is rejected before the file-backed recovery writes or changes state.");
    const auto unchanged = opened.value()->read_all();
    context.expect(unchanged.has_value() && unchanged.value().size() == 4,
                   "A missing factory leaves the reopened file journal unchanged for a later retry.");

    const auto registered = registry.register_factory(
        std::make_shared<FileJournalRecoveryFactory>(state));
    context.expect(registered.has_value(), "The file-journal recovery factory registers.");
    const auto recovered = forge::core::RecoveryExecutor::recover(*opened.value(), registry);
    context.expect(recovered.has_value() && state == 42,
                   "RecoveryExecutor restores the prior state through the file-backed adapter.");

    const auto records = opened.value()->read_all();
    context.expect(records.has_value() && records.value().size() == 7,
                   "The file-backed adapter exposes the complete recovered transaction history.");
    if (records) {
        const auto plan = forge::core::build_recovery_plan(records.value());
        context.expect(plan.has_value() && plan.value().size() == 1 &&
                           plan.value()[0].disposition == forge::core::RecoveryDisposition::RolledBack,
                       "The file-backed history is terminally classified as rolled back.");
    }

    const auto next_id = forge::core::Uuid::generate_v7();
    context.expect(opened.value()->append(transaction_record(
        next_id, 1, forge::core::JournalEvent::TransactionStarted)).has_value(),
        "A new transaction can begin after file-journal recovery completes.");
}

/// Verifies one active transaction is allowed and sequence gaps force inspection-only mode.
void test_active_transaction_and_gap_gating(TestContext& context) {
    MemoryFileSystem filesystem;
    auto opened = forge::platform::host::FileTransactionJournal::open(filesystem, journal_path(context));
    context.expect(opened.has_value(), "A fresh journal opens for active-transaction validation.");
    if (!opened) {
        return;
    }

    const auto first_id = forge::core::Uuid::generate_v7();
    const auto other_id = forge::core::Uuid::generate_v7();
    const auto command_id = forge::core::Uuid::generate_v7();
    auto& journal = *opened.value();

    context.expect(journal.append(transaction_record(
        first_id, 1, forge::core::JournalEvent::TransactionStarted)).has_value(),
        "The first transaction becomes active.");
    context.expect(journal.flush().has_value(), "The active transaction start is durable.");

    const auto interleaved = journal.append(transaction_record(
        other_id, 1, forge::core::JournalEvent::TransactionStarted));
    context.expect(!interleaved.has_value() && interleaved.error().code == forge::core::ErrorCode::InvalidState,
                   "A second transaction cannot interleave with an unfinished transaction.");

    context.expect(journal.append(command_record(
        first_id, command_id, 2, forge::core::JournalEvent::CommandPrepared)).has_value(),
        "The active transaction may continue with its next sequence.");
    context.expect(journal.flush().has_value(), "The command preparation record is durable.");

    context.expect(journal.append(transaction_record(
        first_id, 4, forge::core::JournalEvent::TransactionPrepared)).has_value(),
        "A sequence gap is retained for diagnosis rather than silently rewritten.");
    context.expect(journal.flush().has_value(), "The gapped record is durably appended.");

    const auto blocked = journal.append(transaction_record(
        other_id, 1, forge::core::JournalEvent::TransactionStarted));
    context.expect(!blocked.has_value() && blocked.error().code == forge::core::ErrorCode::InvalidState,
                   "A sequence gap blocks all subsequent writes in this adapter.");

    const auto records = journal.read_all();
    context.expect(records.has_value() && records.value().size() == 3,
                   "The gapped history remains readable for recovery planning.");
    if (records) {
        const auto plan = forge::core::build_recovery_plan(records.value());
        context.expect(plan.has_value() && plan.value().size() == 1 &&
                           plan.value()[0].disposition == forge::core::RecoveryDisposition::RequiresInspection,
                       "The recovery planner marks the gapped transaction inspection-required.");
    }
}

/// Verifies the configured maximum journal size is enforced before bytes are staged.
void test_size_limit_and_sequence_validation(TestContext& context) {
    MemoryFileSystem filesystem;
    auto opened = forge::platform::host::FileTransactionJournal::open(
        filesystem, journal_path(context), 100);
    context.expect(opened.has_value(), "A journal opens with an explicit size bound.");
    if (!opened) {
        return;
    }

    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto start = transaction_record(
        transaction_id, 1, forge::core::JournalEvent::TransactionStarted);
    context.expect(opened.value()->append(start).has_value(), "A bounded start record is staged.");
    context.expect(opened.value()->flush().has_value(), "The bounded start record is persisted.");

    const auto duplicate = opened.value()->append(transaction_record(
        transaction_id, 1, forge::core::JournalEvent::TransactionRollbackFailed));
    context.expect(!duplicate.has_value() && duplicate.error().code == forge::core::ErrorCode::InvalidState,
                   "Duplicate per-transaction sequence numbers are rejected before append.");

    const auto second = opened.value()->append(transaction_record(
        transaction_id, 2, forge::core::JournalEvent::TransactionRollbackFailed));
    context.expect(!second.has_value() && second.error().code == forge::core::ErrorCode::ResourceExhausted,
                   "A record that exceeds the journal byte limit is rejected before staging.");
}

} // namespace

/// Runs the isolated file-backed journal suite and returns non-zero when an assertion fails.
int main() {
    TestContext context;
    test_multiple_transactions_round_trip(context);
    test_transaction_manager_integration(context);
    test_partial_append_failure(context);
    test_unresolved_history_blocks_new_writes(context);
    test_reopened_journal_allows_recovery_writes(context);
    test_recovery_executor_file_journal_integration(context);
    test_active_transaction_and_gap_gating(context);
    test_size_limit_and_sequence_validation(context);

    if (context.failures() != 0) {
        std::cerr << "Project Forge file-backed journal tests failed: " << context.failures() << '\n';
        return 1;
    }

    std::cout << "Project Forge file-backed journal tests: PASS\n";
    return 0;
}
