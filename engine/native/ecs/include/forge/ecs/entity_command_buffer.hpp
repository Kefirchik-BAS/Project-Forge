#pragma once

#include <forge/core/result.hpp>
#include <forge/ecs/archetype_storage.hpp>

#include <cstddef>
#include <vector>

namespace forge::ecs::detail {

/// Owns one copied component payload so queued commands never retain caller memory.
class OwnedComponent final {
public:
    OwnedComponent() = default;
    ~OwnedComponent();

    OwnedComponent(const OwnedComponent&) = delete;
    OwnedComponent& operator=(const OwnedComponent&) = delete;
    OwnedComponent(OwnedComponent&& other) noexcept;
    OwnedComponent& operator=(OwnedComponent&& other) noexcept;

    /// Copies one component value into correctly aligned command-owned memory.
    [[nodiscard]] static forge::core::Result<OwnedComponent> copy(
        const ComponentDescriptor& descriptor, const void* source);

    /// Deserializes one payload into correctly aligned owned component memory.
    [[nodiscard]] static forge::core::Result<OwnedComponent> deserialize(
        const ComponentDescriptor& descriptor, const std::vector<std::byte>& payload);

    /// Returns the stable component type ID for this owned payload.
    [[nodiscard]] ComponentTypeId id() const noexcept;

    /// Returns the command-owned component value address.
    [[nodiscard]] const void* data() const noexcept;

private:
    /// Destroys the owned component object and releases its aligned allocation.
    void reset() noexcept;

    const ComponentDescriptor* descriptor_{nullptr};
    void* data_{nullptr};
};

/// Stores one deferred structural operation for a generation-checked entity.
struct StructuralCommand {
    enum class Kind {
        CreateEntity,
        SetComponents,
        DestroyEntity
    };

    Kind kind{Kind::DestroyEntity};
    Entity entity{};
    std::vector<const ComponentDescriptor*> target_descriptors;
    std::vector<OwnedComponent> added_components;
};

/// Buffers bounded structural changes until World commits them at a safe point.
class EntityCommandBuffer final {
public:
    static constexpr std::size_t kMaximumCommands = 4096;
    static constexpr std::size_t kMaximumComponentsPerCommand = 256;

    /// Copies new component values and queues a target component signature.
    [[nodiscard]] forge::core::Result<void> queue_set_components(
        Entity entity,
        std::vector<const ComponentDescriptor*> target_descriptors,
        const std::vector<ComponentInput>& added_components);

    /// Queues a reserved entity identity and copies its initial component values.
    [[nodiscard]] forge::core::Result<void> queue_create_entity(
        Entity reserved_entity,
        std::vector<const ComponentDescriptor*> target_descriptors,
        const std::vector<ComponentInput>& initial_components);

    /// Queues entity destruction for the next successful structural commit.
    [[nodiscard]] forge::core::Result<void> queue_destroy_entity(Entity entity);

    /// Discards all pending commands and releases their owned component values.
    void clear() noexcept;

    /// Discards commands at and after a valid checkpoint without disturbing earlier work.
    void truncate(std::size_t checkpoint) noexcept;

    /// Returns the number of pending structural commands.
    [[nodiscard]] std::size_t size() const noexcept;

    /// Returns the immutable pending command sequence for World commit processing.
    [[nodiscard]] const std::vector<StructuralCommand>& commands() const noexcept;

    /// Reports whether any pending command targets the supplied entity handle.
    [[nodiscard]] bool contains_entity(Entity entity) const noexcept;

private:
    /// Owns component payloads and appends one bounded create/set structural command.
    [[nodiscard]] forge::core::Result<void> queue_component_command(
        StructuralCommand::Kind kind,
        Entity entity,
        std::vector<const ComponentDescriptor*> target_descriptors,
        const std::vector<ComponentInput>& component_values);

    std::vector<StructuralCommand> commands_;
};

} // namespace forge::ecs::detail
