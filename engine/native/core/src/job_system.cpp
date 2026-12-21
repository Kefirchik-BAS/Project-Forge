#include "forge/core/job_system.hpp"

#include <algorithm>
#include <exception>
#include <stdexcept>
#include <utility>

namespace forge::core
{
/// @brief Starts a bounded worker pool.
JobSystem::JobSystem(const std::size_t worker_count, const std::size_t queue_capacity)
    : queue_capacity_(std::max<std::size_t>(queue_capacity, 1))
{
    const unsigned int hardware_threads = std::max(1U, std::thread::hardware_concurrency());
    const std::size_t default_count = std::min<std::size_t>(
        std::max<std::size_t>(hardware_threads > 1 ? hardware_threads - 1 : 1, 1),
        8);
    const std::size_t selected_count = std::max<std::size_t>(
        worker_count == 0 ? default_count : worker_count,
        1);

    try
    {
        workers_.reserve(selected_count);
        for (std::size_t index = 0; index < selected_count; ++index)
        {
            workers_.emplace_back([this] { WorkerLoop(); });
        }
    }
    catch (...)
    {
        Shutdown();
        throw;
    }
}

/// @brief Stops accepting tasks, drains queued work and joins all worker threads.
JobSystem::~JobSystem()
{
    Shutdown();
}

/// @brief Submits one task unless the queue is full or shutdown has begun.
std::optional<std::future<void>> JobSystem::Submit(std::function<void()> task)
{
    if (!task)
    {
        return std::nullopt;
    }

    auto item = std::make_shared<Task>();
    item->work = std::move(task);
    std::future<void> future = item->completion.get_future();

    {
        std::scoped_lock lock{mutex_};
        if (stopping_ || queue_.size() >= queue_capacity_)
        {
            return std::nullopt;
        }
        queue_.push_back(std::move(item));
    }

    condition_.notify_one();
    return std::optional<std::future<void>>{std::move(future)};
}

/// @brief Stops the worker pool and waits for all accepted tasks to finish.
void JobSystem::Shutdown()
{
    {
        std::scoped_lock lock{mutex_};
        if (stopping_ && workers_.empty())
        {
            return;
        }
        stopping_ = true;
    }

    condition_.notify_all();
    for (std::thread& worker : workers_)
    {
        if (worker.joinable())
        {
            worker.join();
        }
    }
    workers_.clear();
}

/// @brief Returns the number of worker threads created by this pool.
std::size_t JobSystem::WorkerCount() const
{
    std::scoped_lock lock{mutex_};
    return workers_.size();
}

/// @brief Returns the number of tasks waiting in the bounded queue.
std::size_t JobSystem::QueueSize() const
{
    std::scoped_lock lock{mutex_};
    return queue_.size();
}

/// @brief Waits for queued work, executes tasks and publishes completion or exceptions.
void JobSystem::WorkerLoop()
{
    while (true)
    {
        std::shared_ptr<Task> task;
        {
            std::unique_lock lock{mutex_};
            condition_.wait(lock, [this] { return stopping_ || !queue_.empty(); });
            if (queue_.empty() && stopping_)
            {
                return;
            }
            task = std::move(queue_.front());
            queue_.pop_front();
        }

        try
        {
            task->work();
            task->completion.set_value();
        }
        catch (...)
        {
            task->completion.set_exception(std::current_exception());
        }
    }
}
}
