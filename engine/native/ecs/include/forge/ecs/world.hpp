#pragma once

#include <forge/core/result.hpp>
#include <forge/core/uuid.hpp>
#include <forge/ecs/entity.hpp>

#include <cstddef>
#include <cstdint>
#include <string>
#include <unordered_map>
#include <vector>

namespace forge::ecs {

/// Owns generation-checked entity identities and stable UUIDs for one isolated world.
class World {
public:
    World();
    ~World() = default;

    World(const World&) = delete;
    World& operator=(const World&) = delete;
    World(World&&) = delete;
    World& operator=(World&&) = delete;

    /// Returns the immutable UUID-backed identity of this World.
    [[nodiscard]] WorldId id() const noexcept;

    /// Creates an entity with a newly generated UUIDv7 identity.
    [[nodiscard]] forge::core::Result<Entity> create_entity();

    /// Creates an entity using a caller-supplied stable UUID, rejecting nil or duplicate identities.
    [[nodiscard]] forge::core::Result<Entity> create_entity(forge::core::Uuid entity_uuid);

    /// Destroys one live entity and advances its generation before its slot can be reused.
    [[nodiscard]] forge::core::Result<void> destroy_entity(Entity entity);

    /// Reports whether the handle belongs to this live World and matches an active generation.
    [[nodiscard]] bool is_alive(Entity entity) const noexcept;

    /// Returns the stable UUID for one live entity handle.
    [[nodiscard]] forge::core::Result<forge::core::Uuid> get_uuid(Entity entity) const;

    /// Invalidates all current entity handles and prevents further entity creation.
    [[nodiscard]] forge::core::Result<void> dispose();

    /// Reports whether the World has entered its terminal Disposed state.
    [[nodiscard]] bool is_disposed() const noexcept;

    /// Returns the number of currently live entities.
    [[nodiscard]] std::size_t entity_count() const noexcept;

private:
    struct Slot {
        std::uint32_t generation{1};
        bool alive{false};
        bool retired{false};
        forge::core::Uuid uuid{forge::core::Uuid::nil()};
        std::string uuid_key;
    };

    /// Returns a mutable slot only when the entity belongs to this World and matches a live generation.
    [[nodiscard]] Slot* find_slot(Entity entity) noexcept;

    /// Returns a const slot only when the entity belongs to this World and matches a live generation.
    [[nodiscard]] const Slot* find_slot(Entity entity) const noexcept;

    WorldId id_;
    std::vector<Slot> slots_;
    std::vector<std::uint32_t> free_indices_;
    std::unordered_map<std::string, std::uint32_t> uuid_to_index_;
    std::size_t entity_count_{0};
    bool disposed_{false};
};

} // namespace forge::ecs
