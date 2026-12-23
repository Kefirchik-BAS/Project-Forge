#pragma once

#include <forge/core/uuid.hpp>

#include <cstdint>

namespace forge::ecs {

/// Identifies one World instance independently of its entity indices.
struct WorldId {
    forge::core::Uuid value{forge::core::Uuid::nil()};

    /// Reports whether the world identity is non-nil.
    [[nodiscard]] bool is_valid() const noexcept { return !value.is_nil(); }

    /// Compares world identities by their UUID value.
    [[nodiscard]] bool operator==(const WorldId& other) const noexcept = default;
};

/// Identifies an entity by world, slot index and generation rather than by a memory address.
struct Entity {
    WorldId world_id{};
    std::uint32_t index{UINT32_MAX};
    std::uint32_t generation{0};

    /// Reports whether the handle contains a structurally valid world/index/generation tuple.
    [[nodiscard]] bool is_valid() const noexcept {
        return world_id.is_valid() && index != UINT32_MAX && generation != 0;
    }

    /// Compares entity handles including world and generation identity.
    [[nodiscard]] bool operator==(const Entity& other) const noexcept = default;
};

/// Provides an explicit stable numeric identifier for a registered component type.
struct ComponentTypeId {
    std::uint64_t value{0};

    /// Reports whether the component type ID is non-zero.
    [[nodiscard]] bool is_valid() const noexcept { return value != 0; }

    /// Compares stable component identifiers by their numeric value.
    [[nodiscard]] bool operator==(const ComponentTypeId& other) const noexcept = default;
};

} // namespace forge::ecs
