#include <forge/core/logger.hpp>

#include <algorithm>
#include <utility>

namespace forge::core {
namespace {

constexpr std::size_t kMaxSubsystemLength = 128;
constexpr std::size_t kMaxEventCodeLength = 128;
constexpr std::size_t kMaxMessageLength = 16 * 1024;

/// Truncates one log field to its configured bound and reports whether data was removed.
void truncate_field(std::string& value, std::size_t maximum_length, bool& truncated) {
    if (value.size() > maximum_length) {
        value.resize(maximum_length);
        truncated = true;
    }
}

} // namespace

Logger::Logger(const platform::IMonotonicClock& clock, std::size_t capacity)
    : clock_(clock), capacity_(std::max<std::size_t>(capacity, 1)) {}

void Logger::write(LogLevel level,
                   std::string subsystem,
                   std::string event_code,
                   std::string message,
                   std::optional<Uuid> correlation_id) {
    bool truncated = false;
    truncate_field(subsystem, kMaxSubsystemLength, truncated);
    truncate_field(event_code, kMaxEventCodeLength, truncated);
    truncate_field(message, kMaxMessageLength, truncated);

    std::lock_guard<std::mutex> lock(mutex_);
    LogRecord record{
        clock_.now(),
        level,
        std::move(subsystem),
        std::move(event_code),
        std::move(message),
        std::move(correlation_id),
        truncated
    };

    if (records_.size() == capacity_) {
        records_.pop_front();
        ++dropped_count_;
    }
    records_.push_back(std::move(record));
}

std::vector<LogRecord> Logger::snapshot() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return std::vector<LogRecord>(records_.begin(), records_.end());
}

std::uint64_t Logger::dropped_count() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return dropped_count_;
}

void Logger::clear() {
    std::lock_guard<std::mutex> lock(mutex_);
    records_.clear();
    dropped_count_ = 0;
}

} // namespace forge::core
