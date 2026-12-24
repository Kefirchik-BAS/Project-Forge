#include <forge/ecs/frame_runner.hpp>

#include <cmath>
#include <iostream>
#include <string>
#include <utility>
#include <vector>

namespace {

/// Collects independent frame-runner test failures without aborting later cases.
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

/// Registers a phase callback that appends its stable label to the execution trace.
void add_trace_system(
    forge::ecs::SystemScheduler& scheduler,
    const forge::ecs::SystemPhase phase,
    const std::string& name,
    std::vector<std::string>& trace) {
    forge::ecs::SystemDescriptor descriptor;
    descriptor.name = name;
    descriptor.phase = phase;
    descriptor.execute = [&trace, name](forge::ecs::SystemContext&) {
        trace.push_back(name);
        return forge::core::Result<void>::success();
    };
    (void)scheduler.add_system(std::move(descriptor));
}

/// Verifies phase ordering, bounded fixed steps and matching PhysicsSync step ordinals.
void test_frame_order_and_fixed_steps(TestContext& test) {
    forge::ecs::World world;
    test.expect(world.configure().has_value() && world.start().has_value(),
                "Frame-order fixture configures and starts its World.");

    forge::ecs::SystemScheduler scheduler;
    std::vector<std::string> trace;
    add_trace_system(scheduler, forge::ecs::SystemPhase::PreUpdate, "PreUpdate", trace);

    forge::ecs::SystemDescriptor fixed;
    fixed.name = "FixedUpdate";
    fixed.phase = forge::ecs::SystemPhase::FixedUpdate;
    fixed.execute = [&trace](forge::ecs::SystemContext& context) {
        trace.push_back("FixedUpdate" + std::to_string(context.fixed_step_index()));
        return forge::core::Result<void>::success();
    };
    test.expect(scheduler.add_system(std::move(fixed)).has_value(),
                "FixedUpdate trace system registers.");

    forge::ecs::SystemDescriptor physics;
    physics.name = "PhysicsSync";
    physics.phase = forge::ecs::SystemPhase::PhysicsSync;
    physics.execute = [&trace](forge::ecs::SystemContext& context) {
        trace.push_back("PhysicsSync" + std::to_string(context.fixed_step_index()));
        return forge::core::Result<void>::success();
    };
    test.expect(scheduler.add_system(std::move(physics)).has_value(),
                "PhysicsSync trace system registers.");

    add_trace_system(scheduler, forge::ecs::SystemPhase::Update, "Update", trace);
    add_trace_system(scheduler, forge::ecs::SystemPhase::Animation, "Animation", trace);
    add_trace_system(scheduler, forge::ecs::SystemPhase::PostUpdate, "PostUpdate", trace);
    add_trace_system(scheduler, forge::ecs::SystemPhase::RenderPrep, "RenderPrep", trace);

    forge::core::FixedStepConfig config;
    config.fixed_delta_seconds = 0.01;
    config.max_frame_delta_seconds = 0.1;
    config.max_substeps = 4;
    auto created = forge::ecs::WorldFrameRunner::create(scheduler, config);
    test.expect(created.has_value(), "A valid fixed-step configuration creates a frame runner.");
    if (!created) return;
    auto runner = std::move(created).value();

    test.expect(runner.set_physics_step([&trace](forge::ecs::World&, double dt) {
        if (dt != 0.01) return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InvalidArgument, "test.physics", "Wrong fixed delta."});
        trace.push_back("Solver");
        return forge::core::Result<void>::success();
    }).has_value(), "Backend step is installed.");
    const auto frame = runner.run_frame(world, 0.025);
    test.expect(frame && frame.value().frame_index == 1 &&
                    frame.value().fixed_steps_executed == 2 &&
                    frame.value().total_fixed_steps == 2 &&
                    frame.value().interpolation_alpha > 0.49 &&
                    frame.value().interpolation_alpha < 0.51,
                "A 25 ms frame emits two fixed steps and preserves interpolation remainder.");

    const std::vector<std::string> expected{
        "PreUpdate", "FixedUpdate1", "Solver", "PhysicsSync1",
        "FixedUpdate2", "Solver", "PhysicsSync2", "Update",
        "Animation", "PostUpdate", "RenderPrep"
    };
    test.expect(trace == expected,
                "The runner executes each fixed-step PhysicsSync immediately after its FixedUpdate.");

    forge::ecs::World other_world;
    test.expect(other_world.configure().has_value() && other_world.start().has_value(),
                "Cross-World fixture starts.");
    test.expect(!runner.run_frame(other_world, 0.01),
                "A frame runner cannot transfer its accumulated clock to a different World.");
}

/// Verifies pause/resume, single-step behavior and callback-failure isolation across later phases.
void test_pause_single_step_and_system_failure(TestContext& test) {
    forge::ecs::World world;
    test.expect(world.configure().has_value() && world.start().has_value(),
                "Pause fixture configures and starts its World.");

    forge::ecs::SystemScheduler scheduler;
    bool update_ran_after_failure = false;

    forge::ecs::SystemDescriptor failing;
    failing.name = "FailingPreUpdate";
    failing.phase = forge::ecs::SystemPhase::PreUpdate;
    failing.execute = [](forge::ecs::SystemContext&) {
        return forge::core::Result<void>::failure(
            {forge::core::ErrorCode::InternalError, "test.frame",
             "Injected PreUpdate failure."});
    };
    test.expect(scheduler.add_system(std::move(failing)).has_value(),
                "A failing PreUpdate system registers.");

    forge::ecs::SystemDescriptor update;
    update.name = "HealthyUpdate";
    update.phase = forge::ecs::SystemPhase::Update;
    update.execute = [&update_ran_after_failure](forge::ecs::SystemContext&) {
        update_ran_after_failure = true;
        return forge::core::Result<void>::success();
    };
    test.expect(scheduler.add_system(std::move(update)).has_value(),
                "A healthy Update system registers.");

    auto created = forge::ecs::WorldFrameRunner::create(scheduler);
    test.expect(created.has_value(), "The default frame runner configuration is valid.");
    if (!created) return;
    auto runner = std::move(created).value();

    const auto first_frame = runner.run_frame(world, 1.0 / 60.0);
    test.expect(first_frame && first_frame.value().had_system_failure &&
                    first_frame.value().first_system_failure.has_value() &&
                    update_ran_after_failure && !scheduler.is_enabled("FailingPreUpdate"),
                "A failed system is quarantined while the frame runner continues later phases.");

    test.expect(runner.pause(world).has_value() &&
                    world.state() == forge::ecs::WorldState::Paused,
                "Runner pause freezes both the World and fixed-step clock.");
    test.expect(!runner.run_frame(world, 0.016),
                "Normal frame execution is rejected while the World is paused.");

    const auto single = runner.step_once(world);
    test.expect(single && single.value().fixed_steps_executed == 1 &&
                    single.value().total_fixed_steps == 2 &&
                    world.state() == forge::ecs::WorldState::Paused,
                "Single-step runs one fixed tick and returns the World to Paused.");

    test.expect(runner.resume(world).has_value() &&
                    world.state() == forge::ecs::WorldState::Running,
                "Runner resume restores variable and fixed frame execution.");
    const auto resumed_frame = runner.run_frame(world, 1.0 / 60.0);
    test.expect(resumed_frame && resumed_frame.value().frame_index == 3 &&
                    !resumed_frame.value().had_system_failure,
                "The runner continues after resume with the failed system still quarantined.");
}

/// Verifies cooperative system cancellation is reported without aborting healthy later phases.
void test_frame_runner_cancellation_report(TestContext& test) {
    forge::ecs::World world;
    test.expect(world.configure().has_value() && world.start().has_value(),
                "Cancellation-report fixture starts its World.");

    forge::ecs::CancellationSource cancellation;
    cancellation.cancel();
    forge::ecs::SystemScheduler scheduler;
    bool cancelled_callback_ran = false;
    bool healthy_update_ran = false;

    forge::ecs::SystemDescriptor cancelled;
    cancelled.name = "CancelledPreUpdate";
    cancelled.phase = forge::ecs::SystemPhase::PreUpdate;
    cancelled.cancellation = cancellation.token();
    cancelled.execute = [&cancelled_callback_ran](forge::ecs::SystemContext&) {
        cancelled_callback_ran = true;
        return forge::core::Result<void>::success();
    };
    test.expect(scheduler.add_system(std::move(cancelled)).has_value(),
                "A cancellation-aware PreUpdate system registers.");

    forge::ecs::SystemDescriptor healthy;
    healthy.name = "HealthyAfterCancellation";
    healthy.phase = forge::ecs::SystemPhase::Update;
    healthy.execute = [&healthy_update_ran](forge::ecs::SystemContext&) {
        healthy_update_ran = true;
        return forge::core::Result<void>::success();
    };
    test.expect(scheduler.add_system(std::move(healthy)).has_value(),
                "A healthy Update system registers after the cancellable system.");

    auto created = forge::ecs::WorldFrameRunner::create(scheduler);
    test.expect(created.has_value(), "Cancellation-report frame runner is created.");
    if (!created) return;
    auto runner = std::move(created).value();

    const auto cancelled_frame = runner.run_frame(world, 1.0 / 60.0);
    test.expect(cancelled_frame && cancelled_frame.value().had_system_cancellation &&
                    cancelled_frame.value().first_system_cancellation.has_value() &&
                    !cancelled_frame.value().had_system_failure &&
                    !cancelled_callback_ran && healthy_update_ran,
                "The frame report records cooperative cancellation and continues healthy later phases.");

    cancellation.reset();
    const auto resumed_frame = runner.run_frame(world, 1.0 / 60.0);
    test.expect(resumed_frame && !resumed_frame.value().had_system_cancellation &&
                    cancelled_callback_ran,
                "Resetting the token allows the cancelled system to run in a later frame.");
}

/// Verifies invalid timing configurations and invalid World lifecycle usage are rejected.
void test_invalid_frame_inputs(TestContext& test) {
    forge::ecs::SystemScheduler scheduler;
    forge::core::FixedStepConfig invalid;
    invalid.fixed_delta_seconds = 0.0;
    const auto invalid_runner = forge::ecs::WorldFrameRunner::create(scheduler, invalid);
    test.expect(!invalid_runner &&
                    invalid_runner.error().code == forge::core::ErrorCode::InvalidArgument,
                "A zero fixed interval is rejected.");

    forge::ecs::World world;
    auto valid_runner = forge::ecs::WorldFrameRunner::create(scheduler);
    test.expect(valid_runner.has_value(), "A valid runner can be created for lifecycle validation.");
    if (!valid_runner) return;
    auto runner = std::move(valid_runner).value();
    test.expect(!runner.run_frame(world, 0.016) &&
                    !runner.step_once(world) &&
                    !runner.pause(world),
                "Frame execution and pause are rejected before the World is configured and running.");
}

} // namespace

/// Runs the isolated ECS frame-runner tests.
int main() {
    TestContext test;
    test_frame_order_and_fixed_steps(test);
    test_pause_single_step_and_system_failure(test);
    test_frame_runner_cancellation_report(test);
    test_invalid_frame_inputs(test);
    if (test.failures() != 0) {
        std::cerr << "Project Forge ECS frame runner tests: FAIL ("
                  << test.failures() << " failures)\n";
        return 1;
    }
    std::cout << "Project Forge ECS frame runner tests: PASS\n";
    return 0;
}
