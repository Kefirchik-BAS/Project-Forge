#pragma once

#include <cstddef>
#include <deque>
#include <future>
#include <functional>
#include <memory>
#include <mutex>
#include <optional>
#include <condition_variable>
#include <thread>
#include <vector>

namespace forge::core
{
/// @brief Bounded worker pool for independent background tasks.
class JobSystem final
{
public:
    /// @brief Starts a bounded worker pool.
    /// @param worker_count Requested workers; zero selects a conservative hardware-based default.
    /// @param queue_capacity Maximum queued tasks; zero is normalized to one.
    explicit JobSystem(std::size_t worker_count = 0, std::size_t queue_capacity = 4096);

    /// @brief Stops accepting tasks, drains queued work and joins all worker threads.
    ~JobSystem();

    /// @brief Submits one task unless the queue is full or shutdown has begun.
    /// @param task Callable work item.
    /// @return Future for task completion, or an empty optional when submission is rejected.
    [[nodiscard]] std::optional<std::future<void>> Submit(std::function<void()> task);

    /// @brief Stops the worker pool and waits for all accepted tasks to finish.
    void Shutdown();

    /// @brief Returns the number of worker threads created by this pool.
    [[nodiscard]] std::size_t WorkerCount() const;

    /// @brief Returns the number of tasks waiting in the bounded queue.
    [[nodiscard]] std::size_t QueueSize() const;

private:
    struct Task
    {
        std::function<void()> work;
        std::promise<void> completion;
    };

    /// @brief Waits for queued work, executes tasks and publishes completion or exceptions.
    void WorkerLoop();

    const std::size_t queue_capacity_;
    mutable std::mutex mutex_;
    std::condition_variable condition_;
    std::deque<std::shared_ptr<Task>> queue_;
    std::vector<std::thread> workers_;
    bool stopping_{};
};
}
