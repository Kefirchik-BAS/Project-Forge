#pragma once

#include <forge/core/result.hpp>

#include <cstddef>
#include <functional>
#include <mutex>
#include <string>
#include <vector>

namespace forge::core {

/// Represents the externally observable state of one Core lifecycle manager.
enum class LifecycleState {
    Uninitialized,
    Initializing,
    Initialized,
    ShuttingDown,
    Shutdown,
    Failed
};

/// Defines one initialization action and its matching cleanup action.
struct LifecycleStep {
    std::string name;
    // An initializer that fails must release its own partial state before returning the error.
    std::function<Result<void>()> initialize;
    // The manager calls cleanup only for steps whose initializer completed successfully.
    std::function<void()> shutdown;
};

/// Executes ordered initialization and reverse-order cleanup with explicit failure recovery.
class LifecycleManager {
public:
    /// Registers a uniquely named step before initialization begins.
    [[nodiscard]] Result<void> add_step(LifecycleStep step);

    /// Runs registered initializers in order and rolls back completed steps after a failure.
    [[nodiscard]] Result<void> initialize();

    /// Runs cleanup actions in reverse order; repeated shutdown calls are safe.
    [[nodiscard]] Result<void> shutdown();

    /// Returns the current lifecycle state under the manager lock.
    [[nodiscard]] LifecycleState state() const;

    /// Returns the names of cleanup callbacks that threw during rollback or shutdown.
    [[nodiscard]] std::vector<std::string> cleanup_failures() const;

private:
    mutable std::mutex mutex_;
    std::vector<LifecycleStep> steps_;
    std::vector<std::size_t> active_steps_;
    std::vector<std::string> cleanup_failures_;
    LifecycleState state_{LifecycleState::Uninitialized};
};

} // namespace forge::core
