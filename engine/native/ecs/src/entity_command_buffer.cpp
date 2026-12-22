#include <forge/ecs/entity_command_buffer.hpp>

#include <algorithm>
#include <new>
#include <utility>

namespace forge::ecs::detail {
namespace {

/// Creates a stable typed error for deferred structural command operations.
[[nodiscard]] forge::core::Error command_error(
    const forge::core::ErrorCode code, const char* message) {
    return forge::core::Error{code, "ecs.command_buffer", message};
}

} // namespace

/// Destroys the owned component object and releases its aligned allocation.
void OwnedComponent::reset() noexcept {
    if (data_ != nullptr) {
        descriptor_->destroy(data_);
        ::operator delete(data_, std::align_val_t{descriptor_->alignment});
    }
    descriptor_ = nullptr;
    data_ = nullptr;
}

/// Destroys the owned component object and releases its aligned allocation.
OwnedComponent::~OwnedComponent() {
    reset();
}

/// Transfers ownership of one copied component payload without throwing.
OwnedComponent::OwnedComponent(OwnedComponent&& other) noexcept
    : descriptor_(std::exchange(other.descriptor_, nullptr)),
      data_(std::exchange(other.data_, nullptr)) {}

/// Releases the current payload and transfers ownership from another command value.
OwnedComponent& OwnedComponent::operator=(OwnedComponent&& other) noexcept {
    if (this != &other) {
        reset();
        descriptor_ = std::exchange(other.descriptor_, nullptr);
        data_ = std::exchange(other.data_, nullptr);
    }
    return *this;
}

/// Copies one component value into correctly aligned command-owned memory.
forge::core::Result<OwnedComponent> OwnedComponent::copy(
    const ComponentDescriptor& descriptor, const void* source) {
    if (source == nullptr || descriptor.size == 0 || descriptor.alignment == 0 ||
        (descriptor.alignment & (descriptor.alignment - 1U)) != 0 ||
        descriptor.copy_construct == nullptr || descriptor.destroy == nullptr) {
        return forge::core::Result<OwnedComponent>::failure(
            command_error(forge::core::ErrorCode::InvalidArgument,
                          "A queued component requires a valid descriptor and source value."));
    }

    void* allocation = nullptr;
    try {
        allocation = ::operator new(descriptor.size, std::align_val_t{descriptor.alignment});
        descriptor.copy_construct(allocation, source);
    } catch (const std::bad_alloc&) {
        if (allocation != nullptr) {
            ::operator delete(allocation, std::align_val_t{descriptor.alignment});
        }
        return forge::core::Result<OwnedComponent>::failure(
            command_error(forge::core::ErrorCode::OutOfMemory,
                          "Copying a queued component exhausted memory."));
    } catch (...) {
        if (allocation != nullptr) {
            ::operator delete(allocation, std::align_val_t{descriptor.alignment});
        }
        return forge::core::Result<OwnedComponent>::failure(
            command_error(forge::core::ErrorCode::InternalError,
                          "A component copy constructor failed while queuing a command."));
    }

    OwnedComponent owned;
    owned.descriptor_ = &descriptor;
    owned.data_ = allocation;
    return forge::core::Result<OwnedComponent>::success(std::move(owned));
}

/// Deserializes one payload into correctly aligned owned component memory.
forge::core::Result<OwnedComponent> OwnedComponent::deserialize(
    const ComponentDescriptor& descriptor, const std::vector<std::byte>& payload) {
    if (descriptor.size == 0 || descriptor.alignment == 0 ||
        (descriptor.alignment & (descriptor.alignment - 1U)) != 0 ||
        descriptor.destroy == nullptr || descriptor.deserialize == nullptr ||
        descriptor.serialize == nullptr) {
        return forge::core::Result<OwnedComponent>::failure(
            command_error(forge::core::ErrorCode::Unsupported,
                          "The component type does not provide a complete serialization contract."));
    }

    void* allocation = nullptr;
    try {
        allocation = ::operator new(descriptor.size, std::align_val_t{descriptor.alignment});
        const auto restored = descriptor.deserialize(
            allocation, payload.data(), payload.size());
        if (!restored) {
            ::operator delete(allocation, std::align_val_t{descriptor.alignment});
            return forge::core::Result<OwnedComponent>::failure(restored.error());
        }
    } catch (const std::bad_alloc&) {
        if (allocation != nullptr) {
            ::operator delete(allocation, std::align_val_t{descriptor.alignment});
        }
        return forge::core::Result<OwnedComponent>::failure(
            command_error(forge::core::ErrorCode::OutOfMemory,
                          "Deserializing a component exhausted memory."));
    } catch (...) {
        if (allocation != nullptr) {
            ::operator delete(allocation, std::align_val_t{descriptor.alignment});
        }
        return forge::core::Result<OwnedComponent>::failure(
            command_error(forge::core::ErrorCode::InternalError,
                          "A component deserializer raised an unexpected exception."));
    }

    OwnedComponent owned;
    owned.descriptor_ = &descriptor;
    owned.data_ = allocation;
    return forge::core::Result<OwnedComponent>::success(std::move(owned));
}

/// Returns the stable component type ID for this owned payload.
ComponentTypeId OwnedComponent::id() const noexcept {
    return descriptor_ != nullptr ? descriptor_->id : ComponentTypeId{};
}

/// Returns the command-owned component value address.
const void* OwnedComponent::data() const noexcept {
    return data_;
}

/// Copies new component values and queues a target component signature.
forge::core::Result<void> EntityCommandBuffer::queue_set_components(
    const Entity entity,
    std::vector<const ComponentDescriptor*> target_descriptors,
    const std::vector<ComponentInput>& added_components) {
    return queue_component_command(
        StructuralCommand::Kind::SetComponents, entity,
        std::move(target_descriptors), added_components);
}

/// Queues a reserved entity identity and copies its initial component values.
forge::core::Result<void> EntityCommandBuffer::queue_create_entity(
    const Entity reserved_entity,
    std::vector<const ComponentDescriptor*> target_descriptors,
    const std::vector<ComponentInput>& initial_components) {
    return queue_component_command(
        StructuralCommand::Kind::CreateEntity, reserved_entity,
        std::move(target_descriptors), initial_components);
}

/// Owns component payloads and appends one bounded create/set structural command.
forge::core::Result<void> EntityCommandBuffer::queue_component_command(
    const StructuralCommand::Kind kind,
    const Entity entity,
    std::vector<const ComponentDescriptor*> target_descriptors,
    const std::vector<ComponentInput>& component_values) {
    if (!entity.is_valid() ||
        (kind != StructuralCommand::Kind::CreateEntity &&
         kind != StructuralCommand::Kind::SetComponents)) {
        return forge::core::Result<void>::failure(
            command_error(forge::core::ErrorCode::InvalidArgument,
                          "A create/set command requires a valid entity and supported command kind."));
    }
    if (kind == StructuralCommand::Kind::CreateEntity &&
        component_values.size() != target_descriptors.size()) {
        return forge::core::Result<void>::failure(
            command_error(forge::core::ErrorCode::InvalidArgument,
                          "Deferred entity creation requires one initial value for every target component type."));
    }
    if (target_descriptors.size() > kMaximumComponentsPerCommand ||
        component_values.size() > kMaximumComponentsPerCommand) {
        return forge::core::Result<void>::failure(
            command_error(forge::core::ErrorCode::ResourceExhausted,
                          "A structural command exceeds the component type limit."));
    }
    if (commands_.size() >= kMaximumCommands) {
        return forge::core::Result<void>::failure(
            command_error(forge::core::ErrorCode::ResourceExhausted,
                          "The structural command buffer reached its configured limit."));
    }
    for (std::size_t index = 0; index < target_descriptors.size(); ++index) {
        const ComponentDescriptor* descriptor = target_descriptors[index];
        if (descriptor == nullptr || !descriptor->id.is_valid()) {
            return forge::core::Result<void>::failure(
                command_error(forge::core::ErrorCode::InvalidArgument,
                              "Target component descriptors must be valid."));
        }
        for (std::size_t other = index + 1; other < target_descriptors.size(); ++other) {
            if (target_descriptors[other] != nullptr &&
                descriptor->id == target_descriptors[other]->id) {
                return forge::core::Result<void>::failure(
                    command_error(forge::core::ErrorCode::AlreadyExists,
                                  "A queued target signature cannot repeat component IDs."));
            }
        }
    }

    StructuralCommand command;
    command.kind = kind;
    command.entity = entity;
    try {
        command.target_descriptors = std::move(target_descriptors);
        command.added_components.reserve(component_values.size());
        for (std::size_t index = 0; index < component_values.size(); ++index) {
            const ComponentInput& input = component_values[index];
            if (!input.id.is_valid() || input.value == nullptr) {
                return forge::core::Result<void>::failure(
                    command_error(forge::core::ErrorCode::InvalidArgument,
                                  "Queued component inputs require valid IDs and non-null values."));
            }
            for (std::size_t other = index + 1; other < component_values.size(); ++other) {
                if (input.id == component_values[other].id) {
                    return forge::core::Result<void>::failure(
                        command_error(forge::core::ErrorCode::AlreadyExists,
                                      "Queued component inputs cannot repeat component IDs."));
                }
            }
            const auto descriptor = std::find_if(
                command.target_descriptors.begin(), command.target_descriptors.end(),
                [&input](const ComponentDescriptor* item) {
                    return item != nullptr && item->id == input.id;
                });
            if (descriptor == command.target_descriptors.end()) {
                return forge::core::Result<void>::failure(
                    command_error(forge::core::ErrorCode::InvalidArgument,
                                  "A queued component value is absent from the target signature."));
            }
            auto copied = OwnedComponent::copy(**descriptor, input.value);
            if (!copied) {
                return forge::core::Result<void>::failure(copied.error());
            }
            command.added_components.push_back(std::move(copied).value());
        }
        commands_.push_back(std::move(command));
    } catch (const std::bad_alloc&) {
        return forge::core::Result<void>::failure(
            command_error(forge::core::ErrorCode::OutOfMemory,
                          "Queuing a structural component command exhausted memory."));
    }
    return forge::core::Result<void>::success();
}

/// Queues entity destruction for the next successful structural commit.
forge::core::Result<void> EntityCommandBuffer::queue_destroy_entity(const Entity entity) {
    if (!entity.is_valid()) {
        return forge::core::Result<void>::failure(
            command_error(forge::core::ErrorCode::InvalidArgument,
                          "A destroy command requires a valid entity handle."));
    }
    if (commands_.size() >= kMaximumCommands) {
        return forge::core::Result<void>::failure(
            command_error(forge::core::ErrorCode::ResourceExhausted,
                          "The structural command buffer reached its configured limit."));
    }
    try {
        StructuralCommand command;
        command.kind = StructuralCommand::Kind::DestroyEntity;
        command.entity = entity;
        commands_.push_back(std::move(command));
    } catch (const std::bad_alloc&) {
        return forge::core::Result<void>::failure(
            command_error(forge::core::ErrorCode::OutOfMemory,
                          "Queuing a destroy command exhausted memory."));
    }
    return forge::core::Result<void>::success();
}

/// Discards all pending commands and releases their owned component values.
void EntityCommandBuffer::clear() noexcept {
    commands_.clear();
}

/// Discards commands at and after a valid checkpoint without disturbing earlier work.
void EntityCommandBuffer::truncate(const std::size_t checkpoint) noexcept {
    if (checkpoint < commands_.size()) commands_.resize(checkpoint);
}

/// Returns the number of pending structural commands.
std::size_t EntityCommandBuffer::size() const noexcept {
    return commands_.size();
}

/// Returns the immutable pending command sequence for World commit processing.
const std::vector<StructuralCommand>& EntityCommandBuffer::commands() const noexcept {
    return commands_;
}

/// Reports whether any pending command targets the supplied entity handle.
bool EntityCommandBuffer::contains_entity(const Entity entity) const noexcept {
    return std::any_of(commands_.begin(), commands_.end(),
                       [entity](const StructuralCommand& command) {
                           return command.entity == entity;
                       });
}

} // namespace forge::ecs::detail
