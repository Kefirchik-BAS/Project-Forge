#include "forge/input/digital_input.hpp"
#include <array>
#include <iostream>

using namespace forge::input;
namespace {
/// @brief Checks an action snapshot without relying on Debug-only assertions.
bool state_is(const DigitalInput& input, ActionId action, bool held, bool pressed, bool released) {
    const auto state = input.action(action);
    return state && state->held == held && state->pressed == pressed && state->released == released;
}

/// @brief Exercises multiple bindings, frame edges, focus loss and deterministic queue overflow.
bool run_tests() {
    constexpr DigitalControl key_a{DigitalDevice::keyboard, 4};
    constexpr DigitalControl key_b{DigitalDevice::keyboard, 5};
    constexpr DigitalControl mouse{DigitalDevice::mouse, 1};
    constexpr DigitalControl invalid{DigitalDevice::mouse, 99};
    const std::array bindings{DigitalBinding{1, key_a}, DigitalBinding{1, key_b}, DigitalBinding{2, mouse}};
    DigitalInput input;
    if (!input.configure(bindings) || input.action(99) || input.focused()) return false;
    std::array<DigitalBinding, DigitalInput::max_actions + 1> too_many{};
    for (std::size_t i = 0; i < too_many.size(); ++i) {
        too_many[i] = {static_cast<ActionId>(i + 1),
                       {DigitalDevice::keyboard, static_cast<std::uint16_t>(i + 1)}};
    }
    const std::array invalid_action{DigitalBinding{0, key_a}};
    if (input.configure(too_many) || input.configure(invalid_action)) return false;
    const std::array conflicting{DigitalBinding{1, key_a}, DigitalBinding{2, key_a}};
    if (input.configure(conflicting) || !state_is(input, 2, false, false, false)) return false;
    if (input.enqueue_button(invalid, true) || !input.enqueue_button(key_a, true)) return false;
    input.advance_frame();
    if (!state_is(input, 1, false, false, false)) return false;

    if (!input.enqueue_focus(true) || !input.enqueue_button(key_a, true) ||
        !input.enqueue_button(key_a, true) || !input.enqueue_button(key_b, true)) return false;
    if (input.configure(bindings) || !state_is(input, 1, false, false, false)) return false;
    input.advance_frame();
    if (!input.focused() || !state_is(input, 1, true, true, false)) return false;
    input.advance_frame();
    if (!state_is(input, 1, true, false, false)) return false;
    if (!input.enqueue_button(key_a, false) || !input.enqueue_button(mouse, true) ||
        !input.enqueue_button(mouse, false)) return false;
    input.advance_frame();
    if (!state_is(input, 1, true, false, false) || !state_is(input, 2, false, true, true)) return false;
    if (!input.enqueue_focus(false) || !input.enqueue_button(key_b, true)) return false;
    input.advance_frame();
    if (input.focused() || !state_is(input, 1, false, false, true)) return false;
    input.advance_frame();
    if (!state_is(input, 1, false, false, false) || !input.configure(bindings)) return false;

    if (!input.enqueue_focus(true) || !input.enqueue_button(key_a, true)) return false;
    input.advance_frame();
    if (!state_is(input, 1, true, true, false)) return false;
    for (std::size_t i = 0; i < DigitalInput::max_events; ++i) {
        if (!input.enqueue_button(key_a, true)) return false;
    }
    if (input.enqueue_button(key_a, false) || input.enqueue_focus(true)) return false;
    input.advance_frame();
    if (input.focused() || !state_is(input, 1, false, false, true)) return false;
    const auto diagnostics = input.diagnostics();
    if (diagnostics.queue_depth != 0 || diagnostics.overflow_frames != 1 ||
        diagnostics.dropped_events != DigitalInput::max_events + 3 ||
        diagnostics.last_processed_sequence == 0) return false;
    if (!input.enqueue_focus(true) || !input.enqueue_button(key_b, true)) return false;
    input.advance_frame();
    if (!state_is(input, 1, true, true, false)) return false;
    DigitalInput other;
    return other.configure(bindings) && state_is(other, 1, false, false, false);
}
} // namespace

/// @brief Runs the contract test and returns a CTest-compatible result.
int main() {
    if (!run_tests()) {
        std::cerr << "Digital input contract failed\n";
        return 1;
    }
    std::cout << "Digital input contract passed\n";
    return 0;
}
