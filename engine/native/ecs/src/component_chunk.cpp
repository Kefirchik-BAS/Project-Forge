#include <forge/ecs/component_chunk.hpp>

#include <algorithm>
#include <limits>
#include <new>
#include <utility>

namespace forge::ecs::detail {
namespace {

/// Creates a stable typed error for component chunk allocation and row operations.
[[nodiscard]] forge::core::Error chunk_error(
    const forge::core::ErrorCode code,
    const char* message) {
    return forge::core::Error{code, "ecs.component_chunk", message};
}

} // namespace

/// Constructs the row index storage before aligned columns are attached by create().
ComponentChunk::ComponentChunk(const std::size_t capacity)
    : capacity_(capacity) {
    entities_.reserve(capacity_);
}

/// Allocates aligned component columns for one immutable archetype signature.
forge::core::Result<std::unique_ptr<ComponentChunk>> ComponentChunk::create(
    std::vector<const ComponentDescriptor*> descriptors,
    const std::size_t capacity) {
    if (capacity == 0 || capacity > kMaximumCapacity) {
        return forge::core::Result<std::unique_ptr<ComponentChunk>>::failure(
            chunk_error(forge::core::ErrorCode::InvalidArgument,
                        "Component chunk capacity must be between one and the configured maximum."));
    }

    try {
        auto chunk = std::unique_ptr<ComponentChunk>(new ComponentChunk(capacity));
        chunk->columns_.reserve(descriptors.size());
        for (const ComponentDescriptor* descriptor : descriptors) {
            if (descriptor == nullptr || descriptor->size == 0 ||
                descriptor->alignment == 0 ||
                (descriptor->alignment & (descriptor->alignment - 1U)) != 0 ||
                descriptor->copy_construct == nullptr || descriptor->move_construct == nullptr ||
                descriptor->destroy == nullptr) {
                return forge::core::Result<std::unique_ptr<ComponentChunk>>::failure(
                    chunk_error(forge::core::ErrorCode::InvalidArgument,
                                "A component chunk requires complete registered component operations."));
            }
            if (std::any_of(chunk->columns_.begin(), chunk->columns_.end(),
                            [descriptor](const Column& column) {
                                return column.descriptor->id == descriptor->id;
                            })) {
                return forge::core::Result<std::unique_ptr<ComponentChunk>>::failure(
                    chunk_error(forge::core::ErrorCode::AlreadyExists,
                                "A component chunk signature cannot contain duplicate component IDs."));
            }
            if (descriptor->size > std::numeric_limits<std::size_t>::max() / capacity) {
                return forge::core::Result<std::unique_ptr<ComponentChunk>>::failure(
                    chunk_error(forge::core::ErrorCode::ResourceExhausted,
                                "Component column allocation size overflows the address space."));
            }

            const std::size_t bytes = descriptor->size * capacity;
            void* allocation = ::operator new(bytes, std::align_val_t{descriptor->alignment});
            chunk->columns_.push_back(Column{descriptor, allocation});
        }
        return forge::core::Result<std::unique_ptr<ComponentChunk>>::success(std::move(chunk));
    } catch (const std::bad_alloc&) {
        return forge::core::Result<std::unique_ptr<ComponentChunk>>::failure(
            chunk_error(forge::core::ErrorCode::OutOfMemory,
                        "Component chunk allocation exhausted memory."));
    } catch (...) {
        return forge::core::Result<std::unique_ptr<ComponentChunk>>::failure(
            chunk_error(forge::core::ErrorCode::InternalError,
                        "Unexpected failure while creating component chunk storage."));
    }
}

/// Releases every live component and its aligned column allocation.
ComponentChunk::~ComponentChunk() {
    for (Column& column : columns_) {
        if (column.data == nullptr) {
            continue;
        }
        for (std::size_t row = 0; row < size_; ++row) {
            column.descriptor->destroy(address(column, row));
        }
        ::operator delete(column.data, std::align_val_t{column.descriptor->alignment});
        column.data = nullptr;
    }
}

/// Copy-constructs one entity row and all component values without publishing partial state.
forge::core::Result<std::size_t> ComponentChunk::append(
    const Entity entity,
    const std::vector<const void*>& component_values) {
    if (!entity.is_valid()) {
        return forge::core::Result<std::size_t>::failure(
            chunk_error(forge::core::ErrorCode::InvalidArgument,
                        "A component chunk cannot store an invalid entity handle."));
    }
    for (std::size_t row = 0; row < size_; ++row) {
        if (entities_[row] == entity) {
            return forge::core::Result<std::size_t>::failure(
                chunk_error(forge::core::ErrorCode::AlreadyExists,
                            "An entity can occupy only one row in a component chunk."));
        }
    }
    if (is_full()) {
        return forge::core::Result<std::size_t>::failure(
            chunk_error(forge::core::ErrorCode::ResourceExhausted,
                        "The component chunk has no free entity rows."));
    }
    if (component_values.size() != columns_.size()) {
        return forge::core::Result<std::size_t>::failure(
            chunk_error(forge::core::ErrorCode::InvalidArgument,
                        "The component value count does not match the archetype signature."));
    }
    for (const void* value : component_values) {
        if (value == nullptr) {
            return forge::core::Result<std::size_t>::failure(
                chunk_error(forge::core::ErrorCode::InvalidArgument,
                            "Component source values cannot be null."));
        }
    }

    std::size_t constructed = 0;
    try {
        for (; constructed < columns_.size(); ++constructed) {
            Column& column = columns_[constructed];
            column.descriptor->copy_construct(address(column, size_), component_values[constructed]);
        }
    } catch (const std::bad_alloc&) {
        while (constructed > 0) {
            --constructed;
            columns_[constructed].descriptor->destroy(address(columns_[constructed], size_));
        }
        return forge::core::Result<std::size_t>::failure(
            chunk_error(forge::core::ErrorCode::OutOfMemory,
                        "Copying component values into the chunk exhausted memory."));
    } catch (...) {
        while (constructed > 0) {
            --constructed;
            columns_[constructed].descriptor->destroy(address(columns_[constructed], size_));
        }
        return forge::core::Result<std::size_t>::failure(
            chunk_error(forge::core::ErrorCode::InternalError,
                        "A component copy constructor failed while appending a chunk row."));
    }

    const std::size_t inserted_row = size_;
    entities_.push_back(entity);
    ++size_;
    return forge::core::Result<std::size_t>::success(inserted_row);
}

/// Removes one row by moving the last row into its place using noexcept component operations.
forge::core::Result<void> ComponentChunk::erase(const std::size_t row) {
    if (row >= size_) {
        return forge::core::Result<void>::failure(
            chunk_error(forge::core::ErrorCode::NotFound,
                        "The requested component chunk row is not live."));
    }

    const std::size_t last = size_ - 1U;
    if (row != last) {
        for (Column& column : columns_) {
            void* destination = address(column, row);
            void* source = address(column, last);
            column.descriptor->destroy(destination);
            column.descriptor->move_construct(destination, source);
            column.descriptor->destroy(source);
        }
        entities_[row] = entities_[last];
    } else {
        for (Column& column : columns_) {
            column.descriptor->destroy(address(column, last));
        }
    }
    entities_.pop_back();
    --size_;
    return forge::core::Result<void>::success();
}

/// Returns a component address for a live row, or null when the type or row is absent.
void* ComponentChunk::component_data(const ComponentTypeId id, const std::size_t row) noexcept {
    if (row >= size_) {
        return nullptr;
    }
    for (Column& column : columns_) {
        if (column.descriptor->id == id) {
            return address(column, row);
        }
    }
    return nullptr;
}

/// Returns a const component address for a live row, or null when the type or row is absent.
const void* ComponentChunk::component_data(
    const ComponentTypeId id,
    const std::size_t row) const noexcept {
    if (row >= size_) {
        return nullptr;
    }
    for (const Column& column : columns_) {
        if (column.descriptor->id == id) {
            return address(column, row);
        }
    }
    return nullptr;
}

/// Returns the entity handle stored at a live row, or an invalid handle when out of range.
Entity ComponentChunk::entity_at(const std::size_t row) const noexcept {
    return row < size_ ? entities_[row] : Entity{};
}

/// Returns the number of currently constructed entity rows.
std::size_t ComponentChunk::size() const noexcept {
    return size_;
}

/// Returns the fixed row capacity allocated for this chunk.
std::size_t ComponentChunk::capacity() const noexcept {
    return capacity_;
}

/// Reports whether no additional entity row can be appended.
bool ComponentChunk::is_full() const noexcept {
    return size_ >= capacity_;
}

/// Computes the address of one component at a row using its registered size and alignment.
void* ComponentChunk::address(const Column& column, const std::size_t row) noexcept {
    auto* bytes = static_cast<std::byte*>(column.data);
    return bytes + (column.descriptor->size * row);
}

} // namespace forge::ecs::detail
