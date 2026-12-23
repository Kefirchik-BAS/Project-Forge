#pragma once

#include <forge/core/error.hpp>
#include <forge/core/result.hpp>

#include <atomic>
#include <chrono>
#include <condition_variable>
#include <cstddef>
#include <cstdint>
#include <deque>
#include <functional>
#include <map>
#include <memory>
#include <mutex>
#include <optional>
#include <string>
#include <thread>
#include <vector>

namespace forge::core {

using JobId = std::uint64_t;

/// Defines scheduling priority; higher-priority ready work is selected first.
enum class JobPriority : std::uint8_t {
    Low = 0,
    Normal = 1,
    High = 2
};

/// Describes the lifecycle state of one submitted job.
enum class JobStatus : std::uint8_t {
    WaitingDependencies,
    Queued,
    Running,
    Succeeded,
    Failed,
    Cancelled
};

/// Exposes cooperative cancellation state to a running job without granting mutation access.
class CancellationToken {
public:
    /// Creates a token that is not associated with a cancellable job.
    CancellationToken() = default;

    /// Reports whether cancellation has been requested for the associated job.
    [[nodiscard]] bool is_cancelled() const noexcept;

private:
    friend class JobSystem;

    /// Binds the token to the shared atomic cancellation flag owned by one job record.
    explicit CancellationToken(std::shared_ptr<const std::atomic_bool> state) noexcept;

    std::shared_ptr<const std::atomic_bool> state_;
};

/// Describes the scheduling policy and prerequisite jobs for one submitted task.
struct JobOptions {
    std::string name;
    JobPriority priority{JobPriority::Normal};
    std::vector<JobId> dependencies;
    bool cancellable{true};
};

/// Provides an immutable snapshot of a job's externally observable state.
struct JobSnapshot {
    JobId id{0};
    JobStatus status{JobStatus::Queued};
    std::optional<Error> error;
};

/// Provides a bounded, priority-aware worker pool with cooperative cancellation and task dependencies.
class JobSystem {
public:
    /// Defines worker and pending-job limits; zero worker_count selects a bounded hardware-based default.
    struct Config {
        std::size_t worker_count{0};
        std::size_t max_pending_jobs{1024};
        std::size_t max_completed_jobs{4096};
    };

    /// Represents one job body; cancellation should be checked at safe interruption points.
    using Task = std::function<Result<void>(const CancellationToken&)>;

    /// Creates a stopped JobSystem; start() must succeed before work can be submitted.
    JobSystem();

    /// Creates a stopped JobSystem with explicit worker and pending-job limits.
    explicit JobSystem(Config config);

    /// Requests cancellation and joins all workers before releasing shared state.
    ~JobSystem();

    /// Prevents copying worker ownership and mutable scheduling state.
    JobSystem(const JobSystem&) = delete;

    /// Prevents copy assignment of worker ownership and mutable scheduling state.
    JobSystem& operator=(const JobSystem&) = delete;

    /// Prevents moving a live worker pool and invalidating worker ownership.
    JobSystem(JobSystem&&) = delete;

    /// Prevents move assignment of a live worker pool.
    JobSystem& operator=(JobSystem&&) = delete;

    /// Starts the configured worker threads; repeated start while active is rejected.
    [[nodiscard]] Result<void> start();

    /// Submits a task with optional dependencies and returns its stable, never-reused identifier.
    [[nodiscard]] Result<JobId> submit(JobOptions options, Task task);

    /// Requests cooperative cancellation or cancels a queued/dependency-waiting job immediately.
    [[nodiscard]] Result<void> cancel(JobId id);

    /// Waits for a terminal job state up to timeout and returns its final status snapshot.
    [[nodiscard]] Result<JobSnapshot> wait(JobId id, std::chrono::milliseconds timeout);

    /// Stops accepting work, cancels pending tasks and waits for running tasks up to timeout.
    [[nodiscard]] Result<void> shutdown(std::chrono::milliseconds timeout);

    /// Returns the number of submitted jobs that have not reached a terminal state.
    [[nodiscard]] std::size_t pending_count() const;

    /// Reports whether the system is started and currently accepting new jobs.
    [[nodiscard]] bool is_running() const;

private:
    struct JobRecord;
    struct State;

    /// Runs one worker loop against shared scheduler state until shutdown completes.
    static void worker_loop(const std::shared_ptr<State>& state);

    /// Promotes ready dependency-waiting jobs and propagates failed prerequisites while the state lock is held.
    static void refresh_waiting_locked(State& state);

    /// Removes the oldest unreferenced terminal records when completed-job history exceeds its configured bound.
    static void prune_completed_locked(State& state);

    /// Reports whether a job state is terminal and can no longer transition.
    [[nodiscard]] static bool is_terminal(JobStatus status) noexcept;

    /// Converts a validated priority to its corresponding ready-queue index.
    [[nodiscard]] static std::size_t priority_index(JobPriority priority) noexcept;

    std::shared_ptr<State> state_;
    std::mutex lifecycle_mutex_;
    std::vector<std::thread> workers_;
};

} // namespace forge::core
