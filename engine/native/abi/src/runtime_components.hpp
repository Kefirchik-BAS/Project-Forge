#pragma once

#include <forge/abi/forge_abi.h>
#include <forge/core/result.hpp>
#include <forge/ecs/world.hpp>

#include <cstddef>
#include <cstdint>
#include <string>
#include <string_view>
#include <vector>

namespace forge::abi::runtime {

inline constexpr std::size_t kMaximumSpritePathBytes = 512;
inline constexpr forge::ecs::ComponentTypeId kTransform2DTypeId{FORGE_COMPONENT_TYPE_TRANSFORM2D};
inline constexpr forge::ecs::ComponentTypeId kSprite2DTypeId{FORGE_COMPONENT_TYPE_SPRITE2D};
inline constexpr forge::ecs::ComponentTypeId kTransform3DTypeId{FORGE_COMPONENT_TYPE_TRANSFORM3D};

/// Stores position, rotation and non-zero scale for one native 2D scene entity.
struct Transform2DComponent {
    double position_x{0.0};
    double position_y{0.0};
    double rotation_degrees{0.0};
    double scale_x{1.0};
    double scale_y{1.0};
};

/// Stores an independent 3D pose; the component owns no renderer or physics object.
struct Transform3DComponent {
    double position_x{0.0}, position_y{0.0}, position_z{0.0};
    double rotation_x_degrees{0.0}, rotation_y_degrees{0.0}, rotation_z_degrees{0.0};
    double scale_x{1.0}, scale_y{1.0}, scale_z{1.0};
};

/// Validates the same bounds as the authored 3D scene.
[[nodiscard]] bool is_valid_transform3d(const Transform3DComponent& value) noexcept;

/// Serializes nine little-endian IEEE-754 values (72 bytes, no ABI header or padding).
[[nodiscard]] forge::core::Result<std::vector<std::byte>> serialize_transform3d(const void* value);

/// Deserializes and constructs one valid 3D component from its fixed payload.
[[nodiscard]] forge::core::Result<void> deserialize_transform3d(void* destination, const std::byte* bytes, std::size_t size);

/// Stores a validated project-relative image reference for one native 2D scene entity.
struct Sprite2DComponent {
    std::string asset_path;
};

/// Validates finite transform values and supported coordinate/scale bounds.
[[nodiscard]] bool is_valid_transform2d(const Transform2DComponent& value) noexcept;

/// Validates a relative PNG/JPEG reference confined to Assets/Sprites.
[[nodiscard]] bool is_valid_sprite_asset_path(std::string_view path) noexcept;

/// Serializes a Transform2D component using five little-endian IEEE-754 values.
[[nodiscard]] forge::core::Result<std::vector<std::byte>> serialize_transform2d(const void* value);

/// Deserializes and constructs one Transform2D component from its fixed 40-byte payload.
[[nodiscard]] forge::core::Result<void> deserialize_transform2d(void* destination, const std::byte* bytes, std::size_t size);

/// Serializes a Sprite2D component as its validated UTF-8 relative asset path.
[[nodiscard]] forge::core::Result<std::vector<std::byte>> serialize_sprite2d(const void* value);

/// Deserializes and constructs one Sprite2D component from a bounded UTF-8 path.
[[nodiscard]] forge::core::Result<void> deserialize_sprite2d(void* destination, const std::byte* bytes, std::size_t size);

/// Registers the built-in Transform2D, Sprite2D and Transform3D types before the World starts.
[[nodiscard]] forge::core::Result<void> register_runtime_components(
    forge::ecs::World& world,
    const forge::ecs::ComponentDescriptor*& transform_descriptor,
    const forge::ecs::ComponentDescriptor*& sprite_descriptor,
    const forge::ecs::ComponentDescriptor*& transform3d_descriptor);

} // namespace forge::abi::runtime
