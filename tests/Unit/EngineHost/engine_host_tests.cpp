#include <forge/engine_host/engine_host.hpp>
#include <forge/core/journal_codec.hpp>

#include <cstddef>
#include <cstdint>
#include <iostream>
#include <memory>
#include <span>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

namespace {

/// Collects EngineHost startup assertions and reports concise diagnostics.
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

/// Provides bounded in-memory storage for EngineHost bootstrap tests.
class MemoryFileSystem final : public forge::platform::IFileSystem {
public:
    /// Reads the single seeded file while enforcing the requested maximum size.
    [[nodiscard]] forge::platform::PlatformResult<std::vector<std::uint8_t>> read_file(
        const forge::platform::ProjectPath&,
        const std::uint64_t max_bytes) const override {
        if (!present_) {
            return forge::platform::PlatformResult<std::vector<std::uint8_t>>::failure(
                {forge::platform::PlatformErrorCode::NotFound, 0, {}, "File not found."});
        }
        if (bytes_.size() > max_bytes) {
            return forge::platform::PlatformResult<std::vector<std::uint8_t>>::failure(
                {forge::platform::PlatformErrorCode::ResourceExhausted, 0, {}, "Read limit exceeded."});
        }
        return forge::platform::PlatformResult<std::vector<std::uint8_t>>::success(bytes_);
    }

    /// Atomically replaces the in-memory file when the supplied content fits the bound.
    [[nodiscard]] forge::platform::PlatformResult<void> write_file_atomic(
        const forge::platform::ProjectPath&,
        const std::span<const std::uint8_t> bytes,
        const std::uint64_t max_file_bytes = UINT64_MAX) override {
        if (bytes.size() > max_file_bytes) {
            return forge::platform::PlatformResult<void>::failure(
                {forge::platform::PlatformErrorCode::ResourceExhausted, 0, {}, "Write limit exceeded."});
        }
        bytes_.assign(bytes.begin(), bytes.end());
        present_ = true;
        return forge::platform::PlatformResult<void>::success();
    }

    /// Appends all bytes to the in-memory journal when the resulting file remains bounded.
    [[nodiscard]] forge::platform::PlatformResult<void> append_file_durable(
        const forge::platform::ProjectPath&,
        const std::span<const std::uint8_t> bytes,
        const std::uint64_t max_file_bytes = UINT64_MAX) override {
        if (bytes_.size() > max_file_bytes || bytes.size() > max_file_bytes - bytes_.size()) {
            return forge::platform::PlatformResult<void>::failure(
                {forge::platform::PlatformErrorCode::ResourceExhausted, 0, {}, "Append limit exceeded."});
        }
        bytes_.insert(bytes_.end(), bytes.begin(), bytes.end());
        present_ = true;
        return forge::platform::PlatformResult<void>::success();
    }

    /// Reports whether the single in-memory file exists.
    [[nodiscard]] forge::platform::PlatformResult<bool> exists(
        const forge::platform::ProjectPath&) const override {
        return forge::platform::PlatformResult<bool>::success(present_);
    }

    /// Accepts directory creation because directory behavior is outside the bootstrap fixture.
    [[nodiscard]] forge::platform::PlatformResult<void> create_directory(
        const forge::platform::ProjectPath&) override {
        return forge::platform::PlatformResult<void>::success();
    }

    /// Removes the in-memory file and reports not-found when it is absent.
    [[nodiscard]] forge::platform::PlatformResult<void> remove_file(
        const forge::platform::ProjectPath&) override {
        if (!present_) {
            return forge::platform::PlatformResult<void>::failure(
                {forge::platform::PlatformErrorCode::NotFound, 0, {}, "File not found."});
        }
        bytes_.clear();
        present_ = false;
        return forge::platform::PlatformResult<void>::success();
    }

    /// Returns an empty direct-child listing for this single-file test fixture.
    [[nodiscard]] forge::platform::PlatformResult<std::vector<forge::platform::FileEntry>>
    enumerate_directory(const forge::platform::ProjectPath&, std::size_t) const override {
        return forge::platform::PlatformResult<std::vector<forge::platform::FileEntry>>::success({});
    }

    /// Seeds existing journal bytes to simulate a process restart.
    void seed(std::vector<std::uint8_t> bytes) {
        bytes_ = std::move(bytes);
        present_ = true;
    }

    /// Returns the current journal bytes for no-mutation assertions.
    [[nodiscard]] const std::vector<std::uint8_t>& bytes() const noexcept {
        return bytes_;
    }

private:
    std::vector<std::uint8_t> bytes_;
    bool present_{false};
};

/// Implements one reversible increment used to verify the ready transaction manager.
class IncrementCommand final : public forge::core::ICommand {
public:
    /// Retains the caller-owned integer state.
    explicit IncrementCommand(int& value) : value_(value) {}

    /// Returns the stable command type for the test operation.
    [[nodiscard]] std::string_view command_type() const noexcept override {
        return "test.increment";
    }

    /// Returns the command payload schema version.
    [[nodiscard]] std::uint32_t schema_version() const noexcept override {
        return 1;
    }

    /// Validates the test command without mutating state.
    [[nodiscard]] forge::core::Result<void> validate() const override {
        return forge::core::Result<void>::success();
    }

    /// Serializes the increment operation as a one-byte payload.
    [[nodiscard]] forge::core::Result<std::vector<std::uint8_t>> serialize_payload() const override {
        return forge::core::Result<std::vector<std::uint8_t>>::success({1});
    }

    /// Captures the prior value before the transaction is applied.
    [[nodiscard]] forge::core::Result<void> prepare() override {
        previous_ = value_;
        return forge::core::Result<void>::success();
    }

    /// Serializes the captured prior value for possible rollback.
    [[nodiscard]] forge::core::Result<std::vector<std::uint8_t>> serialize_rollback_data() const override {
        return forge::core::Result<std::vector<std::uint8_t>>::success(
            {static_cast<std::uint8_t>(previous_)});
    }

    /// Applies the increment after preparation is durable.
    [[nodiscard]] forge::core::Result<void> execute() override {
        ++value_;
        return forge::core::Result<void>::success();
    }

    /// Restores the prior value when the transaction manager requests rollback.
    [[nodiscard]] forge::core::Result<void> rollback() noexcept override {
        value_ = previous_;
        return forge::core::Result<void>::success();
    }

private:
    int& value_;
    int previous_{0};
};

/// Restores a prior integer value from a journaled command payload.
class RecoveryCommand final : public forge::core::IRecoveryCommand {
public:
    /// Retains the state that must be restored.
    explicit RecoveryCommand(int& value) : value_(value) {}

    /// Validates and loads the serialized prior value without mutating external state.
    [[nodiscard]] forge::core::Result<void> restore(
        const std::span<const std::uint8_t> command_payload,
        const std::span<const std::uint8_t> rollback_data) override {
        if (command_payload.size() != 1 || rollback_data.size() != 1) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::InvalidArgument, "test.engine_host", "Invalid recovery payload."});
        }
        previous_ = rollback_data[0];
        return forge::core::Result<void>::success();
    }

    /// Reapplies the prior value; repeated calls are safe.
    [[nodiscard]] forge::core::Result<void> rollback() noexcept override {
        value_ = previous_;
        return forge::core::Result<void>::success();
    }

private:
    int& value_;
    int previous_{0};
};

/// Creates recovery command instances for the test.write journal schema.
class RecoveryFactory final : public forge::core::IRecoveryCommandFactory {
public:
    /// Retains the simulated application state to restore.
    explicit RecoveryFactory(int& value) : value_(value) {}

    /// Returns the stable command type stored in the interrupted journal.
    [[nodiscard]] std::string_view command_type() const noexcept override {
        return "test.write";
    }

    /// Returns the exact supported schema version.
    [[nodiscard]] std::uint32_t schema_version() const noexcept override {
        return 1;
    }

    /// Creates a fresh recovery command instance.
    [[nodiscard]] forge::core::Result<std::unique_ptr<forge::core::IRecoveryCommand>> create() const override {
        std::unique_ptr<forge::core::IRecoveryCommand> command = std::make_unique<RecoveryCommand>(value_);
        return forge::core::Result<std::unique_ptr<forge::core::IRecoveryCommand>>::success(
            std::move(command));
    }

private:
    int& value_;
};


/// Verifies module initialization occurs only after recovery has restored application state.
class StateCheckingModule final : public forge::engine_host::IEngineModule {
public:
    /// Retains the recovered state and a shared lifecycle event log.
    StateCheckingModule(int& state, std::shared_ptr<std::vector<std::string>> events)
        : state_(state), events_(std::move(events)) {
        descriptor_.module_id = "test.state_check";
        descriptor_.version = {1, 0, 0};
    }

    /// Returns the immutable module descriptor.
    [[nodiscard]] const forge::engine_host::ModuleDescriptor& descriptor() const noexcept override {
        return descriptor_;
    }

    /// Fails if EngineHost starts modules before transaction recovery completes.
    [[nodiscard]] forge::core::Result<void> initialize() override {
        events_->push_back("init:state_check");
        if (state_ != 42) {
            return forge::core::Result<void>::failure(
                {forge::core::ErrorCode::InvalidState, "test.engine_host", "Recovery did not run before module startup."});
        }
        return forge::core::Result<void>::success();
    }

    /// Records module shutdown when EngineHost is destroyed.
    [[nodiscard]] forge::core::Result<void> shutdown() noexcept override {
        events_->push_back("stop:state_check");
        return forge::core::Result<void>::success();
    }

private:
    int& state_;
    std::shared_ptr<std::vector<std::string>> events_;
    forge::engine_host::ModuleDescriptor descriptor_;
};

/// Builds one transaction-level record with a stable generated identifier.
forge::core::JournalEntry transaction_record(
    const forge::core::Uuid& transaction_id,
    const std::uint64_t sequence,
    const forge::core::JournalEvent event) {
    forge::core::JournalEntry entry{};
    entry.transaction_id = transaction_id;
    entry.sequence = sequence;
    entry.event = event;
    entry.diagnostic_id = forge::core::Uuid::generate_v7();
    return entry;
}

/// Builds a prepared-command record with the supplied rollback value.
forge::core::JournalEntry prepared_command_record(
    const forge::core::Uuid& transaction_id,
    const forge::core::Uuid& command_id,
    const std::uint64_t sequence) {
    forge::core::JournalEntry entry{};
    entry.transaction_id = transaction_id;
    entry.command_id = command_id;
    entry.sequence = sequence;
    entry.command_type = "test.write";
    entry.command_schema_version = 1;
    entry.event = forge::core::JournalEvent::CommandPrepared;
    entry.diagnostic_id = forge::core::Uuid::generate_v7();
    entry.command_payload = {1};
    entry.rollback_data = {42};
    return entry;
}

/// Encodes a valid interrupted one-command transaction into a file-system fixture.
std::vector<std::uint8_t> interrupted_journal() {
    const auto transaction_id = forge::core::Uuid::generate_v7();
    const auto command_id = forge::core::Uuid::generate_v7();
    const std::vector<forge::core::JournalEntry> entries{
        transaction_record(transaction_id, 1, forge::core::JournalEvent::TransactionStarted),
        prepared_command_record(transaction_id, command_id, 2),
        transaction_record(transaction_id, 3, forge::core::JournalEvent::TransactionPrepared),
        [&]() {
            auto entry = prepared_command_record(transaction_id, command_id, 4);
            entry.event = forge::core::JournalEvent::CommandApplied;
            entry.command_payload.clear();
            entry.rollback_data.clear();
            return entry;
        }()
    };

    std::vector<std::uint8_t> bytes;
    for (const auto& entry : entries) {
        const auto encoded = forge::core::encode_journal_entry(entry);
        if (!encoded) {
            return {};
        }
        bytes.insert(bytes.end(), encoded.value().begin(), encoded.value().end());
    }
    return bytes;
}

/// Parses the one journal path used by EngineHost tests.
forge::platform::ProjectPath make_journal_path(TestContext& context) {
    const auto parsed = forge::platform::ProjectPath::parse("journal/engine.fjnl");
    context.expect(parsed.has_value(), "The EngineHost journal path parses as a project-relative path.");
    if (parsed) {
        return *parsed.path;
    }
    const auto fallback = forge::platform::ProjectPath::parse("fallback.fjnl");
    return *fallback.path;
}

/// Verifies EngineHost does not become available until an interrupted transaction is recovered.
void test_startup_recovers_before_ready(TestContext& context) {
    MemoryFileSystem filesystem;
    filesystem.seed(interrupted_journal());
    const auto original_size = filesystem.bytes().size();

    int state = 99;
    forge::core::RecoveryCommandRegistry registry;
    const auto registered = registry.register_factory(std::make_shared<RecoveryFactory>(state));
    context.expect(registered.has_value(), "The startup recovery factory registers before EngineHost starts.");

    auto events = std::make_shared<std::vector<std::string>>();
    std::vector<std::unique_ptr<forge::engine_host::IEngineModule>> modules;
    modules.push_back(std::make_unique<StateCheckingModule>(state, events));
    auto host = forge::engine_host::EngineHost::start(
        filesystem,
        make_journal_path(context),
        registry,
        forge::platform::host::FileTransactionJournal::kDefaultMaximumJournalBytes,
        256,
        std::move(modules));
    context.expect(host.has_value() && state == 42 &&
                       *events == std::vector<std::string>{"init:state_check"},
                   "EngineHost completes recovery before starting modules and returning a ready host.");
    if (!host) {
        return;
    }
    context.expect(filesystem.bytes().size() > original_size,
                   "Startup recovery durably extends the interrupted journal.");

    IncrementCommand next_command(state);
    const auto committed = host.value()->transactions().execute({&next_command});
    context.expect(committed.has_value() && state == 43,
                   "The ready EngineHost exposes a functioning transaction manager after recovery.");

    const auto records = host.value()->journal().read_all();
    context.expect(records.has_value(), "The EngineHost exposes its validated durable journal.");
    if (records) {
        const auto plan = forge::core::build_recovery_plan(records.value());
        context.expect(plan.has_value() && plan.value().size() == 2 &&
                           plan.value()[0].disposition == forge::core::RecoveryDisposition::RolledBack &&
                           plan.value()[1].disposition == forge::core::RecoveryDisposition::Committed,
                       "The journal contains a recovered prior transaction and a new committed transaction.");
    }
    host.value().reset();
    context.expect(*events == std::vector<std::string>{"init:state_check", "stop:state_check"},
                   "EngineHost shuts down started modules when its lifetime ends.");
}

/// Verifies missing recovery factories prevent EngineHost readiness without modifying the journal.
void test_startup_fails_closed_when_factory_missing(TestContext& context) {
    MemoryFileSystem filesystem;
    filesystem.seed(interrupted_journal());
    const auto original = filesystem.bytes();

    forge::core::RecoveryCommandRegistry registry;
    auto host = forge::engine_host::EngineHost::start(
        filesystem, make_journal_path(context), registry);
    context.expect(!host.has_value() && host.error().code == forge::core::ErrorCode::Unsupported,
                   "EngineHost refuses readiness when a required recovery factory is unavailable.");
    context.expect(filesystem.bytes() == original,
                   "A failed startup preflight leaves the journal byte-for-byte unchanged.");
}


/// Verifies EngineHost refuses readiness and cleans up modules when module initialization fails.
void test_module_startup_failure_prevents_ready_host(TestContext& context) {
    MemoryFileSystem filesystem;
    int state = 0;
    auto events = std::make_shared<std::vector<std::string>>();
    std::vector<std::unique_ptr<forge::engine_host::IEngineModule>> modules;
    modules.push_back(std::make_unique<StateCheckingModule>(state, events));
    forge::core::RecoveryCommandRegistry registry;

    auto host = forge::engine_host::EngineHost::start(
        filesystem,
        make_journal_path(context),
        registry,
        forge::platform::host::FileTransactionJournal::kDefaultMaximumJournalBytes,
        256,
        std::move(modules));
    context.expect(!host.has_value() && host.error().code == forge::core::ErrorCode::InvalidState,
                   "EngineHost does not return a ready instance when a required module fails startup.");
    context.expect(*events == std::vector<std::string>{"init:state_check", "stop:state_check"},
                   "The failing module is cleaned up before startup returns.");
}

/// Verifies a fresh project can start and use its transaction manager without recovery work.
void test_fresh_start_and_transaction(TestContext& context) {
    MemoryFileSystem filesystem;
    forge::core::RecoveryCommandRegistry registry;
    auto host = forge::engine_host::EngineHost::start(
        filesystem, make_journal_path(context), registry);
    context.expect(host.has_value(), "A fresh project starts without requiring recovery factories.");
    if (!host) {
        return;
    }

    int state = 5;
    IncrementCommand command(state);
    const auto committed = host.value()->transactions().execute({&command});
    context.expect(committed.has_value() && state == 6,
                   "A fresh EngineHost can commit a transaction.");
}

} // namespace

/// Runs EngineHost startup tests and returns non-zero when an assertion fails.
int main() {
    TestContext context;
    test_startup_recovers_before_ready(context);
    test_startup_fails_closed_when_factory_missing(context);
    test_module_startup_failure_prevents_ready_host(context);
    test_fresh_start_and_transaction(context);

    if (context.failures() != 0) {
        std::cerr << "Project Forge EngineHost tests failed: " << context.failures() << '\n';
        return 1;
    }
    std::cout << "Project Forge EngineHost tests: PASS\n";
    return 0;
}
