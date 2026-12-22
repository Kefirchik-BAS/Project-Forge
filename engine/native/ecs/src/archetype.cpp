#include <forge/ecs/archetype.hpp>

#include <algorithm>
#include <new>
#include <utility>

namespace forge::ecs::detail {
namespace {

/// Creates a stable typed error for archetype validation and storage operations.
[[nodiscard]] forge::core::Error archetype_error(
    const forge::core::ErrorCode code, const char* message) {
    return forge::core::Error{code, "ecs.archetype", message};
}

} // namespace

/// Stores validated descriptors in canonical ID order and the fixed chunk capacity.
Archetype::Archetype(
    std::vector<const ComponentDescriptor*> descriptors,
    const std::size_t chunk_capacity)
    : descriptors_(std::move(descriptors)), chunk_capacity_(chunk_capacity) {
    signature_.reserve(descriptors_.size());
    for (const ComponentDescriptor* descriptor : descriptors_) {
        signature_.push_back(descriptor->id);
    }
}

/// Creates an archetype after sorting and validating its unique component descriptors.
forge::core::Result<std::unique_ptr<Archetype>> Archetype::create(
    std::vector<const ComponentDescriptor*> descriptors,
    const std::size_t chunk_capacity) {
    if (chunk_capacity == 0 || chunk_capacity > ComponentChunk::kMaximumCapacity) {
        return forge::core::Result<std::unique_ptr<Archetype>>::failure(
            archetype_error(forge::core::ErrorCode::InvalidArgument,
                            "Archetype chunk capacity is outside the supported range."));
    }
    for (const ComponentDescriptor* descriptor : descriptors) {
        if (descriptor == nullptr || !descriptor->id.is_valid() || descriptor->size == 0 ||
            descriptor->alignment == 0 ||
            (descriptor->alignment & (descriptor->alignment - 1U)) != 0 ||
            descriptor->copy_construct == nullptr ||
            descriptor->move_construct == nullptr || descriptor->destroy == nullptr) {
            return forge::core::Result<std::unique_ptr<Archetype>>::failure(
                archetype_error(forge::core::ErrorCode::InvalidArgument,
                                "An archetype requires complete registered component descriptors."));
        }
    }

    std::sort(descriptors.begin(), descriptors.end(),
              [](const ComponentDescriptor* left, const ComponentDescriptor* right) {
                  return left->id.value < right->id.value;
              });
    for (std::size_t index = 1; index < descriptors.size(); ++index) {
        if (descriptors[index - 1]->id == descriptors[index]->id) {
            return forge::core::Result<std::unique_ptr<Archetype>>::failure(
                archetype_error(forge::core::ErrorCode::AlreadyExists,
                                "An archetype signature cannot contain duplicate component IDs."));
        }
    }

    try {
        return forge::core::Result<std::unique_ptr<Archetype>>::success(
            std::unique_ptr<Archetype>(new Archetype(std::move(descriptors), chunk_capacity)));
    } catch (const std::bad_alloc&) {
        return forge::core::Result<std::unique_ptr<Archetype>>::failure(
            archetype_error(forge::core::ErrorCode::OutOfMemory,
                            "Allocating archetype metadata exhausted memory."));
    }
}

/// Checks whether an entity handle is already stored in any live chunk.
bool Archetype::contains(const Entity entity) const noexcept {
    for (const auto& chunk : chunks_) {
        for (std::size_t row = 0; row < chunk->size(); ++row) {
            if (chunk->entity_at(row) == entity) {
                return true;
            }
        }
    }
    return false;
}

/// Copies an entity and its component values into the first available or a new chunk.
forge::core::Result<EntityLocation> Archetype::append(
    const Entity entity, const std::vector<const void*>& component_values) {
    if (!entity.is_valid()) {
        return forge::core::Result<EntityLocation>::failure(
            archetype_error(forge::core::ErrorCode::InvalidArgument,
                            "An archetype cannot store an invalid entity handle."));
    }
    if (component_values.size() != descriptors_.size()) {
        return forge::core::Result<EntityLocation>::failure(
            archetype_error(forge::core::ErrorCode::InvalidArgument,
                            "Component values must match the canonical archetype signature."));
    }
    if (contains(entity)) {
        return forge::core::Result<EntityLocation>::failure(
            archetype_error(forge::core::ErrorCode::AlreadyExists,
                            "An entity can occupy only one row in an archetype."));
    }

    std::size_t chunk_index = 0;
    while (chunk_index < chunks_.size() && chunks_[chunk_index]->is_full()) {
        ++chunk_index;
    }
    if (chunk_index == chunks_.size()) {
        auto created = ComponentChunk::create(descriptors_, chunk_capacity_);
        if (!created) {
            return forge::core::Result<EntityLocation>::failure(created.error());
        }
        try {
            chunks_.push_back(std::move(created).value());
        } catch (const std::bad_alloc&) {
            return forge::core::Result<EntityLocation>::failure(
                archetype_error(forge::core::ErrorCode::OutOfMemory,
                                "Growing the archetype chunk list exhausted memory."));
        }
    }

    auto inserted = chunks_[chunk_index]->append(entity, component_values);
    if (!inserted) {
        return forge::core::Result<EntityLocation>::failure(inserted.error());
    }
    ++size_;
    return forge::core::Result<EntityLocation>::success({chunk_index, inserted.value()});
}

/// Removes a row and reports the entity moved into its place, if compaction occurred.
forge::core::Result<ArchetypeEraseResult> Archetype::erase(const EntityLocation location) {
    if (location.chunk_index >= chunks_.size() ||
        location.row >= chunks_[location.chunk_index]->size()) {
        return forge::core::Result<ArchetypeEraseResult>::failure(
            archetype_error(forge::core::ErrorCode::NotFound,
                            "The requested archetype entity location is not live."));
    }

    ComponentChunk& chunk = *chunks_[location.chunk_index];
    const std::size_t last_row = chunk.size() - 1U;
    ArchetypeEraseResult result{};
    if (location.row != last_row) {
        result.entity_moved = true;
        result.moved_entity = chunk.entity_at(last_row);
        result.moved_from = {location.chunk_index, last_row};
    }
    auto erased = chunk.erase(location.row);
    if (!erased) {
        return forge::core::Result<ArchetypeEraseResult>::failure(erased.error());
    }
    --size_;
    return forge::core::Result<ArchetypeEraseResult>::success(result);
}

/// Returns a component address for a live location, or null when absent.
void* Archetype::component_data(const ComponentTypeId id, const EntityLocation location) noexcept {
    return location.chunk_index < chunks_.size()
        ? chunks_[location.chunk_index]->component_data(id, location.row) : nullptr;
}

/// Returns a const component address for a live location, or null when absent.
const void* Archetype::component_data(
    const ComponentTypeId id, const EntityLocation location) const noexcept {
    return location.chunk_index < chunks_.size()
        ? chunks_[location.chunk_index]->component_data(id, location.row) : nullptr;
}

/// Returns the entity at a live location, or an invalid handle when out of range.
Entity Archetype::entity_at(const EntityLocation location) const noexcept {
    return location.chunk_index < chunks_.size()
        ? chunks_[location.chunk_index]->entity_at(location.row) : Entity{};
}

/// Returns the sorted component type IDs defining this archetype.
const std::vector<ComponentTypeId>& Archetype::signature() const noexcept {
    return signature_;
}

/// Returns the canonical descriptor sequence used by every chunk in this archetype.
const std::vector<const ComponentDescriptor*>& Archetype::descriptors() const noexcept {
    return descriptors_;
}

/// Returns the number of allocated chunks, including empty chunks.
std::size_t Archetype::chunk_count() const noexcept {
    return chunks_.size();
}

/// Returns the live row count for one chunk, or zero when the chunk index is invalid.
std::size_t Archetype::chunk_size(const std::size_t chunk_index) const noexcept {
    return chunk_index < chunks_.size() ? chunks_[chunk_index]->size() : 0;
}

/// Returns the total number of live entities across all chunks.
std::size_t Archetype::size() const noexcept {
    return size_;
}

} // namespace forge::ecs::detail
