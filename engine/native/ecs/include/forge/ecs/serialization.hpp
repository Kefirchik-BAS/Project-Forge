#pragma once

#include <forge/core/result.hpp>
#include <forge/ecs/entity.hpp>

#include <cstddef>
#include <cstdint>
#include <span>
#include <vector>

namespace forge::ecs {

/// One serialized component value identified independently of its native C++ layout.
struct SerializedComponent {
    ComponentTypeId type_id{};
    std::uint32_t schema_version{0};
    std::vector<std::byte> payload;
};

/// One entity record keyed by its stable UUID rather than its runtime handle.
struct SerializedEntity {
    forge::core::Uuid uuid{forge::core::Uuid::nil()};
    std::vector<SerializedComponent> components;
};

/// Versioned, bounded, pointer-free snapshot of one World's persistent ECS state.
struct WorldSnapshot {
    static constexpr std::uint32_t kCurrentFormatVersion = 1;
    static constexpr std::size_t kMaximumEntities = 250'000;
    static constexpr std::size_t kMaximumComponentsPerEntity = 256;
    static constexpr std::size_t kMaximumTotalComponents = 1'000'000;
    static constexpr std::size_t kMaximumComponentPayloadBytes = 16U * 1024U * 1024U;
    static constexpr std::size_t kMaximumTotalPayloadBytes = 256U * 1024U * 1024U;
    static constexpr std::size_t kMaximumEncodedBytes = 272U * 1024U * 1024U;

    std::uint32_t format_version{kCurrentFormatVersion};
    std::vector<SerializedEntity> entities;

    /// Validates format version, UUID uniqueness, component signatures and payload bounds.
    [[nodiscard]] forge::core::Result<void> validate() const;

    /// Encodes a validated snapshot with a fixed little-endian header and bounded payload lengths.
    [[nodiscard]] forge::core::Result<std::vector<std::byte>> encode() const;

    /// Decodes and validates a bounded snapshot without resolving component types or pointers.
    [[nodiscard]] static forge::core::Result<WorldSnapshot> decode(
        std::span<const std::byte> encoded);
};

/// Defines the first-release policy for component types unknown to a restoring World.
enum class UnknownComponentPolicy : std::uint8_t {
    Reject
};

} // namespace forge::ecs
