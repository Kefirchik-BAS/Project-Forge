#include <forge/abi/forge_abi.h>
#include <forge/abi/abi_mapping.hpp>
#include <forge/core/uuid.hpp>
#include <forge/engine_host/engine_host.hpp>
#include <forge/platform/host/sandboxed_file_system.hpp>
#include <forge/platform/project_path.hpp>

#include <algorithm>
#include <atomic>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <filesystem>
#include <memory>
#include <mutex>
#include <new>
#include <string>
#include <string_view>
#include <unordered_map>

namespace {

/// Stores the last ABI error independently for each calling thread.
struct ThreadDiagnosticState {
    std::string message;
    ForgeUuid diagnostic_id{};
    bool has_error{false};
};

thread_local ThreadDiagnosticState thread_diagnostic_state;

/// Owns the root-scoped filesystem and recovered EngineHost for one public ABI session.
struct EngineSession {
    std::unique_ptr<forge::platform::host::SandboxedFileSystem> filesystem;
    std::unique_ptr<forge::engine_host::EngineHost> host;
    std::atomic<std::uint32_t> state{FORGE_ENGINE_STATE_INITIALIZING};
};

std::mutex session_mutex;
std::unordered_map<ForgeEngineHandle, std::shared_ptr<EngineSession>> sessions;
std::atomic<std::uint64_t> next_engine_handle{1};
bool initialization_in_progress{false};

/// Converts a Core UUIDv7 value into the fixed-width public ABI representation.
[[nodiscard]] ForgeUuid make_diagnostic_id() noexcept {
    ForgeUuid identifier{};
    const forge::core::Uuid generated = forge::core::Uuid::generate_v7();
    std::copy(generated.bytes().begin(), generated.bytes().end(), identifier.bytes);
    return identifier;
}

/// Records a safe diagnostic message and identifier for the current thread.
void set_thread_error(const std::string_view message) noexcept {
    try {
        thread_diagnostic_state.message.assign(message);
    } catch (...) {
        thread_diagnostic_state.message.clear();
    }
    thread_diagnostic_state.diagnostic_id = make_diagnostic_id();
    thread_diagnostic_state.has_error = true;
}

/// Maps a platform-neutral filesystem error to the stable public ABI result code.
[[nodiscard]] ForgeResult map_platform_error(const forge::platform::PlatformErrorCode code) noexcept {
    using forge::platform::PlatformErrorCode;
    switch (code) {
        case PlatformErrorCode::InvalidPath:
            return FORGE_INVALID_ARGUMENT;
        case PlatformErrorCode::AccessDenied:
            return FORGE_PERMISSION_DENIED;
        case PlatformErrorCode::NotFound:
            return FORGE_NOT_FOUND;
        case PlatformErrorCode::AlreadyExists:
        case PlatformErrorCode::SharingViolation:
            return FORGE_CONFLICT;
        case PlatformErrorCode::OperationCancelled:
            return FORGE_CANCELLED;
        case PlatformErrorCode::Timeout:
            return FORGE_TIMEOUT;
        case PlatformErrorCode::UnsupportedCapability:
            return FORGE_UNSUPPORTED;
        case PlatformErrorCode::ResourceExhausted:
            return FORGE_RESOURCE_EXHAUSTED;
        case PlatformErrorCode::InvalidState:
            return FORGE_INVALID_STATE;
        case PlatformErrorCode::DeviceUnavailable:
        case PlatformErrorCode::IoError:
        default:
            return FORGE_IO_ERROR;
    }
}

/// Resets the process-wide initialization guard on every early return.
class InitializationGuard {
public:
    /// Marks initialization as active while the filesystem and host are constructed.
    InitializationGuard() = default;

    /// Releases the initialization guard unless the caller committed a session.
    ~InitializationGuard() {
        if (active_) {
            std::lock_guard lock(session_mutex);
            initialization_in_progress = false;
        }
    }

    /// Transfers responsibility for clearing the guard to the successful session insertion.
    void release() noexcept {
        active_ = false;
    }

private:
    bool active_{true};
};

/// Finds one session without exposing internal ownership or retaining a raw pointer.
[[nodiscard]] std::shared_ptr<EngineSession> find_session(const ForgeEngineHandle handle) {
    std::lock_guard lock(session_mutex);
    const auto found = sessions.find(handle);
    return found == sessions.end() ? std::shared_ptr<EngineSession>{} : found->second;
}

} // namespace

/// Returns the ABI and engine version without requiring an initialized Engine session.
extern "C" ForgeResult FORGE_CALL Forge_GetApiVersion(ForgeApiVersion* out_version) {
    if (out_version == nullptr) {
        set_thread_error("Forge_GetApiVersion: out_version is null.");
        return FORGE_INVALID_ARGUMENT;
    }

    const std::uint32_t caller_size = out_version->struct_size;
    if (caller_size < static_cast<std::uint32_t>(sizeof(ForgeApiVersion))) {
        set_thread_error("Forge_GetApiVersion: output structure is smaller than ForgeApiVersion.");
        return FORGE_BUFFER_TOO_SMALL;
    }

    const ForgeApiVersion version{
        static_cast<std::uint32_t>(sizeof(ForgeApiVersion)),
        1,
        0,
        FORGE_ENGINE_VERSION_MAJOR,
        FORGE_ENGINE_VERSION_MINOR,
        FORGE_ENGINE_VERSION_PATCH
    };
    *out_version = version;
    return FORGE_OK;
}

/// Copies the calling thread's last error text into a caller-owned UTF-8 buffer.
extern "C" ForgeResult FORGE_CALL Forge_GetLastError(
    char* buffer_utf8,
    const std::uint64_t capacity_bytes,
    std::uint64_t* out_required_bytes) {
    if (out_required_bytes == nullptr) {
        set_thread_error("Forge_GetLastError: out_required_bytes is null.");
        return FORGE_INVALID_ARGUMENT;
    }
    if (buffer_utf8 == nullptr && capacity_bytes != 0) {
        set_thread_error("Forge_GetLastError: a null buffer requires zero capacity.");
        return FORGE_INVALID_ARGUMENT;
    }

    const std::uint64_t required_bytes =
        static_cast<std::uint64_t>(thread_diagnostic_state.message.size()) + 1U;
    *out_required_bytes = required_bytes;
    if (buffer_utf8 == nullptr || capacity_bytes < required_bytes) {
        if (buffer_utf8 != nullptr && capacity_bytes > 0) {
            buffer_utf8[0] = '\0';
        }
        // A size query or small caller buffer must not replace the stored error.
        return FORGE_BUFFER_TOO_SMALL;
    }

    std::memcpy(
        buffer_utf8,
        thread_diagnostic_state.message.c_str(),
        static_cast<std::size_t>(required_bytes));
    return FORGE_OK;
}

/// Returns the diagnostic UUID associated with the calling thread's last error.
extern "C" ForgeResult FORGE_CALL Forge_GetDiagnosticId(ForgeUuid* out_diagnostic_id) {
    if (out_diagnostic_id == nullptr) {
        set_thread_error("Forge_GetDiagnosticId: out_diagnostic_id is null.");
        return FORGE_INVALID_ARGUMENT;
    }
    if (!thread_diagnostic_state.has_error) {
        return FORGE_NOT_FOUND;
    }
    *out_diagnostic_id = thread_diagnostic_state.diagnostic_id;
    return FORGE_OK;
}

/// Creates one root-scoped filesystem and starts EngineHost only after journal recovery succeeds.
extern "C" ForgeResult FORGE_CALL Forge_Initialize(
    const ForgeHostConfig* config,
    ForgeEngineHandle* out_engine) {
    if (out_engine == nullptr) {
        set_thread_error("Forge_Initialize: out_engine is null.");
        return FORGE_INVALID_ARGUMENT;
    }
    *out_engine = 0;
    if (config == nullptr) {
        set_thread_error("Forge_Initialize: config is null.");
        return FORGE_INVALID_ARGUMENT;
    }
    if (config->struct_size < static_cast<std::uint32_t>(sizeof(ForgeHostConfig))) {
        set_thread_error("Forge_Initialize: ForgeHostConfig is smaller than the ABI 1.0 structure.");
        return FORGE_BUFFER_TOO_SMALL;
    }
    if (config->flags != 0) {
        set_thread_error("Forge_Initialize: unknown host configuration flags are not supported.");
        return FORGE_INVALID_ARGUMENT;
    }
    if (config->project_root_utf8 == nullptr || config->project_root_length == 0 ||
        config->project_root_length > 32768U) {
        set_thread_error("Forge_Initialize: project root must be a non-empty bounded UTF-8 path.");
        return FORGE_INVALID_ARGUMENT;
    }
    const std::string_view project_root(
        config->project_root_utf8, static_cast<std::size_t>(config->project_root_length));
    if (project_root.find('\0') != std::string_view::npos ||
        !forge::platform::detail::is_valid_utf8(project_root)) {
        set_thread_error("Forge_Initialize: project root contains an embedded NUL or invalid UTF-8.");
        return FORGE_INVALID_ARGUMENT;
    }
    if (config->diagnostics_path_length != 0) {
        set_thread_error("Forge_Initialize: a custom diagnostics path is not supported by this ABI slice.");
        return FORGE_UNSUPPORTED;
    }

    {
        std::lock_guard lock(session_mutex);
        if (initialization_in_progress) {
            set_thread_error("Forge_Initialize: another Engine session is currently initializing.");
            return FORGE_INVALID_STATE;
        }
        for (const auto& entry : sessions) {
            if (entry.second->state.load() != FORGE_ENGINE_STATE_SHUTDOWN) {
                set_thread_error("Forge_Initialize: only one active Engine session is allowed per process.");
                return FORGE_INVALID_STATE;
            }
        }
        initialization_in_progress = true;
    }
    InitializationGuard initialization_guard;

    try {
        std::u8string root_utf8;
        root_utf8.reserve(project_root.size());
        for (const char character : project_root) {
            root_utf8.push_back(static_cast<char8_t>(static_cast<unsigned char>(character)));
        }
        const std::filesystem::path native_root(root_utf8);
        auto filesystem = forge::platform::host::SandboxedFileSystem::open(native_root);
        if (!filesystem) {
            set_thread_error(filesystem.error().message);
            return map_platform_error(filesystem.error().code);
        }

        const auto journal_path = forge::platform::ProjectPath::parse("transactions.fjnl");
        if (!journal_path) {
            set_thread_error("Forge_Initialize: internal transaction journal path is invalid.");
            return FORGE_INTERNAL_ERROR;
        }

        forge::core::RecoveryCommandRegistry recovery_registry;
        auto host = forge::engine_host::EngineHost::start(
            *filesystem.value(), *journal_path.path, recovery_registry);
        if (!host) {
            set_thread_error(host.error().message);
            return forge::core::to_abi_result(host.error().code);
        }

        auto session = std::make_shared<EngineSession>();
        session->filesystem = std::move(filesystem).value();
        session->host = std::move(host).value();
        session->state.store(FORGE_ENGINE_STATE_READY);

        const ForgeEngineHandle handle = next_engine_handle.fetch_add(1);
        if (handle == 0 || handle == UINT64_MAX) {
            set_thread_error("Forge_Initialize: Engine handle space is exhausted.");
            return FORGE_RESOURCE_EXHAUSTED;
        }

        {
            std::lock_guard lock(session_mutex);
            sessions.emplace(handle, std::move(session));
            initialization_in_progress = false;
        }
        initialization_guard.release();
        *out_engine = handle;
        return FORGE_OK;
    } catch (const std::bad_alloc&) {
        set_thread_error("Forge_Initialize: insufficient memory while creating the Engine session.");
        return FORGE_OUT_OF_MEMORY;
    } catch (const std::filesystem::filesystem_error&) {
        set_thread_error("Forge_Initialize: project root could not be represented by the host filesystem.");
        return FORGE_INVALID_ARGUMENT;
    } catch (...) {
        set_thread_error("Forge_Initialize: unexpected exception while creating the Engine session.");
        return FORGE_INTERNAL_ERROR;
    }
}

/// Stops module execution, releases the host and makes repeated shutdown calls harmless.
extern "C" ForgeResult FORGE_CALL Forge_Shutdown(const ForgeEngineHandle engine) {
    if (engine == 0) {
        set_thread_error("Forge_Shutdown: engine handle is zero.");
        return FORGE_INVALID_HANDLE;
    }

    const auto session = find_session(engine);
    if (!session) {
        set_thread_error("Forge_Shutdown: engine handle is invalid.");
        return FORGE_INVALID_HANDLE;
    }

    std::uint32_t expected = FORGE_ENGINE_STATE_READY;
    if (!session->state.compare_exchange_strong(expected, FORGE_ENGINE_STATE_SHUTTING_DOWN)) {
        if (expected == FORGE_ENGINE_STATE_SHUTTING_DOWN ||
            expected == FORGE_ENGINE_STATE_SHUTDOWN) {
            return FORGE_OK;
        }
        set_thread_error("Forge_Shutdown: Engine session is not in a stoppable state.");
        return FORGE_INVALID_STATE;
    }

    forge::core::Result<void> stopped = forge::core::Result<void>::success();
    try {
        if (session->host) {
            stopped = session->host->modules().stop_all();
        }
    } catch (const std::bad_alloc&) {
        stopped = forge::core::Result<void>::failure(forge::core::Error{
            forge::core::ErrorCode::OutOfMemory,
            "abi.shutdown",
            "Insufficient memory while stopping Engine Host modules."});
    } catch (...) {
        stopped = forge::core::Result<void>::failure(forge::core::Error{
            forge::core::ErrorCode::InternalError,
            "abi.shutdown",
            "Unexpected exception while stopping Engine Host modules."});
    }
    session->host.reset();
    session->filesystem.reset();
    session->state.store(FORGE_ENGINE_STATE_SHUTDOWN);

    if (!stopped) {
        set_thread_error(stopped.error().message);
        return forge::core::to_abi_result(stopped.error().code);
    }
    return FORGE_OK;
}

/// Returns the lifecycle state of one active Engine session.
extern "C" ForgeResult FORGE_CALL Forge_GetEngineState(
    const ForgeEngineHandle engine,
    std::uint32_t* out_state) {
    if (out_state == nullptr) {
        set_thread_error("Forge_GetEngineState: out_state is null.");
        return FORGE_INVALID_ARGUMENT;
    }
    *out_state = 0;
    if (engine == 0) {
        set_thread_error("Forge_GetEngineState: engine handle is zero.");
        return FORGE_INVALID_HANDLE;
    }

    const auto session = find_session(engine);
    if (!session) {
        set_thread_error("Forge_GetEngineState: engine handle is invalid.");
        return FORGE_INVALID_HANDLE;
    }

    const std::uint32_t state = session->state.load();
    if (state == FORGE_ENGINE_STATE_SHUTTING_DOWN ||
        state == FORGE_ENGINE_STATE_SHUTDOWN) {
        set_thread_error("Forge_GetEngineState: Engine session is shutting down or already shut down.");
        return FORGE_INVALID_HANDLE;
    }
    *out_state = state;
    return FORGE_OK;
}
