#include <forge/core/lifecycle.hpp>

#include <exception>
#include <utility>

namespace forge::core {
namespace {

/// Converts an exception raised by a lifecycle callback into a stable internal error.
[[nodiscard]] Error callback_error(const std::string& step_name, const char* message) {
    return Error{
        ErrorCode::InternalError,
        "core.lifecycle",
        "Lifecycle callback for step '" + step_name + "' threw: " + message
    };
}

} // namespace

Result<void> LifecycleManager::add_step(LifecycleStep step) {
    if (step.name.empty() || !step.initialize || !step.shutdown) {
        return Result<void>::failure(
            Error{ErrorCode::InvalidArgument, "core.lifecycle",
                  "Lifecycle steps require a name, initializer and cleanup callback."});
    }

    std::lock_guard<std::mutex> lock(mutex_);
    if (state_ != LifecycleState::Uninitialized) {
        return Result<void>::failure(
            Error{ErrorCode::InvalidState, "core.lifecycle",
                  "Lifecycle steps can only be registered before initialization."});
    }

    for (const LifecycleStep& existing : steps_) {
        if (existing.name == step.name) {
            return Result<void>::failure(
                Error{ErrorCode::AlreadyExists, "core.lifecycle",
                      "A lifecycle step with the same name is already registered."});
        }
    }

    steps_.push_back(std::move(step));
    return Result<void>::success();
}

Result<void> LifecycleManager::initialize() {
    std::vector<LifecycleStep> steps;
    {
        std::lock_guard<std::mutex> lock(mutex_);
        if (state_ != LifecycleState::Uninitialized) {
            return Result<void>::failure(
                Error{ErrorCode::InvalidState, "core.lifecycle",
                      "Lifecycle initialization is only valid from Uninitialized."});
        }
        state_ = LifecycleState::Initializing;
        steps = steps_;
    }

    std::vector<std::size_t> completed_steps;
    for (std::size_t index = 0; index < steps.size(); ++index) {
        Result<void> result = Result<void>::success();
        try {
            result = steps[index].initialize();
        } catch (const std::exception& exception) {
            result = Result<void>::failure(callback_error(steps[index].name, exception.what()));
        } catch (...) {
            result = Result<void>::failure(callback_error(steps[index].name, "unknown exception"));
        }

        if (!result) {
            std::vector<std::string> rollback_failures;
            for (auto completed = completed_steps.rbegin(); completed != completed_steps.rend(); ++completed) {
                try {
                    steps[*completed].shutdown();
                } catch (...) {
                    rollback_failures.push_back(steps[*completed].name);
                }
            }

            Error failure = result.error();
            failure.message = "Initialization failed at step '" + steps[index].name + "': " + failure.message;
            {
                std::lock_guard<std::mutex> lock(mutex_);
                cleanup_failures_ = std::move(rollback_failures);
                active_steps_.clear();
                state_ = LifecycleState::Failed;
            }
            return Result<void>::failure(std::move(failure));
        }

        completed_steps.push_back(index);
    }

    {
        std::lock_guard<std::mutex> lock(mutex_);
        active_steps_ = std::move(completed_steps);
        state_ = LifecycleState::Initialized;
    }
    return Result<void>::success();
}

Result<void> LifecycleManager::shutdown() {
    std::vector<LifecycleStep> steps;
    std::vector<std::size_t> active_steps;
    {
        std::lock_guard<std::mutex> lock(mutex_);
        if (state_ == LifecycleState::Shutdown) {
            if (cleanup_failures_.empty()) {
                return Result<void>::success();
            }
            return Result<void>::failure(
                Error{ErrorCode::InternalError, "core.lifecycle",
                      "One or more lifecycle cleanup callbacks failed."});
        }
        if (state_ == LifecycleState::Uninitialized) {
            state_ = LifecycleState::Shutdown;
            return Result<void>::success();
        }
        if (state_ == LifecycleState::Initializing || state_ == LifecycleState::ShuttingDown) {
            return Result<void>::failure(
                Error{ErrorCode::InvalidState, "core.lifecycle",
                      "Shutdown cannot run while a lifecycle transition is already active."});
        }
        if (state_ == LifecycleState::Failed) {
            state_ = LifecycleState::Shutdown;
            if (cleanup_failures_.empty()) {
                return Result<void>::success();
            }
            return Result<void>::failure(
                Error{ErrorCode::InternalError, "core.lifecycle",
                      "Initialization rollback had one or more cleanup failures."});
        }

        state_ = LifecycleState::ShuttingDown;
        steps = steps_;
        active_steps = active_steps_;
        active_steps_.clear();
    }

    std::vector<std::string> shutdown_failures;
    for (auto active = active_steps.rbegin(); active != active_steps.rend(); ++active) {
        try {
            steps[*active].shutdown();
        } catch (...) {
            shutdown_failures.push_back(steps[*active].name);
        }
    }

    {
        std::lock_guard<std::mutex> lock(mutex_);
        cleanup_failures_ = shutdown_failures;
        state_ = LifecycleState::Shutdown;
    }

    if (!shutdown_failures.empty()) {
        return Result<void>::failure(
            Error{ErrorCode::InternalError, "core.lifecycle",
                  "One or more lifecycle cleanup callbacks failed."});
    }
    return Result<void>::success();
}

LifecycleState LifecycleManager::state() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return state_;
}

std::vector<std::string> LifecycleManager::cleanup_failures() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return cleanup_failures_;
}

} // namespace forge::core
