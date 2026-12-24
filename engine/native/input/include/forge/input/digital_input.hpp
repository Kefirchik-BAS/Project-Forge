#pragma once
#include <array>
#include <cstddef>
#include <cstdint>
#include <optional>
#include <span>

namespace forge::input {
using ActionId = std::uint32_t;

/// @brief Device families; host adapters translate OS input to normalized codes.
enum class DigitalDevice : std::uint8_t { keyboard, mouse };

/// @brief Keyboard codes are USB HID usages 1..255; mouse buttons are 1..8.
struct DigitalControl {
    DigitalDevice device{};
    std::uint16_t code{};
    /// @brief Compares normalized device/control identities.
    friend constexpr bool operator==(const DigitalControl&, const DigitalControl&) noexcept = default;
};

/// @brief Binding in one context; multiple distinct controls can drive one nonzero action.
struct DigitalBinding { ActionId action{}; DigitalControl control{}; };
struct DigitalActionState { bool held{}; bool pressed{}; bool released{}; };
struct InputDiagnostics {
    std::size_t queue_depth{};
    std::uint64_t dropped_events{};
    std::uint64_t overflow_frames{};
    std::uint64_t last_processed_sequence{};
};

/// @brief Bounded, single-owner-thread state for one authorized gameplay context.
/// @details Producers enqueue normalized events on that thread; advance_frame publishes a stable
/// snapshot until the next call. No OS hooks, device polling, allocation or input history storage.
class DigitalInput final {
public:
    static constexpr std::size_t max_actions = 64;
    static constexpr std::size_t max_bindings = 256;
    static constexpr std::size_t max_events = 256;

    /// @brief Atomically installs bindings while unfocused and with an empty queue.
    /// @return False on conflict, invalid controls, capacity overflow or pending input;
    /// leaves previous bindings unchanged. One physical control has at most one action.
    bool configure(std::span<const DigitalBinding> bindings) noexcept;

    /// @brief Enqueues a validated button event; false means rejected or queue overflow.
    bool enqueue_button(DigitalControl control, bool down) noexcept;
    /// @brief Enqueues an explicit host focus transition in the same FIFO as button events.
    bool enqueue_focus(bool focused) noexcept;
    /// @brief Clears edge flags and consumes pending events in FIFO order.
    /// @details Overflow discards the batch, releases all actions and loses focus. The host must
    /// enqueue a fresh focus gain. A tap within one frame sets both pressed and released.
    void advance_frame() noexcept;
    /// @brief Returns a copy of the last published action state, or nullopt for unknown IDs.
    [[nodiscard]] std::optional<DigitalActionState> action(ActionId id) const noexcept;
    /// @brief Reports the last published focus state (no implicit global input).
    [[nodiscard]] bool focused() const noexcept { return focused_; }
    /// @brief Returns queue depth and cumulative, saturating counters, not raw input history.
    [[nodiscard]] InputDiagnostics diagnostics() const noexcept;

private:
    struct ActionSlot { ActionId id{}; DigitalActionState state{}; };
    struct BindingSlot { DigitalControl control{}; std::size_t action_index{}; };
    struct Event {
        bool is_focus{};
        DigitalControl control{};
        bool down{};
        std::uint64_t sequence{};
    };
    std::array<ActionSlot, max_actions> actions_{};
    std::array<BindingSlot, max_bindings> bindings_{};
    std::array<Event, max_events> events_{};
    std::array<bool, 256> keys_{};
    std::array<bool, 9> buttons_{};
    std::size_t action_count_{};
    std::size_t binding_count_{};
    std::size_t queued_{};
    bool focused_{};
    bool overflowed_{};
    std::uint64_t dropped_{};
    std::uint64_t overflows_{};
    std::uint64_t sequence_{};
    std::uint64_t processed_sequence_{};

    /// @brief Validates the normalized device family and its bounded code range.
    static bool valid_control(DigitalControl control) noexcept;
    /// @brief Appends a valid event with an ordered process-local sequence.
    bool enqueue(Event event) noexcept;
    /// @brief Returns physical control state for a previously validated control.
    bool control_held(DigitalControl control) const noexcept;
    /// @brief Derives OR-combined actions from physical state and accumulates transitions.
    void evaluate() noexcept;
    /// @brief Resets every physical button and emits release edges for held actions.
    void release_all() noexcept;
};
} // namespace forge::input
