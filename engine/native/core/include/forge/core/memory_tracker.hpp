#pragma once

#include <cstddef>
#include <cstdint>
#include <mutex>
#include <string>
#include <string_view>
#include <unordered_map>

namespace forge::core
{
/// @brief Snapshot of tracked allocations owned by one MemoryTracker.
struct MemorySnapshot
{
    std::size_t active_allocations{};
    std::uint64_t active_bytes{};
    std::uint64_t high_water_bytes{};
};

/// @brief Explicit tagged allocator wrapper; it does not replace global new/delete.
class MemoryTracker final
{
public:
    /// @brief Releases any allocations still owned by this tracker.
    ~MemoryTracker();

    /// @brief Allocates aligned memory and records its size, alignment and subsystem tag.
    /// @param size Requested byte count.
    /// @param alignment Requested power-of-two alignment.
    /// @param tag Short subsystem label used for diagnostics.
    /// @return Allocated pointer, or nullptr for invalid parameters/allocation failure.
    [[nodiscard]] void* Allocate(
        std::size_t size,
        std::size_t alignment,
        std::string_view tag);

    /// @brief Releases a pointer previously allocated by this tracker.
    /// @param pointer Pointer to release; nullptr is accepted as a no-op.
    /// @return True when the pointer was owned and released.
    bool Deallocate(void* pointer);

    /// @brief Returns a consistent allocation counter snapshot.
    /// @return Current allocation count, bytes and high-water mark.
    [[nodiscard]] MemorySnapshot GetSnapshot() const;

private:
    struct AllocationInfo
    {
        std::size_t size{};
        std::size_t alignment{};
        std::string tag;
    };

    mutable std::mutex mutex_;
    std::unordered_map<void*, AllocationInfo> allocations_;
    std::uint64_t active_bytes_{};
    std::uint64_t high_water_bytes_{};
};
}
