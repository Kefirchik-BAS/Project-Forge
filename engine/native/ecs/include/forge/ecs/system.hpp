#pragma once

#include <forge/core/result.hpp>
#include <forge/ecs/world.hpp>

#include <atomic>
#include <cstddef>
#include <cstdint>
#include <functional>
#include <memory>
#include <string>
#include <utility>
#include <vector>

namespace forge::ecs {

/// Defines deterministic simulation and render-preparation phases for one World frame.
enum class SystemPhase : std::uint8_t {
    PreUpdate,
    FixedUpdate,
    PhysicsSync,
    Update,
    Animation,
    PostUpdate,
    RenderPrep
};

/// Declares whether a system reads or writes one registered component type.
enum class ComponentAccessMode : std::uint8_t {
    Read,
    Write
};

/// Associates one stable component ID with a system's declared access mode.
struct ComponentAccess {
    ComponentTypeId component{};
    ComponentAccessMode mode{ComponentAccessMode::Read};
};

/// A copyable cooperative cancellation view shared by a system and its host.
class CancellationToken final {
public:
    CancellationToken() noexcept = default;

    /// Reports whether the associated cancellation source has been signaled.
    [[nodiscard]] bool is_cancelled() const noexcept {
        return state_ != nullptr && state_->load(std::memory_order_acquire);
    }

private:
    friend class CancellationSource;

    /// Shares one atomic cancellation flag with the owning source.
    explicit CancellationToken(std::shared_ptr<const std::atomic_bool> state) noexcept
        : state_(std::move(state)) {}

    std::shared_ptr<const std::atomic_bool> state_;
};

/// Owns a thread-safe cancellation flag that can be reset and reused by a system host.
class CancellationSource final {
public:
    CancellationSource()
        : state_(std::make_shared<std::atomic_bool>(false)) {}

    /// Returns a token that observes this source until all shared owners are released.
    [[nodiscard]] CancellationToken token() const noexcept {
        return CancellationToken(state_);
    }

    /// Signals cancellation to all tokens currently observing this source.
    void cancel() noexcept {
        state_->store(true, std::memory_order_release);
    }

    /// Clears the cancellation flag before a later system invocation.
    void reset() noexcept {
        state_->store(false, std::memory_order_release);
    }

private:
    std::shared_ptr<std::atomic_bool> state_;
};

/// Aggregated bounded counters and timing for scheduler activity.
struct SystemSchedulerDiagnostics {
    std::uint64_t phases_executed{0};
    std::uint64_t callbacks_executed{0};
    std::uint64_t callbacks_failed{0};
    std::uint64_t callbacks_cancelled{0};
    std::uint64_t systems_quarantined{0};
    std::uint64_t commands_committed{0};
    double last_phase_duration_ms{0.0};
    double total_phase_duration_ms{0.0};
};

/// Provides callback-scoped access to one World without exposing its storage layout.
class SystemContext final {
public:
    SystemContext(const SystemContext&) = delete;
    SystemContext& operator=(const SystemContext&) = delete;
    SystemContext(SystemContext&&) = delete;
    SystemContext& operator=(SystemContext&&) = delete;

    /// Returns the identity of the World currently executing this callback.
    [[nodiscard]] WorldId world_id() const noexcept;

    /// Returns the phase in which this callback is executing.
    [[nodiscard]] SystemPhase phase() const noexcept;

    /// Returns the variable-step duration supplied by the host in seconds.
    [[nodiscard]] double delta_seconds() const noexcept;

    /// Returns the fixed-step ordinal for FixedUpdate/PhysicsSync, or zero for variable-step phases.
    [[nodiscard]] std::uint64_t fixed_step_index() const noexcept;

    /// Reports whether the host has requested cooperative cancellation for this system.
    [[nodiscard]] bool is_cancelled() const noexcept;

    /// Returns a bounded entity snapshot after checking declared read access to every query term.
    [[nodiscard]] forge::core::Result<std::vector<Entity>> query(
        const EntityQuery& description) const;

    /// Queues a component signature change when every newly supplied value is declared writable.
    [[nodiscard]] forge::core::Result<void> queue_set_components(
        Entity entity,
        std::vector<const ComponentDescriptor*> target_descriptors,
        const std::vector<ComponentInput>& added_components = {});

    /// Queues creation of an entity with a generated UUID and declared writable initial components.
    [[nodiscard]] forge::core::Result<Entity> queue_create_entity(
        std::vector<const ComponentDescriptor*> initial_descriptors,
        const std::vector<ComponentInput>& initial_components = {});

    /// Queues creation with a caller-supplied stable UUID and declared writable initial components.
    [[nodiscard]] forge::core::Result<Entity> queue_create_entity(
        forge::core::Uuid entity_uuid,
        std::vector<const ComponentDescriptor*> initial_descriptors,
        const std::vector<ComponentInput>& initial_components = {});

    /// Queues entity destruction when this system declared structural mutation permission.
    [[nodiscard]] forge::core::Result<void> queue_destroy_entity(Entity entity);

    /// Returns a typed read-only component pointer when the system declared read or write access.
    template <typename TComponent>
    [[nodiscard]] forge::core::Result<const TComponent*> get_component(Entity entity) const {
        const auto id = world_->component_type_id<TComponent>();
        if (!id) {
            return forge::core::Result<const TComponent*>::failure(id.error());
        }
        if (!can_read(id.value())) {
            return forge::core::Result<const TComponent*>::failure(
                {forge::core::ErrorCode::InvalidState, "ecs.system",
                 "The system attempted to read a component absent from its access declaration."});
        }
        return world_->get_component<TComponent>(entity);
    }

private:
    friend class SystemScheduler;

    /// Binds immutable scheduling metadata to one non-copyable callback-local context.
    SystemContext(World& world, SystemPhase phase, double delta_seconds,
                  std::uint64_t fixed_step_index,
                  const std::vector<ComponentAccess>& access,
                  bool may_change_structure,
                  CancellationToken cancellation) noexcept;

    /// Reports whether a component is declared for read or write access.
    [[nodiscard]] bool can_read(ComponentTypeId id) const noexcept;

    /// Reports whether a component is explicitly declared writable.
    [[nodiscard]] bool can_write(ComponentTypeId id) const noexcept;

    World* world_;
    SystemPhase phase_;
    double delta_seconds_;
    std::uint64_t fixed_step_index_;
    const std::vector<ComponentAccess>* access_;
    bool may_change_structure_;
    CancellationToken cancellation_;
};

/// Describes one named system and its immutable access contract.
struct SystemDescriptor {
    std::string name;
    SystemPhase phase{SystemPhase::Update};
    std::vector<ComponentAccess> access;
    bool may_change_structure{false};
    std::function<forge::core::Result<void>(SystemContext&)> execute;
    CancellationToken cancellation;
};

/// Runs systems sequentially with declared access validation and one structural barrier per phase.
class SystemScheduler final {
public:
    /// Limits system registration and declared component access work.
    static constexpr std::size_t kMaximumSystems = 1024;
    static constexpr std::size_t kMaximumAccessTypes = 256;

    /// Registers a uniquely named system before or between phase executions.
    [[nodiscard]] forge::core::Result<void> add_system(SystemDescriptor descriptor);

    /// Executes enabled systems in registration order and commits successful commands at the phase barrier.
    [[nodiscard]] forge::core::Result<void> run_phase(
        World& world, SystemPhase phase, double delta_seconds,
        std::uint64_t fixed_step_index = 0);

    /// Re-enables one quarantined system after its owner has handled the failure.
    [[nodiscard]] forge::core::Result<void> reenable_system(const std::string& name);

    /// Reports whether a named system is currently enabled.
    [[nodiscard]] bool is_enabled(const std::string& name) const noexcept;

    /// Returns the number of registered systems, including quarantined systems.
    [[nodiscard]] std::size_t system_count() const noexcept;

    /// Returns a snapshot of bounded execution counters and phase timing.
    [[nodiscard]] SystemSchedulerDiagnostics diagnostics() const noexcept;

    /// Resets accumulated diagnostics when no phase is executing.
    void reset_diagnostics() noexcept;

private:
    struct Entry {
        SystemDescriptor descriptor;
        bool enabled{true};
    };

    std::vector<Entry> systems_;
    SystemSchedulerDiagnostics diagnostics_{};
    bool executing_{false};
};

} // namespace forge::ecs
