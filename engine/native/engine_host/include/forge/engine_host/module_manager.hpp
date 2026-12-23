#pragma once

#include <forge/core/result.hpp>

#include <cstdint>
#include <memory>
#include <mutex>
#include <string>
#include <vector>

namespace forge::engine_host {

/// Identifies one semantic module release used during dependency resolution.
struct ModuleVersion {
    std::uint32_t major{0};
    std::uint32_t minor{0};
    std::uint32_t patch{0};
};

/// Identifies the process that owns a module's runtime state.
enum class ModuleProcessRole : std::uint8_t {
    ReusableLibrary,
    EngineHost,
    Editor,
    BuildWorker,
    AssetWorker,
    AiWorker,
    PluginHost
};

/// Distinguishes local module dependencies from dependencies reached through IPC.
enum class ModuleDependencyMode : std::uint8_t {
    InProcess,
    Ipc
};

/// Declares one module dependency, its accepted version range and provider process role.
struct ModuleDependency {
    std::string module_id;
    std::string version_range;
    ModuleDependencyMode mode{ModuleDependencyMode::InProcess};
    ModuleProcessRole target_process_role{ModuleProcessRole::ReusableLibrary};
};

/// Describes a runtime module independently of its implementation or native handle.
struct ModuleDescriptor {
    std::string module_id;
    ModuleVersion version;
    std::vector<ModuleDependency> dependencies;
    ModuleProcessRole process_role{ModuleProcessRole::ReusableLibrary};
};

/// Reports the lifecycle state of one registered module.
enum class ModuleState : std::uint8_t {
    Registered,
    Starting,
    Running,
    Stopping,
    Stopped,
    Failed
};

/// Provides a stable snapshot of one module's identity and current lifecycle state.
struct ModuleStatus {
    std::string module_id;
    ModuleState state{ModuleState::Registered};
};

/// Defines the minimal lifecycle contract for an in-process Engine Host module.
class IEngineModule {
public:
    /// Destroys the module without imposing implementation ownership beyond its registered instance.
    virtual ~IEngineModule() = default;

    /// Returns immutable module identity, version and dependency metadata.
    [[nodiscard]] virtual const ModuleDescriptor& descriptor() const noexcept = 0;

    /// Initializes the module after all in-process dependencies are running.
    [[nodiscard]] virtual forge::core::Result<void> initialize() = 0;

    /// Stops the module and releases partial or complete initialization state.
    [[nodiscard]] virtual forge::core::Result<void> shutdown() noexcept = 0;
};

/// Validates module dependencies and performs deterministic transactional startup/shutdown.
class ModuleManager {
public:
    /// Stops any running modules in reverse order when the manager is destroyed.
    ~ModuleManager();

    /// Registers one owned module before activation and rejects duplicate identities.
    [[nodiscard]] forge::core::Result<void> register_module(
        std::unique_ptr<IEngineModule> module);

    /// Resolves dependencies, starts modules in topological order and rolls back on failure.
    [[nodiscard]] forge::core::Result<void> start_all();

    /// Stops every running module in reverse dependency order and continues after shutdown failures.
    [[nodiscard]] forge::core::Result<void> stop_all();

    /// Returns a thread-safe snapshot of registered module lifecycle states.
    [[nodiscard]] std::vector<ModuleStatus> status() const;

    /// Reports whether all required registered modules completed startup.
    [[nodiscard]] bool is_started() const;

private:
    struct ModuleRecord {
        std::unique_ptr<IEngineModule> implementation;
        ModuleDescriptor descriptor;
        ModuleState state{ModuleState::Registered};
    };

    /// Resolves all in-process dependencies and returns a deterministic topological start order.
    [[nodiscard]] forge::core::Result<std::vector<std::size_t>> resolve_start_order() const;

    /// Changes one module state while holding the manager's state mutex.
    void set_state(std::size_t index, ModuleState state);

    mutable std::mutex mutex_;
    std::vector<ModuleRecord> modules_;
    std::vector<std::size_t> started_order_;
    bool started_{false};
    bool transitioning_{false};
};

} // namespace forge::engine_host
