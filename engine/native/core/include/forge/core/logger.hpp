#pragma once

#include <cstddef>
#include <cstdint>
#include <deque>
#include <mutex>
#include <string>
#include <string_view>
#include <vector>

namespace forge::core
{
/// @brief Severity levels for structured Core log records.
enum class LogLevel : std::uint8_t
{
    Trace,
    Debug,
    Info,
    Warning,
    Error,
    Critical
};

/// @brief One bounded, structured log record.
struct LogRecord
{
    std::uint64_t timestamp_nanoseconds{};
    LogLevel level{LogLevel::Info};
    std::string subsystem;
    std::string message;
};

/// @brief Thread-safe bounded log buffer used before external log sinks are integrated.
class Logger final
{
public:
    /// @brief Creates a logger with a fixed maximum number of retained records.
    /// @param capacity Maximum retained records; zero is normalized to one.
    explicit Logger(std::size_t capacity = 1024);

    /// @brief Adds a structured record, dropping the oldest record if the buffer is full.
    /// @param level Severity of the record.
    /// @param subsystem Stable subsystem identifier.
    /// @param message Human-readable diagnostic message.
    void Write(LogLevel level, std::string_view subsystem, std::string_view message);

    /// @brief Moves all retained records to the caller and empties the internal buffer.
    /// @return Records in insertion order.
    [[nodiscard]] std::vector<LogRecord> Drain();

    /// @brief Returns the number of records discarded because the bounded buffer was full.
    /// @return Total dropped-record count.
    [[nodiscard]] std::uint64_t DroppedCount() const;

private:
    const std::size_t capacity_;
    mutable std::mutex mutex_;
    std::deque<LogRecord> records_;
    std::uint64_t dropped_count_{};
};
}
