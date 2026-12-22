#include <forge/ecs/archetype_storage.hpp>
#include <forge/ecs/archetype.hpp>

#include <algorithm>
#include <new>
#include <utility>

namespace forge::ecs {

/// Constructs an empty archetype registry and entity-location index.
ArchetypeStorage::ArchetypeStorage() = default;

/// Releases archetypes before the component descriptors owned by the caller are destroyed.
ArchetypeStorage::~ArchetypeStorage() = default;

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
    std::size_t hash = static_cast<std::size_t>(14695981039346656037ULL);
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

    auto created = detail::Archetype::create(descriptors);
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
    const bool entity_moved,
    const Entity moved_entity,
    const std::size_t chunk_index,
    const std::size_t row) noexcept {
    if (!entity_moved) return;
    const auto moved = locations_.find(moved_entity);
    if (moved != locations_.end()) {
        moved->second = StoredLocation{archetype_index, chunk_index, row};
    }
}

/// Inserts a new entity or migrates an existing one to the requested component signature.
forge::core::Result<void> ArchetypeStorage::set_components(
    const Entity entity,
    std::vector<const ComponentDescriptor*> target_descriptors,
    const std::vector<ComponentInput>& added_components) {
    if (!entity.is_valid()) {
        return forge::core::Result<void>::failure(
            storage_error(forge::core::ErrorCode::InvalidArgument,
                          "Archetype storage cannot index an invalid entity handle."));
    }
    for (const ComponentDescriptor* descriptor : target_descriptors) {
        if (descriptor == nullptr || !descriptor->id.is_valid() || descriptor->size == 0 ||
            descriptor->alignment == 0 ||
            (descriptor->alignment & (descriptor->alignment - 1U)) != 0 ||
            descriptor->copy_construct == nullptr ||
            descriptor->move_construct == nullptr || descriptor->destroy == nullptr) {
            return forge::core::Result<void>::failure(
                storage_error(forge::core::ErrorCode::InvalidArgument,
                              "Target signatures require complete registered component descriptors."));
        }
    }
    for (std::size_t index = 0; index < added_components.size(); ++index) {
        if (!added_components[index].id.is_valid() || added_components[index].value == nullptr) {
            return forge::core::Result<void>::failure(
                storage_error(forge::core::ErrorCode::InvalidArgument,
                              "Added component inputs require a valid ID and non-null value."));
        }
        for (std::size_t other = index + 1; other < added_components.size(); ++other) {
            if (added_components[index].id == added_components[other].id) {
                return forge::core::Result<void>::failure(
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
            return forge::core::Result<void>::failure(
                storage_error(forge::core::ErrorCode::AlreadyExists,
                              "Target signatures cannot contain duplicate component IDs."));
        }
    }

    const auto existing = locations_.find(entity);
    const bool is_migration = existing != locations_.end();
    const StoredLocation source_location = is_migration ? existing->second : StoredLocation{};
    if (is_migration &&
        same_signature(archetypes_[source_location.archetype_index]->signature(),
                       target_descriptors)) {
        if (!added_components.empty()) {
            return forge::core::Result<void>::failure(
                storage_error(forge::core::ErrorCode::InvalidArgument,
                              "An unchanged signature does not accept replacement component inputs."));
        }
        return forge::core::Result<void>::success();
    }

    std::vector<const void*> target_values;
    try {
        target_values.reserve(target_descriptors.size());
        for (const ComponentDescriptor* descriptor : target_descriptors) {
            const void* value = nullptr;
            if (is_migration) {
                value = archetypes_[source_location.archetype_index]->component_data(
                    descriptor->id, detail::EntityLocation{source_location.chunk_index, source_location.row});
            }
            if (value == nullptr) {
                for (const ComponentInput& input : added_components) {
                    if (input.id == descriptor->id) {
                        if (input.value == nullptr) {
                            return forge::core::Result<void>::failure(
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
                        return forge::core::Result<void>::failure(
                            storage_error(forge::core::ErrorCode::InvalidArgument,
                                          "Values may only be supplied for newly added component types."));
                    }
                }
            }
            if (value == nullptr) {
                return forge::core::Result<void>::failure(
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
                return forge::core::Result<void>::failure(
                    storage_error(forge::core::ErrorCode::InvalidArgument,
                                  "An added component value is not present in the target signature."));
            }
        }
    } catch (const std::bad_alloc&) {
        return forge::core::Result<void>::failure(
            storage_error(forge::core::ErrorCode::OutOfMemory,
                          "Preparing structural component values exhausted memory."));
    }

    auto target_index = find_or_create_archetype(target_descriptors);
    if (!target_index) {
        return forge::core::Result<void>::failure(target_index.error());
    }
    auto inserted = archetypes_[target_index.value()]->append(entity, target_values);
    if (!inserted) {
        return forge::core::Result<void>::failure(inserted.error());
    }

    if (!is_migration) {
        try {
            locations_.emplace(entity, StoredLocation{target_index.value(), inserted.value().chunk_index, inserted.value().row});
        } catch (const std::bad_alloc&) {
            (void)archetypes_[target_index.value()]->erase(inserted.value());
            return forge::core::Result<void>::failure(
                storage_error(forge::core::ErrorCode::OutOfMemory,
                              "Indexing a newly inserted entity exhausted memory."));
        }
        return forge::core::Result<void>::success();
    }

    auto removed = archetypes_[source_location.archetype_index]->erase(detail::EntityLocation{source_location.chunk_index, source_location.row});
    if (!removed) {
        (void)archetypes_[target_index.value()]->erase(inserted.value());
        return forge::core::Result<void>::failure(removed.error());
    }
    update_moved_entity(source_location.archetype_index, removed.value().entity_moved,
                        removed.value().moved_entity, source_location.chunk_index, source_location.row);
    existing->second = StoredLocation{target_index.value(), inserted.value().chunk_index, inserted.value().row};
    return forge::core::Result<void>::success();
}

/// Removes an entity and repairs the location of any row compacted into its place.
forge::core::Result<void> ArchetypeStorage::erase(const Entity entity) {
    const auto found = locations_.find(entity);
    if (found == locations_.end()) {
        return forge::core::Result<void>::failure(
            storage_error(forge::core::ErrorCode::NotFound,
                          "The entity is not indexed by this archetype storage."));
    }
    const StoredLocation stored = found->second;
    auto removed = archetypes_[stored.archetype_index]->erase(detail::EntityLocation{stored.chunk_index, stored.row});
    if (!removed) {
        return forge::core::Result<void>::failure(removed.error());
    }
    update_moved_entity(stored.archetype_index, removed.value().entity_moved,
                        removed.value().moved_entity, stored.chunk_index, stored.row);
    locations_.erase(found);
    return forge::core::Result<void>::success();
}

/// Releases every entity row and internal archetype without invalidating the component registry.
void ArchetypeStorage::clear() noexcept {
    locations_.clear();
    archetypes_.clear();
}

/// Creates a deep copy of all live rows while preserving source storage if any copy fails.
forge::core::Result<std::unique_ptr<ArchetypeStorage>> ArchetypeStorage::clone() const {
    std::unique_ptr<ArchetypeStorage> copy;
    try {
        copy = std::make_unique<ArchetypeStorage>();
        for (const auto& [entity, location] : locations_) {
            const detail::Archetype& source = *archetypes_[location.archetype_index];
            std::vector<ComponentInput> inputs;
            inputs.reserve(source.descriptors().size());
            const detail::EntityLocation row{location.chunk_index, location.row};
            for (const ComponentDescriptor* descriptor : source.descriptors()) {
                inputs.push_back({descriptor->id, source.component_data(descriptor->id, row)});
            }
            const auto inserted = copy->set_components(entity, source.descriptors(), inputs);
            if (!inserted) {
                return forge::core::Result<std::unique_ptr<ArchetypeStorage>>::failure(inserted.error());
            }
        }
    } catch (const std::bad_alloc&) {
        return forge::core::Result<std::unique_ptr<ArchetypeStorage>>::failure(
            storage_error(forge::core::ErrorCode::OutOfMemory,
                          "Cloning archetype storage exhausted memory."));
    }
    return forge::core::Result<std::unique_ptr<ArchetypeStorage>>::success(std::move(copy));
}

/// Selects entities from matching archetypes without exposing internal chunk coordinates.
forge::core::Result<std::vector<Entity>> ArchetypeStorage::query(
    const std::vector<ComponentTypeId>& required,
    const std::vector<ComponentTypeId>& excluded,
    const std::size_t max_results,
    const std::size_t max_scanned) const {
    if (required.empty() || max_results == 0 || locations_.size() > max_scanned) {
        return forge::core::Result<std::vector<Entity>>::failure(
            storage_error(forge::core::ErrorCode::ResourceExhausted,
                          "The archetype query is empty or exceeds its scan/result bounds."));
    }

    std::vector<Entity> matches;
    try {
        matches.reserve(std::min(locations_.size(), max_results));
        for (const auto& archetype : archetypes_) {
            const auto& signature = archetype->signature();
            const bool has_required = std::all_of(
                required.begin(), required.end(),
                [&signature](const ComponentTypeId id) {
                    return std::binary_search(
                        signature.begin(), signature.end(), id,
                        [](const ComponentTypeId left, const ComponentTypeId right) {
                            return left.value < right.value;
                        });
                });
            if (!has_required) continue;

            const bool has_excluded = std::any_of(
                excluded.begin(), excluded.end(),
                [&signature](const ComponentTypeId id) {
                    return std::binary_search(
                        signature.begin(), signature.end(), id,
                        [](const ComponentTypeId left, const ComponentTypeId right) {
                            return left.value < right.value;
                        });
                });
            if (has_excluded) continue;

            for (std::size_t chunk_index = 0;
                 chunk_index < archetype->chunk_count(); ++chunk_index) {
                for (std::size_t row = 0; row < archetype->chunk_size(chunk_index); ++row) {
                    if (matches.size() >= max_results) {
                        return forge::core::Result<std::vector<Entity>>::failure(
                            storage_error(forge::core::ErrorCode::ResourceExhausted,
                                          "The archetype query exceeded its maximum result count."));
                    }
                    matches.push_back(archetype->entity_at({chunk_index, row}));
                }
            }
        }
    } catch (const std::bad_alloc&) {
        return forge::core::Result<std::vector<Entity>>::failure(
            storage_error(forge::core::ErrorCode::OutOfMemory,
                          "Allocating the archetype query snapshot exhausted memory."));
    }
    return forge::core::Result<std::vector<Entity>>::success(std::move(matches));
}

/// Swaps complete storage snapshots without throwing.
void ArchetypeStorage::swap(ArchetypeStorage& other) noexcept {
    archetypes_.swap(other.archetypes_);
    locations_.swap(other.locations_);
}

/// Returns whether an entity currently has a row in this storage.
bool ArchetypeStorage::contains(const Entity entity) const noexcept {
    return locations_.contains(entity);
}

/// Returns the canonical component signature for one live entity.
forge::core::Result<std::vector<ComponentTypeId>> ArchetypeStorage::component_types(
    const Entity entity) const {
    const auto found = locations_.find(entity);
    if (found == locations_.end()) {
        return forge::core::Result<std::vector<ComponentTypeId>>::failure(
            storage_error(forge::core::ErrorCode::NotFound,
                          "The entity is not indexed by this archetype storage."));
    }
    try {
        return forge::core::Result<std::vector<ComponentTypeId>>::success(
            archetypes_[found->second.archetype_index]->signature());
    } catch (const std::bad_alloc&) {
        return forge::core::Result<std::vector<ComponentTypeId>>::failure(
            storage_error(forge::core::ErrorCode::OutOfMemory,
                          "Copying the entity component signature exhausted memory."));
    }
}

/// Returns a mutable component address for an entity, or null when the entity/type is absent.
void* ArchetypeStorage::component_data(
    const Entity entity, const ComponentTypeId id) noexcept {
    const auto found = locations_.find(entity);
    if (found == locations_.end()) return nullptr;
    return archetypes_[found->second.archetype_index]->component_data(
        id, detail::EntityLocation{found->second.chunk_index, found->second.row});
}

/// Returns a component address for an entity, or null when the entity/type is absent.
void* ArchetypeStorage::component_data(
    const Entity entity, const ComponentTypeId id) noexcept {
    const auto found = locations_.find(entity);
    if (found == locations_.end()) return nullptr;
    return archetypes_[found->second.archetype_index]->component_data(
        id, detail::EntityLocation{found->second.chunk_index, found->second.row});
}

const void* ArchetypeStorage::component_data(
    const Entity entity, const ComponentTypeId id) const noexcept {
    const auto found = locations_.find(entity);
    if (found == locations_.end()) return nullptr;
    return archetypes_[found->second.archetype_index]->component_data(id, detail::EntityLocation{found->second.chunk_index, found->second.row});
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
