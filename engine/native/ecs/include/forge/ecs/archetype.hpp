#pragma once

#include <forge/core/result.hpp>
#include <forge/ecs/component_chunk.hpp>

#include <cstddef>
#include <memory>
#include <vector>

namespace forge::ecs::detail {

/// Identifies one dense row inside an archetype-owned chunk.
struct EntityLocation {
    std::size_t chunk_index{0};
    std::size_t row{0};

    /// Compares chunk and row coordinates.
    [[nodiscard]] bool operator==(const EntityLocation&) const noexcept = default;
};

/// Describes which entity, if any, was compacted into an erased row.
struct ArchetypeEraseResult {
    bool entity_moved{false};
    Entity moved_entity{};
    EntityLocation moved_from{};
};

/// Owns a canonical component signature and grows a dense collection of fixed-capacity chunks.
/// All supplied ComponentDescriptor objects must outlive this archetype.
///
/// ComponentDescriptor objects must outlive the Archetype. Component values passed to append()
/// must follow the signature order exposed by signature().
class Archetype final {
public:
    /// Creates an archetype after sorting and validating its unique component descriptors.
    [[nodiscard]] static forge::core::Result<std::unique_ptr<Archetype>> create(
        std::vector<const ComponentDescriptor*> descriptors,
        std::size_t chunk_capacity = ComponentChunk::kDefaultCapacity);

    ~Archetype() = default;
    Archetype(const Archetype&) = delete;
    Archetype& operator=(const Archetype&) = delete;
    Archetype(Archetype&&) = delete;
    Archetype& operator=(Archetype&&) = delete;

    /// Copies an entity and its component values into the first available or a new chunk.
    [[nodiscard]] forge::core::Result<EntityLocation> append(
        Entity entity, const std::vector<const void*>& component_values);

    /// Removes a row and reports the entity moved into its place, if compaction occurred.
    [[nodiscard]] forge::core::Result<ArchetypeEraseResult> erase(EntityLocation location);

    /// Returns a component address for a live location, or null when absent.
    [[nodiscard]] void* component_data(ComponentTypeId id, EntityLocation location) noexcept;

    /// Returns a const component address for a live location, or null when absent.
    [[nodiscard]] const void* component_data(
        ComponentTypeId id, EntityLocation location) const noexcept;

    /// Returns the entity at a live location, or an invalid handle when out of range.
    [[nodiscard]] Entity entity_at(EntityLocation location) const noexcept;

    /// Returns the sorted component type IDs defining this archetype.
    [[nodiscard]] const std::vector<ComponentTypeId>& signature() const noexcept;

    /// Returns the canonical descriptor sequence used by every chunk in this archetype.
    [[nodiscard]] const std::vector<const ComponentDescriptor*>& descriptors() const noexcept;

    /// Returns the number of allocated chunks, including empty chunks.
    [[nodiscard]] std::size_t chunk_count() const noexcept;

    /// Returns the live row count for one chunk, or zero when the chunk index is invalid.
    [[nodiscard]] std::size_t chunk_size(std::size_t chunk_index) const noexcept;

    /// Returns the total number of live entities across all chunks.
    [[nodiscard]] std::size_t size() const noexcept;

private:
    /// Stores validated descriptors in canonical ID order and the fixed chunk capacity.
    Archetype(std::vector<const ComponentDescriptor*> descriptors, std::size_t chunk_capacity);

    /// Checks whether an entity handle is already stored in any live chunk.
    [[nodiscard]] bool contains(Entity entity) const noexcept;

    std::vector<const ComponentDescriptor*> descriptors_;
    std::vector<ComponentTypeId> signature_;
    std::vector<std::unique_ptr<ComponentChunk>> chunks_;
    std::size_t chunk_capacity_{0};
    std::size_t size_{0};
};

} // namespace forge::ecs::detail
