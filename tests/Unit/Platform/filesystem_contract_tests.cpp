#include <forge/platform/filesystem.hpp>

#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <iostream>
#include <string>
#include <unordered_map>
#include <unordered_set>
#include <vector>

namespace {

/// Collects filesystem contract assertions and reports concise diagnostics.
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

/// Provides an in-memory contract probe; it is not used as a production filesystem implementation.
class ContractProbeFileSystem final : public forge::platform::IFileSystem {
public:
    /// Reads one bounded in-memory file and reports the same stable errors required of host adapters.
    [[nodiscard]] forge::platform::PlatformResult<std::vector<std::uint8_t>> read_file(
        const forge::platform::ProjectPath& path,
        std::uint64_t max_bytes) const override {
        const auto found = files_.find(path.value());
        if (found == files_.end()) {
            return forge::platform::PlatformResult<std::vector<std::uint8_t>>::failure(
                {forge::platform::PlatformErrorCode::NotFound, 0, {}, "File not found."});
        }
        if (found->second.size() > max_bytes) {
            return forge::platform::PlatformResult<std::vector<std::uint8_t>>::failure(
                {forge::platform::PlatformErrorCode::ResourceExhausted, 0, {}, "Read limit exceeded."});
        }
        return forge::platform::PlatformResult<std::vector<std::uint8_t>>::success(found->second);
    }

    /// Atomically replaces one in-memory file for contract testing.
    [[nodiscard]] forge::platform::PlatformResult<void> write_file_atomic(
        const forge::platform::ProjectPath& path,
        std::span<const std::uint8_t> bytes,
        std::uint64_t max_file_bytes = UINT64_MAX) override {
        if (bytes.size() > max_file_bytes) {
            return forge::platform::PlatformResult<void>::failure(
                {forge::platform::PlatformErrorCode::ResourceExhausted, 0, {}, "Write limit exceeded."});
        }
        files_[path.value()] = std::vector<std::uint8_t>(bytes.begin(), bytes.end());
        return forge::platform::PlatformResult<void>::success();
    }

    /// Appends bytes to one in-memory file for contract testing.
    [[nodiscard]] forge::platform::PlatformResult<void> append_file_durable(
        const forge::platform::ProjectPath& path,
        std::span<const std::uint8_t> bytes,
        std::uint64_t max_file_bytes = UINT64_MAX) override {
        auto& file = files_[path.value()];
        if (file.size() > max_file_bytes || bytes.size() > max_file_bytes - file.size()) {
            return forge::platform::PlatformResult<void>::failure(
                {forge::platform::PlatformErrorCode::ResourceExhausted, 0, {}, "Append limit exceeded."});
        }
        file.insert(file.end(), bytes.begin(), bytes.end());
        return forge::platform::PlatformResult<void>::success();
    }

    /// Reports whether one in-memory file exists.
    [[nodiscard]] forge::platform::PlatformResult<bool> exists(
        const forge::platform::ProjectPath& path) const override {
        return forge::platform::PlatformResult<bool>::success(files_.contains(path.value()));
    }

    /// Creates a directory entry in the probe's directory set.
    [[nodiscard]] forge::platform::PlatformResult<void> create_directory(
        const forge::platform::ProjectPath& path) override {
        if (!directories_.insert(path.value()).second) {
            return forge::platform::PlatformResult<void>::failure(
                {forge::platform::PlatformErrorCode::AlreadyExists, 0, {}, "Directory already exists."});
        }
        return forge::platform::PlatformResult<void>::success();
    }

    /// Removes one in-memory file.
    [[nodiscard]] forge::platform::PlatformResult<void> remove_file(
        const forge::platform::ProjectPath& path) override {
        if (files_.erase(path.value()) == 0) {
            return forge::platform::PlatformResult<void>::failure(
                {forge::platform::PlatformErrorCode::NotFound, 0, {}, "File not found."});
        }
        return forge::platform::PlatformResult<void>::success();
    }

    /// Returns no child entries because the probe focuses on the result and file-operation contracts.
    [[nodiscard]] forge::platform::PlatformResult<std::vector<forge::platform::FileEntry>>
    enumerate_directory(const forge::platform::ProjectPath&, std::size_t) const override {
        return forge::platform::PlatformResult<std::vector<forge::platform::FileEntry>>::success({});
    }

private:
    std::unordered_map<std::string, std::vector<std::uint8_t>> files_;
    std::unordered_set<std::string> directories_;
};

/// Verifies PlatformResult carries values and typed errors without depending on Core.
void test_platform_results(TestContext& context) {
    auto success = forge::platform::PlatformResult<int>::success(42);
    context.expect(success.has_value() && success.value() == 42,
                   "PlatformResult returns its successful value.");

    auto failure = forge::platform::PlatformResult<int>::failure(
        {forge::platform::PlatformErrorCode::AccessDenied, 5, {}, "Access denied."});
    context.expect(!failure.has_value() &&
                       failure.error().code == forge::platform::PlatformErrorCode::AccessDenied &&
                       failure.error().native_code == 5,
                   "PlatformResult preserves stable and native error codes.");

    auto void_success = forge::platform::PlatformResult<void>::success();
    auto void_failure = forge::platform::PlatformResult<void>::failure(
        {forge::platform::PlatformErrorCode::Timeout, 0, {}, "Timed out."});
    context.expect(void_success.has_value() && !void_failure.has_value(),
                   "PlatformResult<void> represents success and failure.");
}

/// Verifies the root-scoped filesystem contract exposes bounded reads and durable append operations.
void test_filesystem_contract(TestContext& context) {
    ContractProbeFileSystem filesystem;
    const auto parsed = forge::platform::ProjectPath::parse("journal/engine.fjnl");
    context.expect(parsed.has_value(), "The journal path parses before filesystem access.");
    if (!parsed) {
        return;
    }

    const std::vector<std::uint8_t> initial{0x01, 0x02, 0x03};
    const auto rejected_write = filesystem.write_file_atomic(*parsed.path, initial, 2);
    context.expect(!rejected_write.has_value() &&
                       rejected_write.error().code == forge::platform::PlatformErrorCode::ResourceExhausted,
                   "Atomic replacement rejects content above the configured file size limit.");

    const auto written = filesystem.write_file_atomic(*parsed.path, initial, 3);
    context.expect(written.has_value(), "The filesystem contract accepts bounded atomic replacement.");

    const auto limited = filesystem.read_file(*parsed.path, 2);
    context.expect(!limited.has_value() &&
                       limited.error().code == forge::platform::PlatformErrorCode::ResourceExhausted,
                   "The filesystem contract rejects reads above the caller's byte limit.");

    const auto full = filesystem.read_file(*parsed.path, 3);
    context.expect(full.has_value() && full.value() == initial,
                   "A bounded read returns the exact file bytes.");

    const std::vector<std::uint8_t> suffix{0x04, 0x05};
    const auto appended = filesystem.append_file_durable(*parsed.path, suffix, 5);
    const auto combined = filesystem.read_file(*parsed.path, 5);
    const auto rejected_append = filesystem.append_file_durable(*parsed.path, suffix, 5);
    context.expect(!rejected_append.has_value() &&
                       rejected_append.error().code == forge::platform::PlatformErrorCode::ResourceExhausted,
                   "Durable append rejects a resulting file above the configured size limit.");
    context.expect(appended.has_value() && combined.has_value() &&
                       combined.value() == std::vector<std::uint8_t>{0x01, 0x02, 0x03, 0x04, 0x05},
                   "The append contract preserves order and all bytes.");

    const auto present = filesystem.exists(*parsed.path);
    context.expect(present.has_value() && present.value(),
                   "The filesystem contract reports existing project-relative files.");
}

} // namespace

/// Runs the isolated Platform filesystem contract suite.
int main() {
    TestContext context;
    test_platform_results(context);
    test_filesystem_contract(context);

    if (context.failures() != 0) {
        std::cerr << "Project Forge filesystem contract tests failed: " << context.failures() << '\n';
        return 1;
    }

    std::cout << "Project Forge filesystem contract tests: PASS\n";
    return 0;
}
