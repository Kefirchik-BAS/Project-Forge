#include <forge/core/memory.hpp>

#include <algorithm>
#include <limits>
#include <new>
#include <utility>

namespace forge::core {
namespace {

/// Validates the alignment and tag constraints shared by all HeapAllocator requests.
[[nodiscard]] bool is_valid_request(
    std::size_t size,
    std::size_t alignment,
    MemoryTag tag) noexcept {
    const auto tag_index = static_cast<std::size_t>(tag);
    return size != 0 &&
           alignment >= alignof(void*) &&
           (alignment & (alignment - 1)) == 0 &&
           tag_index < kMemoryTagCount;
}

} // namespace

HeapAllocator::~HeapAllocator() {
    // Teardown reclaims any outstanding owned blocks to avoid leaking memory at process shutdown.
    while (true) {
        void* pointer = nullptr;
        std::size_t alignment = 0;
        {
            std::lock_guard<std::mutex> lock(mutex_);
            if (allocations_.empty()) {
                break;
            }
            const auto found = allocations_.begin();
            pointer = found->first;
            alignment = found->second.alignment;
            allocations_.erase(found);
        }
        ::operator delete(pointer, std::align_val_t(alignment));
    }
}

Result<void*> HeapAllocator::allocate(
    std::size_t size,
    std::size_t alignment,
    MemoryTag tag) {
    if (!is_valid_request(size, alignment, tag)) {
        record_failed_allocation();
        return Result<void*>::failure(
            Error{ErrorCode::InvalidArgument, "core.memory",
                  "Allocation requires non-zero size, valid alignment and a known memory tag."});
    }

    void* pointer = ::operator new(size, std::align_val_t(alignment), std::nothrow);
    if (pointer == nullptr) {
        record_failed_allocation();
        return Result<void*>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Aligned heap allocation failed."});
    }

    try {
        std::lock_guard<std::mutex> lock(mutex_);
        if (size > std::numeric_limits<std::uint64_t>::max() - stats_.active_bytes) {
            ::operator delete(pointer, std::align_val_t(alignment));
            ++stats_.failed_allocation_count;
            return Result<void*>::failure(
                Error{ErrorCode::OutOfMemory, "core.memory", "Allocator byte accounting limit was exceeded."});
        }

        const auto [entry, inserted] = allocations_.emplace(pointer, AllocationInfo{size, alignment, tag});
        if (!inserted) {
            ::operator delete(pointer, std::align_val_t(alignment));
            ++stats_.failed_allocation_count;
            return Result<void*>::failure(
                Error{ErrorCode::InternalError, "core.memory", "Allocator returned a pointer already in its registry."});
        }

        stats_.active_bytes += static_cast<std::uint64_t>(size);
        stats_.peak_bytes = std::max(stats_.peak_bytes, stats_.active_bytes);
        ++stats_.allocation_count;

        auto& tag_stats = stats_.by_tag[static_cast<std::size_t>(entry->second.tag)];
        tag_stats.active_bytes += static_cast<std::uint64_t>(size);
        tag_stats.peak_bytes = std::max(tag_stats.peak_bytes, tag_stats.active_bytes);
        ++tag_stats.allocation_count;
    } catch (...) {
        ::operator delete(pointer, std::align_val_t(alignment));
        record_failed_allocation();
        return Result<void*>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Allocation registry update failed."});
    }

    return Result<void*>::success(pointer);
}

Result<void> HeapAllocator::deallocate(void* pointer) {
    if (pointer == nullptr) {
        return Result<void>::failure(
            Error{ErrorCode::InvalidArgument, "core.memory", "Cannot deallocate a null pointer."});
    }

    AllocationInfo info{};
    {
        std::lock_guard<std::mutex> lock(mutex_);
        const auto found = allocations_.find(pointer);
        if (found == allocations_.end()) {
            return Result<void>::failure(
                Error{ErrorCode::NotFound, "core.memory",
                      "Pointer is not owned by this allocator or was already released."});
        }

        info = found->second;
        allocations_.erase(found);
        const auto size = static_cast<std::uint64_t>(info.size);
        stats_.active_bytes -= size;
        stats_.by_tag[static_cast<std::size_t>(info.tag)].active_bytes -= size;
    }

    ::operator delete(pointer, std::align_val_t(info.alignment));
    return Result<void>::success();
}

MemoryStats HeapAllocator::stats() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return stats_;
}

void HeapAllocator::record_failed_allocation() {
    std::lock_guard<std::mutex> lock(mutex_);
    ++stats_.failed_allocation_count;
}

} // namespace forge::core
