#include "forge/input/digital_input.hpp"
#include <limits>

namespace forge::input {
namespace {
/// @brief Adds a diagnostic counter without wrapping, including very long-running sessions.
void saturating_add(std::uint64_t& value, std::uint64_t amount = 1) noexcept {
    const auto limit = std::numeric_limits<std::uint64_t>::max();
    value += amount > limit - value ? limit - value : amount;
}
} // namespace

bool DigitalInput::valid_control(DigitalControl control) noexcept {
    switch (control.device) {
        case DigitalDevice::keyboard: return control.code > 0 && control.code < 256;
        case DigitalDevice::mouse: return control.code > 0 && control.code <= 8;
    }
    return false;
}

bool DigitalInput::configure(std::span<const DigitalBinding> bindings) noexcept {
    if (focused_ || queued_ != 0 || overflowed_ || bindings.size() > max_bindings) return false;
    std::array<ActionSlot, max_actions> proposed_actions{};
    std::array<BindingSlot, max_bindings> proposed_bindings{};
    std::size_t action_count = 0;
    std::size_t binding_count = 0;
    for (const auto& binding : bindings) {
        if (binding.action == 0 || !valid_control(binding.control)) return false;
        for (std::size_t i = 0; i < binding_count; ++i) {
            if (proposed_bindings[i].control == binding.control) return false;
        }
        std::size_t action_index = 0;
        while (action_index < action_count && proposed_actions[action_index].id != binding.action)
            ++action_index;
        if (action_index == action_count) {
            if (action_count == max_actions) return false;
            proposed_actions[action_count++].id = binding.action;
        }
        proposed_bindings[binding_count++] = {binding.control, action_index};
    }

    actions_ = proposed_actions;
    bindings_ = proposed_bindings;
    action_count_ = action_count;
    binding_count_ = binding_count;
    keys_.fill(false);
    buttons_.fill(false);
    return true;
}

bool DigitalInput::enqueue_button(DigitalControl control, bool down) noexcept {
    if (!valid_control(control)) {
        saturating_add(dropped_);
        return false;
    }
    return enqueue({false, control, down, 0});
}

bool DigitalInput::enqueue_focus(bool focused) noexcept {
    return enqueue({true, {}, focused, 0});
}

bool DigitalInput::enqueue(Event event) noexcept {
    if (overflowed_ || queued_ == max_events) {
        overflowed_ = true;
        saturating_add(dropped_);
        return false;
    }
    saturating_add(sequence_);
    event.sequence = sequence_;
    events_[queued_++] = event;
    return true;
}

bool DigitalInput::control_held(DigitalControl control) const noexcept {
    return control.device == DigitalDevice::keyboard ? keys_[control.code] : buttons_[control.code];
}

void DigitalInput::evaluate() noexcept {
    std::array<bool, max_actions> held{};
    for (std::size_t i = 0; i < binding_count_; ++i) {
        const auto& binding = bindings_[i];
        held[binding.action_index] |= control_held(binding.control);
    }
    for (std::size_t i = 0; i < action_count_; ++i) {
        auto& state = actions_[i].state;
        state.pressed |= !state.held && held[i];
        state.released |= state.held && !held[i];
        state.held = held[i];
    }
}

void DigitalInput::release_all() noexcept {
    keys_.fill(false);
    buttons_.fill(false);
    evaluate();
}

void DigitalInput::advance_frame() noexcept {
    for (std::size_t i = 0; i < action_count_; ++i) {
        actions_[i].state.pressed = false;
        actions_[i].state.released = false;
    }
    if (overflowed_) {
        // A dropped release cannot leave a gameplay action held indefinitely.
        saturating_add(dropped_, static_cast<std::uint64_t>(queued_));
        saturating_add(overflows_);
        focused_ = false;
        release_all();
        events_.fill({});
        queued_ = 0;
        overflowed_ = false;
        return;
    }
    for (std::size_t i = 0; i < queued_; ++i) {
        const auto event = events_[i];
        events_[i] = {};
        processed_sequence_ = event.sequence;
        if (event.is_focus) {
            focused_ = event.down;
            if (!focused_) release_all();
        } else if (focused_) {
            auto& physical = event.control.device == DigitalDevice::keyboard
                ? keys_[event.control.code] : buttons_[event.control.code];
            if (physical != event.down) {
                physical = event.down;
                evaluate();
            }
        }
    }
    queued_ = 0;
}

std::optional<DigitalActionState> DigitalInput::action(ActionId id) const noexcept {
    for (std::size_t i = 0; i < action_count_; ++i) {
        if (actions_[i].id == id) return actions_[i].state;
    }
    return std::nullopt;
}

InputDiagnostics DigitalInput::diagnostics() const noexcept {
    return {queued_, dropped_, overflows_, processed_sequence_};
}
} // namespace forge::input
