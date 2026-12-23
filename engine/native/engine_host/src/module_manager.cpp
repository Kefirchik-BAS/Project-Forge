#include <forge/engine_host/module_manager.hpp>

#include <algorithm>
#include <charconv>
#include <functional>
#include <new>
#include <string_view>
#include <unordered_map>
#include <unordered_set>
#include <utility>

namespace forge::engine_host {
namespace {

/// Creates a stable typed error for module registration and lifecycle failures.
[[nodiscard]] forge::core::Error module_error(
    const forge::core::ErrorCode code,
    const std::string& message) {
    return forge::core::Error{code, "engine_host.module_manager", message};
}

/// Parses one unsigned decimal version component without accepting trailing characters.
[[nodiscard]] bool parse_version_component(
    const std::string_view text,
    std::uint32_t& value) noexcept {
    if (text.empty()) {
        return false;
    }
    const auto parsed = std::from_chars(text.data(), text.data() + text.size(), value);
    return parsed.ec == std::errc{} && parsed.ptr == text.data() + text.size();
}

/// Parses a three-component semantic version from a dependency range.
[[nodiscard]] bool parse_version(
    const std::string_view text,
    ModuleVersion& version) noexcept {
    const std::size_t first = text.find('.');
    if (first == std::string_view::npos) {
        return false;
    }
    const std::size_t second = text.find('.', first + 1U);
    if (second == std::string_view::npos ||
        text.find('.', second + 1U) != std::string_view::npos) {
        return false;
    }
    return parse_version_component(text.substr(0, first), version.major) &&
           parse_version_component(text.substr(first + 1U, second - first - 1U), version.minor) &&
           parse_version_component(text.substr(second + 1U), version.patch);
}

/// Compares semantic versions lexicographically.
[[nodiscard]] int compare_versions(
    const ModuleVersion& left,
    const ModuleVersion& right) noexcept {
    if (left.major != right.major) {
        return left.major < right.major ? -1 : 1;
    }
    if (left.minor != right.minor) {
        return left.minor < right.minor ? -1 : 1;
    }
    if (left.patch != right.patch) {
        return left.patch < right.patch ? -1 : 1;
    }
    return 0;
}

/// Checks exact and caret semantic-version ranges used by the module registry.
[[nodiscard]] bool version_satisfies(
    const ModuleVersion& candidate,
    const std::string_view range,
    bool& valid_range) noexcept {
    valid_range = false;
    if (range.empty()) {
        return false;
    }

    const char prefix = range.front();
    const bool caret = prefix == '^';
    const bool exact = prefix == '=';
    const std::string_view version_text = (caret || exact) ? range.substr(1) : range;
    ModuleVersion minimum{};
    if (!parse_version(version_text, minimum)) {
        return false;
    }
    valid_range = true;

    if (!caret) {
        return compare_versions(candidate, minimum) == 0;
    }
    if (minimum.major > 0) {
        return candidate.major == minimum.major &&
               compare_versions(candidate, minimum) >= 0;
    }
    if (minimum.minor > 0) {
        return candidate.major == 0 && candidate.minor == minimum.minor &&
               candidate.patch >= minimum.patch;
    }
    return candidate.major == 0 && candidate.minor == 0 &&
           candidate.patch == minimum.patch;
}

/// Reports whether a process role is one of the supported registry values.
[[nodiscard]] bool valid_process_role(const ModuleProcessRole role) noexcept {
    switch (role) {
    case ModuleProcessRole::ReusableLibrary:
    case ModuleProcessRole::EngineHost:
    case ModuleProcessRole::Editor:
    case ModuleProcessRole::BuildWorker:
    case ModuleProcessRole::AssetWorker:
    case ModuleProcessRole::AiWorker:
    case ModuleProcessRole::PluginHost:
        return true;
    }
    return false;
}

/// Checks that the dependency mode agrees with the consumer and provider process roles.
[[nodiscard]] bool valid_dependency_boundary(
    const ModuleProcessRole consumer,
    const ModuleDependency& dependency) noexcept {
    const ModuleProcessRole provider = dependency.target_process_role;
    if (dependency.mode == ModuleDependencyMode::InProcess) {
        return provider == ModuleProcessRole::ReusableLibrary ||
               (consumer != ModuleProcessRole::ReusableLibrary && consumer == provider);
    }
    if (dependency.mode == ModuleDependencyMode::Ipc) {
        return consumer != ModuleProcessRole::ReusableLibrary &&
               provider != ModuleProcessRole::ReusableLibrary &&
               consumer != provider;
    }
    return false;
}

/// Reports whether a dependency mode is one of the supported registry values.
[[nodiscard]] bool valid_dependency_mode(const ModuleDependencyMode mode) noexcept {
    return mode == ModuleDependencyMode::InProcess || mode == ModuleDependencyMode::Ipc;
}

} // namespace

ModuleManager::~ModuleManager() {
    try {
        (void)stop_all();
    } catch (...) {
        // Destruction is best-effort; explicit stop_all reports shutdown failures to the caller.
    }
}

forge::core::Result<void> ModuleManager::register_module(
    std::unique_ptr<IEngineModule> module) {
    if (!module) {
        return forge::core::Result<void>::failure(
            module_error(forge::core::ErrorCode::InvalidArgument, "Cannot register a null module."));
    }

    try {
        const ModuleDescriptor descriptor = module->descriptor();
        if (descriptor.module_id.empty() || descriptor.module_id.size() > 128) {
            return forge::core::Result<void>::failure(module_error(
                forge::core::ErrorCode::InvalidArgument, "Module ID must contain between one and 128 bytes."));
        }
        if (!valid_process_role(descriptor.process_role)) {
            return forge::core::Result<void>::failure(module_error(
                forge::core::ErrorCode::InvalidArgument, "Module declares an unsupported process role."));
        }

        std::unordered_set<std::string> dependency_ids;
        for (const ModuleDependency& dependency : descriptor.dependencies) {
            if (dependency.module_id.empty() || dependency.module_id.size() > 128 ||
                dependency.version_range.empty() || dependency.version_range.size() > 64 ||
                !valid_dependency_mode(dependency.mode) ||
                !valid_process_role(dependency.target_process_role) ||
                !valid_dependency_boundary(descriptor.process_role, dependency)) {
                return forge::core::Result<void>::failure(module_error(
                    forge::core::ErrorCode::InvalidArgument,
                    "Module dependency metadata conflicts with the declared process boundary."));
            }
            if (!dependency_ids.insert(dependency.module_id).second) {
                return forge::core::Result<void>::failure(module_error(
                    forge::core::ErrorCode::AlreadyExists, "A module declares the same dependency more than once."));
            }
        }

        std::lock_guard lock(mutex_);
        if (transitioning_ || started_) {
            return forge::core::Result<void>::failure(module_error(
                forge::core::ErrorCode::InvalidState, "Modules can only be registered while the manager is inactive."));
        }
        for (const ModuleRecord& registered : modules_) {
            if (registered.descriptor.module_id == descriptor.module_id) {
                return forge::core::Result<void>::failure(module_error(
                    forge::core::ErrorCode::AlreadyExists, "A module with this ID is already registered."));
            }
        }

        modules_.push_back(ModuleRecord{
            std::move(module), descriptor, ModuleState::Registered});
    } catch (const std::bad_alloc&) {
        return forge::core::Result<void>::failure(module_error(
            forge::core::ErrorCode::OutOfMemory, "Unable to allocate while registering an Engine Host module."));
    } catch (...) {
        return forge::core::Result<void>::failure(module_error(
            forge::core::ErrorCode::InternalError, "Unexpected failure while registering an Engine Host module."));
    }
    return forge::core::Result<void>::success();
}

forge::core::Result<std::vector<std::size_t>> ModuleManager::resolve_start_order() const {
    std::unordered_map<std::string, std::size_t> indices;
    indices.reserve(modules_.size());
    for (std::size_t index = 0; index < modules_.size(); ++index) {
        indices.emplace(modules_[index].descriptor.module_id, index);
    }

    std::vector<std::size_t> sorted_indices;
    sorted_indices.reserve(modules_.size());
    for (std::size_t index = 0; index < modules_.size(); ++index) {
        sorted_indices.push_back(index);
    }
    std::sort(sorted_indices.begin(), sorted_indices.end(), [this](const std::size_t left, const std::size_t right) {
        return modules_[left].descriptor.module_id < modules_[right].descriptor.module_id;
    });

    std::vector<std::uint8_t> visit_state(modules_.size(), 0);
    std::vector<std::size_t> order;
    order.reserve(modules_.size());

    std::function<forge::core::Result<void>(std::size_t)> visit =
        [this, &indices, &visit_state, &order, &visit](const std::size_t index)
            -> forge::core::Result<void> {
        if (visit_state[index] == 2) {
            return forge::core::Result<void>::success();
        }
        if (visit_state[index] == 1) {
            return forge::core::Result<void>::failure(module_error(
                forge::core::ErrorCode::InvalidState, "Module dependency graph contains a cycle."));
        }
        visit_state[index] = 1;

        for (const ModuleDependency& dependency : modules_[index].descriptor.dependencies) {
            if (dependency.mode == ModuleDependencyMode::Ipc) {
                continue;
            }

            const auto found = indices.find(dependency.module_id);
            if (found == indices.end()) {
                return forge::core::Result<void>::failure(module_error(
                    forge::core::ErrorCode::NotFound,
                    "Required in-process module '" + dependency.module_id + "' is not registered."));
            }

            bool valid_range = false;
            const ModuleVersion& actual = modules_[found->second].descriptor.version;
            if (!version_satisfies(actual, dependency.version_range, valid_range)) {
                return forge::core::Result<void>::failure(module_error(
                    valid_range ? forge::core::ErrorCode::Unsupported : forge::core::ErrorCode::InvalidArgument,
                    valid_range
                        ? "Module '" + dependency.module_id + "' does not satisfy the required version range."
                        : "Module dependency contains an invalid semantic-version range."));
            }

            const auto dependency_started = visit(found->second);
            if (!dependency_started) {
                return dependency_started;
            }
        }

        visit_state[index] = 2;
        order.push_back(index);
        return forge::core::Result<void>::success();
    };

    for (const std::size_t index : sorted_indices) {
        const auto resolved = visit(index);
        if (!resolved) {
            return forge::core::Result<std::vector<std::size_t>>::failure(resolved.error());
        }
    }
    return forge::core::Result<std::vector<std::size_t>>::success(std::move(order));
}

void ModuleManager::set_state(const std::size_t index, const ModuleState state) {
    std::lock_guard lock(mutex_);
    if (index < modules_.size()) {
        modules_[index].state = state;
    }
}

forge::core::Result<void> ModuleManager::start_all() {
    {
        std::lock_guard lock(mutex_);
        if (started_ || transitioning_) {
            return forge::core::Result<void>::failure(module_error(
                forge::core::ErrorCode::InvalidState, "Module startup is already active or the modules are running."));
        }
        transitioning_ = true;
    }

    forge::core::Result<std::vector<std::size_t>> order =
        forge::core::Result<std::vector<std::size_t>>::failure(
            module_error(forge::core::ErrorCode::InternalError, "Module dependency resolution did not run."));
    try {
        order = resolve_start_order();
    } catch (const std::bad_alloc&) {
        std::lock_guard lock(mutex_);
        transitioning_ = false;
        return forge::core::Result<void>::failure(module_error(
            forge::core::ErrorCode::OutOfMemory, "Unable to allocate while resolving the module dependency graph."));
    } catch (...) {
        std::lock_guard lock(mutex_);
        transitioning_ = false;
        return forge::core::Result<void>::failure(module_error(
            forge::core::ErrorCode::InternalError, "Unexpected exception while resolving the module dependency graph."));
    }
    if (!order) {
        std::lock_guard lock(mutex_);
        transitioning_ = false;
        return forge::core::Result<void>::failure(order.error());
    }

    std::vector<std::size_t> started_indices;
    try {
        started_indices.reserve(order.value().size());
    } catch (const std::bad_alloc&) {
        std::lock_guard lock(mutex_);
        transitioning_ = false;
        return forge::core::Result<void>::failure(module_error(
            forge::core::ErrorCode::OutOfMemory, "Unable to allocate module startup rollback tracking."));
    }
    for (const std::size_t index : order.value()) {
        set_state(index, ModuleState::Starting);
        forge::core::Result<void> initialized = forge::core::Result<void>::success();
        try {
            initialized = modules_[index].implementation->initialize();
        } catch (...) {
            initialized = forge::core::Result<void>::failure(module_error(
                forge::core::ErrorCode::InternalError,
                "Module '" + modules_[index].descriptor.module_id + "' threw during initialization."));
        }

        if (!initialized) {
            set_state(index, ModuleState::Failed);
            bool cleanup_failed = false;
            std::string cleanup_message;

            const auto cleanup_current = modules_[index].implementation->shutdown();
            if (!cleanup_current) {
                cleanup_failed = true;
                cleanup_message = cleanup_current.error().message;
            }

            for (auto previous = started_indices.rbegin(); previous != started_indices.rend(); ++previous) {
                set_state(*previous, ModuleState::Stopping);
                const auto stopped = modules_[*previous].implementation->shutdown();
                if (!stopped) {
                    if (!cleanup_failed) {
                        cleanup_message = stopped.error().message;
                    }
                    cleanup_failed = true;
                    set_state(*previous, ModuleState::Failed);
                } else {
                    set_state(*previous, ModuleState::Stopped);
                }
            }

            {
                std::lock_guard lock(mutex_);
                started_order_.clear();
                started_ = false;
                transitioning_ = false;
            }

            if (cleanup_failed) {
                return forge::core::Result<void>::failure(module_error(
                    forge::core::ErrorCode::InternalError,
                    "Module startup failed: " + initialized.error().message +
                        "; startup rollback also failed: " + cleanup_message));
            }
            return forge::core::Result<void>::failure(initialized.error());
        }

        set_state(index, ModuleState::Running);
        started_indices.push_back(index);
    }

    {
        std::lock_guard lock(mutex_);
        started_order_ = std::move(started_indices);
        started_ = true;
        transitioning_ = false;
    }
    return forge::core::Result<void>::success();
}

forge::core::Result<void> ModuleManager::stop_all() {
    std::vector<std::size_t> order;
    {
        std::lock_guard lock(mutex_);
        if (transitioning_) {
            return forge::core::Result<void>::failure(module_error(
                forge::core::ErrorCode::InvalidState, "Module lifecycle transition is already in progress."));
        }
        if (!started_) {
            return forge::core::Result<void>::success();
        }
        try {
            order = started_order_;
        } catch (const std::bad_alloc&) {
            return forge::core::Result<void>::failure(module_error(
                forge::core::ErrorCode::OutOfMemory, "Unable to allocate module shutdown tracking."));
        }
        transitioning_ = true;
    }

    bool shutdown_failed = false;
    forge::core::Error first_error{};
    for (auto module = order.rbegin(); module != order.rend(); ++module) {
        set_state(*module, ModuleState::Stopping);
        const auto stopped = modules_[*module].implementation->shutdown();
        if (!stopped) {
            if (!shutdown_failed) {
                first_error = stopped.error();
            }
            shutdown_failed = true;
            set_state(*module, ModuleState::Failed);
        } else {
            set_state(*module, ModuleState::Stopped);
        }
    }

    {
        std::lock_guard lock(mutex_);
        started_order_.clear();
        started_ = false;
        transitioning_ = false;
    }

    if (shutdown_failed) {
        return forge::core::Result<void>::failure(first_error);
    }
    return forge::core::Result<void>::success();
}

std::vector<ModuleStatus> ModuleManager::status() const {
    std::lock_guard lock(mutex_);
    std::vector<ModuleStatus> result;
    result.reserve(modules_.size());
    for (const ModuleRecord& module : modules_) {
        result.push_back(ModuleStatus{module.descriptor.module_id, module.state});
    }
    return result;
}

bool ModuleManager::is_started() const {
    std::lock_guard lock(mutex_);
    return started_;
}

} // namespace forge::engine_host
