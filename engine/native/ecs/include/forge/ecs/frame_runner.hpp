#pragma once

#include <forge/core/time.hpp>
#include <forge/ecs/system.hpp>

#include <cstdint>
#include <functional>
#include <optional>

namespace forge::ecs {

/// Summarizes one completed World frame or paused single-step.
struct FrameExecutionReport {
    std::uint64_t frame_index{0};
    std::uint64_t total_fixed_steps{0};
    std::uint32_t fixed_steps_executed{0};
    double interpolation_alpha{0.0};
    double dropped_time_seconds{0.0};
    bool had_system_failure{false};
    std::optional<forge::core::Error> first_system_failure;
    bool had_system_cancellation{false};
    std::optional<forge::core::Error> first_system_cancellation;
};

/// Executes a deterministic sequence of ECS phases using the bounded Core fixed-step clock.
class WorldFrameRunner final {
public:
    WorldFrameRunner(const WorldFrameRunner&) = delete;
    WorldFrameRunner& operator=(const WorldFrameRunner&) = delete;
    WorldFrameRunner(WorldFrameRunner&&) noexcept = default;
    WorldFrameRunner& operator=(WorldFrameRunner&&) = delete;

    /// Creates a frame runner after validating its fixed-step configuration.
    [[nodiscard]] static forge::core::Result<WorldFrameRunner> create(
        SystemScheduler& scheduler,
        const forge::core::FixedStepConfig& config = {});

    /// Optional backend stage, after FixedUpdate and before PhysicsSync.
    using PhysicsStep = std::function<forge::core::Result<void>(World&, double)>;
    /// Installs the stage at a safe point before simulation begins.
    [[nodiscard]] forge::core::Result<void> set_physics_step(PhysicsStep step);

    /// Runs one variable frame and zero or more bounded FixedUpdate/PhysicsSync pairs.
    [[nodiscard]] forge::core::Result<FrameExecutionReport> run_frame(
        World& world, double frame_delta_seconds);

    /// Pauses both World execution and fixed-step accumulation.
    [[nodiscard]] forge::core::Result<void> pause(World& world);

    /// Resumes World execution and fixed-step accumulation.
    [[nodiscard]] forge::core::Result<void> resume(World& world);

    /// Runs exactly one fixed simulation step while leaving the World paused afterward.
    [[nodiscard]] forge::core::Result<FrameExecutionReport> step_once(World& world);

    /// Changes the simulation time scale without changing the configured fixed interval.
    [[nodiscard]] forge::core::Result<void> set_time_scale(double time_scale);

    /// Resets accumulated timing and frame counters while preserving pause/time-scale settings.
    void reset();

    /// Returns the number of variable frames and paused single-steps executed by this runner.
    [[nodiscard]] std::uint64_t frame_index() const noexcept;

private:
    /// Binds the runner to one World and rejects attempts to reuse its clock across Worlds.
    [[nodiscard]] forge::core::Result<void> bind_world(World& world);

    /// Executes one phase and records quarantined callback failures without aborting the frame.
    [[nodiscard]] forge::core::Result<void> execute_phase(
        World& world, SystemPhase phase, double delta_seconds,
        std::uint64_t fixed_step_index, FrameExecutionReport& report);

    /// Constructs a runner from an already validated fixed-step scheduler.
    WorldFrameRunner(SystemScheduler& scheduler,
                     forge::core::FixedStepScheduler fixed_step) noexcept;

    SystemScheduler* scheduler_{nullptr};
    forge::core::FixedStepScheduler fixed_step_;
    std::optional<WorldId> world_id_;
    std::uint64_t frame_index_{0};
    bool executing_{false};
    PhysicsStep physics_step_;
};

} // namespace forge::ecs
