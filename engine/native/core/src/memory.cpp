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


ArenaAllocator::ArenaAllocator(
    void* storage,
    std::size_t capacity,
    std::size_t maximum_alignment) noexcept
    : storage_(storage),
      capacity_(capacity),
      maximum_alignment_(maximum_alignment) {}

Result<std::unique_ptr<ArenaAllocator>> ArenaAllocator::create(
    std::size_t capacity,
    std::size_t maximum_alignment) {
    if (capacity == 0 ||
        maximum_alignment < alignof(void*) ||
        (maximum_alignment & (maximum_alignment - 1)) != 0) {
        return Result<std::unique_ptr<ArenaAllocator>>::failure(
            Error{ErrorCode::InvalidArgument, "core.memory",
                  "Arena capacity must be non-zero and maximum alignment must be a valid power of two."});
    }

    void* storage = ::operator new(
        capacity,
        std::align_val_t(maximum_alignment),
        std::nothrow);
    if (storage == nullptr) {
        return Result<std::unique_ptr<ArenaAllocator>>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Arena backing storage allocation failed."});
    }

    auto* arena = new (std::nothrow) ArenaAllocator(storage, capacity, maximum_alignment);
    if (arena == nullptr) {
        ::operator delete(storage, std::align_val_t(maximum_alignment));
        return Result<std::unique_ptr<ArenaAllocator>>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Arena allocator object allocation failed."});
    }

    return Result<std::unique_ptr<ArenaAllocator>>::success(
        std::unique_ptr<ArenaAllocator>(arena));
}

ArenaAllocator::~ArenaAllocator() {
    if (storage_ != nullptr) {
        ::operator delete(storage_, std::align_val_t(maximum_alignment_));
        storage_ = nullptr;
    }
}

Result<void*> ArenaAllocator::allocate(
    std::size_t size,
    std::size_t alignment,
    MemoryTag tag) {
    std::lock_guard<std::mutex> lock(mutex_);

    const auto tag_index = static_cast<std::size_t>(tag);
    const bool valid_alignment =
        alignment >= alignof(void*) &&
        (alignment & (alignment - 1)) == 0 &&
        alignment <= maximum_alignment_;
    if (size == 0 || !valid_alignment || tag_index >= kMemoryTagCount) {
        record_failed_allocation_locked();
        return Result<void*>::failure(
            Error{ErrorCode::InvalidArgument, "core.memory",
                  "Arena allocation requires non-zero size, supported power-of-two alignment and a known memory tag."});
    }

    const auto base = reinterpret_cast<std::uintptr_t>(storage_);
    if (offset_ > capacity_ ||
        offset_ > std::numeric_limits<std::uintptr_t>::max() - base) {
        record_failed_allocation_locked();
        return Result<void*>::failure(
            Error{ErrorCode::InternalError, "core.memory", "Arena cursor is outside its backing storage."});
    }

    const auto current = base + offset_;
    const auto alignment_mask = static_cast<std::uintptr_t>(alignment - 1);
    if (current > std::numeric_limits<std::uintptr_t>::max() - alignment_mask) {
        record_failed_allocation_locked();
        return Result<void*>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Arena alignment calculation overflowed."});
    }

    const auto aligned_address = (current + alignment_mask) & ~alignment_mask;
    if (aligned_address < base) {
        record_failed_allocation_locked();
        return Result<void*>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Arena aligned address overflowed."});
    }

    const auto aligned_offset = static_cast<std::size_t>(aligned_address - base);
    if (aligned_offset > capacity_ || size > capacity_ - aligned_offset) {
        record_failed_allocation_locked();
        return Result<void*>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Arena capacity is exhausted."});
    }

    if (size > std::numeric_limits<std::uint64_t>::max() - stats_.active_bytes ||
        stats_.allocation_count == std::numeric_limits<std::uint64_t>::max() ||
        stats_.by_tag[tag_index].allocation_count == std::numeric_limits<std::uint64_t>::max()) {
        record_failed_allocation_locked();
        return Result<void*>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Arena allocation accounting limit was exceeded."});
    }

    const auto byte_count = static_cast<std::uint64_t>(size);
    auto& tag_stats = stats_.by_tag[tag_index];
    if (byte_count > std::numeric_limits<std::uint64_t>::max() - tag_stats.active_bytes) {
        record_failed_allocation_locked();
        return Result<void*>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Arena tag accounting limit was exceeded."});
    }

    offset_ = aligned_offset + size;
    stats_.active_bytes += byte_count;
    stats_.peak_bytes = std::max(stats_.peak_bytes, stats_.active_bytes);
    ++stats_.allocation_count;
    tag_stats.active_bytes += byte_count;
    tag_stats.peak_bytes = std::max(tag_stats.peak_bytes, tag_stats.active_bytes);
    ++tag_stats.allocation_count;

    return Result<void*>::success(reinterpret_cast<void*>(aligned_address));
}

Result<void> ArenaAllocator::deallocate(void* pointer) {
    if (pointer == nullptr) {
        return Result<void>::failure(
            Error{ErrorCode::InvalidArgument, "core.memory", "Cannot deallocate a null arena pointer."});
    }

    return Result<void>::failure(
        Error{ErrorCode::Unsupported, "core.memory",
              "Individual arena allocations cannot be released; call reset to reclaim the arena."});
}

MemoryStats ArenaAllocator::stats() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return stats_;
}

Result<void> ArenaAllocator::reset() {
    std::lock_guard<std::mutex> lock(mutex_);
    offset_ = 0;
    stats_.active_bytes = 0;
    for (auto& tag_stats : stats_.by_tag) {
        tag_stats.active_bytes = 0;
    }
    return Result<void>::success();
}

std::size_t ArenaAllocator::capacity() const noexcept {
    return capacity_;
}

std::size_t ArenaAllocator::used() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return offset_;
}

void ArenaAllocator::record_failed_allocation_locked() noexcept {
    if (stats_.failed_allocation_count < std::numeric_limits<std::uint64_t>::max()) {
        ++stats_.failed_allocation_count;
    }
}



FrameAllocator::FrameAllocator(std::unique_ptr<ArenaAllocator> arena) noexcept
    : arena_(std::move(arena)) {}

Result<std::unique_ptr<FrameAllocator>> FrameAllocator::create(
    std::size_t capacity,
    std::size_t maximum_alignment) {
    auto arena_result = ArenaAllocator::create(capacity, maximum_alignment);
    if (!arena_result) {
        return Result<std::unique_ptr<FrameAllocator>>::failure(arena_result.error());
    }

    auto arena = std::move(arena_result).value();
    FrameAllocator* allocator = nullptr;
    try {
        allocator = new (std::nothrow) FrameAllocator(std::move(arena));
    } catch (...) {
        return Result<std::unique_ptr<FrameAllocator>>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Frame allocator object construction failed."});
    }

    if (allocator == nullptr) {
        return Result<std::unique_ptr<FrameAllocator>>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Frame allocator object allocation failed."});
    }

    return Result<std::unique_ptr<FrameAllocator>>::success(
        std::unique_ptr<FrameAllocator>(allocator));
}

FrameAllocator::~FrameAllocator() = default;

Result<void> FrameAllocator::begin_frame() {
    std::lock_guard<std::mutex> lock(mutex_);
    if (frame_open_) {
        return Result<void>::failure(
            Error{ErrorCode::InvalidState, "core.memory", "Cannot begin a frame while another frame is open."});
    }
    if (frame_index_ == std::numeric_limits<std::uint64_t>::max()) {
        return Result<void>::failure(
            Error{ErrorCode::ResourceExhausted, "core.memory", "Frame index has reached its maximum value."});
    }

    auto reset_result = arena_->reset();
    if (!reset_result) {
        return reset_result;
    }

    ++frame_index_;
    frame_open_ = true;
    return Result<void>::success();
}

Result<void> FrameAllocator::end_frame() {
    std::lock_guard<std::mutex> lock(mutex_);
    if (!frame_open_) {
        return Result<void>::failure(
            Error{ErrorCode::InvalidState, "core.memory", "Cannot end a frame when no frame is open."});
    }

    frame_open_ = false;
    return Result<void>::success();
}

Result<void*> FrameAllocator::allocate(
    std::size_t size,
    std::size_t alignment,
    MemoryTag tag) {
    std::lock_guard<std::mutex> lock(mutex_);
    if (!frame_open_) {
        return Result<void*>::failure(
            Error{ErrorCode::InvalidState, "core.memory", "Frame allocations require an open frame."});
    }

    return arena_->allocate(size, alignment, tag);
}

Result<void> FrameAllocator::deallocate(void* pointer) {
    if (pointer == nullptr) {
        return Result<void>::failure(
            Error{ErrorCode::InvalidArgument, "core.memory", "Cannot deallocate a null frame pointer."});
    }

    return Result<void>::failure(
        Error{ErrorCode::Unsupported, "core.memory",
              "Individual frame allocations cannot be released; memory is reclaimed by begin_frame."});
}

MemoryStats FrameAllocator::stats() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return arena_->stats();
}

std::uint64_t FrameAllocator::frame_index() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return frame_index_;
}

bool FrameAllocator::is_frame_open() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return frame_open_;
}

std::size_t FrameAllocator::capacity() const noexcept {
    return arena_->capacity();
}

std::size_t FrameAllocator::used() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return arena_->used();
}

PoolAllocator::PoolAllocator(
    void* storage,
    std::size_t capacity_bytes,
    std::size_t block_size,
    std::size_t block_count,
    std::size_t stride,
    std::size_t maximum_alignment,
    std::vector<std::size_t> free_slots,
    std::vector<AllocationInfo> allocations,
    std::vector<std::uint8_t> allocated) noexcept
    : storage_(storage),
      capacity_bytes_(capacity_bytes),
      block_size_(block_size),
      block_count_(block_count),
      stride_(stride),
      maximum_alignment_(maximum_alignment),
      free_slots_(std::move(free_slots)),
      allocations_(std::move(allocations)),
      allocated_(std::move(allocated)) {}

Result<std::unique_ptr<PoolAllocator>> PoolAllocator::create(
    std::size_t block_size,
    std::size_t block_count,
    std::size_t maximum_alignment) {
    if (block_size == 0 ||
        block_count == 0 ||
        maximum_alignment < alignof(void*) ||
        (maximum_alignment & (maximum_alignment - 1)) != 0) {
        return Result<std::unique_ptr<PoolAllocator>>::failure(
            Error{ErrorCode::InvalidArgument, "core.memory",
                  "Pool block size/count must be non-zero and maximum alignment must be a valid power of two."});
    }

    const auto minimum_stride = std::max(block_size, sizeof(std::size_t));
    const auto remainder = minimum_stride % maximum_alignment;
    const auto padding = remainder == 0 ? 0 : maximum_alignment - remainder;
    if (minimum_stride > std::numeric_limits<std::size_t>::max() - padding) {
        return Result<std::unique_ptr<PoolAllocator>>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Pool slot stride calculation overflowed."});
    }

    const auto stride = minimum_stride + padding;
    if (block_count > std::numeric_limits<std::size_t>::max() / stride) {
        return Result<std::unique_ptr<PoolAllocator>>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Pool backing capacity calculation overflowed."});
    }
    const auto capacity_bytes = stride * block_count;

    std::vector<std::size_t> free_slots;
    std::vector<AllocationInfo> allocations;
    std::vector<std::uint8_t> allocated;
    try {
        free_slots.reserve(block_count);
        for (std::size_t index = block_count; index > 0; --index) {
            free_slots.push_back(index - 1);
        }
        allocations.resize(block_count);
        allocated.assign(block_count, 0);
    } catch (...) {
        return Result<std::unique_ptr<PoolAllocator>>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Pool slot metadata allocation failed."});
    }

    void* storage = ::operator new(
        capacity_bytes,
        std::align_val_t(maximum_alignment),
        std::nothrow);
    if (storage == nullptr) {
        return Result<std::unique_ptr<PoolAllocator>>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Pool backing storage allocation failed."});
    }

    PoolAllocator* pool = nullptr;
    try {
        pool = new (std::nothrow) PoolAllocator(
            storage,
            capacity_bytes,
            block_size,
            block_count,
            stride,
            maximum_alignment,
            std::move(free_slots),
            std::move(allocations),
            std::move(allocated));
    } catch (...) {
        ::operator delete(storage, std::align_val_t(maximum_alignment));
        return Result<std::unique_ptr<PoolAllocator>>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Pool allocator object construction failed."});
    }

    if (pool == nullptr) {
        ::operator delete(storage, std::align_val_t(maximum_alignment));
        return Result<std::unique_ptr<PoolAllocator>>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Pool allocator object allocation failed."});
    }

    return Result<std::unique_ptr<PoolAllocator>>::success(std::unique_ptr<PoolAllocator>(pool));
}

PoolAllocator::~PoolAllocator() {
    if (storage_ != nullptr) {
        ::operator delete(storage_, std::align_val_t(maximum_alignment_));
        storage_ = nullptr;
    }
}

Result<void*> PoolAllocator::allocate(
    std::size_t size,
    std::size_t alignment,
    MemoryTag tag) {
    std::lock_guard<std::mutex> lock(mutex_);

    const auto tag_index = static_cast<std::size_t>(tag);
    const bool valid_alignment =
        alignment >= alignof(void*) &&
        (alignment & (alignment - 1)) == 0 &&
        alignment <= maximum_alignment_;
    if (size == 0 || size > block_size_ || !valid_alignment || tag_index >= kMemoryTagCount) {
        record_failed_allocation_locked();
        return Result<void*>::failure(
            Error{ErrorCode::InvalidArgument, "core.memory",
                  "Pool allocation must fit one block and use a supported alignment and memory tag."});
    }

    if (free_slots_.empty()) {
        record_failed_allocation_locked();
        return Result<void*>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Pool has no free blocks."});
    }

    if (size > std::numeric_limits<std::uint64_t>::max() - stats_.active_bytes ||
        stats_.allocation_count == std::numeric_limits<std::uint64_t>::max() ||
        stats_.by_tag[tag_index].allocation_count == std::numeric_limits<std::uint64_t>::max()) {
        record_failed_allocation_locked();
        return Result<void*>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Pool allocation accounting limit was exceeded."});
    }

    const auto byte_count = static_cast<std::uint64_t>(size);
    auto& tag_stats = stats_.by_tag[tag_index];
    if (byte_count > std::numeric_limits<std::uint64_t>::max() - tag_stats.active_bytes) {
        record_failed_allocation_locked();
        return Result<void*>::failure(
            Error{ErrorCode::OutOfMemory, "core.memory", "Pool tag accounting limit was exceeded."});
    }

    const auto slot_index = free_slots_.back();
    free_slots_.pop_back();
    allocated_[slot_index] = 1;
    allocations_[slot_index] = AllocationInfo{size, tag};

    stats_.active_bytes += byte_count;
    stats_.peak_bytes = std::max(stats_.peak_bytes, stats_.active_bytes);
    ++stats_.allocation_count;
    tag_stats.active_bytes += byte_count;
    tag_stats.peak_bytes = std::max(tag_stats.peak_bytes, tag_stats.active_bytes);
    ++tag_stats.allocation_count;

    auto* slot = static_cast<std::byte*>(storage_) + slot_index * stride_;
    return Result<void*>::success(slot);
}

Result<void> PoolAllocator::deallocate(void* pointer) {
    if (pointer == nullptr) {
        return Result<void>::failure(
            Error{ErrorCode::InvalidArgument, "core.memory", "Cannot deallocate a null pool pointer."});
    }

    std::lock_guard<std::mutex> lock(mutex_);
    const auto base = reinterpret_cast<std::uintptr_t>(storage_);
    const auto address = reinterpret_cast<std::uintptr_t>(pointer);
    if (address < base) {
        return Result<void>::failure(
            Error{ErrorCode::NotFound, "core.memory", "Pointer is not owned by this pool."});
    }

    const auto offset = address - base;
    if (offset >= capacity_bytes_ || offset % stride_ != 0) {
        return Result<void>::failure(
            Error{ErrorCode::NotFound, "core.memory", "Pointer is not the start of an allocated pool block."});
    }

    const auto slot_index = static_cast<std::size_t>(offset / stride_);
    if (allocated_[slot_index] == 0) {
        return Result<void>::failure(
            Error{ErrorCode::NotFound, "core.memory", "Pool block is not allocated or was already released."});
    }

    const auto info = allocations_[slot_index];
    free_slots_.push_back(slot_index);
    allocated_[slot_index] = 0;
    allocations_[slot_index] = AllocationInfo{};

    const auto byte_count = static_cast<std::uint64_t>(info.size);
    stats_.active_bytes -= byte_count;
    stats_.by_tag[static_cast<std::size_t>(info.tag)].active_bytes -= byte_count;
    return Result<void>::success();
}

MemoryStats PoolAllocator::stats() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return stats_;
}

std::size_t PoolAllocator::block_size() const noexcept {
    return block_size_;
}

std::size_t PoolAllocator::block_count() const noexcept {
    return block_count_;
}

std::size_t PoolAllocator::available_blocks() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return free_slots_.size();
}

void PoolAllocator::record_failed_allocation_locked() noexcept {
    if (stats_.failed_allocation_count < std::numeric_limits<std::uint64_t>::max()) {
        ++stats_.failed_allocation_count;
    }
}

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
