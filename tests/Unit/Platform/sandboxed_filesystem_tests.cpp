#ifndef _WIN32_WINNT
#define _WIN32_WINNT 0x0A00
#endif
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#ifdef _WIN32
#include <windows.h>
#endif

#include <forge/core/uuid.hpp>
#include <forge/platform/host/sandboxed_file_system.hpp>

#include <cstdint>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <string>
#include <vector>

namespace {

/// Collects host filesystem integration assertions and prints concise diagnostics.
class TestContext {
public:
    /// Records a failed assertion without aborting later independent checks.
    void expect(bool condition, const char* message) {
        if (!condition) {
            ++failures_;
            std::cerr << "FAILED: " << message << '\n';
        }
    }

    /// Returns the number of failed assertions.
    [[nodiscard]] int failures() const noexcept {
        return failures_;
    }

private:
    int failures_{0};
};

/// Parses one test path and records a failure if the contract unexpectedly rejects it.
forge::platform::ProjectPath project_path(TestContext& context, const char* value) {
    const auto parsed = forge::platform::ProjectPath::parse(value);
    context.expect(parsed.has_value(), "A valid integration-test path parses.");
    if (!parsed) {
        return forge::platform::ProjectPath::parse("fallback.bin").path.value();
    }
    return *parsed.path;
}

/// Exercises the real Windows adapter using a temporary project root and handle-relative operations.
[[maybe_unused]] void test_windows_filesystem(TestContext& context) {
#ifdef _WIN32
    const auto suffix = forge::core::Uuid::generate_v7().to_string();
    const auto root = std::filesystem::temp_directory_path() / ("forge-root-" + suffix);
    const auto outside = std::filesystem::temp_directory_path() / ("forge-outside-" + suffix);
    std::error_code filesystem_error;
    std::filesystem::create_directories(root, filesystem_error);
    context.expect(!filesystem_error, "A temporary project root is created.");
    if (filesystem_error) {
        return;
    }
    std::filesystem::create_directories(outside, filesystem_error);
    context.expect(!filesystem_error, "An outside directory is created.");
    if (filesystem_error) {
        std::filesystem::remove_all(root, filesystem_error);
        return;
    }

    const auto secret_path = outside / "secret.txt";
    {
        std::ofstream secret(secret_path, std::ios::binary);
        secret << "outside";
    }

    auto opened = forge::platform::host::SandboxedFileSystem::open(root);
    context.expect(opened.has_value(), "The host filesystem opens a retained project-root capability.");
    if (!opened) {
        std::filesystem::remove_all(root, filesystem_error);
        std::filesystem::remove_all(outside, filesystem_error);
        return;
    }
    auto& filesystem = *opened.value();

    const auto directory = project_path(context, "data");
    const auto file = project_path(context, "data/journal.bin");
    const auto created_directory = filesystem.create_directory(directory);
    context.expect(created_directory.has_value(), "A project-relative directory is created.");
    const auto duplicate_directory = filesystem.create_directory(directory);
    context.expect(!duplicate_directory.has_value() &&
                       duplicate_directory.error().code == forge::platform::PlatformErrorCode::AlreadyExists,
                   "Duplicate directory creation returns AlreadyExists.");

    const std::vector<std::uint8_t> first{0x01, 0x02, 0x03};
    const auto first_write = filesystem.write_file_atomic(file, first);
    context.expect(first_write.has_value(), "Atomic file replacement creates a project file.");
    if (!first_write) {
        std::cerr << "Atomic write error: code=" << static_cast<int>(first_write.error().code)
                  << " native=" << first_write.error().native_code
                  << " message=" << first_write.error().message << '\n';
    }

    const auto too_small = filesystem.read_file(file, 2);
    context.expect(!too_small.has_value() &&
                       too_small.error().code == forge::platform::PlatformErrorCode::ResourceExhausted,
                   "The host adapter enforces the caller's bounded read size.");

    const std::vector<std::uint8_t> replacement{0x10, 0x20};
    const auto replacement_write = filesystem.write_file_atomic(file, replacement);
    context.expect(replacement_write.has_value(), "Atomic replacement overwrites an existing regular file.");
    if (!replacement_write) {
        std::cerr << "Atomic replacement error: code=" << static_cast<int>(replacement_write.error().code)
                  << " native=" << replacement_write.error().native_code
                  << " message=" << replacement_write.error().message << '\n';
    }

    const std::vector<std::uint8_t> append_bytes{0x30, 0x40};
    const auto appended = filesystem.append_file_durable(file, append_bytes);
    context.expect(appended.has_value(), "Durable append flushes the file before returning.");

    const auto contents = filesystem.read_file(file, 4);
    context.expect(contents.has_value() &&
                       contents.value() == std::vector<std::uint8_t>{0x10, 0x20, 0x30, 0x40},
                   "Read, atomic replacement and append preserve exact byte order.");

    const auto present = filesystem.exists(file);
    context.expect(present.has_value() && present.value(),
                   "The host adapter reports a regular project file as present.");

    const auto hard_link_path = root / "data" / "alias.bin";
    if (CreateHardLinkW(hard_link_path.c_str(), (root / "data" / "journal.bin").c_str(), nullptr)) {
        const auto hard_link_read = filesystem.read_file(file, 4);
        context.expect(!hard_link_read.has_value() &&
                           hard_link_read.error().code == forge::platform::PlatformErrorCode::AccessDenied,
                       "Files with hard-link aliases are rejected at the root boundary.");
        const auto hard_link_project_path = project_path(context, "data/alias.bin");
        const auto hard_link_remove = filesystem.remove_file(hard_link_project_path);
        context.expect(!hard_link_remove.has_value() &&
                           hard_link_remove.error().code == forge::platform::PlatformErrorCode::AccessDenied,
                       "The adapter does not mutate files with hard-link aliases.");
        std::filesystem::remove(hard_link_path, filesystem_error);
        const auto restored_read = filesystem.read_file(file, 4);
        context.expect(restored_read.has_value(),
                       "Removing the external alias restores safe access to the project file.");
    } else {
        std::cout << "Hard-link integration check skipped: runner filesystem does not support hard links.\n";
    }

    const auto listing = filesystem.enumerate_directory(directory, 1);
    context.expect(listing.has_value() && listing.value().size() == 1 &&
                       listing.value()[0].path.value() == "data/journal.bin",
                   "Bounded directory enumeration returns project-relative child paths.");
    const auto overflow = filesystem.enumerate_directory(directory, 0);
    context.expect(!overflow.has_value() &&
                       overflow.error().code == forge::platform::PlatformErrorCode::ResourceExhausted,
                   "Directory enumeration rejects results above the caller's entry limit.");

    const auto removed = filesystem.remove_file(file);
    context.expect(removed.has_value(), "A regular project file can be removed by handle.");
    const auto absent = filesystem.exists(file);
    context.expect(absent.has_value() && !absent.value(),
                   "The host adapter reports a removed file as absent.");

    const auto missing = filesystem.remove_file(file);
    context.expect(!missing.has_value() &&
                       missing.error().code == forge::platform::PlatformErrorCode::NotFound,
                   "Removing a missing file returns NotFound.");

    const auto link_path = root / "escape";
    const DWORD link_flags = SYMBOLIC_LINK_FLAG_DIRECTORY | SYMBOLIC_LINK_FLAG_ALLOW_UNPRIVILEGED_CREATE;
    if (CreateSymbolicLinkW(link_path.c_str(), outside.c_str(), link_flags)) {
        const auto escaped = project_path(context, "escape/secret.txt");
        const auto read_escape = filesystem.read_file(escaped, 64);
        context.expect(!read_escape.has_value(),
                       "A directory symlink cannot escape the retained project-root handle.");
    } else {
        const DWORD link_error = GetLastError();
        if (link_error == ERROR_PRIVILEGE_NOT_HELD || link_error == ERROR_ACCESS_DENIED ||
            link_error == ERROR_INVALID_PARAMETER) {
            std::cout << "Symlink integration check skipped: runner policy does not permit symlink creation.\n";
        } else {
            context.expect(false, "A test symlink could not be created for the root-escape check.");
        }
    }

    opened.value().reset();
    std::filesystem::remove_all(root, filesystem_error);
    std::filesystem::remove_all(outside, filesystem_error);
#else
    const auto opened = forge::platform::host::SandboxedFileSystem::open(std::filesystem::current_path());
    context.expect(!opened.has_value() &&
                       opened.error().code == forge::platform::PlatformErrorCode::UnsupportedCapability,
                   "Non-Windows hosts report the Windows-only adapter as unsupported.");
#endif
}


[[maybe_unused]] void test_posix_filesystem(TestContext& context) {
#if defined(__linux__)
    const auto suffix = forge::core::Uuid::generate_v7().to_string();
    const auto root = std::filesystem::temp_directory_path() / ("forge-root-" + suffix);
    const auto outside = std::filesystem::temp_directory_path() / ("forge-outside-" + suffix);
    std::error_code ec;
    std::filesystem::create_directories(root, ec);
    context.expect(!ec, "A temporary POSIX project root is created.");
    if (ec) return;
    std::filesystem::create_directories(outside, ec);
    context.expect(!ec, "A temporary outside directory is created.");
    if (ec) { std::filesystem::remove_all(root, ec); return; }
    { std::ofstream secret(outside / "secret.txt", std::ios::binary); secret << "outside"; }

    auto opened = forge::platform::host::SandboxedFileSystem::open(root);
    context.expect(opened.has_value(), "The POSIX adapter opens a retained project-root descriptor.");
    if (!opened) { std::filesystem::remove_all(root, ec); std::filesystem::remove_all(outside, ec); return; }
    auto& fs = *opened.value();
    const auto dir = project_path(context, "data");
    const auto file = project_path(context, "data/journal.bin");
    context.expect(fs.create_directory(dir).has_value(), "A POSIX project directory is created.");
    const auto duplicate = fs.create_directory(dir);
    context.expect(!duplicate && duplicate.error().code == forge::platform::PlatformErrorCode::AlreadyExists,
                   "Duplicate directory creation returns AlreadyExists.");

    const std::vector<std::uint8_t> initial{0x10, 0x20, 0x30};
    context.expect(fs.write_file_atomic(file, initial, 3).has_value(), "POSIX atomic replacement writes a file.");
    const auto limited = fs.read_file(file, 2);
    context.expect(!limited && limited.error().code == forge::platform::PlatformErrorCode::ResourceExhausted,
                   "POSIX bounded reads reject oversized files.");
    const std::vector<std::uint8_t> suffix_bytes{0x40, 0x50};
    context.expect(fs.append_file_durable(file, suffix_bytes, 5).has_value(), "POSIX durable append flushes file data.");
    const auto contents = fs.read_file(file, 5);
    context.expect(contents && contents.value() == std::vector<std::uint8_t>{0x10, 0x20, 0x30, 0x40, 0x50},
                   "POSIX read, replacement and append preserve exact byte order.");

    std::filesystem::create_hard_link(root / "data" / "journal.bin", root / "data" / "alias.bin", ec);
    context.expect(!ec, "The POSIX test creates a hard-link alias.");
    const auto hard_link_read = fs.read_file(file, 8);
    context.expect(!hard_link_read && hard_link_read.error().code == forge::platform::PlatformErrorCode::AccessDenied,
                   "POSIX file access rejects hard-link aliases.");
    const auto alias = project_path(context, "data/alias.bin");
    const auto hard_link_remove = fs.remove_file(alias);
    context.expect(!hard_link_remove && hard_link_remove.error().code == forge::platform::PlatformErrorCode::AccessDenied,
                   "POSIX removal refuses files with hard-link aliases.");
    std::filesystem::remove(root / "data" / "alias.bin", ec);

    std::filesystem::create_directory_symlink(outside, root / "escape", ec);
    context.expect(!ec, "The POSIX test creates an outside directory symlink.");
    const auto escaped = project_path(context, "escape/secret.txt");
    context.expect(!fs.read_file(escaped, 64), "POSIX traversal rejects a symlink escape.");

    const auto listing = fs.enumerate_directory(dir, 1);
    context.expect(listing && listing.value().size() == 1 &&
                       listing.value()[0].path.value() == "data/journal.bin",
                   "POSIX bounded enumeration returns direct project-relative children.");
    const auto overflow = fs.enumerate_directory(dir, 0);
    context.expect(!overflow && overflow.error().code == forge::platform::PlatformErrorCode::ResourceExhausted,
                   "POSIX enumeration enforces the entry limit.");
    context.expect(fs.remove_file(file).has_value(), "POSIX regular files can be removed.");
    const auto absent = fs.exists(file);
    context.expect(absent && !absent.value(), "POSIX existence checks report removed files as absent.");

    opened.value().reset();
    std::filesystem::remove_all(root, ec);
    std::filesystem::remove_all(outside, ec);
#else
    (void)context;
#endif
}

} // namespace

/// Runs the host filesystem integration suite and returns non-zero on any failed assertion.
int main() {
    TestContext context;
#ifdef _WIN32
    test_windows_filesystem(context);
#elif defined(__linux__)
    test_posix_filesystem(context);
#else
    test_windows_filesystem(context);
#endif

    if (context.failures() != 0) {
        std::cerr << "Project Forge sandboxed filesystem tests failed: " << context.failures() << '\n';
        return 1;
    }

    std::cout << "Project Forge sandboxed filesystem tests: PASS\n";
    return 0;
}
