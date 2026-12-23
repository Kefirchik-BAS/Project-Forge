#pragma once

#include <forge/platform/clock.hpp>

namespace forge::platform::host {

/// Provides the standard-library implementation of the Platform monotonic clock contract.
class SystemMonotonicClock final : public IMonotonicClock {
public:
    /// Reads the current steady-clock timestamp without allocating memory.
    [[nodiscard]] TimePoint now() const noexcept override;
};

} // namespace forge::platform::host
