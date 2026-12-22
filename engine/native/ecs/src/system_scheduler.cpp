#include <forge/ecs/system.hpp>

#include <algorithm>
#include <cmath>
#include <exception>
#include <new>
#include <utility>

namespace forge::ecs {
namespace {

/// Creates a stable scheduler diagnostic for invalid declarations and callback failures.
[[nodiscard]] forge::core::Error system_error(
    const forge::core::ErrorCode code, const std::string& message) {
    return forge::core::Error{code, "ecs.system", message};
}

/// Reports whether a phase value belongs to the supported deterministic phase sequence.
[[nodiscard]] bool valid_phase(const SystemPhase phase) noexcept {
    return static_cast<std::uint8_t>(phase) <=
           static_cast<std::uint8_t>(SystemPhase::RenderPrep);
}

} // namespace

/// Binds immutable scheduling metadata to one non-copyable callback-local context.
SystemContext::SystemContext(
    World& world, const SystemPhase phase, const double delta_seconds,
    const std::uint64_t fixed_step_index, const std::vector<ComponentAccess>& access,
    const bool may_change_structure) noexcept
    : world_(&world), phase_(phase), delta_seconds_(delta_seconds),
      fixed_step_index_(fixed_step_index), access_(&access),
      may_change_structure_(may_change_structure) {}

/// Returns the identity of the World currently executing this callback.
WorldId SystemContext::world_id() const noexcept { return world_->id(); }

/// Returns the phase in which this callback is executing.
SystemPhase SystemContext::phase() const noexcept { return phase_; }

/// Returns the variable-step duration supplied by the host in seconds.
double SystemContext::delta_seconds() const noexcept { return delta_seconds_; }

/// Returns the fixed-step ordinal for FixedUpdate, or zero for other phases.
std::uint64_t SystemContext::fixed_step_index() const noexcept {
    return fixed_step_index_;
}

/// Reports whether a component is declared for read or write access.
bool SystemContext::can_read(const ComponentTypeId id) const noexcept {
    return std::any_of(access_->begin(), access_->end(),
                       [id](const ComponentAccess& item) {
                           return item.component == id;
                       });
}

/// Reports whether a component is explicitly declared writable.
bool SystemContext::can_write(const ComponentTypeId id) const noexcept {
    return std::any_of(access_->begin(), access_->end(),
                       [id](const ComponentAccess& item) {
                           return item.component == id &&
                                  item.mode == ComponentAccessMode::Write;
                       });
}

/// Returns a bounded entity snapshot after checking declared read access to every query term.
forge::core::Result<std::vector<Entity>> SystemContext::query(
    const EntityQuery& description) const {
    const auto validate = [this](const std::vector<ComponentTypeId>& terms) {
        return std::all_of(terms.begin(), terms.end(),
                           [this](const ComponentTypeId id) { return can_read(id); });
    };
    if (!validate(description.required) || !validate(description.optional) ||
        !validate(description.excluded)) {
        return forge::core::Result<std::vector<Entity>>::failure(
            system_error(forge::core::ErrorCode::InvalidState,
                         "A system query uses a component absent from its read access declaration."));
    }
    return world_->query(description);
}

/// Queues a component signature change only when every added or removed type is declared writable.
forge::core::Result<void> SystemContext::queue_set_components(
    const Entity entity,
    std::vector<const ComponentDescriptor*> target_descriptors,
    const std::vector<ComponentInput>& added_components) {
    if (!may_change_structure_) {
        return forge::core::Result<void>::failure(
            system_error(forge::core::ErrorCode::InvalidState,
                         "The system did not declare permission to change World structure."));
    }

    for (const ComponentInput& input : added_components) {
        if (!can_write(input.id)) {
            return forge::core::Result<void>::failure(
                system_error(forge::core::ErrorCode::InvalidState,
                             "A system can only add component values declared writable."));
        }
    }

    const auto current_types = world_->component_type_ids(entity);
    if (!current_types) {
        return forge::core::Result<void>::failure(current_types.error());
    }
    for (const ComponentTypeId current_type : current_types.value()) {
        const bool retained = std::any_of(
            target_descriptors.begin(), target_descriptors.end(),
            [current_type](const ComponentDescriptor* descriptor) {
                return descriptor != nullptr && descriptor->id == current_type;
            });
        if (!retained && !can_write(current_type)) {
            return forge::core::Result<void>::failure(
                system_error(forge::core::ErrorCode::InvalidState,
                             "A system can only remove component types declared writable."));
        }
    }

    return world_->queue_set_components(
        entity, std::move(target_descriptors), added_components);
}

/// Queues creation of an entity with a generated UUID and declared writable initial components.
forge::core::Result<Entity> SystemContext::queue_create_entity(
    std::vector<const ComponentDescriptor*> initial_descriptors,
    const std::vector<ComponentInput>& initial_components) {
    return queue_create_entity(
        forge::core::Uuid::generate_v7(), std::move(initial_descriptors), initial_components);
}

/// Queues creation with a caller-supplied stable UUID and declared writable initial components.
forge::core::Result<Entity> SystemContext::queue_create_entity(
    const forge::core::Uuid entity_uuid,
    std::vector<const ComponentDescriptor*> initial_descriptors,
    const std::vector<ComponentInput>& initial_components) {
    if (!may_change_structure_) {
        return forge::core::Result<Entity>::failure(
            system_error(forge::core::ErrorCode::InvalidState,
                         "The system did not declare permission to create entities."));
    }
    for (const ComponentInput& input : initial_components) {
        if (!can_write(input.id)) {
            return forge::core::Result<Entity>::failure(
                system_error(forge::core::ErrorCode::InvalidState,
                             "A system can only create initial component values declared writable."));
        }
    }
    return world_->queue_create_entity(
        entity_uuid, std::move(initial_descriptors), initial_components);
}

/// Queues entity destruction when the system can write every component owned by that entity.
forge::core::Result<void> SystemContext::queue_destroy_entity(const Entity entity) {
    if (!may_change_structure_) {
        return forge::core::Result<void>::failure(
            system_error(forge::core::ErrorCode::InvalidState,
                         "The system did not declare permission to change World structure."));
    }
    const auto current_types = world_->component_type_ids(entity);
    if (!current_types) {
        return forge::core::Result<void>::failure(current_types.error());
    }
    for (const ComponentTypeId component : current_types.value()) {
        if (!can_write(component)) {
            return forge::core::Result<void>::failure(
                system_error(forge::core::ErrorCode::InvalidState,
                             "Destroying an entity requires write access to every component it owns."));
        }
    }
    return world_->queue_destroy_entity(entity);
}

/// Registers a uniquely named system before or between phase executions.
forge::core::Result<void> SystemScheduler::add_system(SystemDescriptor descriptor) {
    if (executing_) {
        return forge::core::Result<void>::failure(
            system_error(forge::core::ErrorCode::InvalidState,
                         "Systems cannot be registered while a phase is executing."));
    }
    if (descriptor.name.empty() || !descriptor.execute || !valid_phase(descriptor.phase)) {
        return forge::core::Result<void>::failure(
            system_error(forge::core::ErrorCode::InvalidArgument,
                         "A system requires a name, supported phase and callback."));
    }
    if (systems_.size() >= kMaximumSystems ||
        descriptor.access.size() > kMaximumAccessTypes) {
        return forge::core::Result<void>::failure(
            system_error(forge::core::ErrorCode::ResourceExhausted,
                         "The system or component-access registration limit was reached."));
    }
    for (std::size_t index = 0; index < descriptor.access.size(); ++index) {
        const ComponentAccess& access = descriptor.access[index];
        if (!access.component.is_valid() ||
            static_cast<std::uint8_t>(access.mode) >
                static_cast<std::uint8_t>(ComponentAccessMode::Write)) {
            return forge::core::Result<void>::failure(
                system_error(forge::core::ErrorCode::InvalidArgument,
                             "System access declarations require valid component IDs and modes."));
        }
        for (std::size_t other = index + 1; other < descriptor.access.size(); ++other) {
            if (access.component == descriptor.access[other].component) {
                return forge::core::Result<void>::failure(
                    system_error(forge::core::ErrorCode::AlreadyExists,
                                 "A system cannot declare the same component access more than once."));
            }
        }
    }
    if (std::any_of(systems_.begin(), systems_.end(),
                    [&descriptor](const Entry& entry) {
                        return entry.descriptor.name == descriptor.name;
                    })) {
        return forge::core::Result<void>::failure(
            system_error(forge::core::ErrorCode::AlreadyExists,
                         "A system with the same name is already registered."));
    }
    try {
        systems_.push_back(Entry{std::move(descriptor), true});
    } catch (const std::bad_alloc&) {
        return forge::core::Result<void>::failure(
            system_error(forge::core::ErrorCode::OutOfMemory,
                         "Registering a system exhausted memory."));
    }
    return forge::core::Result<void>::success();
}

/// Executes enabled systems in registration order and commits successful commands at the phase barrier.
forge::core::Result<void> SystemScheduler::run_phase(
    World& world, const SystemPhase phase, const double delta_seconds,
    const std::uint64_t fixed_step_index) {
    if (executing_ || world.state() != WorldState::Running) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidState, "ecs.scheduler",
             "The scheduler is already executing or the World is not Running."});
    }
    if (!valid_phase(phase) || !std::isfinite(delta_seconds) || delta_seconds < 0.0 ||
        ((phase != SystemPhase::FixedUpdate && phase != SystemPhase::PhysicsSync) &&
         fixed_step_index != 0)) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidArgument, "ecs.scheduler",
             "The phase value, delta or fixed-step metadata is invalid."});
    }

    executing_ = true;
    struct ExecutionGuard {
        bool& executing;
        /// Restores the scheduler registration guard after every return path.
        ~ExecutionGuard() { executing = false; }
    } guard{executing_};

    bool callback_failed = false;
    forge::core::Error first_failure{};
    for (Entry& entry : systems_) {
        if (!entry.enabled || entry.descriptor.phase != phase) continue;
        const std::size_t checkpoint = world.pending_command_count();
        SystemContext context(world, phase, delta_seconds, fixed_step_index,
                              entry.descriptor.access, entry.descriptor.may_change_structure);
        forge::core::Result<void> result = forge::core::Result<void>::success();
        try {
            result = entry.descriptor.execute(context);
        } catch (const std::exception& exception) {
            result = forge::core::Result<void>::failure(
                system_error(forge::core::ErrorCode::InternalError,
                             "System '" + entry.descriptor.name + "' threw: " + exception.what()));
        } catch (...) {
            result = forge::core::Result<void>::failure(
                system_error(forge::core::ErrorCode::InternalError,
                             "System '" + entry.descriptor.name + "' threw an unknown exception."));
        }
        if (!result) {
            const auto rollback = world.discard_commands_from(checkpoint);
            entry.enabled = false;
            if (!callback_failed) {
                callback_failed = true;
                first_failure = forge::core::Error{
                    result.error().code,
                    "ecs.system.callback",
                    "System '" + entry.descriptor.name + "' failed: " + result.error().message};
                if (!rollback) first_failure.message += " System command rollback also failed.";
            }
        }
    }

    const auto committed = world.commit_commands();
    if (!committed) return committed;
    if (callback_failed) return forge::core::Result<void>::failure(std::move(first_failure));
    return forge::core::Result<void>::success();
}

/// Re-enables one quarantined system after its owner has handled the failure.
forge::core::Result<void> SystemScheduler::reenable_system(const std::string& name) {
    if (executing_) {
        return forge::core::Result<void>::failure(
            system_error(forge::core::ErrorCode::InvalidState,
                         "A system cannot be re-enabled during phase execution."));
    }
    const auto found = std::find_if(systems_.begin(), systems_.end(),
                                    [&name](const Entry& entry) {
                                        return entry.descriptor.name == name;
                                    });
    if (found == systems_.end()) {
        return forge::core::Result<void>::failure(
            system_error(forge::core::ErrorCode::NotFound,
                         "The requested system name is not registered."));
    }
    found->enabled = true;
    return forge::core::Result<void>::success();
}

/// Reports whether a named system is currently enabled.
bool SystemScheduler::is_enabled(const std::string& name) const noexcept {
    const auto found = std::find_if(systems_.begin(), systems_.end(),
                                    [&name](const Entry& entry) {
                                        return entry.descriptor.name == name;
                                    });
    return found != systems_.end() && found->enabled;
}

/// Returns the number of registered systems, including quarantined systems.
std::size_t SystemScheduler::system_count() const noexcept { return systems_.size(); }

} // namespace forge::ecs
