#include <forge/core/time.hpp>

#include <algorithm>
#include <cmath>
#include <limits>
#include <utility>

namespace forge::core {

FixedStepScheduler::FixedStepScheduler(FixedStepConfig config) noexcept
    : config_(config) {}

Result<FixedStepScheduler> FixedStepScheduler::create(const FixedStepConfig& config) {
    if (!std::isfinite(config.fixed_delta_seconds) ||
        config.fixed_delta_seconds <= 0.0 ||
        !std::isfinite(config.max_frame_delta_seconds) ||
        config.max_frame_delta_seconds <= 0.0 ||
        config.max_substeps == 0 ||
        !std::isfinite(config.time_scale) ||
        config.time_scale < 0.0) {
        return Result<FixedStepScheduler>::failure(
            Error{ErrorCode::InvalidArgument, "core.time",
                  "Fixed-step timing values must be finite, intervals and substep count must be positive, and time scale cannot be negative."});
    }

    return Result<FixedStepScheduler>::success(FixedStepScheduler(config));
}

FixedStepScheduler::FixedStepScheduler(FixedStepScheduler&& other) noexcept {
    std::lock_guard<std::mutex> lock(other.mutex_);
    config_ = other.config_;
    accumulator_seconds_ = other.accumulator_seconds_;
    total_dropped_time_seconds_ = other.total_dropped_time_seconds_;
    total_steps_ = other.total_steps_;
    paused_ = other.paused_;

    other.accumulator_seconds_ = 0.0;
    other.total_dropped_time_seconds_ = 0.0;
    other.total_steps_ = 0;
    other.paused_ = true;
}

Result<FixedStepAdvance> FixedStepScheduler::advance(double frame_delta_seconds) {
    if (!std::isfinite(frame_delta_seconds) || frame_delta_seconds < 0.0) {
        return Result<FixedStepAdvance>::failure(
            Error{ErrorCode::InvalidArgument, "core.time",
                  "Frame delta must be a finite, non-negative monotonic duration."});
    }

    std::lock_guard<std::mutex> lock(mutex_);
    if (paused_ || config_.time_scale == 0.0) {
        return Result<FixedStepAdvance>::success(
            FixedStepAdvance{0, interpolation_alpha_locked(), 0.0, 0.0});
    }

    const double scaled_delta = frame_delta_seconds * config_.time_scale;
    if (!std::isfinite(scaled_delta)) {
        return Result<FixedStepAdvance>::failure(
            Error{ErrorCode::InvalidArgument, "core.time",
                  "Scaled frame delta overflowed the finite simulation-time range."});
    }

    const double accepted_delta = std::min(scaled_delta, config_.max_frame_delta_seconds);
    double dropped_delta = scaled_delta - accepted_delta;
    double next_accumulator = accumulator_seconds_ + accepted_delta;
    if (!std::isfinite(next_accumulator)) {
        return Result<FixedStepAdvance>::failure(
            Error{ErrorCode::ResourceExhausted, "core.time",
                  "Fixed-step accumulator exceeded the finite simulation-time range."});
    }

    std::uint32_t steps = 0;
    while (next_accumulator >= config_.fixed_delta_seconds &&
           steps < config_.max_substeps) {
        next_accumulator -= config_.fixed_delta_seconds;
        ++steps;
    }

    if (next_accumulator >= config_.fixed_delta_seconds) {
        const double remainder = std::fmod(next_accumulator, config_.fixed_delta_seconds);
        dropped_delta += next_accumulator - remainder;
        next_accumulator = remainder;
    }

    if (steps > std::numeric_limits<std::uint64_t>::max() - total_steps_) {
        return Result<FixedStepAdvance>::failure(
            Error{ErrorCode::ResourceExhausted, "core.time",
                  "Fixed-step lifetime counter reached its maximum value."});
    }

    accumulator_seconds_ = next_accumulator;
    total_steps_ += steps;
    if (dropped_delta > std::numeric_limits<double>::max() - total_dropped_time_seconds_) {
        total_dropped_time_seconds_ = std::numeric_limits<double>::max();
    } else {
        total_dropped_time_seconds_ += dropped_delta;
    }

    return Result<FixedStepAdvance>::success(
        FixedStepAdvance{
            steps,
            interpolation_alpha_locked(),
            dropped_delta,
            scaled_delta
        });
}

Result<FixedStepAdvance> FixedStepScheduler::single_step() {
    std::lock_guard<std::mutex> lock(mutex_);
    if (!paused_) {
        return Result<FixedStepAdvance>::failure(
            Error{ErrorCode::InvalidState, "core.time",
                  "Single-step is only available while simulation is paused."});
    }
    if (total_steps_ == std::numeric_limits<std::uint64_t>::max()) {
        return Result<FixedStepAdvance>::failure(
            Error{ErrorCode::ResourceExhausted, "core.time",
                  "Fixed-step lifetime counter reached its maximum value."});
    }

    ++total_steps_;
    return Result<FixedStepAdvance>::success(
        FixedStepAdvance{1, interpolation_alpha_locked(), 0.0, 0.0});
}

void FixedStepScheduler::set_paused(bool paused) {
    std::lock_guard<std::mutex> lock(mutex_);
    paused_ = paused;
}

Result<void> FixedStepScheduler::set_time_scale(double time_scale) {
    if (!std::isfinite(time_scale) || time_scale < 0.0) {
        return Result<void>::failure(
            Error{ErrorCode::InvalidArgument, "core.time",
                  "Simulation time scale must be finite and non-negative."});
    }

    std::lock_guard<std::mutex> lock(mutex_);
    config_.time_scale = time_scale;
    return Result<void>::success();
}

void FixedStepScheduler::reset() {
    std::lock_guard<std::mutex> lock(mutex_);
    accumulator_seconds_ = 0.0;
    total_dropped_time_seconds_ = 0.0;
    total_steps_ = 0;
}

bool FixedStepScheduler::is_paused() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return paused_;
}

double FixedStepScheduler::fixed_delta_seconds() const noexcept {
    return config_.fixed_delta_seconds;
}

double FixedStepScheduler::accumulator_seconds() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return accumulator_seconds_;
}

double FixedStepScheduler::interpolation_alpha() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return interpolation_alpha_locked();
}

std::uint64_t FixedStepScheduler::total_steps() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return total_steps_;
}

double FixedStepScheduler::total_dropped_time_seconds() const {
    std::lock_guard<std::mutex> lock(mutex_);
    return total_dropped_time_seconds_;
}

double FixedStepScheduler::interpolation_alpha_locked() const noexcept {
    const double alpha = accumulator_seconds_ / config_.fixed_delta_seconds;
    return std::clamp(alpha, 0.0, std::nextafter(1.0, 0.0));
}

} // namespace forge::core
