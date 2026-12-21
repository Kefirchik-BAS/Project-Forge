#include <forge/core/logger.hpp>

#include <algorithm>
#include <utility>

namespace forge::core {

Logger::Logger(const platform::IMonotonicClock& clock, std::size_t capacity)
    : clock_(clock), capacity_(std::max<std::size_t>(capacity, 1)) {}

void Logger::write(LogLevel level,
                   std::string subsystem,
                   std::string event_code,
                   std::string message,
                   std::optional<Uuid> correlation_id) {
    std::lock_guard<std::mutex> lock(mutex_);
    LogRecord record{
        clock_.now(),
        level,
        std::move(subsystem),
        std::move(event_code),
        std::move(message),
        std::move(correlation_id)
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
