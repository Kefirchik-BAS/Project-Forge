#include <forge/ecs/component_registry.hpp>

#include <new>
#include <utility>

namespace forge::ecs {

/// Validates and inserts one type-erased descriptor without permitting ID or C++ type collisions.
forge::core::Result<const ComponentDescriptor*> ComponentRegistry::register_descriptor(
    ComponentDescriptor descriptor) {
    if (!descriptor.id.is_valid() || descriptor.schema_version == 0 ||
        descriptor.size == 0 || descriptor.alignment == 0 ||
        ((descriptor.serialize == nullptr) != (descriptor.deserialize == nullptr))) {
        return forge::core::Result<const ComponentDescriptor*>::failure(
            {forge::core::ErrorCode::InvalidArgument, "ecs.component_registry",
             "Component ID, schema version, size and alignment must be non-zero; serialization callbacks must be supplied as a pair."});
    }
    if (descriptors_.contains(descriptor.id.value) || types_.contains(descriptor.cpp_type)) {
        return forge::core::Result<const ComponentDescriptor*>::failure(
            {forge::core::ErrorCode::AlreadyExists, "ecs.component_registry",
             "The stable component ID or C++ component type is already registered."});
    }

    try {
        const auto [descriptor_it, descriptor_inserted] =
            descriptors_.emplace(descriptor.id.value, std::move(descriptor));
        if (!descriptor_inserted) {
            return forge::core::Result<const ComponentDescriptor*>::failure(
                {forge::core::ErrorCode::AlreadyExists, "ecs.component_registry",
                 "The stable component ID is already registered."});
        }

        try {
            const auto [type_it, type_inserted] =
                types_.emplace(descriptor_it->second.cpp_type, descriptor_it->second.id);
            (void)type_it;
            if (!type_inserted) {
                descriptors_.erase(descriptor_it);
                return forge::core::Result<const ComponentDescriptor*>::failure(
                    {forge::core::ErrorCode::AlreadyExists, "ecs.component_registry",
                     "The C++ component type is already registered."});
            }
        } catch (...) {
            descriptors_.erase(descriptor_it);
            throw;
        }

        return forge::core::Result<const ComponentDescriptor*>::success(&descriptor_it->second);
    } catch (const std::bad_alloc&) {
        return forge::core::Result<const ComponentDescriptor*>::failure(
            {forge::core::ErrorCode::OutOfMemory, "ecs.component_registry",
             "Component registration exhausted memory."});
    }
}

/// Finds a component descriptor by its stable serialized type ID.
forge::core::Result<const ComponentDescriptor*> ComponentRegistry::find(
    const ComponentTypeId id) const {
    if (!id.is_valid()) {
        return forge::core::Result<const ComponentDescriptor*>::failure(
            {forge::core::ErrorCode::InvalidArgument, "ecs.component_registry",
             "A component lookup requires a non-zero stable type ID."});
    }
    const auto descriptor = descriptors_.find(id.value);
    if (descriptor == descriptors_.end()) {
        return forge::core::Result<const ComponentDescriptor*>::failure(
            {forge::core::ErrorCode::NotFound, "ecs.component_registry",
             "The stable component type ID is not registered."});
    }
    return forge::core::Result<const ComponentDescriptor*>::success(&descriptor->second);
}

/// Returns the number of registered component types.
std::size_t ComponentRegistry::size() const noexcept {
    return descriptors_.size();
}

} // namespace forge::ecs
