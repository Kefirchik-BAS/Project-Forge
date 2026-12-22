#include <forge/ecs/system.hpp>

#include <iostream>

namespace {

/// Collects independent scheduler test failures without aborting later cases.
class TestContext {
public:
    /// Records a failed assertion with a concise stable label.
    void expect(const bool condition, const char* message) {
        if (!condition) {
            ++failures_;
            std::cerr << "FAILED: " << message << '\n';
        }
    }

    /// Returns the number of failed assertions.
    [[nodiscard]] int failures() const noexcept { return failures_; }

private:
    int failures_{0};
};

struct Position { float x; float y; };
struct Velocity { float x; float y; };

/// Verifies phase ordering, declared access, barrier visibility and per-system rollback/quarantine.
void test_scheduler_barrier_and_quarantine(TestContext& test) {
    forge::ecs::World world;
    const auto position = world.register_component<Position>({9101}, 1);
    const auto velocity = world.register_component<Velocity>({9102}, 1);
    const auto entity = world.create_entity();
    test.expect(position && velocity && entity, "Scheduler fixture registers components and creates an entity.");
    if (!position || !velocity || !entity) return;

    Position initial{2.0F, 3.0F};
    test.expect(world.set_components(entity.value(), {position.value()},
                                     {{position.value()->id, &initial}}).has_value(),
                "Scheduler fixture stores its initial Position.");
    test.expect(world.start().has_value(), "Scheduler fixture starts its World before phase execution.");

    forge::ecs::SystemScheduler scheduler;
    bool observer_saw_old_state = false;
    bool later_system_ran = false;
    bool deferred_create_queued = false;
    forge::ecs::Entity rolled_back_entity{};
    int mover_runs = 0;

    forge::ecs::SystemDescriptor mover;
    mover.name = "Mover";
    mover.phase = forge::ecs::SystemPhase::Update;
    mover.access = {{position.value()->id, forge::ecs::ComponentAccessMode::Read},
                    {velocity.value()->id, forge::ecs::ComponentAccessMode::Write}};
    mover.may_change_structure = true;
    mover.execute = [&](forge::ecs::SystemContext& context) {
        ++mover_runs;
        test.expect(context.world_id() == world.id() &&
                        context.phase() == forge::ecs::SystemPhase::Update &&
                        context.delta_seconds() == 0.016,
                    "SystemContext exposes stable World, phase and delta metadata.");
        const auto existing_velocity = context.get_component<Velocity>(entity.value());
        if (existing_velocity) return forge::core::Result<void>::success();
        if (existing_velocity.error().code != forge::core::ErrorCode::NotFound) {
            return forge::core::Result<void>::failure(existing_velocity.error());
        }
        const auto current = context.get_component<Position>(entity.value());
        if (!current) return forge::core::Result<void>::failure(current.error());
        Velocity next{current.value()->x + 1.0F, current.value()->y + 2.0F};
        return context.queue_set_components(
            entity.value(), {position.value(), velocity.value()},
            {{velocity.value()->id, &next}});
    };
    test.expect(scheduler.add_system(std::move(mover)).has_value(),
                "A valid system with unique read/write declarations registers.");

    forge::ecs::SystemDescriptor observer;
    observer.name = "Observer";
    observer.phase = forge::ecs::SystemPhase::Update;
    observer.access = {{position.value()->id, forge::ecs::ComponentAccessMode::Read},
                        {velocity.value()->id, forge::ecs::ComponentAccessMode::Read}};
    observer.execute = [&](forge::ecs::SystemContext& context) {
        const auto before_barrier = context.get_component<Velocity>(entity.value());
        observer_saw_old_state = !before_barrier &&
            before_barrier.error().code == forge::core::ErrorCode::NotFound;
        return forge::core::Result<void>::success();
    };
    test.expect(scheduler.add_system(std::move(observer)).has_value(),
                "A read-only observer registers after the writer.");

    forge::ecs::SystemDescriptor failing;
    failing.name = "FaultingSystem";
    failing.phase = forge::ecs::SystemPhase::Update;
    failing.access = {{position.value()->id, forge::ecs::ComponentAccessMode::Write}};
    failing.may_change_structure = true;
    failing.execute = [&](forge::ecs::SystemContext& context) {
        Position spawned{90.0F, 91.0F};
        const auto created = context.queue_create_entity(
            {position.value()}, {{position.value()->id, &spawned}});
        if (!created) return forge::core::Result<void>::failure(created.error());
        deferred_create_queued = true;
        rolled_back_entity = created.value();
        const auto queued = context.queue_destroy_entity(entity.value());
        if (!queued) return queued;
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InternalError, "test.system", "Injected system failure."});
    };
    test.expect(scheduler.add_system(std::move(failing)).has_value(),
                "A structural system registers before runtime.");

    forge::ecs::SystemDescriptor later;
    later.name = "IndependentSystem";
    later.phase = forge::ecs::SystemPhase::Update;
    later.execute = [&](forge::ecs::SystemContext&) {
        later_system_ran = true;
        return forge::core::Result<void>::success();
    };
    test.expect(scheduler.add_system(std::move(later)).has_value(),
                "An independent system registers after the faulting system.");

    const auto first_phase = scheduler.run_phase(
        world, forge::ecs::SystemPhase::Update, 0.016);
    test.expect(!first_phase && first_phase.error().code == forge::core::ErrorCode::InternalError,
                "The phase reports the first quarantined system failure.");
    test.expect(observer_saw_old_state,
                "Structural commands from earlier systems stay invisible until the phase barrier.");
    test.expect(later_system_ran && world.is_alive(entity.value()) &&
                    deferred_create_queued && !world.is_alive(rolled_back_entity) &&
                    world.entity_count() == 1,
                "The failing system's destroy and deferred create are rolled back while healthy systems continue.");
    const auto committed_velocity = world.get_component<Velocity>(entity.value());
    test.expect(committed_velocity && committed_velocity.value()->x == 3.0F &&
                    committed_velocity.value()->y == 5.0F,
                "Successful systems' commands commit together after all callbacks complete.");
    test.expect(!scheduler.is_enabled("FaultingSystem"),
                "A system that returns an error is quarantined after its callback.");

    observer_saw_old_state = false;
    later_system_ran = false;
    const auto second_phase = scheduler.run_phase(
        world, forge::ecs::SystemPhase::Update, 0.016);
    test.expect(second_phase.has_value() && mover_runs == 2 && later_system_ran &&
                    !scheduler.is_enabled("FaultingSystem"),
                "Later phase execution skips the quarantined system while healthy systems continue.");
    const auto duplicate = scheduler.add_system(forge::ecs::SystemDescriptor{
        "Mover", forge::ecs::SystemPhase::Update, {}, false,
        [](forge::ecs::SystemContext&) { return forge::core::Result<void>::success(); }});
    test.expect(!duplicate && duplicate.error().code == forge::core::ErrorCode::AlreadyExists,
                "System names are unique within a scheduler.");
}

/// Verifies that callback-local component access cannot exceed its declared read set.
void test_scheduler_access_validation(TestContext& test) {
    forge::ecs::World world;
    const auto position = world.register_component<Position>({9201}, 1);
    const auto entity = world.create_entity();
    test.expect(position && entity, "Access validation fixture initializes.");
    if (!position || !entity) return;
    Position initial{1.0F, 1.0F};
    test.expect(world.set_components(entity.value(), {position.value()},
                                     {{position.value()->id, &initial}}).has_value(),
                "Access validation fixture stores Position.");

    const auto componentless_entity = world.create_entity();
    const auto destroy_target = world.create_entity();
    Position destroy_value{4.0F, 5.0F};
    const auto destroy_setup = destroy_target
        ? world.set_components(destroy_target.value(), {position.value()},
                               {{position.value()->id, &destroy_value}})
        : forge::core::Result<void>::failure(
              {forge::core::ErrorCode::InternalError, "test.system", "Entity creation failed."});
    test.expect(componentless_entity && destroy_target && destroy_setup,
                "Access validation fixtures include a componentless entity and a populated destroy target.");
    test.expect(world.start().has_value(),
                "Access validation fixture starts its World before scheduler phases.");

    forge::ecs::SystemScheduler scheduler;
    bool callback_rejected = false;
    forge::ecs::SystemDescriptor undeclared;
    undeclared.name = "UndeclaredReader";
    undeclared.phase = forge::ecs::SystemPhase::PreUpdate;
    undeclared.execute = [&](forge::ecs::SystemContext& context) {
        const auto result = context.get_component<Position>(entity.value());
        callback_rejected = !result &&
            result.error().code == forge::core::ErrorCode::InvalidState;
        return callback_rejected
            ? forge::core::Result<void>::success()
            : forge::core::Result<void>::failure(
                {forge::core::ErrorCode::InternalError, "test.system",
                 "Undeclared component read was unexpectedly accepted."});
    };
    test.expect(scheduler.add_system(std::move(undeclared)).has_value(),
                "A system may register with an empty access declaration.");
    const auto phase = scheduler.run_phase(world, forge::ecs::SystemPhase::PreUpdate, 0.0);
    test.expect(phase.has_value() && callback_rejected,
                "SystemContext rejects typed component reads missing from the access declaration.");

    forge::ecs::SystemScheduler removal_scheduler;
    bool undeclared_removal_rejected = false;
    forge::ecs::SystemDescriptor undeclared_removal;
    undeclared_removal.name = "UndeclaredRemoval";
    undeclared_removal.phase = forge::ecs::SystemPhase::Update;
    undeclared_removal.may_change_structure = true;
    undeclared_removal.execute = [&](forge::ecs::SystemContext& context) {
        const auto result = context.queue_set_components(entity.value(), {});
        undeclared_removal_rejected = !result &&
            result.error().code == forge::core::ErrorCode::InvalidState;
        return forge::core::Result<void>::success();
    };
    test.expect(removal_scheduler.add_system(std::move(undeclared_removal)).has_value(),
                "A structural system can register without declaring component writes.");

    forge::ecs::SystemDescriptor declared_removal;
    declared_removal.name = "DeclaredRemoval";
    declared_removal.phase = forge::ecs::SystemPhase::Update;
    declared_removal.access = {{position.value()->id, forge::ecs::ComponentAccessMode::Write}};
    declared_removal.may_change_structure = true;
    declared_removal.execute = [&](forge::ecs::SystemContext& context) {
        return context.queue_set_components(entity.value(), {});
    };
    test.expect(removal_scheduler.add_system(std::move(declared_removal)).has_value(),
                "A system can explicitly declare the component type it intends to remove.");

    const auto removal_phase = removal_scheduler.run_phase(
        world, forge::ecs::SystemPhase::Update, 0.016);
    const auto remaining_types = world.component_type_ids(entity.value());
    test.expect(removal_phase.has_value() && undeclared_removal_rejected &&
                    remaining_types && remaining_types.value().empty(),
                "Removing a component requires its explicit write declaration and succeeds when declared.");

    const auto empty_signature = world.component_type_ids(componentless_entity.value());
    test.expect(componentless_entity && empty_signature && empty_signature.value().empty(),
                "A live componentless entity exposes an empty component signature.");

    forge::ecs::SystemScheduler add_scheduler;
    forge::ecs::SystemDescriptor first_component;
    first_component.name = "AddFirstComponent";
    first_component.phase = forge::ecs::SystemPhase::PostUpdate;
    first_component.access = {{position.value()->id, forge::ecs::ComponentAccessMode::Write}};
    first_component.may_change_structure = true;
    first_component.execute = [&](forge::ecs::SystemContext& context) {
        Position value{8.0F, 9.0F};
        return context.queue_set_components(
            componentless_entity.value(), {position.value()}, {{position.value()->id, &value}});
    };
    test.expect(add_scheduler.add_system(std::move(first_component)).has_value(),
                "A system can add the first component to a componentless entity.");
    const auto add_phase = add_scheduler.run_phase(
        world, forge::ecs::SystemPhase::PostUpdate, 0.016);
    const auto added_position = world.get_component<Position>(componentless_entity.value());
    test.expect(add_phase.has_value() && added_position &&
                    added_position.value()->x == 8.0F && added_position.value()->y == 9.0F,
                "The scheduler commits a first component assignment for a componentless entity.");

    forge::ecs::SystemScheduler destroy_scheduler;
    bool undeclared_destroy_rejected = false;
    forge::ecs::SystemDescriptor undeclared_destroy;
    undeclared_destroy.name = "UndeclaredDestroy";
    undeclared_destroy.phase = forge::ecs::SystemPhase::PreUpdate;
    undeclared_destroy.may_change_structure = true;
    undeclared_destroy.execute = [&](forge::ecs::SystemContext& context) {
        const auto result = context.queue_destroy_entity(destroy_target.value());
        undeclared_destroy_rejected = !result &&
            result.error().code == forge::core::ErrorCode::InvalidState;
        return forge::core::Result<void>::success();
    };
    test.expect(destroy_scheduler.add_system(std::move(undeclared_destroy)).has_value(),
                "A structural system without component writes cannot destroy a populated entity.");

    forge::ecs::SystemDescriptor declared_destroy;
    declared_destroy.name = "DeclaredDestroy";
    declared_destroy.phase = forge::ecs::SystemPhase::PreUpdate;
    declared_destroy.access = {{position.value()->id, forge::ecs::ComponentAccessMode::Write}};
    declared_destroy.may_change_structure = true;
    declared_destroy.execute = [&](forge::ecs::SystemContext& context) {
        return context.queue_destroy_entity(destroy_target.value());
    };
    test.expect(destroy_scheduler.add_system(std::move(declared_destroy)).has_value(),
                "A system can declare write access before destroying an entity's components.");

    const auto destroy_phase = destroy_scheduler.run_phase(
        world, forge::ecs::SystemPhase::PreUpdate, 0.0);
    test.expect(destroy_phase.has_value() && undeclared_destroy_rejected &&
                    !world.is_alive(destroy_target.value()),
                "Entity destruction requires write access to every component and commits when declared.");

    forge::ecs::Entity created_by_system{};
    Position spawned_by_system{13.0F, 14.0F};
    forge::ecs::SystemScheduler create_scheduler;
    forge::ecs::SystemDescriptor create_from_system;
    create_from_system.name = "CreateDeferredEntity";
    create_from_system.phase = forge::ecs::SystemPhase::Animation;
    create_from_system.access = {{position.value()->id, forge::ecs::ComponentAccessMode::Write}};
    create_from_system.may_change_structure = true;
    create_from_system.execute = [&](forge::ecs::SystemContext& context) {
        const auto created = context.queue_create_entity(
            {position.value()}, {{position.value()->id, &spawned_by_system}});
        if (!created) return forge::core::Result<void>::failure(created.error());
        created_by_system = created.value();
        return forge::core::Result<void>::success();
    };
    test.expect(create_scheduler.add_system(std::move(create_from_system)).has_value(),
                "A system with structural permission and write access can register deferred creation.");
    const auto create_phase = create_scheduler.run_phase(
        world, forge::ecs::SystemPhase::Animation, 0.016);
    const auto system_spawned_position = world.get_component<Position>(created_by_system);
    test.expect(create_phase.has_value() && world.is_alive(created_by_system) &&
                    system_spawned_position &&
                    system_spawned_position.value()->x == 13.0F &&
                    system_spawned_position.value()->y == 14.0F,
                "A successful system callback commits its deferred entity and initial component values.");

    bool undeclared_create_rejected = false;
    forge::ecs::SystemScheduler undeclared_create_scheduler;
    forge::ecs::SystemDescriptor undeclared_create;
    undeclared_create.name = "UndeclaredCreate";
    undeclared_create.phase = forge::ecs::SystemPhase::PostUpdate;
    undeclared_create.may_change_structure = true;
    undeclared_create.execute = [&](forge::ecs::SystemContext& context) {
        Position value{1.0F, 2.0F};
        const auto created = context.queue_create_entity(
            {position.value()}, {{position.value()->id, &value}});
        undeclared_create_rejected = !created &&
            created.error().code == forge::core::ErrorCode::InvalidState;
        return forge::core::Result<void>::success();
    };
    test.expect(undeclared_create_scheduler.add_system(std::move(undeclared_create)).has_value(),
                "A structural system without write access can register but cannot create component data.");
    const auto undeclared_create_phase = undeclared_create_scheduler.run_phase(
        world, forge::ecs::SystemPhase::PostUpdate, 0.016);
    test.expect(undeclared_create_phase.has_value() && undeclared_create_rejected,
                "Deferred entity creation enforces write declarations for every initial component.");
}

} // namespace

/// Runs the standalone ECS system scheduler test suite.
int main() {
    TestContext test;
    test_scheduler_barrier_and_quarantine(test);
    test_scheduler_access_validation(test);
    if (test.failures() != 0) {
        std::cerr << "Project Forge ECS system tests: FAIL ("
                  << test.failures() << " failures)\n";
        return 1;
    }
    std::cout << "Project Forge ECS system tests: PASS\n";
    return 0;
}
