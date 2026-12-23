#include <forge/platform/host/system_monotonic_clock.hpp>

#include <iostream>

/// Verifies that the system monotonic clock does not move backwards between consecutive reads.
int main() {
    const forge::platform::host::SystemMonotonicClock clock;
    const auto first = clock.now();
    const auto second = clock.now();

    if (second < first) {
        std::cerr << "Platform monotonic clock moved backwards.\n";
        return 1;
    }

    std::cout << "Project Forge Platform clock unit test: PASS\n";
    return 0;
}
