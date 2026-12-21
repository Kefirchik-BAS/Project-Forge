#include <forge/core/lifecycle.hpp>
#include <forge/core/logger.hpp>
#include <forge/core/result.hpp>
#include <forge/core/uuid.hpp>

#include <forge/platform/clock.hpp>

#include <chrono>
#include <cstdint>
#include <iostream>
#include <stdexcept>
#include <string>
#include <string_view>
#include <vector>

namespace {

/// Tracks assertion failures and prints a stable message for each failed Core unit test.
class TestContext {
public:
    /// Records a failed assertion without aborting the remaining independent test cases.
    void expect(bool condition, std::string_view description) {
        if (!condition) {
            ++failures_;
            std::cerr << "FAILED: " << description << '\n';
        }
    }

    /// Returns the number of failed assertions collected by this test process.
    [[nodiscard]] int failures() const noexcept {
        return failures_;
    }

private:
    int failures_{0};
};

/// Supplies deterministic monotonic timestamps to logger tests without depending on wall time.
class FakeClock final : public forge::platform::IMonotonicClock {
public:
    /// Advances the fake clock by one millisecond and returns the resulting timestamp.
    [[nodiscard]] TimePoint now() const noexcept override {
        ++tick_;
        return TimePoint{} + std::chrono::milliseconds(tick_);
    }

private:
    mutable std::int64_t tick_{0};
};

/// Verifies success and failure access rules for the dependency-free Result value type.
void test_result(TestContext& context) {
    const auto success = forge::core::Result<int>::success(42);
    context.expect(success.has_value(), "Result<int> reports successful state.");
    context.expect(success.value() == 42, "Result<int> retains its successful value.");

    const auto failure = forge::core::Result<int>::failure(
        forge::core::Error{forge::core::ErrorCode::NotFound, "test", "missing"});
    context.expect(!failure.has_value(), "Result<int> reports failed state.");
    context.expect(failure.error().code == forge::core::ErrorCode::NotFound,
                   "Result<int> retains its typed error.");

    const auto void_success = forge::core::Result<void>::success();
    context.expect(void_success.has_value(), "Result<void> represents successful completion.");
}

/// Verifies canonical UUID parsing, lowercase formatting, malformed input rejection and nil identity.
void test_uuid(TestContext& context) {
    constexpr std::string_view canonical = "11111111-2222-4333-8444-555555555555";
    const auto parsed = forge::core::Uuid::parse(canonical);
    context.expect(parsed.has_value(), "Uuid accepts a canonical hexadecimal representation.");
    if (parsed) {
        context.expect(parsed.value().to_string() == canonical,
                       "Uuid formatting preserves canonical byte and group order.");
        context.expect(!parsed.value().is_nil(), "Non-zero UUID is not nil.");
    }

    const auto uppercase = forge::core::Uuid::parse("AAAAAAAA-BBBB-4CCC-8DDD-EEEEEEEEEEEE");
    context.expect(uppercase.has_value(), "Uuid accepts uppercase hexadecimal input.");
    if (uppercase) {
        context.expect(uppercase.value().to_string() == "aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee",
                       "Uuid output is normalized to lowercase.");
    }

    context.expect(!forge::core::Uuid::parse("not-a-uuid").has_value(),
                   "Uuid rejects malformed strings.");
    context.expect(forge::core::Uuid::nil().is_nil(), "Uuid::nil returns the all-zero value.");
    context.expect(forge::core::Uuid::nil().to_string() == "00000000-0000-0000-0000-000000000000",
                   "Nil UUID formats to the canonical all-zero string.");
}

/// Verifies lifecycle startup order, reverse shutdown order and idempotent shutdown.
void test_lifecycle_success(TestContext& context) {
    forge::core::LifecycleManager lifecycle;
    std::vector<std::string> calls;

    const auto first = lifecycle.add_step({
        "first",
        [&calls]() {
            calls.push_back("initialize-first");
            return forge::core::Result<void>::success();
        },
        [&calls]() {
            calls.push_back("shutdown-first");
        }
    });
    const auto second = lifecycle.add_step({
        "second",
        [&calls]() {
            calls.push_back("initialize-second");
            return forge::core::Result<void>::success();
        },
        [&calls]() {
            calls.push_back("shutdown-second");
        }
    });

    context.expect(first.has_value() && second.has_value(), "Lifecycle accepts valid unique steps.");
    context.expect(lifecycle.initialize().has_value(), "Lifecycle initializes all registered steps.");
    context.expect(lifecycle.state() == forge::core::LifecycleState::Initialized,
                   "Lifecycle enters Initialized after all steps succeed.");
    context.expect(lifecycle.shutdown().has_value(), "Lifecycle shuts down successfully.");
    context.expect(lifecycle.shutdown().has_value(), "Lifecycle shutdown is idempotent.");
    context.expect(lifecycle.state() == forge::core::LifecycleState::Shutdown,
                   "Lifecycle ends in Shutdown.");

    const std::vector<std::string> expected{
        "initialize-first",
        "initialize-second",
        "shutdown-second",
        "shutdown-first"
    };
    context.expect(calls == expected, "Lifecycle shuts down completed steps in reverse order.");
}

/// Verifies that failed initialization rolls back completed steps and records the failed state.
void test_lifecycle_rollback(TestContext& context) {
    forge::core::LifecycleManager lifecycle;
    std::vector<std::string> calls;

    const auto first = lifecycle.add_step({
        "resource",
        [&calls]() {
            calls.push_back("initialize-resource");
            return forge::core::Result<void>::success();
        },
        [&calls]() {
            calls.push_back("rollback-resource");
        }
    });
    const auto second = lifecycle.add_step({
        "failing-resource",
        [&calls]() {
            calls.push_back("initialize-failing-resource");
            return forge::core::Result<void>::failure(
                forge::core::Error{forge::core::ErrorCode::IoError, "test", "simulated failure"});
        },
        [&calls]() {
            calls.push_back("shutdown-failing-resource");
        }
    });

    context.expect(first.has_value() && second.has_value(), "Lifecycle registers rollback test steps.");
    const auto initialized = lifecycle.initialize();
    context.expect(!initialized.has_value(), "Lifecycle returns the initializer failure.");
    context.expect(initialized.error().code == forge::core::ErrorCode::IoError,
                   "Lifecycle preserves the original initializer error code.");
    context.expect(lifecycle.state() == forge::core::LifecycleState::Failed,
                   "Lifecycle enters Failed after initialization rollback.");
    context.expect(lifecycle.shutdown().has_value(), "Shutdown after a clean rollback succeeds.");

    const std::vector<std::string> expected{
        "initialize-resource",
        "initialize-failing-resource",
        "rollback-resource"
    };
    context.expect(calls == expected, "Lifecycle rolls back only completed steps in reverse order.");
}

/// Verifies that cleanup exceptions are retained as diagnostics and do not stop remaining rollback.
void test_lifecycle_cleanup_failure(TestContext& context) {
    forge::core::LifecycleManager lifecycle;
    const auto first = lifecycle.add_step({
        "throwing-cleanup",
        []() {
            return forge::core::Result<void>::success();
        },
        []() {
            throw std::runtime_error("simulated cleanup failure");
        }
    });
    const auto second = lifecycle.add_step({
        "failed-initializer",
        []() {
            return forge::core::Result<void>::failure(
                forge::core::Error{forge::core::ErrorCode::IoError, "test", "simulated init failure"});
        },
        []() {}
    });

    context.expect(first.has_value() && second.has_value(), "Lifecycle accepts cleanup-failure test steps.");
    context.expect(!lifecycle.initialize().has_value(), "Lifecycle preserves the initialization failure.");
    const auto failures = lifecycle.cleanup_failures();
    context.expect(failures.size() == 1 && failures[0] == "throwing-cleanup",
                   "Lifecycle records the name of a cleanup callback that throws.");
    context.expect(!lifecycle.shutdown().has_value(),
                   "Shutdown reports a cleanup failure left by initialization rollback.");
    context.expect(lifecycle.state() == forge::core::LifecycleState::Shutdown,
                   "Lifecycle reaches Shutdown even when cleanup reports an error.");
    context.expect(!lifecycle.shutdown().has_value(),
                   "Repeated shutdown preserves the recorded cleanup failure.");
}

/// Verifies bounded log retention, dropped-record accounting and monotonic timestamps.
void test_logger(TestContext& context) {
    FakeClock clock;
    forge::core::Logger logger(clock, 2);

    logger.write(forge::core::LogLevel::Info, "core", "event.one", "first");
    logger.write(forge::core::LogLevel::Warning, "core", "event.two", "second");
    logger.write(forge::core::LogLevel::Error, "core", "event.three", "third");

    const auto records = logger.snapshot();
    context.expect(records.size() == 2, "Logger retains no more than its configured capacity.");
    context.expect(logger.dropped_count() == 1, "Logger counts records discarded at capacity.");
    if (records.size() == 2) {
        context.expect(records[0].event_code == "event.two" && records[1].event_code == "event.three",
                       "Logger drops the oldest record when full.");
        context.expect(records[0].timestamp <= records[1].timestamp,
                       "Logger inserts records in monotonic timestamp order.");
    }

    logger.clear();
    context.expect(logger.snapshot().empty(), "Logger clear removes retained records.");
    context.expect(logger.dropped_count() == 0, "Logger clear resets dropped-record accounting.");

    forge::core::Logger bounded_logger(clock, 1);
    bounded_logger.write(
        forge::core::LogLevel::Info,
        "core",
        "event.large",
        std::string(20 * 1024, 'x'));
    const auto bounded_records = bounded_logger.snapshot();
    context.expect(bounded_records.size() == 1, "Logger retains the bounded large-message record.");
    if (!bounded_records.empty()) {
        context.expect(bounded_records[0].truncated, "Logger marks oversized text as truncated.");
        context.expect(bounded_records[0].message.size() == 16 * 1024,
                       "Logger caps retained message text at the configured maximum.");
    }
}

/// Runs the dependency-free Core unit suite and returns a non-zero code when any assertion fails.
int run_core_tests() {
    TestContext context;
    test_result(context);
    test_uuid(context);
    test_lifecycle_success(context);
    test_lifecycle_rollback(context);
    test_lifecycle_cleanup_failure(context);
    test_logger(context);

    if (context.failures() != 0) {
        std::cerr << "Project Forge Core unit tests failed: " << context.failures() << '\n';
        return 1;
    }

    std::cout << "Project Forge Core unit tests: PASS\n";
    return 0;
}

} // namespace

/// Executes the Core unit suite as a CTest process.
int main() {
    return run_core_tests();
}
