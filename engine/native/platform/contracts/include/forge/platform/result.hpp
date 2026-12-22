#pragma once

#include <array>
#include <cstdint>
#include <optional>
#include <string>
#include <utility>
#include <variant>

namespace forge::platform {

/// Stable cross-platform failure categories exposed by Platform.Contracts.
enum class PlatformErrorCode {
    InvalidPath,
    AccessDenied,
    NotFound,
    AlreadyExists,
    SharingViolation,
    DeviceUnavailable,
    OperationCancelled,
    Timeout,
    IoError,
    UnsupportedCapability,
    ResourceExhausted,
    InvalidState
};

/// Carries a stable platform error without leaking OS-specific types into public contracts.
struct PlatformError {
    PlatformErrorCode code{PlatformErrorCode::IoError};
    std::uint32_t native_code{0};
    std::array<std::uint8_t, 16> diagnostic_id{};
    std::string message;
    bool state_may_have_changed{false};
};

/// Holds either a successful value or a platform-neutral error.
template <typename TValue>
class PlatformResult {
public:
    /// Creates a successful result by moving the supplied value into the result.
    [[nodiscard]] static PlatformResult success(TValue value) {
        return PlatformResult(std::in_place_index<0>, std::move(value));
    }

    /// Creates a failed result by moving the supplied platform error into the result.
    [[nodiscard]] static PlatformResult failure(PlatformError error) {
        return PlatformResult(std::in_place_index<1>, std::move(error));
    }

    /// Reports whether the result contains a value.
    [[nodiscard]] bool has_value() const noexcept {
        return std::holds_alternative<TValue>(value_);
    }

    /// Supports contextual success checks.
    [[nodiscard]] explicit operator bool() const noexcept {
        return has_value();
    }

    /// Returns the successful value by const reference.
    [[nodiscard]] const TValue& value() const& {
        return std::get<TValue>(value_);
    }

    /// Returns the successful value by mutable reference.
    [[nodiscard]] TValue& value() & {
        return std::get<TValue>(value_);
    }

    /// Moves the successful value out of the result.
    [[nodiscard]] TValue&& value() && {
        return std::get<TValue>(std::move(value_));
    }

    /// Returns the failure details by const reference.
    [[nodiscard]] const PlatformError& error() const& {
        return std::get<PlatformError>(value_);
    }

private:
    /// Constructs the result variant with its selected alternative.
    template <typename... TArgs>
    explicit PlatformResult(std::in_place_index_t<0> index, TArgs&&... args)
        : value_(index, std::forward<TArgs>(args)...) {}

    /// Constructs the result variant with its selected alternative.
    explicit PlatformResult(std::in_place_index_t<1> index, PlatformError error)
        : value_(index, std::move(error)) {}

    std::variant<TValue, PlatformError> value_;
};

/// Specializes PlatformResult for operations that succeed without returning a value.
template <>
class PlatformResult<void> {
public:
    /// Creates a successful void result.
    [[nodiscard]] static PlatformResult success() {
        return PlatformResult(std::nullopt);
    }

    /// Creates a failed void result.
    [[nodiscard]] static PlatformResult failure(PlatformError error) {
        return PlatformResult(std::move(error));
    }

    /// Reports whether the operation succeeded.
    [[nodiscard]] bool has_value() const noexcept {
        return !error_.has_value();
    }

    /// Supports contextual success checks.
    [[nodiscard]] explicit operator bool() const noexcept {
        return has_value();
    }

    /// Returns the failure details by const reference.
    [[nodiscard]] const PlatformError& error() const& {
        return error_.value();
    }

private:
    /// Constructs a successful result when no error is present.
    explicit PlatformResult(std::nullopt_t) : error_(std::nullopt) {}

    /// Constructs a failed result with the supplied error.
    explicit PlatformResult(PlatformError error) : error_(std::move(error)) {}

    std::optional<PlatformError> error_;
};

} // namespace forge::platform
