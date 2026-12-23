#include <forge/platform/project_path.hpp>

#include <iostream>
#include <string>

namespace {

/// Collects project path contract assertions and reports concise diagnostics.
class TestContext {
public:
    /// Records a failed assertion without aborting later test cases.
    void expect(bool condition, const char* message) {
        if (!condition) {
            ++failures_;
            std::cerr << "FAILED: " << message << '\n';
        }
    }

    /// Returns the number of failed assertions.
    [[nodiscard]] int failures() const noexcept {
        return failures_;
    }

private:
    int failures_{0};
};

/// Verifies separators normalize to a stable project-relative representation.
void test_normalization(TestContext& context) {
    const auto parsed = forge::platform::ProjectPath::parse("Assets\\characters//soldier.png");
    context.expect(parsed.has_value(), "A valid nested project path parses successfully.");
    if (parsed) {
        context.expect(parsed.path->value() == "Assets/characters/soldier.png",
                       "Backslashes and repeated separators normalize to forward slashes.");
    }

    const auto hidden = forge::platform::ProjectPath::parse("assets/.hidden/config.json");
    context.expect(hidden.has_value(), "A dot-prefixed filename that is not a traversal segment is allowed.");
}

/// Verifies absolute paths, traversal, device paths and alternate data streams are rejected.
void test_escape_and_device_paths(TestContext& context) {
    const auto parent = forge::platform::ProjectPath::parse("../outside.txt");
    const auto nested_parent = forge::platform::ProjectPath::parse("assets/../../outside.txt");
    const auto dot = forge::platform::ProjectPath::parse("assets/./file.txt");
    const auto rooted = forge::platform::ProjectPath::parse("/etc/passwd");
    const auto drive = forge::platform::ProjectPath::parse("C:\\Windows\\system.ini");
    const auto drive_relative = forge::platform::ProjectPath::parse("C:relative.txt");
    const auto unc = forge::platform::ProjectPath::parse("\\\\server\\share\\secret.txt");
    const auto device = forge::platform::ProjectPath::parse("\\\\?\\C:\\device-path");
    const auto stream = forge::platform::ProjectPath::parse("assets/file.txt:secret");
    context.expect(!parent.has_value() && parent.error_code == forge::platform::PathErrorCode::Traversal,
                   "Parent traversal is rejected.");
    context.expect(!nested_parent.has_value() &&
                       nested_parent.error_code == forge::platform::PathErrorCode::Traversal,
                   "Nested parent traversal is rejected.");
    context.expect(!dot.has_value() && dot.error_code == forge::platform::PathErrorCode::Traversal,
                   "Dot path segments are rejected.");
    context.expect(!rooted.has_value() && rooted.error_code == forge::platform::PathErrorCode::AbsolutePath,
                   "Rooted paths are rejected.");
    context.expect(!drive.has_value() && drive.error_code == forge::platform::PathErrorCode::AbsolutePath,
                   "Drive-qualified paths are rejected.");
    context.expect(!drive_relative.has_value() &&
                       drive_relative.error_code == forge::platform::PathErrorCode::AbsolutePath,
                   "Drive-relative paths are rejected.");
    context.expect(!unc.has_value() && unc.error_code == forge::platform::PathErrorCode::AbsolutePath,
                   "UNC paths are rejected.");
    context.expect(!device.has_value() && device.error_code == forge::platform::PathErrorCode::AbsolutePath,
                   "Windows device namespace paths are rejected.");
    context.expect(!stream.has_value() &&
                       stream.error_code == forge::platform::PathErrorCode::InvalidCharacter,
                   "Alternate data stream syntax is rejected.");
}

/// Verifies reserved names and platform-specific invalid segment suffixes are rejected.
void test_reserved_names(TestContext& context) {
    for (const std::string path : {
             "CON", "con.txt", "PRN.log", "AUX", "NUL.bin",
             "COM1.txt", "COM9", "LPT1", "lpt9.data", "CONIN$", "CONOUT$"}) {
        const auto parsed = forge::platform::ProjectPath::parse(path);
        context.expect(!parsed.has_value() && parsed.error_code == forge::platform::PathErrorCode::ReservedName,
                       "Reserved Windows device names are rejected case-insensitively.");
    }

    const auto trailing_dot = forge::platform::ProjectPath::parse("assets/file.");
    const auto trailing_space = forge::platform::ProjectPath::parse("assets/file ");
    context.expect(!trailing_dot.has_value() &&
                       trailing_dot.error_code == forge::platform::PathErrorCode::InvalidCharacter,
                   "Segments ending in a dot are rejected.");
    context.expect(!trailing_space.has_value() &&
                       trailing_space.error_code == forge::platform::PathErrorCode::InvalidCharacter,
                   "Segments ending in a space are rejected.");
}

/// Verifies malformed text and excessive path lengths are rejected before host filesystem access.
void test_encoding_and_limits(TestContext& context) {
    const std::string embedded_nul("safe\0unsafe", 11);
    const std::string invalid_utf8("\xC0\xAF", 2);
    const std::string long_segment(256, 'a');
    const std::string long_path(4097, 'a');

    const auto nul = forge::platform::ProjectPath::parse(embedded_nul);
    const auto utf8 = forge::platform::ProjectPath::parse(invalid_utf8);
    const auto segment = forge::platform::ProjectPath::parse(long_segment);
    const auto total = forge::platform::ProjectPath::parse(long_path);
    context.expect(!nul.has_value() && nul.error_code == forge::platform::PathErrorCode::InvalidCharacter,
                   "Embedded NUL bytes are rejected.");
    context.expect(!utf8.has_value() && utf8.error_code == forge::platform::PathErrorCode::InvalidUtf8,
                   "Malformed UTF-8 is rejected.");
    context.expect(!segment.has_value() &&
                       segment.error_code == forge::platform::PathErrorCode::SegmentTooLong,
                   "Segments above 255 bytes are rejected.");
    context.expect(!total.has_value() && total.error_code == forge::platform::PathErrorCode::TooLong,
                   "Paths above 4096 bytes are rejected.");
}

} // namespace

/// Runs the isolated project path suite and returns non-zero when an assertion fails.
int main() {
    TestContext context;
    test_normalization(context);
    test_escape_and_device_paths(context);
    test_reserved_names(context);
    test_encoding_and_limits(context);

    if (context.failures() != 0) {
        std::cerr << "Project Forge project path tests failed: " << context.failures() << '\n';
        return 1;
    }

    std::cout << "Project Forge project path tests: PASS\n";
    return 0;
}
