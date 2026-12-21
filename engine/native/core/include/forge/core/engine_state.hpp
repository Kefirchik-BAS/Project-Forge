#pragma once

#include <cstdint>

namespace forge::core
{
/// @brief Lifecycle states shared with the public Native ABI.
enum class EngineState : std::uint32_t
{
    Uninitialized = 0,
    Initializing = 1,
    Ready = 2,
    ShuttingDown = 3,
    Shutdown = 4,
    Failed = 5
};
}
