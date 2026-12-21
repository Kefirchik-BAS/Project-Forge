#include "forge/core/engine_core.hpp"
#include "forge/core/job_system.hpp"
#include "forge/core/logger.hpp"
#include "forge/core/memory_tracker.hpp"

#include <atomic>
#include <cstddef>
#include <cstdint>
#include <future>
#include <iostream>
#include <vector>

/// @brief Verifies bounded structured logging and dropped-record accounting.
bool TestLogger()
{
    forge::core::Logger logger{2};
    logger.Write(forge::core::LogLevel::Info, "Test", "one");
    logger.Write(forge::core::LogLevel::Warning, "Test", "two");
    logger.Write(forge::core::LogLevel::Error, "Test", "three");
    const auto records = logger.Drain();
    return records.size() == 2
        && records[0].message == "two"
        && records[1].message == "three"
        && logger.DroppedCount() == 1;
}

/// @brief Verifies aligned allocation tracking and rejection of foreign/double-free pointers.
bool TestMemoryTracker()
{
    forge::core::MemoryTracker tracker;
    void* allocation = tracker.Allocate(128, 64, "UnitTest");
    if (allocation == nullptr || tracker.Allocate(64, 24, "InvalidAlignment") != nullptr)
    {
        return false;
    }
    int foreign_value = 0;
    if (tracker.Deallocate(&foreign_value))
    {
        return false;
    }

    const auto snapshot = tracker.GetSnapshot();
    if (snapshot.active_allocations != 1 || snapshot.active_bytes != 128
        || snapshot.high_water_bytes != 128)
    {
        return false;
    }

    if (!tracker.Deallocate(allocation) || tracker.Deallocate(allocation))
    {
        return false;
    }

    const auto final_snapshot = tracker.GetSnapshot();
    return final_snapshot.active_allocations == 0 && final_snapshot.active_bytes == 0;
}

/// @brief Verifies bounded task submission, completion futures and orderly worker shutdown.
bool TestJobSystem()
{
    forge::core::JobSystem jobs{2, 128};
    std::atomic<int> completed{0};
    std::vector<std::future<void>> futures;
    futures.reserve(64);

    for (int index = 0; index < 64; ++index)
    {
        auto submitted = jobs.Submit([&completed] { completed.fetch_add(1); });
        if (!submitted.has_value())
        {
            return false;
        }
        futures.push_back(std::move(*submitted));
    }

    for (std::future<void>& future : futures)
    {
        future.get();
    }
    jobs.Shutdown();
    jobs.Shutdown();
    return completed.load() == 64 && jobs.WorkerCount() == 0;
}

/// @brief Verifies EngineCore initialization, state publication and idempotent shutdown.
bool TestEngineLifecycle()
{
    forge::core::EngineCore invalid_engine;
    const forge::core::EngineConfig invalid_config{"", "", 2};
    if (invalid_engine.Initialize(invalid_config) != forge::core::Result::InvalidArgument
        || invalid_engine.State() != forge::core::EngineState::Uninitialized)
    {
        return false;
    }

    forge::core::EngineCore engine;
    const forge::core::EngineConfig config{"project-root", "", 2};
    if (engine.Initialize(config) != forge::core::Result::Ok)
    {
        return false;
    }
    if (engine.State() != forge::core::EngineState::Ready || engine.GetJobSystem() == nullptr)
    {
        return false;
    }
    if (engine.Shutdown() != forge::core::Result::Ok)
    {
        return false;
    }
    return engine.State() == forge::core::EngineState::Shutdown
        && engine.GetJobSystem() == nullptr
        && engine.Shutdown() == forge::core::Result::Ok;
}

/// @brief Runs all Native Core unit checks and returns a CI-friendly process result.
int main()
{
    const bool passed = TestLogger()
        && TestMemoryTracker()
        && TestJobSystem()
        && TestEngineLifecycle();
    std::cout << (passed ? "Native Core unit tests: PASS\n" : "Native Core unit tests: FAIL\n");
    return passed ? 0 : 1;
}
