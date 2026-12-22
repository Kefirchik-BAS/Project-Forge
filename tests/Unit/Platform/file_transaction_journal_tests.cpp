#include <forge/platform/host/file_transaction_journal.hpp>

#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <iostream>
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
    context.expect(journal.append(first_start).has_value(), "The first transaction start is staged.");
    context.expect(journal.flush().has_value(), "The first transaction start is durably appended.");

    auto first_prepared = transaction_record(
        first_id, 2, forge::core::JournalEvent::TransactionRollbackFailed);
    context.expect(journal.append(first_prepared).has_value(), "A terminal first-transaction record is staged.");
    context.expect(journal.flush().has_value(), "The terminal first-transaction record is durably appended.");

    const auto second_start = transaction_record(
        second_id, 1, forge::core::JournalEvent::TransactionStarted);
    context.expect(journal.append(second_start).has_value(),
                   "An independent transaction may begin at sequence one in the same journal.");
    context.expect(journal.flush().has_value(), "The independent transaction start is durably appended.");

    const auto records = journal.read_all();
    context.expect(records.has_value() && records.value().size() == 3,
                   "The journal reads all durable records in append order.");
    if (records && records.value().size() == 3) {
        context.expect(records.value()[0].sequence == 1 &&
                           records.value()[1].sequence == 2 &&
                           records.value()[2].sequence == 1,
                       "The persisted stream retains independent per-transaction sequence numbers.");
    }

    auto reopened = forge::platform::host::FileTransactionJournal::open(filesystem, journal_path(context));
    context.expect(reopened.has_value(), "A valid journal can be reopened and its sequence state reconstructed.");
    if (reopened) {
        const auto reopened_records = reopened.value()->read_all();
        context.expect(reopened_records.has_value() && reopened_records.value().size() == 3,
                       "A reopened journal returns the same validated history.");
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
    test_partial_append_failure(context);
    test_size_limit_and_sequence_validation(context);

    if (context.failures() != 0) {
        std::cerr << "Project Forge file-backed journal tests failed: " << context.failures() << '\n';
        return 1;
    }

    std::cout << "Project Forge file-backed journal tests: PASS\n";
    return 0;
}
