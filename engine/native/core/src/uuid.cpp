#include <forge/core/uuid.hpp>

#include <array>
#include <cstddef>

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

Uuid Uuid::nil() noexcept {
    return Uuid(std::array<std::uint8_t, 16>{});
}

std::string Uuid::to_string() const {
    constexpr char digits[] = "0123456789abcdef";
    constexpr std::array<std::size_t, 4> hyphen_positions{8, 13, 18, 23};
    std::string text;
    text.reserve(36);

    std::size_t byte_index = 0;
    for (std::size_t character_index = 0; character_index < 36; ++character_index) {
        bool is_hyphen = false;
        for (const std::size_t position : hyphen_positions) {
            if (character_index == position) {
                is_hyphen = true;
                break;
            }
        }

        if (is_hyphen) {
            text.push_back('-');
            continue;
        }

        const std::uint8_t value = bytes_[byte_index];
        const std::size_t byte_offset = text.size();
        const bool high = (byte_offset == 0 || text.back() == '-'
                           || byte_offset == 9 || byte_offset == 14
                           || byte_offset == 19 || byte_offset == 24);
        text.push_back(digits[high ? (value >> 4) : (value & 0x0F)]);
        if (!high) {
            ++byte_index;
        }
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
