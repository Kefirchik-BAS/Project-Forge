#pragma once

#include <forge/core/error.hpp>

#include <stdexcept>
#include <type_traits>
#include <utility>
#include <variant>

namespace forge::core {

/// Represents either a successful value or a typed Core error without exception-based control flow.
template <typename TValue>
class [[nodiscard]] Result {
    static_assert(!std::is_same_v<std::remove_cv_t<TValue>, Error>,
                  "Result<T> cannot use Error as its value type.");

public:
    /// Constructs a successful result by taking ownership of the supplied value.
    [[nodiscard]] static Result success(TValue value) {
        return Result(std::variant<TValue, Error>(std::in_place_index<0>, std::move(value)));
    }

    /// Constructs a failed result by taking ownership of the supplied error.
    [[nodiscard]] static Result failure(Error error) {
        return Result(std::variant<TValue, Error>(std::in_place_index<1>, std::move(error)));
    }

    /// Reports whether the result contains a value.
    [[nodiscard]] bool has_value() const noexcept {
        return storage_.index() == 0;
    }

    /// Supports concise checked branching while preserving the explicit result type.
    [[nodiscard]] explicit operator bool() const noexcept {
        return has_value();
    }

    /// Returns the stored value or throws logic_error when the caller ignores the failure state.
    [[nodiscard]] TValue& value() & {
        if (!has_value()) {
            throw std::logic_error("Result::value called for a failed result.");
        }
        return std::get<0>(storage_);
    }

    /// Returns the stored value as a const reference or throws when the result failed.
    [[nodiscard]] const TValue& value() const& {
        if (!has_value()) {
            throw std::logic_error("Result::value called for a failed result.");
        }
        return std::get<0>(storage_);
    }

    /// Transfers the stored value out of the result or throws when the result failed.
    [[nodiscard]] TValue&& value() && {
        if (!has_value()) {
            throw std::logic_error("Result::value called for a failed result.");
        }
        return std::get<0>(std::move(storage_));
    }

    /// Returns the stored error or throws when the result succeeded.
    [[nodiscard]] const Error& error() const& {
        if (has_value()) {
            throw std::logic_error("Result::error called for a successful result.");
        }
        return std::get<1>(storage_);
    }

private:
    /// Stores the selected result alternative without exposing construction details to callers.
    explicit Result(std::variant<TValue, Error> storage)
        : storage_(std::move(storage)) {}

    std::variant<TValue, Error> storage_;
};

/// Specializes Result for operations that succeed without returning a value.
template <>
class [[nodiscard]] Result<void> {
public:
    /// Constructs a successful void result.
    [[nodiscard]] static Result success() {
        return Result(true, Error{});
    }

    /// Constructs a failed void result by taking ownership of the supplied error.
    [[nodiscard]] static Result failure(Error error) {
        return Result(false, std::move(error));
    }

    /// Reports whether the operation completed successfully.
    [[nodiscard]] bool has_value() const noexcept {
        return succeeded_;
    }

    /// Supports concise checked branching for void operations.
    [[nodiscard]] explicit operator bool() const noexcept {
        return has_value();
    }

    /// Returns the stored error or throws when the operation succeeded.
    [[nodiscard]] const Error& error() const& {
        if (succeeded_) {
            throw std::logic_error("Result<void>::error called for a successful result.");
        }
        return error_;
    }

private:
    /// Stores the success state and associated error payload.
    Result(bool succeeded, Error error)
        : succeeded_(succeeded), error_(std::move(error)) {}

    bool succeeded_;
    Error error_;
};

} // namespace forge::core
