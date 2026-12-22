#include <forge/ecs/world.hpp>

#include <algorithm>

#include <new>

namespace forge::ecs {

/// Creates a World with a process-unique UUIDv7 identity.
World::World()
    : id_{forge::core::Uuid::generate_v7()} {}

/// Returns the immutable UUID-backed identity of this World.
WorldId World::id() const noexcept {
    return id_;
}

/// Returns the current lifecycle state.
WorldState World::state() const noexcept {
    return state_;
}

/// Completes setup and transitions a newly created World to Configured.
forge::core::Result<void> World::configure() {
    if (state_ == WorldState::Created) {
        state_ = WorldState::Configured;
        return forge::core::Result<void>::success();
    }
    if (state_ == WorldState::Configured) return forge::core::Result<void>::success();
    return forge::core::Result<void>::failure(
        {forge::core::ErrorCode::InvalidState, "ecs.world",
         "Only a newly created or already configured World can be configured."});
}

/// Starts a configured World.
forge::core::Result<void> World::start() {
    if (state_ != WorldState::Configured) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.world",
             "A World must be Configured before it can start."});
    }
    state_ = WorldState::Running;
    return forge::core::Result<void>::success();
}

/// Pauses a running World without discarding its state.
forge::core::Result<void> World::pause() {
    if (state_ != WorldState::Running) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.world",
             "Only a Running World can be paused."});
    }
    state_ = WorldState::Paused;
    return forge::core::Result<void>::success();
}

/// Resumes a paused World.
forge::core::Result<void> World::resume() {
    if (state_ != WorldState::Paused) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.world",
             "Only a Paused World can resume."});
    }
    state_ = WorldState::Running;
    return forge::core::Result<void>::success();
}

/// Stops the World, clears pending work and invalidates every entity handle.
forge::core::Result<void> World::stop() {
    if (state_ == WorldState::Disposed) return forge::core::Result<void>::success();
    state_ = WorldState::Stopping;
    command_buffer_.clear();
    component_storage_.clear();
    uuid_to_index_.clear();
    free_indices_.clear();
    for (Slot& slot : slots_) {
        slot.alive = false;
        slot.reserved = false;
        slot.uuid = forge::core::Uuid::nil();
        slot.uuid_key.clear();
        if (slot.generation != UINT32_MAX) ++slot.generation;
        slot.retired = true;
    }
    entity_count_ = 0;
    state_ = WorldState::Disposed;
    return forge::core::Result<void>::success();
}

/// Creates an entity with a newly generated UUIDv7 identity.
forge::core::Result<Entity> World::create_entity() {
    return create_entity(forge::core::Uuid::generate_v7());
}

/// Creates an entity using a caller-supplied stable UUID, rejecting nil or duplicate identities.
forge::core::Result<Entity> World::create_entity(const forge::core::Uuid entity_uuid) {
    if (state_ != WorldState::Created && state_ != WorldState::Configured) {
        return forge::core::Result<Entity>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.world",
             "Entities can only be created before the World starts running."});
    }
    auto created = allocate_entity_slot(entity_uuid, true);
    if (created) state_ = WorldState::Configured;
    return created;
}

/// Reserves an entity handle with a generated UUIDv7 identity and queues its initial components.
forge::core::Result<Entity> World::queue_create_entity(
    std::vector<const ComponentDescriptor*> initial_descriptors,
    const std::vector<ComponentInput>& initial_components) {
    return queue_create_entity(
        forge::core::Uuid::generate_v7(), std::move(initial_descriptors), initial_components);
}

/// Reserves a caller-supplied stable UUID and queues creation with initial components.
forge::core::Result<Entity> World::queue_create_entity(
    const forge::core::Uuid entity_uuid,
    std::vector<const ComponentDescriptor*> initial_descriptors,
    const std::vector<ComponentInput>& initial_components) {
    if (state_ != WorldState::Running && state_ != WorldState::Paused) {
        return forge::core::Result<Entity>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.world",
             "Deferred entity creation requires a Running or Paused World."});
    }
    for (const ComponentDescriptor* descriptor : initial_descriptors) {
        if (descriptor == nullptr) {
            return forge::core::Result<Entity>::failure(
                {forge::core::ErrorCode::InvalidArgument, "ecs.world",
                 "Initial component descriptors cannot be null."});
        }
        const auto registered = component_registry_.find(descriptor->id);
        if (!registered || registered.value() != descriptor) {
            return forge::core::Result<Entity>::failure(
                {forge::core::ErrorCode::InvalidArgument, "ecs.world",
                 "Every initial component descriptor must belong to this World's registry."});
        }
    }

    auto reserved = allocate_entity_slot(entity_uuid, false);
    if (!reserved) return reserved;
    const auto queued = command_buffer_.queue_create_entity(
        reserved.value(), std::move(initial_descriptors), initial_components);
    if (!queued) {
        cancel_reserved_entity(reserved.value());
        return forge::core::Result<Entity>::failure(queued.error());
    }
    return reserved;
}

/// Allocates a UUID-indexed slot as either a live entity or a deferred reservation.
forge::core::Result<Entity> World::allocate_entity_slot(
    const forge::core::Uuid entity_uuid, const bool activate) {
    if (entity_uuid.is_nil()) {
        return forge::core::Result<Entity>::failure(
            {forge::core::ErrorCode::InvalidArgument, "ecs.world",
             "Entity UUID cannot be nil."});
    }

    std::uint32_t index = 0;
    bool reused_slot = false;
    bool new_slot_created = false;
    try {
        const std::string uuid_key = entity_uuid.to_string();
        if (uuid_to_index_.contains(uuid_key)) {
            return forge::core::Result<Entity>::failure(
                {forge::core::ErrorCode::AlreadyExists, "ecs.world",
                 "The stable entity UUID already exists in this World."});
        }

        if (!free_indices_.empty()) {
            index = free_indices_.back();
            free_indices_.pop_back();
            reused_slot = true;
        } else {
            if (slots_.size() >= static_cast<std::size_t>(UINT32_MAX)) {
                return forge::core::Result<Entity>::failure(
                    {forge::core::ErrorCode::ResourceExhausted, "ecs.world",
                     "The World exhausted its 32-bit entity index space."});
            }
            index = static_cast<std::uint32_t>(slots_.size());
            slots_.emplace_back();
            new_slot_created = true;
        }

        Slot& slot = slots_[index];
        slot.uuid_key = uuid_key;
        const auto [uuid_it, inserted] = uuid_to_index_.emplace(slot.uuid_key, index);
        (void)uuid_it;
        if (!inserted) {
            slot.uuid_key.clear();
            if (reused_slot) free_indices_.push_back(index);
            else slots_.pop_back();
            return forge::core::Result<Entity>::failure(
                {forge::core::ErrorCode::AlreadyExists, "ecs.world",
                 "The stable entity UUID already exists in this World."});
        }

        slot.uuid = entity_uuid;
        slot.alive = activate;
        slot.reserved = !activate;
        if (activate) ++entity_count_;
        return forge::core::Result<Entity>::success(Entity{id_, index, slot.generation});
    } catch (const std::bad_alloc&) {
        if (reused_slot) {
            Slot& slot = slots_[index];
            if (!slot.uuid_key.empty()) {
                uuid_to_index_.erase(slot.uuid_key);
                slot.uuid_key.clear();
            }
            slot.uuid = forge::core::Uuid::nil();
            slot.alive = false;
            slot.reserved = false;
            try {
                free_indices_.push_back(index);
            } catch (...) {
                slot.retired = true;
            }
        } else if (new_slot_created) {
            slots_.pop_back();
        }
        return forge::core::Result<Entity>::failure(
            {forge::core::ErrorCode::OutOfMemory, "ecs.world",
             "Allocating an entity identity exhausted memory."});
    }
}

/// Returns a mutable slot only when the entity matches an outstanding reservation.
World::Slot* World::find_reserved_slot(const Entity entity) noexcept {
    if (state_ == WorldState::Stopping || state_ == WorldState::Disposed ||
        state_ == WorldState::Failed || entity.world_id != id_ ||
        entity.index >= slots_.size()) {
        return nullptr;
    }
    Slot& slot = slots_[entity.index];
    if (!slot.reserved || slot.alive || slot.generation != entity.generation) {
        return nullptr;
    }
    return &slot;
}

/// Cancels a pending identity reservation and advances its generation before reuse.
void World::cancel_reserved_entity(const Entity entity) noexcept {
    Slot* slot = find_reserved_slot(entity);
    if (slot == nullptr) return;

    uuid_to_index_.erase(slot->uuid_key);
    slot->uuid = forge::core::Uuid::nil();
    slot->uuid_key.clear();
    slot->reserved = false;
    slot->alive = false;
    if (slot->generation == UINT32_MAX) {
        slot->retired = true;
        return;
    }
    ++slot->generation;
    try {
        free_indices_.push_back(entity.index);
    } catch (...) {
        slot->retired = true;
    }
}

/// Assigns the complete target component signature after validating entity and registry ownership.
forge::core::Result<void> World::set_components(
    const Entity entity,
    std::vector<const ComponentDescriptor*> target_descriptors,
    const std::vector<ComponentInput>& added_components) {
    if (state_ != WorldState::Created && state_ != WorldState::Configured) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.world",
             "Immediate component changes are only allowed during World setup."});
    }
    if (!is_alive(entity)) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::NotFound, "ecs.world",
             "Components cannot be changed on a stale or cross-world entity."});
    }
    for (const ComponentDescriptor* descriptor : target_descriptors) {
        if (descriptor == nullptr) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::InvalidArgument, "ecs.world",
                 "Target component descriptors cannot be null."});
        }
        const auto registered = component_registry_.find(descriptor->id);
        if (!registered || registered.value() != descriptor) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::InvalidArgument, "ecs.world",
                 "Every target component descriptor must belong to this World's registry."});
        }
    }
    return component_storage_.set_components(entity, std::move(target_descriptors), added_components);
}

/// Destroys one live entity and advances its generation before its slot can be reused.
forge::core::Result<void> World::destroy_entity(const Entity entity) {
    if (state_ != WorldState::Created && state_ != WorldState::Configured) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.world",
             "Immediate entity destruction is only allowed during World setup."});
    }
    if (entity.world_id != id_) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidArgument, "ecs.world",
             "The entity handle belongs to another World."});
    }
    Slot* slot = find_slot(entity);
    if (slot == nullptr) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::NotFound, "ecs.world",
             "The entity handle is stale or no longer alive."});
    }
    if (command_buffer_.contains_entity(entity)) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.world",
             "An entity with pending structural commands cannot be destroyed immediately."});
    }

    bool reusable_index_reserved = false;
    if (slot->generation != UINT32_MAX) {
        try {
            free_indices_.push_back(entity.index);
            reusable_index_reserved = true;
        } catch (const std::bad_alloc&) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::OutOfMemory, "ecs.world",
                 "Entity destruction could not reserve its reusable index."});
        }
    }

    if (component_storage_.contains(entity)) {
        const auto removed_components = component_storage_.erase(entity);
        if (!removed_components) {
            if (reusable_index_reserved) free_indices_.pop_back();
            return removed_components;
        }
    }

    uuid_to_index_.erase(slot->uuid_key);
    slot->uuid = forge::core::Uuid::nil();
    slot->uuid_key.clear();
    slot->alive = false;
    if (slot->generation == UINT32_MAX) {
        slot->retired = true;
    } else {
        ++slot->generation;
    }
    --entity_count_;
    return forge::core::Result<void>::success();
}

/// Reports whether the handle belongs to this live World and matches an active generation.
bool World::is_alive(const Entity entity) const noexcept {
    return find_slot(entity) != nullptr;
}


/// Queues a target component signature after validating entity and registry ownership.
forge::core::Result<void> World::queue_set_components(
    const Entity entity,
    std::vector<const ComponentDescriptor*> target_descriptors,
    const std::vector<ComponentInput>& added_components) {
    if (state_ != WorldState::Running && state_ != WorldState::Paused) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.world",
             "Structural commands can only be queued by an active or paused World."});
    }
    if (!is_alive(entity)) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::NotFound, "ecs.world",
             "Components cannot be queued for a stale or cross-world entity."});
    }
    for (const ComponentDescriptor* descriptor : target_descriptors) {
        if (descriptor == nullptr) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::InvalidArgument, "ecs.world",
                 "Target component descriptors cannot be null."});
        }
        const auto registered = component_registry_.find(descriptor->id);
        if (!registered || registered.value() != descriptor) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::InvalidArgument, "ecs.world",
                 "Every queued descriptor must belong to this World's registry."});
        }
    }
    return command_buffer_.queue_set_components(
        entity, std::move(target_descriptors), added_components);
}

/// Queues entity destruction for the next structural commit.
forge::core::Result<void> World::queue_destroy_entity(const Entity entity) {
    if (state_ != WorldState::Running && state_ != WorldState::Paused) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.world",
             "Structural commands can only be queued by an active or paused World."});
    }
    if (!is_alive(entity)) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::NotFound, "ecs.world",
             "A destroy command requires a live entity from this World."});
    }
    return command_buffer_.queue_destroy_entity(entity);
}

/// Atomically applies all pending structural commands at a safe point.
forge::core::Result<void> World::commit_commands() {
    if (state_ != WorldState::Running) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.world",
             "Structural command batches can only commit while the World is Running."});
    }
    const auto& commands = command_buffer_.commands();
    if (commands.empty()) return forge::core::Result<void>::success();

    std::size_t reusable_destroy_count = 0;
    std::size_t create_count = 0;
    for (std::size_t index = 0; index < commands.size(); ++index) {
        const detail::StructuralCommand& command = commands[index];
        if (command.kind == detail::StructuralCommand::Kind::CreateEntity) {
            if (find_reserved_slot(command.entity) == nullptr) {
                return forge::core::Result<void>::failure(
                    {forge::core::ErrorCode::NotFound, "ecs.world",
                     "A queued create command targets an expired or invalid identity reservation."});
            }
            ++create_count;
        } else if (!is_alive(command.entity)) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::NotFound, "ecs.world",
                 "A queued command targets an entity that is no longer alive."});
        }

        if (command.kind == detail::StructuralCommand::Kind::DestroyEntity) {
            const Slot* slot = find_slot(command.entity);
            if (slot != nullptr && slot->generation != UINT32_MAX) ++reusable_destroy_count;
        }
        for (std::size_t other = index + 1; other < commands.size(); ++other) {
            if (commands[index].entity != commands[other].entity) continue;
            const bool current_structural_identity =
                command.kind == detail::StructuralCommand::Kind::CreateEntity ||
                command.kind == detail::StructuralCommand::Kind::DestroyEntity;
            const bool other_structural_identity =
                commands[other].kind == detail::StructuralCommand::Kind::CreateEntity ||
                commands[other].kind == detail::StructuralCommand::Kind::DestroyEntity;
            if (current_structural_identity || other_structural_identity) {
                return forge::core::Result<void>::failure(
                    {forge::core::ErrorCode::InvalidArgument, "ecs.world",
                     "A batch cannot repeat entity creation/destruction or mix it with component changes for one entity."});
            }
        }
    }

    if (component_storage_.size() > 250'000 ||
        create_count > 250'000 - component_storage_.size()) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::ResourceExhausted, "ecs.world",
             "The atomic structural snapshot exceeds the configured entity limit."});
    }

    if (reusable_destroy_count > free_indices_.max_size() - free_indices_.size()) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::ResourceExhausted, "ecs.world",
             "The structural batch exceeds the entity index reuse capacity."});
    }
    try {
        free_indices_.reserve(free_indices_.size() + reusable_destroy_count);
    } catch (const std::bad_alloc&) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::OutOfMemory, "ecs.world",
             "The World could not reserve entity slots for an atomic structural batch."});
    }

    auto staged_result = component_storage_.clone();
    if (!staged_result) {
        return forge::core::Result<void>::failure(staged_result.error());
    }
    std::unique_ptr<ArchetypeStorage> staged = std::move(staged_result).value();
    for (const detail::StructuralCommand& command : commands) {
        if (command.kind == detail::StructuralCommand::Kind::DestroyEntity) {
            if (staged->contains(command.entity)) {
                const auto removed = staged->erase(command.entity);
                if (!removed) return removed;
            }
            continue;
        }

        std::vector<ComponentInput> inputs;
        try {
            inputs.reserve(command.added_components.size());
            for (const detail::OwnedComponent& component : command.added_components) {
                inputs.push_back({component.id(), component.data()});
            }
        } catch (const std::bad_alloc&) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::OutOfMemory, "ecs.world",
                 "Preparing a queued component command exhausted memory."});
        }
        forge::core::Result<void> applied = [&]() {
            try {
                return staged->set_components(
                    command.entity, command.target_descriptors, inputs);
            } catch (const std::bad_alloc&) {
                return forge::core::Result<void>::failure(
                    {forge::core::ErrorCode::OutOfMemory, "ecs.world",
                     "Copying a queued target signature exhausted memory."});
            } catch (...) {
                return forge::core::Result<void>::failure(
                    {forge::core::ErrorCode::InternalError, "ecs.world",
                     "Applying a queued structural command raised an unexpected exception."});
            }
        }();
        if (!applied) return applied;
    }

    component_storage_.swap(*staged);
    for (const detail::StructuralCommand& command : commands) {
        if (command.kind == detail::StructuralCommand::Kind::CreateEntity) {
            Slot* slot = find_reserved_slot(command.entity);
            if (slot != nullptr) {
                slot->reserved = false;
                slot->alive = true;
                ++entity_count_;
            }
            continue;
        }
        if (command.kind != detail::StructuralCommand::Kind::DestroyEntity) continue;
        Slot* slot = find_slot(command.entity);
        if (slot == nullptr) continue;
        if (slot->generation != UINT32_MAX) {
            free_indices_.push_back(command.entity.index);
            ++slot->generation;
        } else {
            slot->retired = true;
        }
        uuid_to_index_.erase(slot->uuid_key);
        slot->uuid = forge::core::Uuid::nil();
        slot->uuid_key.clear();
        slot->alive = false;
        --entity_count_;
    }
    command_buffer_.clear();
    return forge::core::Result<void>::success();
}


/// Discards commands appended after a valid system checkpoint.
forge::core::Result<void> World::discard_commands_from(const std::size_t checkpoint) {
    if ((state_ != WorldState::Running && state_ != WorldState::Paused) ||
        checkpoint > command_buffer_.size()) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidArgument, "ecs.world",
             "The structural command checkpoint is invalid for this World."});
    }
    const auto& commands = command_buffer_.commands();
    for (std::size_t index = checkpoint; index < commands.size(); ++index) {
        if (commands[index].kind == detail::StructuralCommand::Kind::CreateEntity) {
            cancel_reserved_entity(commands[index].entity);
        }
    }
    command_buffer_.truncate(checkpoint);
    return forge::core::Result<void>::success();
}

/// Discards all pending structural commands and their owned component values.
void World::clear_commands() noexcept {
    for (const detail::StructuralCommand& command : command_buffer_.commands()) {
        if (command.kind == detail::StructuralCommand::Kind::CreateEntity) {
            cancel_reserved_entity(command.entity);
        }
    }
    command_buffer_.clear();
}

/// Returns the number of pending structural commands.
std::size_t World::pending_command_count() const noexcept {
    return command_buffer_.size();
}

/// Returns a bounded snapshot of matching generation-checked entity handles.
forge::core::Result<std::vector<Entity>> World::query(const EntityQuery& description) const {
    if (state_ == WorldState::Stopping || state_ == WorldState::Disposed ||
        state_ == WorldState::Failed) {
        return forge::core::Result<std::vector<Entity>>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.query",
             "Queries cannot run while the World is stopping, disposed or failed."});
    }
    const std::size_t term_count =
        description.required.size() + description.optional.size() + description.excluded.size();
    if (term_count > EntityQuery::kMaximumTerms ||
        description.max_results == 0 ||
        description.max_results > EntityQuery::kMaximumResults) {
        return forge::core::Result<std::vector<Entity>>::failure(
            {forge::core::ErrorCode::InvalidArgument, "ecs.query",
             "Query term count or result limit is outside the supported bounds."});
    }

    const auto validate_group = [](const std::vector<ComponentTypeId>& group) {
        for (std::size_t index = 0; index < group.size(); ++index) {
            if (!group[index].is_valid()) return false;
            for (std::size_t other = index + 1; other < group.size(); ++other) {
                if (group[index] == group[other]) return false;
            }
        }
        return true;
    };
    if (!validate_group(description.required) ||
        !validate_group(description.optional) ||
        !validate_group(description.excluded)) {
        return forge::core::Result<std::vector<Entity>>::failure(
            {forge::core::ErrorCode::InvalidArgument, "ecs.query",
             "Query groups must contain valid, unique component type IDs."});
    }
    const auto overlaps = [](const std::vector<ComponentTypeId>& left,
                             const std::vector<ComponentTypeId>& right) {
        for (const ComponentTypeId id : left) {
            if (std::find(right.begin(), right.end(), id) != right.end()) return true;
        }
        return false;
    };
    if (overlaps(description.required, description.optional) ||
        overlaps(description.required, description.excluded) ||
        overlaps(description.optional, description.excluded)) {
        return forge::core::Result<std::vector<Entity>>::failure(
            {forge::core::ErrorCode::InvalidArgument, "ecs.query",
             "Required, optional and excluded component groups must be disjoint."});
    }
    const auto validate_registered = [this](const std::vector<ComponentTypeId>& group) {
        for (const ComponentTypeId id : group) {
            if (!component_registry_.find(id)) return false;
        }
        return true;
    };
    if (!validate_registered(description.required) ||
        !validate_registered(description.optional) ||
        !validate_registered(description.excluded)) {
        return forge::core::Result<std::vector<Entity>>::failure(
            {forge::core::ErrorCode::NotFound, "ecs.query",
             "Every query term must refer to a component registered by this World."});
    }
    if (!description.required.empty()) {
        return component_storage_.query(
            description.required, description.excluded, description.max_results,
            EntityQuery::kMaximumScannedEntities);
    }
    if (slots_.size() > EntityQuery::kMaximumScannedEntities) {
        return forge::core::Result<std::vector<Entity>>::failure(
            {forge::core::ErrorCode::ResourceExhausted, "ecs.query",
             "The World exceeds the configured maximum entity scan count."});
    }

    std::vector<Entity> matches;
    try {
        matches.reserve(std::min(entity_count_, description.max_results));
        for (std::size_t index = 0; index < slots_.size(); ++index) {
            const Slot& slot = slots_[index];
            if (!slot.alive) continue;
            const Entity entity{id_, static_cast<std::uint32_t>(index), slot.generation};

            bool matches_required = true;
            for (const ComponentTypeId id : description.required) {
                if (component_storage_.component_data(entity, id) == nullptr) {
                    matches_required = false;
                    break;
                }
            }
            if (!matches_required) continue;

            bool matches_excluded = true;
            for (const ComponentTypeId id : description.excluded) {
                if (component_storage_.component_data(entity, id) != nullptr) {
                    matches_excluded = false;
                    break;
                }
            }
            if (!matches_excluded) continue;

            if (matches.size() >= description.max_results) {
                return forge::core::Result<std::vector<Entity>>::failure(
                    {forge::core::ErrorCode::ResourceExhausted, "ecs.query",
                     "The query result exceeded its configured maximum result count."});
            }
            matches.push_back(entity);
        }
    } catch (const std::bad_alloc&) {
        return forge::core::Result<std::vector<Entity>>::failure(
            {forge::core::ErrorCode::OutOfMemory, "ecs.query",
             "Allocating the bounded query snapshot exhausted memory."});
    }
    return forge::core::Result<std::vector<Entity>>::success(std::move(matches));
}

/// Returns the canonical stable component IDs currently attached to a live entity.
forge::core::Result<std::vector<ComponentTypeId>> World::component_type_ids(
    const Entity entity) const {
    if (!is_alive(entity)) {
        return forge::core::Result<std::vector<ComponentTypeId>>::failure(
            {forge::core::ErrorCode::NotFound, "ecs.world",
             "Component signature lookup requires a live entity from this World."});
    }
    if (!component_storage_.contains(entity)) {
        return forge::core::Result<std::vector<ComponentTypeId>>::success({});
    }
    return component_storage_.component_types(entity);
}

/// Reports whether a live entity contains a registered component type.
forge::core::Result<bool> World::has_component(
    const Entity entity, const ComponentTypeId component) const {
    if (!is_alive(entity)) {
        return forge::core::Result<bool>::failure(
            {forge::core::ErrorCode::NotFound, "ecs.world",
             "Component membership requires a live entity from this World."});
    }
    if (!component.is_valid()) {
        return forge::core::Result<bool>::failure(
            {forge::core::ErrorCode::InvalidArgument, "ecs.world",
             "Component membership requires a valid stable component ID."});
    }
    const auto descriptor = component_registry_.find(component);
    if (!descriptor) {
        return forge::core::Result<bool>::failure(descriptor.error());
    }
    return forge::core::Result<bool>::success(
        component_storage_.component_data(entity, component) != nullptr);
}

/// Returns the stable UUID for one live entity handle.
forge::core::Result<forge::core::Uuid> World::get_uuid(const Entity entity) const {
    const Slot* slot = find_slot(entity);
    if (slot == nullptr) {
        return forge::core::Result<forge::core::Uuid>::failure(
            {forge::core::ErrorCode::NotFound, "ecs.world",
             "The entity handle is stale, cross-world or no longer alive."});
    }
    return forge::core::Result<forge::core::Uuid>::success(slot->uuid);
}

/// Disposes the World using the same terminal cleanup path as stop().
forge::core::Result<void> World::dispose() {
    return stop();
}

/// Reports whether the World has entered its terminal Disposed state.
bool World::is_disposed() const noexcept {
    return state_ == WorldState::Disposed;
}

/// Returns the number of currently live entities.
std::size_t World::entity_count() const noexcept {
    return entity_count_;
}

/// Returns the number of component types registered by this World.
std::size_t World::component_type_count() const noexcept {
    return component_registry_.size();
}

/// Returns the number of entities that currently have component storage rows.
std::size_t World::component_entity_count() const noexcept {
    return component_storage_.size();
}

/// Creates a pointer-free snapshot using each component's explicit serializer.
forge::core::Result<WorldSnapshot> World::snapshot() const {
    if (scheduler_phase_active_) {
        return forge::core::Result<WorldSnapshot>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.serialization",
             "A World cannot be snapshotted from inside a system callback."});
    }
    if (state_ == WorldState::Stopping || state_ == WorldState::Disposed ||
        state_ == WorldState::Failed) {
        return forge::core::Result<WorldSnapshot>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.serialization",
             "A stopping, disposed or failed World cannot be snapshotted."});
    }
    if (pending_command_count() != 0) {
        return forge::core::Result<WorldSnapshot>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.serialization",
             "A World snapshot requires a structural safe point with no pending commands."});
    }
    if (entity_count_ > WorldSnapshot::kMaximumEntities) {
        return forge::core::Result<WorldSnapshot>::failure(
            {forge::core::ErrorCode::ResourceExhausted, "ecs.serialization",
             "The World exceeds the maximum snapshot entity count."});
    }

    WorldSnapshot result;
    std::size_t total_components = 0;
    std::size_t total_payload_bytes = 0;
    try {
        result.entities.reserve(entity_count_);
        for (std::size_t index = 0; index < slots_.size(); ++index) {
            const Slot& slot = slots_[index];
            if (!slot.alive) continue;
            const Entity entity{id_, static_cast<std::uint32_t>(index), slot.generation};
            SerializedEntity serialized_entity;
            serialized_entity.uuid = slot.uuid;

            auto component_ids = component_type_ids(entity);
            if (!component_ids) {
                return forge::core::Result<WorldSnapshot>::failure(component_ids.error());
            }
            if (component_ids.value().size() > WorldSnapshot::kMaximumComponentsPerEntity ||
                component_ids.value().size() >
                    WorldSnapshot::kMaximumTotalComponents - total_components) {
                return forge::core::Result<WorldSnapshot>::failure(
                    {forge::core::ErrorCode::ResourceExhausted, "ecs.serialization",
                     "The World exceeds a snapshot component count limit."});
            }
            total_components += component_ids.value().size();
            serialized_entity.components.reserve(component_ids.value().size());

            for (const ComponentTypeId component_id : component_ids.value()) {
                const auto descriptor_result = component_registry_.find(component_id);
                if (!descriptor_result) {
                    return forge::core::Result<WorldSnapshot>::failure(descriptor_result.error());
                }
                const ComponentDescriptor& descriptor = *descriptor_result.value();
                if (descriptor.serialize == nullptr || descriptor.deserialize == nullptr) {
                    return forge::core::Result<WorldSnapshot>::failure(
                        {forge::core::ErrorCode::Unsupported, "ecs.serialization",
                         "Component type " + std::to_string(component_id.value) +
                             " has no explicit serializer/deserializer pair."});
                }
                const void* value = component_storage_.component_data(entity, component_id);
                if (value == nullptr) {
                    return forge::core::Result<WorldSnapshot>::failure(
                        {forge::core::ErrorCode::InternalError, "ecs.serialization",
                         "A live entity signature references missing component storage."});
                }

                forge::core::Result<std::vector<std::byte>> payload =
                    forge::core::Result<std::vector<std::byte>>::failure(
                        {forge::core::ErrorCode::InternalError, "ecs.serialization",
                         "The component serializer did not return a result."});
                try {
                    payload = descriptor.serialize(value);
                } catch (const std::bad_alloc&) {
                    return forge::core::Result<WorldSnapshot>::failure(
                        {forge::core::ErrorCode::OutOfMemory, "ecs.serialization",
                         "A component serializer exhausted memory."});
                } catch (...) {
                    return forge::core::Result<WorldSnapshot>::failure(
                        {forge::core::ErrorCode::InternalError, "ecs.serialization",
                         "A component serializer raised an unexpected exception."});
                }
                if (!payload) {
                    return forge::core::Result<WorldSnapshot>::failure(payload.error());
                }
                if (payload.value().size() > WorldSnapshot::kMaximumComponentPayloadBytes ||
                    payload.value().size() >
                        WorldSnapshot::kMaximumTotalPayloadBytes - total_payload_bytes) {
                    return forge::core::Result<WorldSnapshot>::failure(
                        {forge::core::ErrorCode::ResourceExhausted, "ecs.serialization",
                         "A component or the World snapshot exceeds the payload byte limit."});
                }
                total_payload_bytes += payload.value().size();
                serialized_entity.components.push_back(
                    SerializedComponent{component_id, descriptor.schema_version,
                                        std::move(payload).value()});
            }
            result.entities.push_back(std::move(serialized_entity));
        }
    } catch (const std::bad_alloc&) {
        return forge::core::Result<WorldSnapshot>::failure(
            {forge::core::ErrorCode::OutOfMemory, "ecs.serialization",
             "Building the World snapshot exhausted memory."});
    }

    const auto valid = result.validate();
    if (!valid) return forge::core::Result<WorldSnapshot>::failure(valid.error());
    return forge::core::Result<WorldSnapshot>::success(std::move(result));
}

/// Atomically restores a snapshot into an empty Running World using registered component serializers.
forge::core::Result<void> World::restore_snapshot(
    const WorldSnapshot& snapshot,
    const UnknownComponentPolicy unknown_components) {
    if (unknown_components != UnknownComponentPolicy::Reject) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidArgument, "ecs.serialization",
             "The requested unknown-component policy is not supported."});
    }
    if (scheduler_phase_active_ || state_ != WorldState::Running ||
        entity_count_ != 0 || component_storage_.size() != 0 ||
        pending_command_count() != 0 || !uuid_to_index_.empty()) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.serialization",
             "Snapshot restore requires an empty Running World with no pending commands."});
    }
    const auto valid = snapshot.validate();
    if (!valid) return valid;

    try {
        for (const SerializedEntity& serialized_entity : snapshot.entities) {
            std::vector<const ComponentDescriptor*> descriptors;
            std::vector<detail::OwnedComponent> owned_components;
            descriptors.reserve(serialized_entity.components.size());
            owned_components.reserve(serialized_entity.components.size());

            for (const SerializedComponent& serialized_component : serialized_entity.components) {
                const auto descriptor_result = component_registry_.find(serialized_component.type_id);
                if (!descriptor_result) {
                    clear_commands();
                    return forge::core::Result<void>::failure(
                        {forge::core::ErrorCode::NotFound, "ecs.serialization",
                         "The snapshot references a component type that is not registered by this World."});
                }
                const ComponentDescriptor& descriptor = *descriptor_result.value();
                if (descriptor.schema_version != serialized_component.schema_version) {
                    clear_commands();
                    return forge::core::Result<void>::failure(
                        {forge::core::ErrorCode::Unsupported, "ecs.serialization",
                         "A snapshot component schema version does not match the registered component schema."});
                }
                if (descriptor.serialize == nullptr || descriptor.deserialize == nullptr) {
                    clear_commands();
                    return forge::core::Result<void>::failure(
                        {forge::core::ErrorCode::Unsupported, "ecs.serialization",
                         "The registered component type has no explicit serializer/deserializer pair."});
                }

                auto restored = detail::OwnedComponent::deserialize(
                    descriptor, serialized_component.payload);
                if (!restored) {
                    clear_commands();
                    return forge::core::Result<void>::failure(restored.error());
                }
                descriptors.push_back(&descriptor);
                owned_components.push_back(std::move(restored).value());
            }

            std::vector<ComponentInput> inputs;
            inputs.reserve(owned_components.size());
            for (const detail::OwnedComponent& component : owned_components) {
                inputs.push_back({component.id(), component.data()});
            }
            const auto queued = queue_create_entity(
                serialized_entity.uuid, std::move(descriptors), inputs);
            if (!queued) {
                clear_commands();
                return forge::core::Result<void>::failure(queued.error());
            }
        }
    } catch (const std::bad_alloc&) {
        clear_commands();
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::OutOfMemory, "ecs.serialization",
             "Preparing the atomic World restore exhausted memory."});
    }

    const auto committed = commit_commands();
    if (!committed) {
        clear_commands();
        return committed;
    }
    return forge::core::Result<void>::success();
}

/// Returns a mutable slot only when the entity belongs to this World and matches a live generation.
World::Slot* World::find_slot(const Entity entity) noexcept {
    if (state_ == WorldState::Stopping || state_ == WorldState::Disposed ||
        state_ == WorldState::Failed || entity.world_id != id_ ||
        entity.index >= slots_.size()) {
        return nullptr;
    }
    Slot& slot = slots_[entity.index];
    if (!slot.alive || slot.generation != entity.generation) {
        return nullptr;
    }
    return &slot;
}

/// Returns a const slot only when the entity belongs to this World and matches a live generation.
const World::Slot* World::find_slot(const Entity entity) const noexcept {
    if (state_ == WorldState::Stopping || state_ == WorldState::Disposed ||
        state_ == WorldState::Failed || entity.world_id != id_ ||
        entity.index >= slots_.size()) {
        return nullptr;
    }
    const Slot& slot = slots_[entity.index];
    if (!slot.alive || slot.generation != entity.generation) {
        return nullptr;
    }
    return &slot;
}

} // namespace forge::ecs
