#pragma once

#include <forge/core/result.hpp>

#include <array>
#include <cstdint>
#include <string>
#include <string_view>

namespace forge::core {

/// Represents a canonical 128-bit UUID independently of platform-native GUID layouts.
class Uuid {
public:
    /// Parses a canonical 36-character UUID string, accepting upper- or lowercase hex digits.
    [[nodiscard]] static Result<Uuid> parse(std::string_view text);

    /// Creates a UUID from its canonical sixteen-byte network-order representation.
    [[nodiscard]] static Uuid from_bytes(std::array<std::uint8_t, 16> bytes) noexcept;

    /// Generates a time-ordered RFC 9562 UUIDv7 for identity and correlation use.
    /// @note UUIDs are identifiers, not authentication tokens or secrets.
    [[nodiscard]] static Uuid generate_v7() noexcept;

    /// Returns the all-zero UUID value.
    [[nodiscard]] static Uuid nil() noexcept;

    /// Formats the UUID as lowercase hexadecimal with canonical hyphen positions.
    [[nodiscard]] std::string to_string() const;

    /// Reports whether all sixteen UUID bytes are zero.
    [[nodiscard]] bool is_nil() const noexcept;

    /// Exposes the immutable byte representation for serialization and ABI adapters.
    [[nodiscard]] const std::array<std::uint8_t, 16>& bytes() const noexcept;

    /// Compares UUID values by their canonical sixteen-byte representation.
    [[nodiscard]] bool operator==(const Uuid& other) const noexcept = default;

private:
    /// Constructs a UUID from its validated byte representation.
    explicit Uuid(std::array<std::uint8_t, 16> bytes) noexcept;

    std::array<std::uint8_t, 16> bytes_{};
};

} // namespace forge::core
