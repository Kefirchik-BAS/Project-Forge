#pragma once

#include <cstddef>
#include <cstdint>
#include <optional>
#include <string>
#include <string_view>
#include <utility>

namespace forge::platform {

/// Identifies why a caller-supplied project-relative virtual path was rejected.
enum class PathErrorCode {
    None,
    Empty,
    TooLong,
    InvalidUtf8,
    AbsolutePath,
    Traversal,
    InvalidCharacter,
    ReservedName,
    SegmentTooLong
};

/// Represents a normalized, validated path relative to one explicitly authorized project root.
struct PathParseResult;

class ProjectPath {
public:
    /// Parses and normalizes a caller path without consulting the host filesystem.
    [[nodiscard]] static PathParseResult parse(std::string_view input);

    /// Returns the canonical slash-separated project-relative path.
    [[nodiscard]] const std::string& value() const noexcept {
        return value_;
    }

    /// Compares normalized project paths by their canonical UTF-8 byte representation.
    [[nodiscard]] bool operator==(const ProjectPath& other) const noexcept = default;

private:
    /// Constructs a path only after the parser has validated every segment.
    explicit ProjectPath(std::string value) : value_(std::move(value)) {}

    std::string value_;
};

/// Carries either a validated ProjectPath or a stable path-validation failure.
struct PathParseResult {
    std::optional<ProjectPath> path;
    PathErrorCode error_code{PathErrorCode::None};
    std::string message;

    /// Reports whether parsing produced a validated project-relative path.
    [[nodiscard]] bool has_value() const noexcept {
        return path.has_value();
    }

    /// Supports contextual success checks without implicit integer conversions.
    [[nodiscard]] explicit operator bool() const noexcept {
        return has_value();
    }
};

namespace detail {

/// Validates UTF-8 encoding, rejecting overlong sequences, surrogates and out-of-range code points.
[[nodiscard]] inline bool is_valid_utf8(const std::string_view text) noexcept {
    std::size_t index = 0;
    while (index < text.size()) {
        const auto first = static_cast<unsigned char>(text[index]);
        if (first <= 0x7FU) {
            ++index;
            continue;
        }

        std::size_t continuation_count = 0;
        std::uint32_t code_point = 0;
        if (first >= 0xC2U && first <= 0xDFU) {
            continuation_count = 1;
            code_point = first & 0x1FU;
        } else if (first >= 0xE0U && first <= 0xEFU) {
            continuation_count = 2;
            code_point = first & 0x0FU;
        } else if (first >= 0xF0U && first <= 0xF4U) {
            continuation_count = 3;
            code_point = first & 0x07U;
        } else {
            return false;
        }

        if (text.size() - index <= continuation_count) {
            return false;
        }
        for (std::size_t offset = 1; offset <= continuation_count; ++offset) {
            const auto next = static_cast<unsigned char>(text[index + offset]);
            if ((next & 0xC0U) != 0x80U) {
                return false;
            }
            code_point = (code_point << 6U) | (next & 0x3FU);
        }

        if ((continuation_count == 1 && code_point < 0x80U) ||
            (continuation_count == 2 && code_point < 0x800U) ||
            (continuation_count == 3 && code_point < 0x10000U) ||
            (code_point >= 0xD800U && code_point <= 0xDFFFU) ||
            code_point > 0x10FFFFU) {
            return false;
        }
        index += continuation_count + 1U;
    }
    return true;
}

/// Returns whether a path segment names a reserved Windows device, including extension forms.
[[nodiscard]] inline bool is_reserved_device_name(const std::string_view segment) noexcept {
    const std::string_view base = segment.substr(0, segment.find('.'));
    const auto equals_ascii_case_insensitive = [base](const std::string_view expected) noexcept {
        if (base.size() != expected.size()) {
            return false;
        }
        for (std::size_t index = 0; index < base.size(); ++index) {
            char character = base[index];
            if (character >= 'a' && character <= 'z') {
                character = static_cast<char>(character - 'a' + 'A');
            }
            if (character != expected[index]) {
                return false;
            }
        }
        return true;
    };

    if (equals_ascii_case_insensitive("CON") || equals_ascii_case_insensitive("PRN") ||
        equals_ascii_case_insensitive("AUX") || equals_ascii_case_insensitive("NUL") ||
        equals_ascii_case_insensitive("CONIN$") || equals_ascii_case_insensitive("CONOUT$")) {
        return true;
    }
    if (base.size() == 4) {
        const bool communications_port =
            (base[0] == 'C' || base[0] == 'c') &&
            (base[1] == 'O' || base[1] == 'o') &&
            (base[2] == 'M' || base[2] == 'm');
        const bool printer_port =
            (base[0] == 'L' || base[0] == 'l') &&
            (base[1] == 'P' || base[1] == 'p') &&
            (base[2] == 'T' || base[2] == 't');
        if ((communications_port || printer_port) && base[3] >= '1' && base[3] <= '9') {
            return true;
        }
    }
    return false;
}

/// Returns a path failure with a stable category and concise safe message.
[[nodiscard]] inline PathParseResult path_failure(
    const PathErrorCode code,
    const std::string_view message) {
    return PathParseResult{std::nullopt, code, std::string(message)};
}

} // namespace detail

inline PathParseResult ProjectPath::parse(const std::string_view input) {
    constexpr std::size_t maximum_path_bytes = 4096;
    constexpr std::size_t maximum_segment_bytes = 255;

    if (input.empty()) {
        return detail::path_failure(PathErrorCode::Empty, "Project-relative path is empty.");
    }
    if (input.size() > maximum_path_bytes) {
        return detail::path_failure(PathErrorCode::TooLong, "Project-relative path exceeds 4096 bytes.");
    }
    if (!detail::is_valid_utf8(input)) {
        return detail::path_failure(PathErrorCode::InvalidUtf8, "Project-relative path is not valid UTF-8.");
    }
    if (input.front() == '/' || input.front() == '\\' ||
        (input.size() >= 2 &&
         ((input[0] >= 'A' && input[0] <= 'Z') || (input[0] >= 'a' && input[0] <= 'z')) &&
         input[1] == ':')) {
        return detail::path_failure(PathErrorCode::AbsolutePath, "Absolute, drive-relative and UNC paths are not permitted.");
    }

    std::string normalized;
    normalized.reserve(input.size());
    std::string segment;
    segment.reserve(maximum_segment_bytes);

    const auto finish_segment = [&]() -> PathParseResult {
        if (segment.empty()) {
            return PathParseResult{std::nullopt, PathErrorCode::None, {}};
        }
        if (segment == "." || segment == "..") {
            return detail::path_failure(PathErrorCode::Traversal, "Dot and parent path segments are not permitted.");
        }
        if (segment.size() > maximum_segment_bytes) {
            return detail::path_failure(PathErrorCode::SegmentTooLong, "A path segment exceeds 255 bytes.");
        }
        if (segment.back() == '.' || segment.back() == ' ') {
            return detail::path_failure(PathErrorCode::InvalidCharacter, "Path segments may not end in a dot or space.");
        }
        if (detail::is_reserved_device_name(segment)) {
            return detail::path_failure(PathErrorCode::ReservedName, "A path segment uses a reserved device name.");
        }
        if (!normalized.empty()) {
            normalized.push_back('/');
        }
        normalized.append(segment);
        segment.clear();
        return PathParseResult{std::nullopt, PathErrorCode::InvalidCharacter, {}};
    };

    for (const char character : input) {
        const auto byte = static_cast<unsigned char>(character);
        if (character == '/' || character == '\\') {
            if (!segment.empty()) {
                const auto checked = finish_segment();
                if (!checked.message.empty()) {
                    return checked;
                }
            }
            continue;
        }
        if (byte < 0x20U || byte == 0x7FU ||
            character == ':' || character == '<' || character == '>' ||
            character == '"' || character == '|' || character == '?' || character == '*') {
            return detail::path_failure(PathErrorCode::InvalidCharacter, "Path contains a control or platform-reserved character.");
        }
        segment.push_back(character);
        if (segment.size() > maximum_segment_bytes) {
            return detail::path_failure(PathErrorCode::SegmentTooLong, "A path segment exceeds 255 bytes.");
        }
    }

    if (!segment.empty()) {
        const auto checked = finish_segment();
        if (!checked.message.empty()) {
            return checked;
        }
    }
    if (normalized.empty()) {
        return detail::path_failure(PathErrorCode::Empty, "Project-relative path has no path segments.");
    }

    return PathParseResult{std::optional<ProjectPath>(ProjectPath(std::move(normalized))),
                           PathErrorCode::None,
                           {}};
}

} // namespace forge::platform
