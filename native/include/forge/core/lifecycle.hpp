#pragma once

#include <atomic>
#include <cstdint>
#include <functional>
#include <mutex>
#include <span>
#include <vector>

namespace forge::core
{
    /// @brief Stable result categories for the initial native lifecycle contract.
    enum class Result : std::uint8_t
    {
        success = 0,
        invalid_state = 1,
        initialization_failed = 2,
        shutdown_failed = 3
    };

    /// @brief Observable lifecycle states for one Core instance.
    enum class LifecycleState : std::uint8_t
    {
        uninitialized = 0,
        initializing = 1,
        initialized = 2,
        shutting_down = 3,
        shutdown = 4,
        failed = 5
    };

    /// @brief One ordered initialization unit and its matching cleanup operation.
    struct LifecycleStep
    {
        std::function<Result()> initialize;
        std::function<void()> shutdown;
    };

    /// @brief Coordinates ordered initialization, reverse cleanup and terminal shutdown.
    class LifecycleController final
    {
    public:
        /// @brief Returns the current state without waiting for lifecycle callbacks to finish.
        /// @return An atomic snapshot of this controller's lifecycle state.
        [[nodiscard]] LifecycleState state() const noexcept;

        /// @brief Initializes each step in order and rolls back completed steps on failure.
        /// @param steps Ordered initialization steps; each successful step must provide cleanup.
        /// @return Success, InvalidState, or InitializationFailed.
        /// @note A failing initializer must clean up any partial work it performed itself.
        [[nodiscard]] Result initialize(std::span<const LifecycleStep> steps) noexcept;

        /// @brief Stops initialized steps in reverse order; repeated shutdown is harmless.
        /// @return Success, InvalidState, or ShutdownFailed after attempting every cleanup.
        [[nodiscard]] Result shutdown() noexcept;

    private:
        /// @brief Runs every stored cleanup callback in reverse order and records failures.
        /// @return True when all cleanup callbacks completed without throwing.
        [[nodiscard]] bool cleanup_started_steps() noexcept;

        std::atomic<LifecycleState> state_{LifecycleState::uninitialized};
        std::mutex operation_mutex_;
        std::vector<std::function<void()>> shutdown_callbacks_;
        bool rollback_failed_{false};
        bool shutdown_failed_{false};
    };
}
