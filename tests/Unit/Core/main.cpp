#include <forge/core/event_bus.hpp>
#include <forge/core/lifecycle.hpp>
#include <forge/core/job_system.hpp>
#include <forge/core/memory.hpp>
#include <forge/core/logger.hpp>
#include <forge/core/result.hpp>
#include <forge/core/uuid.hpp>
#include <forge/core/time.hpp>

#include <forge/platform/clock.hpp>

#include <atomic>
#include <chrono>
#include <cmath>
#include <condition_variable>
#include <cstdint>
#include <iostream>
#include <limits>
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

    const forge::core::Uuid generated_first = forge::core::Uuid::generate_v7();
    const forge::core::Uuid generated_second = forge::core::Uuid::generate_v7();
    context.expect(!generated_first.is_nil() && generated_first != generated_second,
                   "UUIDv7 generation returns distinct non-nil identifiers.");
    context.expect((generated_first.bytes()[6] >> 4U) == 7 &&
                       (generated_first.bytes()[8] >> 6U) == 2,
                   "UUIDv7 generation sets the RFC version and variant bits.");
    const auto generated_round_trip = forge::core::Uuid::parse(generated_first.to_string());
    context.expect(generated_round_trip.has_value() && generated_round_trip.value() == generated_first,
                   "Generated UUIDv7 values round-trip through canonical formatting.");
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


/// Verifies fixed-capacity arena alignment, accounting, exhaustion and reset semantics.
void test_arena_allocator(TestContext& context) {
    auto invalid_capacity = forge::core::ArenaAllocator::create(0, 64);
    auto invalid_maximum_alignment = forge::core::ArenaAllocator::create(128, 3);
    context.expect(!invalid_capacity.has_value() &&
                   invalid_capacity.error().code == forge::core::ErrorCode::InvalidArgument,
                   "ArenaAllocator rejects a zero-byte backing capacity.");
    context.expect(!invalid_maximum_alignment.has_value() &&
                   invalid_maximum_alignment.error().code == forge::core::ErrorCode::InvalidArgument,
                   "ArenaAllocator rejects a non-power-of-two maximum alignment.");

    auto created = forge::core::ArenaAllocator::create(256, 64);
    context.expect(created.has_value(), "ArenaAllocator creates a fixed-capacity aligned backing buffer.");
    if (!created) {
        return;
    }

    auto& arena = *created.value();
    context.expect(arena.capacity() == 256, "ArenaAllocator reports its immutable backing capacity.");

    auto first = arena.allocate(13, 16, forge::core::MemoryTag::Core);
    auto second = arena.allocate(24, 32, forge::core::MemoryTag::Temporary);
    context.expect(first.has_value() && second.has_value(),
                   "ArenaAllocator accepts valid requests within its capacity.");
    if (first && second) {
        context.expect(reinterpret_cast<std::uintptr_t>(first.value()) % 16 == 0,
                       "ArenaAllocator honors the first requested alignment.");
        context.expect(reinterpret_cast<std::uintptr_t>(second.value()) % 32 == 0,
                       "ArenaAllocator honors alignment after an unaligned-sized allocation.");
        context.expect(first.value() != second.value(),
                       "ArenaAllocator returns distinct storage for consecutive allocations.");
    }

    const auto allocated = arena.stats();
    context.expect(allocated.active_bytes == 37,
                   "ArenaAllocator accounts requested bytes without counting alignment padding.");
    context.expect(allocated.allocation_count == 2,
                   "ArenaAllocator counts successful allocations.");
    context.expect(allocated.by_tag[static_cast<std::size_t>(forge::core::MemoryTag::Core)].active_bytes == 13,
                   "ArenaAllocator tracks active bytes for the Core tag.");
    context.expect(allocated.by_tag[static_cast<std::size_t>(forge::core::MemoryTag::Temporary)].active_bytes == 24,
                   "ArenaAllocator tracks active bytes for the Temporary tag.");
    context.expect(arena.used() >= allocated.active_bytes,
                   "ArenaAllocator used cursor includes alignment padding.");

    const auto individual_release = first ? arena.deallocate(first.value())
                                          : forge::core::Result<void>::failure(
                                                forge::core::Error{forge::core::ErrorCode::NotFound,
                                                                   "test", "allocation unavailable"});
    context.expect(!individual_release.has_value() &&
                   individual_release.error().code == forge::core::ErrorCode::Unsupported,
                   "ArenaAllocator rejects individual deallocation explicitly.");

    const auto zero_size = arena.allocate(0, 16, forge::core::MemoryTag::Core);
    const auto invalid_alignment = arena.allocate(8, 3, forge::core::MemoryTag::Core);
    const auto unsupported_alignment = arena.allocate(8, 128, forge::core::MemoryTag::Core);
    const auto invalid_tag = arena.allocate(8, 16, forge::core::MemoryTag::Count);
    const auto exhausted = arena.allocate(512, 16, forge::core::MemoryTag::Core);
    context.expect(!zero_size.has_value() && zero_size.error().code == forge::core::ErrorCode::InvalidArgument,
                   "ArenaAllocator rejects zero-sized allocations.");
    context.expect(!invalid_alignment.has_value() &&
                   invalid_alignment.error().code == forge::core::ErrorCode::InvalidArgument,
                   "ArenaAllocator rejects non-power-of-two alignment.");
    context.expect(!unsupported_alignment.has_value() &&
                   unsupported_alignment.error().code == forge::core::ErrorCode::InvalidArgument,
                   "ArenaAllocator rejects alignment above its configured maximum.");
    context.expect(!invalid_tag.has_value() && invalid_tag.error().code == forge::core::ErrorCode::InvalidArgument,
                   "ArenaAllocator rejects unknown memory tags.");
    context.expect(!exhausted.has_value() && exhausted.error().code == forge::core::ErrorCode::OutOfMemory,
                   "ArenaAllocator reports capacity exhaustion without corrupting existing allocations.");

    const auto failed_stats = arena.stats();
    context.expect(failed_stats.failed_allocation_count == 5,
                   "ArenaAllocator counts invalid and out-of-capacity allocation requests.");

    context.expect(arena.reset().has_value(), "ArenaAllocator resets its allocation scope.");
    const auto reset_stats = arena.stats();
    context.expect(arena.used() == 0 && reset_stats.active_bytes == 0,
                   "ArenaAllocator reset reclaims the cursor and active-byte accounting.");
    context.expect(reset_stats.by_tag[static_cast<std::size_t>(forge::core::MemoryTag::Core)].active_bytes == 0 &&
                   reset_stats.by_tag[static_cast<std::size_t>(forge::core::MemoryTag::Temporary)].active_bytes == 0,
                   "ArenaAllocator reset clears every per-tag active-byte counter.");
    context.expect(reset_stats.allocation_count == 2 && reset_stats.peak_bytes == 37,
                   "ArenaAllocator reset preserves lifetime allocation count and historical peak.");

    auto after_reset = arena.allocate(200, 64, forge::core::MemoryTag::Renderer);
    context.expect(after_reset.has_value(),
                   "ArenaAllocator can reuse the full backing capacity after reset.");
    if (after_reset) {
        context.expect(reinterpret_cast<std::uintptr_t>(after_reset.value()) % 64 == 0,
                       "ArenaAllocator preserves maximum alignment after reset.");
    }
}




/// Verifies fixed-step accumulation, hitch clamping, pause, single-step and time scaling.
void test_fixed_step_scheduler(TestContext& context) {
    forge::core::FixedStepConfig invalid_config{};
    invalid_config.fixed_delta_seconds = 0.0;
    auto invalid_interval = forge::core::FixedStepScheduler::create(invalid_config);
    invalid_config = {};
    invalid_config.max_substeps = 0;
    auto invalid_substeps = forge::core::FixedStepScheduler::create(invalid_config);
    invalid_config = {};
    invalid_config.time_scale = -1.0;
    auto invalid_scale = forge::core::FixedStepScheduler::create(invalid_config);
    context.expect(!invalid_interval.has_value() &&
                   invalid_interval.error().code == forge::core::ErrorCode::InvalidArgument,
                   "FixedStepScheduler rejects a zero fixed interval.");
    context.expect(!invalid_substeps.has_value() &&
                   invalid_substeps.error().code == forge::core::ErrorCode::InvalidArgument,
                   "FixedStepScheduler rejects a zero substep limit.");
    context.expect(!invalid_scale.has_value() &&
                   invalid_scale.error().code == forge::core::ErrorCode::InvalidArgument,
                   "FixedStepScheduler rejects a negative initial time scale.");

    auto created = forge::core::FixedStepScheduler::create();
    context.expect(created.has_value(), "FixedStepScheduler accepts the default 60 Hz configuration.");
    if (!created) {
        return;
    }

    auto& scheduler = created.value();
    const double fixed_delta = scheduler.fixed_delta_seconds();
    const double half_delta = fixed_delta / 2.0;
    auto first_half = scheduler.advance(half_delta);
    context.expect(first_half.has_value() && first_half.value().steps_to_run == 0,
                   "FixedStepScheduler accumulates a partial tick without running simulation.");
    context.expect(std::abs(scheduler.interpolation_alpha() - 0.5) < 1e-9,
                   "FixedStepScheduler reports the expected half-tick interpolation alpha.");

    auto second_half = scheduler.advance(half_delta);
    context.expect(second_half.has_value() && second_half.value().steps_to_run == 1,
                   "Two half-frame deltas produce exactly one fixed simulation step.");
    context.expect(std::abs(second_half.value().interpolation_alpha) < 1e-9,
                   "A complete fixed tick leaves no fractional interpolation backlog.");

    auto hitch = scheduler.advance(0.5);
    context.expect(hitch.has_value() && hitch.value().steps_to_run == 5,
                   "FixedStepScheduler never exceeds its configured maximum catch-up substeps.");
    context.expect(hitch.has_value() && hitch.value().dropped_time_seconds > 0.4,
                   "FixedStepScheduler reports both frame-delta clamping and excess catch-up backlog.");
    context.expect(scheduler.total_dropped_time_seconds() > 0.4,
                   "FixedStepScheduler accumulates dropped simulation time for diagnostics.");

    scheduler.reset();
    context.expect(scheduler.total_steps() == 0 &&
                   scheduler.total_dropped_time_seconds() == 0.0 &&
                   scheduler.accumulator_seconds() == 0.0,
                   "FixedStepScheduler reset clears accumulator and lifetime counters.");

    scheduler.set_paused(true);
    const auto paused_advance = scheduler.advance(0.1);
    context.expect(paused_advance.has_value() && paused_advance.value().steps_to_run == 0 &&
                   scheduler.accumulator_seconds() == 0.0,
                   "Paused FixedStepScheduler ignores elapsed frame time.");
    const auto single_step_while_paused = scheduler.single_step();
    context.expect(single_step_while_paused.has_value() &&
                   single_step_while_paused.value().steps_to_run == 1 &&
                   scheduler.total_steps() == 1,
                   "Paused FixedStepScheduler emits exactly one explicit single step.");
    const auto single_step_while_running = [&scheduler]() {
        scheduler.set_paused(false);
        return scheduler.single_step();
    }();
    context.expect(!single_step_while_running.has_value() &&
                   single_step_while_running.error().code == forge::core::ErrorCode::InvalidState,
                   "FixedStepScheduler rejects single-step while simulation is running.");

    context.expect(scheduler.set_time_scale(0.5).has_value(),
                   "FixedStepScheduler accepts a finite non-negative time scale.");
    const auto half_speed_first = scheduler.advance(fixed_delta);
    const auto half_speed_second = scheduler.advance(fixed_delta);
    context.expect(half_speed_first.has_value() && half_speed_first.value().steps_to_run == 0 &&
                   std::abs(half_speed_first.value().interpolation_alpha - 0.5) < 1e-9,
                   "Half time scale accumulates half a simulation tick from one wall-clock tick.");
    context.expect(half_speed_second.has_value() && half_speed_second.value().steps_to_run == 1,
                   "Two half-speed frame deltas produce one simulation step.");

    context.expect(scheduler.set_time_scale(0.0).has_value(),
                   "Zero time scale is accepted as an explicit simulation freeze.");
    const auto frozen = scheduler.advance(0.25);
    context.expect(frozen.has_value() && frozen.value().steps_to_run == 0,
                   "Zero time scale prevents simulation advancement.");
    const auto negative_scale = scheduler.set_time_scale(-0.25);
    context.expect(!negative_scale.has_value() &&
                   negative_scale.error().code == forge::core::ErrorCode::InvalidArgument,
                   "FixedStepScheduler rejects a negative runtime time scale.");

    const auto negative_delta = scheduler.advance(-0.01);
    const auto nan_delta = scheduler.advance(std::numeric_limits<double>::quiet_NaN());
    const auto infinite_delta = scheduler.advance(std::numeric_limits<double>::infinity());
    context.expect(!negative_delta.has_value() &&
                   negative_delta.error().code == forge::core::ErrorCode::InvalidArgument,
                   "FixedStepScheduler rejects a negative frame delta.");
    context.expect(!nan_delta.has_value() &&
                   nan_delta.error().code == forge::core::ErrorCode::InvalidArgument,
                   "FixedStepScheduler rejects a NaN frame delta.");
    context.expect(!infinite_delta.has_value() &&
                   infinite_delta.error().code == forge::core::ErrorCode::InvalidArgument,
                   "FixedStepScheduler rejects an infinite frame delta.");
}

/// Verifies frame-boundary lifetime, state transitions and reuse of the backing arena.
void test_frame_allocator(TestContext& context) {
    auto created = forge::core::FrameAllocator::create(256, 64);
    context.expect(created.has_value(), "FrameAllocator creates its fixed-capacity backing arena.");
    if (!created) {
        return;
    }

    auto& frames = *created.value();
    context.expect(frames.capacity() == 256 && frames.frame_index() == 0 && !frames.is_frame_open(),
                   "FrameAllocator starts closed with frame index zero and the configured capacity.");

    const auto before_begin = frames.allocate(16, 16, forge::core::MemoryTag::Temporary);
    context.expect(!before_begin.has_value() &&
                   before_begin.error().code == forge::core::ErrorCode::InvalidState,
                   "FrameAllocator rejects allocation before the first frame begins.");

    const auto end_without_begin = frames.end_frame();
    context.expect(!end_without_begin.has_value() &&
                   end_without_begin.error().code == forge::core::ErrorCode::InvalidState,
                   "FrameAllocator rejects ending a frame that was never opened.");
    context.expect(frames.begin_frame().has_value(),
                   "FrameAllocator opens its first frame.");
    context.expect(frames.is_frame_open() && frames.frame_index() == 1,
                   "FrameAllocator records the first open frame.");

    auto first = frames.allocate(37, 32, forge::core::MemoryTag::Temporary);
    context.expect(first.has_value(), "FrameAllocator accepts allocations during an open frame.");
    if (first) {
        context.expect(reinterpret_cast<std::uintptr_t>(first.value()) % 32 == 0,
                       "FrameAllocator preserves the requested alignment.");
    }
    const auto first_used = frames.used();
    context.expect(first_used >= 37, "FrameAllocator reports cursor usage including alignment padding.");

    const auto nested_begin = frames.begin_frame();
    context.expect(!nested_begin.has_value() &&
                   nested_begin.error().code == forge::core::ErrorCode::InvalidState,
                   "FrameAllocator rejects nested begin_frame calls.");
    context.expect(frames.end_frame().has_value(),
                   "FrameAllocator closes the active frame.");
    context.expect(!frames.is_frame_open(),
                   "FrameAllocator reports the closed frame state.");

    const auto after_end = frames.allocate(8, 8, forge::core::MemoryTag::Core);
    context.expect(!after_end.has_value() &&
                   after_end.error().code == forge::core::ErrorCode::InvalidState,
                   "FrameAllocator rejects allocations after end_frame.");

    if (first) {
        const auto individual_release = frames.deallocate(first.value());
        context.expect(!individual_release.has_value() &&
                       individual_release.error().code == forge::core::ErrorCode::Unsupported,
                       "FrameAllocator rejects individual deallocation.");
    }

    context.expect(frames.begin_frame().has_value(),
                   "FrameAllocator opens the next frame after the previous frame closes.");
    context.expect(frames.frame_index() == 2 && frames.used() == 0,
                   "Beginning a new frame reclaims the previous frame's arena cursor.");
    auto second = frames.allocate(37, 32, forge::core::MemoryTag::Core);
    context.expect(second.has_value(),
                   "FrameAllocator can allocate from the reset arena in the next frame.");
    if (first && second) {
        context.expect(first.value() == second.value(),
                       "The next frame reuses the same arena address after invalidating the previous frame pointer.");
    }

    const auto second_frame_stats = frames.stats();
    context.expect(second_frame_stats.active_bytes == 37 &&
                   second_frame_stats.allocation_count == 2 &&
                   second_frame_stats.peak_bytes == 37,
                   "FrameAllocator preserves lifetime counters while reporting current-frame active bytes.");

    context.expect(frames.end_frame().has_value(),
                   "FrameAllocator closes the second frame.");
    const auto repeated_end = frames.end_frame();
    context.expect(!repeated_end.has_value() &&
                   repeated_end.error().code == forge::core::ErrorCode::InvalidState,
                   "FrameAllocator rejects a second end_frame without a matching begin_frame.");
}

/// Verifies fixed-size pool ownership, slot reuse, alignment and bounded accounting.
void test_pool_allocator(TestContext& context) {
    auto invalid_block_size = forge::core::PoolAllocator::create(0, 3, 64);
    auto invalid_block_count = forge::core::PoolAllocator::create(16, 0, 64);
    auto invalid_alignment = forge::core::PoolAllocator::create(16, 3, 3);
    context.expect(!invalid_block_size.has_value() &&
                   invalid_block_size.error().code == forge::core::ErrorCode::InvalidArgument,
                   "PoolAllocator rejects a zero-sized block.");
    context.expect(!invalid_block_count.has_value() &&
                   invalid_block_count.error().code == forge::core::ErrorCode::InvalidArgument,
                   "PoolAllocator rejects an empty pool.");
    context.expect(!invalid_alignment.has_value() &&
                   invalid_alignment.error().code == forge::core::ErrorCode::InvalidArgument,
                   "PoolAllocator rejects a non-power-of-two maximum alignment.");

    auto created = forge::core::PoolAllocator::create(24, 3, 64);
    context.expect(created.has_value(), "PoolAllocator creates its fixed-size aligned slot array.");
    if (!created) {
        return;
    }

    auto& pool = *created.value();
    context.expect(pool.block_size() == 24 && pool.block_count() == 3 && pool.available_blocks() == 3,
                   "PoolAllocator reports configured block dimensions and initial availability.");

    auto first = pool.allocate(12, 16, forge::core::MemoryTag::Core);
    auto second = pool.allocate(24, 64, forge::core::MemoryTag::Temporary);
    auto third = pool.allocate(8, 8, forge::core::MemoryTag::Renderer);
    context.expect(first.has_value() && second.has_value() && third.has_value(),
                   "PoolAllocator accepts requests that fit the available slots.");
    if (first && second && third) {
        context.expect(reinterpret_cast<std::uintptr_t>(first.value()) % 16 == 0,
                       "PoolAllocator honors the first requested alignment.");
        context.expect(reinterpret_cast<std::uintptr_t>(second.value()) % 64 == 0,
                       "PoolAllocator honors maximum alignment for a later slot.");
        context.expect(reinterpret_cast<std::uintptr_t>(third.value()) % 8 == 0,
                       "PoolAllocator honors base pointer alignment.");
        context.expect(first.value() != second.value() && second.value() != third.value(),
                       "PoolAllocator returns distinct slots for simultaneous allocations.");
    }
    context.expect(pool.available_blocks() == 0,
                   "PoolAllocator reports exhaustion after every slot is allocated.");

    const auto oversized = pool.allocate(25, 8, forge::core::MemoryTag::Core);
    const auto invalid_request_alignment = pool.allocate(8, 3, forge::core::MemoryTag::Core);
    const auto unsupported_alignment = pool.allocate(8, 128, forge::core::MemoryTag::Core);
    const auto invalid_tag = pool.allocate(8, 8, forge::core::MemoryTag::Count);
    const auto exhausted = pool.allocate(8, 8, forge::core::MemoryTag::Core);
    context.expect(!oversized.has_value() &&
                   oversized.error().code == forge::core::ErrorCode::InvalidArgument,
                   "PoolAllocator rejects requests larger than one slot.");
    context.expect(!invalid_request_alignment.has_value() &&
                   invalid_request_alignment.error().code == forge::core::ErrorCode::InvalidArgument,
                   "PoolAllocator rejects non-power-of-two request alignment.");
    context.expect(!unsupported_alignment.has_value() &&
                   unsupported_alignment.error().code == forge::core::ErrorCode::InvalidArgument,
                   "PoolAllocator rejects alignment above its configured maximum.");
    context.expect(!invalid_tag.has_value() && invalid_tag.error().code == forge::core::ErrorCode::InvalidArgument,
                   "PoolAllocator rejects unknown memory tags.");
    context.expect(!exhausted.has_value() && exhausted.error().code == forge::core::ErrorCode::OutOfMemory,
                   "PoolAllocator reports exhaustion without returning duplicate storage.");

    const auto allocated_stats = pool.stats();
    context.expect(allocated_stats.active_bytes == 44 && allocated_stats.allocation_count == 3,
                   "PoolAllocator accounts requested bytes and successful allocations.");
    context.expect(allocated_stats.by_tag[static_cast<std::size_t>(forge::core::MemoryTag::Core)].active_bytes == 12 &&
                   allocated_stats.by_tag[static_cast<std::size_t>(forge::core::MemoryTag::Temporary)].active_bytes == 24 &&
                   allocated_stats.by_tag[static_cast<std::size_t>(forge::core::MemoryTag::Renderer)].active_bytes == 8,
                   "PoolAllocator maintains independent per-tag active-byte counters.");
    context.expect(allocated_stats.failed_allocation_count == 5,
                   "PoolAllocator counts invalid and exhausted allocation requests.");

    if (first) {
        context.expect(pool.deallocate(first.value()).has_value(),
                       "PoolAllocator releases a slot it owns.");
        const auto repeated = pool.deallocate(first.value());
        context.expect(!repeated.has_value() && repeated.error().code == forge::core::ErrorCode::NotFound,
                       "PoolAllocator rejects repeated release of the same slot.");
    }
    int foreign_storage = 0;
    const auto foreign = pool.deallocate(&foreign_storage);
    context.expect(!foreign.has_value() && foreign.error().code == forge::core::ErrorCode::NotFound,
                   "PoolAllocator rejects pointers outside its backing storage.");
    context.expect(pool.available_blocks() == 1,
                   "PoolAllocator makes a released slot available exactly once.");

    auto reused = pool.allocate(24, 64, forge::core::MemoryTag::Audio);
    context.expect(reused.has_value(), "PoolAllocator reuses a released slot.");
    if (first && reused) {
        context.expect(reused.value() == first.value(),
                       "PoolAllocator reuses the exact released slot rather than growing its backing store.");
    }
    const auto reused_stats = pool.stats();
    context.expect(reused_stats.active_bytes == 56 && reused_stats.allocation_count == 4,
                   "PoolAllocator updates active and lifetime counters after slot reuse.");

    if (second) {
        context.expect(pool.deallocate(second.value()).has_value(),
                       "PoolAllocator releases the second live slot.");
    }
    if (third) {
        context.expect(pool.deallocate(third.value()).has_value(),
                       "PoolAllocator releases the third live slot.");
    }
    if (reused) {
        context.expect(pool.deallocate(reused.value()).has_value(),
                       "PoolAllocator releases the reused slot.");
    }
    context.expect(pool.stats().active_bytes == 0 && pool.available_blocks() == 3,
                   "PoolAllocator returns to zero active bytes and full availability after releases.");
}

/// Verifies priority ordering, dependency completion and propagation of failed prerequisites.
void test_job_system_priority_and_dependencies(TestContext& context) {
    forge::core::JobSystem jobs({1, 16});
    context.expect(jobs.start().has_value(), "JobSystem starts its configured worker pool.");

    std::mutex gate_mutex;
    std::condition_variable gate_changed;
    bool blocker_started = false;
    bool release_blocker = false;
    auto blocker = jobs.submit(
        forge::core::JobOptions{"priority.blocker", forge::core::JobPriority::Normal, {}, true},
        [&](const forge::core::CancellationToken&) {
            std::unique_lock<std::mutex> lock(gate_mutex);
            blocker_started = true;
            gate_changed.notify_all();
            gate_changed.wait(lock, [&release_blocker]() {
                return release_blocker;
            });
            return forge::core::Result<void>::success();
        });
    context.expect(blocker.has_value(), "JobSystem accepts the initial blocking task.");

    {
        std::unique_lock<std::mutex> lock(gate_mutex);
        const bool started = gate_changed.wait_for(
            lock, std::chrono::milliseconds(2000), [&blocker_started]() {
                return blocker_started;
            });
        context.expect(started, "The single worker starts the blocking task before priority tasks are queued.");
    }

    std::mutex order_mutex;
    std::vector<int> execution_order;
    const auto submit_priority = [&](std::string name, forge::core::JobPriority priority, int marker) {
        return jobs.submit(
            forge::core::JobOptions{std::move(name), priority, {}, true},
            [&order_mutex, &execution_order, marker](const forge::core::CancellationToken&) {
                std::lock_guard<std::mutex> lock(order_mutex);
                execution_order.push_back(marker);
                return forge::core::Result<void>::success();
            });
    };

    auto low = submit_priority("priority.low", forge::core::JobPriority::Low, 1);
    auto normal = submit_priority("priority.normal", forge::core::JobPriority::Normal, 2);
    auto high = submit_priority("priority.high", forge::core::JobPriority::High, 3);
    context.expect(low.has_value() && normal.has_value() && high.has_value(),
                   "JobSystem accepts tasks at all three priorities.");

    {
        std::lock_guard<std::mutex> lock(gate_mutex);
        release_blocker = true;
    }
    gate_changed.notify_all();

    if (blocker) {
        context.expect(jobs.wait(blocker.value(), std::chrono::milliseconds(2000)).has_value(),
                       "The blocking task reaches a terminal state.");
    }
    if (low && normal && high) {
        const auto low_done = jobs.wait(low.value(), std::chrono::milliseconds(2000));
        const auto normal_done = jobs.wait(normal.value(), std::chrono::milliseconds(2000));
        const auto high_done = jobs.wait(high.value(), std::chrono::milliseconds(2000));
        context.expect(low_done.has_value() && normal_done.has_value() && high_done.has_value(),
                       "All priority tasks reach terminal states.");
        context.expect(low_done && low_done.value().status == forge::core::JobStatus::Succeeded &&
                       normal_done && normal_done.value().status == forge::core::JobStatus::Succeeded &&
                       high_done && high_done.value().status == forge::core::JobStatus::Succeeded,
                       "Successful priority tasks report Succeeded.");
    }
    context.expect(execution_order == std::vector<int>{3, 2, 1},
                   "The worker selects High, then Normal, then Low ready work.");

    std::atomic<bool> prerequisite_finished{false};
    auto prerequisite = jobs.submit(
        forge::core::JobOptions{"dependency.prerequisite", forge::core::JobPriority::Normal, {}, true},
        [&prerequisite_finished](const forge::core::CancellationToken&) {
            prerequisite_finished.store(true, std::memory_order_release);
            return forge::core::Result<void>::success();
        });
    context.expect(prerequisite.has_value(), "JobSystem accepts a prerequisite task.");

    bool dependent_observed_prerequisite = false;
    forge::core::Result<forge::core::JobId> dependent =
        forge::core::Result<forge::core::JobId>::failure(
            forge::core::Error{forge::core::ErrorCode::InternalError, "test", "dependent was not submitted"});
    if (prerequisite) {
        dependent = jobs.submit(
            forge::core::JobOptions{
                "dependency.dependent",
                forge::core::JobPriority::Normal,
                {prerequisite.value()},
                true
            },
            [&prerequisite_finished, &dependent_observed_prerequisite](
                const forge::core::CancellationToken&) {
                dependent_observed_prerequisite =
                    prerequisite_finished.load(std::memory_order_acquire);
                return forge::core::Result<void>::success();
            });
    }
    context.expect(dependent.has_value(), "JobSystem accepts a task with a known dependency.");
    if (dependent) {
        const auto completed = jobs.wait(dependent.value(), std::chrono::milliseconds(2000));
        context.expect(completed.has_value() &&
                       completed.value().status == forge::core::JobStatus::Succeeded,
                       "A dependent task runs after its prerequisite succeeds.");
        context.expect(dependent_observed_prerequisite,
                       "A dependent task observes its prerequisite's completed state.");
    }

    auto failing = jobs.submit(
        forge::core::JobOptions{"dependency.failure", forge::core::JobPriority::Normal, {}, true},
        [](const forge::core::CancellationToken&) {
            return forge::core::Result<void>::failure(
                forge::core::Error{forge::core::ErrorCode::IoError, "test", "simulated job failure"});
        });
    context.expect(failing.has_value(), "JobSystem accepts a task used to test failed dependencies.");

    std::atomic<bool> failed_dependent_ran{false};
    forge::core::Result<forge::core::JobId> skipped =
        forge::core::Result<forge::core::JobId>::failure(
            forge::core::Error{forge::core::ErrorCode::InternalError, "test", "dependent was not submitted"});
    if (failing) {
        skipped = jobs.submit(
            forge::core::JobOptions{
                "dependency.skipped",
                forge::core::JobPriority::Normal,
                {failing.value()},
                true
            },
            [&failed_dependent_ran](const forge::core::CancellationToken&) {
                failed_dependent_ran.store(true, std::memory_order_release);
                return forge::core::Result<void>::success();
            });
    }
    context.expect(skipped.has_value(), "JobSystem accepts a dependent task before or after its prerequisite fails.");
    if (skipped) {
        const auto skipped_result = jobs.wait(skipped.value(), std::chrono::milliseconds(2000));
        context.expect(skipped_result.has_value() &&
                       skipped_result.value().status == forge::core::JobStatus::Cancelled,
                       "A task with a failed prerequisite is cancelled without execution.");
        context.expect(skipped_result && skipped_result.value().error.has_value() &&
                       skipped_result.value().error->code == forge::core::ErrorCode::DependencyFailed,
                       "Failed prerequisites produce the stable DependencyFailed error.");
    }
    context.expect(!failed_dependent_ran.load(std::memory_order_acquire),
                   "A dependent task never runs after its prerequisite fails.");

    context.expect(jobs.shutdown(std::chrono::milliseconds(2000)).has_value(),
                   "JobSystem shuts down after all priority and dependency tasks complete.");
}

/// Verifies completed job records are pruned to the configured history limit.
void test_job_system_bounded_history(TestContext& context) {
    forge::core::JobSystem jobs({1, 8, 2});
    context.expect(jobs.start().has_value(), "JobSystem starts with a two-record completed history limit.");

    std::vector<forge::core::JobId> completed_ids;
    for (int index = 0; index < 4; ++index) {
        auto submitted = jobs.submit(
            forge::core::JobOptions{
                "history.job." + std::to_string(index),
                forge::core::JobPriority::Normal,
                {},
                true
            },
            [](const forge::core::CancellationToken&) {
                return forge::core::Result<void>::success();
            });
        context.expect(submitted.has_value(), "JobSystem accepts a bounded-history test task.");
        if (!submitted) {
            continue;
        }

        completed_ids.push_back(submitted.value());
        const auto completed = jobs.wait(submitted.value(), std::chrono::milliseconds(2000));
        context.expect(completed.has_value() &&
                       completed.value().status == forge::core::JobStatus::Succeeded,
                       "A bounded-history task reaches Succeeded.");
    }

    context.expect(completed_ids.size() == 4, "All four bounded-history task identifiers are recorded.");
    if (completed_ids.size() == 4) {
        const auto oldest = jobs.wait(completed_ids[0], std::chrono::milliseconds(0));
        const auto second_oldest = jobs.wait(completed_ids[1], std::chrono::milliseconds(0));
        const auto newest_a = jobs.wait(completed_ids[2], std::chrono::milliseconds(0));
        const auto newest_b = jobs.wait(completed_ids[3], std::chrono::milliseconds(0));
        context.expect(!oldest.has_value() && oldest.error().code == forge::core::ErrorCode::NotFound,
                       "The oldest completed job expires when the history limit is exceeded.");
        context.expect(!second_oldest.has_value() &&
                       second_oldest.error().code == forge::core::ErrorCode::NotFound,
                       "The next-oldest completed job also expires as history advances.");
        context.expect(newest_a.has_value() && newest_b.has_value(),
                       "The most recent completed jobs remain available within the history limit.");
    }

    context.expect(jobs.shutdown(std::chrono::milliseconds(2000)).has_value(),
                   "JobSystem shuts down after bounded-history pruning.");
}

/// Verifies cooperative cancellation, pending-job bounds and shutdown timeout recovery.
void test_job_system_cancellation_and_shutdown(TestContext& context) {
    forge::core::JobSystem jobs({1, 2});
    context.expect(jobs.start().has_value(), "JobSystem starts for cancellation tests.");

    std::atomic<bool> running_started{false};
    auto running = jobs.submit(
        forge::core::JobOptions{"cancel.running", forge::core::JobPriority::Normal, {}, true},
        [&running_started](const forge::core::CancellationToken& token) {
            running_started.store(true, std::memory_order_release);
            while (!token.is_cancelled()) {
                std::this_thread::yield();
            }
            return forge::core::Result<void>::failure(
                forge::core::Error{forge::core::ErrorCode::Cancelled, "test", "cooperative cancellation observed"});
        });
    context.expect(running.has_value(), "JobSystem accepts a cooperative running task.");

    const auto start_deadline = std::chrono::steady_clock::now() + std::chrono::milliseconds(2000);
    while (!running_started.load(std::memory_order_acquire) &&
           std::chrono::steady_clock::now() < start_deadline) {
        std::this_thread::yield();
    }
    context.expect(running_started.load(std::memory_order_acquire),
                   "The worker starts the cooperative cancellation task.");

    auto queued = jobs.submit(
        forge::core::JobOptions{"cancel.queued", forge::core::JobPriority::Low, {}, true},
        [](const forge::core::CancellationToken&) {
            return forge::core::Result<void>::success();
        });
    auto overflow = jobs.submit(
        forge::core::JobOptions{"cancel.overflow", forge::core::JobPriority::Low, {}, true},
        [](const forge::core::CancellationToken&) {
            return forge::core::Result<void>::success();
        });
    context.expect(queued.has_value(), "JobSystem accepts a queued task within its pending limit.");
    context.expect(!overflow.has_value() && overflow.error().code == forge::core::ErrorCode::QueueFull,
                   "JobSystem rejects work when its total pending-job limit is reached.");

    if (queued) {
        context.expect(jobs.cancel(queued.value()).has_value(),
                       "JobSystem cancels a task before it enters the worker queue.");
        const auto queued_result = jobs.wait(queued.value(), std::chrono::milliseconds(2000));
        context.expect(queued_result.has_value() &&
                       queued_result.value().status == forge::core::JobStatus::Cancelled,
                       "A cancelled queued task reaches the Cancelled state.");
    }
    if (running) {
        context.expect(jobs.cancel(running.value()).has_value(),
                       "JobSystem requests cancellation of a running cooperative task.");
        const auto running_result = jobs.wait(running.value(), std::chrono::milliseconds(2000));
        context.expect(running_result.has_value() &&
                       running_result.value().status == forge::core::JobStatus::Cancelled,
                       "A running task observes cancellation and reaches the Cancelled state.");
    }
    context.expect(jobs.pending_count() == 0,
                   "Cancelled tasks are removed from the pending-job count.");
    context.expect(jobs.shutdown(std::chrono::milliseconds(2000)).has_value(),
                   "JobSystem shuts down after cooperative cancellation.");

    forge::core::JobSystem timeout_jobs({1, 4});
    context.expect(timeout_jobs.start().has_value(), "A second JobSystem starts for shutdown-timeout tests.");
    std::mutex gate_mutex;
    std::condition_variable gate_changed;
    bool blocking_started = false;
    bool release_blocking = false;
    auto blocking = timeout_jobs.submit(
        forge::core::JobOptions{"shutdown.non_cancellable", forge::core::JobPriority::Normal, {}, false},
        [&](const forge::core::CancellationToken&) {
            std::unique_lock<std::mutex> lock(gate_mutex);
            blocking_started = true;
            gate_changed.notify_all();
            gate_changed.wait(lock, [&release_blocking]() {
                return release_blocking;
            });
            return forge::core::Result<void>::success();
        });
    context.expect(blocking.has_value(), "JobSystem accepts an explicitly non-cancellable task.");

    {
        std::unique_lock<std::mutex> lock(gate_mutex);
        const bool started = gate_changed.wait_for(
            lock, std::chrono::milliseconds(2000), [&blocking_started]() {
                return blocking_started;
            });
        context.expect(started, "The non-cancellable task starts before shutdown is requested.");
    }

    const auto timed_out = timeout_jobs.shutdown(std::chrono::milliseconds(10));
    context.expect(!timed_out.has_value() && timed_out.error().code == forge::core::ErrorCode::Timeout,
                   "Shutdown reports Timeout while a non-cancellable task is still running.");
    {
        std::lock_guard<std::mutex> lock(gate_mutex);
        release_blocking = true;
    }
    gate_changed.notify_all();

    if (blocking) {
        const auto completed = timeout_jobs.wait(blocking.value(), std::chrono::milliseconds(2000));
        context.expect(completed.has_value() &&
                       completed.value().status == forge::core::JobStatus::Succeeded,
                       "The non-cancellable task can finish after a shutdown timeout.");
    }
    context.expect(timeout_jobs.shutdown(std::chrono::milliseconds(2000)).has_value(),
                   "A timed-out shutdown can be called again and complete worker joining.");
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
    test_job_system_priority_and_dependencies(context);
    test_job_system_bounded_history(context);
    test_job_system_cancellation_and_shutdown(context);
    test_memory_allocator(context);
    test_arena_allocator(context);
    test_pool_allocator(context);
    test_frame_allocator(context);
    test_fixed_step_scheduler(context);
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
