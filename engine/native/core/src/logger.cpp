#include "forge/core/logger.hpp"

#include <algorithm>
#include <chrono>
#include <utility>

namespace forge::core
{
/// @brief Creates a logger with a fixed maximum number of retained records.
Logger::Logger(const std::size_t capacity)
    : capacity_(std::max<std::size_t>(capacity, 1))
{
}

/// @brief Adds a structured record, dropping the oldest record if the buffer is full.
void Logger::Write(
    const LogLevel level,
    const std::string_view subsystem,
    const std::string_view message)
{
    const auto now = std::chrono::steady_clock::now().time_since_epoch();
    const auto timestamp = static_cast<std::uint64_t>(
        std::chrono::duration_cast<std::chrono::nanoseconds>(now).count());

    LogRecord record{
        timestamp,
        level,
        std::string{subsystem.substr(0, 128)},
        std::string{message.substr(0, 4096)}
    };

    std::scoped_lock lock{mutex_};
    if (records_.size() == capacity_)
    {
        records_.pop_front();
        ++dropped_count_;
    }
    records_.push_back(std::move(record));
}

/// @brief Moves all retained records to the caller and empties the internal buffer.
std::vector<LogRecord> Logger::Drain()
{
    std::scoped_lock lock{mutex_};
    std::vector<LogRecord> result;
    result.reserve(records_.size());
    while (!records_.empty())
    {
        result.push_back(std::move(records_.front()));
        records_.pop_front();
    }
    return result;
}

/// @brief Returns the number of records discarded because the bounded buffer was full.
std::uint64_t Logger::DroppedCount() const
{
    std::scoped_lock lock{mutex_};
    return dropped_count_;
}
}
