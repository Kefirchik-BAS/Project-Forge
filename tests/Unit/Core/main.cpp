#include <forge/core/event_bus.hpp>
#include <forge/core/lifecycle.hpp>
#include <forge/core/memory.hpp>
#include <forge/core/logger.hpp>
#include <forge/core/result.hpp>
#include <forge/core/uuid.hpp>

#include <forge/platform/clock.hpp>

#include <chrono>
#include <condition_variable>
#include <cstdint>
#include <iostream>
#include <mutex>
#include <stdexcept>
#include <string>
#include <string_view>
#include <thread>
#include <vector>

struct TestEvent {
    int value;
};

namespace forge::core {

/// Declares the stable name and version used by EventBus for the unit-test event.
template <>
struct EventTraits<TestEvent> {
    static constexpr std::string_view type_name{"test.event"};
    static constexpr std::uint32_t version{1};
};

} // namespace forge::core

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

/// Verifies typed subscription, handler isolation, reentrancy protection and bounded async delivery.
void test_event_bus(TestContext& context) {
    FakeClock clock;
    forge::core::Logger logger(clock);

    forge::core::EventBus bus(logger, 2);
    std::vector<int> delivered;
    auto first = bus.subscribe<TestEvent>([&delivered](const TestEvent& event) {
        delivered.push_back(event.value);
    });
    auto noncritical = bus.subscribe<TestEvent>([](const TestEvent&) {
        throw std::runtime_error("noncritical handler failure");
    });
    auto second = bus.subscribe<TestEvent>([&delivered](const TestEvent& event) {
        delivered.push_back(event.value * 10);
    });

    context.expect(first.has_value() && noncritical.has_value() && second.has_value(),
                   "EventBus registers typed subscriptions.");
    context.expect(first.value().active(), "EventBus subscription token reports active ownership.");

    const auto published = bus.publish(TestEvent{3});
    context.expect(published.has_value(), "Noncritical handler exceptions do not fail synchronous publish.");
    context.expect(delivered == std::vector<int>{3, 30},
                   "EventBus continues dispatch after a noncritical handler throws.");
    const auto logged = logger.snapshot();
    context.expect(!logged.empty() && logged.back().event_code == "event.handler_exception",
                   "EventBus reports handler exceptions through the injected logger.");

    first.value().reset();
    delivered.clear();
    context.expect(bus.publish(TestEvent{4}).has_value(), "EventBus publishes after subscription removal.");
    context.expect(delivered == std::vector<int>{40},
                   "Resetting a subscription token removes only its own handler.");

    forge::core::EventBus critical_bus(logger, 2);
    bool handler_after_critical_failure_ran = false;
    auto critical = critical_bus.subscribe<TestEvent>(
        [](const TestEvent&) {
            throw std::runtime_error("critical handler failure");
        },
        true);
    auto after_critical = critical_bus.subscribe<TestEvent>(
        [&handler_after_critical_failure_ran](const TestEvent&) {
            handler_after_critical_failure_ran = true;
        });
    const auto critical_result = critical_bus.publish(TestEvent{5});
    context.expect(critical.has_value() && after_critical.has_value(),
                   "EventBus registers critical and ordinary subscribers.");
    context.expect(!critical_result.has_value(),
                   "A critical handler exception is returned as a typed failure.");
    context.expect(handler_after_critical_failure_ran,
                   "A critical handler failure does not prevent remaining subscribers from running.");

    forge::core::EventBus reentrant_bus(logger, 2);
    bool nested_dispatch_rejected = false;
    auto reentrant = reentrant_bus.subscribe<TestEvent>(
        [&reentrant_bus, &nested_dispatch_rejected](const TestEvent& event) {
            nested_dispatch_rejected = !reentrant_bus.publish(event).has_value();
        });
    context.expect(reentrant.has_value(), "EventBus registers a reentrancy test subscriber.");
    context.expect(reentrant_bus.publish(TestEvent{6}).has_value(),
                   "Outer event dispatch remains successful when nested dispatch is rejected.");
    context.expect(nested_dispatch_rejected, "EventBus rejects reentrant synchronous dispatch.");

    forge::core::EventBus async_bus(logger, 2);
    std::vector<int> async_delivered;
    auto async_subscription = async_bus.subscribe<TestEvent>(
        [&async_delivered](const TestEvent& event) {
            async_delivered.push_back(event.value);
        });
    context.expect(async_subscription.has_value(), "EventBus registers an async delivery subscriber.");
    context.expect(async_bus.enqueue(TestEvent{7}).has_value(), "EventBus queues the first async event.");
    context.expect(async_bus.enqueue(TestEvent{8}).has_value(), "EventBus queues the second async event.");
    const auto overflow = async_bus.enqueue(TestEvent{9});
    context.expect(!overflow.has_value() && overflow.error().code == forge::core::ErrorCode::QueueFull,
                   "EventBus rejects async events when the bounded queue is full.");
    context.expect(async_bus.pending_async_count() == 2, "EventBus reports its queued event count.");

    const auto one_drained = async_bus.drain(1);
    context.expect(one_drained.has_value() && one_drained.value() == 1,
                   "EventBus drains no more than the requested event count.");
    context.expect(async_delivered == std::vector<int>{7},
                   "EventBus preserves FIFO order when draining one event.");
    const auto rest_drained = async_bus.drain(10);
    context.expect(rest_drained.has_value() && rest_drained.value() == 1,
                   "EventBus drains the remaining queued event.");
    context.expect(async_delivered == std::vector<int>{7, 8},
                   "EventBus preserves FIFO order across multiple drain calls.");
}

/// Verifies that a competing drain cannot remove a later FIFO item while an earlier callback is active.
void test_event_bus_concurrent_drain(TestContext& context) {
    FakeClock clock;
    forge::core::Logger logger(clock);
    forge::core::EventBus bus(logger, 4);

    std::mutex gate_mutex;
    std::condition_variable gate_changed;
    bool first_callback_entered = false;
    bool second_drain_started = false;
    bool release_first_callback = false;

    std::mutex delivered_mutex;
    std::vector<int> delivered;
    auto subscription = bus.subscribe<TestEvent>(
        [&](const TestEvent& event) {
            if (event.value == 1) {
                std::unique_lock<std::mutex> lock(gate_mutex);
                first_callback_entered = true;
                gate_changed.notify_all();
                gate_changed.wait(lock, [&release_first_callback]() {
                    return release_first_callback;
                });
            }

            std::lock_guard<std::mutex> lock(delivered_mutex);
            delivered.push_back(event.value);
        });
    context.expect(subscription.has_value(), "EventBus registers a concurrent-drain subscriber.");
    context.expect(bus.enqueue(TestEvent{1}).has_value(), "EventBus queues the first concurrency-test event.");
    context.expect(bus.enqueue(TestEvent{2}).has_value(), "EventBus queues the second concurrency-test event.");

    bool first_drain_succeeded = false;
    bool second_drain_succeeded = false;
    std::thread first_drain([&]() {
        const auto result = bus.drain(1);
        first_drain_succeeded = result.has_value() && result.value() == 1;
    });

    {
        std::unique_lock<std::mutex> lock(gate_mutex);
        gate_changed.wait(lock, [&first_callback_entered]() {
            return first_callback_entered;
        });
    }

    std::thread second_drain([&]() {
        {
            std::lock_guard<std::mutex> lock(gate_mutex);
            second_drain_started = true;
        }
        gate_changed.notify_all();
        const auto result = bus.drain(1);
        second_drain_succeeded = result.has_value() && result.value() == 1;
    });

    {
        std::unique_lock<std::mutex> lock(gate_mutex);
        gate_changed.wait(lock, [&second_drain_started]() {
            return second_drain_started;
        });
    }

    // Without drain serialization, the competing consumer removes event 2 while event 1 is active.
    bool later_event_popped_early = false;
    const auto observation_deadline = std::chrono::steady_clock::now() + std::chrono::milliseconds(150);
    while (std::chrono::steady_clock::now() < observation_deadline) {
        if (bus.pending_async_count() == 0) {
            later_event_popped_early = true;
            break;
        }
        std::this_thread::yield();
    }

    {
        std::lock_guard<std::mutex> lock(gate_mutex);
        release_first_callback = true;
    }
    gate_changed.notify_all();

    first_drain.join();
    second_drain.join();

    context.expect(!later_event_popped_early,
                   "A competing drain cannot pop a later event while the first callback is active.");
    context.expect(first_drain_succeeded && second_drain_succeeded,
                   "Both serialized drain callers process exactly one queued event.");
    context.expect(delivered == std::vector<int>{1, 2},
                   "Concurrent drain callers preserve the queued FIFO delivery order.");
}

/// Verifies aligned heap allocation, per-tag accounting and rejection of invalid ownership requests.
void test_memory_allocator(TestContext& context) {
    forge::core::HeapAllocator allocator;
    auto allocation = allocator.allocate(64, 64, forge::core::MemoryTag::Core);
    context.expect(allocation.has_value(), "HeapAllocator creates a valid aligned allocation.");

    if (allocation) {
        void* pointer = allocation.value();
        const auto address = reinterpret_cast<std::uintptr_t>(pointer);
        context.expect(address % 64 == 0, "HeapAllocator honors the requested alignment.");

        const auto allocated_stats = allocator.stats();
        context.expect(allocated_stats.active_bytes == 64,
                       "HeapAllocator tracks active bytes.");
        context.expect(allocated_stats.by_tag[static_cast<std::size_t>(forge::core::MemoryTag::Core)].active_bytes == 64,
                       "HeapAllocator tracks bytes by memory tag.");
        context.expect(allocated_stats.peak_bytes == 64,
                       "HeapAllocator records peak active bytes.");

        context.expect(allocator.deallocate(pointer).has_value(),
                       "HeapAllocator releases a pointer it owns.");
        context.expect(!allocator.deallocate(pointer).has_value(),
                       "HeapAllocator rejects a repeated release.");
        const auto released_stats = allocator.stats();
        context.expect(released_stats.active_bytes == 0,
                       "HeapAllocator returns active bytes to zero after release.");
        context.expect(released_stats.allocation_count == 1,
                       "HeapAllocator retains its successful allocation count.");
    }

    const auto zero_size = allocator.allocate(0, 16, forge::core::MemoryTag::Core);
    const auto invalid_alignment = allocator.allocate(16, 3, forge::core::MemoryTag::Core);
    const auto invalid_tag = allocator.allocate(16, 16, forge::core::MemoryTag::Count);
    const auto null_release = allocator.deallocate(nullptr);
    context.expect(!zero_size.has_value(), "HeapAllocator rejects zero-byte requests.");
    context.expect(!invalid_alignment.has_value(), "HeapAllocator rejects non-power-of-two alignment.");
    context.expect(!invalid_tag.has_value(), "HeapAllocator rejects unknown memory tags.");
    context.expect(!null_release.has_value(), "HeapAllocator rejects null-pointer release.");
    context.expect(allocator.stats().failed_allocation_count == 3,
                   "HeapAllocator counts failed allocation requests.");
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
    test_event_bus(context);
    test_event_bus_concurrent_drain(context);
    test_memory_allocator(context);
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
