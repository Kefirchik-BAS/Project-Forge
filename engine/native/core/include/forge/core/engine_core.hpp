#pragma once

#include "forge/core/engine_state.hpp"
#include "forge/core/job_system.hpp"
#include "forge/core/logger.hpp"
#include "forge/core/memory_tracker.hpp"
#include "forge/core/result.hpp"

#include <cstddef>
#include <memory>
#include <mutex>
#include <string>

namespace forge::core
{
/// @brief Validated startup settings consumed by the first Core implementation slice.
struct EngineConfig
{
    std::string project_root;
    std::string diagnostics_path;
    std::size_t worker_count{};
};

/// @brief Owns the initial Core services and enforces the documented lifecycle transitions.
class EngineCore final
{
public:
    /// @brief Initializes Core services and rolls back partial initialization on failure.
    /// @param config Validated project and diagnostics settings.
    /// @return Stable result code for the initialization attempt.
    Result Initialize(const EngineConfig& config);

    /// @brief Stops Core services; repeated calls after shutdown are successful.
    /// @return Stable result code for shutdown.
    Result Shutdown();

    /// @brief Returns the current lifecycle state.
    /// @return Thread-safe lifecycle state snapshot.
    [[nodiscard]] EngineState State() const;

    /// @brief Returns the structured Core logger.
    /// @return Logger owned by this EngineCore.
    [[nodiscard]] Logger& GetLogger();

    /// @brief Returns the tracked allocator service.
    /// @return Memory tracker owned by this EngineCore.
    [[nodiscard]] MemoryTracker& GetMemoryTracker();

    /// @brief Returns the job system when Core initialization succeeded.
    /// @return Pointer to the job system, or nullptr when it is unavailable.
    [[nodiscard]] JobSystem* GetJobSystem();

private:
    mutable std::mutex mutex_;
    EngineState state_{EngineState::Uninitialized};
    Logger logger_{};
    MemoryTracker memory_tracker_{};
    std::unique_ptr<JobSystem> jobs_;
    std::string project_root_;
    std::string diagnostics_path_;
};
}
