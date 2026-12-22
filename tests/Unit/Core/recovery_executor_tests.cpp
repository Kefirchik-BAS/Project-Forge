#include <forge/core/recovery_executor.hpp>

#include <cstdint>
#include <iostream>
#include <memory>
#include <span>
#include <string_view>
#include <utility>
#include <vector>

namespace {

/// Collects recovery-executor assertions and reports concise diagnostics.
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

/// Provides an append-ordered in-memory transaction journal for recovery tests.
class MemoryJournal final : public forge::core::ITransactionJournal {
public:
    /// Appends one recovery record to the in-memory durable history.
    [[nodiscard]] forge::core::Result<void> append(
        const forge::core::JournalEntry& entry) override {
        entries_.push_back(entry);
        return forge::core::Result<void>::success();
    }

    /// Confirms all previously appended in-memory records as durable.
    [[nodiscard]] forge::core::Result<void> flush() override {
        ++flush_count_;
        return forge::core::Result<void>::success();
    }

    /// Returns a snapshot of the append-ordered journal history.
    [[nodiscard]] forge::core::Result<std::vector<forge::core::JournalEntry>> read_all() const override {
        return forge::core::Result<std::vector<forge::core::JournalEntry>>::success(entries_);
    }

    /// Exposes the stored records to assertions in this isolated test fixture.
    [[nodiscard]] const std::vector<forge::core::JournalEntry>& entries() const noexcept {
        return entries_;
    }

    /// Returns the number of successful durability boundaries.
    [[nodiscard]] std::size_t flush_count() const noexcept {
        return flush_count_;
    }

private:
    std::vector<forge::core::JournalEntry> entries_;
    std::size_t flush_count_{0};
};

/// Reconstructs a command's prior value and records the order in which rollback is invoked.
class TestRecoveryCommand final : public forge::core::IRecoveryCommand {
public:
    /// Retains shared rollback-order output for the owning test.
    explicit TestRecoveryCommand(std::shared_ptr<std::vector<std::uint8_t>> order)
        : order_(std::move(order)) {}

    /// Restores the prior value from the serialized rollback payload.
    [[nodiscard]] forge::core::Result<void> restore(
        const std::span<const std::uint8_t> command_payload,
        const std::span<const std::uint8_t> rollback_data) override {
        if (command_payload.empty() || rollback_data.size() != 1) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::InvalidArgument, "test.recovery", "Invalid test recovery payload."});
        }
        if (command_payload[0] == 0xFFU) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::InvalidArgument, "test.recovery", "Rejected recovery payload."});
        }
        prior_value_ = rollback_data[0];
        return forge::core::Result<void>::success();
    }

    /// Records the restored value to prove reverse preparation order.
    [[nodiscard]] forge::core::Result<void> rollback() noexcept override {
        order_->push_back(prior_value_);
        return forge::core::Result<void>::success();
    }

private:
    std::shared_ptr<std::vector<std::uint8_t>> order_;
    std::uint8_t prior_value_{0};
};

/// Creates recovery command instances for the test.write schema.
class TestRecoveryFactory final : public forge::core::IRecoveryCommandFactory {
public:
    /// Shares the rollback-order observation vector with each created command.
    explicit TestRecoveryFactory(std::shared_ptr<std::vector<std::uint8_t>> order)
        : order_(std::move(order)) {}

    /// Returns the stable command type used by the test journal.
    [[nodiscard]] std::string_view command_type() const noexcept override {
        return "test.write";
    }

    /// Returns the supported test payload schema version.
    [[nodiscard]] std::uint32_t schema_version() const noexcept override {
        return 1;
    }

    /// Creates a fresh recovery command instance.
    [[nodiscard]] forge::core::Result<std::unique_ptr<forge::core::IRecoveryCommand>> create() const override {
        return forge::core::Result<std::unique_ptr<forge::core::IRecoveryCommand>>::success(
            std::make_unique<TestRecoveryCommand>(order_));
    }

private:
    std::shared_ptr<std::vector<std::uint8_t>> order_;
};

/// Builds a transaction-level journal event with a generated transaction identifier.
forge::core::JournalEntry transaction_record(
    const forge::core::Uuid& transaction_id,
    const std::uint64_t sequence,
    const forge::core::JournalEvent event) {
    forge::core::JournalEntry entry{};
    entry.transaction_id = transaction_id;
    entry.sequence = sequence;
    entry.event = event;
    entry.diagnostic_id = forge::core::Uuid::generate_v7();
    return entry;
}

/// Builds a command record carrying the stable identity and optional recovery payloads.
forge::core::JournalEntry command_record(
    const forge::core::Uuid& transaction_id,
    const forge::core::Uuid& command_id,
    const std::uint64_t sequence,
    const forge::core::JournalEvent event,
    const std::uint8_t rollback_value) {
    forge::core::JournalEntry entry{};
    entry.transaction_id = transaction_id;
    entry.command_id = command_id;
    entry.sequence = sequence;
    entry.command_type = "test.write";
    entry.command_schema_version = 1;
    entry.event = event;
    entry.diagnostic_id = forge::core::Uuid::generate_v7();
    if (event == forge::core::JournalEvent::CommandPrepared) {
        entry.command_payload = {0x01};
        entry.rollback_data = {rollback_value};
    }
    return entry;
}

/// Verifies startup recovery rolls all prepared commands back in reverse order and journals completion.
void test_recover_interrupted_transaction(TestContext& context) {
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto first_id = forge::core::Uuid::generate_v7();
    const auto second_id = forge::core::Uuid::generate_v7();
    MemoryJournal journal;
    for (const auto& entry : std::vector<forge::core::JournalEntry>{
             transaction_record(transaction_id, 1, forge::core::JournalEvent::TransactionStarted),
             command_record(transaction_id, first_id, 2, forge::core::JournalEvent::CommandPrepared, 10),
             command_record(transaction_id, second_id, 3, forge::core::JournalEvent::CommandPrepared, 20),
             transaction_record(transaction_id, 4, forge::core::JournalEvent::TransactionPrepared),
             command_record(transaction_id, first_id, 5, forge::core::JournalEvent::CommandApplied, 0)}) {
        context.expect(journal.append(entry).has_value(), "The interrupted transaction history is seeded.");
    }

    auto order = std::make_shared<std::vector<std::uint8_t>>();
    forge::core::RecoveryCommandRegistry registry;
    const auto factory = std::make_shared<TestRecoveryFactory>(order);
    context.expect(registry.register_factory(factory).has_value(),
                   "The recovery factory registers for its stable type and schema.");
    const auto duplicate = registry.register_factory(factory);
    context.expect(!duplicate.has_value() && duplicate.error().code == forge::core::ErrorCode::AlreadyExists,
                   "Duplicate recovery type/schema registrations are rejected.");

    const auto recovered = forge::core::RecoveryExecutor::recover(journal, registry);
    context.expect(recovered.has_value(), "The interrupted transaction is recovered successfully.");
    context.expect(*order == std::vector<std::uint8_t>{20, 10},
                   "Recovery invokes command rollback in reverse preparation order.");
    context.expect(journal.entries().size() == 9,
                   "Recovery durably appends rollback start, two command results and terminal state.");
    if (journal.entries().size() == 9) {
        context.expect(journal.entries()[5].event == forge::core::JournalEvent::TransactionRollingBack &&
                           journal.entries()[6].command_id == second_id &&
                           journal.entries()[7].command_id == first_id &&
                           journal.entries()[8].event == forge::core::JournalEvent::TransactionRolledBack,
                       "Recovery records preserve the reverse-order rollback lifecycle.");
    }

    const auto repeated = forge::core::RecoveryExecutor::recover(journal, registry);
    context.expect(repeated.has_value() && order->size() == 2,
                   "A second recovery pass skips the already rolled-back transaction.");
}


/// Verifies a restarted recovery pass skips commands with already durable rollback records.
void test_resume_partial_rollback(TestContext& context) {
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto first_id = forge::core::Uuid::generate_v7();
    const auto second_id = forge::core::Uuid::generate_v7();
    MemoryJournal journal;
    for (const auto& entry : std::vector<forge::core::JournalEntry>{
             transaction_record(transaction_id, 1, forge::core::JournalEvent::TransactionStarted),
             command_record(transaction_id, first_id, 2, forge::core::JournalEvent::CommandPrepared, 10),
             command_record(transaction_id, second_id, 3, forge::core::JournalEvent::CommandPrepared, 20),
             transaction_record(transaction_id, 4, forge::core::JournalEvent::TransactionPrepared),
             command_record(transaction_id, first_id, 5, forge::core::JournalEvent::CommandApplied, 0),
             transaction_record(transaction_id, 6, forge::core::JournalEvent::TransactionRollingBack),
             command_record(transaction_id, second_id, 7, forge::core::JournalEvent::CommandRolledBack, 0)}) {
        (void)journal.append(entry);
    }

    auto order = std::make_shared<std::vector<std::uint8_t>>();
    forge::core::RecoveryCommandRegistry registry;
    (void)registry.register_factory(std::make_shared<TestRecoveryFactory>(order));
    const auto recovered = forge::core::RecoveryExecutor::recover(journal, registry);
    context.expect(recovered.has_value(), "A partially completed rollback resumes successfully.");
    context.expect(*order == std::vector<std::uint8_t>{10},
                   "A command with a durable rollback marker is not executed a second time.");
    context.expect(journal.entries().size() == 9 &&
                       journal.entries().back().event == forge::core::JournalEvent::TransactionRolledBack,
                   "The resumed recovery appends only the remaining command result and terminal marker.");
}


/// Verifies a missing factory in a later transaction prevents all earlier rollback side effects.
void test_whole_journal_factory_preflight(TestContext& context) {
    const auto first_transaction = forge::core::Uuid::generate_v7();
    const auto second_transaction = forge::core::Uuid::generate_v7();
    const auto first_command = forge::core::Uuid::generate_v7();
    const auto second_command = forge::core::Uuid::generate_v7();
    MemoryJournal journal;
    (void)journal.append(transaction_record(
        first_transaction, 1, forge::core::JournalEvent::TransactionStarted));
    (void)journal.append(command_record(
        first_transaction, first_command, 2, forge::core::JournalEvent::CommandPrepared, 10));
    (void)journal.append(transaction_record(
        first_transaction, 3, forge::core::JournalEvent::TransactionPrepared));

    (void)journal.append(transaction_record(
        second_transaction, 1, forge::core::JournalEvent::TransactionStarted));
    auto unavailable_command = command_record(
        second_transaction, second_command, 2, forge::core::JournalEvent::CommandPrepared, 20);
    unavailable_command.command_type = "test.missing";
    (void)journal.append(unavailable_command);
    (void)journal.append(transaction_record(
        second_transaction, 3, forge::core::JournalEvent::TransactionPrepared));

    auto order = std::make_shared<std::vector<std::uint8_t>>();
    forge::core::RecoveryCommandRegistry registry;
    (void)registry.register_factory(std::make_shared<TestRecoveryFactory>(order));
    const auto result = forge::core::RecoveryExecutor::recover(journal, registry);
    context.expect(!result.has_value() && result.error().code == forge::core::ErrorCode::Unsupported,
                   "A missing factory in any transaction rejects the complete recovery pass.");
    context.expect(journal.entries().size() == 6 && order->empty(),
                   "No earlier transaction is rolled back or journaled before whole-journal preflight completes.");
}

/// Verifies restore failures leave the journal untouched and do not invoke rollback.
void test_restore_failure_preflight(TestContext& context) {
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto command_id = forge::core::Uuid::generate_v7();
    MemoryJournal journal;
    (void)journal.append(transaction_record(
        transaction_id, 1, forge::core::JournalEvent::TransactionStarted));
    auto prepared = command_record(
        transaction_id, command_id, 2, forge::core::JournalEvent::CommandPrepared, 10);
    prepared.command_payload = {0xFF};
    (void)journal.append(prepared);
    (void)journal.append(transaction_record(
        transaction_id, 3, forge::core::JournalEvent::TransactionPrepared));

    auto order = std::make_shared<std::vector<std::uint8_t>>();
    forge::core::RecoveryCommandRegistry registry;
    (void)registry.register_factory(std::make_shared<TestRecoveryFactory>(order));
    const auto result = forge::core::RecoveryExecutor::recover(journal, registry);
    context.expect(!result.has_value() && result.error().code == forge::core::ErrorCode::InvalidArgument,
                   "Invalid rollback data is rejected during side-effect-free restoration.");
    context.expect(journal.entries().size() == 3 && order->empty(),
                   "A restore failure writes no recovery markers and invokes no rollback.");
}

/// Verifies histories requiring inspection are rejected before any recovery marker or side effect.
void test_inspection_preflight(TestContext& context) {
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto command_id = forge::core::Uuid::generate_v7();
    MemoryJournal journal;
    (void)journal.append(transaction_record(
        transaction_id, 1, forge::core::JournalEvent::TransactionStarted));
    (void)journal.append(command_record(
        transaction_id, command_id, 2, forge::core::JournalEvent::CommandPrepared, 10));
    (void)journal.append(transaction_record(
        transaction_id, 4, forge::core::JournalEvent::TransactionPrepared));

    forge::core::RecoveryCommandRegistry registry;
    auto order = std::make_shared<std::vector<std::uint8_t>>();
    (void)registry.register_factory(std::make_shared<TestRecoveryFactory>(order));
    const auto result = forge::core::RecoveryExecutor::recover(journal, registry);
    context.expect(!result.has_value() && result.error().code == forge::core::ErrorCode::InvalidState,
                   "A sequence-gap history is rejected for manual inspection.");
    context.expect(journal.entries().size() == 3 && order->empty(),
                   "Inspection preflight prevents all writes and external rollback side effects.");
}

/// Verifies missing factories leave the journal untouched and recovery can resume after registration.
void test_missing_factory_can_be_registered_and_retried(TestContext& context) {
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto command_id = forge::core::Uuid::generate_v7();
    MemoryJournal journal;
    (void)journal.append(transaction_record(
        transaction_id, 1, forge::core::JournalEvent::TransactionStarted));
    (void)journal.append(command_record(
        transaction_id, command_id, 2, forge::core::JournalEvent::CommandPrepared, 10));
    (void)journal.append(transaction_record(
        transaction_id, 3, forge::core::JournalEvent::TransactionPrepared));

    forge::core::RecoveryCommandRegistry registry;
    auto order = std::make_shared<std::vector<std::uint8_t>>();
    const auto unavailable = forge::core::RecoveryExecutor::recover(journal, registry);
    context.expect(!unavailable.has_value() && unavailable.error().code == forge::core::ErrorCode::Unsupported,
                   "A missing recovery factory is reported before any rollback side effect.");
    context.expect(journal.entries().size() == 3 && order->empty(),
                   "A missing factory leaves the journal untouched and the command unexecuted.");

    const auto plan_before_retry = forge::core::build_recovery_plan(journal.entries());
    context.expect(plan_before_retry.has_value() &&
                       plan_before_retry.value()[0].disposition == forge::core::RecoveryDisposition::RequiresRollback,
                   "A missing factory leaves the transaction eligible for a later recovery attempt.");

    const auto registered = registry.register_factory(std::make_shared<TestRecoveryFactory>(order));
    context.expect(registered.has_value(), "The missing factory can be registered before retrying recovery.");
    const auto retried = forge::core::RecoveryExecutor::recover(journal, registry);
    context.expect(retried.has_value() && *order == std::vector<std::uint8_t>{10},
                   "Recovery succeeds after the required factory becomes available.");
    context.expect(journal.entries().size() == 6 &&
                       journal.entries().back().event == forge::core::JournalEvent::TransactionRolledBack,
                   "The retried recovery writes a successful terminal rollback marker.");
}

} // namespace

/// Runs recovery executor tests and returns non-zero when an assertion fails.
int main() {
    TestContext context;
    test_recover_interrupted_transaction(context);
    test_resume_partial_rollback(context);
    test_inspection_preflight(context);
    test_whole_journal_factory_preflight(context);
    test_restore_failure_preflight(context);
    test_missing_factory_can_be_registered_and_retried(context);

    if (context.failures() != 0) {
        std::cerr << "Project Forge recovery-executor tests failed: " << context.failures() << '\n';
        return 1;
    }
    std::cout << "Project Forge recovery-executor tests: PASS\n";
    return 0;
}
