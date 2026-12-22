#pragma once

#include <forge/core/result.hpp>
#include <forge/ecs/component_registry.hpp>
#include <forge/ecs/entity.hpp>

#include <cstddef>
#include <cstdint>
#include <memory>
#include <unordered_map>
#include <vector>

namespace forge::ecs::detail {
class Archetype;
}

namespace forge::ecs {

/// Supplies the initial value for a component that is not already owned by an entity.
struct ComponentInput {
    ComponentTypeId id{};
    const void* value{nullptr};
};

/// Owns internal archetypes and the entity-to-row index required for structural changes.
class ArchetypeStorage final {
public:
    ArchetypeStorage();
    ~ArchetypeStorage();

    ArchetypeStorage(const ArchetypeStorage&) = delete;
    ArchetypeStorage& operator=(const ArchetypeStorage&) = delete;

    /// Inserts a new entity or migrates an existing one to the requested component signature.
    ///
    /// Descriptors are canonicalized by stable ID. Values are required only for newly added
    /// component types; existing component values are copied from the source archetype.
    [[nodiscard]] forge::core::Result<void> set_components(
        Entity entity,
        std::vector<const ComponentDescriptor*> target_descriptors,
        const std::vector<ComponentInput>& added_components = {});

    /// Removes an entity and repairs the location of any row compacted into its place.
    [[nodiscard]] forge::core::Result<void> erase(Entity entity);

    /// Releases every entity row and internal archetype without invalidating the component registry.
    void clear() noexcept;

    /// Creates a deep copy of all live rows while preserving source storage if any copy fails.
    [[nodiscard]] forge::core::Result<std::unique_ptr<ArchetypeStorage>> clone() const;

    /// Swaps complete storage snapshots without throwing.
    void swap(ArchetypeStorage& other) noexcept;

    /// Returns whether an entity currently has a row in this storage.
    [[nodiscard]] bool contains(Entity entity) const noexcept;

    /// Returns the canonical component signature for one live entity.
    [[nodiscard]] forge::core::Result<std::vector<ComponentTypeId>> component_types(Entity entity) const;

    /// Returns a mutable component address valid only until the next structural change in this storage.
    [[nodiscard]] void* component_data(Entity entity, ComponentTypeId id) noexcept;

    /// Returns a mutable component address valid only until the next structural change in this storage.
    [[nodiscard]] void* component_data(Entity entity, ComponentTypeId id) noexcept;

    /// Returns a component address valid only until the next structural change in this storage.
    [[nodiscard]] const void* component_data(Entity entity, ComponentTypeId id) const noexcept;

    /// Returns the number of entities currently stored.
    [[nodiscard]] std::size_t size() const noexcept;

    /// Returns the number of distinct internal archetype signatures allocated.
    [[nodiscard]] std::size_t archetype_count() const noexcept;

private:
    friend class World;

    /// Selects entities from matching archetypes without exposing internal chunk coordinates.
    [[nodiscard]] forge::core::Result<std::vector<Entity>> query(
        const std::vector<ComponentTypeId>& required,
        const std::vector<ComponentTypeId>& excluded,
        std::size_t max_results,
        std::size_t max_scanned) const;

    struct EntityHash {
        /// Hashes world UUID bytes, slot index and generation without allocating memory.
        [[nodiscard]] std::size_t operator()(const Entity& entity) const noexcept;
    };

    struct StoredLocation {
        std::size_t archetype_index{0};
        std::size_t chunk_index{0};
        std::size_t row{0};
    };

    /// Finds an archetype by its canonical signature or appends a newly allocated archetype.
    [[nodiscard]] forge::core::Result<std::size_t> find_or_create_archetype(
        const std::vector<const ComponentDescriptor*>& descriptors);

    /// Updates the indexed location for an entity moved by swap-remove compaction.
    void update_moved_entity(
        std::size_t archetype_index,
        bool entity_moved,
        Entity moved_entity,
        std::size_t chunk_index,
        std::size_t row) noexcept;

    std::vector<std::unique_ptr<detail::Archetype>> archetypes_;
    std::unordered_map<Entity, StoredLocation, EntityHash> locations_;
};

} // namespace forge::ecs
