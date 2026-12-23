#include <forge/core/recovery.hpp>

#include <cstddef>
#include <cstdint>
#include <iostream>
#include <vector>

namespace {

/// Collects recovery-plan assertions and prints concise failure descriptions.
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

/// Builds one transaction-level record with a deterministic sequence and generated transaction ID.
forge::core::JournalEntry transaction_record(
    const forge::core::Uuid& transaction_id,
    std::uint64_t sequence,
    forge::core::JournalEvent event) {
    forge::core::JournalEntry entry{};
    entry.sequence = sequence;
    entry.transaction_id = transaction_id;
    entry.event = event;
    entry.diagnostic_id = forge::core::Uuid::generate_v7();
    return entry;
}

/// Builds one command-level journal record for the supplied command and event.
forge::core::JournalEntry command_record(
    const forge::core::Uuid& transaction_id,
    const forge::core::Uuid& command_id,
    std::uint64_t sequence,
    forge::core::JournalEvent event) {
    forge::core::JournalEntry entry{};
    entry.sequence = sequence;
    entry.transaction_id = transaction_id;
    entry.command_id = command_id;
    entry.command_type = "asset.write";
    entry.command_schema_version = 1;
    entry.event = event;
    entry.diagnostic_id = forge::core::Uuid::generate_v7();
    if (event == forge::core::JournalEvent::CommandPrepared) {
        entry.command_payload = {0x11, 0x22};
        entry.rollback_data = {0x33, 0x44};
    }
    return entry;
}

/// Verifies a fully applied and committed transaction is excluded from recovery work.
void test_committed(TestContext& context) {
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto command_id = forge::core::Uuid::generate_v7();
    std::vector<forge::core::JournalEntry> entries{
        transaction_record(transaction_id, 1, forge::core::JournalEvent::TransactionStarted),
        command_record(transaction_id, command_id, 2, forge::core::JournalEvent::CommandPrepared),
        transaction_record(transaction_id, 3, forge::core::JournalEvent::TransactionPrepared),
        command_record(transaction_id, command_id, 4, forge::core::JournalEvent::CommandApplied),
        transaction_record(transaction_id, 5, forge::core::JournalEvent::TransactionCommitted)
    };

    const auto plan = forge::core::build_recovery_plan(entries);
    context.expect(plan.has_value() && plan.value().size() == 1,
                   "A complete committed journal produces one recovery-plan item.");
    if (plan && !plan.value().empty()) {
        const auto& transaction = plan.value().front();
        context.expect(transaction.disposition == forge::core::RecoveryDisposition::Committed,
                       "A durable commit marker classifies the transaction as committed.");
        context.expect(transaction.commands.size() == 1 && transaction.commands[0].applied,
                       "The recovery plan preserves applied command state.");
        context.expect(transaction.commands[0].command_payload == std::vector<std::uint8_t>{0x11, 0x22} &&
                           transaction.commands[0].rollback_data == std::vector<std::uint8_t>{0x33, 0x44},
                       "The recovery plan retains serialized command and rollback payloads.");
    }
}

/// Verifies an interrupted transaction is marked for rollback, including commands without applied markers.
void test_interrupted(TestContext& context) {
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto first_id = forge::core::Uuid::generate_v7();
    const auto second_id = forge::core::Uuid::generate_v7();
    std::vector<forge::core::JournalEntry> entries{
        transaction_record(transaction_id, 1, forge::core::JournalEvent::TransactionStarted),
        command_record(transaction_id, first_id, 2, forge::core::JournalEvent::CommandPrepared),
        command_record(transaction_id, second_id, 3, forge::core::JournalEvent::CommandPrepared),
        transaction_record(transaction_id, 4, forge::core::JournalEvent::TransactionPrepared),
        command_record(transaction_id, first_id, 5, forge::core::JournalEvent::CommandApplied)
    };

    const auto plan = forge::core::build_recovery_plan(entries);
    context.expect(plan.has_value() && plan.value().size() == 1,
                   "An unfinished transaction produces a recovery-plan item.");
    if (plan && !plan.value().empty()) {
        const auto& transaction = plan.value().front();
        context.expect(transaction.disposition == forge::core::RecoveryDisposition::RequiresRollback,
                       "A transaction without a terminal marker requires rollback.");
        context.expect(transaction.commands.size() == 2 &&
                           transaction.commands[0].applied && !transaction.commands[1].applied,
                       "Recovery preserves which commands have durable applied markers.");
    }
}

/// Verifies a complete rollback is recognized and not scheduled for a second rollback.
void test_rolled_back(TestContext& context) {
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto command_id = forge::core::Uuid::generate_v7();
    std::vector<forge::core::JournalEntry> entries{
        transaction_record(transaction_id, 1, forge::core::JournalEvent::TransactionStarted),
        command_record(transaction_id, command_id, 2, forge::core::JournalEvent::CommandPrepared),
        transaction_record(transaction_id, 3, forge::core::JournalEvent::TransactionPrepared),
        command_record(transaction_id, command_id, 4, forge::core::JournalEvent::CommandApplied),
        transaction_record(transaction_id, 5, forge::core::JournalEvent::TransactionRollingBack),
        command_record(transaction_id, command_id, 6, forge::core::JournalEvent::CommandRolledBack),
        transaction_record(transaction_id, 7, forge::core::JournalEvent::TransactionRolledBack)
    };

    const auto plan = forge::core::build_recovery_plan(entries);
    context.expect(plan.has_value() && plan.value().size() == 1,
                   "A complete rollback produces one recovery-plan item.");
    if (plan && !plan.value().empty()) {
        context.expect(plan.value()[0].disposition == forge::core::RecoveryDisposition::RolledBack,
                       "A complete rollback terminal marker is recognized.");
        context.expect(plan.value()[0].commands[0].rollback_recorded &&
                           !plan.value()[0].commands[0].rollback_failed,
                       "Successful command rollback state is preserved.");
    }
}

/// Verifies rollback failures require inspection rather than an automatic success classification.
void test_rollback_failed(TestContext& context) {
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto command_id = forge::core::Uuid::generate_v7();
    auto failed_command = command_record(
        transaction_id, command_id, 6, forge::core::JournalEvent::CommandRollbackFailed);
    failed_command.error_code = forge::core::ErrorCode::IoError;
    std::vector<forge::core::JournalEntry> entries{
        transaction_record(transaction_id, 1, forge::core::JournalEvent::TransactionStarted),
        command_record(transaction_id, command_id, 2, forge::core::JournalEvent::CommandPrepared),
        transaction_record(transaction_id, 3, forge::core::JournalEvent::TransactionPrepared),
        command_record(transaction_id, command_id, 4, forge::core::JournalEvent::CommandApplied),
        transaction_record(transaction_id, 5, forge::core::JournalEvent::TransactionRollingBack),
        failed_command,
        transaction_record(transaction_id, 7, forge::core::JournalEvent::TransactionRollbackFailed)
    };
    entries.back().error_code = forge::core::ErrorCode::IoError;

    const auto plan = forge::core::build_recovery_plan(entries);
    context.expect(plan.has_value() && plan.value().size() == 1,
                   "A failed rollback produces a recovery-plan item.");
    if (plan && !plan.value().empty()) {
        context.expect(plan.value()[0].disposition == forge::core::RecoveryDisposition::RequiresInspection,
                       "A rollback failure is never reported as safely rolled back.");
        context.expect(plan.value()[0].failure_code == forge::core::ErrorCode::IoError,
                       "Recovery retains the typed rollback failure.");
    }
}


/// Verifies rollback records without a durable prepare record require manual inspection.
void test_orphan_rollback_record(TestContext& context) {
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto command_id = forge::core::Uuid::generate_v7();
    std::vector<forge::core::JournalEntry> entries{
        transaction_record(transaction_id, 1, forge::core::JournalEvent::TransactionStarted),
        command_record(transaction_id, command_id, 2, forge::core::JournalEvent::CommandRolledBack),
        transaction_record(transaction_id, 3, forge::core::JournalEvent::TransactionRollbackFailed)
    };
    entries.back().error_code = forge::core::ErrorCode::IoError;

    const auto plan = forge::core::build_recovery_plan(entries);
    context.expect(plan.has_value() && plan.value().size() == 1,
                   "An orphan rollback record is retained as a recovery-plan item.");
    if (plan && !plan.value().empty()) {
        context.expect(plan.value()[0].disposition == forge::core::RecoveryDisposition::RequiresInspection,
                       "Missing durable prepare data never becomes an automatic rollback plan.");
        context.expect(plan.value()[0].commands.size() == 1 &&
                           plan.value()[0].commands[0].command_payload.empty(),
                       "The planner records the command identity without inventing missing payload bytes.");
    }
}

/// Verifies sequence gaps remain visible but disable automatic recovery.
void test_sequence_gap_requires_inspection(TestContext& context) {
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto command_id = forge::core::Uuid::generate_v7();
    std::vector<forge::core::JournalEntry> entries{
        transaction_record(transaction_id, 1, forge::core::JournalEvent::TransactionStarted),
        command_record(transaction_id, command_id, 2, forge::core::JournalEvent::CommandPrepared),
        transaction_record(transaction_id, 4, forge::core::JournalEvent::TransactionPrepared)
    };
    const auto plan = forge::core::build_recovery_plan(entries);
    context.expect(plan.has_value() && plan.value().size() == 1,
                   "A sequence gap is retained as an inspectable transaction history.");
    if (plan && !plan.value().empty()) {
        context.expect(plan.value()[0].disposition == forge::core::RecoveryDisposition::RequiresInspection,
                       "A sequence gap disables automatic rollback and requires manual inspection.");
        context.expect(plan.value()[0].last_sequence == 4,
                       "The recovery plan retains the last observed sequence after a gap.");
    }
}


/// Verifies command-applied records cannot reorder the prepared command batch.
void test_applied_command_order(TestContext& context) {
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto first_id = forge::core::Uuid::generate_v7();
    const auto second_id = forge::core::Uuid::generate_v7();
    std::vector<forge::core::JournalEntry> entries{
        transaction_record(transaction_id, 1, forge::core::JournalEvent::TransactionStarted),
        command_record(transaction_id, first_id, 2, forge::core::JournalEvent::CommandPrepared),
        command_record(transaction_id, second_id, 3, forge::core::JournalEvent::CommandPrepared),
        transaction_record(transaction_id, 4, forge::core::JournalEvent::TransactionPrepared),
        command_record(transaction_id, second_id, 5, forge::core::JournalEvent::CommandApplied)
    };
    const auto plan = forge::core::build_recovery_plan(entries);
    context.expect(!plan.has_value() && plan.error().code == forge::core::ErrorCode::IoError,
                   "An applied marker for a later command cannot precede earlier command application.");
}

/// Verifies command rollback records must unwind the prepared batch in reverse order.
void test_rollback_command_order(TestContext& context) {
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto first_id = forge::core::Uuid::generate_v7();
    const auto second_id = forge::core::Uuid::generate_v7();
    std::vector<forge::core::JournalEntry> entries{
        transaction_record(transaction_id, 1, forge::core::JournalEvent::TransactionStarted),
        command_record(transaction_id, first_id, 2, forge::core::JournalEvent::CommandPrepared),
        command_record(transaction_id, second_id, 3, forge::core::JournalEvent::CommandPrepared),
        transaction_record(transaction_id, 4, forge::core::JournalEvent::TransactionPrepared),
        command_record(transaction_id, first_id, 5, forge::core::JournalEvent::CommandApplied),
        command_record(transaction_id, second_id, 6, forge::core::JournalEvent::CommandApplied),
        transaction_record(transaction_id, 7, forge::core::JournalEvent::TransactionRollingBack),
        command_record(transaction_id, first_id, 8, forge::core::JournalEvent::CommandRolledBack)
    };
    const auto plan = forge::core::build_recovery_plan(entries);
    context.expect(!plan.has_value() && plan.error().code == forge::core::ErrorCode::IoError,
                   "A rollback marker for an earlier command cannot precede later commands.");
}


/// Verifies a valid multi-command rollback follows reverse preparation order.
void test_rolled_back_multiple_commands_reverse_order(TestContext& context) {
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto first_id = forge::core::Uuid::generate_v7();
    const auto second_id = forge::core::Uuid::generate_v7();
    std::vector<forge::core::JournalEntry> entries{
        transaction_record(transaction_id, 1, forge::core::JournalEvent::TransactionStarted),
        command_record(transaction_id, first_id, 2, forge::core::JournalEvent::CommandPrepared),
        command_record(transaction_id, second_id, 3, forge::core::JournalEvent::CommandPrepared),
        transaction_record(transaction_id, 4, forge::core::JournalEvent::TransactionPrepared),
        command_record(transaction_id, first_id, 5, forge::core::JournalEvent::CommandApplied),
        command_record(transaction_id, second_id, 6, forge::core::JournalEvent::CommandApplied),
        transaction_record(transaction_id, 7, forge::core::JournalEvent::TransactionRollingBack),
        command_record(transaction_id, second_id, 8, forge::core::JournalEvent::CommandRolledBack),
        command_record(transaction_id, first_id, 9, forge::core::JournalEvent::CommandRolledBack),
        transaction_record(transaction_id, 10, forge::core::JournalEvent::TransactionRolledBack)
    };
    const auto plan = forge::core::build_recovery_plan(entries);
    context.expect(plan.has_value() && plan.value().size() == 1 &&
                       plan.value()[0].disposition == forge::core::RecoveryDisposition::RolledBack,
                   "A complete multi-command reverse-order rollback is accepted.");
}

} // namespace

/// Runs the isolated recovery-plan suite and returns non-zero when an assertion fails.
int main() {
    TestContext context;
    test_committed(context);
    test_interrupted(context);
    test_rolled_back(context);
    test_rollback_failed(context);
    test_orphan_rollback_record(context);
    test_sequence_gap_requires_inspection(context);
    test_applied_command_order(context);
    test_rollback_command_order(context);
    test_rolled_back_multiple_commands_reverse_order(context);

    if (context.failures() != 0) {
        std::cerr << "Project Forge recovery-plan tests failed: " << context.failures() << '\n';
        return 1;
    }

    std::cout << "Project Forge recovery-plan tests: PASS\n";
    return 0;
}
