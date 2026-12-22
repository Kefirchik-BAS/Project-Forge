#pragma once

#include <forge/core/result.hpp>

#include <array>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <mutex>
#include <unordered_map>
#include <vector>

namespace forge::core {

/// Classifies allocations for per-subsystem accounting and diagnostics.
enum class MemoryTag : std::uint8_t {
    Core,
    ECS,
    Renderer,
    Physics,
    Audio,
    Resources,
    Editor,
    AI,
    Plugins,
    Temporary,
    Count
};

inline constexpr std::size_t kMemoryTagCount = static_cast<std::size_t>(MemoryTag::Count);

/// Reports current and peak memory use for one allocation tag.
struct MemoryTagStats {
    std::uint64_t active_bytes{0};
    std::uint64_t peak_bytes{0};
    std::uint64_t allocation_count{0};
};

/// Reports aggregate allocator usage and the counters for each subsystem tag.
struct MemoryStats {
    std::uint64_t active_bytes{0};
    std::uint64_t peak_bytes{0};
    std::uint64_t allocation_count{0};
    std::uint64_t failed_allocation_count{0};
    std::array<MemoryTagStats, kMemoryTagCount> by_tag{};
};

/// Defines the minimal allocation/deallocation contract used by native engine modules.
class IAllocator {
public:
    /// Destroys the allocator interface without imposing ownership on its implementation.
    virtual ~IAllocator() = default;

    /// Allocates a non-zero byte range with a validated power-of-two alignment and subsystem tag.
    [[nodiscard]] virtual Result<void*> allocate(
        std::size_t size,
        std::size_t alignment,
        MemoryTag tag) = 0;

    /// Releases a pointer previously returned by this allocator or reports an ownership error.
    [[nodiscard]] virtual Result<void> deallocate(void* pointer) = 0;

    /// Returns a thread-safe snapshot of allocator usage counters.
    [[nodiscard]] virtual MemoryStats stats() const = 0;
};

/// Provides a fixed-capacity, thread-safe bump arena for scoped and frame-lifetime allocations.
class ArenaAllocator final : public IAllocator {
public:
    /// Creates an aligned arena buffer and returns a typed error if its capacity or alignment is invalid.
    [[nodiscard]] static Result<std::unique_ptr<ArenaAllocator>> create(
        std::size_t capacity,
        std::size_t maximum_alignment = 4096);

    /// Releases the arena's backing storage; all outstanding pointers become invalid.
    ~ArenaAllocator() override;

    /// Prevents copying arena storage and its allocation cursor.
    ArenaAllocator(const ArenaAllocator&) = delete;

    /// Prevents copy assignment of arena storage and its allocation cursor.
    ArenaAllocator& operator=(const ArenaAllocator&) = delete;

    /// Allocates aligned storage from the arena without supporting individual block release.
    [[nodiscard]] Result<void*> allocate(
        std::size_t size,
        std::size_t alignment,
        MemoryTag tag) override;

    /// Rejects individual deallocation because arena memory is reclaimed as one scope.
    [[nodiscard]] Result<void> deallocate(void* pointer) override;

    /// Returns a thread-safe snapshot of aggregate and per-tag arena usage.
    [[nodiscard]] MemoryStats stats() const override;

    /// Resets the allocation cursor and invalidates every pointer returned by this arena.
    [[nodiscard]] Result<void> reset();

    /// Returns the immutable capacity of the arena backing buffer.
    [[nodiscard]] std::size_t capacity() const noexcept;

    /// Returns the current cursor offset, including alignment padding.
    [[nodiscard]] std::size_t used() const;

private:
    /// Binds an already allocated backing buffer to the arena allocator.
    ArenaAllocator(void* storage, std::size_t capacity, std::size_t maximum_alignment) noexcept;

    /// Increments the failed allocation counter while the arena mutex is held.
    void record_failed_allocation_locked() noexcept;

    void* storage_{nullptr};
    std::size_t capacity_{0};
    std::size_t maximum_alignment_{0};
    mutable std::mutex mutex_;
    std::size_t offset_{0};
    MemoryStats stats_{};
};



/// Provides frame-scoped temporary allocations that are reclaimed at the next frame boundary.
class FrameAllocator final : public IAllocator {
public:
    /// Creates a frame allocator backed by one fixed-capacity arena.
    [[nodiscard]] static Result<std::unique_ptr<FrameAllocator>> create(
        std::size_t capacity,
        std::size_t maximum_alignment = 4096);

    /// Releases the backing arena and invalidates every outstanding frame pointer.
    ~FrameAllocator() override;

    /// Prevents copying frame state and its backing arena.
    FrameAllocator(const FrameAllocator&) = delete;

    /// Prevents copy assignment of frame state and its backing arena.
    FrameAllocator& operator=(const FrameAllocator&) = delete;

    /// Opens a new frame and reclaims allocations from the previous frame.
    [[nodiscard]] Result<void> begin_frame();

    /// Closes the current frame while keeping its pointers valid until the next begin_frame call.
    [[nodiscard]] Result<void> end_frame();

    /// Allocates aligned temporary storage only while a frame is open.
    [[nodiscard]] Result<void*> allocate(
        std::size_t size,
        std::size_t alignment,
        MemoryTag tag) override;

    /// Rejects individual release because frame memory is reclaimed at the next frame boundary.
    [[nodiscard]] Result<void> deallocate(void* pointer) override;

    /// Returns the backing arena's thread-safe allocation statistics.
    [[nodiscard]] MemoryStats stats() const override;

    /// Returns the number of frames successfully opened by this allocator.
    [[nodiscard]] std::uint64_t frame_index() const;

    /// Reports whether begin_frame has been called without a matching end_frame.
    [[nodiscard]] bool is_frame_open() const;

    /// Returns the fixed capacity of the backing arena.
    [[nodiscard]] std::size_t capacity() const noexcept;

    /// Returns the current frame's cursor, including alignment padding.
    [[nodiscard]] std::size_t used() const;

private:
    /// Binds an already created arena to the frame-lifetime facade.
    explicit FrameAllocator(std::unique_ptr<ArenaAllocator> arena) noexcept;

    std::unique_ptr<ArenaAllocator> arena_;
    mutable std::mutex mutex_;
    std::uint64_t frame_index_{0};
    bool frame_open_{false};
};

/// Provides a fixed-size, thread-safe object pool with ownership-checked release and per-tag accounting.
class PoolAllocator final : public IAllocator {
public:
    /// Creates a fixed number of equally sized slots with a shared maximum alignment.
    [[nodiscard]] static Result<std::unique_ptr<PoolAllocator>> create(
        std::size_t block_size,
        std::size_t block_count,
        std::size_t maximum_alignment = 64);

    /// Releases the pool backing storage; all outstanding pointers become invalid.
    ~PoolAllocator() override;

    /// Prevents copying pool storage and slot ownership metadata.
    PoolAllocator(const PoolAllocator&) = delete;

    /// Prevents copy assignment of pool storage and slot ownership metadata.
    PoolAllocator& operator=(const PoolAllocator&) = delete;

    /// Allocates one slot when the requested size and alignment fit the pool contract.
    [[nodiscard]] Result<void*> allocate(
        std::size_t size,
        std::size_t alignment,
        MemoryTag tag) override;

    /// Releases a slot owned by this pool and rejects foreign or repeated pointers.
    [[nodiscard]] Result<void> deallocate(void* pointer) override;

    /// Returns a thread-safe snapshot of aggregate and per-tag pool usage.
    [[nodiscard]] MemoryStats stats() const override;

    /// Returns the maximum payload size accepted by one slot.
    [[nodiscard]] std::size_t block_size() const noexcept;

    /// Returns the total number of slots in the pool.
    [[nodiscard]] std::size_t block_count() const noexcept;

    /// Returns the number of slots currently available for allocation.
    [[nodiscard]] std::size_t available_blocks() const;

private:
    struct AllocationInfo {
        std::size_t size{0};
        MemoryTag tag{MemoryTag::Core};
    };

    /// Binds the backing buffer and preallocated slot metadata to the pool.
    PoolAllocator(
        void* storage,
        std::size_t capacity_bytes,
        std::size_t block_size,
        std::size_t block_count,
        std::size_t stride,
        std::size_t maximum_alignment,
        std::vector<std::size_t> free_slots,
        std::vector<AllocationInfo> allocations,
        std::vector<std::uint8_t> allocated) noexcept;

    /// Increments the failed allocation counter while the pool mutex is held.
    void record_failed_allocation_locked() noexcept;

    void* storage_{nullptr};
    std::size_t capacity_bytes_{0};
    std::size_t block_size_{0};
    std::size_t block_count_{0};
    std::size_t stride_{0};
    std::size_t maximum_alignment_{0};
    std::vector<std::size_t> free_slots_;
    std::vector<AllocationInfo> allocations_;
    std::vector<std::uint8_t> allocated_;
    mutable std::mutex mutex_;
    MemoryStats stats_{};
};

/// Provides a thread-safe aligned heap allocator with ownership validation and per-tag accounting.
class HeapAllocator final : public IAllocator {
public:
    /// Creates an empty heap allocator with zeroed counters.
    HeapAllocator() = default;

    /// Releases any still-owned allocations during controlled allocator teardown.
    ~HeapAllocator() override;

    /// Prevents copying allocator ownership and its active allocation registry.
    HeapAllocator(const HeapAllocator&) = delete;

    /// Prevents copy assignment of allocator ownership and its active allocation registry.
    HeapAllocator& operator=(const HeapAllocator&) = delete;

    /// Allocates aligned storage and updates aggregate and per-tag statistics atomically.
    [[nodiscard]] Result<void*> allocate(
        std::size_t size,
        std::size_t alignment,
        MemoryTag tag) override;

    /// Releases an owned pointer and rejects null, foreign or already released pointers.
    [[nodiscard]] Result<void> deallocate(void* pointer) override;

    /// Returns a consistent snapshot of aggregate and per-tag memory statistics.
    [[nodiscard]] MemoryStats stats() const override;

private:
    struct AllocationInfo {
        std::size_t size;
        std::size_t alignment;
        MemoryTag tag;
    };

    /// Increments the failed allocation counter while the allocator mutex is held.
    void record_failed_allocation();

    mutable std::mutex mutex_;
    std::unordered_map<void*, AllocationInfo> allocations_;
    MemoryStats stats_{};
};

} // namespace forge::core
