#pragma once

#include <chrono>

namespace forge::platform {

/// Defines the process-wide monotonic clock contract used for durations and ordering.
class IMonotonicClock {
public:
    using TimePoint = std::chrono::steady_clock::time_point;

    /// Destroys the clock interface without imposing ownership on its implementation.
    virtual ~IMonotonicClock() = default;

    /// Returns a monotonic timestamp; the value is not a wall-clock date or time.
    [[nodiscard]] virtual TimePoint now() const noexcept = 0;
};

} // namespace forge::platform
