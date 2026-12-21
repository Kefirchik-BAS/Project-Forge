#include "forge/core/memory_tracker.hpp"

#include <bit>
#include <new>
#include <utility>
#include <vector>

namespace forge::core
{
/// @brief Releases any allocations still owned by this tracker.
MemoryTracker::~MemoryTracker()
{
    std::vector<std::pair<void*, std::size_t>> remaining;
    {
        std::scoped_lock lock{mutex_};
        remaining.reserve(allocations_.size());
        for (const auto& [pointer, info] : allocations_)
        {
            remaining.emplace_back(pointer, info.alignment);
        }
        allocations_.clear();
        active_bytes_ = 0;
    }

    for (const auto& [pointer, alignment] : remaining)
    {
        ::operator delete(pointer, std::align_val_t{alignment});
    }
}

/// @brief Allocates aligned memory and records its size, alignment and subsystem tag.
void* MemoryTracker::Allocate(
    const std::size_t size,
    std::size_t alignment,
    const std::string_view tag)
{
    if (alignment < alignof(std::max_align_t))
    {
        alignment = alignof(std::max_align_t);
    }
    if (!std::has_single_bit(alignment))
    {
        return nullptr;
    }

    void* pointer = nullptr;
    try
    {
        pointer = ::operator new(size == 0 ? 1 : size, std::align_val_t{alignment});
    }
    catch (const std::bad_alloc&)
    {
        return nullptr;
    }

    try
    {
        std::scoped_lock lock{mutex_};
        allocations_.emplace(pointer, AllocationInfo{size, alignment, std::string{tag.substr(0, 64)}});
        active_bytes_ += size;
        if (active_bytes_ > high_water_bytes_)
        {
            high_water_bytes_ = active_bytes_;
        }
    }
    catch (...)
    {
        ::operator delete(pointer, std::align_val_t{alignment});
        return nullptr;
    }

    return pointer;
}

/// @brief Releases a pointer previously allocated by this tracker.
bool MemoryTracker::Deallocate(void* pointer)
{
    if (pointer == nullptr)
    {
        return true;
    }

    std::size_t alignment = 0;
    {
        std::scoped_lock lock{mutex_};
        const auto iterator = allocations_.find(pointer);
        if (iterator == allocations_.end())
        {
            return false;
        }

        alignment = iterator->second.alignment;
        active_bytes_ -= iterator->second.size;
        allocations_.erase(iterator);
    }

    ::operator delete(pointer, std::align_val_t{alignment});
    return true;
}

/// @brief Returns a consistent allocation counter snapshot.
MemorySnapshot MemoryTracker::GetSnapshot() const
{
    std::scoped_lock lock{mutex_};
    return MemorySnapshot{allocations_.size(), active_bytes_, high_water_bytes_};
}
}
