#pragma once

#include <forge/core/result.hpp>

#include <array>
#include <cstddef>
#include <cstdint>
#include <mutex>
#include <unordered_map>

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
