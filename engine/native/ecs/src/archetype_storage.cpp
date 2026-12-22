#include <forge/ecs/archetype_storage.hpp>

#include <algorithm>
#include <new>
#include <utility>

namespace forge::ecs {
namespace {

/// Creates a stable typed error for entity-to-archetype storage operations.
[[nodiscard]] forge::core::Error storage_error(
    const forge::core::ErrorCode code, const char* message) {
    return forge::core::Error{code, "ecs.archetype_storage", message};
}

/// Compares two descriptor lists after canonical sorting by stable component ID.
[[nodiscard]] bool same_signature(
    const std::vector<ComponentTypeId>& left,
    const std::vector<const ComponentDescriptor*>& right) noexcept {
    if (left.size() != right.size()) return false;
    for (std::size_t index = 0; index < left.size(); ++index) {
        if (left[index] != right[index]->id) return false;
    }
    return true;
}

} // namespace

/// Hashes world UUID bytes, slot index and generation without allocating memory.
std::size_t ArchetypeStorage::EntityHash::operator()(const Entity& entity) const noexcept {
    std::size_t hash = static_cast<std::size_t>(1469598103934665603ULL);
    const auto mix = [&hash](const std::uint8_t value) {
        hash ^= static_cast<std::size_t>(value);
        hash *= static_cast<std::size_t>(1099511628211ULL);
    };
    for (const std::uint8_t byte : entity.world_id.value.bytes()) mix(byte);
    for (unsigned shift = 0; shift < 32; shift += 8) {
        mix(static_cast<std::uint8_t>((entity.index >> shift) & 0xFFU));
        mix(static_cast<std::uint8_t>((entity.generation >> shift) & 0xFFU));
    }
    return hash;
}

/// Finds an archetype by its canonical signature or appends a newly allocated archetype.
forge::core::Result<std::size_t> ArchetypeStorage::find_or_create_archetype(
    const std::vector<const ComponentDescriptor*>& descriptors) {
    for (std::size_t index = 0; index < archetypes_.size(); ++index) {
        if (same_signature(archetypes_[index]->signature(), descriptors)) {
            return forge::core::Result<std::size_t>::success(index);
        }
    }

    auto created = Archetype::create(descriptors);
    if (!created) {
        return forge::core::Result<std::size_t>::failure(created.error());
    }
    try {
        archetypes_.push_back(std::move(created).value());
    } catch (const std::bad_alloc&) {
        return forge::core::Result<std::size_t>::failure(
            storage_error(forge::core::ErrorCode::OutOfMemory,
                          "Growing the archetype registry exhausted memory."));
    }
    return forge::core::Result<std::size_t>::success(archetypes_.size() - 1U);
}

/// Updates the indexed location for an entity moved by swap-remove compaction.
void ArchetypeStorage::update_moved_entity(
    const std::size_t archetype_index,
    const ArchetypeEraseResult& erase_result,
    const EntityLocation destination) noexcept {
    if (!erase_result.entity_moved) return;
    const auto moved = locations_.find(erase_result.moved_entity);
    if (moved != locations_.end()) {
        moved->second = EntityStorageLocation{archetype_index, destination};
    }
}

/// Inserts a new entity or migrates an existing one to the requested component signature.
forge::core::Result<EntityStorageLocation> ArchetypeStorage::set_components(
    const Entity entity,
    std::vector<const ComponentDescriptor*> target_descriptors,
    const std::vector<ComponentInput>& added_components) {
    if (!entity.is_valid()) {
        return forge::core::Result<EntityStorageLocation>::failure(
            storage_error(forge::core::ErrorCode::InvalidArgument,
                          "Archetype storage cannot index an invalid entity handle."));
    }
    for (const ComponentDescriptor* descriptor : target_descriptors) {
        if (descriptor == nullptr || !descriptor->id.is_valid() || descriptor->size == 0 ||
            descriptor->alignment == 0 ||
            (descriptor->alignment & (descriptor->alignment - 1U)) != 0 ||
            descriptor->copy_construct == nullptr ||
            descriptor->move_construct == nullptr || descriptor->destroy == nullptr) {
            return forge::core::Result<EntityStorageLocation>::failure(
                storage_error(forge::core::ErrorCode::InvalidArgument,
                              "Target signatures require complete registered component descriptors."));
        }
    }
    for (std::size_t index = 0; index < added_components.size(); ++index) {
        if (!added_components[index].id.is_valid() || added_components[index].value == nullptr) {
            return forge::core::Result<EntityStorageLocation>::failure(
                storage_error(forge::core::ErrorCode::InvalidArgument,
                              "Added component inputs require a valid ID and non-null value."));
        }
        for (std::size_t other = index + 1; other < added_components.size(); ++other) {
            if (added_components[index].id == added_components[other].id) {
                return forge::core::Result<EntityStorageLocation>::failure(
                    storage_error(forge::core::ErrorCode::AlreadyExists,
                                  "Added component inputs cannot repeat a component ID."));
            }
        }
    }

    std::sort(target_descriptors.begin(), target_descriptors.end(),
              [](const ComponentDescriptor* left, const ComponentDescriptor* right) {
                  return left->id.value < right->id.value;
              });
    for (std::size_t index = 1; index < target_descriptors.size(); ++index) {
        if (target_descriptors[index - 1]->id == target_descriptors[index]->id) {
            return forge::core::Result<EntityStorageLocation>::failure(
                storage_error(forge::core::ErrorCode::AlreadyExists,
                              "Target signatures cannot contain duplicate component IDs."));
        }
    }

    const auto existing = locations_.find(entity);
    const bool is_migration = existing != locations_.end();
    const EntityStorageLocation source_location = is_migration ? existing->second : EntityStorageLocation{};
    if (is_migration &&
        same_signature(archetypes_[source_location.archetype_index]->signature(),
                       target_descriptors)) {
        if (!added_components.empty()) {
            return forge::core::Result<EntityStorageLocation>::failure(
                storage_error(forge::core::ErrorCode::InvalidArgument,
                              "An unchanged signature does not accept replacement component inputs."));
        }
        return forge::core::Result<EntityStorageLocation>::success(source_location);
    }

    std::vector<const void*> target_values;
    try {
        target_values.reserve(target_descriptors.size());
        for (const ComponentDescriptor* descriptor : target_descriptors) {
            const void* value = nullptr;
            if (is_migration) {
                value = archetypes_[source_location.archetype_index]->component_data(
                    descriptor->id, source_location.row);
            }
            if (value == nullptr) {
                for (const ComponentInput& input : added_components) {
                    if (input.id == descriptor->id) {
                        if (input.value == nullptr) {
                            return forge::core::Result<EntityStorageLocation>::failure(
                                storage_error(forge::core::ErrorCode::InvalidArgument,
                                              "New component values cannot be null."));
                        }
                        value = input.value;
                        break;
                    }
                }
            } else {
                for (const ComponentInput& input : added_components) {
                    if (input.id == descriptor->id) {
                        return forge::core::Result<EntityStorageLocation>::failure(
                            storage_error(forge::core::ErrorCode::InvalidArgument,
                                          "Values may only be supplied for newly added component types."));
                    }
                }
            }
            if (value == nullptr) {
                return forge::core::Result<EntityStorageLocation>::failure(
                    storage_error(forge::core::ErrorCode::InvalidArgument,
                                  "A value is required for every component newly added to the entity."));
            }
            target_values.push_back(value);
        }
        for (const ComponentInput& input : added_components) {
            const auto descriptor = std::lower_bound(
                target_descriptors.begin(), target_descriptors.end(), input.id.value,
                [](const ComponentDescriptor* item, const std::uint64_t id) {
                    return item->id.value < id;
                });
            if (descriptor == target_descriptors.end() || (*descriptor)->id != input.id) {
                return forge::core::Result<EntityStorageLocation>::failure(
                    storage_error(forge::core::ErrorCode::InvalidArgument,
                                  "An added component value is not present in the target signature."));
            }
        }
    } catch (const std::bad_alloc&) {
        return forge::core::Result<EntityStorageLocation>::failure(
            storage_error(forge::core::ErrorCode::OutOfMemory,
                          "Preparing structural component values exhausted memory."));
    }

    auto target_index = find_or_create_archetype(target_descriptors);
    if (!target_index) {
        return forge::core::Result<EntityStorageLocation>::failure(target_index.error());
    }
    auto inserted = archetypes_[target_index.value()]->append(entity, target_values);
    if (!inserted) {
        return forge::core::Result<EntityStorageLocation>::failure(inserted.error());
    }

    if (!is_migration) {
        try {
            locations_.emplace(entity, EntityStorageLocation{target_index.value(), inserted.value()});
        } catch (const std::bad_alloc&) {
            (void)archetypes_[target_index.value()]->erase(inserted.value());
            return forge::core::Result<EntityStorageLocation>::failure(
                storage_error(forge::core::ErrorCode::OutOfMemory,
                              "Indexing a newly inserted entity exhausted memory."));
        }
        return forge::core::Result<EntityStorageLocation>::success({target_index.value(), inserted.value()});
    }

    auto removed = archetypes_[source_location.archetype_index]->erase(source_location.row);
    if (!removed) {
        (void)archetypes_[target_index.value()]->erase(inserted.value());
        return forge::core::Result<EntityStorageLocation>::failure(removed.error());
    }
    update_moved_entity(source_location.archetype_index, removed.value(), source_location.row);
    existing->second = EntityStorageLocation{target_index.value(), inserted.value()};
    return forge::core::Result<EntityStorageLocation>::success({target_index.value(), inserted.value()});
}

/// Removes an entity and repairs the location of any row compacted into its place.
forge::core::Result<void> ArchetypeStorage::erase(const Entity entity) {
    const auto found = locations_.find(entity);
    if (found == locations_.end()) {
        return forge::core::Result<void>::failure(
            storage_error(forge::core::ErrorCode::NotFound,
                          "The entity is not indexed by this archetype storage."));
    }
    const EntityStorageLocation stored = found->second;
    auto removed = archetypes_[stored.archetype_index]->erase(stored.row);
    if (!removed) {
        return forge::core::Result<void>::failure(removed.error());
    }
    update_moved_entity(stored.archetype_index, removed.value(), stored.row);
    locations_.erase(found);
    return forge::core::Result<void>::success();
}

/// Returns whether an entity currently has a row in this storage.
bool ArchetypeStorage::contains(const Entity entity) const noexcept {
    return locations_.contains(entity);
}

/// Returns the current archetype/chunk/row location, or a typed not-found error.
forge::core::Result<EntityStorageLocation> ArchetypeStorage::location(const Entity entity) const {
    const auto found = locations_.find(entity);
    if (found == locations_.end()) {
        return forge::core::Result<EntityStorageLocation>::failure(
            storage_error(forge::core::ErrorCode::NotFound,
                          "The entity is not indexed by this archetype storage."));
    }
    return forge::core::Result<EntityStorageLocation>::success(found->second);
}

/// Returns a component address for an entity, or null when the entity/type is absent.
const void* ArchetypeStorage::component_data(
    const Entity entity, const ComponentTypeId id) const noexcept {
    const auto found = locations_.find(entity);
    if (found == locations_.end()) return nullptr;
    return archetypes_[found->second.archetype_index]->component_data(id, found->second.row);
}

/// Returns the number of entities currently stored.
std::size_t ArchetypeStorage::size() const noexcept {
    return locations_.size();
}

/// Returns the number of distinct archetype signatures allocated.
std::size_t ArchetypeStorage::archetype_count() const noexcept {
    return archetypes_.size();
}

} // namespace forge::ecs
