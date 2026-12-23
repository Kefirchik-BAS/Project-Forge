#include <forge/engine_host/module_manager.hpp>

#include <iostream>
#include <memory>
#include <string>
#include <utility>
#include <vector>

namespace {

/// Collects module lifecycle assertions and reports concise diagnostics.
class TestContext {
public:
    /// Records a failed assertion without aborting later test cases.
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

/// Provides one test module with configurable dependencies and initialization behavior.
class TestModule final : public forge::engine_host::IEngineModule {
public:
    /// Retains immutable module metadata and shared lifecycle observation output.
    TestModule(
        forge::engine_host::ModuleDescriptor descriptor,
        std::shared_ptr<std::vector<std::string>> events,
        const bool fail_initialization = false)
        : descriptor_(std::move(descriptor)),
          events_(std::move(events)),
          fail_initialization_(fail_initialization) {}

    /// Returns the immutable module descriptor registered with the manager.
    [[nodiscard]] const forge::engine_host::ModuleDescriptor& descriptor() const noexcept override {
        return descriptor_;
    }

    /// Records initialization and optionally injects a typed failure.
    [[nodiscard]] forge::core::Result<void> initialize() override {
        events_->push_back("init:" + descriptor_.module_id);
        if (fail_initialization_) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::InternalError, "test.module", "Injected initialization failure."});
        }
        return forge::core::Result<void>::success();
    }

    /// Records shutdown so tests can verify reverse dependency order.
    [[nodiscard]] forge::core::Result<void> shutdown() noexcept override {
        events_->push_back("stop:" + descriptor_.module_id);
        return forge::core::Result<void>::success();
    }

private:
    forge::engine_host::ModuleDescriptor descriptor_;
    std::shared_ptr<std::vector<std::string>> events_;
    bool fail_initialization_{false};
};

/// Builds one module descriptor with the requested identity, version and dependency list.
forge::engine_host::ModuleDescriptor descriptor(
    std::string module_id,
    const forge::engine_host::ModuleVersion version = {1, 0, 0},
    std::vector<forge::engine_host::ModuleDependency> dependencies = {}) {
    return forge::engine_host::ModuleDescriptor{
        std::move(module_id), version, std::move(dependencies)};
}

/// Creates one in-process dependency declaration using the requested version range.
forge::engine_host::ModuleDependency in_process_dependency(
    std::string module_id,
    std::string version_range,
    const forge::engine_host::ModuleProcessRole target_role =
        forge::engine_host::ModuleProcessRole::ReusableLibrary) {
    return forge::engine_host::ModuleDependency{
        std::move(module_id), std::move(version_range),
        forge::engine_host::ModuleDependencyMode::InProcess, target_role};
}

/// Creates an IPC dependency with an explicit remote process role.
forge::engine_host::ModuleDependency ipc_dependency(
    std::string module_id,
    std::string version_range,
    const forge::engine_host::ModuleProcessRole target_role) {
    return forge::engine_host::ModuleDependency{
        std::move(module_id), std::move(version_range),
        forge::engine_host::ModuleDependencyMode::Ipc, target_role};
}

/// Verifies dependency resolution produces deterministic startup and reverse shutdown order.
void test_topological_start_and_reverse_stop(TestContext& context) {
    auto events = std::make_shared<std::vector<std::string>>();
    forge::engine_host::ModuleManager manager;

    context.expect(manager.register_module(std::make_unique<TestModule>(
        descriptor("renderer", {1, 0, 0}, {in_process_dependency("core", "^1.0.0")}), events)).has_value(),
        "A module with a registered-later dependency can be registered.");
    context.expect(manager.register_module(std::make_unique<TestModule>(
        descriptor("scene", {1, 0, 0}, {in_process_dependency("renderer", "^1.0.0")}), events)).has_value(),
        "A transitive module dependency can be registered.");
    context.expect(manager.register_module(std::make_unique<TestModule>(
        descriptor("core", {1, 2, 0}), events)).has_value(),
        "The dependency provider can be registered after its dependents.");

    const auto started = manager.start_all();
    context.expect(started.has_value() && manager.is_started(),
                   "All modules start after dependency resolution succeeds.");
    context.expect(*events == std::vector<std::string>{
        "init:core", "init:renderer", "init:scene"},
        "Modules initialize in deterministic topological order.");

    const auto running_status = manager.status();
    context.expect(running_status.size() == 3 &&
                       running_status[0].state == forge::engine_host::ModuleState::Running &&
                       running_status[1].state == forge::engine_host::ModuleState::Running &&
                       running_status[2].state == forge::engine_host::ModuleState::Running,
                   "The manager publishes Running state after successful initialization.");

    context.expect(manager.stop_all().has_value() && !manager.is_started(),
                   "All running modules stop successfully.");
    context.expect(*events == std::vector<std::string>{
        "init:core", "init:renderer", "init:scene",
        "stop:scene", "stop:renderer", "stop:core"},
        "Modules shut down in reverse dependency order.");
    context.expect(manager.stop_all().has_value(),
                   "Repeated stop_all calls are safe after shutdown.");
}

/// Verifies missing in-process dependencies are rejected before any module initializes.
void test_missing_dependency(TestContext& context) {
    auto events = std::make_shared<std::vector<std::string>>();
    forge::engine_host::ModuleManager manager;
    (void)manager.register_module(std::make_unique<TestModule>(
        descriptor("renderer", {1, 0, 0}, {in_process_dependency("missing", "^1.0.0")}), events));

    const auto result = manager.start_all();
    context.expect(!result.has_value() && result.error().code == forge::core::ErrorCode::NotFound,
                   "A missing required in-process dependency is rejected.");
    context.expect(events->empty() && !manager.is_started(),
                   "Dependency validation completes before module initialization.");
}

/// Verifies incompatible semantic versions are rejected before module initialization.
void test_version_mismatch(TestContext& context) {
    auto events = std::make_shared<std::vector<std::string>>();
    forge::engine_host::ModuleManager manager;
    (void)manager.register_module(std::make_unique<TestModule>(
        descriptor("renderer", {1, 0, 0}, {in_process_dependency("core", "^1.0.0")}), events));
    (void)manager.register_module(std::make_unique<TestModule>(
        descriptor("core", {2, 0, 0}), events));

    const auto result = manager.start_all();
    context.expect(!result.has_value() && result.error().code == forge::core::ErrorCode::Unsupported,
                   "A dependency outside the requested caret range is rejected.");
    context.expect(events->empty(), "Version validation runs before any initialization.");
}

/// Verifies dependency cycles are rejected without starting any module.
void test_dependency_cycle(TestContext& context) {
    auto events = std::make_shared<std::vector<std::string>>();
    forge::engine_host::ModuleManager manager;
    (void)manager.register_module(std::make_unique<TestModule>(
        descriptor("a", {1, 0, 0}, {in_process_dependency("b", "^1.0.0")}), events));
    (void)manager.register_module(std::make_unique<TestModule>(
        descriptor("b", {1, 0, 0}, {in_process_dependency("a", "^1.0.0")}), events));

    const auto result = manager.start_all();
    context.expect(!result.has_value() && result.error().code == forge::core::ErrorCode::InvalidState,
                   "A cyclic in-process dependency graph is rejected.");
    context.expect(events->empty(), "Cycle detection completes before initialization.");
}

/// Verifies a failed module startup cleans itself and rolls back earlier modules in reverse order.
void test_startup_failure_rolls_back(TestContext& context) {
    auto events = std::make_shared<std::vector<std::string>>();
    forge::engine_host::ModuleManager manager;
    (void)manager.register_module(std::make_unique<TestModule>(
        descriptor("core"), events));
    (void)manager.register_module(std::make_unique<TestModule>(
        descriptor("renderer", {1, 0, 0}, {in_process_dependency("core", "^1.0.0")}),
        events, true));

    const auto result = manager.start_all();
    context.expect(!result.has_value() && !manager.is_started(),
                   "A module initialization failure aborts the complete startup attempt.");
    context.expect(*events == std::vector<std::string>{
        "init:core", "init:renderer", "stop:renderer", "stop:core"},
        "The failing module is cleaned up and earlier modules roll back in reverse order.");

    const auto states = manager.status();
    context.expect(states.size() == 2 &&
                       states[0].state == forge::engine_host::ModuleState::Stopped &&
                       states[1].state == forge::engine_host::ModuleState::Failed,
                   "Module states reflect successful rollback and the original startup failure.");
}

/// Verifies valid IPC dependencies are kept outside the local in-process graph.
void test_ipc_dependency(TestContext& context) {
    auto events = std::make_shared<std::vector<std::string>>();
    forge::engine_host::ModuleManager manager;
    const auto remote = ipc_dependency(
        "forge.asset.pipeline", "^0.1.0", forge::engine_host::ModuleProcessRole::AssetWorker);
    auto editor = descriptor("forge.editor", {1, 0, 0}, {remote});
    editor.process_role = forge::engine_host::ModuleProcessRole::Editor;
    (void)manager.register_module(std::make_unique<TestModule>(std::move(editor), events));

    context.expect(manager.start_all().has_value() &&
                       *events == std::vector<std::string>{"init:forge.editor"},
                   "A cross-process dependency is accepted only as an IPC edge.");
}

/// Verifies process-role mismatches are rejected before module activation.
void test_invalid_process_boundaries(TestContext& context) {
    auto events = std::make_shared<std::vector<std::string>>();

    forge::engine_host::ModuleManager cross_role_in_process;
    auto editor = descriptor("forge.editor", {1, 0, 0}, {
        in_process_dependency("forge.engine.host", "^0.1.0",
                               forge::engine_host::ModuleProcessRole::EngineHost)});
    editor.process_role = forge::engine_host::ModuleProcessRole::Editor;
    const auto rejected_in_process = cross_role_in_process.register_module(
        std::make_unique<TestModule>(std::move(editor), events));
    context.expect(!rejected_in_process.has_value() &&
                       rejected_in_process.error().code == forge::core::ErrorCode::InvalidArgument,
                   "An in-process edge cannot cross process roles.");

    forge::engine_host::ModuleManager same_role_ipc;
    auto engine = descriptor("forge.engine.host", {1, 0, 0}, {
        ipc_dependency("forge.engine.runtime", "^0.1.0",
                       forge::engine_host::ModuleProcessRole::EngineHost)});
    engine.process_role = forge::engine_host::ModuleProcessRole::EngineHost;
    const auto rejected_same_role = same_role_ipc.register_module(
        std::make_unique<TestModule>(std::move(engine), events));
    context.expect(!rejected_same_role.has_value() &&
                       rejected_same_role.error().code == forge::core::ErrorCode::InvalidArgument,
                   "An IPC edge cannot connect modules in the same process role.");

    forge::engine_host::ModuleManager library_ipc;
    const auto rejected_library = library_ipc.register_module(std::make_unique<TestModule>(
        descriptor("forge.library", {1, 0, 0}, {
            ipc_dependency("forge.worker", "^0.1.0",
                           forge::engine_host::ModuleProcessRole::BuildWorker)}), events));
    context.expect(!rejected_library.has_value() &&
                       rejected_library.error().code == forge::core::ErrorCode::InvalidArgument,
                   "A reusable library cannot own an IPC process boundary.");
}

/// Verifies duplicate module IDs are rejected before activation.
void test_duplicate_module_id(TestContext& context) {
    auto events = std::make_shared<std::vector<std::string>>();
    forge::engine_host::ModuleManager manager;
    context.expect(manager.register_module(std::make_unique<TestModule>(
        descriptor("core"), events)).has_value(),
        "The first module registration succeeds.");
    const auto duplicate = manager.register_module(std::make_unique<TestModule>(
        descriptor("core"), events));
    context.expect(!duplicate.has_value() && duplicate.error().code == forge::core::ErrorCode::AlreadyExists,
                   "A duplicate module ID is rejected.");
}

} // namespace

/// Runs module manager tests and returns non-zero when an assertion fails.
int main() {
    TestContext context;
    test_topological_start_and_reverse_stop(context);
    test_missing_dependency(context);
    test_version_mismatch(context);
    test_dependency_cycle(context);
    test_startup_failure_rolls_back(context);
    test_ipc_dependency(context);
    test_invalid_process_boundaries(context);
    test_duplicate_module_id(context);

    if (context.failures() != 0) {
        std::cerr << "Project Forge module-manager tests failed: " << context.failures() << '\n';
        return 1;
    }
    std::cout << "Project Forge module-manager tests: PASS\n";
    return 0;
}
