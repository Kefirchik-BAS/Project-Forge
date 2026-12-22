#pragma once

#include <forge/core/result.hpp>
#include <forge/core/uuid.hpp>
#include <forge/ecs/archetype_storage.hpp>
#include <forge/ecs/component_registry.hpp>
#include <forge/ecs/entity.hpp>
#include <forge/ecs/entity_command_buffer.hpp>
#include <forge/ecs/query.hpp>
#include <forge/ecs/serialization.hpp>

#include <cstddef>
#include <new>
#include <cstdint>
#include <string>
#include <type_traits>
#include <unordered_map>
#include <utility>
#include <vector>

namespace forge::ecs {

/// Represents the validated lifecycle state of one World instance.
enum class WorldState : std::uint8_t {
    Created,
    Configured,
    Running,
    Paused,
    Stopping,
    Disposed,
    Failed
};

/// Owns entity identity, component registration and component storage for one isolated World.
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

    /// Returns the current lifecycle state.
    [[nodiscard]] WorldState state() const noexcept;

    /// Completes setup and transitions Created to Configured.
    [[nodiscard]] forge::core::Result<void> configure();

    /// Starts a configured World.
    [[nodiscard]] forge::core::Result<void> start();

    /// Pauses a running World without discarding its state.
    [[nodiscard]] forge::core::Result<void> pause();

    /// Resumes a paused World.
    [[nodiscard]] forge::core::Result<void> resume();

    /// Stops the World, clears pending work and invalidates every entity handle.
    [[nodiscard]] forge::core::Result<void> stop();

    /// Registers a component type before it is used by this World.
    template <typename TComponent>
    [[nodiscard]] forge::core::Result<const ComponentDescriptor*> register_component(
        ComponentTypeId id,
        std::uint32_t schema_version,
        const ComponentDescriptor::Serialize serialize = nullptr,
        const ComponentDescriptor::Deserialize deserialize = nullptr) {
        if (state_ != WorldState::Created && state_ != WorldState::Configured) {
            return forge::core::Result<const ComponentDescriptor*>::failure(
                {forge::core::ErrorCode::InvalidState, "ecs.world",
                 "Components can only be registered before the World starts running."});
        }
        auto registered = component_registry_.register_component<TComponent>(
            id, schema_version, serialize, deserialize);
        if (registered && state_ == WorldState::Created) state_ = WorldState::Configured;
        return registered;
    }

    /// Creates an entity with a newly generated UUIDv7 identity.
    [[nodiscard]] forge::core::Result<Entity> create_entity();

    /// Creates an entity using a caller-supplied stable UUID, rejecting nil or duplicate identities.
    [[nodiscard]] forge::core::Result<Entity> create_entity(forge::core::Uuid entity_uuid);

    /// Reserves an entity handle and queues its creation for the next structural commit.
    /// The returned handle is not alive or query-visible until commit succeeds.
    [[nodiscard]] forge::core::Result<Entity> queue_create_entity(
        std::vector<const ComponentDescriptor*> initial_descriptors,
        const std::vector<ComponentInput>& initial_components = {});

    /// Reserves a caller-supplied stable UUID and queues creation with initial components.
    [[nodiscard]] forge::core::Result<Entity> queue_create_entity(
        forge::core::Uuid entity_uuid,
        std::vector<const ComponentDescriptor*> initial_descriptors,
        const std::vector<ComponentInput>& initial_components = {});

    /// Assigns the complete target component signature immediately; intended for setup/bootstrap.
    [[nodiscard]] forge::core::Result<void> set_components(
        Entity entity,
        std::vector<const ComponentDescriptor*> target_descriptors,
        const std::vector<ComponentInput>& added_components = {});

    /// Queues a target component signature and copies new values into World-owned command memory.
    [[nodiscard]] forge::core::Result<void> queue_set_components(
        Entity entity,
        std::vector<const ComponentDescriptor*> target_descriptors,
        const std::vector<ComponentInput>& added_components = {});

    /// Queues entity destruction for the next structural commit.
    [[nodiscard]] forge::core::Result<void> queue_destroy_entity(Entity entity);

    /// Atomically applies all pending structural commands at a safe point.
    [[nodiscard]] forge::core::Result<void> commit_commands();

    /// Discards all pending structural commands and their owned component values.
    void clear_commands() noexcept;

    /// Returns the number of pending structural commands.
    [[nodiscard]] std::size_t pending_command_count() const noexcept;

    /// Returns the registered stable component ID for a native component type.
    template <typename TComponent>
    [[nodiscard]] forge::core::Result<ComponentTypeId> component_type_id() const {
        const auto descriptor = component_registry_.find<TComponent>();
        if (!descriptor) {
            return forge::core::Result<ComponentTypeId>::failure(descriptor.error());
        }
        return forge::core::Result<ComponentTypeId>::success(descriptor.value()->id);
    }

    /// Discards commands appended after a known checkpoint, preserving earlier systems' work.
    [[nodiscard]] forge::core::Result<void> discard_commands_from(std::size_t checkpoint);

    /// Returns the canonical stable component IDs currently attached to a live entity.
    [[nodiscard]] forge::core::Result<std::vector<ComponentTypeId>> component_type_ids(
        Entity entity) const;

    /// Reports whether a live entity contains a registered component type.
    [[nodiscard]] forge::core::Result<bool> has_component(
        Entity entity, ComponentTypeId component) const;

    /// Returns a typed read-only component pointer valid until the next structural change.
    template <typename TComponent>
    [[nodiscard]] forge::core::Result<const TComponent*> get_component(Entity entity) const {
        if (!is_alive(entity)) {
            return forge::core::Result<const TComponent*>::failure(
                {forge::core::ErrorCode::NotFound, "ecs.world",
                 "The entity handle is stale, cross-world or no longer alive."});
        }
        const auto descriptor = component_registry_.find<TComponent>();
        if (!descriptor) {
            return forge::core::Result<const TComponent*>::failure(descriptor.error());
        }
        const void* value = component_storage_.component_data(entity, descriptor.value()->id);
        if (value == nullptr) {
            return forge::core::Result<const TComponent*>::failure(
                {forge::core::ErrorCode::NotFound, "ecs.world",
                 "The entity does not contain the requested component type."});
        }
        return forge::core::Result<const TComponent*>::success(
            static_cast<const TComponent*>(value));
    }

    /// Replaces one existing component value at a World safe point without changing the entity signature.
    template <typename TComponent>
    [[nodiscard]] forge::core::Result<void> set_component(
        Entity entity, const TComponent& value) {
        if (!is_alive(entity)) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::NotFound, "ecs.world",
                 "The entity handle is stale, cross-world or no longer alive."});
        }
        if (state_ == WorldState::Stopping || state_ == WorldState::Disposed ||
            state_ == WorldState::Failed ||
            ((state_ == WorldState::Running || state_ == WorldState::Paused) &&
             (scheduler_phase_active_ || pending_command_count() != 0))) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::InvalidState, "ecs.world",
                 "Component values can only be replaced at a World safe point."});
        }

        const auto descriptor = component_registry_.find<TComponent>();
        if (!descriptor) {
            return forge::core::Result<void>::failure(descriptor.error());
        }
        void* destination = component_storage_.component_data(entity, descriptor.value()->id);
        if (destination == nullptr) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::NotFound, "ecs.world",
                 "The entity does not contain the requested component type."});
        }

        alignas(TComponent) std::byte temporary[sizeof(TComponent)];
        try {
            descriptor.value()->copy_construct(temporary, &value);
        } catch (const std::bad_alloc&) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::OutOfMemory, "ecs.world",
                 "Copying the replacement component value exhausted memory."});
        } catch (...) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::InternalError, "ecs.world",
                 "Copying the replacement component value failed."});
        }

        descriptor.value()->destroy(destination);
        descriptor.value()->move_construct(destination, temporary);
        descriptor.value()->destroy(temporary);
        return forge::core::Result<void>::success();
    }

    /// Replaces one existing component value at a World safe point without changing the entity signature.
    template <typename TComponent>
    [[nodiscard]] forge::core::Result<void> set_component(
        Entity entity, const TComponent& value) {
        if (!is_alive(entity)) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::NotFound, "ecs.world",
                 "The entity handle is stale, cross-world or no longer alive."});
        }
        if (state_ == WorldState::Stopping || state_ == WorldState::Disposed ||
            state_ == WorldState::Failed ||
            ((state_ == WorldState::Running || state_ == WorldState::Paused) &&
             (scheduler_phase_active_ || pending_command_count() != 0))) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::InvalidState, "ecs.world",
                 "Component values can only be replaced at a World safe point."});
        }

        const auto descriptor = component_registry_.find<TComponent>();
        if (!descriptor) {
            return forge::core::Result<void>::failure(descriptor.error());
        }
        void* destination = component_storage_.component_data(entity, descriptor.value()->id);
        if (destination == nullptr) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::NotFound, "ecs.world",
                 "The entity does not contain the requested component type."});
        }

        alignas(TComponent) std::byte temporary[sizeof(TComponent)];
        try {
            descriptor.value()->copy_construct(temporary, &value);
        } catch (const std::bad_alloc&) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::OutOfMemory, "ecs.world",
                 "Copying the replacement component value exhausted memory."});
        } catch (...) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::InternalError, "ecs.world",
                 "Copying the replacement component value failed."});
        }

        descriptor.value()->destroy(destination);
        descriptor.value()->move_construct(destination, temporary);
        descriptor.value()->destroy(temporary);
        return forge::core::Result<void>::success();
    }

    /// Destroys one live entity, removes its components and advances its generation before reuse.
    [[nodiscard]] forge::core::Result<void> destroy_entity(Entity entity);

    /// Reports whether the handle belongs to this live World and matches an active generation.
    [[nodiscard]] bool is_alive(Entity entity) const noexcept;

    /// Returns a bounded snapshot of matching generation-checked entity handles.
    [[nodiscard]] forge::core::Result<std::vector<Entity>> query(const EntityQuery& description) const;

    /// Returns the stable UUID for one live entity handle.
    [[nodiscard]] forge::core::Result<forge::core::Uuid> get_uuid(Entity entity) const;

    /// Invalidates all current entity handles and component rows and prevents further creation.
    [[nodiscard]] forge::core::Result<void> dispose();

    /// Reports whether the World has entered its terminal Disposed state.
    [[nodiscard]] bool is_disposed() const noexcept;

    /// Returns the number of currently live entities.
    [[nodiscard]] std::size_t entity_count() const noexcept;

    /// Returns the number of component types registered by this World.
    [[nodiscard]] std::size_t component_type_count() const noexcept;

    /// Returns the number of entities that currently have component storage rows.
    [[nodiscard]] std::size_t component_entity_count() const noexcept;

    /// Creates a pointer-free snapshot using each component's explicit serializer.
    [[nodiscard]] forge::core::Result<WorldSnapshot> snapshot() const;

    /// Atomically restores a snapshot into an empty Running World using registered component serializers.
    [[nodiscard]] forge::core::Result<void> restore_snapshot(
        const WorldSnapshot& snapshot,
        UnknownComponentPolicy unknown_components = UnknownComponentPolicy::Reject);

private:
    struct Slot {
        std::uint32_t generation{1};
        bool alive{false};
        bool reserved{false};
        bool retired{false};
        forge::core::Uuid uuid{forge::core::Uuid::nil()};
        std::string uuid_key;
    };

    /// Returns a mutable slot only when the entity belongs to this World and matches a live generation.
    [[nodiscard]] Slot* find_slot(Entity entity) noexcept;

    /// Returns a const slot only when the entity belongs to this World and matches a live generation.
    [[nodiscard]] const Slot* find_slot(Entity entity) const noexcept;

    /// Allocates a UUID-indexed slot as either a live entity or a deferred reservation.
    [[nodiscard]] forge::core::Result<Entity> allocate_entity_slot(
        forge::core::Uuid entity_uuid, bool activate);

    /// Returns a mutable slot only when the entity matches an outstanding reservation.
    [[nodiscard]] Slot* find_reserved_slot(Entity entity) noexcept;

    /// Cancels a pending identity reservation and advances its generation before reuse.
    void cancel_reserved_entity(Entity entity) noexcept;

    // Declaration order ensures command payloads and storage are destroyed before descriptors.
    ComponentRegistry component_registry_;
    ArchetypeStorage component_storage_;
    detail::EntityCommandBuffer command_buffer_;
    WorldId id_;
    std::vector<Slot> slots_;
    std::vector<std::uint32_t> free_indices_;
    std::unordered_map<std::string, std::uint32_t> uuid_to_index_;
    std::size_t entity_count_{0};
    WorldState state_{WorldState::Created};
    bool scheduler_phase_active_{false};

    friend class SystemScheduler;
};

} // namespace forge::ecs
