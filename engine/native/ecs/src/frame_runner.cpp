#include <forge/ecs/frame_runner.hpp>

#include <limits>
#include <utility>

namespace forge::ecs {
namespace {

/// Creates a stable frame-runner diagnostic.
[[nodiscard]] forge::core::Error frame_error(
    const forge::core::ErrorCode code, const char* message) {
    return forge::core::Error{code, "ecs.frame_runner", message};
}

} // namespace

/// Constructs a runner from an already validated fixed-step scheduler.
WorldFrameRunner::WorldFrameRunner(
    SystemScheduler& scheduler, forge::core::FixedStepScheduler fixed_step) noexcept
    : scheduler_(&scheduler), fixed_step_(std::move(fixed_step)) {}

/// Creates a frame runner after validating its fixed-step configuration.
forge::core::Result<WorldFrameRunner> WorldFrameRunner::create(
    SystemScheduler& scheduler, const forge::core::FixedStepConfig& config) {
    auto fixed_step = forge::core::FixedStepScheduler::create(config);
    if (!fixed_step) {
        return forge::core::Result<WorldFrameRunner>::failure(fixed_step.error());
    }
    return forge::core::Result<WorldFrameRunner>::success(
        WorldFrameRunner(scheduler, std::move(fixed_step).value()));
}

/// Binds the runner to one World and rejects attempts to reuse its clock across Worlds.
forge::core::Result<void> WorldFrameRunner::bind_world(World& world) {
    if (world_id_.has_value() && world_id_.value() != world.id()) {
        return forge::core::Result<void>::failure(
            frame_error(forge::core::ErrorCode::InvalidState,
                        "A WorldFrameRunner can only drive the World it was first bound to."));
    }
    if (!world_id_.has_value()) world_id_ = world.id();
    return forge::core::Result<void>::success();
}

/// Executes one phase and records quarantined callback failures without aborting the frame.
forge::core::Result<void> WorldFrameRunner::execute_phase(
    World& world, const SystemPhase phase, const double delta_seconds,
    const std::uint64_t fixed_step_index, FrameExecutionReport& report) {
    const auto result = scheduler_->run_phase(
        world, phase, delta_seconds, fixed_step_index);
    if (result) return forge::core::Result<void>::success();

    if (result.error().subsystem == "ecs.system.callback") {
        report.had_system_failure = true;
        if (!report.first_system_failure.has_value()) {
            report.first_system_failure = result.error();
        }
        return forge::core::Result<void>::success();
    }
    if (result.error().subsystem == "ecs.system.cancelled") {
        report.had_system_cancellation = true;
        if (!report.first_system_cancellation.has_value()) {
            report.first_system_cancellation = result.error();
        }
        return forge::core::Result<void>::success();
    }
    return forge::core::Result<void>::failure(result.error());
}

/// Installs the optional solver stage without permitting recursive mutation.
forge::core::Result<void> WorldFrameRunner::set_physics_step(PhysicsStep step) {
    if (executing_) return forge::core::Result<void>::failure(
        frame_error(forge::core::ErrorCode::InvalidState, "Cannot change the physics stage during execution."));
    physics_step_ = std::move(step);
    return forge::core::Result<void>::success();
}

/// Runs one variable frame and zero or more bounded FixedUpdate/PhysicsSync pairs.
forge::core::Result<FrameExecutionReport> WorldFrameRunner::run_frame(
    World& world, const double frame_delta_seconds) {
    if (executing_) {
        return forge::core::Result<FrameExecutionReport>::failure(
            frame_error(forge::core::ErrorCode::InvalidState,
                        "A frame cannot be entered recursively."));
    }
    if (world.state() != WorldState::Running || fixed_step_.is_paused()) {
        return forge::core::Result<FrameExecutionReport>::failure(
            frame_error(forge::core::ErrorCode::InvalidState,
                        "run_frame requires a Running World and an unpaused frame clock."));
    }
    if (frame_index_ == std::numeric_limits<std::uint64_t>::max()) {
        return forge::core::Result<FrameExecutionReport>::failure(
            frame_error(forge::core::ErrorCode::ResourceExhausted,
                        "The frame index reached its maximum value."));
    }
    const auto bound = bind_world(world);
    if (!bound) {
        return forge::core::Result<FrameExecutionReport>::failure(bound.error());
    }

    executing_ = true;
    struct ExecutionGuard {
        bool& executing;
        /// Clears the re-entrancy guard on every return path.
        ~ExecutionGuard() { executing = false; }
    } guard{executing_};

    const auto advance = fixed_step_.advance(frame_delta_seconds);
    if (!advance) {
        return forge::core::Result<FrameExecutionReport>::failure(advance.error());
    }

    FrameExecutionReport report;
    ++frame_index_;
    report.frame_index = frame_index_;
    report.fixed_steps_executed = advance.value().steps_to_run;
    report.total_fixed_steps = fixed_step_.total_steps();
    report.interpolation_alpha = advance.value().interpolation_alpha;
    report.dropped_time_seconds = advance.value().dropped_time_seconds;

    const double variable_delta = advance.value().scaled_frame_delta_seconds;
    auto phase = execute_phase(world, SystemPhase::PreUpdate, variable_delta, 0, report);
    if (!phase) return forge::core::Result<FrameExecutionReport>::failure(phase.error());

    const std::uint64_t first_step =
        report.total_fixed_steps - report.fixed_steps_executed + 1U;
    for (std::uint32_t step = 0; step < report.fixed_steps_executed; ++step) {
        const std::uint64_t step_index = first_step + step;
        phase = execute_phase(world, SystemPhase::FixedUpdate,
                              fixed_step_.fixed_delta_seconds(), step_index, report);
        if (!phase) return forge::core::Result<FrameExecutionReport>::failure(phase.error());

        if (physics_step_) {
            phase = physics_step_(world, fixed_step_.fixed_delta_seconds());
            if (!phase) return forge::core::Result<FrameExecutionReport>::failure(phase.error());
        }
        phase = execute_phase(world, SystemPhase::PhysicsSync,
                              fixed_step_.fixed_delta_seconds(), step_index, report);
        if (!phase) return forge::core::Result<FrameExecutionReport>::failure(phase.error());
    }

    constexpr SystemPhase kVariablePhases[] = {
        SystemPhase::Update,
        SystemPhase::Animation,
        SystemPhase::PostUpdate,
        SystemPhase::RenderPrep
    };
    for (const SystemPhase variable_phase : kVariablePhases) {
        phase = execute_phase(world, variable_phase, variable_delta, 0, report);
        if (!phase) return forge::core::Result<FrameExecutionReport>::failure(phase.error());
    }

    return forge::core::Result<FrameExecutionReport>::success(std::move(report));
}

/// Pauses both World execution and fixed-step accumulation.
forge::core::Result<void> WorldFrameRunner::pause(World& world) {
    if (executing_) {
        return forge::core::Result<void>::failure(
            frame_error(forge::core::ErrorCode::InvalidState,
                        "A World cannot be paused through the frame runner during phase execution."));
    }
    if (world.state() != WorldState::Running) {
        return forge::core::Result<void>::failure(
            frame_error(forge::core::ErrorCode::InvalidState,
                        "Runner pause requires a Running World."));
    }
    const auto bound = bind_world(world);
    if (!bound) return bound;
    const auto paused = world.pause();
    if (!paused) return paused;
    fixed_step_.set_paused(true);
    return forge::core::Result<void>::success();
}

/// Resumes World execution and fixed-step accumulation.
forge::core::Result<void> WorldFrameRunner::resume(World& world) {
    if (executing_) {
        return forge::core::Result<void>::failure(
            frame_error(forge::core::ErrorCode::InvalidState,
                        "A World cannot be resumed through the frame runner during phase execution."));
    }
    if (world.state() != WorldState::Paused) {
        return forge::core::Result<void>::failure(
            frame_error(forge::core::ErrorCode::InvalidState,
                        "Runner resume requires a Paused World."));
    }
    const auto bound = bind_world(world);
    if (!bound) return bound;
    const auto resumed = world.resume();
    if (!resumed) return resumed;
    fixed_step_.set_paused(false);
    return forge::core::Result<void>::success();
}

/// Runs exactly one fixed simulation step while leaving the World paused afterward.
forge::core::Result<FrameExecutionReport> WorldFrameRunner::step_once(World& world) {
    if (executing_ || world.state() != WorldState::Paused) {
        return forge::core::Result<FrameExecutionReport>::failure(
            frame_error(forge::core::ErrorCode::InvalidState,
                        "step_once requires a Paused World and an idle frame runner."));
    }
    if (frame_index_ == std::numeric_limits<std::uint64_t>::max()) {
        return forge::core::Result<FrameExecutionReport>::failure(
            frame_error(forge::core::ErrorCode::ResourceExhausted,
                        "The frame index reached its maximum value."));
    }
    const auto bound = bind_world(world);
    if (!bound) {
        return forge::core::Result<FrameExecutionReport>::failure(bound.error());
    }

    fixed_step_.set_paused(true);
    const auto advance = fixed_step_.single_step();
    if (!advance) {
        return forge::core::Result<FrameExecutionReport>::failure(advance.error());
    }
    const auto resumed = world.resume();
    if (!resumed) {
        return forge::core::Result<FrameExecutionReport>::failure(resumed.error());
    }

    executing_ = true;
    struct ExecutionGuard {
        bool& executing;
        /// Clears the re-entrancy guard after the paused single-step.
        ~ExecutionGuard() { executing = false; }
    } guard{executing_};

    FrameExecutionReport report;
    ++frame_index_;
    report.frame_index = frame_index_;
    report.total_fixed_steps = fixed_step_.total_steps();
    report.fixed_steps_executed = 1;
    report.interpolation_alpha = advance.value().interpolation_alpha;

    auto phase = execute_phase(world, SystemPhase::FixedUpdate,
                               fixed_step_.fixed_delta_seconds(),
                               report.total_fixed_steps, report);
    if (phase && physics_step_) phase = physics_step_(world, fixed_step_.fixed_delta_seconds());
    if (phase) {
        phase = execute_phase(world, SystemPhase::PhysicsSync,
                              fixed_step_.fixed_delta_seconds(),
                              report.total_fixed_steps, report);
    }

    if (world.state() == WorldState::Running) {
        const auto paused = world.pause();
        if (!paused && phase) phase = paused;
    }
    if (!phase) {
        return forge::core::Result<FrameExecutionReport>::failure(phase.error());
    }
    if (world.state() != WorldState::Paused) {
        return forge::core::Result<FrameExecutionReport>::failure(
            frame_error(forge::core::ErrorCode::InvalidState,
                        "The World did not return to Paused after its single-step."));
    }

    return forge::core::Result<FrameExecutionReport>::success(std::move(report));
}

/// Changes the simulation time scale without changing the configured fixed interval.
forge::core::Result<void> WorldFrameRunner::set_time_scale(const double time_scale) {
    if (executing_) {
        return forge::core::Result<void>::failure(
            frame_error(forge::core::ErrorCode::InvalidState,
                        "The time scale cannot change while a frame is executing."));
    }
    return fixed_step_.set_time_scale(time_scale);
}

/// Resets accumulated timing and frame counters while preserving pause/time-scale settings.
void WorldFrameRunner::reset() {
    if (executing_) return;
    fixed_step_.reset();
    frame_index_ = 0;
}

/// Returns the number of variable frames and paused single-steps executed by this runner.
std::uint64_t WorldFrameRunner::frame_index() const noexcept {
    return frame_index_;
}

} // namespace forge::ecs
