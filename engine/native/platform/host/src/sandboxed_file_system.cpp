#ifdef _WIN32
#ifndef _WIN32_WINNT
#define _WIN32_WINNT 0x0A00
#endif
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <winternl.h>
#endif

#ifndef _WIN32
#include <cerrno>
#include <dirent.h>
#include <fcntl.h>
#include <sys/stat.h>
#include <sys/types.h>
#include <unistd.h>
#endif

#include <forge/core/uuid.hpp>
#include <forge/platform/host/sandboxed_file_system.hpp>

#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <filesystem>
#include <limits>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

namespace forge::platform::host {
namespace {

/// Builds a platform-neutral error while retaining a safe native diagnostic code.
[[nodiscard]] PlatformError make_error(
    const PlatformErrorCode code,
    const std::uint32_t native_code,
    const std::string_view message) {
    return PlatformError{code, native_code, {}, std::string(message)};
}

#ifdef _WIN32

constexpr ULONG kFileOpen = 0x00000001UL;
constexpr ULONG kFileCreate = 0x00000002UL;
constexpr ULONG kFileOpenIf = 0x00000003UL;
constexpr ULONG kFileDirectory = 0x00000001UL;
constexpr ULONG kFileNonDirectory = 0x00000040UL;
constexpr ULONG kFileSynchronousIoNonAlert = 0x00000020UL;
constexpr ULONG kFileOpenReparsePoint = 0x00200000UL;
// Denying FILE_SHARE_DELETE keeps the root, traversed directories and open files from being moved outside the capability while in use.
constexpr ULONG kShareNoDelete = FILE_SHARE_READ | FILE_SHARE_WRITE;

constexpr NTSTATUS kStatusObjectNameNotFound = static_cast<NTSTATUS>(0xC0000034L);
constexpr NTSTATUS kStatusObjectPathNotFound = static_cast<NTSTATUS>(0xC000003AL);
constexpr NTSTATUS kStatusObjectNameCollision = static_cast<NTSTATUS>(0xC0000035L);
constexpr NTSTATUS kStatusAccessDenied = static_cast<NTSTATUS>(0xC0000022L);
constexpr NTSTATUS kStatusSharingViolation = static_cast<NTSTATUS>(0xC0000043L);
constexpr NTSTATUS kStatusNotADirectory = static_cast<NTSTATUS>(0xC0000103L);
constexpr NTSTATUS kStatusReparsePointEncountered = static_cast<NTSTATUS>(0xC000050BUL);

using NtCreateFileFunction = NTSTATUS(NTAPI*)(
    PHANDLE,
    ACCESS_MASK,
    POBJECT_ATTRIBUTES,
    PIO_STATUS_BLOCK,
    PLARGE_INTEGER,
    ULONG,
    ULONG,
    ULONG,
    ULONG,
    PVOID,
    ULONG);

/// Owns one Windows kernel handle and closes it exactly once.
class ScopedHandle {
public:
    /// Creates an empty handle owner or adopts one valid handle.
    explicit ScopedHandle(HANDLE handle = INVALID_HANDLE_VALUE) noexcept : handle_(handle) {}

    /// Closes the owned handle when the owner leaves scope.
    ~ScopedHandle() {
        reset();
    }

    ScopedHandle(const ScopedHandle&) = delete;
    ScopedHandle& operator=(const ScopedHandle&) = delete;

    /// Transfers handle ownership from another scoped handle.
    ScopedHandle(ScopedHandle&& other) noexcept : handle_(other.release()) {}

    /// Closes the current handle and takes ownership of another one.
    ScopedHandle& operator=(ScopedHandle&& other) noexcept {
        if (this != &other) {
            reset(other.release());
        }
        return *this;
    }

    /// Returns the raw handle without transferring ownership.
    [[nodiscard]] HANDLE get() const noexcept {
        return handle_;
    }

    /// Transfers the raw handle to the caller.
    [[nodiscard]] HANDLE release() noexcept {
        const HANDLE released = handle_;
        handle_ = INVALID_HANDLE_VALUE;
        return released;
    }

    /// Closes the current handle and optionally adopts a replacement.
    void reset(HANDLE replacement = INVALID_HANDLE_VALUE) noexcept {
        if (handle_ != INVALID_HANDLE_VALUE && handle_ != nullptr) {
            CloseHandle(handle_);
        }
        handle_ = replacement;
    }

    /// Reports whether a valid handle is currently owned.
    [[nodiscard]] explicit operator bool() const noexcept {
        return handle_ != INVALID_HANDLE_VALUE && handle_ != nullptr;
    }

private:
    HANDLE handle_{INVALID_HANDLE_VALUE};
};

/// Maps a native NT status to the stable Platform error categories.
[[nodiscard]] PlatformError map_nt_error(const NTSTATUS status, const std::string_view operation) {
    PlatformErrorCode code = PlatformErrorCode::IoError;
    if (status == kStatusObjectNameNotFound || status == kStatusObjectPathNotFound) {
        code = PlatformErrorCode::NotFound;
    } else if (status == kStatusObjectNameCollision) {
        code = PlatformErrorCode::AlreadyExists;
    } else if (status == kStatusAccessDenied) {
        code = PlatformErrorCode::AccessDenied;
    } else if (status == kStatusSharingViolation) {
        code = PlatformErrorCode::SharingViolation;
    } else if (status == kStatusNotADirectory || status == kStatusReparsePointEncountered) {
        code = PlatformErrorCode::InvalidPath;
    }
    return make_error(code, static_cast<std::uint32_t>(status), operation);
}

/// Maps a Win32 last-error value to the stable Platform error categories.
[[nodiscard]] PlatformError map_win_error(const DWORD error, const std::string_view operation) {
    PlatformErrorCode code = PlatformErrorCode::IoError;
    if (error == ERROR_FILE_NOT_FOUND || error == ERROR_PATH_NOT_FOUND) {
        code = PlatformErrorCode::NotFound;
    } else if (error == ERROR_ACCESS_DENIED) {
        code = PlatformErrorCode::AccessDenied;
    } else if (error == ERROR_ALREADY_EXISTS || error == ERROR_FILE_EXISTS) {
        code = PlatformErrorCode::AlreadyExists;
    } else if (error == ERROR_SHARING_VIOLATION) {
        code = PlatformErrorCode::SharingViolation;
    } else if (error == ERROR_DISK_FULL || error == ERROR_FILE_TOO_LARGE) {
        code = PlatformErrorCode::ResourceExhausted;
    }
    return make_error(code, error, operation);
}

/// Converts one validated UTF-8 path segment into a Windows UTF-16 component.
[[nodiscard]] PlatformResult<std::wstring> to_wide(const std::string_view input) {
    if (input.empty() || input.size() > static_cast<std::size_t>(std::numeric_limits<int>::max())) {
        return PlatformResult<std::wstring>::failure(
            make_error(PlatformErrorCode::InvalidPath, 0, "Path component has an invalid length."));
    }

    const int input_length = static_cast<int>(input.size());
    const int required = MultiByteToWideChar(
        CP_UTF8, MB_ERR_INVALID_CHARS, input.data(), input_length, nullptr, 0);
    if (required <= 0) {
        return PlatformResult<std::wstring>::failure(
            map_win_error(GetLastError(), "UTF-8 path conversion failed."));
    }

    std::wstring output(static_cast<std::size_t>(required), L'\0');
    if (MultiByteToWideChar(
            CP_UTF8, MB_ERR_INVALID_CHARS, input.data(), input_length,
            output.data(), required) != required) {
        return PlatformResult<std::wstring>::failure(
            map_win_error(GetLastError(), "UTF-8 path conversion failed."));
    }
    return PlatformResult<std::wstring>::success(std::move(output));
}

/// Converts one Windows UTF-16 directory-entry name into validated UTF-8.
[[nodiscard]] PlatformResult<std::string> to_utf8(const std::wstring_view input) {
    if (input.empty() || input.size() > static_cast<std::size_t>(std::numeric_limits<int>::max())) {
        return PlatformResult<std::string>::failure(
            make_error(PlatformErrorCode::InvalidPath, 0, "Directory entry name has an invalid length."));
    }

    const int input_length = static_cast<int>(input.size());
    const int required = WideCharToMultiByte(
        CP_UTF8, WC_ERR_INVALID_CHARS, input.data(), input_length, nullptr, 0, nullptr, nullptr);
    if (required <= 0) {
        return PlatformResult<std::string>::failure(
            map_win_error(GetLastError(), "UTF-16 directory entry conversion failed."));
    }

    std::string output(static_cast<std::size_t>(required), '\0');
    if (WideCharToMultiByte(
            CP_UTF8, WC_ERR_INVALID_CHARS, input.data(), input_length,
            output.data(), required, nullptr, nullptr) != required) {
        return PlatformResult<std::string>::failure(
            map_win_error(GetLastError(), "UTF-16 directory entry conversion failed."));
    }
    return PlatformResult<std::string>::success(std::move(output));
}

/// Resolves a canonical extended-length path from a pinned directory handle.
[[nodiscard]] PlatformResult<std::wstring> final_path_from_handle(const HANDLE handle) {
    constexpr DWORD flags = FILE_NAME_NORMALIZED | VOLUME_NAME_DOS;
    const DWORD required = GetFinalPathNameByHandleW(handle, nullptr, 0, flags);
    if (required == 0) {
        return PlatformResult<std::wstring>::failure(
            map_win_error(GetLastError(), "Pinned directory path query failed."));
    }

    std::wstring output(static_cast<std::size_t>(required), L'\0');
    const DWORD written = GetFinalPathNameByHandleW(
        handle, output.data(), required, flags);
    if (written == 0 || written >= required) {
        return PlatformResult<std::wstring>::failure(
            map_win_error(GetLastError(), "Pinned directory path query failed."));
    }
    output.resize(static_cast<std::size_t>(written));
    return PlatformResult<std::wstring>::success(std::move(output));
}

/// Writes all supplied bytes to a synchronous Windows file handle.
[[nodiscard]] PlatformResult<void> write_all(
    const HANDLE handle,
    const std::span<const std::uint8_t> bytes) {
    std::size_t offset = 0;
    while (offset < bytes.size()) {
        const DWORD chunk = static_cast<DWORD>(
            std::min<std::size_t>(bytes.size() - offset, std::numeric_limits<DWORD>::max()));
        DWORD written = 0;
        if (!WriteFile(handle, bytes.data() + offset, chunk, &written, nullptr)) {
            auto error = map_win_error(GetLastError(), "File write failed.");
            error.state_may_have_changed = offset > 0 || written > 0;
            return PlatformResult<void>::failure(std::move(error));
        }
        if (written == 0) {
            auto error = make_error(PlatformErrorCode::IoError, ERROR_WRITE_FAULT, "File write made no progress.");
            error.state_may_have_changed = offset > 0;
            return PlatformResult<void>::failure(std::move(error));
        }
        offset += written;
    }
    return PlatformResult<void>::success();
}

/// Marks a temporary file for deletion when an atomic replacement operation fails.
void discard_temporary_file(const HANDLE handle) noexcept {
    FILE_DISPOSITION_INFO disposition{};
    disposition.DeleteFile = TRUE;
    (void)SetFileInformationByHandle(
        handle, FileDispositionInfo, &disposition, static_cast<DWORD>(sizeof(disposition)));
}

#endif // _WIN32

#ifndef _WIN32

/// Owns one POSIX file descriptor and closes it exactly once.
class ScopedFd {
public:
    /// Creates an empty owner or adopts an open descriptor.
    explicit ScopedFd(const int descriptor = -1) noexcept : descriptor_(descriptor) {}
    /// Closes the owned descriptor when the owner leaves scope.
    ~ScopedFd() { reset(); }
    ScopedFd(const ScopedFd&) = delete;
    ScopedFd& operator=(const ScopedFd&) = delete;
    /// Transfers descriptor ownership from another owner.
    ScopedFd(ScopedFd&& other) noexcept : descriptor_(other.release()) {}
    /// Closes the current descriptor and adopts another one.
    ScopedFd& operator=(ScopedFd&& other) noexcept {
        if (this != &other) reset(other.release());
        return *this;
    }
    /// Returns the descriptor without transferring ownership.
    [[nodiscard]] int get() const noexcept { return descriptor_; }
    /// Transfers the descriptor to the caller.
    [[nodiscard]] int release() noexcept {
        const int result = descriptor_;
        descriptor_ = -1;
        return result;
    }
    /// Closes the current descriptor and optionally adopts a replacement.
    void reset(const int replacement = -1) noexcept {
        if (descriptor_ >= 0) (void)::close(descriptor_);
        descriptor_ = replacement;
    }
    /// Reports whether a descriptor is owned.
    [[nodiscard]] explicit operator bool() const noexcept { return descriptor_ >= 0; }
private:
    int descriptor_{-1};
};

/// Maps errno to stable Platform categories without exposing POSIX types publicly.
[[nodiscard]] PlatformError map_posix_error(const int error, const std::string_view operation) {
    PlatformErrorCode code = PlatformErrorCode::IoError;
    if (error == ENOENT || error == ENOTDIR) code = PlatformErrorCode::NotFound;
    else if (error == EEXIST) code = PlatformErrorCode::AlreadyExists;
    else if (error == EACCES || error == EPERM) code = PlatformErrorCode::AccessDenied;
    else if (error == ELOOP) code = PlatformErrorCode::InvalidPath;
    else if (error == ENOSPC || error == EFBIG || error == EDQUOT || error == ENOMEM) code = PlatformErrorCode::ResourceExhausted;
    else if (error == EBUSY || error == ETXTBSY) code = PlatformErrorCode::SharingViolation;
    return make_error(code, static_cast<std::uint32_t>(error), operation);
}

/// Writes all bytes to a POSIX descriptor, retrying interrupted system calls.
[[nodiscard]] PlatformResult<void> write_all_posix(
    const int descriptor,
    const std::span<const std::uint8_t> bytes) {
    std::size_t offset = 0;
    while (offset < bytes.size()) {
        const ssize_t written = ::write(descriptor, bytes.data() + offset, bytes.size() - offset);
        if (written < 0) {
            if (errno == EINTR) continue;
            auto error = map_posix_error(errno, "File write failed.");
            error.state_may_have_changed = offset > 0;
            return PlatformResult<void>::failure(std::move(error));
        }
        if (written == 0) {
            auto error = make_error(PlatformErrorCode::IoError, EIO, "File write made no progress.");
            error.state_may_have_changed = offset > 0;
            return PlatformResult<void>::failure(std::move(error));
        }
        offset += static_cast<std::size_t>(written);
    }
    return PlatformResult<void>::success();
}

/// Verifies that an opened descriptor is a regular file with no hard-link aliases.
[[nodiscard]] PlatformResult<struct stat> verify_posix_regular_file(const int descriptor) {
    struct stat info{};
    if (::fstat(descriptor, &info) != 0) {
        return PlatformResult<struct stat>::failure(map_posix_error(errno, "File identity query failed."));
    }
    if (!S_ISREG(info.st_mode)) {
        return PlatformResult<struct stat>::failure(
            make_error(PlatformErrorCode::InvalidPath, static_cast<std::uint32_t>(EINVAL),
                       "A regular file operation was requested for a non-regular file."));
    }
    if (info.st_nlink > 1) {
        return PlatformResult<struct stat>::failure(
            make_error(PlatformErrorCode::AccessDenied, static_cast<std::uint32_t>(EACCES),
                       "Files with hard-link aliases are not permitted in the project root."));
    }
    return PlatformResult<struct stat>::success(info);
}

#endif // !_WIN32

} // namespace

struct SandboxedFileSystem::Impl {
#ifdef _WIN32
    struct ParentAndName {
        ScopedHandle parent;
        std::wstring name;
        std::vector<ScopedHandle> ancestors;
    };

    struct OpenedDirectory {
        ScopedHandle directory;
        std::vector<ScopedHandle> ancestors;
    };

    ScopedHandle root_handle;
    NtCreateFileFunction nt_create_file{nullptr};

    /// Opens one child relative to an already-opened parent directory handle.
    [[nodiscard]] PlatformResult<ScopedHandle> open_child(
        const HANDLE parent,
        const std::wstring& name,
        const ACCESS_MASK desired_access,
        const ULONG disposition,
        const ULONG create_options,
        const ULONG share_access = kShareNoDelete) const {
        if (nt_create_file == nullptr || name.empty() ||
            name.size() * sizeof(wchar_t) > std::numeric_limits<USHORT>::max()) {
            return PlatformResult<ScopedHandle>::failure(
                make_error(PlatformErrorCode::InvalidPath, 0, "Native relative path component is invalid."));
        }

        UNICODE_STRING object_name{};
        object_name.Buffer = const_cast<PWSTR>(name.c_str());
        object_name.Length = static_cast<USHORT>(name.size() * sizeof(wchar_t));
        object_name.MaximumLength = object_name.Length;

        OBJECT_ATTRIBUTES attributes{};
        attributes.Length = static_cast<ULONG>(sizeof(attributes));
        attributes.RootDirectory = parent;
        attributes.ObjectName = &object_name;
        attributes.Attributes = OBJ_CASE_INSENSITIVE;

        IO_STATUS_BLOCK io_status{};
        HANDLE opened = INVALID_HANDLE_VALUE;
        const NTSTATUS status = nt_create_file(
            &opened,
            desired_access,
            &attributes,
            &io_status,
            nullptr,
            (create_options & kFileDirectory) != 0 ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL,
            share_access,
            disposition,
            create_options,
            nullptr,
            0);
        if (status < 0) {
            return PlatformResult<ScopedHandle>::failure(
                map_nt_error(status, "Root-relative file open failed."));
        }

        return PlatformResult<ScopedHandle>::success(ScopedHandle(opened));
    }

    /// Rejects reparse points and optionally verifies that a handle represents a directory.
    [[nodiscard]] PlatformResult<void> verify_handle(
        const HANDLE handle,
        const bool require_directory) const {
        FILE_ATTRIBUTE_TAG_INFO info{};
        if (!GetFileInformationByHandleEx(
                handle, FileAttributeTagInfo, &info, static_cast<DWORD>(sizeof(info)))) {
            return PlatformResult<void>::failure(
                map_win_error(GetLastError(), "File attribute query failed."));
        }
        if ((info.FileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0) {
            return PlatformResult<void>::failure(
                make_error(PlatformErrorCode::InvalidPath, ERROR_REPARSE_TAG_INVALID,
                           "Symlinks and reparse points are not permitted inside the project root."));
        }
        if (require_directory && (info.FileAttributes & FILE_ATTRIBUTE_DIRECTORY) == 0) {
            return PlatformResult<void>::failure(
                make_error(PlatformErrorCode::InvalidPath, ERROR_DIRECTORY,
                           "A project path component is not a directory."));
        }
        return PlatformResult<void>::success();
    }

    /// Rejects regular files with multiple hard links so an outside hard-link alias cannot bypass the root boundary.
    [[nodiscard]] PlatformResult<void> verify_regular_file(const HANDLE handle) const {
        const auto verified = verify_handle(handle, false);
        if (!verified) {
            return verified;
        }

        BY_HANDLE_FILE_INFORMATION info{};
        if (!GetFileInformationByHandle(handle, &info)) {
            return PlatformResult<void>::failure(
                map_win_error(GetLastError(), "File identity query failed."));
        }
        if ((info.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0) {
            return PlatformResult<void>::failure(
                make_error(PlatformErrorCode::InvalidPath, ERROR_DIRECTORY,
                           "A regular file operation was requested for a directory."));
        }
        if (info.nNumberOfLinks > 1) {
            return PlatformResult<void>::failure(
                make_error(PlatformErrorCode::AccessDenied, ERROR_ACCESS_DENIED,
                           "Files with hard-link aliases are not permitted in the project root."));
        }
        return PlatformResult<void>::success();
    }

    /// Duplicates the retained root handle so path traversal never borrows a temporary owner.
    [[nodiscard]] PlatformResult<ScopedHandle> duplicate_root() const {
        HANDLE duplicate = INVALID_HANDLE_VALUE;
        if (!DuplicateHandle(
                GetCurrentProcess(), root_handle.get(), GetCurrentProcess(),
                &duplicate, 0, FALSE, DUPLICATE_SAME_ACCESS)) {
            return PlatformResult<ScopedHandle>::failure(
                map_win_error(GetLastError(), "Project root handle duplication failed."));
        }
        return PlatformResult<ScopedHandle>::success(ScopedHandle(duplicate));
    }

    /// Opens every parent segment relative to the preceding verified directory handle.
    [[nodiscard]] PlatformResult<ParentAndName> open_parent(const ProjectPath& path) const {
        const std::string& value = path.value();
        auto root_copy = duplicate_root();
        if (!root_copy) {
            return PlatformResult<ParentAndName>::failure(root_copy.error());
        }
        ScopedHandle current = std::move(root_copy).value();
        std::vector<ScopedHandle> ancestors;

        std::size_t segment_start = 0;
        std::size_t separator = value.find('/');
        while (separator != std::string::npos) {
            const std::string_view segment(value.data() + segment_start, separator - segment_start);
            const auto wide_segment = to_wide(segment);
            if (!wide_segment) {
                return PlatformResult<ParentAndName>::failure(wide_segment.error());
            }

            auto next = open_child(
                current.get(),
                wide_segment.value(),
                FILE_READ_ATTRIBUTES | FILE_LIST_DIRECTORY | FILE_TRAVERSE | FILE_ADD_FILE | FILE_ADD_SUBDIRECTORY | FILE_DELETE_CHILD | SYNCHRONIZE,
                kFileOpen,
                kFileDirectory | kFileOpenReparsePoint | kFileSynchronousIoNonAlert);
            if (!next) {
                return PlatformResult<ParentAndName>::failure(next.error());
            }
            const auto verified = verify_handle(next.value().get(), true);
            if (!verified) {
                return PlatformResult<ParentAndName>::failure(verified.error());
            }

            ancestors.push_back(std::move(current));
            current = std::move(next).value();
            segment_start = separator + 1U;
            separator = value.find('/', segment_start);
        }

        const std::string_view final_segment(value.data() + segment_start, value.size() - segment_start);
        const auto wide_name = to_wide(final_segment);
        if (!wide_name) {
            return PlatformResult<ParentAndName>::failure(wide_name.error());
        }

        return PlatformResult<ParentAndName>::success(
            ParentAndName{std::move(current), std::move(wide_name).value(), std::move(ancestors)});
    }

    /// Opens the target directory and keeps every ancestor pinned against rename/reparse replacement.
    [[nodiscard]] PlatformResult<OpenedDirectory> open_directory(const ProjectPath& path) const {
        auto parent = open_parent(path);
        if (!parent) {
            return PlatformResult<OpenedDirectory>::failure(parent.error());
        }

        auto directory = open_child(
            parent.value().parent.get(),
            parent.value().name,
            FILE_READ_ATTRIBUTES | FILE_LIST_DIRECTORY | FILE_TRAVERSE | FILE_ADD_FILE | FILE_ADD_SUBDIRECTORY | FILE_DELETE_CHILD | SYNCHRONIZE,
            kFileOpen,
            kFileDirectory | kFileOpenReparsePoint | kFileSynchronousIoNonAlert);
        if (!directory) {
            return PlatformResult<OpenedDirectory>::failure(directory.error());
        }

        const auto verified = verify_handle(directory.value().get(), true);
        if (!verified) {
            return PlatformResult<OpenedDirectory>::failure(verified.error());
        }

        auto parent_state = std::move(parent).value();
        auto ancestors = std::move(parent_state.ancestors);
        ancestors.push_back(std::move(parent_state.parent));
        return PlatformResult<OpenedDirectory>::success(
            OpenedDirectory{std::move(directory).value(), std::move(ancestors)});
    }
#else
    struct ParentAndName {
        ScopedFd parent;
        std::string name;
        std::vector<ScopedFd> ancestors;
    };
    struct OpenedDirectory {
        ScopedFd directory;
        std::vector<ScopedFd> ancestors;
    };
    ScopedFd root_fd;

    /// Opens each parent segment relative to the retained root descriptor without following symlinks.
    [[nodiscard]] PlatformResult<ParentAndName> open_parent(const ProjectPath& path) const {
        const std::string& value = path.value();
        const int root_copy = ::dup(root_fd.get());
        if (root_copy < 0) {
            return PlatformResult<ParentAndName>::failure(map_posix_error(errno, "Project root descriptor duplication failed."));
        }
        ScopedFd current(root_copy);
        std::vector<ScopedFd> ancestors;
        std::size_t start = 0;
        std::size_t separator = value.find('/');
        while (separator != std::string::npos) {
            const std::string segment = value.substr(start, separator - start);
            const int next = ::openat(current.get(), segment.c_str(),
                                      O_RDONLY | O_DIRECTORY | O_CLOEXEC | O_NOFOLLOW);
            if (next < 0) {
                return PlatformResult<ParentAndName>::failure(map_posix_error(errno, "Project path directory traversal failed."));
            }
            struct stat info{};
            if (::fstat(next, &info) != 0) {
                const int error = errno;
                (void)::close(next);
                return PlatformResult<ParentAndName>::failure(map_posix_error(error, "Project path component metadata query failed."));
            }
            if (!S_ISDIR(info.st_mode)) {
                (void)::close(next);
                return PlatformResult<ParentAndName>::failure(
                    map_posix_error(ENOTDIR, "Project path component is not a directory."));
            }
            ancestors.push_back(std::move(current));
            current.reset(next);
            start = separator + 1U;
            separator = value.find('/', start);
        }
        return PlatformResult<ParentAndName>::success(
            ParentAndName{std::move(current), value.substr(start), std::move(ancestors)});
    }

    /// Opens a directory while retaining all ancestor descriptors against path replacement.
    [[nodiscard]] PlatformResult<OpenedDirectory> open_directory(const ProjectPath& path) const {
        auto parent = open_parent(path);
        if (!parent) return PlatformResult<OpenedDirectory>::failure(parent.error());
        const int descriptor = ::openat(parent.value().parent.get(), parent.value().name.c_str(),
                                        O_RDONLY | O_DIRECTORY | O_CLOEXEC | O_NOFOLLOW);
        if (descriptor < 0) return PlatformResult<OpenedDirectory>::failure(map_posix_error(errno, "Project directory open failed."));
        auto state = std::move(parent).value();
        auto ancestors = std::move(state.ancestors);
        ancestors.push_back(std::move(state.parent));
        return PlatformResult<OpenedDirectory>::success(OpenedDirectory{ScopedFd(descriptor), std::move(ancestors)});
    }
#endif
};

SandboxedFileSystem::SandboxedFileSystem(std::unique_ptr<Impl> implementation)
    : implementation_(std::move(implementation)) {}

SandboxedFileSystem::~SandboxedFileSystem() = default;

PlatformResult<std::unique_ptr<SandboxedFileSystem>> SandboxedFileSystem::open(
    const std::filesystem::path& project_root) {
#ifdef _WIN32
    std::error_code filesystem_error;
    const auto canonical_root = std::filesystem::canonical(project_root, filesystem_error);
    if (filesystem_error) {
        return PlatformResult<std::unique_ptr<SandboxedFileSystem>>::failure(
            make_error(PlatformErrorCode::NotFound,
                       static_cast<std::uint32_t>(filesystem_error.value()),
                       "Authorized project root could not be resolved."));
    }

    const HANDLE root = CreateFileW(
        canonical_root.c_str(),
        FILE_READ_ATTRIBUTES | FILE_LIST_DIRECTORY | FILE_TRAVERSE | FILE_ADD_FILE | FILE_ADD_SUBDIRECTORY | FILE_DELETE_CHILD | SYNCHRONIZE,
        kShareNoDelete,
        nullptr,
        OPEN_EXISTING,
        FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT,
        nullptr);
    if (root == INVALID_HANDLE_VALUE) {
        return PlatformResult<std::unique_ptr<SandboxedFileSystem>>::failure(
            map_win_error(GetLastError(), "Authorized project root could not be opened."));
    }

    auto implementation = std::make_unique<Impl>();
    implementation->root_handle.reset(root);
    const auto verified_root = implementation->verify_handle(root, true);
    if (!verified_root) {
        return PlatformResult<std::unique_ptr<SandboxedFileSystem>>::failure(verified_root.error());
    }

    const HMODULE native_module = GetModuleHandleW(L"ntdll.dll");
    if (native_module == nullptr) {
        return PlatformResult<std::unique_ptr<SandboxedFileSystem>>::failure(
            map_win_error(GetLastError(), "Windows native file API is unavailable."));
    }
    const FARPROC native_entry = GetProcAddress(native_module, "NtCreateFile");
    static_assert(sizeof(native_entry) == sizeof(implementation->nt_create_file));
    // FARPROC and native API function pointers share the Windows ABI representation.
    std::memcpy(&implementation->nt_create_file, &native_entry, sizeof(native_entry));
    if (implementation->nt_create_file == nullptr) {
        return PlatformResult<std::unique_ptr<SandboxedFileSystem>>::failure(
            map_win_error(GetLastError(), "Windows native relative file API is unavailable."));
    }

    auto filesystem = std::unique_ptr<SandboxedFileSystem>(
        new SandboxedFileSystem(std::move(implementation)));
    return PlatformResult<std::unique_ptr<SandboxedFileSystem>>::success(std::move(filesystem));
#else
    std::error_code filesystem_error;
    const auto canonical_root = std::filesystem::canonical(project_root, filesystem_error);
    if (filesystem_error) {
        return PlatformResult<std::unique_ptr<SandboxedFileSystem>>::failure(
            make_error(PlatformErrorCode::NotFound, static_cast<std::uint32_t>(filesystem_error.value()),
                       "Authorized project root could not be resolved."));
    }
    const int root = ::open(canonical_root.c_str(), O_RDONLY | O_DIRECTORY | O_CLOEXEC | O_NOFOLLOW);
    if (root < 0) {
        return PlatformResult<std::unique_ptr<SandboxedFileSystem>>::failure(
            map_posix_error(errno, "Authorized project root could not be opened."));
    }
    struct stat root_info{};
    if (::fstat(root, &root_info) != 0 || !S_ISDIR(root_info.st_mode)) {
        const int error = errno == 0 ? ENOTDIR : errno;
        (void)::close(root);
        return PlatformResult<std::unique_ptr<SandboxedFileSystem>>::failure(
            map_posix_error(error, "Authorized project root is not a directory."));
    }
    auto implementation = std::make_unique<Impl>();
    implementation->root_fd.reset(root);
    auto filesystem = std::unique_ptr<SandboxedFileSystem>(
        new SandboxedFileSystem(std::move(implementation)));
    return PlatformResult<std::unique_ptr<SandboxedFileSystem>>::success(std::move(filesystem));
#endif
}

PlatformResult<std::vector<std::uint8_t>> SandboxedFileSystem::read_file(
    const ProjectPath& path,
    const std::uint64_t max_bytes) const {
#ifdef _WIN32
    auto parent = implementation_->open_parent(path);
    if (!parent) {
        return PlatformResult<std::vector<std::uint8_t>>::failure(parent.error());
    }

    auto file = implementation_->open_child(
        parent.value().parent.get(),
        parent.value().name,
        FILE_READ_DATA | FILE_READ_ATTRIBUTES | SYNCHRONIZE,
        kFileOpen,
        kFileNonDirectory | kFileOpenReparsePoint | kFileSynchronousIoNonAlert,
        FILE_SHARE_READ);
    if (!file) {
        return PlatformResult<std::vector<std::uint8_t>>::failure(file.error());
    }
    const auto verified = implementation_->verify_regular_file(file.value().get());
    if (!verified) {
        return PlatformResult<std::vector<std::uint8_t>>::failure(verified.error());
    }

    LARGE_INTEGER file_size{};
    if (!GetFileSizeEx(file.value().get(), &file_size) || file_size.QuadPart < 0) {
        return PlatformResult<std::vector<std::uint8_t>>::failure(
            map_win_error(GetLastError(), "File size query failed."));
    }
    const auto unsigned_size = static_cast<std::uint64_t>(file_size.QuadPart);
    if (unsigned_size > max_bytes || unsigned_size > std::numeric_limits<std::size_t>::max()) {
        return PlatformResult<std::vector<std::uint8_t>>::failure(
            make_error(PlatformErrorCode::ResourceExhausted, ERROR_FILE_TOO_LARGE,
                       "File exceeds the caller-provided read limit."));
    }

    std::vector<std::uint8_t> output(static_cast<std::size_t>(unsigned_size));
    std::size_t offset = 0;
    while (offset < output.size()) {
        const DWORD chunk = static_cast<DWORD>(
            std::min<std::size_t>(output.size() - offset, std::numeric_limits<DWORD>::max()));
        DWORD read = 0;
        if (!ReadFile(file.value().get(), output.data() + offset, chunk, &read, nullptr)) {
            return PlatformResult<std::vector<std::uint8_t>>::failure(
                map_win_error(GetLastError(), "File read failed."));
        }
        if (read == 0) {
            return PlatformResult<std::vector<std::uint8_t>>::failure(
                make_error(PlatformErrorCode::IoError, ERROR_HANDLE_EOF,
                           "File ended before the reported size was read."));
        }
        offset += read;
    }

    return PlatformResult<std::vector<std::uint8_t>>::success(std::move(output));
#else
    auto parent = implementation_->open_parent(path);
    if (!parent) return PlatformResult<std::vector<std::uint8_t>>::failure(parent.error());
    const int descriptor = ::openat(parent.value().parent.get(), parent.value().name.c_str(),
                                    O_RDONLY | O_CLOEXEC | O_NOFOLLOW | O_NONBLOCK);
    if (descriptor < 0) return PlatformResult<std::vector<std::uint8_t>>::failure(map_posix_error(errno, "Project file open failed."));
    ScopedFd file(descriptor);
    const auto verified = verify_posix_regular_file(file.get());
    if (!verified) return PlatformResult<std::vector<std::uint8_t>>::failure(verified.error());
    if (verified.value().st_size < 0) {
        return PlatformResult<std::vector<std::uint8_t>>::failure(
            make_error(PlatformErrorCode::IoError, EIO, "File size is invalid."));
    }
    const auto size = static_cast<std::uint64_t>(verified.value().st_size);
    if (size > max_bytes || size > std::numeric_limits<std::size_t>::max()) {
        return PlatformResult<std::vector<std::uint8_t>>::failure(
            make_error(PlatformErrorCode::ResourceExhausted, EFBIG, "File exceeds the caller-provided read limit."));
    }
    std::vector<std::uint8_t> output(static_cast<std::size_t>(size));
    std::size_t offset = 0;
    while (offset < output.size()) {
        const ssize_t count = ::read(file.get(), output.data() + offset, output.size() - offset);
        if (count < 0) {
            if (errno == EINTR) continue;
            return PlatformResult<std::vector<std::uint8_t>>::failure(map_posix_error(errno, "File read failed."));
        }
        if (count == 0) {
            return PlatformResult<std::vector<std::uint8_t>>::failure(
                make_error(PlatformErrorCode::IoError, EIO, "File ended before the reported size was read."));
        }
        offset += static_cast<std::size_t>(count);
    }
    return PlatformResult<std::vector<std::uint8_t>>::success(std::move(output));
#endif
}

PlatformResult<void> SandboxedFileSystem::write_file_atomic(
    const ProjectPath& path,
    const std::span<const std::uint8_t> bytes,
    const std::uint64_t max_file_bytes) {
#ifdef _WIN32
    if (static_cast<std::uint64_t>(bytes.size()) > max_file_bytes) {
        return PlatformResult<void>::failure(
            make_error(PlatformErrorCode::ResourceExhausted, ERROR_FILE_TOO_LARGE,
                       "Atomic replacement would exceed the configured file size limit."));
    }
    auto parent = implementation_->open_parent(path);
    if (!parent) {
        return PlatformResult<void>::failure(parent.error());
    }

    const std::string temporary_name = ".forge-tmp-" + forge::core::Uuid::generate_v7().to_string();
    const auto wide_temporary_name = to_wide(temporary_name);
    if (!wide_temporary_name) {
        return PlatformResult<void>::failure(wide_temporary_name.error());
    }

    auto temporary = implementation_->open_child(
        parent.value().parent.get(),
        wide_temporary_name.value(),
        FILE_WRITE_DATA | FILE_READ_ATTRIBUTES | DELETE | SYNCHRONIZE,
        kFileCreate,
        kFileNonDirectory | kFileOpenReparsePoint | kFileSynchronousIoNonAlert,
        FILE_SHARE_READ);
    if (!temporary) {
        return PlatformResult<void>::failure(temporary.error());
    }
    const auto verified = implementation_->verify_regular_file(temporary.value().get());
    if (!verified) {
        return verified;
    }

    const auto written = write_all(temporary.value().get(), bytes);
    if (!written) {
        discard_temporary_file(temporary.value().get());
        return written;
    }
    if (!FlushFileBuffers(temporary.value().get())) {
        const auto error = map_win_error(GetLastError(), "Temporary file flush failed.");
        discard_temporary_file(temporary.value().get());
        return PlatformResult<void>::failure(error);
    }

    // Win32 SetFileInformationByHandle rejects non-null RootDirectory on supported systems.
    // Keep the entire ancestor chain pinned without FILE_SHARE_DELETE and rename to the handle's
    // canonical extended-length path; the pinned directory cannot be swapped for a reparse point.
    const auto parent_path = final_path_from_handle(parent.value().parent.get());
    if (!parent_path) {
        const auto error = parent_path.error();
        discard_temporary_file(temporary.value().get());
        return PlatformResult<void>::failure(error);
    }
    std::wstring destination_path = parent_path.value();
    if (destination_path.empty() ||
        (destination_path.back() != L'\\' && destination_path.back() != L'/')) {
        destination_path.push_back(L'\\');
    }
    destination_path.append(parent.value().name);

    const std::size_t destination_bytes = destination_path.size() * sizeof(wchar_t);
    if (destination_bytes > std::numeric_limits<DWORD>::max()) {
        discard_temporary_file(temporary.value().get());
        return PlatformResult<void>::failure(
            make_error(PlatformErrorCode::ResourceExhausted, ERROR_BUFFER_OVERFLOW,
                       "Atomic destination path exceeds the native rename limit."));
    }

    const std::size_t rename_bytes = sizeof(FILE_RENAME_INFO) + destination_bytes;
    std::vector<std::uint8_t> rename_buffer(rename_bytes);
    auto* rename_info = reinterpret_cast<FILE_RENAME_INFO*>(rename_buffer.data());
    rename_info->ReplaceIfExists = TRUE;
    rename_info->RootDirectory = nullptr;
    rename_info->FileNameLength = static_cast<DWORD>(destination_bytes);
    std::memcpy(rename_info->FileName, destination_path.data(), destination_bytes);

    if (!SetFileInformationByHandle(
            temporary.value().get(),
            FileRenameInfo,
            rename_info,
            static_cast<DWORD>(rename_bytes))) {
        const auto error = map_win_error(GetLastError(), "Atomic file replacement failed.");
        discard_temporary_file(temporary.value().get());
        return PlatformResult<void>::failure(error);
    }

    return PlatformResult<void>::success();
#else
    if (static_cast<std::uint64_t>(bytes.size()) > max_file_bytes) {
        return PlatformResult<void>::failure(
            make_error(PlatformErrorCode::ResourceExhausted, EFBIG, "Atomic replacement exceeds the configured file size limit."));
    }
    auto parent = implementation_->open_parent(path);
    if (!parent) return PlatformResult<void>::failure(parent.error());
    const std::string temporary_name = ".forge-tmp-" + forge::core::Uuid::generate_v7().to_string();
    const int descriptor = ::openat(parent.value().parent.get(), temporary_name.c_str(),
                                     O_WRONLY | O_CREAT | O_EXCL | O_CLOEXEC | O_NOFOLLOW, 0600);
    if (descriptor < 0) return PlatformResult<void>::failure(map_posix_error(errno, "Atomic temporary file creation failed."));
    ScopedFd temporary(descriptor);
    const auto written = write_all_posix(temporary.get(), bytes);
    if (!written) {
        (void)::unlinkat(parent.value().parent.get(), temporary_name.c_str(), 0);
        return written;
    }
    if (::fsync(temporary.get()) != 0) {
        auto error = map_posix_error(errno, "Atomic temporary file flush failed.");
        (void)::unlinkat(parent.value().parent.get(), temporary_name.c_str(), 0);
        return PlatformResult<void>::failure(std::move(error));
    }
    if (::renameat(parent.value().parent.get(), temporary_name.c_str(),
                   parent.value().parent.get(), parent.value().name.c_str()) != 0) {
        const auto error = map_posix_error(errno, "Atomic file replacement failed.");
        (void)::unlinkat(parent.value().parent.get(), temporary_name.c_str(), 0);
        return PlatformResult<void>::failure(error);
    }
    if (::fsync(parent.value().parent.get()) != 0) {
        auto error = map_posix_error(errno, "Atomic replacement directory flush failed.");
        error.state_may_have_changed = true;
        return PlatformResult<void>::failure(std::move(error));
    }
    return PlatformResult<void>::success();
#endif
}

PlatformResult<void> SandboxedFileSystem::append_file_durable(
    const ProjectPath& path,
    const std::span<const std::uint8_t> bytes,
    const std::uint64_t max_file_bytes) {
#ifdef _WIN32
    auto parent = implementation_->open_parent(path);
    if (!parent) {
        return PlatformResult<void>::failure(parent.error());
    }

    auto file = implementation_->open_child(
        parent.value().parent.get(),
        parent.value().name,
        FILE_APPEND_DATA | FILE_READ_ATTRIBUTES | SYNCHRONIZE,
        kFileOpenIf,
        kFileNonDirectory | kFileOpenReparsePoint | kFileSynchronousIoNonAlert,
        FILE_SHARE_READ);
    if (!file) {
        return PlatformResult<void>::failure(file.error());
    }
    const auto verified = implementation_->verify_regular_file(file.value().get());
    if (!verified) {
        return verified;
    }

    LARGE_INTEGER current_size{};
    if (!GetFileSizeEx(file.value().get(), &current_size) || current_size.QuadPart < 0) {
        return PlatformResult<void>::failure(
            map_win_error(GetLastError(), "Append target size query failed."));
    }
    const std::uint64_t current_bytes = static_cast<std::uint64_t>(current_size.QuadPart);
    const std::uint64_t append_bytes = static_cast<std::uint64_t>(bytes.size());
    if (current_bytes > max_file_bytes || append_bytes > max_file_bytes - current_bytes) {
        return PlatformResult<void>::failure(
            make_error(PlatformErrorCode::ResourceExhausted, ERROR_FILE_TOO_LARGE,
                       "Durable append would exceed the configured file size limit."));
    }

    const auto written = write_all(file.value().get(), bytes);
    if (!written) {
        return written;
    }
    if (!FlushFileBuffers(file.value().get())) {
        auto error = map_win_error(GetLastError(), "Durable append flush failed.");
        error.state_may_have_changed = !bytes.empty();
        return PlatformResult<void>::failure(std::move(error));
    }
    return PlatformResult<void>::success();
#else
    auto parent = implementation_->open_parent(path);
    if (!parent) return PlatformResult<void>::failure(parent.error());
    const int descriptor = ::openat(parent.value().parent.get(), parent.value().name.c_str(),
                                    O_WRONLY | O_APPEND | O_CREAT | O_CLOEXEC | O_NOFOLLOW | O_NONBLOCK, 0600);
    if (descriptor < 0) return PlatformResult<void>::failure(map_posix_error(errno, "Append target open failed."));
    ScopedFd file(descriptor);
    const auto verified = verify_posix_regular_file(file.get());
    if (!verified) return PlatformResult<void>::failure(verified.error());
    if (verified.value().st_size < 0) {
        return PlatformResult<void>::failure(make_error(PlatformErrorCode::IoError, EIO, "Append target size is invalid."));
    }
    const auto current = static_cast<std::uint64_t>(verified.value().st_size);
    const auto append_size = static_cast<std::uint64_t>(bytes.size());
    if (current > max_file_bytes || append_size > max_file_bytes - current) {
        return PlatformResult<void>::failure(
            make_error(PlatformErrorCode::ResourceExhausted, EFBIG, "Durable append exceeds the configured file size limit."));
    }
    const auto written = write_all_posix(file.get(), bytes);
    if (!written) return written;
    if (::fsync(file.get()) != 0) {
        auto error = map_posix_error(errno, "Durable append flush failed.");
        error.state_may_have_changed = !bytes.empty();
        return PlatformResult<void>::failure(std::move(error));
    }
    // Flush the parent as well because O_CREAT may have introduced a new directory entry.
    if (::fsync(parent.value().parent.get()) != 0) {
        auto error = map_posix_error(errno, "Durable append directory flush failed.");
        error.state_may_have_changed = true;
        return PlatformResult<void>::failure(std::move(error));
    }
    return PlatformResult<void>::success();
#endif
}

PlatformResult<bool> SandboxedFileSystem::exists(const ProjectPath& path) const {
#ifdef _WIN32
    auto parent = implementation_->open_parent(path);
    if (!parent) {
        if (parent.error().code == PlatformErrorCode::NotFound) {
            return PlatformResult<bool>::success(false);
        }
        return PlatformResult<bool>::failure(parent.error());
    }

    auto file = implementation_->open_child(
        parent.value().parent.get(),
        parent.value().name,
        FILE_READ_ATTRIBUTES | SYNCHRONIZE,
        kFileOpen,
        kFileOpenReparsePoint | kFileSynchronousIoNonAlert);
    if (!file) {
        if (file.error().code == PlatformErrorCode::NotFound) {
            return PlatformResult<bool>::success(false);
        }
        return PlatformResult<bool>::failure(file.error());
    }
    const auto verified = implementation_->verify_handle(file.value().get(), false);
    if (!verified) {
        return PlatformResult<bool>::failure(verified.error());
    }
    return PlatformResult<bool>::success(true);
#else
    auto parent = implementation_->open_parent(path);
    if (!parent) {
        if (parent.error().code == PlatformErrorCode::NotFound) return PlatformResult<bool>::success(false);
        return PlatformResult<bool>::failure(parent.error());
    }
    struct stat info{};
    if (::fstatat(parent.value().parent.get(), parent.value().name.c_str(), &info, AT_SYMLINK_NOFOLLOW) != 0) {
        if (errno == ENOENT) return PlatformResult<bool>::success(false);
        return PlatformResult<bool>::failure(map_posix_error(errno, "Project path existence query failed."));
    }
    if (S_ISLNK(info.st_mode)) {
        return PlatformResult<bool>::failure(make_error(PlatformErrorCode::InvalidPath, ELOOP, "Symlinks are not permitted inside the project root."));
    }
    if (!S_ISREG(info.st_mode) && !S_ISDIR(info.st_mode)) {
        return PlatformResult<bool>::failure(make_error(PlatformErrorCode::InvalidPath, EINVAL, "Project path is not a regular file or directory."));
    }
    return PlatformResult<bool>::success(true);
#endif
}

PlatformResult<void> SandboxedFileSystem::create_directory(const ProjectPath& path) {
#ifdef _WIN32
    auto parent = implementation_->open_parent(path);
    if (!parent) {
        return PlatformResult<void>::failure(parent.error());
    }

    auto directory = implementation_->open_child(
        parent.value().parent.get(),
        parent.value().name,
        FILE_READ_ATTRIBUTES | FILE_LIST_DIRECTORY | SYNCHRONIZE,
        kFileCreate,
        kFileDirectory | kFileOpenReparsePoint | kFileSynchronousIoNonAlert);
    if (!directory) {
        return PlatformResult<void>::failure(directory.error());
    }
    return implementation_->verify_handle(directory.value().get(), true);
#else
    auto parent = implementation_->open_parent(path);
    if (!parent) return PlatformResult<void>::failure(parent.error());
    if (::mkdirat(parent.value().parent.get(), parent.value().name.c_str(), 0700) != 0) {
        return PlatformResult<void>::failure(map_posix_error(errno, "Project directory creation failed."));
    }
    const int descriptor = ::openat(parent.value().parent.get(), parent.value().name.c_str(),
                                    O_RDONLY | O_DIRECTORY | O_CLOEXEC | O_NOFOLLOW);
    if (descriptor < 0) {
        auto error = map_posix_error(errno, "Created project directory could not be reopened.");
        error.state_may_have_changed = true;
        return PlatformResult<void>::failure(std::move(error));
    }
    ScopedFd directory(descriptor);
    if (::fsync(parent.value().parent.get()) != 0) {
        auto error = map_posix_error(errno, "Project directory parent flush failed.");
        error.state_may_have_changed = true;
        return PlatformResult<void>::failure(std::move(error));
    }
    return PlatformResult<void>::success();
#endif
}

PlatformResult<void> SandboxedFileSystem::remove_file(const ProjectPath& path) {
#ifdef _WIN32
    auto parent = implementation_->open_parent(path);
    if (!parent) {
        return PlatformResult<void>::failure(parent.error());
    }

    auto file = implementation_->open_child(
        parent.value().parent.get(),
        parent.value().name,
        DELETE | FILE_READ_ATTRIBUTES | SYNCHRONIZE,
        kFileOpen,
        kFileNonDirectory | kFileOpenReparsePoint | kFileSynchronousIoNonAlert);
    if (!file) {
        return PlatformResult<void>::failure(file.error());
    }
    const auto verified = implementation_->verify_regular_file(file.value().get());
    if (!verified) {
        return verified;
    }

    FILE_DISPOSITION_INFO disposition{};
    disposition.DeleteFile = TRUE;
    if (!SetFileInformationByHandle(
            file.value().get(), FileDispositionInfo, &disposition, static_cast<DWORD>(sizeof(disposition)))) {
        return PlatformResult<void>::failure(
            map_win_error(GetLastError(), "File removal failed."));
    }
    return PlatformResult<void>::success();
#else
    auto parent = implementation_->open_parent(path);
    if (!parent) return PlatformResult<void>::failure(parent.error());
    struct stat info{};
    if (::fstatat(parent.value().parent.get(), parent.value().name.c_str(), &info, AT_SYMLINK_NOFOLLOW) != 0) {
        return PlatformResult<void>::failure(map_posix_error(errno, "File removal target query failed."));
    }
    if (!S_ISREG(info.st_mode)) {
        return PlatformResult<void>::failure(make_error(PlatformErrorCode::InvalidPath, EINVAL, "Only regular files can be removed."));
    }
    if (info.st_nlink > 1) {
        return PlatformResult<void>::failure(make_error(PlatformErrorCode::AccessDenied, EACCES, "Files with hard-link aliases cannot be removed."));
    }
    if (::unlinkat(parent.value().parent.get(), parent.value().name.c_str(), 0) != 0) {
        return PlatformResult<void>::failure(map_posix_error(errno, "Project file removal failed."));
    }
    if (::fsync(parent.value().parent.get()) != 0) {
        auto error = map_posix_error(errno, "File removal directory flush failed.");
        error.state_may_have_changed = true;
        return PlatformResult<void>::failure(std::move(error));
    }
    return PlatformResult<void>::success();
#endif
}

PlatformResult<std::vector<FileEntry>> SandboxedFileSystem::enumerate_directory(
    const ProjectPath& path,
    const std::size_t max_entries) const {
#ifdef _WIN32
    auto directory = implementation_->open_directory(path);
    if (!directory) {
        return PlatformResult<std::vector<FileEntry>>::failure(directory.error());
    }

    std::vector<FileEntry> entries;
    std::vector<std::uint8_t> buffer(64U * 1024U);
    for (;;) {
        if (!GetFileInformationByHandleEx(
                directory.value().directory.get(),
                FileIdBothDirectoryInfo,
                buffer.data(),
                static_cast<DWORD>(buffer.size()))) {
            const DWORD error = GetLastError();
            if (error == ERROR_NO_MORE_FILES) {
                break;
            }
            return PlatformResult<std::vector<FileEntry>>::failure(
                map_win_error(error, "Directory enumeration failed."));
        }

        auto* current = reinterpret_cast<FILE_ID_BOTH_DIR_INFO*>(buffer.data());
        for (;;) {
            const std::wstring_view wide_name(
                current->FileName,
                current->FileNameLength / sizeof(wchar_t));
            const bool dot_entry = wide_name == L"." || wide_name == L"..";
            const bool reparse = (current->FileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0;
            if (!dot_entry && !reparse) {
                if (entries.size() >= max_entries) {
                    return PlatformResult<std::vector<FileEntry>>::failure(
                        make_error(PlatformErrorCode::ResourceExhausted, ERROR_MORE_DATA,
                                   "Directory contains more entries than the caller's limit."));
                }

                const auto utf8_name = to_utf8(wide_name);
                if (!utf8_name) {
                    return PlatformResult<std::vector<FileEntry>>::failure(utf8_name.error());
                }
                std::string relative_name = path.value();
                relative_name.push_back('/');
                relative_name.append(utf8_name.value());
                const auto parsed = ProjectPath::parse(relative_name);
                if (!parsed) {
                    return PlatformResult<std::vector<FileEntry>>::failure(
                        make_error(PlatformErrorCode::InvalidPath, 0,
                                   "Directory entry cannot be represented as a project path."));
                }

                const FileEntryKind kind =
                    (current->FileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0
                        ? FileEntryKind::Directory
                        : FileEntryKind::RegularFile;
                const std::uint64_t size = current->EndOfFile.QuadPart > 0
                    ? static_cast<std::uint64_t>(current->EndOfFile.QuadPart)
                    : 0;
                entries.push_back(FileEntry{*parsed.path, kind, size});
            }

            if (current->NextEntryOffset == 0) {
                break;
            }
            current = reinterpret_cast<FILE_ID_BOTH_DIR_INFO*>(
                reinterpret_cast<std::uint8_t*>(current) + current->NextEntryOffset);
        }
    }

    return PlatformResult<std::vector<FileEntry>>::success(std::move(entries));
#else
    auto opened = implementation_->open_directory(path);
    if (!opened) return PlatformResult<std::vector<FileEntry>>::failure(opened.error());
    const int duplicate = ::dup(opened.value().directory.get());
    if (duplicate < 0) return PlatformResult<std::vector<FileEntry>>::failure(map_posix_error(errno, "Directory descriptor duplication failed."));
    DIR* stream = ::fdopendir(duplicate);
    if (stream == nullptr) {
        const int error = errno;
        (void)::close(duplicate);
        return PlatformResult<std::vector<FileEntry>>::failure(map_posix_error(error, "Directory enumeration could not start."));
    }
    std::vector<FileEntry> entries;
    int read_error = 0;
    for (;;) {
        errno = 0;
        dirent* item = ::readdir(stream);
        if (item == nullptr) {
            read_error = errno;
            break;
        }
        const std::string_view name(item->d_name);
        if (name == "." || name == "..") continue;
        struct stat info{};
        if (::fstatat(opened.value().directory.get(), item->d_name, &info, AT_SYMLINK_NOFOLLOW) != 0) {
            if (errno == ENOENT) continue;
            const int error = errno;
            (void)::closedir(stream);
            return PlatformResult<std::vector<FileEntry>>::failure(map_posix_error(error, "Directory entry metadata query failed."));
        }
        if (S_ISLNK(info.st_mode) || (!S_ISREG(info.st_mode) && !S_ISDIR(info.st_mode))) continue;
        if (entries.size() >= max_entries) {
            (void)::closedir(stream);
            return PlatformResult<std::vector<FileEntry>>::failure(
                make_error(PlatformErrorCode::ResourceExhausted, EOVERFLOW, "Directory contains more entries than the caller's limit."));
        }
        std::string relative = path.value();
        relative.push_back('/');
        relative.append(name);
        const auto parsed = ProjectPath::parse(relative);
        if (!parsed) {
            (void)::closedir(stream);
            return PlatformResult<std::vector<FileEntry>>::failure(
                make_error(PlatformErrorCode::InvalidPath, EINVAL, "Directory entry cannot be represented as a project path."));
        }
        entries.push_back(FileEntry{
            *parsed.path,
            S_ISDIR(info.st_mode) ? FileEntryKind::Directory : FileEntryKind::RegularFile,
            info.st_size > 0 ? static_cast<std::uint64_t>(info.st_size) : 0U});
    }
    (void)::closedir(stream);
    if (read_error != 0) return PlatformResult<std::vector<FileEntry>>::failure(map_posix_error(read_error, "Directory enumeration failed."));
    return PlatformResult<std::vector<FileEntry>>::success(std::move(entries));
#endif
}

} // namespace forge::platform::host
