#include <forge/core/uuid.hpp>

#include <array>
#include <atomic>
#include <chrono>
#include <cstddef>
#include <cstdint>
#include <random>

namespace forge::core {
namespace {

/// Converts one hexadecimal character into its numeric nibble or returns an invalid sentinel.
[[nodiscard]] int hex_value(char character) noexcept {
    if (character >= '0' && character <= '9') {
        return character - '0';
    }
    if (character >= 'a' && character <= 'f') {
        return character - 'a' + 10;
    }
    if (character >= 'A' && character <= 'F') {
        return character - 'A' + 10;
    }
    return -1;
}

std::uint64_t initial_uuid_sequence() noexcept {
    try {
        std::random_device random;
        return (static_cast<std::uint64_t>(random()) << 32U) |
               static_cast<std::uint64_t>(random());
    } catch (...) {
        return static_cast<std::uint64_t>(
            std::chrono::steady_clock::now().time_since_epoch().count());
    }
}

std::atomic<std::uint64_t> next_uuid_sequence{initial_uuid_sequence()};

} // namespace

Uuid::Uuid(std::array<std::uint8_t, 16> bytes) noexcept
    : bytes_(bytes) {}

Result<Uuid> Uuid::parse(std::string_view text) {
    constexpr std::array<std::size_t, 4> hyphen_positions{8, 13, 18, 23};
    if (text.size() != 36) {
        return Result<Uuid>::failure(
            Error{ErrorCode::InvalidArgument, "core.uuid", "UUID must contain exactly 36 characters."});
    }

    for (const std::size_t position : hyphen_positions) {
        if (text[position] != '-') {
            return Result<Uuid>::failure(
                Error{ErrorCode::InvalidArgument, "core.uuid", "UUID has a non-canonical separator position."});
        }
    }

    std::array<std::uint8_t, 16> bytes{};
    std::size_t byte_index = 0;
    int high_nibble = -1;

    for (std::size_t index = 0; index < text.size(); ++index) {
        if (text[index] == '-') {
            continue;
        }

        const int nibble = hex_value(text[index]);
        if (nibble < 0) {
            return Result<Uuid>::failure(
                Error{ErrorCode::InvalidArgument, "core.uuid", "UUID contains a non-hexadecimal character."});
        }

        if (high_nibble < 0) {
            high_nibble = nibble;
        } else {
            bytes[byte_index++] = static_cast<std::uint8_t>((high_nibble << 4) | nibble);
            high_nibble = -1;
        }
    }

    if (byte_index != bytes.size() || high_nibble >= 0) {
        return Result<Uuid>::failure(
            Error{ErrorCode::InvalidArgument, "core.uuid", "UUID byte count is invalid."});
    }

    return Result<Uuid>::success(Uuid(bytes));
}

Uuid Uuid::from_bytes(std::array<std::uint8_t, 16> bytes) noexcept {
    return Uuid(bytes);
}

Uuid Uuid::generate_v7() noexcept {
    std::array<std::uint8_t, 16> bytes{};
    const auto timestamp = std::chrono::duration_cast<std::chrono::milliseconds>(
        std::chrono::system_clock::now().time_since_epoch()).count();
    const std::uint64_t timestamp_ms = timestamp < 0
        ? 0
        : static_cast<std::uint64_t>(timestamp) & 0x0000FFFFFFFFFFFFULL;
    const std::uint64_t sequence = next_uuid_sequence.fetch_add(1, std::memory_order_relaxed);

    for (std::size_t index = 0; index < 6; ++index) {
        bytes[5 - index] = static_cast<std::uint8_t>(timestamp_ms >> (index * 8U));
    }

    // UUIDv7 uses 48 timestamp bits, 12 rand_a bits, a 2-bit variant and 62 rand_b bits.
    // The monotonic process sequence fills the lower 64 bits for correlation uniqueness.
    bytes[6] = static_cast<std::uint8_t>(0x70U | ((sequence >> 60U) & 0x0FU));
    bytes[7] = static_cast<std::uint8_t>(sequence >> 52U);
    bytes[8] = 0x80U;
    bytes[9] = static_cast<std::uint8_t>((sequence >> 48U) & 0x0FU);
    bytes[10] = static_cast<std::uint8_t>(sequence >> 40U);
    bytes[11] = static_cast<std::uint8_t>(sequence >> 32U);
    bytes[12] = static_cast<std::uint8_t>(sequence >> 24U);
    bytes[13] = static_cast<std::uint8_t>(sequence >> 16U);
    bytes[14] = static_cast<std::uint8_t>(sequence >> 8U);
    bytes[15] = static_cast<std::uint8_t>(sequence);
    return Uuid(bytes);
}

Uuid Uuid::nil() noexcept {
    return Uuid(std::array<std::uint8_t, 16>{});
}

std::string Uuid::to_string() const {
    constexpr char digits[] = "0123456789abcdef";
    std::string text;
    text.reserve(36);

    for (std::size_t byte_index = 0; byte_index < bytes_.size(); ++byte_index) {
        if (byte_index == 4 || byte_index == 6 || byte_index == 8 || byte_index == 10) {
            text.push_back('-');
        }

        const std::uint8_t value = bytes_[byte_index];
        text.push_back(digits[value >> 4]);
        text.push_back(digits[value & 0x0F]);
    }

    return text;
}

bool Uuid::is_nil() const noexcept {
    for (const std::uint8_t value : bytes_) {
        if (value != 0) {
            return false;
        }
    }
    return true;
}

const std::array<std::uint8_t, 16>& Uuid::bytes() const noexcept {
    return bytes_;
}

} // namespace forge::core
