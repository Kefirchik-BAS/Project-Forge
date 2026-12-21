#include "forge/core/engine_core.hpp"

#include <exception>
#include <new>
#include <utility>

namespace forge::core
{
/// @brief Initializes Core services and rolls back partial initialization on failure.
Result EngineCore::Initialize(const EngineConfig& config)
{
    if (config.project_root.empty())
    {
        return Result::InvalidArgument;
    }

    {
        std::scoped_lock lock{mutex_};
        if (state_ != EngineState::Uninitialized)
        {
            return Result::InvalidState;
        }
        state_ = EngineState::Initializing;
        project_root_ = config.project_root;
        diagnostics_path_ = config.diagnostics_path;
    }

    try
    {
        auto jobs = std::make_unique<JobSystem>(config.worker_count);
        {
            std::scoped_lock lock{mutex_};
            jobs_ = std::move(jobs);
            state_ = EngineState::Ready;
        }
        try
        {
            logger_.Write(LogLevel::Info, "Core.Lifecycle", "Engine Core initialized.");
        }
        catch (...)
        {
            // Logging failure must not invalidate an otherwise initialized engine session.
        }
        return Result::Ok;
    }
    catch (const std::bad_alloc&)
    {
        std::scoped_lock lock{mutex_};
        jobs_.reset();
        state_ = EngineState::Failed;
        return Result::OutOfMemory;
    }
    catch (...)
    {
        std::scoped_lock lock{mutex_};
        jobs_.reset();
        state_ = EngineState::Failed;
        return Result::InternalError;
    }
}

/// @brief Stops Core services; repeated calls after shutdown are successful.
Result EngineCore::Shutdown()
{
    JobSystem* jobs = nullptr;
    {
        std::scoped_lock lock{mutex_};
        if (state_ == EngineState::Shutdown)
        {
            return Result::Ok;
        }
        if (state_ != EngineState::Ready && state_ != EngineState::Failed)
        {
            return Result::InvalidState;
        }
        state_ = EngineState::ShuttingDown;
        jobs = jobs_.get();
    }

    if (jobs != nullptr)
    {
        jobs->Shutdown();
    }

    try
    {
        logger_.Write(LogLevel::Info, "Core.Lifecycle", "Engine Core shut down.");
    }
    catch (...)
    {
        // Shutdown must complete even when the diagnostic buffer cannot allocate.
    }
    {
        std::scoped_lock lock{mutex_};
        jobs_.reset();
        state_ = EngineState::Shutdown;
    }
    return Result::Ok;
}

/// @brief Returns the current lifecycle state.
EngineState EngineCore::State() const
{
    std::scoped_lock lock{mutex_};
    return state_;
}

/// @brief Returns the structured Core logger.
Logger& EngineCore::GetLogger()
{
    return logger_;
}

/// @brief Returns the tracked allocator service.
MemoryTracker& EngineCore::GetMemoryTracker()
{
    return memory_tracker_;
}

/// @brief Returns the job system when Core initialization succeeded.
JobSystem* EngineCore::GetJobSystem()
{
    std::scoped_lock lock{mutex_};
    return state_ == EngineState::Ready ? jobs_.get() : nullptr;
}
}
