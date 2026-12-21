#include <forge/platform/host/system_monotonic_clock.hpp>

#include <chrono>

namespace forge::platform::host {

IMonotonicClock::TimePoint SystemMonotonicClock::now() const noexcept {
    // steady_clock is selected because it cannot move backwards when the wall clock is adjusted.
    return std::chrono::steady_clock::now();
}

} // namespace forge::platform::host
