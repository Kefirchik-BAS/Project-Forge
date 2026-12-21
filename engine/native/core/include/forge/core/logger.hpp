#pragma once

#include <forge/core/uuid.hpp>
#include <forge/platform/clock.hpp>

#include <cstddef>
#include <cstdint>
#include <deque>
#include <mutex>
#include <optional>
#include <string>
#include <vector>

namespace forge::core {

/// Defines stable severity levels for structured engine log records.
enum class LogLevel : std::uint8_t {
    Trace,
    Debug,
    Info,
    Warning,
    Error,
    Critical
};

/// Stores one bounded structured log event with a monotonic timestamp and optional correlation ID.
struct LogRecord {
    platform::IMonotonicClock::TimePoint timestamp;
    LogLevel level{LogLevel::Info};
    std::string subsystem;
    std::string event_code;
    std::string message;
    std::optional<Uuid> correlation_id;
    bool truncated{false};
};

/// Provides a thread-safe bounded log buffer without owning the injected platform clock.
class Logger {
public:
    /// Creates a logger whose clock reference must outlive the logger; zero capacity is clamped to one.
    explicit Logger(const platform::IMonotonicClock& clock, std::size_t capacity = 4096);

    /// Appends a bounded structured record; oversized text fields are truncated and counted as such.
    void write(LogLevel level,
               std::string subsystem,
               std::string event_code,
               std::string message,
               std::optional<Uuid> correlation_id = std::nullopt);

    /// Returns a stable copy of the currently retained records in chronological insertion order.
    [[nodiscard]] std::vector<LogRecord> snapshot() const;

    /// Returns the cumulative number of records discarded because the buffer reached capacity.
    [[nodiscard]] std::uint64_t dropped_count() const;

    /// Removes all retained records and resets the dropped-record counter.
    void clear();

private:
    const platform::IMonotonicClock& clock_;
    const std::size_t capacity_;
    mutable std::mutex mutex_;
    std::deque<LogRecord> records_;
    std::uint64_t dropped_count_{0};
};

} // namespace forge::core
