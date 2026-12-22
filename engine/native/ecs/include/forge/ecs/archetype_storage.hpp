#pragma once

#include <forge/core/result.hpp>
#include <forge/ecs/archetype.hpp>

#include <cstddef>
#include <cstdint>
#include <memory>
#include <unordered_map>
#include <vector>

namespace forge::ecs {

/// Supplies the initial value for a component that is not already owned by an entity.
struct ComponentInput {
    ComponentTypeId id{};
    const void* value{nullptr};
};

/// Identifies an entity's archetype and its dense chunk/row coordinates.
struct EntityStorageLocation {
    std::size_t archetype_index{0};
    EntityLocation row{};

    /// Compares the complete archetype and row location.
    [[nodiscard]] bool operator==(const EntityStorageLocation&) const noexcept = default;
};

/// Owns archetypes and the entity-to-row index required for structural changes.
class ArchetypeStorage final {
public:
    ArchetypeStorage() = default;
    ArchetypeStorage(const ArchetypeStorage&) = delete;
    ArchetypeStorage& operator=(const ArchetypeStorage&) = delete;

    /// Inserts a new entity or migrates an existing one to the requested component signature.
    ///
    /// Descriptors are canonicalized by stable ID. Values are required only for newly added
    /// component types; existing component values are copied from the source archetype.
    [[nodiscard]] forge::core::Result<EntityStorageLocation> set_components(
        Entity entity,
        std::vector<const ComponentDescriptor*> target_descriptors,
        const std::vector<ComponentInput>& added_components = {});

    /// Removes an entity and repairs the location of any row compacted into its place.
    [[nodiscard]] forge::core::Result<void> erase(Entity entity);

    /// Returns whether an entity currently has a row in this storage.
    [[nodiscard]] bool contains(Entity entity) const noexcept;

    /// Returns the current archetype/chunk/row location, or a typed not-found error.
    [[nodiscard]] forge::core::Result<EntityStorageLocation> location(Entity entity) const;

    /// Returns a component address for an entity, or null when the entity/type is absent.
    [[nodiscard]] const void* component_data(Entity entity, ComponentTypeId id) const noexcept;

    /// Returns the number of entities currently stored.
    [[nodiscard]] std::size_t size() const noexcept;

    /// Returns the number of distinct archetype signatures allocated.
    [[nodiscard]] std::size_t archetype_count() const noexcept;

private:
    struct EntityHash {
        /// Hashes world UUID bytes, slot index and generation without allocating memory.
        [[nodiscard]] std::size_t operator()(const Entity& entity) const noexcept;
    };

    /// Finds an archetype by its canonical signature or appends a newly allocated archetype.
    [[nodiscard]] forge::core::Result<std::size_t> find_or_create_archetype(
        const std::vector<const ComponentDescriptor*>& descriptors);

    /// Updates the indexed location for an entity moved by swap-remove compaction.
    void update_moved_entity(
        std::size_t archetype_index,
        const ArchetypeEraseResult& erase_result,
        EntityLocation destination) noexcept;

    std::vector<std::unique_ptr<Archetype>> archetypes_;
    std::unordered_map<Entity, EntityStorageLocation, EntityHash> locations_;
};

} // namespace forge::ecs
