#include <forge/core/job_system.hpp>

#include <algorithm>
#include <array>
#include <exception>
#include <limits>
#include <new>
#include <system_error>
#include <utility>

namespace forge::core {

struct JobSystem::JobRecord {
    JobId id{0};
    JobOptions options;
    Task task;
    std::shared_ptr<std::atomic_bool> cancellation;
    JobStatus status{JobStatus::Queued};
    std::optional<Error> error;
    std::size_t active_waiters{0};
};

struct JobSystem::State {
    /// Stores validated configuration and initializes an empty scheduler state.
    explicit State(Config value)
        : config(value) {}

    Config config;
    mutable std::mutex mutex;
    std::condition_variable work_changed;
    std::condition_variable state_changed;
    std::map<JobId, JobRecord> jobs;
    std::array<std::deque<JobId>, 3> ready_queues;
    JobId next_id{1};
    std::size_t pending_jobs{0};
    std::size_t workers_alive{0};
    bool started{false};
    bool accepting{false};
    bool stopping{false};
};

CancellationToken::CancellationToken(std::shared_ptr<const std::atomic_bool> state) noexcept
    : state_(std::move(state)) {}

bool CancellationToken::is_cancelled() const noexcept {
    return state_ != nullptr && state_->load(std::memory_order_acquire);
}

JobSystem::JobSystem()
    : JobSystem(Config{}) {}

JobSystem::JobSystem(Config config)
    : state_(std::make_shared<State>(config)) {}

JobSystem::~JobSystem() {
    // Destruction is a final ownership boundary; wait for cooperative tasks before joining worker threads.
    static_cast<void>(shutdown(std::chrono::milliseconds::max()));
}

bool JobSystem::is_terminal(JobStatus status) noexcept {
    return status == JobStatus::Succeeded ||
           status == JobStatus::Failed ||
           status == JobStatus::Cancelled;
}

std::size_t JobSystem::priority_index(JobPriority priority) noexcept {
    return static_cast<std::size_t>(priority);
}

Result<void> JobSystem::start() {
    std::lock_guard<std::mutex> lifecycle_lock(lifecycle_mutex_);

    const std::size_t requested_workers = state_->config.worker_count;
    if (state_->config.max_pending_jobs == 0 || state_->config.max_completed_jobs == 0 || requested_workers > 64) {
        return Result<void>::failure(
            Error{ErrorCode::InvalidArgument, "core.jobs",
                  "JobSystem requires positive pending/completed history limits and no more than 64 workers."});
    }

    std::size_t worker_count = requested_workers;
    if (worker_count == 0) {
        worker_count = static_cast<std::size_t>(std::thread::hardware_concurrency());
        worker_count = std::clamp<std::size_t>(worker_count, 1, 64);
    }

    {
        std::lock_guard<std::mutex> lock(state_->mutex);
        if (state_->started) {
            return Result<void>::failure(
                Error{ErrorCode::InvalidState, "core.jobs",
                      "JobSystem is already started."});
        }
        state_->started = true;
        state_->accepting = true;
        state_->stopping = false;
        state_->workers_alive = 0;
    }

    try {
        workers_.reserve(worker_count);
    } catch (const std::bad_alloc&) {
        std::lock_guard<std::mutex> lock(state_->mutex);
        state_->started = false;
        state_->accepting = false;
        return Result<void>::failure(
            Error{ErrorCode::OutOfMemory, "core.jobs",
                  "Unable to allocate worker-thread storage."});
    }

    for (std::size_t index = 0; index < worker_count; ++index) {
        {
            std::lock_guard<std::mutex> lock(state_->mutex);
            ++state_->workers_alive;
        }

        try {
            workers_.emplace_back(&JobSystem::worker_loop, state_);
        } catch (const std::exception& exception) {
            {
                std::lock_guard<std::mutex> lock(state_->mutex);
                --state_->workers_alive;
                state_->accepting = false;
                state_->stopping = true;
            }
            state_->work_changed.notify_all();

            {
                std::unique_lock<std::mutex> lock(state_->mutex);
                state_->state_changed.wait(lock, [this]() {
                    return state_->workers_alive == 0;
                });
            }
            for (std::thread& worker : workers_) {
                if (worker.joinable()) {
                    worker.join();
                }
            }
            workers_.clear();
            {
                std::lock_guard<std::mutex> lock(state_->mutex);
                state_->started = false;
                state_->stopping = false;
            }
            return Result<void>::failure(
                Error{ErrorCode::InternalError, "core.jobs",
                      std::string("Unable to create worker thread: ") + exception.what()});
        }
    }

    return Result<void>::success();
}

Result<JobId> JobSystem::submit(JobOptions options, Task task) {
    if (!task || options.name.empty() || options.name.size() > 128 ||
        options.dependencies.size() > 64 ||
        priority_index(options.priority) >= state_->ready_queues.size()) {
        return Result<JobId>::failure(
            Error{ErrorCode::InvalidArgument, "core.jobs",
                  "Job submission requires a task, a name of at most 128 characters, valid priority and at most 64 dependencies."});
    }

    for (std::size_t index = 0; index < options.dependencies.size(); ++index) {
        for (std::size_t other = index + 1; other < options.dependencies.size(); ++other) {
            if (options.dependencies[index] == options.dependencies[other]) {
                return Result<JobId>::failure(
                    Error{ErrorCode::InvalidArgument, "core.jobs",
                          "A job dependency list may not contain duplicate identifiers."});
            }
        }
    }

    std::lock_guard<std::mutex> lock(state_->mutex);
    if (!state_->accepting || state_->stopping) {
        return Result<JobId>::failure(
            Error{ErrorCode::InvalidState, "core.jobs",
                  "JobSystem is not accepting new work."});
    }
    if (state_->pending_jobs >= state_->config.max_pending_jobs) {
        return Result<JobId>::failure(
            Error{ErrorCode::QueueFull, "core.jobs",
                  "The configured maximum number of pending jobs has been reached."});
    }
    if (state_->next_id == 0) {
        return Result<JobId>::failure(
            Error{ErrorCode::ResourceExhausted, "core.jobs",
                  "The JobSystem identifier space is exhausted."});
    }

    bool waiting_for_dependency = false;
    bool failed_dependency = false;
    for (const JobId dependency_id : options.dependencies) {
        const auto dependency = state_->jobs.find(dependency_id);
        if (dependency == state_->jobs.end()) {
            return Result<JobId>::failure(
                Error{ErrorCode::NotFound, "core.jobs",
                      "A submitted job dependency does not exist."});
        }
        if (dependency->second.status == JobStatus::Failed ||
            dependency->second.status == JobStatus::Cancelled) {
            failed_dependency = true;
        } else if (dependency->second.status != JobStatus::Succeeded) {
            waiting_for_dependency = true;
        }
    }

    const JobId id = state_->next_id;
    try {
        auto cancellation = std::make_shared<std::atomic_bool>(false);
        JobRecord record{
            id,
            std::move(options),
            std::move(task),
            std::move(cancellation),
            failed_dependency ? JobStatus::Cancelled :
                (waiting_for_dependency ? JobStatus::WaitingDependencies : JobStatus::Queued),
            std::nullopt
        };

        if (failed_dependency) {
            record.error = Error{
                ErrorCode::DependencyFailed, "core.jobs",
                "The job was cancelled because a prerequisite had already failed or been cancelled."
            };
        }

        const auto [entry, inserted] = state_->jobs.emplace(id, std::move(record));
        if (!inserted) {
            return Result<JobId>::failure(
                Error{ErrorCode::InternalError, "core.jobs",
                      "The monotonically increasing JobId unexpectedly collided with an existing record."});
        }

        if (!failed_dependency && !waiting_for_dependency) {
            try {
                state_->ready_queues[priority_index(entry->second.options.priority)].push_back(id);
            } catch (const std::bad_alloc&) {
                state_->jobs.erase(entry);
                return Result<JobId>::failure(
                    Error{ErrorCode::OutOfMemory, "core.jobs",
                          "Unable to allocate ready-queue storage for the submitted job."});
            }
        } else if (!failed_dependency) {
            ++state_->pending_jobs;
        }

        ++state_->next_id;
        if (failed_dependency) {
            prune_completed_locked(*state_);
        }
        if (!failed_dependency && !waiting_for_dependency) {
            ++state_->pending_jobs;
            state_->work_changed.notify_one();
        }
    } catch (const std::bad_alloc&) {
        return Result<JobId>::failure(
            Error{ErrorCode::OutOfMemory, "core.jobs",
                  "Unable to allocate job scheduler state."});
    }

    return Result<JobId>::success(id);
}

Result<void> JobSystem::cancel(JobId id) {
    std::lock_guard<std::mutex> lock(state_->mutex);
    const auto found = state_->jobs.find(id);
    if (found == state_->jobs.end()) {
        return Result<void>::failure(
            Error{ErrorCode::NotFound, "core.jobs", "The requested JobId does not exist."});
    }

    JobRecord& job = found->second;
    if (is_terminal(job.status)) {
        return Result<void>::failure(
            Error{ErrorCode::InvalidState, "core.jobs",
                  "A terminal job cannot be cancelled again."});
    }
    if (!job.options.cancellable) {
        return Result<void>::failure(
            Error{ErrorCode::InvalidState, "core.jobs",
                  "This job was submitted as non-cancellable."});
    }

    job.cancellation->store(true, std::memory_order_release);
    if (job.status == JobStatus::WaitingDependencies || job.status == JobStatus::Queued) {
        if (job.status == JobStatus::Queued) {
            auto& queue = state_->ready_queues[priority_index(job.options.priority)];
            std::erase(queue, id);
        }
        job.status = JobStatus::Cancelled;
        job.error = Error{ErrorCode::Cancelled, "core.jobs", "The job was cancelled before execution."};
        job.task = {};
        --state_->pending_jobs;
        refresh_waiting_locked(*state_);
        prune_completed_locked(*state_);
        state_->state_changed.notify_all();
    }
    return Result<void>::success();
}

Result<JobSnapshot> JobSystem::wait(JobId id, std::chrono::milliseconds timeout) {
    if (timeout.count() < 0) {
        return Result<JobSnapshot>::failure(
            Error{ErrorCode::InvalidArgument, "core.jobs",
                  "Job wait timeout must not be negative."});
    }

    std::unique_lock<std::mutex> lock(state_->mutex);
    const auto found = state_->jobs.find(id);
    if (found == state_->jobs.end()) {
        return Result<JobSnapshot>::failure(
            Error{ErrorCode::NotFound, "core.jobs", "The requested JobId does not exist."});
    }

    ++found->second.active_waiters;
    const auto release_waiter = [this, id]() {
        const auto current = state_->jobs.find(id);
        if (current != state_->jobs.end() && current->second.active_waiters > 0) {
            --current->second.active_waiters;
        }
        prune_completed_locked(*state_);
    };

    const auto completed = [this, id]() {
        const auto job = state_->jobs.find(id);
        return job == state_->jobs.end() || is_terminal(job->second.status);
    };

    bool finished = completed();
    if (!finished && timeout == std::chrono::milliseconds::max()) {
        state_->state_changed.wait(lock, completed);
        finished = true;
    } else if (!finished) {
        finished = state_->state_changed.wait_for(lock, timeout, completed);
    }

    if (!finished) {
        release_waiter();
        return Result<JobSnapshot>::failure(
            Error{ErrorCode::Timeout, "core.jobs",
                  "The job did not reach a terminal state before the wait timeout."});
    }

    const auto completed_job = state_->jobs.find(id);
    if (completed_job == state_->jobs.end()) {
        release_waiter();
        return Result<JobSnapshot>::failure(
            Error{ErrorCode::NotFound, "core.jobs",
                  "The completed job has expired from the bounded history window."});
    }
    const JobSnapshot snapshot{completed_job->second.id,
                               completed_job->second.status,
                               completed_job->second.error};
    release_waiter();
    return Result<JobSnapshot>::success(snapshot);
}

Result<void> JobSystem::shutdown(std::chrono::milliseconds timeout) {
    if (timeout.count() < 0) {
        return Result<void>::failure(
            Error{ErrorCode::InvalidArgument, "core.jobs",
                  "JobSystem shutdown timeout must not be negative."});
    }

    std::lock_guard<std::mutex> lifecycle_lock(lifecycle_mutex_);
    for (const std::thread& worker : workers_) {
        if (worker.joinable() && worker.get_id() == std::this_thread::get_id()) {
            return Result<void>::failure(
                Error{ErrorCode::InvalidState, "core.jobs",
                      "A worker thread cannot synchronously shut down its own JobSystem."});
        }
    }

    {
        std::unique_lock<std::mutex> lock(state_->mutex);
        if (!state_->started) {
            return Result<void>::success();
        }

        if (!state_->stopping) {
            state_->accepting = false;
            state_->stopping = true;
            for (auto& [id, job] : state_->jobs) {
                static_cast<void>(id);
                if (job.status == JobStatus::WaitingDependencies || job.status == JobStatus::Queued) {
                    job.cancellation->store(true, std::memory_order_release);
                    job.status = JobStatus::Cancelled;
                    job.error = Error{
                        ErrorCode::Cancelled, "core.jobs",
                        "The job was cancelled because JobSystem shutdown began."
                    };
                    job.task = {};
                    --state_->pending_jobs;
                } else if (job.status == JobStatus::Running && job.options.cancellable) {
                    job.cancellation->store(true, std::memory_order_release);
                }
            }
            for (auto& queue : state_->ready_queues) {
                queue.clear();
            }
            prune_completed_locked(*state_);
            state_->state_changed.notify_all();
        }
        state_->work_changed.notify_all();

        const auto workers_stopped = [this]() {
            return state_->workers_alive == 0;
        };
        bool stopped = workers_stopped();
        if (!stopped && timeout == std::chrono::milliseconds::max()) {
            state_->state_changed.wait(lock, workers_stopped);
            stopped = true;
        } else if (!stopped) {
            stopped = state_->state_changed.wait_for(lock, timeout, workers_stopped);
        }
        if (!stopped) {
            return Result<void>::failure(
                Error{ErrorCode::Timeout, "core.jobs",
                      "One or more running jobs did not stop before the shutdown timeout."});
        }
    }

    for (std::thread& worker : workers_) {
        if (worker.joinable()) {
            worker.join();
        }
    }
    workers_.clear();

    {
        std::lock_guard<std::mutex> lock(state_->mutex);
        state_->started = false;
        state_->accepting = false;
        state_->stopping = false;
    }
    return Result<void>::success();
}

std::size_t JobSystem::pending_count() const {
    std::lock_guard<std::mutex> lock(state_->mutex);
    return state_->pending_jobs;
}

bool JobSystem::is_running() const {
    std::lock_guard<std::mutex> lock(state_->mutex);
    return state_->started && state_->accepting && !state_->stopping;
}

void JobSystem::worker_loop(const std::shared_ptr<State>& state) {
    while (true) {
        JobId id = 0;
        Task task;
        std::shared_ptr<std::atomic_bool> cancellation;

        {
            std::unique_lock<std::mutex> lock(state->mutex);
            state->work_changed.wait(lock, [&state]() {
                if (state->stopping) {
                    return true;
                }
                for (const auto& queue : state->ready_queues) {
                    if (!queue.empty()) {
                        return true;
                    }
                }
                return false;
            });

            bool has_ready = false;
            for (const auto& queue : state->ready_queues) {
                has_ready = has_ready || !queue.empty();
            }
            if (state->stopping && !has_ready) {
                if (state->workers_alive > 0) {
                    --state->workers_alive;
                }
                state->state_changed.notify_all();
                return;
            }

            for (std::size_t priority = state->ready_queues.size(); priority > 0; --priority) {
                auto& queue = state->ready_queues[priority - 1];
                if (!queue.empty()) {
                    id = queue.front();
                    queue.pop_front();
                    break;
                }
            }

            const auto found = state->jobs.find(id);
            if (found == state->jobs.end() || found->second.status != JobStatus::Queued) {
                continue;
            }

            JobRecord& job = found->second;
            if (job.cancellation->load(std::memory_order_acquire)) {
                job.status = JobStatus::Cancelled;
                job.error = Error{ErrorCode::Cancelled, "core.jobs", "The queued job was cancelled before execution."};
                job.task = {};
                --state->pending_jobs;
                refresh_waiting_locked(*state);
                prune_completed_locked(*state);
                state->state_changed.notify_all();
                continue;
            }

            job.status = JobStatus::Running;
            task = std::move(job.task);
            cancellation = job.cancellation;
        }

        Result<void> result = Result<void>::success();
        try {
            result = task(CancellationToken(cancellation));
        } catch (const std::bad_alloc&) {
            result = Result<void>::failure(
                Error{ErrorCode::OutOfMemory, "core.jobs", "A job exhausted memory while executing."});
        } catch (const std::exception& exception) {
            result = Result<void>::failure(
                Error{ErrorCode::InternalError, "core.jobs",
                      std::string("A job threw an exception: ") + exception.what()});
        } catch (...) {
            result = Result<void>::failure(
                Error{ErrorCode::InternalError, "core.jobs",
                      "A job threw an unknown exception."});
        }

        {
            std::lock_guard<std::mutex> lock(state->mutex);
            const auto found = state->jobs.find(id);
            if (found != state->jobs.end()) {
                JobRecord& job = found->second;
                job.task = {};
                if (!result) {
                    job.status = result.error().code == ErrorCode::Cancelled
                        ? JobStatus::Cancelled
                        : JobStatus::Failed;
                    job.error = result.error();
                } else if (cancellation->load(std::memory_order_acquire)) {
                    job.status = JobStatus::Cancelled;
                    job.error = Error{
                        ErrorCode::Cancelled, "core.jobs",
                        "The job completed after a cancellation request."
                    };
                } else {
                    job.status = JobStatus::Succeeded;
                    job.error.reset();
                }
                --state->pending_jobs;
                refresh_waiting_locked(*state);
                prune_completed_locked(*state);
            }
            state->state_changed.notify_all();
        }
    }
}

void JobSystem::refresh_waiting_locked(State& state) {
    bool changed = true;
    while (changed) {
        changed = false;
        for (auto& [id, job] : state.jobs) {
            if (job.status != JobStatus::WaitingDependencies) {
                continue;
            }

            bool waiting = false;
            bool failed = false;
            for (const JobId dependency_id : job.options.dependencies) {
                const auto dependency = state.jobs.find(dependency_id);
                if (dependency == state.jobs.end() ||
                    dependency->second.status == JobStatus::Failed ||
                    dependency->second.status == JobStatus::Cancelled) {
                    failed = true;
                    break;
                }
                if (dependency->second.status != JobStatus::Succeeded) {
                    waiting = true;
                }
            }

            if (failed) {
                job.status = JobStatus::Cancelled;
                job.error = Error{
                    ErrorCode::DependencyFailed, "core.jobs",
                    "The job was cancelled because a prerequisite failed or was cancelled."
                };
                job.task = {};
                --state.pending_jobs;
                changed = true;
                state.state_changed.notify_all();
            } else if (!waiting) {
                try {
                    state.ready_queues[priority_index(job.options.priority)].push_back(id);
                    job.status = JobStatus::Queued;
                    changed = true;
                    state.work_changed.notify_one();
                } catch (const std::bad_alloc&) {
                    job.status = JobStatus::Failed;
                    job.error = Error{
                        ErrorCode::OutOfMemory, "core.jobs",
                        "Unable to allocate ready-queue storage for a dependency-ready job."
                    };
                    job.task = {};
                    --state.pending_jobs;
                    changed = true;
                    state.state_changed.notify_all();
                }
            }
        }
    }
    prune_completed_locked(state);
}

/// Removes the oldest terminal records that are not prerequisites of active waiting jobs.
void JobSystem::prune_completed_locked(State& state) {
    std::size_t completed_count = 0;
    for (const auto& [id, job] : state.jobs) {
        static_cast<void>(id);
        if (is_terminal(job.status)) {
            ++completed_count;
        }
    }

    while (completed_count > state.config.max_completed_jobs) {
        auto removable = state.jobs.end();
        for (auto candidate = state.jobs.begin(); candidate != state.jobs.end(); ++candidate) {
            if (!is_terminal(candidate->second.status) || candidate->second.active_waiters > 0) {
                continue;
            }

            bool referenced_by_waiting_job = false;
            for (const auto& [dependent_id, dependent] : state.jobs) {
                static_cast<void>(dependent_id);
                if (dependent.status != JobStatus::WaitingDependencies) {
                    continue;
                }
                if (std::find(
                        dependent.options.dependencies.begin(),
                        dependent.options.dependencies.end(),
                        candidate->first) != dependent.options.dependencies.end()) {
                    referenced_by_waiting_job = true;
                    break;
                }
            }

            if (!referenced_by_waiting_job) {
                removable = candidate;
                break;
            }
        }

        if (removable == state.jobs.end()) {
            break;
        }
        state.jobs.erase(removable);
        --completed_count;
    }
}

} // namespace forge::core
