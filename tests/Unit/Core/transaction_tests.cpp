#include <forge/core/transaction.hpp>

#include <cstddef>
#include <cstdint>
#include <iostream>
#include <string>
#include <utility>
#include <vector>

namespace {

/// Collects transaction assertions without stopping later independent cases.
class TestContext {
public:
    /// Records a failed assertion with a concise diagnostic.
    void expect(bool condition, const char* message) {
        if (!condition) {
            ++failures_;
            std::cerr << "FAILED: " << message << '\n';
        }
    }

    /// Returns the total number of failed assertions.
    [[nodiscard]] int failures() const noexcept {
        return failures_;
    }

private:
    int failures_{0};
};

/// Provides deterministic append/flush behavior and can inject one durable-write failure.
class MemoryJournal final : public forge::core::ITransactionJournal {
public:
    /// Appends a copy of the supplied record unless append failure was requested.
    [[nodiscard]] forge::core::Result<void> append(
        const forge::core::JournalEntry& entry) override {
        if (fail_append_) {
            return forge::core::Result<void>::failure(
                forge::core::Error{forge::core::ErrorCode::IoError, "test.journal", "injected append failure"});
        }
        entries_.push_back(entry);
        return forge::core::Result<void>::success();
    }

    /// Simulates a durable flush and optionally fails on the selected call.
    [[nodiscard]] forge::core::Result<void> flush() override {
        ++flush_count_;
        if (flush_count_ == fail_flush_at_) {
            return forge::core::Result<void>::failure(
                forge::core::Error{forge::core::ErrorCode::IoError, "test.journal", "injected flush failure"});
        }
        return forge::core::Result<void>::success();
    }

    /// Returns a stable copy of all journal records in append order.
    [[nodiscard]] forge::core::Result<std::vector<forge::core::JournalEntry>> read_all() const override {
        return forge::core::Result<std::vector<forge::core::JournalEntry>>::success(entries_);
    }

    /// Configures the flush call that should fail; zero disables injection.
    void fail_flush_on(std::size_t call) noexcept {
        fail_flush_at_ = call;
    }

    /// Configures all append calls to fail.
    void fail_append(bool fail) noexcept {
        fail_append_ = fail;
    }

    /// Exposes the current append-order records for focused assertions.
    [[nodiscard]] const std::vector<forge::core::JournalEntry>& entries() const noexcept {
        return entries_;
    }

private:
    std::vector<forge::core::JournalEntry> entries_;
    std::size_t flush_count_{0};
    std::size_t fail_flush_at_{0};
    bool fail_append_{false};
};

/// Implements a small reversible command used to verify transaction ordering and rollback.
class CounterCommand final : public forge::core::ICommand {
public:
    /// Binds the command to shared test state and an optional injected execution failure.
    CounterCommand(int& state, int delta, std::vector<int>& rollback_order, bool fail_execute = false, bool fail_rollback = false)
        : state_(state), delta_(delta), rollback_order_(rollback_order),
          fail_execute_(fail_execute), fail_rollback_(fail_rollback) {}

    /// Returns the stable command type used in journal records.
    [[nodiscard]] std::string_view command_type() const noexcept override {
        return "test.counter";
    }

    /// Returns the version of the test command payload.
    [[nodiscard]] std::uint32_t schema_version() const noexcept override {
        return 1;
    }

    /// Validates that the command has a non-zero delta.
    [[nodiscard]] forge::core::Result<void> validate() const override {
        if (delta_ == 0) {
            return forge::core::Result<void>::failure(
                forge::core::Error{forge::core::ErrorCode::InvalidArgument, "test.command", "zero delta"});
        }
        return forge::core::Result<void>::success();
    }

    /// Serializes the command delta as its compact versioned payload.
    [[nodiscard]] forge::core::Result<std::vector<std::uint8_t>> serialize_payload() const override {
        return forge::core::Result<std::vector<std::uint8_t>>::success(
            {static_cast<std::uint8_t>(delta_)});
    }

    /// Marks the command as prepared without mutating the shared counter.
    [[nodiscard]] forge::core::Result<void> prepare() override {
        prior_state_ = state_;
        return forge::core::Result<void>::success();
    }

    /// Serializes the pre-transaction counter value as rollback metadata.
    [[nodiscard]] forge::core::Result<std::vector<std::uint8_t>> serialize_rollback_data() const override {
        return forge::core::Result<std::vector<std::uint8_t>>::success(
            {static_cast<std::uint8_t>(prior_state_)});
    }

    /// Applies the delta or returns an injected failure without partial mutation.
    [[nodiscard]] forge::core::Result<void> execute() override {
        if (fail_execute_) {
            return forge::core::Result<void>::failure(
                forge::core::Error{forge::core::ErrorCode::IoError, "test.command", "injected execute failure"});
        }
        state_ += delta_;
        applied_ = true;
        return forge::core::Result<void>::success();
    }

    /// Reverses an applied delta and releases prepared state.
    [[nodiscard]] forge::core::Result<void> rollback() noexcept override {
        rollback_order_.push_back(delta_);
        if (fail_rollback_) {
            return forge::core::Result<void>::failure(
                forge::core::Error{forge::core::ErrorCode::IoError, "test.command", "injected rollback failure"});
        }
        if (applied_) {
            state_ -= delta_;
            applied_ = false;
        }
        return forge::core::Result<void>::success();
    }

private:
    int& state_;
    int delta_;
    std::vector<int>& rollback_order_;
    bool fail_execute_{false};
    bool fail_rollback_{false};
    bool applied_{false};
    int prior_state_{0};
};

/// Verifies successful command execution and a terminal committed journal record.
void test_success(TestContext& context) {
    MemoryJournal journal;
    forge::core::TransactionManager manager(journal);
    int state = 0;
    std::vector<int> rollback_order;
    CounterCommand first(state, 2, rollback_order);
    CounterCommand second(state, 3, rollback_order);

    const auto result = manager.execute({&first, &second});
    context.expect(result.has_value(), "A valid command batch commits successfully.");
    context.expect(state == 5, "Committed commands apply their state changes in order.");
    context.expect(!manager.is_active(), "The manager releases its active state after commit.");

    const auto records = journal.read_all();
    context.expect(records.has_value() && records.value().size() == 7,
                   "A successful batch writes start, prepare, apply and commit records.");
    if (records && !records.value().empty()) {
        context.expect(records.value().back().event == forge::core::JournalEvent::TransactionCommitted,
                       "The successful journal ends with TransactionCommitted.");
        context.expect(records.value()[1].command_payload == std::vector<std::uint8_t>{2} &&
                           records.value()[1].rollback_data == std::vector<std::uint8_t>{0},
                       "Prepared journal entries retain versioned command and rollback payload bytes.");
        for (std::size_t index = 0; index < records.value().size(); ++index) {
            context.expect(records.value()[index].sequence == index + 1,
                           "Journal sequence numbers increase without gaps on success.");
        }
    }
}

/// Verifies that an execution failure rolls every prepared command back in reverse order.
void test_reverse_rollback(TestContext& context) {
    MemoryJournal journal;
    forge::core::TransactionManager manager(journal);
    int state = 0;
    std::vector<int> rollback_order;
    CounterCommand first(state, 1, rollback_order);
    CounterCommand second(state, 2, rollback_order, true);

    const auto result = manager.execute({&first, &second});
    context.expect(!result.has_value() && result.error().code == forge::core::ErrorCode::IoError,
                   "The original command failure is returned after a successful rollback.");
    context.expect(state == 0, "Rollback restores all applied state changes.");
    context.expect(rollback_order == std::vector<int>{2, 1},
                   "Prepared commands roll back in reverse preparation order.");
    context.expect(journal.entries().back().event == forge::core::JournalEvent::TransactionRolledBack,
                   "A successful rollback writes TransactionRolledBack.");
}

/// Verifies that a journal flush failure after mutation triggers the same rollback path.
void test_journal_failure(TestContext& context) {
    MemoryJournal journal;
    journal.fail_flush_on(5);
    forge::core::TransactionManager manager(journal);
    int state = 0;
    std::vector<int> rollback_order;
    CounterCommand first(state, 7, rollback_order);
    CounterCommand second(state, 9, rollback_order);

    const auto result = manager.execute({&first, &second});
    context.expect(!result.has_value() && result.error().code == forge::core::ErrorCode::IoError,
                   "A journal durability failure aborts the transaction.");
    context.expect(state == 0, "A failed journal flush after an applied command restores state.");
    context.expect(rollback_order == std::vector<int>{9, 7},
                   "Journal failure rolls every prepared command back in reverse order.");
    context.expect(journal.entries().back().event == forge::core::JournalEvent::TransactionRolledBack,
                   "The rollback terminal record follows a transient journal flush failure.");
    for (std::size_t index = 1; index < journal.entries().size(); ++index) {
        context.expect(journal.entries()[index].sequence > journal.entries()[index - 1].sequence,
                       "Journal append sequence remains increasing after a failed flush.");
    }
}


/// Verifies rollback failures are surfaced as incomplete transactions rather than hidden.
void test_rollback_failure(TestContext& context) {
    MemoryJournal journal;
    forge::core::TransactionManager manager(journal);
    int state = 0;
    std::vector<int> rollback_order;
    CounterCommand first(state, 4, rollback_order, false, true);
    CounterCommand second(state, 5, rollback_order, true);

    const auto result = manager.execute({&first, &second});
    context.expect(!result.has_value() &&
                       result.error().code == forge::core::ErrorCode::InternalError,
                   "A rollback failure is elevated to an incomplete-transaction error.");
    context.expect(state == 4,
                   "A failed rollback is not falsely reported as fully restored.");
    context.expect(journal.entries().back().event ==
                       forge::core::JournalEvent::TransactionRollbackFailed,
                   "A rollback failure writes TransactionRollbackFailed.");
    context.expect(manager.is_indeterminate(),
                   "An incomplete rollback blocks further transactions pending recovery.");
}

/// Verifies a nested transaction is rejected while the outer transaction owns the manager.
void test_reentrant_transaction(TestContext& context) {
    MemoryJournal journal;
    forge::core::TransactionManager manager(journal);
    class ReentrantCommand final : public forge::core::ICommand {
    public:
        ReentrantCommand(forge::core::TransactionManager& manager, int& nested_code)
            : manager_(manager), nested_code_(nested_code) {}
        [[nodiscard]] std::string_view command_type() const noexcept override { return "test.reentrant"; }
        [[nodiscard]] std::uint32_t schema_version() const noexcept override { return 1; }
        [[nodiscard]] forge::core::Result<void> validate() const override {
            return forge::core::Result<void>::success();
        }
        [[nodiscard]] forge::core::Result<std::vector<std::uint8_t>> serialize_payload() const override {
            return forge::core::Result<std::vector<std::uint8_t>>::success({});
        }
        [[nodiscard]] forge::core::Result<void> prepare() override {
            return forge::core::Result<void>::success();
        }
        [[nodiscard]] forge::core::Result<std::vector<std::uint8_t>> serialize_rollback_data() const override {
            return forge::core::Result<std::vector<std::uint8_t>>::success({});
        }
        [[nodiscard]] forge::core::Result<void> execute() override {
            const auto nested = manager_.execute({});
            nested_code_ = nested ? 0 : static_cast<int>(nested.error().code);
            return forge::core::Result<void>::success();
        }
        [[nodiscard]] forge::core::Result<void> rollback() noexcept override {
            return forge::core::Result<void>::success();
        }
    private:
        forge::core::TransactionManager& manager_;
        int& nested_code_;
    };

    int nested_code = 0;
    ReentrantCommand command(manager, nested_code);
    const auto result = manager.execute({&command});
    context.expect(result.has_value(), "The outer transaction completes after a rejected nested request.");
    context.expect(nested_code == static_cast<int>(forge::core::ErrorCode::InvalidState),
                   "A nested transaction receives InvalidState while the manager is active.");
    context.expect(!manager.is_active(), "The manager releases its active state after reentrant execution.");
}


/// Verifies an appended but unflushed commit marker is treated as indeterminate, never rolled back.
void test_commit_flush_indeterminate(TestContext& context) {
    MemoryJournal journal;
    journal.fail_flush_on(7);
    forge::core::TransactionManager manager(journal);
    int state = 0;
    std::vector<int> rollback_order;
    CounterCommand first(state, 2, rollback_order);
    CounterCommand second(state, 3, rollback_order);

    const auto result = manager.execute({&first, &second});
    context.expect(!result.has_value() && result.error().code == forge::core::ErrorCode::IoError,
                   "A failed commit-marker flush reports an I/O failure.");
    context.expect(state == 5 && rollback_order.empty(),
                   "An uncertain commit is not rolled back after its marker was appended.");
    context.expect(manager.is_indeterminate(),
                   "The manager exposes an indeterminate state that requires journal recovery.");
    context.expect(journal.entries().back().event ==
                       forge::core::JournalEvent::TransactionCommitted,
                   "The uncertain journal ends with the appended commit marker, not contradictory rollback records.");

    const auto blocked = manager.execute({&first});
    context.expect(!blocked.has_value() &&
                       blocked.error().code == forge::core::ErrorCode::InvalidState,
                   "The manager rejects further work until the uncertain commit is recovered.");
}

/// Verifies invalid batches are rejected before journaling or command preparation.
void test_validation_and_limits(TestContext& context) {
    MemoryJournal journal;
    forge::core::TransactionManager manager(journal, 1);
    int state = 0;
    std::vector<int> rollback_order;
    CounterCommand first(state, 1, rollback_order);
    CounterCommand second(state, 2, rollback_order);

    const auto too_many = manager.execute({&first, &second});
    context.expect(!too_many.has_value() &&
                       too_many.error().code == forge::core::ErrorCode::ResourceExhausted,
                   "The manager rejects batches over its configured command limit.");
    const auto empty = manager.execute({});
    context.expect(!empty.has_value() && empty.error().code == forge::core::ErrorCode::InvalidArgument,
                   "The manager rejects an empty transaction.");
    context.expect(journal.entries().empty() && state == 0,
                   "Invalid batches do not write journal records or mutate command state.");
}

} // namespace

/// Runs the isolated transaction suite and returns non-zero when an assertion fails.
int main() {
    TestContext context;
    test_success(context);
    test_reverse_rollback(context);
    test_journal_failure(context);
    test_rollback_failure(context);
    test_commit_flush_indeterminate(context);
    test_reentrant_transaction(context);
    test_validation_and_limits(context);

    if (context.failures() != 0) {
        std::cerr << "Project Forge transaction tests failed: " << context.failures() << '\n';
        return 1;
    }

    std::cout << "Project Forge transaction tests: PASS\n";
    return 0;
}
