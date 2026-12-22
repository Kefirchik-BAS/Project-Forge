#include <forge/core/lifecycle.hpp>

namespace forge::core
{
    LifecycleState LifecycleController::state() const noexcept
    {
        return state_.load(std::memory_order_acquire);
    }

    Result LifecycleController::initialize(const std::span<const LifecycleStep> steps) noexcept
    {
        const std::lock_guard lock{operation_mutex_};

        if (state_.load(std::memory_order_acquire) != LifecycleState::uninitialized)
        {
            return Result::invalid_state;
        }

        state_.store(LifecycleState::initializing, std::memory_order_release);
        shutdown_callbacks_.clear();

        for (const LifecycleStep& step : steps)
        {
            if (!step.initialize || !step.shutdown)
            {
                static_cast<void>(cleanup_started_steps());
                state_.store(LifecycleState::failed, std::memory_order_release);
                return Result::initialization_failed;
            }

            try
            {
                if (step.initialize() != Result::success)
                {
                    static_cast<void>(cleanup_started_steps());
                    state_.store(LifecycleState::failed, std::memory_order_release);
                    return Result::initialization_failed;
                }
            }
            catch (...)
            {
                static_cast<void>(cleanup_started_steps());
                state_.store(LifecycleState::failed, std::memory_order_release);
                return Result::initialization_failed;
            }

            shutdown_callbacks_.push_back(step.shutdown);
        }

        state_.store(LifecycleState::initialized, std::memory_order_release);
        return Result::success;
    }

    Result LifecycleController::shutdown() noexcept
    {
        const std::lock_guard lock{operation_mutex_};
        const LifecycleState current_state = state_.load(std::memory_order_acquire);

        if (current_state == LifecycleState::shutdown || current_state == LifecycleState::uninitialized)
        {
            state_.store(LifecycleState::shutdown, std::memory_order_release);
            return Result::success;
        }

        if (current_state == LifecycleState::failed)
        {
            state_.store(LifecycleState::shutdown, std::memory_order_release);
            return Result::success;
        }

        if (current_state != LifecycleState::initialized)
        {
            return Result::invalid_state;
        }

        state_.store(LifecycleState::shutting_down, std::memory_order_release);
        const bool cleanup_succeeded = cleanup_started_steps();
        state_.store(LifecycleState::shutdown, std::memory_order_release);

        return cleanup_succeeded ? Result::success : Result::shutdown_failed;
    }

    bool LifecycleController::cleanup_started_steps() noexcept
    {
        bool cleanup_succeeded = true;

        for (auto callback = shutdown_callbacks_.rbegin(); callback != shutdown_callbacks_.rend(); ++callback)
        {
            try
            {
                (*callback)();
            }
            catch (...)
            {
                cleanup_succeeded = false;
            }
        }

        shutdown_callbacks_.clear();
        return cleanup_succeeded;
    }
}
