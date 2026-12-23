#pragma once

#include <forge/platform/project_path.hpp>
#include <forge/platform/result.hpp>

#include <cstddef>
#include <cstdint>
#include <span>
#include <vector>

namespace forge::platform {

/// Describes the kind of one entry returned by a bounded directory enumeration.
enum class FileEntryKind {
    RegularFile,
    Directory
};

/// Describes one child entry using a project-relative path and bounded metadata.
struct FileEntry {
    ProjectPath path;
    FileEntryKind kind{FileEntryKind::RegularFile};
    std::uint64_t size_bytes{0};
};

/// Defines bounded filesystem operations scoped to one explicitly authorized project root.
/// Implementations must resolve relative to the root capability and reject symlink/reparse escapes at open time.
class IFileSystem {
public:
    /// Destroys the filesystem interface without imposing implementation ownership.
    virtual ~IFileSystem() = default;

    /// Reads a regular file without following symlinks/reparse points and rejects sizes above max_bytes.
    [[nodiscard]] virtual PlatformResult<std::vector<std::uint8_t>> read_file(
        const ProjectPath& path,
        std::uint64_t max_bytes) const = 0;

    /// Replaces a file through a same-directory temporary file and atomic replacement where supported.
    [[nodiscard]] virtual PlatformResult<void> write_file_atomic(
        const ProjectPath& path,
        std::span<const std::uint8_t> bytes,
        std::uint64_t max_file_bytes = UINT64_MAX) = 0;

    /// Appends all bytes only if the resulting file stays within max_file_bytes, then flushes the durability boundary.
    [[nodiscard]] virtual PlatformResult<void> append_file_durable(
        const ProjectPath& path,
        std::span<const std::uint8_t> bytes,
        std::uint64_t max_file_bytes = UINT64_MAX) = 0;

    /// Reports whether a project-relative file or directory exists within the authorized root.
    [[nodiscard]] virtual PlatformResult<bool> exists(const ProjectPath& path) const = 0;

    /// Creates one directory and reports AlreadyExists when it is already present.
    [[nodiscard]] virtual PlatformResult<void> create_directory(const ProjectPath& path) = 0;

    /// Removes one regular file without following a symbolic link or reparse point.
    [[nodiscard]] virtual PlatformResult<void> remove_file(const ProjectPath& path) = 0;

    /// Enumerates at most max_entries direct children without recursively following links; reports overflow.
    [[nodiscard]] virtual PlatformResult<std::vector<FileEntry>> enumerate_directory(
        const ProjectPath& path,
        std::size_t max_entries) const = 0;
};

} // namespace forge::platform
