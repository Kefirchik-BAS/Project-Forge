#pragma once

#include <cstdint>
#include <mutex>

#include <forge/core/result.hpp>

namespace forge::core {

/// Defines bounded fixed-step simulation timing and initial time-scale policy.
struct FixedStepConfig {
    double fixed_delta_seconds{1.0 / 60.0};
    double max_frame_delta_seconds{0.25};
    std::uint32_t max_substeps{5};
    double time_scale{1.0};
};

/// Describes the simulation work and interpolation state produced by one frame.
struct FixedStepAdvance {
    std::uint32_t steps_to_run{0};
    double interpolation_alpha{0.0};
    double dropped_time_seconds{0.0};
    double scaled_frame_delta_seconds{0.0};
};

/// Accumulates monotonic frame deltas into bounded fixed simulation steps.
class FixedStepScheduler final {
public:
    /// Creates a scheduler after validating finite timing bounds and a positive substep limit.
    [[nodiscard]] static Result<FixedStepScheduler> create(const FixedStepConfig& config = {});

    /// Prevents copying scheduler state across simulation owners.
    FixedStepScheduler(const FixedStepScheduler&) = delete;

    /// Prevents copy assignment of scheduler state across simulation owners.
    FixedStepScheduler& operator=(const FixedStepScheduler&) = delete;

    /// Allows moving a scheduler before it is published to concurrent callers.
    FixedStepScheduler(FixedStepScheduler&& other) noexcept;

    /// Prevents move assignment while another owner may observe the scheduler.
    FixedStepScheduler& operator=(FixedStepScheduler&& other) = delete;

    /// Advances the accumulator, clamps hitches and limits simulation work per frame.
    [[nodiscard]] Result<FixedStepAdvance> advance(double frame_delta_seconds);

    /// Produces exactly one simulation step while paused without consuming accumulated time.
    [[nodiscard]] Result<FixedStepAdvance> single_step();

    /// Sets or clears pause; elapsed time is ignored while paused.
    void set_paused(bool paused);

    /// Changes the simulation time scale; zero freezes accumulation.
    [[nodiscard]] Result<void> set_time_scale(double time_scale);

    /// Clears accumulated time and lifetime counters while preserving pause and time-scale settings.
    void reset();

    /// Returns whether simulation advancement is paused.
    [[nodiscard]] bool is_paused() const;

    /// Returns the configured fixed simulation interval.
    [[nodiscard]] double fixed_delta_seconds() const noexcept;

    /// Returns the current fractional accumulator in seconds.
    [[nodiscard]] double accumulator_seconds() const;

    /// Returns the current interpolation alpha in the half-open interval [0, 1).
    [[nodiscard]] double interpolation_alpha() const;

    /// Returns the total number of simulation steps emitted since the last reset.
    [[nodiscard]] std::uint64_t total_steps() const;

    /// Returns the total simulation time discarded by hitch and catch-up limits.
    [[nodiscard]] double total_dropped_time_seconds() const;

private:
    /// Constructs a scheduler from an already validated configuration.
    explicit FixedStepScheduler(FixedStepConfig config) noexcept;

    /// Calculates interpolation alpha from a bounded accumulator.
    [[nodiscard]] double interpolation_alpha_locked() const noexcept;

    FixedStepConfig config_{};
    mutable std::mutex mutex_;
    double accumulator_seconds_{0.0};
    double total_dropped_time_seconds_{0.0};
    std::uint64_t total_steps_{0};
    bool paused_{false};
};

} // namespace forge::core
