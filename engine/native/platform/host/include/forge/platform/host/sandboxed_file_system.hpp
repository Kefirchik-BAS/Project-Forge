#pragma once

#include <forge/platform/filesystem.hpp>

#include <filesystem>
#include <memory>

namespace forge::platform::host {

/// Implements IFileSystem using a retained project-root directory handle and handle-relative operations.
class SandboxedFileSystem final : public IFileSystem {
public:
    /// Opens an existing authorized project root and returns a root-scoped filesystem capability.
    [[nodiscard]] static PlatformResult<std::unique_ptr<SandboxedFileSystem>> open(
        const std::filesystem::path& project_root);

    /// Releases the retained root directory handle and implementation state.
    ~SandboxedFileSystem() override;

    /// Reads one bounded regular file without following a final reparse point.
    [[nodiscard]] PlatformResult<std::vector<std::uint8_t>> read_file(
        const ProjectPath& path,
        std::uint64_t max_bytes) const override;

    /// Replaces one file using a same-directory temporary file and handle-relative rename.
    [[nodiscard]] PlatformResult<void> write_file_atomic(
        const ProjectPath& path,
        std::span<const std::uint8_t> bytes,
        std::uint64_t max_file_bytes = UINT64_MAX) override;

    /// Appends bytes to one regular file and flushes the file handle before returning.
    [[nodiscard]] PlatformResult<void> append_file_durable(
        const ProjectPath& path,
        std::span<const std::uint8_t> bytes,
        std::uint64_t max_file_bytes = UINT64_MAX) override;

    /// Checks for a regular file or directory without following a final reparse point.
    [[nodiscard]] PlatformResult<bool> exists(const ProjectPath& path) const override;

    /// Creates one directory relative to an already-opened parent directory handle.
    [[nodiscard]] PlatformResult<void> create_directory(const ProjectPath& path) override;

    /// Removes one regular file by handle without following a final reparse point.
    [[nodiscard]] PlatformResult<void> remove_file(const ProjectPath& path) override;

    /// Enumerates bounded direct children and omits reparse-point entries rather than following them.
    [[nodiscard]] PlatformResult<std::vector<FileEntry>> enumerate_directory(
        const ProjectPath& path,
        std::size_t max_entries) const override;

private:
    /// Hides Windows native handles and system calls from the public Platform.Host header.
    struct Impl;

    /// Constructs the service from a fully initialized root capability.
    explicit SandboxedFileSystem(std::unique_ptr<Impl> implementation);

    std::unique_ptr<Impl> implementation_;
};

} // namespace forge::platform::host
