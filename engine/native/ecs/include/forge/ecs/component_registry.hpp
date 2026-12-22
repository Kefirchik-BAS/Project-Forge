#pragma once

#include <forge/core/result.hpp>
#include <forge/ecs/entity.hpp>

#include <cstddef>
#include <cstdint>
#include <typeindex>
#include <new>
#include <utility>
#include <type_traits>
#include <unordered_map>
#include <vector>

namespace forge::ecs {

/// Describes the stable identity, native layout and lifetime operations of one component type.
struct ComponentDescriptor {
    using CopyConstruct = void (*)(void* destination, const void* source);
    using MoveConstruct = void (*)(void* destination, void* source) noexcept;
    using Destroy = void (*)(void* value) noexcept;
    using Serialize = forge::core::Result<std::vector<std::byte>> (*)(const void* value);
    /// On success, deserialize must construct one component at destination; on failure it must leave it unconstructed.
    using Deserialize = forge::core::Result<void> (*)(
        void* destination, const std::byte* bytes, std::size_t size);

    ComponentTypeId id;
    std::uint32_t schema_version{0};
    std::size_t size{0};
    std::size_t alignment{0};
    std::type_index cpp_type{typeid(void)};
    CopyConstruct copy_construct{nullptr};
    MoveConstruct move_construct{nullptr};
    Destroy destroy{nullptr};
    Serialize serialize{nullptr};
    Deserialize deserialize{nullptr};
};

/// Owns stable component IDs and schema metadata before a World begins storing component values.
class ComponentRegistry {
public:
    ComponentRegistry() = default;
    ComponentRegistry(const ComponentRegistry&) = delete;
    ComponentRegistry& operator=(const ComponentRegistry&) = delete;

    /// Registers one C++ component type under an explicit stable ID and schema version.
    template <typename TComponent>
    [[nodiscard]] forge::core::Result<const ComponentDescriptor*> register_component(
        const ComponentTypeId id,
        const std::uint32_t schema_version,
        const typename ComponentDescriptor::Serialize serialize = nullptr,
        const typename ComponentDescriptor::Deserialize deserialize = nullptr) {
        static_assert(std::is_object_v<TComponent>, "ECS components must be object types.");
        static_assert(!std::is_const_v<TComponent> && !std::is_volatile_v<TComponent>,
                      "ECS component types cannot be cv-qualified.");
        static_assert(std::is_copy_constructible_v<TComponent>,
                      "ECS structural migration requires copy-constructible components.");
        static_assert(std::is_nothrow_move_constructible_v<TComponent>,
                      "ECS structural migration requires noexcept move construction.");
        static_assert(std::is_nothrow_destructible_v<TComponent>,
                      "ECS components must have noexcept destructors.");
        return register_descriptor(ComponentDescriptor{
            id,
            schema_version,
            sizeof(TComponent),
            alignof(TComponent),
            std::type_index(typeid(TComponent)),
            [](void* destination, const void* source) {
                ::new (destination) TComponent(*static_cast<const TComponent*>(source));
            },
            [](void* destination, void* source) noexcept {
                ::new (destination) TComponent(std::move(*static_cast<TComponent*>(source)));
            },
            [](void* value) noexcept {
                static_cast<TComponent*>(value)->~TComponent();
            },
            serialize,
            deserialize});
    }

    /// Finds a component descriptor by its stable serialized type ID.
    [[nodiscard]] forge::core::Result<const ComponentDescriptor*> find(ComponentTypeId id) const;

    /// Finds a component descriptor by its registered C++ type.
    template <typename TComponent>
    [[nodiscard]] forge::core::Result<const ComponentDescriptor*> find() const {
        const auto type = types_.find(std::type_index(typeid(TComponent)));
        if (type == types_.end()) {
            return forge::core::Result<const ComponentDescriptor*>::failure(
                {forge::core::ErrorCode::NotFound, "ecs.component_registry",
                 "The requested C++ component type is not registered."});
        }
        return find(type->second);
    }

    /// Returns the number of registered component types.
    [[nodiscard]] std::size_t size() const noexcept;

private:
    /// Validates and inserts one type-erased descriptor without permitting ID or C++ type collisions.
    [[nodiscard]] forge::core::Result<const ComponentDescriptor*> register_descriptor(
        ComponentDescriptor descriptor);

    std::unordered_map<std::uint64_t, ComponentDescriptor> descriptors_;
    std::unordered_map<std::type_index, ComponentTypeId> types_;
};

} // namespace forge::ecs
