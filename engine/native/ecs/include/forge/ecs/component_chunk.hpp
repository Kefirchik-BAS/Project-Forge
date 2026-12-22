#pragma once

#include <forge/core/result.hpp>
#include <forge/ecs/component_registry.hpp>
#include <forge/ecs/entity.hpp>

#include <cstddef>
#include <memory>
#include <vector>

namespace forge::ecs::detail {

/// Stores one bounded dense row range for a single archetype signature.
/// All supplied ComponentDescriptor objects must outlive this chunk.
class ComponentChunk final {
public:
    static constexpr std::size_t kDefaultCapacity = 64;
    static constexpr std::size_t kMaximumCapacity = 256;

    /// Allocates aligned component columns for one immutable archetype signature.
    [[nodiscard]] static forge::core::Result<std::unique_ptr<ComponentChunk>> create(
        std::vector<const ComponentDescriptor*> descriptors,
        std::size_t capacity = kDefaultCapacity);

    /// Releases every live component and its aligned column allocation.
    ~ComponentChunk();

    ComponentChunk(const ComponentChunk&) = delete;
    ComponentChunk& operator=(const ComponentChunk&) = delete;
    ComponentChunk(ComponentChunk&&) = delete;
    ComponentChunk& operator=(ComponentChunk&&) = delete;

    /// Copy-constructs one entity row and all component values without publishing partial state.
    [[nodiscard]] forge::core::Result<std::size_t> append(
        Entity entity,
        const std::vector<const void*>& component_values);

    /// Removes one row by moving the last row into its place using noexcept component operations.
    [[nodiscard]] forge::core::Result<void> erase(std::size_t row);

    /// Returns a component address for a live row, or null when the type or row is absent.
    [[nodiscard]] void* component_data(ComponentTypeId id, std::size_t row) noexcept;

    /// Returns a const component address for a live row, or null when the type or row is absent.
    [[nodiscard]] const void* component_data(ComponentTypeId id, std::size_t row) const noexcept;

    /// Returns the entity handle stored at a live row, or an invalid handle when out of range.
    [[nodiscard]] Entity entity_at(std::size_t row) const noexcept;

    /// Returns the number of currently constructed entity rows.
    [[nodiscard]] std::size_t size() const noexcept;

    /// Returns the fixed row capacity allocated for this chunk.
    [[nodiscard]] std::size_t capacity() const noexcept;

    /// Reports whether no additional entity row can be appended.
    [[nodiscard]] bool is_full() const noexcept;

private:
    struct Column {
        const ComponentDescriptor* descriptor{nullptr};
        void* data{nullptr};
    };

    /// Constructs the row index storage before aligned columns are attached by create().
    explicit ComponentChunk(std::size_t capacity);

    /// Computes the address of one component at a row using its registered size and alignment.
    [[nodiscard]] static void* address(const Column& column, std::size_t row) noexcept;

    std::size_t capacity_{0};
    std::size_t size_{0};
    std::vector<Entity> entities_;
    std::vector<Column> columns_;
};

} // namespace forge::ecs::detail
