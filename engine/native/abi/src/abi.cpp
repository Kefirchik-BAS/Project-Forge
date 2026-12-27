#include <type_traits>
#include <forge/abi/forge_abi.h>
#include <forge/abi/abi_mapping.hpp>
#include <forge/core/uuid.hpp>
#include <forge/core/time.hpp>
#include <forge/ecs/frame_runner.hpp>
#include <forge/input/digital_input.hpp>
#include <forge/engine_host/engine_host.hpp>
#if defined(FORGE_RENDERER_HAS_BGFX)
    #include <forge/renderer/renderer.hpp>
#endif
#include "runtime_components.hpp"
#if defined(FORGE_PHYSICS_HAS_BOX2D)
#include <forge/physics2d/world.hpp>
#include <map>
#endif
#include <numbers>
#if defined(FORGE_PHYSICS_HAS_JOLT)
#include <forge/physics3d/world.hpp>
#endif
#include <forge/platform/host/sandboxed_file_system.hpp>
#include <forge/platform/project_path.hpp>

#include <algorithm>
#include <array>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <filesystem>
#include <iterator>
#include <memory>
#include <mutex>
#include <new>
#include <string>
#include <string_view>
#include <unordered_map>
#include <vector>

namespace {

/// Stores the last ABI error independently for each calling thread.
struct ThreadDiagnosticState {
    std::string message;
    ForgeUuid diagnostic_id{};
    bool has_error{false};
};

thread_local ThreadDiagnosticState thread_diagnostic_state;

/// Owns the ECS world, scheduler and fixed-step runner for one public ABI world handle.
struct WorldSession {
    std::unique_ptr<forge::ecs::World> world;
    forge::ecs::SystemScheduler scheduler;
    std::unique_ptr<forge::ecs::WorldFrameRunner> runner;
    std::unordered_map<ForgeEntityHandle, forge::ecs::Entity> entities;
    const forge::ecs::ComponentDescriptor* transform2d_descriptor{nullptr};
    const forge::ecs::ComponentDescriptor* sprite2d_descriptor{nullptr};
    const forge::ecs::ComponentDescriptor* transform3d_descriptor{nullptr};
    std::mutex mutex;
    forge::input::DigitalInput input;
    std::uint32_t world_kind{FORGE_WORLD_KIND_2D};
#if defined(FORGE_PHYSICS_HAS_BOX2D) || defined(FORGE_PHYSICS_HAS_JOLT)
    double fixed_delta{};
#endif
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    double units_per_metre{1};
    std::unique_ptr<forge::physics2d::World> physics;
    std::map<ForgeEntityHandle, forge::physics2d::BodyId> physics_bodies;
#endif
#if defined(FORGE_PHYSICS_HAS_JOLT)
    std::unique_ptr<forge::physics3d::World> physics3d;
    bool physics3d_sync_failed{false};
    std::unordered_map<ForgeEntityHandle, forge::physics3d::BodyId> physics3d_bodies;
#endif
};

/// Owns the root-scoped filesystem, EngineHost and runtime worlds for one public ABI session.
struct EngineSession {
    std::unique_ptr<forge::platform::host::SandboxedFileSystem> filesystem;
    std::unique_ptr<forge::engine_host::EngineHost> host;
    std::atomic<std::uint32_t> state{FORGE_ENGINE_STATE_INITIALIZING};
    std::mutex worlds_mutex;
    std::unordered_map<ForgeWorldHandle, std::shared_ptr<WorldSession>> worlds;
    std::atomic<std::uint64_t> next_world_handle{1};
    std::atomic<std::uint64_t> next_entity_handle{1};
#if defined(FORGE_RENDERER_HAS_BGFX)
    std::mutex renderer_mutex;
    std::unique_ptr<forge::renderer::Renderer> renderer;
    bool render_frame_active{false};
#endif
};

std::mutex session_mutex;
std::unordered_map<ForgeEngineHandle, std::shared_ptr<EngineSession>> sessions;
std::atomic<std::uint64_t> next_engine_handle{1};
bool initialization_in_progress{false};

/// Records a thread-local diagnostic before returning a failed ABI result.
void set_thread_error(std::string_view message) noexcept;

/// Finds one world while retaining shared ownership across concurrent ABI calls.
[[nodiscard]] std::shared_ptr<WorldSession> find_world(
    const std::shared_ptr<EngineSession>& session,
    const ForgeWorldHandle handle) {
    if (!session || handle == 0) return {};
    std::lock_guard lock(session->worlds_mutex);
    const auto found = session->worlds.find(handle);
    return found == session->worlds.end() ? std::shared_ptr<WorldSession>{} : found->second;
}

/// Converts a caller-owned UUID byte array into the canonical Core UUID representation.
[[nodiscard]] forge::core::Uuid uuid_from_abi(const ForgeUuid& identifier) noexcept {
    std::array<std::uint8_t, 16> bytes{};
    std::copy(std::begin(identifier.bytes), std::end(identifier.bytes), bytes.begin());
    return forge::core::Uuid::from_bytes(bytes);
}

/// Copies a canonical Core UUID into the public ABI byte representation.
void uuid_to_abi(const forge::core::Uuid& source, ForgeUuid& destination) noexcept {
    std::copy(source.bytes().begin(), source.bytes().end(), destination.bytes);
}

/// Converts a native ECS error into a thread-local diagnostic and stable ABI result.
[[nodiscard]] ForgeResult return_ecs_error(const forge::core::Error& error) noexcept {
    set_thread_error(error.message);
    return forge::core::to_abi_result(error.code);
}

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
        30,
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
            const auto& error = filesystem.error();
            set_thread_error(error.message + " (OS " + std::to_string(error.native_code) + ")");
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

#if defined(FORGE_RENDERER_HAS_BGFX)
    std::unique_lock renderer_lock(session->renderer_mutex);
    if (session->renderer && !session->renderer->is_owner_thread()) {
        set_thread_error("Forge_Shutdown: renderer must be shut down from its graphics API owner thread.");
        return FORGE_INVALID_STATE;
    }
#endif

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
#if defined(FORGE_RENDERER_HAS_BGFX)
    if (session->renderer && session->render_frame_active) {
        std::string renderer_error;
        if (!session->renderer->end_frame(renderer_error)) {
            stopped = forge::core::Result<void>::failure(forge::core::Error{
                forge::core::ErrorCode::InternalError,
                "abi.shutdown.renderer",
                renderer_error});
        }
        session->render_frame_active = false;
    }
    session->renderer.reset();
    renderer_lock.unlock();
#endif
    try {
        std::vector<std::shared_ptr<WorldSession>> worlds;
        {
            std::lock_guard lock(session->worlds_mutex);
            worlds.reserve(session->worlds.size());
            for (const auto& entry : session->worlds) {
                worlds.push_back(entry.second);
            }
            session->worlds.clear();
        }
        for (const auto& world_session : worlds) {
            std::lock_guard world_lock(world_session->mutex);
            if (world_session->world) {
                const auto world_stopped = world_session->world->stop();
                if (!world_stopped && stopped) {
                    stopped = world_stopped;
                }
            }
            world_session->entities.clear();
#if defined(FORGE_PHYSICS_HAS_BOX2D)
            world_session->physics_bodies.clear();
            world_session->physics.reset();
#endif
#if defined(FORGE_PHYSICS_HAS_JOLT)
            world_session->physics3d_bodies.clear();
            world_session->physics3d.reset();
#endif
            world_session->runner.reset();
            world_session->world.reset();
        }

        if (session->host) {
            const auto modules_stopped = session->host->modules().stop_all();
            if (!modules_stopped && stopped) {
                stopped = modules_stopped;
            }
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

/// Creates a configured 2D or 3D simulation World and its bounded fixed-step runner.
extern "C" ForgeResult FORGE_CALL Forge_CreateWorld(
    const ForgeEngineHandle engine,
    const ForgeWorldConfig* config,
    ForgeWorldHandle* out_world) {
    if (out_world == nullptr || config == nullptr) {
        set_thread_error("Forge_CreateWorld: config and out_world are required.");
        return FORGE_INVALID_ARGUMENT;
    }
    *out_world = 0;
    if (config->struct_size < static_cast<std::uint32_t>(sizeof(ForgeWorldConfig))) {
        set_thread_error("Forge_CreateWorld: ForgeWorldConfig is smaller than the ABI structure.");
        return FORGE_BUFFER_TOO_SMALL;
    }
    if ((config->world_kind != FORGE_WORLD_KIND_2D && config->world_kind != FORGE_WORLD_KIND_3D) ||
        config->flags != 0 ||
        !std::isfinite(config->fixed_delta_seconds) ||
        config->fixed_delta_seconds <= 0.0 ||
        config->fixed_delta_seconds > 1.0 ||
        config->max_substeps == 0 ||
        config->max_substeps > 64 ||
        !std::isfinite(config->time_scale) ||
        config->time_scale < 0.0 ||
        config->time_scale > 10.0) {
        set_thread_error("Forge_CreateWorld: world kind, fixed step, substep limit, time scale or flags are invalid.");
        return FORGE_INVALID_ARGUMENT;
    }

    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_CreateWorld: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }

    try {
        auto world_session = std::make_shared<WorldSession>();
        world_session->world_kind = config->world_kind;
#if defined(FORGE_PHYSICS_HAS_BOX2D) || defined(FORGE_PHYSICS_HAS_JOLT)
        world_session->fixed_delta = config->fixed_delta_seconds;
#endif
        world_session->world = std::make_unique<forge::ecs::World>();

        const forge::core::FixedStepConfig fixed_config{
            config->fixed_delta_seconds,
            0.25,
            config->max_substeps,
            config->time_scale
        };
        auto runner = forge::ecs::WorldFrameRunner::create(
            world_session->scheduler, fixed_config);
        if (!runner) {
            set_thread_error(runner.error().message);
            return forge::core::to_abi_result(runner.error().code);
        }
        world_session->runner = std::make_unique<forge::ecs::WorldFrameRunner>(
            std::move(runner).value());

        const auto configured = world_session->world->configure();
        if (!configured) return return_ecs_error(configured.error());
        const auto components_registered = forge::abi::runtime::register_runtime_components(
            *world_session->world,
            world_session->transform2d_descriptor,
            world_session->sprite2d_descriptor,
            world_session->transform3d_descriptor);
        if (!components_registered) return return_ecs_error(components_registered.error());
        const auto started = world_session->world->start();
        if (!started) return return_ecs_error(started.error());

        const ForgeWorldHandle handle = session->next_world_handle.fetch_add(1);
        if (handle == 0 || handle == UINT64_MAX) {
            static_cast<void>(world_session->world->stop());
            set_thread_error("Forge_CreateWorld: world handle space is exhausted.");
            return FORGE_RESOURCE_EXHAUSTED;
        }

        {
            std::lock_guard lock(session->worlds_mutex);
            if (session->state.load() != FORGE_ENGINE_STATE_READY) {
                static_cast<void>(world_session->world->stop());
                set_thread_error("Forge_CreateWorld: Engine began shutting down during World creation.");
                return FORGE_INVALID_STATE;
            }
            session->worlds.emplace(handle, std::move(world_session));
        }

        *out_world = handle;
        return FORGE_OK;
    } catch (const std::bad_alloc&) {
        set_thread_error("Forge_CreateWorld: insufficient memory while creating a World.");
        return FORGE_OUT_OF_MEMORY;
    } catch (...) {
        set_thread_error("Forge_CreateWorld: unexpected exception while creating a World.");
        return FORGE_INTERNAL_ERROR;
    }
}

/// Stops a World and invalidates every entity handle owned by it.
extern "C" ForgeResult FORGE_CALL Forge_DestroyWorld(
    const ForgeEngineHandle engine,
    const ForgeWorldHandle world) {
    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY || world == 0) {
        set_thread_error("Forge_DestroyWorld: Engine or World handle is invalid.");
        return FORGE_INVALID_HANDLE;
    }

    std::shared_ptr<WorldSession> world_session;
    {
        std::lock_guard lock(session->worlds_mutex);
        const auto found = session->worlds.find(world);
        if (found == session->worlds.end()) {
            set_thread_error("Forge_DestroyWorld: World handle was not found.");
            return FORGE_INVALID_HANDLE;
        }
        world_session = found->second;
        session->worlds.erase(found);
    }

    std::lock_guard world_lock(world_session->mutex);
    if (world_session->world) {
        const auto stopped = world_session->world->stop();
        if (!stopped) return return_ecs_error(stopped.error());
    }
    world_session->entities.clear();
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    world_session->physics_bodies.clear();
    world_session->physics.reset();
#endif
#if defined(FORGE_PHYSICS_HAS_JOLT)
    world_session->physics3d_bodies.clear();
    world_session->physics3d.reset();
#endif
    world_session->runner.reset();
    world_session->world.reset();
    return FORGE_OK;
}

/// Advances a World by bounded fixed steps and returns the frame interpolation state.
extern "C" ForgeResult FORGE_CALL Forge_UpdateWorld(
    const ForgeEngineHandle engine,
    const ForgeWorldHandle world,
    const double frame_delta_seconds,
    ForgeUpdateResult* out_result) {
    if (out_result == nullptr) {
        set_thread_error("Forge_UpdateWorld: out_result is null.");
        return FORGE_INVALID_ARGUMENT;
    }
    if (out_result->struct_size < static_cast<std::uint32_t>(sizeof(ForgeUpdateResult))) {
        set_thread_error("Forge_UpdateWorld: output structure is smaller than ForgeUpdateResult.");
        return FORGE_BUFFER_TOO_SMALL;
    }
    *out_result = ForgeUpdateResult{static_cast<std::uint32_t>(sizeof(ForgeUpdateResult)), 0, 0, {0, 0, 0}, 0.0};
    if (!std::isfinite(frame_delta_seconds) || frame_delta_seconds < 0.0 || frame_delta_seconds > 60.0) {
        set_thread_error("Forge_UpdateWorld: frame delta must be finite and between 0 and 60 seconds.");
        return FORGE_INVALID_ARGUMENT;
    }

    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_UpdateWorld: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
    const auto world_session = find_world(session, world);
    if (!world_session) {
        set_thread_error("Forge_UpdateWorld: World handle was not found.");
        return FORGE_INVALID_HANDLE;
    }

    std::lock_guard world_lock(world_session->mutex);
    if (!world_session->world || !world_session->runner) {
        set_thread_error("Forge_UpdateWorld: World runtime has already been disposed.");
        return FORGE_INVALID_HANDLE;
    }

    world_session->input.advance_frame();
    const auto report = world_session->runner->run_frame(
        *world_session->world, frame_delta_seconds);
    if (!report) return return_ecs_error(report.error());

    out_result->steps_executed = report.value().fixed_steps_executed;
    out_result->backlog_clamped = static_cast<std::uint8_t>(
        report.value().dropped_time_seconds > 0.0 ? 1U : 0U);
    out_result->interpolation_alpha = report.value().interpolation_alpha;
    return FORGE_OK;
}

namespace {
/// @brief Validates and converts fixed-width ABI device/control values.
bool decode_input_control(uint16_t device, uint16_t code,
                          forge::input::DigitalControl& output) noexcept {
    if (device == FORGE_INPUT_KEYBOARD && code > 0 && code <= 255) {
        output = {forge::input::DigitalDevice::keyboard, code};
        return true;
    }
    if (device == FORGE_INPUT_MOUSE && code > 0 && code <= 8) {
        output = {forge::input::DigitalDevice::mouse, code};
        return true;
    }
    return false;
}

/// @brief Serializes input calls against World update and destruction, containing ABI exceptions.
template<class Operation>
ForgeResult with_world_input(ForgeEngineHandle engine, ForgeWorldHandle world,
                             Operation operation) noexcept {
    try {
        const auto session = find_session(engine);
        if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
            set_thread_error("Input: Engine handle is invalid or not READY.");
            return FORGE_INVALID_HANDLE;
        }
        const auto target = find_world(session, world);
        if (!target) {
            set_thread_error("Input: World handle was not found.");
            return FORGE_INVALID_HANDLE;
        }
        std::lock_guard lock(target->mutex);
        if (!target->world || !target->runner) {
            set_thread_error("Input: World runtime has been disposed.");
            return FORGE_INVALID_HANDLE;
        }
        return operation(target->input);
    } catch (...) {
        set_thread_error("Input: unexpected native exception.");
        return FORGE_INTERNAL_ERROR;
    }
}

/// @brief Reports a rejected queue event; overflow invalidates the batch on the next frame.
ForgeResult input_queue_result(bool accepted) noexcept {
    if (accepted) return FORGE_OK;
    set_thread_error("Input: event queue overflow; submit fresh focus after the next frame.");
    return FORGE_RESOURCE_EXHAUSTED;
}
} // namespace

/// Installs a complete digital action map, preserving the previous map on rejection.
extern "C" ForgeResult FORGE_CALL Forge_ConfigureDigitalInput(
    ForgeEngineHandle engine, ForgeWorldHandle world,
    const ForgeDigitalBinding* bindings, uint32_t count) {
    if (count > forge::input::DigitalInput::max_bindings || (count != 0 && !bindings)) {
        set_thread_error("Forge_ConfigureDigitalInput: invalid binding array or count.");
        return FORGE_INVALID_ARGUMENT;
    }
    std::array<forge::input::DigitalBinding, forge::input::DigitalInput::max_bindings> proposed{};
    for (uint32_t i = 0; i < count; ++i) {
        proposed[i].action = bindings[i].action_id;
        if (!decode_input_control(bindings[i].device, bindings[i].control, proposed[i].control)) {
            set_thread_error("Forge_ConfigureDigitalInput: invalid device or control.");
            return FORGE_INVALID_ARGUMENT;
        }
    }
    return with_world_input(engine, world, [&](forge::input::DigitalInput& input) {
        if (input.focused() || input.diagnostics().queue_depth != 0) {
            set_thread_error("Forge_ConfigureDigitalInput: focus or pending events prevent reconfiguration.");
            return FORGE_INVALID_STATE;
        }
        if (!input.configure(std::span(proposed.data(), count))) {
            set_thread_error("Forge_ConfigureDigitalInput: invalid or conflicting bindings.");
            return FORGE_INVALID_ARGUMENT;
        }
        return FORGE_OK;
    });
}

/// Adds an ordered focus event supplied exclusively by the owning window adapter.
extern "C" ForgeResult FORGE_CALL Forge_QueueInputFocus(
    ForgeEngineHandle engine, ForgeWorldHandle world, uint8_t focused) {
    if (focused > 1) {
        set_thread_error("Forge_QueueInputFocus: focus must be 0 or 1.");
        return FORGE_INVALID_ARGUMENT;
    }
    return with_world_input(engine, world, [&](forge::input::DigitalInput& input) {
        return input_queue_result(input.enqueue_focus(focused != 0));
    });
}

/// Adds a validated button event without polling the operating system.
extern "C" ForgeResult FORGE_CALL Forge_QueueInputButton(
    ForgeEngineHandle engine, ForgeWorldHandle world,
    uint16_t device, uint16_t control, uint8_t down) {
    forge::input::DigitalControl normalized{};
    if (down > 1 || !decode_input_control(device, control, normalized)) {
        set_thread_error("Forge_QueueInputButton: invalid device, control or state.");
        return FORGE_INVALID_ARGUMENT;
    }
    return with_world_input(engine, world, [&](forge::input::DigitalInput& input) {
        return input_queue_result(input.enqueue_button(normalized, down != 0));
    });
}

/// Copies published action flags without consuming any edge or reading raw input.
extern "C" ForgeResult FORGE_CALL Forge_GetDigitalAction(
    ForgeEngineHandle engine, ForgeWorldHandle world, uint32_t action_id, uint32_t* out_flags) {
    if (!out_flags || action_id == 0) {
        set_thread_error("Forge_GetDigitalAction: nonzero action and output are required.");
        return FORGE_INVALID_ARGUMENT;
    }
    *out_flags = 0;
    return with_world_input(engine, world, [&](forge::input::DigitalInput& input) {
        const auto state = input.action(action_id);
        if (!state) {
            set_thread_error("Forge_GetDigitalAction: action is not configured in this World.");
            return FORGE_NOT_FOUND;
        }
        *out_flags = (state->held ? FORGE_INPUT_HELD : 0U)
                   | (state->pressed ? FORGE_INPUT_PRESSED : 0U)
                   | (state->released ? FORGE_INPUT_RELEASED : 0U);
        return FORGE_OK;
    });
}

/// Pauses or resumes a World without destroying its simulation state.
extern "C" ForgeResult FORGE_CALL Forge_SetWorldPaused(
    const ForgeEngineHandle engine,
    const ForgeWorldHandle world,
    const std::uint8_t paused) {
    if (paused > 1U) {
        set_thread_error("Forge_SetWorldPaused: paused must be 0 or 1.");
        return FORGE_INVALID_ARGUMENT;
    }
    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_SetWorldPaused: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
    const auto world_session = find_world(session, world);
    if (!world_session) {
        set_thread_error("Forge_SetWorldPaused: World handle was not found.");
        return FORGE_INVALID_HANDLE;
    }

    std::lock_guard world_lock(world_session->mutex);
    if (!world_session->world || !world_session->runner) {
        set_thread_error("Forge_SetWorldPaused: World runtime has already been disposed.");
        return FORGE_INVALID_HANDLE;
    }

    const auto state = world_session->world->state();
    if (paused != 0U && state == forge::ecs::WorldState::Paused) return FORGE_OK;
    if (paused == 0U && state == forge::ecs::WorldState::Running) return FORGE_OK;

    const auto result = paused != 0U
        ? world_session->runner->pause(*world_session->world)
        : world_session->runner->resume(*world_session->world);
    if (!result) return return_ecs_error(result.error());
    return FORGE_OK;
}

/// Executes exactly one fixed simulation step and leaves the World paused.
extern "C" ForgeResult FORGE_CALL Forge_StepWorld(
    const ForgeEngineHandle engine,
    const ForgeWorldHandle world) {
    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_StepWorld: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
    const auto world_session = find_world(session, world);
    if (!world_session) {
        set_thread_error("Forge_StepWorld: World handle was not found.");
        return FORGE_INVALID_HANDLE;
    }

    std::lock_guard world_lock(world_session->mutex);
    if (!world_session->world || !world_session->runner) {
        set_thread_error("Forge_StepWorld: World runtime has already been disposed.");
        return FORGE_INVALID_HANDLE;
    }
    if (world_session->world->state() == forge::ecs::WorldState::Running) {
        const auto paused = world_session->runner->pause(*world_session->world);
        if (!paused) return return_ecs_error(paused.error());
    }
    world_session->input.advance_frame();
    const auto stepped = world_session->runner->step_once(*world_session->world);
    if (!stepped) return return_ecs_error(stepped.error());
    return FORGE_OK;
}

/// Creates a World entity with a supplied UUID or a generated UUID when the pointer is null.
extern "C" ForgeResult FORGE_CALL Forge_CreateEntity(
    const ForgeEngineHandle engine,
    const ForgeWorldHandle world,
    const ForgeUuid* entity_uuid_or_null,
    ForgeEntityHandle* out_entity) {
    if (out_entity == nullptr) {
        set_thread_error("Forge_CreateEntity: out_entity is null.");
        return FORGE_INVALID_ARGUMENT;
    }
    *out_entity = 0;
    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_CreateEntity: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
    const auto world_session = find_world(session, world);
    if (!world_session) {
        set_thread_error("Forge_CreateEntity: World handle was not found.");
        return FORGE_INVALID_HANDLE;
    }

    const ForgeEntityHandle public_handle = session->next_entity_handle.fetch_add(1);
    if (public_handle == 0 || public_handle == UINT64_MAX) {
        set_thread_error("Forge_CreateEntity: entity handle space is exhausted.");
        return FORGE_RESOURCE_EXHAUSTED;
    }

    std::lock_guard world_lock(world_session->mutex);
    if (!world_session->world ||
        (world_session->world->state() != forge::ecs::WorldState::Running &&
         world_session->world->state() != forge::ecs::WorldState::Paused)) {
        set_thread_error("Forge_CreateEntity: World is not accepting structural changes.");
        return FORGE_INVALID_STATE;
    }

    const forge::core::Uuid uuid = entity_uuid_or_null == nullptr
        ? forge::core::Uuid::generate_v7()
        : uuid_from_abi(*entity_uuid_or_null);
    const forge::abi::runtime::Transform2DComponent default_transform{};
    std::vector<const forge::ecs::ComponentDescriptor*> initial_descriptors{
        world_session->transform2d_descriptor};
    const std::vector<forge::ecs::ComponentInput> initial_components{
        {world_session->transform2d_descriptor->id, &default_transform}};
    const auto queued = world_session->world->queue_create_entity(
        uuid, std::move(initial_descriptors), initial_components);
    if (!queued) return return_ecs_error(queued.error());

    const auto committed = world_session->world->commit_commands();
    if (!committed) {
        world_session->world->clear_commands();
        return return_ecs_error(committed.error());
    }

    world_session->entities.emplace(public_handle, queued.value());
    *out_entity = public_handle;
    return FORGE_OK;
}

/// Destroys one entity and invalidates its public ABI handle.
extern "C" ForgeResult FORGE_CALL Forge_DestroyEntity(
    const ForgeEngineHandle engine,
    const ForgeWorldHandle world,
    const ForgeEntityHandle entity) {
    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_DestroyEntity: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
    const auto world_session = find_world(session, world);
    if (!world_session) {
        set_thread_error("Forge_DestroyEntity: World handle was not found.");
        return FORGE_INVALID_HANDLE;
    }

    std::lock_guard world_lock(world_session->mutex);
    const auto found = world_session->entities.find(entity);
    if (found == world_session->entities.end() || !world_session->world) {
        set_thread_error("Forge_DestroyEntity: Entity handle is invalid for this World.");
        return FORGE_INVALID_HANDLE;
    }

    const auto queued = world_session->world->queue_destroy_entity(found->second);
    if (!queued) return return_ecs_error(queued.error());
    const auto committed = world_session->world->commit_commands();
    if (!committed) {
        world_session->world->clear_commands();
        return return_ecs_error(committed.error());
    }

#if defined(FORGE_PHYSICS_HAS_BOX2D)
    const auto body = world_session->physics_bodies.find(entity);
    if (body != world_session->physics_bodies.end()) {
        world_session->physics->destroy(body->second);
        world_session->physics_bodies.erase(body);
    }
#endif
#if defined(FORGE_PHYSICS_HAS_JOLT)
    const auto body3d = world_session->physics3d_bodies.find(entity);
    if (body3d != world_session->physics3d_bodies.end()) {
        world_session->physics3d->destroy(body3d->second);
        world_session->physics3d_bodies.erase(body3d);
    }
#endif
    world_session->entities.erase(found);
    return FORGE_OK;
}

/// Returns the stable UUID associated with one public entity handle.
extern "C" ForgeResult FORGE_CALL Forge_GetEntityUuid(
    const ForgeEngineHandle engine,
    const ForgeWorldHandle world,
    const ForgeEntityHandle entity,
    ForgeUuid* out_entity_uuid) {
    if (out_entity_uuid == nullptr) {
        set_thread_error("Forge_GetEntityUuid: out_entity_uuid is null.");
        return FORGE_INVALID_ARGUMENT;
    }
    *out_entity_uuid = ForgeUuid{};
    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_GetEntityUuid: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
    const auto world_session = find_world(session, world);
    if (!world_session) {
        set_thread_error("Forge_GetEntityUuid: World handle was not found.");
        return FORGE_INVALID_HANDLE;
    }

    std::lock_guard world_lock(world_session->mutex);
    const auto found = world_session->entities.find(entity);
    if (found == world_session->entities.end() || !world_session->world) {
        set_thread_error("Forge_GetEntityUuid: Entity handle is invalid for this World.");
        return FORGE_INVALID_HANDLE;
    }

    const auto uuid = world_session->world->get_uuid(found->second);
    if (!uuid) return return_ecs_error(uuid.error());
    uuid_to_abi(uuid.value(), *out_entity_uuid);
    return FORGE_OK;
}

/// Replaces an entity's Transform2D component at a World safe point.
extern "C" ForgeResult FORGE_CALL Forge_SetEntityTransform2D(
    const ForgeEngineHandle engine, const ForgeWorldHandle world,
    const ForgeEntityHandle entity, const ForgeTransform2D* transform) {
    if (transform == nullptr) {
        set_thread_error("Forge_SetEntityTransform2D: transform is null.");
        return FORGE_INVALID_ARGUMENT;
    }
    if (transform->struct_size < static_cast<std::uint32_t>(sizeof(ForgeTransform2D))) {
        set_thread_error("Forge_SetEntityTransform2D: structure is smaller than ForgeTransform2D.");
        return FORGE_BUFFER_TOO_SMALL;
    }
    const forge::abi::runtime::Transform2DComponent value{
        transform->position_x, transform->position_y, transform->rotation_degrees,
        transform->scale_x, transform->scale_y
    };
    if (!forge::abi::runtime::is_valid_transform2d(value)) {
        set_thread_error("Forge_SetEntityTransform2D: transform values are invalid.");
        return FORGE_INVALID_ARGUMENT;
    }
    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_SetEntityTransform2D: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
    const auto world_session = find_world(session, world);
    if (!world_session) {
        set_thread_error("Forge_SetEntityTransform2D: World handle was not found.");
        return FORGE_INVALID_HANDLE;
    }
    std::lock_guard world_lock(world_session->mutex);
    const auto found = world_session->entities.find(entity);
    if (found == world_session->entities.end() || !world_session->world) {
        set_thread_error("Forge_SetEntityTransform2D: Entity handle is invalid for this World.");
        return FORGE_INVALID_HANDLE;
    }
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    if (world_session->physics_bodies.contains(entity)) {
        set_thread_error("Forge_SetEntityTransform2D: detach physics before editing its authoritative pose.");
        return FORGE_INVALID_STATE;
    }
#endif
    const auto result = world_session->world->set_component(found->second, value);
    if (!result) return return_ecs_error(result.error());
    return FORGE_OK;
}

/// Reads an entity's Transform2D component.
extern "C" ForgeResult FORGE_CALL Forge_GetEntityTransform2D(
    const ForgeEngineHandle engine, const ForgeWorldHandle world,
    const ForgeEntityHandle entity, ForgeTransform2D* out_transform) {
    if (out_transform == nullptr) {
        set_thread_error("Forge_GetEntityTransform2D: out_transform is null.");
        return FORGE_INVALID_ARGUMENT;
    }
    if (out_transform->struct_size < static_cast<std::uint32_t>(sizeof(ForgeTransform2D))) {
        set_thread_error("Forge_GetEntityTransform2D: output structure is too small.");
        return FORGE_BUFFER_TOO_SMALL;
    }
    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_GetEntityTransform2D: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
    const auto world_session = find_world(session, world);
    if (!world_session) {
        set_thread_error("Forge_GetEntityTransform2D: World handle was not found.");
        return FORGE_INVALID_HANDLE;
    }
    std::lock_guard world_lock(world_session->mutex);
    const auto found = world_session->entities.find(entity);
    if (found == world_session->entities.end() || !world_session->world) {
        set_thread_error("Forge_GetEntityTransform2D: Entity handle is invalid for this World.");
        return FORGE_INVALID_HANDLE;
    }
    const auto component = world_session->world->get_component<forge::abi::runtime::Transform2DComponent>(found->second);
    if (!component) return return_ecs_error(component.error());
    *out_transform = ForgeTransform2D{
        static_cast<std::uint32_t>(sizeof(ForgeTransform2D)),
        component.value()->position_x, component.value()->position_y,
        component.value()->rotation_degrees, component.value()->scale_x,
        component.value()->scale_y
    };
    return FORGE_OK;
}

/// Read actual native poses and optional paths in one call; missing sprite is not a diagnostic.
extern "C" ForgeResult FORGE_CALL Forge_GetSnapshot2D(
    const ForgeEngineHandle engine, const ForgeWorldHandle world,
    const ForgeEntityHandle* entities, const std::uint32_t count,
    ForgeSnapshot2D* output, const std::uint32_t capacity) {
    if (!entities || !output || count == 0 || count > FORGE_SNAPSHOT2D_MAX_BATCH) {
        set_thread_error("Forge_GetSnapshot2D: invalid buffer or batch count.");
        return FORGE_INVALID_ARGUMENT;
    }
    if (capacity < count) {
        set_thread_error("Forge_GetSnapshot2D: output capacity is too small.");
        return FORGE_BUFFER_TOO_SMALL;
    }
    static_assert(forge::abi::runtime::kMaximumSpritePathBytes == FORGE_SNAPSHOT2D_PATH_CAPACITY);
    try {
        const auto session = find_session(engine);
        if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
            set_thread_error("Forge_GetSnapshot2D: Engine handle is invalid or not READY.");
            return FORGE_INVALID_HANDLE;
        }
        const auto target = find_world(session, world);
        if (!target) {
            set_thread_error("Forge_GetSnapshot2D: World handle was not found.");
            return FORGE_INVALID_HANDLE;
        }
        std::lock_guard lock(target->mutex);
        // Stage component pointers under the lock before writing anything. A stale/foreign
        // handle or a 3D-only entity therefore cannot partially overwrite the caller's output.
        struct Sample {
            const forge::abi::runtime::Transform2DComponent* transform;
            const forge::abi::runtime::Sprite2DComponent* sprite;
        };
        std::array<Sample, FORGE_SNAPSHOT2D_MAX_BATCH> samples;
        for (std::uint32_t i = 0; i < count; ++i) {
            const auto found = target->entities.find(entities[i]);
            if (found == target->entities.end() || !target->world) {
                set_thread_error("Forge_GetSnapshot2D: Entity handle is invalid for this World.");
                return FORGE_INVALID_HANDLE;
            }
            const auto pose = target->world->get_component<forge::abi::runtime::Transform2DComponent>(found->second);
            if (!pose) return return_ecs_error(pose.error());
            const auto sprite = target->world->get_component<forge::abi::runtime::Sprite2DComponent>(found->second);
            if (!sprite && sprite.error().code != forge::core::ErrorCode::NotFound)
                return return_ecs_error(sprite.error());
            samples[i] = {pose.value(), sprite ? sprite.value() : nullptr};
            if (samples[i].sprite && samples[i].sprite->asset_path.size() > FORGE_SNAPSHOT2D_PATH_CAPACITY) {
                set_thread_error("Forge_GetSnapshot2D: invalid Sprite2D length.");
                return FORGE_INTERNAL_ERROR;
            }
        }
        for (std::uint32_t i = 0; i < count; ++i) {
            const auto& pose = *samples[i].transform;
            auto& record = output[i];
            record.transform = {static_cast<std::uint32_t>(sizeof(ForgeTransform2D)),
                pose.position_x, pose.position_y, pose.rotation_degrees, pose.scale_x, pose.scale_y};
            record.reserved = 0;
            record.path_length = 0;
            if (const auto* sprite = samples[i].sprite) {
                const auto& path = sprite->asset_path;
                record.path_length = static_cast<std::uint32_t>(path.size());
                std::memcpy(record.path_utf8, path.data(), path.size());
            }
        }
        return FORGE_OK;
    } catch (const std::bad_alloc&) {
        set_thread_error("Forge_GetSnapshot2D: memory exhausted.");
        return FORGE_OUT_OF_MEMORY;
    } catch (...) {
        set_thread_error("Forge_GetSnapshot2D: unexpected error.");
        return FORGE_INTERNAL_ERROR;
    }
}

namespace {
using forge::abi::runtime::Transform3DComponent;

/// Copy the borrowed input header and fields only after validating their advertised layout.
ForgeResult decode_transform3d(const ForgeTransform3D* input, Transform3DComponent& output) noexcept {
    if (!input) {
        set_thread_error("Transform3D: input is null.");
        return FORGE_INVALID_ARGUMENT;
    }
    if (input->struct_size < sizeof(ForgeTransform3D)) {
        set_thread_error("Transform3D: structure is too small.");
        return FORGE_BUFFER_TOO_SMALL;
    }
    const Transform3DComponent value{input->position_x,input->position_y,input->position_z,
        input->rotation_x_degrees,input->rotation_y_degrees,input->rotation_z_degrees,
        input->scale_x,input->scale_y,input->scale_z};
    if (input->reserved != 0 || !forge::abi::runtime::is_valid_transform3d(value)) {
        set_thread_error("Transform3D: invalid values or reserved flags.");
        return FORGE_INVALID_ARGUMENT;
    }
    output = value;
    return FORGE_OK;
}

/// Resolve one entity under its owning World lock, containing native exceptions.
template<class Operation>
ForgeResult with_transform3d_entity(ForgeEngineHandle engine, ForgeWorldHandle world,
    ForgeEntityHandle entity, Operation operation, bool writing = false) noexcept {
    try {
        const auto session = find_session(engine);
        if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
            set_thread_error("Transform3D: invalid Engine.");
            return FORGE_INVALID_HANDLE;
        }
        const auto target = find_world(session, world);
        if (!target) {
            set_thread_error("Transform3D: invalid World.");
            return FORGE_INVALID_HANDLE;
        }
        std::lock_guard lock(target->mutex);
        const auto found = target->entities.find(entity);
        if (!target->world || found == target->entities.end()) {
            set_thread_error("Transform3D: invalid entity in this World.");
            return FORGE_INVALID_HANDLE;
        }
#if defined(FORGE_PHYSICS_HAS_JOLT)
        if (writing && target->physics3d_bodies.contains(entity)) {
            set_thread_error("Transform3D: attached physics body owns the pose.");
            return FORGE_INVALID_STATE;
        }
#else
        (void)writing;
#endif
        return operation(*target->world, found->second);
    } catch (const std::bad_alloc&) {
        set_thread_error("Transform3D: allocation failed.");
        return FORGE_OUT_OF_MEMORY;
    } catch (...) {
        set_thread_error("Transform3D: unexpected native failure.");
        return FORGE_INTERNAL_ERROR;
    }
}
} // namespace

/// Creates an explicit 3D entity, publishing its handle only after the structural commit succeeds.
extern "C" ForgeResult FORGE_CALL Forge_CreateEntity3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgeUuid* entity_uuid_or_null,
    const ForgeTransform3D* transform_or_null, ForgeEntityHandle* out_entity) {
    if (!out_entity) {
        set_thread_error("Forge_CreateEntity3D: output is null.");
        return FORGE_INVALID_ARGUMENT;
    }
    *out_entity = 0;
    Transform3DComponent value{};
    if (transform_or_null) {
        const auto result = decode_transform3d(transform_or_null, value);
        if (result != FORGE_OK) return result;
    }
    try {
        const auto session = find_session(engine);
        if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
            set_thread_error("Forge_CreateEntity3D: invalid Engine.");
            return FORGE_INVALID_HANDLE;
        }
        const auto target = find_world(session, world);
        if (!target) {
            set_thread_error("Forge_CreateEntity3D: invalid World.");
            return FORGE_INVALID_HANDLE;
        }
        const auto handle = session->next_entity_handle.fetch_add(1);
        if (handle == 0 || handle == UINT64_MAX) {
            set_thread_error("Forge_CreateEntity3D: handle space exhausted.");
            return FORGE_RESOURCE_EXHAUSTED;
        }
        std::lock_guard lock(target->mutex);
        if (!target->world || !target->transform3d_descriptor ||
            target->world->state() != forge::ecs::WorldState::Running ||
            target->world->pending_command_count() != 0) {
            set_thread_error("Forge_CreateEntity3D: World is not at a structural safe point.");
            return FORGE_INVALID_STATE;
        }
        const auto uuid = entity_uuid_or_null ? uuid_from_abi(*entity_uuid_or_null) : forge::core::Uuid::generate_v7();
        const auto* descriptor = target->transform3d_descriptor;
        const auto queued = target->world->queue_create_entity(uuid, {descriptor}, {{descriptor->id,&value}});
        if (!queued) return return_ecs_error(queued.error());
        // Reserve the public map entry before commit so allocation cannot orphan a live ECS entity.
        try {
            const auto [_, inserted] = target->entities.emplace(handle, queued.value());
            if (!inserted) {
                target->world->clear_commands();
                set_thread_error("Forge_CreateEntity3D: handle collision.");
                return FORGE_RESOURCE_EXHAUSTED;
            }
            const auto committed = target->world->commit_commands();
            if (!committed) {
                target->entities.erase(handle);
                target->world->clear_commands();
                return return_ecs_error(committed.error());
            }
        } catch (...) {
            target->entities.erase(handle);
            target->world->clear_commands();
            throw;
        }
        *out_entity = handle;
        return FORGE_OK;
    } catch (const std::bad_alloc&) {
        set_thread_error("Forge_CreateEntity3D: allocation failed.");
        return FORGE_OUT_OF_MEMORY;
    } catch (...) {
        set_thread_error("Forge_CreateEntity3D: unexpected failure.");
        return FORGE_INTERNAL_ERROR;
    }
}

/// Replace the existing 3D pose; a legacy 2D entity has no such component.
extern "C" ForgeResult FORGE_CALL Forge_SetEntityTransform3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, const ForgeTransform3D* transform) {
    Transform3DComponent value{};
    const auto valid = decode_transform3d(transform, value);
    if (valid != FORGE_OK) return valid;
    return with_transform3d_entity(engine, world, entity, [&](forge::ecs::World& target, forge::ecs::Entity id) {
        const auto result = target.set_component(id, value);
        return result ? FORGE_OK : return_ecs_error(result.error());
    }, true);
}

/// Copy a valid 3D pose without touching the result on any error.
extern "C" ForgeResult FORGE_CALL Forge_GetEntityTransform3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, ForgeTransform3D* out_transform) {
    if (!out_transform) {
        set_thread_error("Forge_GetEntityTransform3D: output is null.");
        return FORGE_INVALID_ARGUMENT;
    }
    if (out_transform->struct_size < sizeof(ForgeTransform3D)) {
        set_thread_error("Forge_GetEntityTransform3D: output structure is too small.");
        return FORGE_BUFFER_TOO_SMALL;
    }
    return with_transform3d_entity(engine, world, entity, [&](forge::ecs::World& target, forge::ecs::Entity id) {
        const auto result = target.get_component<Transform3DComponent>(id);
        if (!result) return return_ecs_error(result.error());
        const auto& t = *result.value();
        *out_transform = ForgeTransform3D{sizeof(ForgeTransform3D),0,t.position_x,t.position_y,t.position_z,
            t.rotation_x_degrees,t.rotation_y_degrees,t.rotation_z_degrees,t.scale_x,t.scale_y,t.scale_z};
        return FORGE_OK;
    });
}

namespace {
ForgeResult physics3d_error(ForgeResult code, const char* message) noexcept {
    set_thread_error(message);
    return code;
}

#if defined(FORGE_PHYSICS_HAS_JOLT)
/// Serializes all solver access with the owning World and contains C++ exceptions.
template<class Operation>
ForgeResult with_physics3d_world(ForgeEngineHandle engine, ForgeWorldHandle world, Operation operation) noexcept {
    try {
        const auto session = find_session(engine);
        if (!session || session->state.load() != FORGE_ENGINE_STATE_READY)
            return physics3d_error(FORGE_INVALID_HANDLE, "Physics3D: invalid Engine.");
        const auto target = find_world(session, world);
        if (!target) return physics3d_error(FORGE_INVALID_HANDLE, "Physics3D: invalid World.");
        std::lock_guard lock(target->mutex);
        if (!target->world || !target->runner)
            return physics3d_error(FORGE_INVALID_HANDLE, "Physics3D: World disposed.");
        if (target->world_kind != FORGE_WORLD_KIND_3D)
            return physics3d_error(FORGE_INVALID_STATE, "Physics3D: requires a 3D World.");
        return operation(*target);
    } catch (const std::bad_alloc&) {
        return physics3d_error(FORGE_OUT_OF_MEMORY, "Physics3D: allocation failed.");
    } catch (...) {
        return physics3d_error(FORGE_INTERNAL_ERROR, "Physics3D: unexpected backend exception.");
    }
}

/// Validates both public entity ownership and its attached body.
template<class Operation>
ForgeResult with_physics3d_body(ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
                                Operation operation, bool allow_failed = false) noexcept {
    return with_physics3d_world(engine, world, [&](WorldSession& target) {
        if (!target.entities.contains(entity) || !target.world->is_alive(target.entities.at(entity)))
            return physics3d_error(FORGE_INVALID_HANDLE, "Physics3D: invalid Entity.");
        if (!target.physics3d)
            return physics3d_error(FORGE_INVALID_STATE, "Physics3D: solver not enabled.");
        if (target.physics3d_sync_failed && !allow_failed)
            return physics3d_error(FORGE_INVALID_STATE, "Physics3D: solver synchronization stopped.");
        const auto found = target.physics3d_bodies.find(entity);
        if (found == target.physics3d_bodies.end())
            return physics3d_error(FORGE_NOT_FOUND, "Physics3D: entity has no body.");
        return operation(target, found->second);
    });
}

/// Converts the editor's X then Y then Z Euler angles into an XYZW quaternion.
forge::physics3d::Quaternion physics3d_rotation(const Transform3DComponent& pose) noexcept {
    const auto unit = std::numbers::pi / 360.0;
    const auto x=pose.rotation_x_degrees*unit, y=pose.rotation_y_degrees*unit, z=pose.rotation_z_degrees*unit;
    const auto sx=std::sin(x), cx=std::cos(x), sy=std::sin(y), cy=std::cos(y), sz=std::sin(z), cz=std::cos(z);
    return {static_cast<float>(sx*cy*cz-cx*sy*sz), static_cast<float>(cx*sy*cz+sx*cy*sz),
            static_cast<float>(cx*cy*sz-sx*sy*cz), static_cast<float>(cx*cy*cz+sx*sy*sz)};
}

/// Extracts equivalent Euler angles, choosing X=0 at the gimbal singularity.
void physics3d_pose(Transform3DComponent& pose, const forge::physics3d::BodyState& state) noexcept {
    pose.position_x=state.position.x; pose.position_y=state.position.y; pose.position_z=state.position.z;
    const auto q = state.rotation;
    double x=q.x, y=q.y, z=q.z, w=q.w;
    const auto magnitude=std::sqrt(x*x+y*y+z*z+w*w);
    x/=magnitude; y/=magnitude; z/=magnitude; w/=magnitude;
    const auto sine=std::clamp(2*(w*y-z*x),-1.0,1.0);
    const auto degrees=180.0/std::numbers::pi;
    pose.rotation_y_degrees=std::asin(sine)*degrees;
    if (std::abs(sine)>1.0-1e-10) {
        pose.rotation_x_degrees=0.0;
        pose.rotation_z_degrees=std::atan2(2*(w*z-x*y),1-2*(x*x+z*z))*degrees;
    } else {
        pose.rotation_x_degrees=std::atan2(2*(w*x+y*z),1-2*(x*x+y*y))*degrees;
        pose.rotation_z_degrees=std::atan2(2*(w*z+x*y),1-2*(y*y+z*z))*degrees;
    }
}

/// Advances the native solver once, then publishes validated ECS poses in the PhysicsSync safe point.
forge::core::Result<void> step_physics3d(WorldSession& target, forge::ecs::World& world) {
    using forge::core::Result;
    using forge::core::ErrorCode;
    if (target.physics3d_sync_failed)
        return Result<void>::failure({ErrorCode::InvalidState,"physics3d.sync","3D solver synchronization previously stopped."});
    target.physics3d_sync_failed=true;
    try {
        if (!target.physics3d->step())
            return Result<void>::failure({ErrorCode::InvalidState,"physics3d.sync","3D solver stopped."});
        std::array<std::pair<forge::ecs::Entity,Transform3DComponent>,forge::physics3d::max_bodies> poses{};
        std::size_t count=0;
        for (const auto& [handle,id] : target.physics3d_bodies) {
            const auto entity=target.entities.find(handle);
            if (entity==target.entities.end())
                return Result<void>::failure({ErrorCode::NotFound,"physics3d.sync","Missing ECS entity."});
            const auto old=world.get_component<Transform3DComponent>(entity->second);
            if (!old) return Result<void>::failure(old.error());
            const auto state=target.physics3d->state(id);
            if (!state)
                return Result<void>::failure({ErrorCode::InvalidState,"physics3d.sync","Invalid native body state."});
            auto pose=*old.value();
            physics3d_pose(pose,*state);
            if (!forge::abi::runtime::is_valid_transform3d(pose))
                return Result<void>::failure({ErrorCode::InvalidState,"physics3d.sync","Invalid resulting ECS pose."});
            poses[count++]={entity->second,pose};
        }
        for (std::size_t i=0;i<count;++i) {
            const auto result=world.set_component(poses[i].first,poses[i].second);
            if (!result) return result;
        }
        target.physics3d_sync_failed=false;
        return Result<void>::success();
    } catch (const std::bad_alloc&) {
        return Result<void>::failure({ErrorCode::OutOfMemory,"physics3d.sync","Allocation failed."});
    } catch (...) {
        return Result<void>::failure({ErrorCode::InternalError,"physics3d.sync","Unexpected backend error."});
    }
}
#else
/// Exports remain stable in default builds.
template<class... Args>
ForgeResult unsupported_physics3d(Args&&...) noexcept {
    return physics3d_error(FORGE_UNSUPPORTED,"Physics3D: optional Jolt backend is not built.");
}
#endif
} // namespace

extern "C" ForgeResult FORGE_CALL Forge_EnablePhysics3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgePhysics3DConfig* config) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    if (!config) return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: config is null.");
    if (config->struct_size<sizeof(*config)) return physics3d_error(FORGE_BUFFER_TOO_SMALL,"Physics3D: config is undersized.");
    auto gravity_component=[](float v) { return std::isfinite(v) && std::abs(v)<=100.0f; };
    if (!gravity_component(config->gravity_x) || !gravity_component(config->gravity_y) || !gravity_component(config->gravity_z))
        return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: invalid gravity.");
    return with_physics3d_world(engine,world,[&](WorldSession& target) {
        if (target.physics3d || std::abs(target.fixed_delta-1.0/60.0)>1e-9)
            return physics3d_error(FORGE_INVALID_STATE,"Physics3D: requires 60 Hz and no existing solver.");
        auto solver=std::make_unique<forge::physics3d::World>(forge::physics3d::Vec3{config->gravity_x,config->gravity_y,config->gravity_z});
        auto result=target.runner->set_physics_step([owned=&target](forge::ecs::World& ecs,double) {return step_physics3d(*owned,ecs);});
        if (!result) return return_ecs_error(result.error());
        target.physics3d=std::move(solver);
        return FORGE_OK;
    });
#else
    return unsupported_physics3d(engine,world,config);
#endif
}

// Share validation and creation between all additive Physics3D attach entrypoints.
static ForgeResult attach_physics_body3d(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const ForgePhysics3DBodyDesc* description, const ForgePhysics3DMotionDesc* motion, uint32_t rotation_locks=0,
    uint32_t collision_layer=0, uint32_t collision_mask=255, bool sensor=false) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    using namespace forge::physics3d;
    if (!description) return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: body description is null.");
    if (description->struct_size<sizeof(*description)) return physics3d_error(FORGE_BUFFER_TOO_SMALL,"Physics3D: description is undersized.");
    if (motion && motion->struct_size<sizeof(*motion)) return physics3d_error(FORGE_BUFFER_TOO_SMALL,"Physics3D: motion description is undersized.");
    if (description->reserved || (description->motion!=FORGE_PHYSICS_STATIC && description->motion!=FORGE_PHYSICS_DYNAMIC)
        || (description->shape!=FORGE_PHYSICS3D_BOX && description->shape!=FORGE_PHYSICS3D_SPHERE && description->shape!=FORGE_PHYSICS3D_CYLINDER && description->shape!=FORGE_PHYSICS3D_CAPSULE))
        return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: invalid motion, shape or reserved field.");
    return with_physics3d_world(engine,world,[&](WorldSession& target) {
        const auto found=target.entities.find(entity);
        if (found==target.entities.end()) return physics3d_error(FORGE_INVALID_HANDLE,"Physics3D: invalid Entity.");
        if (!target.physics3d) return physics3d_error(FORGE_INVALID_STATE,"Physics3D: solver not enabled.");
        if (target.physics3d_sync_failed) return physics3d_error(FORGE_INVALID_STATE,"Physics3D: solver synchronization stopped.");
        if (target.physics3d_bodies.contains(entity)) return physics3d_error(FORGE_CONFLICT,"Physics3D: body already attached.");
        if (target.physics3d->body_count()>=max_bodies) return physics3d_error(FORGE_RESOURCE_EXHAUSTED,"Physics3D: body limit reached.");
        const auto pose=target.world->get_component<Transform3DComponent>(found->second);
        if (!pose) return return_ecs_error(pose.error());
        const auto& t=*pose.value();
        BodyDescription body;
        body.motion=description->motion==FORGE_PHYSICS_DYNAMIC ? MotionType::Dynamic : MotionType::Static;
        body.shape=description->shape==FORGE_PHYSICS3D_BOX ? ShapeType::Box :
            description->shape==FORGE_PHYSICS3D_SPHERE ? ShapeType::Sphere :
            description->shape==FORGE_PHYSICS3D_CYLINDER ? ShapeType::Cylinder : ShapeType::Capsule;
        body.half_extent={description->half_x,description->half_y,description->half_z};
        body.radius=description->radius;
        body.position={static_cast<float>(t.position_x),static_cast<float>(t.position_y),static_cast<float>(t.position_z)};
        body.rotation=physics3d_rotation(t);
        body.velocity={description->velocity_x,description->velocity_y,description->velocity_z};
        body.density=description->density; body.friction=description->friction;
        body.restitution=description->restitution; body.gravity_factor=description->gravity_factor;
        body.rotation_locks=rotation_locks;
        body.collision_layer=collision_layer; body.collision_mask=collision_mask; body.sensor=sensor;
        if (motion) {
            body.angular_velocity={motion->angular_velocity_x,motion->angular_velocity_y,motion->angular_velocity_z};
            body.linear_damping=motion->linear_damping; body.angular_damping=motion->angular_damping;
        }
        const auto id=target.physics3d->create(body);
        if (!id) return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: body rejected by solver.");
        try {target.physics3d_bodies.emplace(entity,id);}
        catch (...) {target.physics3d->destroy(id); throw;}
        return FORGE_OK;
    });
#else
    return unsupported_physics3d(engine,world,entity,description,motion,rotation_locks,collision_layer,collision_mask,sensor);
#endif
}

extern "C" ForgeResult FORGE_CALL Forge_AttachPhysicsBody3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, const ForgePhysics3DBodyDesc* description) {
    return attach_physics_body3d(engine,world,entity,description,nullptr);
}
extern "C" ForgeResult FORGE_CALL Forge_AttachPhysicsBody3DWithMotion(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const ForgePhysics3DBodyDesc* description, const ForgePhysics3DMotionDesc* motion) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    if (!motion) return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: motion description is null.");
    return attach_physics_body3d(engine,world,entity,description,motion);
#else
    return unsupported_physics3d(engine,world,entity,description,motion);
#endif
}

extern "C" ForgeResult FORGE_CALL Forge_AttachPhysicsBody3DConstrained(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const ForgePhysics3DBodyDesc* description, const ForgePhysics3DMotionDesc* motion, uint32_t rotation_locks) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    if (!motion) return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: motion description is null.");
    return attach_physics_body3d(engine,world,entity,description,motion,rotation_locks);
#else
    return unsupported_physics3d(engine,world,entity,description,motion,rotation_locks);
#endif
}

extern "C" ForgeResult FORGE_CALL Forge_AttachPhysicsBody3DFiltered(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const ForgePhysics3DBodyDesc* description, const ForgePhysics3DMotionDesc* motion, uint32_t rotation_locks,
    const ForgePhysics3DFilterDesc* filter) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    if (!motion || !filter) return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: motion or filter description is null.");
    if (filter->struct_size<sizeof(*filter)) return physics3d_error(FORGE_BUFFER_TOO_SMALL,"Physics3D: filter description is undersized.");
    if (filter->reserved || filter->collision_layer>7 || filter->collision_mask>255)
        return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: invalid collision layer, mask or reserved field.");
    return attach_physics_body3d(engine,world,entity,description,motion,rotation_locks,filter->collision_layer,filter->collision_mask);
#else
    return unsupported_physics3d(engine,world,entity,description,motion,rotation_locks,filter);
#endif
}

/// Attach only a static non-solid volume; no existing solid entrypoint changes meaning.
extern "C" ForgeResult FORGE_CALL Forge_AttachPhysicsSensor3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const ForgePhysics3DBodyDesc* description,const ForgePhysics3DFilterDesc* filter) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    if (!filter) return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: sensor filter description is null.");
    if (filter->struct_size<sizeof(*filter)) return physics3d_error(FORGE_BUFFER_TOO_SMALL,"Physics3D: sensor filter description is undersized.");
    if (filter->reserved || filter->collision_layer>7 || filter->collision_mask>255)
        return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: invalid sensor layer, mask or reserved field.");
    return attach_physics_body3d(engine,world,entity,description,nullptr,0,filter->collision_layer,filter->collision_mask,true);
#else
    return unsupported_physics3d(engine,world,entity,description,filter);
#endif
}

extern "C" ForgeResult FORGE_CALL Forge_DetachPhysicsBody3D(ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    return with_physics3d_body(engine,world,entity,[&](WorldSession& target,forge::physics3d::BodyId id) {
        if (!target.physics3d->destroy(id)) return physics3d_error(FORGE_INVALID_STATE,"Physics3D: body removal failed.");
        target.physics3d_bodies.erase(entity);
        return FORGE_OK;
    },true);
#else
    return unsupported_physics3d(engine,world,entity);
#endif
}

extern "C" ForgeResult FORGE_CALL Forge_GetPhysicsBody3DState(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, ForgePhysics3DBodyState* out_state) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    if (!out_state) return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: output is null.");
    if (out_state->struct_size<sizeof(*out_state)) return physics3d_error(FORGE_BUFFER_TOO_SMALL,"Physics3D: output is undersized.");
    return with_physics3d_body(engine,world,entity,[&](WorldSession& target,forge::physics3d::BodyId id) {
        const auto state=target.physics3d->state(id);
        if (!state) return physics3d_error(FORGE_INVALID_STATE,"Physics3D: body state unavailable.");
        *out_state={sizeof(*out_state),state->motion==forge::physics3d::MotionType::Dynamic?FORGE_PHYSICS_DYNAMIC:FORGE_PHYSICS_STATIC,
            state->position.x,state->position.y,state->position.z,state->rotation.x,state->rotation.y,state->rotation.z,state->rotation.w,
            state->velocity.x,state->velocity.y,state->velocity.z,state->angular_velocity.x,state->angular_velocity.y,state->angular_velocity.z};
        return FORGE_OK;
    });
#else
    return unsupported_physics3d(engine,world,entity,out_state);
#endif
}

extern "C" ForgeResult FORGE_CALL Forge_SetPhysicsBody3DVelocity(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, float x,float y,float z) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    return with_physics3d_body(engine,world,entity,[&](WorldSession& target,forge::physics3d::BodyId id) {
        if (!target.physics3d->set_velocity(id,{x,y,z})) return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: velocity rejected.");
        return FORGE_OK;
    });
#else
    return unsupported_physics3d(engine,world,entity,x,y,z);
#endif
}

extern "C" ForgeResult FORGE_CALL Forge_ApplyPhysicsBody3DImpulse(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, float x,float y,float z) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    return with_physics3d_body(engine,world,entity,[&](WorldSession& target,forge::physics3d::BodyId id) {
        if (!target.physics3d->apply_impulse(id,{x,y,z})) return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: impulse rejected.");
        return FORGE_OK;
    });
#else
    return unsupported_physics3d(engine,world,entity,x,y,z);
#endif
}

extern "C" ForgeResult FORGE_CALL Forge_SetPhysicsBody3DAngularVelocity(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,float x,float y,float z) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    return with_physics3d_body(engine,world,entity,[&](WorldSession& target,forge::physics3d::BodyId id) {
        if (!target.physics3d->set_angular_velocity(id,{x,y,z})) return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: angular velocity rejected.");
        return FORGE_OK;
    });
#else
    return unsupported_physics3d(engine,world,entity,x,y,z);
#endif
}
extern "C" ForgeResult FORGE_CALL Forge_ApplyPhysicsBody3DAngularImpulse(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,float x,float y,float z) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    return with_physics3d_body(engine,world,entity,[&](WorldSession& target,forge::physics3d::BodyId id) {
        if (!target.physics3d->apply_angular_impulse(id,{x,y,z})) return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: angular impulse rejected.");
        return FORGE_OK;
    });
#else
    return unsupported_physics3d(engine,world,entity,x,y,z);
#endif
}

extern "C" ForgeResult FORGE_CALL Forge_QueryPhysics3DSegment(
    ForgeEngineHandle engine, ForgeWorldHandle world,
    const ForgePhysics3DSegmentQuery* query, ForgePhysics3DSegmentHit* out_hit) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    if (!query || !out_hit) return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: query or output is null.");
    if (query->struct_size<sizeof(*query) || out_hit->struct_size<sizeof(*out_hit))
        return physics3d_error(FORGE_BUFFER_TOO_SMALL,"Physics3D: query or output undersized.");
    return with_physics3d_world(engine,world,[&](WorldSession& target) {
        if (!target.physics3d || target.physics3d_sync_failed)
            return physics3d_error(FORGE_INVALID_STATE,"Physics3D: solver not available.");
        forge::physics3d::BodyId ignore{};
        if (query->ignore_entity) {
            if (!target.entities.contains(query->ignore_entity) ||
                !target.world->is_alive(target.entities.at(query->ignore_entity)))
                return physics3d_error(FORGE_INVALID_HANDLE,"Physics3D: ignored entity is not alive in World.");
            auto found=target.physics3d_bodies.find(query->ignore_entity);
            if (found==target.physics3d_bodies.end())
                return physics3d_error(FORGE_NOT_FOUND,"Physics3D: ignored entity has no body.");
            ignore=found->second;
        }
        forge::physics3d::SegmentHit hit{};
        if (!target.physics3d->query_segment({{query->start_x,query->start_y,query->start_z},
            {query->end_x,query->end_y,query->end_z},query->mask,ignore},hit))
            return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: invalid segment or filter.");
        ForgeEntityHandle entity{};
        if (hit.body) {
            for (const auto& binding:target.physics3d_bodies)
                if (binding.second==hit.body) { entity=binding.first; break; }
            if (!entity || !target.entities.contains(entity) || !target.world->is_alive(target.entities.at(entity)))
                return physics3d_error(FORGE_INVALID_STATE,"Physics3D: segment hit binding unavailable.");
        }
        *out_hit={sizeof(*out_hit),entity?1U:0U,entity,hit.fraction,
            hit.point.x,hit.point.y,hit.point.z,hit.normal.x,hit.normal.y,hit.normal.z,0};
        return FORGE_OK;
    });
#else
    return unsupported_physics3d(engine,world,query,out_hit);
#endif
}

extern "C" ForgeResult FORGE_CALL Forge_QueryPhysics3DGround(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgePhysics3DGroundQuery* query,
    ForgePhysics3DGroundHit* out_hit) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    if (!query || !out_hit) return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: ground query or output is null.");
    if (query->struct_size<sizeof(*query) || out_hit->struct_size<sizeof(*out_hit))
        return physics3d_error(FORGE_BUFFER_TOO_SMALL,"Physics3D: ground query or output undersized.");
    return with_physics3d_body(engine,world,query->source_entity,[&](WorldSession& target,forge::physics3d::BodyId source) {
        forge::physics3d::GroundHit hit{};
        if (!target.physics3d->query_ground({source,query->distance,query->min_normal_y,query->mask},hit))
            return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: invalid ground query.");
        ForgeEntityHandle entity{};
        if (hit.body) {
            for (const auto& binding:target.physics3d_bodies)
                if (binding.second==hit.body) {entity=binding.first;break;}
            if (!entity || entity==query->source_entity || !target.entities.contains(entity) ||
                !target.world->is_alive(target.entities.at(entity)))
                return physics3d_error(FORGE_INVALID_STATE,"Physics3D: ground hit binding unavailable.");
        }
        *out_hit={sizeof(*out_hit),entity?1U:0U,entity,hit.fraction,
            hit.point.x,hit.point.y,hit.point.z,hit.normal.x,hit.normal.y,hit.normal.z,0};
        return FORGE_OK;
    });
#else
    return unsupported_physics3d(engine,world,query,out_hit);
#endif
}

/// Read unique entities intersecting the Jolt sphere, without partial writes.
extern "C" ForgeResult FORGE_CALL Forge_OverlapPhysicsSphere3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgePhysics3DSphereQuery* query,
    ForgeEntityHandle* buffer, uint32_t capacity, uint32_t* required_count) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    if (!query || !required_count || (!buffer && capacity!=0) || capacity>forge::physics3d::max_bodies)
        return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: invalid sphere query or output.");
    if (query->struct_size<sizeof(*query))
        return physics3d_error(FORGE_BUFFER_TOO_SMALL,"Physics3D: undersized sphere query.");
    return with_physics3d_world(engine,world,[&](WorldSession& target) {
        if (!target.physics3d || target.physics3d_sync_failed)
            return physics3d_error(FORGE_INVALID_STATE,"Physics3D: solver not available.");
        forge::physics3d::BodyId ignore{};
        if (query->ignore_entity) {
            const auto entity=target.entities.find(query->ignore_entity);
            if (entity==target.entities.end() || !target.world->is_alive(entity->second))
                return physics3d_error(FORGE_INVALID_HANDLE,"Physics3D: invalid ignored Entity.");
            const auto body=target.physics3d_bodies.find(query->ignore_entity);
            if (body==target.physics3d_bodies.end())
                return physics3d_error(FORGE_NOT_FOUND,"Physics3D: ignored entity has no body.");
            ignore=body->second;
        }
        std::vector<forge::physics3d::BodyId> hits;
        if (!target.physics3d->query_sphere_overlap({{query->center_x,query->center_y,query->center_z},
            query->radius,query->mask,ignore},hits))
            return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: invalid sphere geometry or filter.");
        std::vector<ForgeEntityHandle> handles;
        handles.reserve(hits.size());
        for (const auto& [handle,body]:target.physics3d_bodies) {
            if (!std::binary_search(hits.begin(),hits.end(),body)) continue;
            const auto entity=target.entities.find(handle);
            if (entity==target.entities.end() || !target.world->is_alive(entity->second))
                return physics3d_error(FORGE_INVALID_STATE,"Physics3D: overlap entity unavailable.");
            handles.push_back(handle);
        }
        if (handles.size()!=hits.size())
            return physics3d_error(FORGE_INVALID_STATE,"Physics3D: overlap binding unavailable.");
        std::sort(handles.begin(),handles.end());
        const auto count=static_cast<uint32_t>(handles.size());
        if (capacity<count) {
            *required_count=count;
            return physics3d_error(FORGE_BUFFER_TOO_SMALL,"Physics3D: sphere output too small.");
        }
        if (count) std::copy(handles.begin(),handles.end(),buffer);
        *required_count=count;
        return FORGE_OK;
    });
#else
    return unsupported_physics3d(engine,world,query,buffer,capacity,required_count);
#endif
}

#if defined(FORGE_PHYSICS_HAS_JOLT)
namespace {
/// Validate full live counterpart binding before copying either kind of contact snapshot.
ForgeResult copy_physics3d_contacts(WorldSession& target,ForgeEntityHandle entity,
    const std::vector<forge::physics3d::BodyId>& contacts,ForgeEntityHandle* buffer,uint32_t capacity,uint32_t* required_count) {
    std::vector<ForgeEntityHandle> handles;handles.reserve(contacts.size());
    for(const auto& [handle,body]:target.physics3d_bodies) {
        if(!std::binary_search(contacts.begin(),contacts.end(),body))continue;
        const auto mapped=target.entities.find(handle);
        if(handle==entity||mapped==target.entities.end()||!target.world->is_alive(mapped->second))
            return physics3d_error(FORGE_INVALID_STATE,"Physics3D: contact entity unavailable.");
        handles.push_back(handle);
    }
    if(handles.size()!=contacts.size())return physics3d_error(FORGE_INVALID_STATE,"Physics3D: contact binding unavailable.");
    std::sort(handles.begin(),handles.end());
    const auto count=static_cast<uint32_t>(handles.size());
    if(capacity<count) {
        *required_count=count;
        return physics3d_error(FORGE_BUFFER_TOO_SMALL,"Physics3D: contact output too small.");
    }
    if(count)std::copy(handles.begin(),handles.end(),buffer);
    *required_count=count;
    return FORGE_OK;
}
} // namespace
#endif

/// Read only the last successful solver step's contact cache; validate every public ECS counterpart.
extern "C" ForgeResult FORGE_CALL Forge_GetPhysicsBody3DLastStepContacts(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    ForgeEntityHandle* buffer, uint32_t capacity, uint32_t* required_count) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    if (!required_count || (!buffer && capacity!=0) || capacity>forge::physics3d::max_bodies)
        return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: invalid contact output.");
    return with_physics3d_body(engine,world,entity,[&](WorldSession& target,forge::physics3d::BodyId id) {
        std::vector<forge::physics3d::BodyId> contacts;
        if (!target.physics3d->last_step_contacts(id,contacts))
            return physics3d_error(FORGE_INVALID_STATE,"Physics3D: contact snapshot unavailable.");
        return copy_physics3d_contacts(target,entity,contacts,buffer,capacity,required_count);
    });
#else
    return unsupported_physics3d(engine,world,entity,buffer,capacity,required_count);
#endif
}

/// Read the live persistent pair or the non-consuming begin/end snapshot after the last fixed step.
extern "C" ForgeResult FORGE_CALL Forge_GetPhysicsBody3DContacts(
    ForgeEngineHandle engine,ForgeWorldHandle world,ForgeEntityHandle entity,uint32_t contact_set,
    ForgeEntityHandle* buffer,uint32_t capacity,uint32_t* required_count) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    if(contact_set>FORGE_CONTACT3D_ENDED||!required_count||(!buffer&&capacity!=0)||capacity>forge::physics3d::max_bodies)
        return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: invalid persistent contact query.");
    return with_physics3d_body(engine,world,entity,[&](WorldSession& target,forge::physics3d::BodyId id) {
        std::vector<forge::physics3d::BodyId> contacts;
        if(!target.physics3d->contacts(id,static_cast<forge::physics3d::ContactSet>(contact_set),contacts))
            return physics3d_error(FORGE_INVALID_STATE,"Physics3D: persistent contact snapshot unavailable.");
        return copy_physics3d_contacts(target,entity,contacts,buffer,capacity,required_count);
    });
#else
    return unsupported_physics3d(engine,world,entity,contact_set,buffer,capacity,required_count);
#endif
}

/// Copy only non-solid sensor pairs; the existing solid contact APIs remain independent.
extern "C" ForgeResult FORGE_CALL Forge_GetPhysicsBody3DSensorContacts(
    ForgeEngineHandle engine,ForgeWorldHandle world,ForgeEntityHandle entity,uint32_t contact_set,
    ForgeEntityHandle* buffer,uint32_t capacity,uint32_t* required_count) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    if(contact_set>FORGE_CONTACT3D_ENDED||!required_count||(!buffer&&capacity!=0)||capacity>forge::physics3d::max_bodies)
        return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: invalid sensor contact query.");
    return with_physics3d_body(engine,world,entity,[&](WorldSession& target,forge::physics3d::BodyId id) {
        std::vector<forge::physics3d::BodyId> contacts;
        if(!target.physics3d->sensor_contacts(id,static_cast<forge::physics3d::ContactSet>(contact_set),contacts))
            return physics3d_error(FORGE_INVALID_STATE,"Physics3D: sensor contact snapshot unavailable.");
        return copy_physics3d_contacts(target,entity,contacts,buffer,capacity,required_count);
    });
#else
    return unsupported_physics3d(engine,world,entity,contact_set,buffer,capacity,required_count);
#endif
}

#if defined(FORGE_PHYSICS_HAS_JOLT)
namespace {
/// Require the enabled and synchronized solver before any joint command or snapshot.
template<class Operation>
ForgeResult with_physics3d_joint_world(ForgeEngineHandle engine, ForgeWorldHandle world, Operation operation) noexcept {
    return with_physics3d_world(engine,world,[&](WorldSession& target) {
        if(!target.physics3d||target.physics3d_sync_failed)
            return physics3d_error(FORGE_INVALID_STATE,"Physics3D: joint solver unavailable.");
        return operation(target);
    });
}
}
#endif

/// Bind two live public EntityHandles to one real solver joint, publishing only on success.
extern "C" ForgeResult FORGE_CALL Forge_CreatePhysicsDistanceJoint3D(
    ForgeEngineHandle engine,ForgeWorldHandle world,const ForgePhysics3DDistanceJointDesc* description,
    ForgePhysics3DJointHandle* out_joint) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    if(!description||!out_joint)return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: joint description/output required.");
    if(description->struct_size<sizeof(*description))return physics3d_error(FORGE_BUFFER_TOO_SMALL,"Physics3D: joint description undersized.");
    if(description->reserved||description->reserved2||description->first_entity==description->second_entity)
        return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: reserved field or duplicate joint endpoint.");
    return with_physics3d_joint_world(engine,world,[&](WorldSession& target) {
        const auto first=target.entities.find(description->first_entity),second=target.entities.find(description->second_entity);
        if(first==target.entities.end()||second==target.entities.end()||!target.world->is_alive(first->second)||!target.world->is_alive(second->second))
            return physics3d_error(FORGE_INVALID_HANDLE,"Physics3D: invalid joint endpoint.");
        const auto a=target.physics3d_bodies.find(description->first_entity),b=target.physics3d_bodies.find(description->second_entity);
        if(a==target.physics3d_bodies.end()||b==target.physics3d_bodies.end())
            return physics3d_error(FORGE_NOT_FOUND,"Physics3D: joint endpoint has no attached body.");
        if(target.physics3d->distance_joint_count()>=forge::physics3d::max_distance_joints)
            return physics3d_error(FORGE_RESOURCE_EXHAUSTED,"Physics3D: joint capacity reached.");
        const forge::physics3d::DistanceJointDescription joint{a->second,b->second,
            {description->anchor_first_x,description->anchor_first_y,description->anchor_first_z},
            {description->anchor_second_x,description->anchor_second_y,description->anchor_second_z},
            description->rest_length,description->hertz,description->damping_ratio};
        const auto id=target.physics3d->create_distance_joint(joint);
        if(!id)return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: invalid distance joint.");
        *out_joint=id;
        return FORGE_OK;
    });
#else
    return unsupported_physics3d(engine,world,description,out_joint);
#endif
}

/// Destroy a joint without changing either endpoint's entity or body attachment.
extern "C" ForgeResult FORGE_CALL Forge_DestroyPhysicsJoint3D(
    ForgeEngineHandle engine,ForgeWorldHandle world,ForgePhysics3DJointHandle joint) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    return with_physics3d_joint_world(engine,world,[&](WorldSession& target) {
        if(!target.physics3d->destroy_joint(joint))return physics3d_error(FORGE_INVALID_HANDLE,"Physics3D: stale or foreign joint.");
        return FORGE_OK;
    });
#else
    return unsupported_physics3d(engine,world,joint);
#endif
}

/// Convert native body IDs to live public handles and publish one complete joint snapshot.
extern "C" ForgeResult FORGE_CALL Forge_GetPhysicsDistanceJoint3D(
    ForgeEngineHandle engine,ForgeWorldHandle world,ForgePhysics3DJointHandle joint,ForgePhysics3DDistanceJointState* out_state) {
#if defined(FORGE_PHYSICS_HAS_JOLT)
    if(!out_state)return physics3d_error(FORGE_INVALID_ARGUMENT,"Physics3D: joint state output required.");
    if(out_state->struct_size<sizeof(*out_state))return physics3d_error(FORGE_BUFFER_TOO_SMALL,"Physics3D: joint state undersized.");
    return with_physics3d_joint_world(engine,world,[&](WorldSession& target) {
        const auto value=target.physics3d->distance_joint_state(joint);
        if(!value)return physics3d_error(FORGE_INVALID_HANDLE,"Physics3D: stale or foreign joint.");
        ForgeEntityHandle first{},second{};
        for(const auto& [entity,body]:target.physics3d_bodies) {
            if(body==value->first)first=entity;
            if(body==value->second)second=entity;
        }
        if(!first||!second||!target.entities.contains(first)||!target.entities.contains(second)||
            !target.world->is_alive(target.entities.at(first))||!target.world->is_alive(target.entities.at(second)))
            return physics3d_error(FORGE_INTERNAL_ERROR,"Physics3D: joint endpoint identity missing.");
        *out_state=ForgePhysics3DDistanceJointState{sizeof(*out_state),0,first,second,
            value->world_anchor_first.x,value->world_anchor_first.y,value->world_anchor_first.z,
            value->world_anchor_second.x,value->world_anchor_second.y,value->world_anchor_second.z,
            value->rest_length,value->current_length,value->hertz,value->damping_ratio};
        return FORGE_OK;
    });
#else
    return unsupported_physics3d(engine,world,joint,out_state);
#endif
}

namespace {
#if defined(FORGE_PHYSICS_HAS_BOX2D)
/// Report a stable ABI error with a diagnostic for rejected physics commands.
ForgeResult physics_error(ForgeResult result, const char* message) noexcept {
    set_thread_error(message);
    return result;
}

/// Lock the owning World and contain native exceptions at the C ABI boundary.
template<class Operation>
ForgeResult with_physics_world(ForgeEngineHandle engine, ForgeWorldHandle world, Operation operation) noexcept {
    try {
        const auto session = find_session(engine);
        if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
            set_thread_error("Physics2D: invalid Engine.");
            return FORGE_INVALID_HANDLE;
        }
        const auto target = find_world(session, world);
        if (!target) {
            set_thread_error("Physics2D: invalid World.");
            return FORGE_INVALID_HANDLE;
        }
        std::lock_guard lock(target->mutex);
        if (!target->world || !target->runner) {
            set_thread_error("Physics2D: World disposed.");
            return FORGE_INVALID_HANDLE;
        }
        return operation(*target);
    } catch (const std::bad_alloc&) {
        set_thread_error("Physics2D: allocation failed.");
        return FORGE_OUT_OF_MEMORY;
    } catch (...) {
        set_thread_error("Physics2D: unexpected backend exception.");
        return FORGE_INTERNAL_ERROR;
    }
}

/// Validate the per-entity attachment, including world/handle ownership.
template<class Operation>
ForgeResult with_physics_body(ForgeEngineHandle engine, ForgeWorldHandle world,
                             ForgeEntityHandle entity, Operation operation) noexcept {
    return with_physics_world(engine, world, [&](WorldSession& target) {
        if (!target.entities.contains(entity) || !target.world->is_alive(target.entities.at(entity))) {
            set_thread_error("Physics2D: invalid Entity.");
            return FORGE_INVALID_HANDLE;
        }
        if (!target.physics) {
            set_thread_error("Physics2D: World physics is not enabled.");
            return FORGE_INVALID_STATE;
        }
        const auto body = target.physics_bodies.find(entity);
        if (body == target.physics_bodies.end()) {
            set_thread_error("Physics2D: Entity has no body.");
            return FORGE_NOT_FOUND;
        }
        return operation(target, body->second);
    });
}

/// Publish authoritative physics results at the ECS safe point before PhysicsSync.
forge::core::Result<void> step_physics(WorldSession& target, forge::ecs::World& world) {
    using forge::core::Result;
    using forge::core::ErrorCode;
    using forge::abi::runtime::Transform2DComponent;
    try {
        target.physics->step();
        // Validate every result before publishing any pose.
        std::vector<std::pair<forge::ecs::Entity, Transform2DComponent>> poses;
        poses.reserve(target.physics_bodies.size());
        for (auto [handle, id] : target.physics_bodies) {
            const auto entity = target.entities.find(handle);
            if (entity == target.entities.end())
                return Result<void>::failure({ErrorCode::NotFound, "physics2d.sync", "Missing ECS entity."});
            const auto old = world.get_component<Transform2DComponent>(entity->second);
            if (!old) return Result<void>::failure(old.error());
            const auto state = target.physics->state(id);
            if (!state)
                return Result<void>::failure({ErrorCode::NotFound, "physics2d.sync", "Missing body."});
            auto value = *old.value();
            value.position_x = state->position.x * target.units_per_metre;
            value.position_y = state->position.y * target.units_per_metre;
            value.rotation_degrees = state->angle * (180.0 / std::numbers::pi);
            if (!forge::abi::runtime::is_valid_transform2d(value))
                return Result<void>::failure({ErrorCode::InvalidState, "physics2d.sync", "Body left supported ECS coordinate bounds."});
            poses.emplace_back(entity->second, value);
        }
        for (const auto& [entity, value] : poses) {
            auto result = world.set_component(entity, value);
            if (!result) return result;
        }
        return Result<void>::success();
    } catch (const std::bad_alloc&) {
        return Result<void>::failure({ErrorCode::OutOfMemory, "physics2d.sync", "Physics result allocation failed."});
    } catch (...) {
        return Result<void>::failure({ErrorCode::InternalError, "physics2d.sync", "Unexpected backend error."});
    }
}
#else
/// Preserve identical ABI exports in dependency-free builds.
template<class... Args>
ForgeResult unsupported_physics(Args&&...) noexcept {
    set_thread_error("Physics2D: optional Box2D backend is not built.");
    return FORGE_UNSUPPORTED;
}
#endif
} // namespace

/// Enables the independent solver using the existing World clock.
extern "C" ForgeResult FORGE_CALL Forge_EnablePhysics2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgePhysics2DConfig* config) {
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    if (!config) return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: config is null.");
    if (config->struct_size < sizeof(*config)) return physics_error(FORGE_BUFFER_TOO_SMALL, "Physics2D: config is undersized.");
    if (!std::isfinite(config->units_per_metre) || config->units_per_metre < 0.1f
        || config->units_per_metre > 10000 || !std::isfinite(config->gravity_x)
        || !std::isfinite(config->gravity_y) || std::abs(config->gravity_x) > 10000
        || std::abs(config->gravity_y) > 10000) {
        set_thread_error("Physics2D: invalid gravity or units.");
        return FORGE_INVALID_ARGUMENT;
    }
    return with_physics_world(engine, world, [&](WorldSession& target) {
        if (target.physics || target.world_kind != FORGE_WORLD_KIND_2D ||
            std::abs(target.fixed_delta - 1.0 / 60.0) > 1e-9) {
            set_thread_error("Physics2D: only a 60 Hz 2D world without a solver can be enabled.");
            return FORGE_INVALID_STATE;
        }
        auto physics = std::make_unique<forge::physics2d::World>(
            forge::physics2d::Vec2{config->gravity_x, config->gravity_y});
        auto result = target.runner->set_physics_step(
            [session = &target](forge::ecs::World& ecs, double) { return step_physics(*session, ecs); });
        if (!result) return return_ecs_error(result.error());
        target.units_per_metre = config->units_per_metre;
        target.physics = std::move(physics);
        return FORGE_OK;
    });
#else
    return unsupported_physics(engine, world, config);
#endif
}

/// Attaches a compound body to the current ECS transform. Shape units are explicit.
extern "C" ForgeResult FORGE_CALL Forge_AttachPhysicsBody2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const ForgePhysics2DBodyDesc* description, const ForgePhysics2DBox* boxes, uint32_t count) {
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    using namespace forge::physics2d;
    if (!description || !boxes || count == 0 || count > 4096) return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: invalid shape array.");
    if (description->struct_size < sizeof(*description)) return physics_error(FORGE_BUFFER_TOO_SMALL, "Physics2D: body description is undersized.");
    if (description->motion < FORGE_PHYSICS_STATIC || description->motion > FORGE_PHYSICS_DYNAMIC
        || (description->flags & ~FORGE_PHYSICS_FIXED_ROTATION) != 0) return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: invalid body motion or flags.");
    return with_physics_world(engine, world, [&](WorldSession& target) {
        const auto found = target.entities.find(entity);
        if (found == target.entities.end()) return physics_error(FORGE_INVALID_HANDLE, "Physics2D: invalid Entity.");
        if (!target.physics) return physics_error(FORGE_INVALID_STATE, "Physics2D: solver not enabled.");
        if (target.physics_bodies.contains(entity)) return physics_error(FORGE_CONFLICT, "Physics2D: body already attached.");
        const auto pose = target.world->get_component<forge::abi::runtime::Transform2DComponent>(found->second);
        if (!pose) return return_ecs_error(pose.error());
        const auto& t = *pose.value();
        BodyDescription body;
        body.motion = static_cast<Motion>(description->motion - 1);
        body.position = {static_cast<float>(t.position_x / target.units_per_metre),
            static_cast<float>(t.position_y / target.units_per_metre)};
        body.angle = static_cast<float>(std::remainder(t.rotation_degrees, 360.0) * std::numbers::pi / 180.0);
        body.velocity = {description->velocity_x, description->velocity_y};
        body.angular_velocity = description->angular_velocity;
        body.gravity_scale = description->gravity_scale;
        body.linear_damping = description->linear_damping;
        body.angular_damping = description->angular_damping;
        body.fixed_rotation = (description->flags & FORGE_PHYSICS_FIXED_ROTATION) != 0;
        body.boxes.reserve(count);
        for (uint32_t i = 0; i < count; ++i) {
            const auto& b = boxes[i];
            if (b.layer >= 8 || b.mask > 255 || (b.flags & ~(FORGE_PHYSICS_SENSOR | FORGE_PHYSICS_ONE_WAY)) != 0)
                return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: invalid shape layer, mask or flags.");
            body.boxes.push_back({{b.center_x,b.center_y},{b.half_width,b.half_height},b.angle_radians,
                b.density,b.friction,b.restitution,static_cast<uint8_t>(b.layer),static_cast<uint8_t>(b.mask),
                (b.flags & FORGE_PHYSICS_SENSOR) != 0, (b.flags & FORGE_PHYSICS_ONE_WAY) != 0});
        }
        const auto id = target.physics->create(body);
        if (!id) {
            set_thread_error("Physics2D: invalid body geometry or parameters.");
            return FORGE_INVALID_ARGUMENT;
        }
        try { target.physics_bodies.emplace(entity, id); }
        catch (...) { target.physics->destroy(id); throw; }
        return FORGE_OK;
    });
#else
    return unsupported_physics(engine, world, entity, description, boxes, count);
#endif
}

/// Detaches the solver body without deleting the ECS entity.
extern "C" ForgeResult FORGE_CALL Forge_RemovePhysicsBody2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity) {
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    return with_physics_body(engine, world, entity, [&](WorldSession& target, auto id) {
        if (!target.physics->destroy(id)) return physics_error(FORGE_INTERNAL_ERROR, "Physics2D: body missing from solver.");
        target.physics_bodies.erase(entity);
        return FORGE_OK;
    });
#else
    return unsupported_physics(engine, world, entity);
#endif
}

/// Bypass one-way contacts on a single body without changing the level or collision layers.
extern "C" ForgeResult FORGE_CALL Forge_DropThrough2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity) {
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    return with_physics_body(engine, world, entity, [&](WorldSession& target, auto id) {
        if (!target.physics->drop_through(id)) return physics_error(FORGE_INVALID_ARGUMENT, "Expected dynamic body.");
        return FORGE_OK;
    });
#else
    return unsupported_physics(engine, world, entity);
#endif
}

/// Commands are serialized with the solver step and affect only the requested body.
extern "C" ForgeResult FORGE_CALL Forge_ApplyPhysicsImpulse2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, float x, float y) {
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    return with_physics_body(engine, world, entity, [&](WorldSession& target, auto id) {
        if (!target.physics->impulse(id, {x,y})) return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: invalid impulse or body motion.");
        return FORGE_OK;
    });
#else
    return unsupported_physics(engine, world, entity, x, y);
#endif
}

/// Sets the linear velocity of an attached movable body.
extern "C" ForgeResult FORGE_CALL Forge_SetPhysicsVelocity2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, float x, float y) {
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    return with_physics_body(engine, world, entity, [&](WorldSession& target, auto id) {
        if (!target.physics->velocity(id, {x,y})) return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: invalid velocity or body motion.");
        return FORGE_OK;
    });
#else
    return unsupported_physics(engine, world, entity, x, y);
#endif
}

/// Set angular velocity without changing position, linear motion, or authored transforms.
extern "C" ForgeResult FORGE_CALL Forge_SetPhysicsAngularVelocity2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, float value) {
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    return with_physics_body(engine, world, entity, [&](WorldSession& target, auto id) {
        if (!target.physics->angular_velocity(id, value))
            return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: invalid angular velocity or locked/non-dynamic body.");
        return FORGE_OK;
    });
#else
    return unsupported_physics(engine, world, entity, value);
#endif
}

/// Apply angular impulse to the attached solver body at the same safe point as linear impulse.
extern "C" ForgeResult FORGE_CALL Forge_ApplyPhysicsAngularImpulse2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, float value) {
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    return with_physics_body(engine, world, entity, [&](WorldSession& target, auto id) {
        if (!target.physics->angular_impulse(id, value))
            return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: invalid angular impulse or locked/non-dynamic body.");
        return FORGE_OK;
    });
#else
    return unsupported_physics(engine, world, entity, value);
#endif
}

/// Copies the current physics data while preserving trailing caller extension bytes.
extern "C" ForgeResult FORGE_CALL Forge_GetPhysicsBodyState2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, ForgePhysics2DBodyState* out_state) {
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    if (!out_state) return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: output state is null.");
    if (out_state->struct_size < sizeof(*out_state)) return physics_error(FORGE_BUFFER_TOO_SMALL, "Physics2D: output state is undersized.");
    return with_physics_body(engine, world, entity, [&](WorldSession& target, auto id) {
        const auto value = target.physics->state(id);
        if (!value) return physics_error(FORGE_INTERNAL_ERROR, "Physics2D: body state unavailable.");
        *out_state = {sizeof(*out_state), value->velocity.x, value->velocity.y, value->angular_velocity, value->mass};
        return FORGE_OK;
    });
#else
    return unsupported_physics(engine, world, entity, out_state);
#endif
}

/// Shared output contract for the two bounded native physics-neighbor snapshots.
static ForgeResult copy_physics_neighbors(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    ForgeEntityHandle* buffer, uint32_t capacity, uint32_t* required_count, bool sensor) {
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    using namespace forge::physics2d;
    if (!required_count || (!buffer && capacity != 0) || capacity > max_contact_pairs)
        return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: invalid contact output.");
    return with_physics_body(engine, world, entity, [&](WorldSession& target, auto id) {
        const auto snapshot = sensor ? target.physics->overlapping(id) : target.physics->contacting(id);
        if (snapshot.status == ContactStatus::NotSensor)
            return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: body has no sensor shape.");
        if (snapshot.status == ContactStatus::ResourceExhausted)
            return physics_error(FORGE_RESOURCE_EXHAUSTED, "Physics2D: contact pair limit exceeded.");
        if (snapshot.status != ContactStatus::Success)
            return physics_error(FORGE_INTERNAL_ERROR, "Physics2D: contact snapshot unavailable.");
        std::vector<ForgeEntityHandle> handles;
        handles.reserve(snapshot.bodies.size());
        for (const auto& [handle, body] : target.physics_bodies) {
            if (std::binary_search(snapshot.bodies.begin(), snapshot.bodies.end(), body)) {
                if (!target.entities.contains(handle) || !target.world->is_alive(target.entities.at(handle)))
                    return physics_error(FORGE_INTERNAL_ERROR, "Physics2D: stale contact entity.");
                handles.push_back(handle);
            }
        }
        if (handles.size() != snapshot.bodies.size())
            return physics_error(FORGE_INTERNAL_ERROR, "Physics2D: missing contact entity.");
        const auto count = static_cast<uint32_t>(handles.size());
        if (capacity < count) {
            *required_count = count;
            return physics_error(FORGE_BUFFER_TOO_SMALL, "Physics2D: contact output too small.");
        }
        if (count != 0) std::copy(handles.begin(), handles.end(), buffer);
        *required_count = count;
        return FORGE_OK;
    });
#else
    return unsupported_physics(engine, world, entity, buffer, capacity, required_count, sensor);
#endif
}

/// Copies solid contacts without mutating the solver or ECS.
extern "C" ForgeResult FORGE_CALL Forge_GetPhysicsContacts2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    ForgeEntityHandle* buffer, uint32_t capacity, uint32_t* required_count) {
    return copy_physics_neighbors(engine, world, entity, buffer, capacity, required_count, false);
}

/// Copies sensor overlaps without mutating the solver or ECS.
extern "C" ForgeResult FORGE_CALL Forge_GetPhysicsSensorOverlaps2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle sensor,
    ForgeEntityHandle* buffer, uint32_t capacity, uint32_t* required_count) {
    return copy_physics_neighbors(engine, world, sensor, buffer, capacity, required_count, true);
}

/// Converts world-unit query coordinates once, maps the native hit to an alive local EntityHandle.
extern "C" ForgeResult FORGE_CALL Forge_RaycastPhysics2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgePhysics2DRay* query,
    ForgePhysics2DRayHit* out_hit) {
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    using namespace forge::physics2d;
    if (!query || !out_hit) return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: null ray query or output.");
    if (query->struct_size < sizeof(*query) || out_hit->struct_size < sizeof(*out_hit))
        return physics_error(FORGE_BUFFER_TOO_SMALL, "Physics2D: undersized ray structure.");
    if (query->layer >= 8 || query->mask > 255 || (query->flags & ~FORGE_PHYSICS_RAY_INCLUDE_SENSORS) != 0)
        return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: invalid ray filter.");
    return with_physics_world(engine, world, [&](WorldSession& target) {
        if (!target.physics) return physics_error(FORGE_INVALID_STATE, "Physics2D: solver not enabled.");
        BodyId ignored = 0;
        if (query->ignore_entity != 0) {
            const auto entity = target.entities.find(query->ignore_entity);
            if (entity == target.entities.end() || !target.world->is_alive(entity->second))
                return physics_error(FORGE_INVALID_HANDLE, "Physics2D: invalid ignored Entity.");
            const auto body = target.physics_bodies.find(query->ignore_entity);
            if (body != target.physics_bodies.end()) ignored = body->second;
        }
        // Check before narrowing: huge finite doubles must never be converted to out-of-range floats.
        const auto coordinate = [&](double value) { return std::isfinite(value) &&
            std::abs(value / target.units_per_metre) <= 100000.0; };
        if (!coordinate(query->start_x) || !coordinate(query->start_y) ||
            !coordinate(query->end_x) || !coordinate(query->end_y))
            return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: ray coordinates out of range.");
        const RayQuery ray{{static_cast<float>(query->start_x / target.units_per_metre),
            static_cast<float>(query->start_y / target.units_per_metre)},
            {static_cast<float>(query->end_x / target.units_per_metre),
            static_cast<float>(query->end_y / target.units_per_metre)},
            static_cast<uint8_t>(query->layer), static_cast<uint8_t>(query->mask),
            (query->flags & FORGE_PHYSICS_RAY_INCLUDE_SENSORS) != 0, ignored};
        const auto snapshot = target.physics->raycast(ray);
        if (snapshot.status == RayStatus::InvalidArgument)
            return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: invalid ray segment.");
        if (snapshot.status == RayStatus::ResourceExhausted)
            return physics_error(FORGE_RESOURCE_EXHAUSTED, "Physics2D: ray candidate limit exceeded.");
        if (snapshot.status != RayStatus::Success)
            return physics_error(FORGE_INTERNAL_ERROR, "Physics2D: ray snapshot unavailable.");
        ForgePhysics2DRayHit result{sizeof(ForgePhysics2DRayHit), 0, 0, 0, 0, 0, 0, 0, 0};
        if (snapshot.hit) {
            const auto& hit = *snapshot.hit;
            const auto body = std::find_if(target.physics_bodies.begin(), target.physics_bodies.end(),
                [&](const auto& entry) { return entry.second == hit.body; });
            if (body == target.physics_bodies.end() || !target.entities.contains(body->first) ||
                !target.world->is_alive(target.entities.at(body->first)))
                return physics_error(FORGE_INTERNAL_ERROR, "Physics2D: ray Entity unavailable.");
            result = {sizeof(result), 1, body->first, hit.point.x * target.units_per_metre,
                hit.point.y * target.units_per_metre, hit.normal.x, hit.normal.y, hit.fraction, 0};
        }
        *out_hit = result;
        return FORGE_OK;
    });
#else
    return unsupported_physics(engine, world, query, out_hit);
#endif
}

/// Read unique entities intersecting an oriented area with no partial result writes.
extern "C" ForgeResult FORGE_CALL Forge_OverlapPhysicsArea2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgePhysics2DArea* query,
    ForgeEntityHandle* buffer, uint32_t capacity, uint32_t* required_count) {
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    using namespace forge::physics2d;
    if (!query || !required_count || (!buffer && capacity != 0) || capacity > max_area_candidates)
        return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: invalid area query/output.");
    if (query->struct_size < sizeof(*query))
        return physics_error(FORGE_BUFFER_TOO_SMALL, "Physics2D: undersized area structure.");
    if (query->layer >= 8 || query->mask > 255 || (query->flags & ~FORGE_PHYSICS_AREA_INCLUDE_SENSORS) != 0)
        return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: invalid area filter.");
    return with_physics_world(engine, world, [&](WorldSession& target) {
        if (!target.physics) return physics_error(FORGE_INVALID_STATE, "Physics2D: solver not enabled.");
        BodyId ignored = 0;
        if (query->ignore_entity != 0) {
            const auto entity = target.entities.find(query->ignore_entity);
            if (entity == target.entities.end() || !target.world->is_alive(entity->second))
                return physics_error(FORGE_INVALID_HANDLE, "Physics2D: invalid ignored Entity.");
            const auto body = target.physics_bodies.find(query->ignore_entity);
            if (body != target.physics_bodies.end()) ignored = body->second;
        }
        const auto coordinate = [&](double value, double limit) {
            return std::isfinite(value) && std::abs(value / target.units_per_metre) <= limit;
        };
        if (!coordinate(query->center_x, 100000) || !coordinate(query->center_y, 100000) ||
            !coordinate(query->half_extent_x, 1000) || !coordinate(query->half_extent_y, 1000) ||
            !std::isfinite(query->angle) || std::abs(query->angle) > 100)
            return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: area geometry out of range.");
        const AreaQuery area{{static_cast<float>(query->center_x / target.units_per_metre),
            static_cast<float>(query->center_y / target.units_per_metre)},
            {static_cast<float>(query->half_extent_x / target.units_per_metre),
            static_cast<float>(query->half_extent_y / target.units_per_metre)},
            static_cast<float>(query->angle), static_cast<uint8_t>(query->layer),
            static_cast<uint8_t>(query->mask), (query->flags & FORGE_PHYSICS_AREA_INCLUDE_SENSORS) != 0, ignored};
        const auto snapshot = target.physics->overlap_area(area);
        if (snapshot.status == AreaStatus::InvalidArgument)
            return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: invalid area geometry.");
        if (snapshot.status == AreaStatus::ResourceExhausted)
            return physics_error(FORGE_RESOURCE_EXHAUSTED, "Physics2D: area candidate limit exceeded.");
        if (snapshot.status != AreaStatus::Success)
            return physics_error(FORGE_INTERNAL_ERROR, "Physics2D: area snapshot unavailable.");
        std::vector<ForgeEntityHandle> handles;
        handles.reserve(snapshot.bodies.size());
        for (const auto& [handle, body] : target.physics_bodies) {
            if (std::binary_search(snapshot.bodies.begin(), snapshot.bodies.end(), body)) {
                if (!target.entities.contains(handle) || !target.world->is_alive(target.entities.at(handle)))
                    return physics_error(FORGE_INTERNAL_ERROR, "Physics2D: stale area Entity.");
                handles.push_back(handle);
            }
        }
        if (handles.size() != snapshot.bodies.size())
            return physics_error(FORGE_INTERNAL_ERROR, "Physics2D: missing area Entity.");
        const auto count = static_cast<uint32_t>(handles.size());
        if (capacity < count) {
            *required_count = count;
            return physics_error(FORGE_BUFFER_TOO_SMALL, "Physics2D: area output too small.");
        }
        if (count != 0) std::copy(handles.begin(), handles.end(), buffer);
        *required_count = count;
        return FORGE_OK;
    });
#else
    return unsupported_physics(engine, world, query, buffer, capacity, required_count);
#endif
}

/// Create a bounded world-local distance joint with atomic handle publication.
extern "C" ForgeResult FORGE_CALL Forge_CreatePhysicsDistanceJoint2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgePhysics2DDistanceJoint* description,
    ForgePhysicsJointHandle* out_joint) {
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    using namespace forge::physics2d;
    if (!description || !out_joint) return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: joint description/output required.");
    if (description->struct_size < sizeof(*description))
        return physics_error(FORGE_BUFFER_TOO_SMALL, "Physics2D: joint description undersized.");
    if ((description->flags & ~(FORGE_PHYSICS_JOINT_SPRING | FORGE_PHYSICS_JOINT_COLLIDE_CONNECTED)) != 0 ||
        description->first_entity == description->second_entity)
        return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: invalid joint flags or duplicate endpoint.");
    return with_physics_world(engine, world, [&](WorldSession& target) {
        if (!target.physics) return physics_error(FORGE_INVALID_STATE, "Physics2D: solver not enabled.");
        const auto first = target.entities.find(description->first_entity);
        const auto second = target.entities.find(description->second_entity);
        if (first == target.entities.end() || second == target.entities.end() ||
            !target.world->is_alive(first->second) || !target.world->is_alive(second->second))
            return physics_error(FORGE_INVALID_HANDLE, "Physics2D: invalid joint endpoint.");
        const auto a = target.physics_bodies.find(description->first_entity);
        const auto b = target.physics_bodies.find(description->second_entity);
        if (a == target.physics_bodies.end() || b == target.physics_bodies.end())
            return physics_error(FORGE_NOT_FOUND, "Physics2D: joint endpoint has no body.");
        const auto metres = [&](double value) { return value / target.units_per_metre; };
        const auto bounded = [&](double value) { return std::isfinite(value) && std::abs(metres(value)) <= 1000; };
        if (!bounded(description->anchor_first_x) || !bounded(description->anchor_first_y) ||
            !bounded(description->anchor_second_x) || !bounded(description->anchor_second_y) ||
            !bounded(description->rest_length) || metres(description->rest_length) < .02)
            return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: joint geometry out of range.");
        if (target.physics->distance_joint_count() >= max_distance_joints)
            return physics_error(FORGE_RESOURCE_EXHAUSTED, "Physics2D: joint capacity reached.");
        const DistanceJointDescription joint{a->second,b->second,
            {static_cast<float>(metres(description->anchor_first_x)),static_cast<float>(metres(description->anchor_first_y))},
            {static_cast<float>(metres(description->anchor_second_x)),static_cast<float>(metres(description->anchor_second_y))},
            static_cast<float>(metres(description->rest_length)),
            (description->flags & FORGE_PHYSICS_JOINT_SPRING) != 0,description->hertz,description->damping_ratio,
            (description->flags & FORGE_PHYSICS_JOINT_COLLIDE_CONNECTED) != 0};
        const auto id = target.physics->create_distance_joint(joint);
        if (!id) return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: invalid distance joint.");
        *out_joint = id;
        return FORGE_OK;
    });
#else
    return unsupported_physics(engine, world, description, out_joint);
#endif
}

/// Remove a joint without altering its endpoint entities.
extern "C" ForgeResult FORGE_CALL Forge_DestroyPhysicsJoint2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgePhysicsJointHandle joint) {
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    return with_physics_world(engine, world, [&](WorldSession& target) {
        if (!target.physics) return physics_error(FORGE_INVALID_STATE, "Physics2D: solver not enabled.");
        if (!target.physics->destroy_joint(joint))
            return physics_error(FORGE_INVALID_HANDLE, "Physics2D: stale or foreign joint.");
        return FORGE_OK;
    });
#else
    return unsupported_physics(engine, world, joint);
#endif
}

/// Translate native endpoint identities into live EntityHandles before publishing the joint snapshot.
extern "C" ForgeResult FORGE_CALL Forge_GetPhysicsDistanceJoint2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgePhysicsJointHandle joint,
    ForgePhysics2DDistanceJointState* out_state) {
#if defined(FORGE_PHYSICS_HAS_BOX2D)
    if (!out_state) return physics_error(FORGE_INVALID_ARGUMENT, "Physics2D: joint state output required.");
    if (out_state->struct_size < sizeof(*out_state))
        return physics_error(FORGE_BUFFER_TOO_SMALL, "Physics2D: joint state undersized.");
    return with_physics_world(engine, world, [&](WorldSession& target) {
        if (!target.physics) return physics_error(FORGE_INVALID_STATE, "Physics2D: solver not enabled.");
        const auto value = target.physics->distance_joint_state(joint);
        if (!value) return physics_error(FORGE_INVALID_HANDLE, "Physics2D: stale or foreign joint.");
        ForgeEntityHandle first{}, second{};
        for (const auto& [entity, body] : target.physics_bodies) {
            if (body == value->first) first = entity;
            if (body == value->second) second = entity;
        }
        if (!first || !second || !target.entities.contains(first) || !target.entities.contains(second) ||
            !target.world->is_alive(target.entities.at(first)) || !target.world->is_alive(target.entities.at(second)))
            return physics_error(FORGE_INTERNAL_ERROR, "Physics2D: joint endpoint identity missing.");
        const uint32_t flags = (value->spring ? FORGE_PHYSICS_JOINT_SPRING : 0u) |
            (value->collide_connected ? FORGE_PHYSICS_JOINT_COLLIDE_CONNECTED : 0u);
        *out_state = ForgePhysics2DDistanceJointState{sizeof(ForgePhysics2DDistanceJointState),flags,first,second,
            value->rest_length * target.units_per_metre,value->current_length * target.units_per_metre};
        return FORGE_OK;
    });
#else
    return unsupported_physics(engine, world, joint, out_state);
#endif
}

/// Adds or replaces an entity's project-relative Sprite2D asset reference.
extern "C" ForgeResult FORGE_CALL Forge_SetEntitySprite2D(
    const ForgeEngineHandle engine, const ForgeWorldHandle world,
    const ForgeEntityHandle entity, const char* asset_path_utf8,
    const std::uint32_t asset_path_length) {
    if (asset_path_utf8 == nullptr || asset_path_length == 0 ||
        asset_path_length > forge::abi::runtime::kMaximumSpritePathBytes) {
        set_thread_error("Forge_SetEntitySprite2D: asset path pointer or length is invalid.");
        return FORGE_INVALID_ARGUMENT;
    }
    try {
        const std::string asset_path(asset_path_utf8, asset_path_length);
        if (!forge::abi::runtime::is_valid_sprite_asset_path(asset_path)) {
            set_thread_error("Forge_SetEntitySprite2D: path must be a PNG/JPEG under Assets/Sprites without traversal segments.");
            return FORGE_INVALID_ARGUMENT;
        }
        const auto session = find_session(engine);
        if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
            set_thread_error("Forge_SetEntitySprite2D: Engine handle is invalid or not READY.");
            return FORGE_INVALID_HANDLE;
        }
        const auto world_session = find_world(session, world);
        if (!world_session) {
            set_thread_error("Forge_SetEntitySprite2D: World handle was not found.");
            return FORGE_INVALID_HANDLE;
        }
        std::lock_guard world_lock(world_session->mutex);
        const auto found = world_session->entities.find(entity);
        if (found == world_session->entities.end() || !world_session->world) {
            set_thread_error("Forge_SetEntitySprite2D: Entity handle is invalid for this World.");
            return FORGE_INVALID_HANDLE;
        }

        // A 3D-only entity cannot be converted to 2D by the sprite archetype migration.
        const auto has_transform = world_session->world->has_component(
            found->second, world_session->transform2d_descriptor->id);
        if (!has_transform) return return_ecs_error(has_transform.error());
        if (!has_transform.value()) {
            set_thread_error("Forge_SetEntitySprite2D: entity does not contain Transform2D.");
            return FORGE_NOT_FOUND;
        }
        const forge::abi::runtime::Sprite2DComponent sprite{asset_path};
        const auto has_sprite = world_session->world->has_component(
            found->second, world_session->sprite2d_descriptor->id);
        if (!has_sprite) return return_ecs_error(has_sprite.error());
        if (has_sprite.value()) {
            const auto updated = world_session->world->set_component(found->second, sprite);
            if (!updated) return return_ecs_error(updated.error());
            return FORGE_OK;
        }
        if (world_session->world->pending_command_count() != 0) {
            set_thread_error("Forge_SetEntitySprite2D: World has pending structural commands.");
            return FORGE_INVALID_STATE;
        }

        std::vector<const forge::ecs::ComponentDescriptor*> target_descriptors{
            world_session->transform2d_descriptor, world_session->sprite2d_descriptor
        };
        const std::vector<forge::ecs::ComponentInput> added_components{
            {world_session->sprite2d_descriptor->id, &sprite}
        };
        const auto queued = world_session->world->queue_set_components(
            found->second, std::move(target_descriptors), added_components);
        if (!queued) return return_ecs_error(queued.error());
        const auto committed = world_session->world->commit_commands();
        if (!committed) {
            world_session->world->clear_commands();
            return return_ecs_error(committed.error());
        }
        return FORGE_OK;
    } catch (const std::bad_alloc&) {
        set_thread_error("Forge_SetEntitySprite2D: insufficient memory while copying the asset path.");
        return FORGE_OUT_OF_MEMORY;
    } catch (...) {
        set_thread_error("Forge_SetEntitySprite2D: unexpected error while updating the component.");
        return FORGE_INTERNAL_ERROR;
    }
}

/// Copies an entity's Sprite2D asset path into a caller-provided UTF-8 buffer.
extern "C" ForgeResult FORGE_CALL Forge_GetEntitySprite2D(
    const ForgeEngineHandle engine, const ForgeWorldHandle world,
    const ForgeEntityHandle entity, char* buffer, const std::uint32_t capacity,
    std::uint32_t* required_bytes) {
    if (required_bytes == nullptr) {
        set_thread_error("Forge_GetEntitySprite2D: required_bytes is null.");
        return FORGE_INVALID_ARGUMENT;
    }
    *required_bytes = 0;
    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_GetEntitySprite2D: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
    const auto world_session = find_world(session, world);
    if (!world_session) {
        set_thread_error("Forge_GetEntitySprite2D: World handle was not found.");
        return FORGE_INVALID_HANDLE;
    }
    std::lock_guard world_lock(world_session->mutex);
    const auto found = world_session->entities.find(entity);
    if (found == world_session->entities.end() || !world_session->world) {
        set_thread_error("Forge_GetEntitySprite2D: Entity handle is invalid for this World.");
        return FORGE_INVALID_HANDLE;
    }
    const auto component = world_session->world->get_component<forge::abi::runtime::Sprite2DComponent>(found->second);
    if (!component) return return_ecs_error(component.error());
    const auto& path = component.value()->asset_path;
    *required_bytes = static_cast<std::uint32_t>(path.size());
    if (buffer == nullptr || capacity < path.size()) {
        set_thread_error("Forge_GetEntitySprite2D: output buffer is too small.");
        return FORGE_BUFFER_TOO_SMALL;
    }
    std::copy(path.begin(), path.end(), buffer);
    return FORGE_OK;
}



/// Uploads a validated RGBA8 pixel buffer and returns an opaque Engine-scoped texture handle.
extern "C" ForgeResult FORGE_CALL Forge_CreateTexture2D(
    const ForgeEngineHandle engine,
    const ForgeTexture2DDesc* desc,
    const std::uint8_t* pixels,
    const std::uint64_t pixel_bytes,
    ForgeTextureHandle* out_texture) {
    if (out_texture == nullptr) {
        set_thread_error("Forge_CreateTexture2D: out_texture is null.");
        return FORGE_INVALID_ARGUMENT;
    }
    *out_texture = 0;
    if (desc == nullptr || desc->struct_size < static_cast<std::uint32_t>(sizeof(ForgeTexture2DDesc)) ||
        desc->format != FORGE_TEXTURE_FORMAT_RGBA8 || desc->flags != 0 ||
        desc->width == 0 || desc->height == 0 || desc->width > 16384 || desc->height > 16384 || pixels == nullptr) {
        set_thread_error("Forge_CreateTexture2D: descriptor, format, flags, dimensions or pixels are invalid.");
        return FORGE_INVALID_ARGUMENT;
    }
    const std::uint64_t expected_bytes =
        static_cast<std::uint64_t>(desc->width) * static_cast<std::uint64_t>(desc->height) * 4ULL;
    if (pixel_bytes != expected_bytes || pixel_bytes > 256ULL * 1024ULL * 1024ULL) {
        set_thread_error("Forge_CreateTexture2D: RGBA8 pixel buffer size is invalid or exceeds 256 MiB.");
        return FORGE_INVALID_ARGUMENT;
    }

    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_CreateTexture2D: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
#if defined(FORGE_RENDERER_HAS_BGFX)
    try {
        std::lock_guard renderer_lock(session->renderer_mutex);
        if (session->state.load() != FORGE_ENGINE_STATE_READY || !session->renderer) {
            set_thread_error("Forge_CreateTexture2D: renderer is not available.");
            return FORGE_INVALID_STATE;
        }
        if (!session->renderer->is_owner_thread()) {
            set_thread_error("Forge_CreateTexture2D: call must run on the graphics API owner thread.");
            return FORGE_INVALID_STATE;
        }
        if (session->render_frame_active) {
            set_thread_error("Forge_CreateTexture2D: finish the active frame before uploading a texture.");
            return FORGE_INVALID_STATE;
        }
        std::string renderer_error;
        std::uint64_t texture = 0;
        if (!session->renderer->create_texture_rgba8(
                desc->width, desc->height, pixels, pixel_bytes, texture, renderer_error)) {
            set_thread_error(renderer_error);
            return FORGE_BACKEND_ERROR;
        }
        *out_texture = texture;
        return FORGE_OK;
    } catch (const std::bad_alloc&) {
        set_thread_error("Forge_CreateTexture2D: insufficient memory while uploading the texture.");
        return FORGE_OUT_OF_MEMORY;
    } catch (...) {
        set_thread_error("Forge_CreateTexture2D: unexpected exception while uploading the texture.");
        return FORGE_INTERNAL_ERROR;
    }
#else
    static_cast<void>(pixel_bytes);
    set_thread_error("Forge_CreateTexture2D: this build does not include the optional bgfx renderer.");
    return FORGE_UNSUPPORTED;
#endif
}

/// Releases one Engine-scoped texture handle without exposing backend resource identifiers.
extern "C" ForgeResult FORGE_CALL Forge_DestroyTexture2D(
    const ForgeEngineHandle engine,
    const ForgeTextureHandle texture) {
    if (texture == 0) {
        set_thread_error("Forge_DestroyTexture2D: texture handle is zero.");
        return FORGE_INVALID_ARGUMENT;
    }
    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_DestroyTexture2D: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
#if defined(FORGE_RENDERER_HAS_BGFX)
    try {
        std::lock_guard renderer_lock(session->renderer_mutex);
        if (session->state.load() != FORGE_ENGINE_STATE_READY || !session->renderer) {
            set_thread_error("Forge_DestroyTexture2D: renderer is not available.");
            return FORGE_INVALID_STATE;
        }
        if (!session->renderer->is_owner_thread()) {
            set_thread_error("Forge_DestroyTexture2D: call must run on the graphics API owner thread.");
            return FORGE_INVALID_STATE;
        }
        if (session->render_frame_active) {
            set_thread_error("Forge_DestroyTexture2D: finish the active frame before releasing a texture.");
            return FORGE_INVALID_STATE;
        }
        std::string renderer_error;
        if (!session->renderer->destroy_texture(texture, renderer_error)) {
            set_thread_error(renderer_error);
            return FORGE_NOT_FOUND;
        }
        return FORGE_OK;
    } catch (const std::bad_alloc&) {
        set_thread_error("Forge_DestroyTexture2D: insufficient memory while releasing the texture.");
        return FORGE_OUT_OF_MEMORY;
    } catch (...) {
        set_thread_error("Forge_DestroyTexture2D: unexpected exception while releasing the texture.");
        return FORGE_INTERNAL_ERROR;
    }
#else
    static_cast<void>(texture);
    set_thread_error("Forge_DestroyTexture2D: this build does not include the optional bgfx renderer.");
    return FORGE_UNSUPPORTED;
#endif
}

/// Creates the optional native renderer for a caller-owned platform window.
extern "C" ForgeResult FORGE_CALL Forge_CreateRenderer(
    const ForgeEngineHandle engine,
    const ForgeRenderSurface* surface) {
    if (surface == nullptr) {
        set_thread_error("Forge_CreateRenderer: surface is null.");
        return FORGE_INVALID_ARGUMENT;
    }
    if (surface->struct_size < static_cast<std::uint32_t>(sizeof(ForgeRenderSurface))) {
        set_thread_error("Forge_CreateRenderer: surface structure is too small.");
        return FORGE_BUFFER_TOO_SMALL;
    }
    if ((surface->flags & ~FORGE_RENDER_SURFACE_VSYNC) != 0 ||
        surface->native_window_handle == nullptr ||
        surface->width == 0 || surface->height == 0 ||
        surface->width > 16384 || surface->height > 16384) {
        set_thread_error("Forge_CreateRenderer: native surface flags, handle or dimensions are invalid.");
        return FORGE_INVALID_ARGUMENT;
    }

    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_CreateRenderer: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }

#if defined(FORGE_RENDERER_HAS_BGFX)
    try {
    std::lock_guard renderer_lock(session->renderer_mutex);
    if (session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_CreateRenderer: Engine began shutting down during renderer creation.");
        return FORGE_INVALID_STATE;
    }
    if (session->renderer) {
        set_thread_error("Forge_CreateRenderer: this Engine already owns a renderer.");
        return FORGE_INVALID_STATE;
    }

    const forge::renderer::NativeRenderSurface native_surface{
        surface->native_display_handle,
        surface->native_window_handle,
        surface->width,
        surface->height,
        (surface->flags & FORGE_RENDER_SURFACE_VSYNC) != 0,
        surface->clear_color_rgba
    };
    std::string renderer_error;
    auto renderer = forge::renderer::create_renderer(native_surface, renderer_error);
    if (!renderer) {
        set_thread_error(renderer_error);
        return FORGE_BACKEND_ERROR;
    }
    session->renderer = std::move(renderer);
    return FORGE_OK;
    } catch (const std::bad_alloc&) {
        set_thread_error("Forge_CreateRenderer: insufficient memory while executing renderer API.");
        return FORGE_OUT_OF_MEMORY;
    } catch (...) {
        set_thread_error("Forge_CreateRenderer: unexpected exception while executing renderer API.");
        return FORGE_INTERNAL_ERROR;
    }
#else
    set_thread_error("Forge_CreateRenderer: this build does not include the optional bgfx renderer.");
    return FORGE_UNSUPPORTED;
#endif
}


/// Releases the native graphics device without shutting down the Engine session.
extern "C" ForgeResult FORGE_CALL Forge_DestroyRenderer(const ForgeEngineHandle engine) {
    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_DestroyRenderer: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
#if defined(FORGE_RENDERER_HAS_BGFX)
    std::lock_guard renderer_lock(session->renderer_mutex);
    if (session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_DestroyRenderer: Engine began shutting down.");
        return FORGE_INVALID_STATE;
    }
    if (!session->renderer) {
        set_thread_error("Forge_DestroyRenderer: renderer has not been created.");
        return FORGE_NOT_FOUND;
    }
    if (!session->renderer->is_owner_thread()) {
        set_thread_error("Forge_DestroyRenderer: call must run on the graphics API owner thread.");
        return FORGE_INVALID_STATE;
    }
    if (session->render_frame_active) {
        set_thread_error("Forge_DestroyRenderer: finish the active frame before destroying the renderer.");
        return FORGE_INVALID_STATE;
    }
    session->renderer.reset();
    return FORGE_OK;
#else
    set_thread_error("Forge_DestroyRenderer: this build does not include the optional bgfx renderer.");
    return FORGE_UNSUPPORTED;
#endif
}

/// Resizes the active renderer backbuffer after the native window changes size.
extern "C" ForgeResult FORGE_CALL Forge_ResizeRenderer(
    const ForgeEngineHandle engine,
    const std::uint32_t width,
    const std::uint32_t height) {
    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_ResizeRenderer: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
#if defined(FORGE_RENDERER_HAS_BGFX)
    try {
    std::lock_guard renderer_lock(session->renderer_mutex);
    if (session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_ResizeRenderer: Engine began shutting down.");
        return FORGE_INVALID_STATE;
    }
    if (!session->renderer) {
        set_thread_error("Forge_ResizeRenderer: renderer has not been created.");
        return FORGE_INVALID_STATE;
    }
    std::string renderer_error;
    if (!session->renderer->resize(width, height, renderer_error)) {
        set_thread_error(renderer_error);
        return FORGE_BACKEND_ERROR;
    }
    return FORGE_OK;
    } catch (const std::bad_alloc&) {
        set_thread_error("Forge_ResizeRenderer: insufficient memory while executing renderer API.");
        return FORGE_OUT_OF_MEMORY;
    } catch (...) {
        set_thread_error("Forge_ResizeRenderer: unexpected exception while executing renderer API.");
        return FORGE_INTERNAL_ERROR;
    }
#else
    static_cast<void>(width);
    static_cast<void>(height);
    set_thread_error("Forge_ResizeRenderer: this build does not include the optional bgfx renderer.");
    return FORGE_UNSUPPORTED;
#endif
}

/// Copies the selected renderer backend name using a bounded UTF-8 buffer.
extern "C" ForgeResult FORGE_CALL Forge_GetRendererBackend(
    const ForgeEngineHandle engine,
    char* buffer_utf8,
    const std::uint32_t capacity_bytes,
    std::uint32_t* out_required_bytes) {
    if (out_required_bytes == nullptr || (buffer_utf8 == nullptr && capacity_bytes != 0)) {
        set_thread_error("Forge_GetRendererBackend: output arguments are invalid.");
        return FORGE_INVALID_ARGUMENT;
    }
    *out_required_bytes = 0;
    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_GetRendererBackend: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
#if defined(FORGE_RENDERER_HAS_BGFX)
    try {
    std::lock_guard renderer_lock(session->renderer_mutex);
    if (session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_GetRendererBackend: Engine began shutting down.");
        return FORGE_INVALID_STATE;
    }
    if (!session->renderer) {
        set_thread_error("Forge_GetRendererBackend: renderer has not been created.");
        return FORGE_INVALID_STATE;
    }
    if (!session->renderer->is_owner_thread()) {
        set_thread_error("Forge_GetRendererBackend: call must run on the graphics API owner thread.");
        return FORGE_INVALID_STATE;
    }
    const char* backend = session->renderer->backend_name();
    if (backend == nullptr) {
        set_thread_error("Forge_GetRendererBackend: backend did not provide a diagnostic name.");
        return FORGE_BACKEND_ERROR;
    }
    const auto required = static_cast<std::uint32_t>(std::strlen(backend) + 1U);
    *out_required_bytes = required;
    if (buffer_utf8 == nullptr || capacity_bytes < required) {
        if (buffer_utf8 != nullptr && capacity_bytes > 0) buffer_utf8[0] = '\0';
        return FORGE_BUFFER_TOO_SMALL;
    }
    std::memcpy(buffer_utf8, backend, required);
    return FORGE_OK;
    } catch (const std::bad_alloc&) {
        set_thread_error("Forge_GetRendererBackend: insufficient memory while executing renderer API.");
        return FORGE_OUT_OF_MEMORY;
    } catch (...) {
        set_thread_error("Forge_GetRendererBackend: unexpected exception while executing renderer API.");
        return FORGE_INTERNAL_ERROR;
    }
#else
    set_thread_error("Forge_GetRendererBackend: this build does not include the optional bgfx renderer.");
    return FORGE_UNSUPPORTED;
#endif
}

/// Begins an explicit render frame on the Engine thread.
extern "C" ForgeResult FORGE_CALL Forge_BeginFrame(const ForgeEngineHandle engine) {
    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_BeginFrame: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
#if defined(FORGE_RENDERER_HAS_BGFX)
    try {
    std::lock_guard renderer_lock(session->renderer_mutex);
    if (session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_BeginFrame: Engine began shutting down.");
        return FORGE_INVALID_STATE;
    }
    if (!session->renderer) {
        set_thread_error("Forge_BeginFrame: renderer has not been created.");
        return FORGE_INVALID_STATE;
    }
    if (session->render_frame_active) {
        set_thread_error("Forge_BeginFrame: a render frame is already active.");
        return FORGE_INVALID_STATE;
    }
    std::string renderer_error;
    if (!session->renderer->begin_frame(renderer_error)) {
        set_thread_error(renderer_error);
        return FORGE_BACKEND_ERROR;
    }
    session->render_frame_active = true;
    return FORGE_OK;
    } catch (const std::bad_alloc&) {
        set_thread_error("Forge_BeginFrame: insufficient memory while executing renderer API.");
        return FORGE_OUT_OF_MEMORY;
    } catch (...) {
        set_thread_error("Forge_BeginFrame: unexpected exception while executing renderer API.");
        return FORGE_INTERNAL_ERROR;
    }
#else
    set_thread_error("Forge_BeginFrame: this build does not include the optional bgfx renderer.");
    return FORGE_UNSUPPORTED;
#endif
}

/// Copies the caller's batch into backend-neutral commands before submitting it on the owner thread.
template <typename Command>
static ForgeResult draw_sprite_batch(
    const ForgeEngineHandle engine, const float camera_x, const float camera_y, const float zoom,
    const Command* sprites, const std::uint32_t count) {
    if (count > 4096U || (count != 0 && !sprites) || !std::isfinite(camera_x) ||
        !std::isfinite(camera_y) || !std::isfinite(zoom) || zoom <= 0) {
        set_thread_error(std::is_same_v<Command, ForgeSpriteRegionDraw> ? "Forge_DrawSpriteRegions: invalid camera or batch." : "Forge_DrawSprites: invalid camera or batch.");
        return FORGE_INVALID_ARGUMENT;
    }
#if defined(FORGE_RENDERER_HAS_BGFX)
    try {
        const auto session = find_session(engine);
        if (!session) {
            set_thread_error(std::is_same_v<Command, ForgeSpriteRegionDraw> ? "Forge_DrawSpriteRegions: invalid engine." : "Forge_DrawSprites: invalid engine.");
            return FORGE_INVALID_HANDLE;
        }
        std::lock_guard lock(session->renderer_mutex);
        if (session->state.load() != FORGE_ENGINE_STATE_READY || !session->renderer ||
            !session->render_frame_active || !session->renderer->is_owner_thread()) {
            set_thread_error(std::is_same_v<Command, ForgeSpriteRegionDraw> ? "Forge_DrawSpriteRegions: expected active frame on renderer thread." : "Forge_DrawSprites: expected active frame on renderer thread.");
            return FORGE_INVALID_STATE;
        }
        std::vector<forge::renderer::Sprite2D> batch;
        batch.reserve(count);
        for (std::uint32_t i = 0; i < count; ++i) {
            const auto& command = sprites[i];
            const auto& s = [&]() -> const ForgeSpriteDraw& {
                if constexpr (std::is_same_v<Command, ForgeSpriteRegionDraw>) return command.sprite;
                else return command;
            }();
            constexpr std::uint32_t allowed_flags = std::is_same_v<Command, ForgeSpriteRegionDraw>
                ? static_cast<std::uint32_t>(FORGE_SPRITE_REGION_FLIP_X | FORGE_SPRITE_REGION_FLIP_Y | FORGE_SPRITE_REGION_ADDITIVE) : 0U;
            if ((s.flags & ~allowed_flags) != 0 || !s.texture || !std::isfinite(s.x) || !std::isfinite(s.y) ||
                !std::isfinite(s.degrees) || !std::isfinite(s.width) || !std::isfinite(s.height) ||
                s.width <= 0 || s.height <= 0) {
                set_thread_error(std::is_same_v<Command, ForgeSpriteRegionDraw> ? "Forge_DrawSpriteRegions: invalid sprite." : "Forge_DrawSprites: invalid sprite.");
                return FORGE_INVALID_ARGUMENT;
            }
            forge::renderer::Sprite2D draw{s.texture, s.x, s.y, s.width, s.height, s.degrees, s.layer, s.rgba};
            if constexpr (std::is_same_v<Command, ForgeSpriteRegionDraw>) {
                if (!std::isfinite(command.u0) || !std::isfinite(command.v0) ||
                    !std::isfinite(command.u1) || !std::isfinite(command.v1) ||
                    command.u0 < 0 || command.v0 < 0 || command.u1 > 1 || command.v1 > 1 ||
                    command.u0 > command.u1 || command.v0 > command.v1) {
                    set_thread_error("Forge_DrawSpriteRegions: invalid normalized UV rectangle.");
                    return FORGE_INVALID_ARGUMENT;
                }
                draw.u0 = command.u0; draw.v0 = command.v0;
                draw.u1 = command.u1; draw.v1 = command.v1;
                draw.flip_x = (s.flags & FORGE_SPRITE_REGION_FLIP_X) != 0;
                draw.flip_y = (s.flags & FORGE_SPRITE_REGION_FLIP_Y) != 0;
                draw.additive = (s.flags & FORGE_SPRITE_REGION_ADDITIVE) != 0;
            }
            batch.push_back(draw);
        }
        std::string error;
        if (!session->renderer->draw_sprites({camera_x, camera_y, zoom}, batch, error)) {
            set_thread_error(error);
            return FORGE_BACKEND_ERROR;
        }
        return FORGE_OK;
    } catch (const std::bad_alloc&) {
        set_thread_error(std::is_same_v<Command, ForgeSpriteRegionDraw> ? "Forge_DrawSpriteRegions: allocation failed." : "Forge_DrawSprites: allocation failed.");
        return FORGE_OUT_OF_MEMORY;
    } catch (...) {
        set_thread_error(std::is_same_v<Command, ForgeSpriteRegionDraw> ? "Forge_DrawSpriteRegions: unexpected failure." : "Forge_DrawSprites: unexpected failure.");
        return FORGE_INTERNAL_ERROR;
    }
#else
    (void)engine;
    set_thread_error(std::is_same_v<Command, ForgeSpriteRegionDraw> ? "Forge_DrawSpriteRegions: renderer unavailable." : "Forge_DrawSprites: renderer unavailable.");
    return FORGE_UNSUPPORTED;
#endif
}

/// Legacy full-texture commands are routed through the same bounded batch implementation.
extern "C" ForgeResult FORGE_CALL Forge_DrawSprites(
    const ForgeEngineHandle engine, const float camera_x, const float camera_y, const float zoom,
    const ForgeSpriteDraw* sprites, const std::uint32_t count) {
    return draw_sprite_batch(engine, camera_x, camera_y, zoom, sprites, count);
}

/// Region commands add normalized UV bounds without changing the existing ABI stride.
extern "C" ForgeResult FORGE_CALL Forge_DrawSpriteRegions(
    const ForgeEngineHandle engine, const float camera_x, const float camera_y, const float zoom,
    const ForgeSpriteRegionDraw* sprites, const std::uint32_t count) {
    return draw_sprite_batch(engine, camera_x, camera_y, zoom, sprites, count);
}

/// Copies an opaque indexed mesh into bounded renderer-owned input without retaining borrowed pointers.
extern "C" ForgeResult FORGE_CALL Forge_DrawMeshes3D(
    const ForgeEngineHandle engine, const ForgeCamera3D* camera,
    const ForgeMeshVertex3D* vertices, const std::uint32_t vertex_count,
    const std::uint16_t* indices, const std::uint32_t index_count) {
    if (!camera || camera->struct_size < sizeof(ForgeCamera3D) || camera->flags != 0 ||
        vertex_count > 65535U || index_count > 196608U || index_count % 3U != 0 ||
        ((vertex_count == 0) != (index_count == 0)) ||
        (vertex_count != 0 && (!vertices || !indices))) {
        set_thread_error("Forge_DrawMeshes3D: invalid camera header or batch.");
        return FORGE_INVALID_ARGUMENT;
    }
#if defined(FORGE_RENDERER_HAS_BGFX)
    try {
        const auto session = find_session(engine);
        if (!session) {
            set_thread_error("Forge_DrawMeshes3D: invalid engine.");
            return FORGE_INVALID_HANDLE;
        }
        std::lock_guard lock(session->renderer_mutex);
        if (session->state.load() != FORGE_ENGINE_STATE_READY || !session->renderer ||
            !session->render_frame_active || !session->renderer->is_owner_thread()) {
            set_thread_error("Forge_DrawMeshes3D: expected active frame on renderer thread.");
            return FORGE_INVALID_STATE;
        }
        const forge::renderer::Camera3D view{
            {camera->eye_x, camera->eye_y, camera->eye_z},
            {camera->target_x, camera->target_y, camera->target_z},
            {camera->up_x, camera->up_y, camera->up_z},
            camera->vertical_fov_degrees, camera->near_plane, camera->far_plane
        };
        forge::renderer::CameraMatrices3D validated;
        if (!forge::renderer::make_camera_matrices(view, 1, true, validated)) {
            set_thread_error("Forge_DrawMeshes3D: invalid perspective camera.");
            return FORGE_INVALID_ARGUMENT;
        }
        std::vector<forge::renderer::MeshVertex3D> copied;
        copied.reserve(vertex_count);
        for (std::uint32_t i = 0; i < vertex_count; ++i) {
            const auto& v = vertices[i];
            if (!std::isfinite(v.x) || !std::isfinite(v.y) || !std::isfinite(v.z) ||
                std::abs(v.x) > 1e6F || std::abs(v.y) > 1e6F || std::abs(v.z) > 1e6F ||
                (v.rgba & 255U) != 255U) {
                set_thread_error("Forge_DrawMeshes3D: invalid opaque vertex.");
                return FORGE_INVALID_ARGUMENT;
            }
            copied.push_back({{v.x, v.y, v.z}, v.rgba});
        }
        for (std::uint32_t i = 0; i < index_count; ++i) {
            if (indices[i] >= vertex_count) {
                set_thread_error("Forge_DrawMeshes3D: triangle index out of range.");
                return FORGE_INVALID_ARGUMENT;
            }
        }
        const forge::renderer::Mesh3D batch{copied, {indices, index_count}};
        const auto meshes = vertex_count == 0 ? std::span<const forge::renderer::Mesh3D>{} :
            std::span<const forge::renderer::Mesh3D>{&batch, 1};
        std::string error;
        if (!session->renderer->draw_meshes(view, meshes, error)) {
            set_thread_error(error);
            return FORGE_BACKEND_ERROR;
        }
        return FORGE_OK;
    } catch (const std::bad_alloc&) {
        set_thread_error("Forge_DrawMeshes3D: allocation failed.");
        return FORGE_OUT_OF_MEMORY;
    } catch (...) {
        set_thread_error("Forge_DrawMeshes3D: unexpected failure.");
        return FORGE_INTERNAL_ERROR;
    }
#else
    (void)engine;
    set_thread_error("Forge_DrawMeshes3D: renderer unavailable.");
    return FORGE_UNSUPPORTED;
#endif
}

/// Renders a bounded native diagnostic overlay for the selected ECS World.
extern "C" ForgeResult FORGE_CALL Forge_RenderFrame(
    const ForgeEngineHandle engine,
    const ForgeWorldHandle world) {
    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_RenderFrame: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
    const auto world_session = find_world(session, world);
    if (!world_session) {
        set_thread_error("Forge_RenderFrame: World handle was not found.");
        return FORGE_INVALID_HANDLE;
    }
#if defined(FORGE_RENDERER_HAS_BGFX)
    try {
    std::size_t entity_count = 0;
    {
        std::lock_guard world_lock(world_session->mutex);
        if (!world_session->world) {
            set_thread_error("Forge_RenderFrame: World is no longer available.");
            return FORGE_INVALID_STATE;
        }
        entity_count = world_session->entities.size();
    }

    std::lock_guard renderer_lock(session->renderer_mutex);
    if (session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_RenderFrame: Engine began shutting down.");
        return FORGE_INVALID_STATE;
    }
    if (!session->renderer || !session->render_frame_active) {
        set_thread_error("Forge_RenderFrame: renderer frame has not been started.");
        return FORGE_INVALID_STATE;
    }

    std::string renderer_error;
    const auto draw_line = [&](const std::uint16_t y, const std::string_view line) {
        return session->renderer->draw_debug_text(1, y, 0x0F, line, renderer_error);
    };
    const std::string entity_line = "ECS entities: " + std::to_string(entity_count);
    if (!draw_line(1, "PROJECT FORGE / NATIVE RENDERER") ||
        !draw_line(2, session->renderer->backend_name()) ||
        !draw_line(3, entity_line) ||
        !draw_line(4, "2D sprite pipeline")) {
        set_thread_error(renderer_error);
        return FORGE_BACKEND_ERROR;
    }
    return FORGE_OK;
    } catch (const std::bad_alloc&) {
        set_thread_error("Forge_RenderFrame: insufficient memory while executing renderer API.");
        return FORGE_OUT_OF_MEMORY;
    } catch (...) {
        set_thread_error("Forge_RenderFrame: unexpected exception while executing renderer API.");
        return FORGE_INTERNAL_ERROR;
    }
#else
    set_thread_error("Forge_RenderFrame: this build does not include the optional bgfx renderer.");
    return FORGE_UNSUPPORTED;
#endif
}

/// Ends the active render frame on the Engine thread.
extern "C" ForgeResult FORGE_CALL Forge_EndFrame(const ForgeEngineHandle engine) {
    const auto session = find_session(engine);
    if (!session || session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_EndFrame: Engine handle is invalid or not READY.");
        return FORGE_INVALID_HANDLE;
    }
#if defined(FORGE_RENDERER_HAS_BGFX)
    try {
    std::lock_guard renderer_lock(session->renderer_mutex);
    if (session->state.load() != FORGE_ENGINE_STATE_READY) {
        set_thread_error("Forge_EndFrame: Engine began shutting down.");
        return FORGE_INVALID_STATE;
    }
    if (!session->renderer || !session->render_frame_active) {
        set_thread_error("Forge_EndFrame: no renderer frame is active.");
        return FORGE_INVALID_STATE;
    }
    std::string renderer_error;
    if (!session->renderer->end_frame(renderer_error)) {
        set_thread_error(renderer_error);
        return FORGE_BACKEND_ERROR;
    }
    session->render_frame_active = false;
    return FORGE_OK;
    } catch (const std::bad_alloc&) {
        set_thread_error("Forge_EndFrame: insufficient memory while executing renderer API.");
        return FORGE_OUT_OF_MEMORY;
    } catch (...) {
        set_thread_error("Forge_EndFrame: unexpected exception while executing renderer API.");
        return FORGE_INTERNAL_ERROR;
    }
#else
    set_thread_error("Forge_EndFrame: this build does not include the optional bgfx renderer.");
    return FORGE_UNSUPPORTED;
#endif
}
