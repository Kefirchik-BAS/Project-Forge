#pragma once

#include <forge/core/recovery.hpp>

#include <memory>
#include <mutex>
#include <span>
#include <string_view>
#include <vector>

namespace forge::core {

/// Reconstructs one command's rollback state from its durable command and rollback payloads.
class IRecoveryCommand {
public:
    /// Destroys the recovery command without imposing external resource ownership.
    virtual ~IRecoveryCommand() = default;

    /// Restores rollback context without mutating external state; implementations validate payload versions and bounds.
    [[nodiscard]] virtual Result<void> restore(
        std::span<const std::uint8_t> command_payload,
        std::span<const std::uint8_t> rollback_data) = 0;

    /// Reverses the command; this operation must be idempotent across process restarts.
    [[nodiscard]] virtual Result<void> rollback() noexcept = 0;
};

/// Creates recovery command instances for one stable command type and schema version.
class IRecoveryCommandFactory {
public:
    /// Destroys the factory without imposing registry ownership.
    virtual ~IRecoveryCommandFactory() = default;

    /// Returns the stable command type identifier supported by this factory.
    [[nodiscard]] virtual std::string_view command_type() const noexcept = 0;

    /// Returns the exact serialized command schema version supported by this factory.
    [[nodiscard]] virtual std::uint32_t schema_version() const noexcept = 0;

    /// Creates a fresh recovery command instance for one transaction operation.
    [[nodiscard]] virtual Result<std::unique_ptr<IRecoveryCommand>> create() const = 0;
};

/// Owns the versioned recovery factories registered by Engine modules.
class RecoveryCommandRegistry {
public:
    /// Registers one factory and rejects duplicate type/version pairs.
    [[nodiscard]] Result<void> register_factory(
        std::shared_ptr<const IRecoveryCommandFactory> factory);

    /// Finds a factory matching both the stable command type and schema version.
    [[nodiscard]] std::shared_ptr<const IRecoveryCommandFactory> find(
        std::string_view command_type,
        std::uint32_t schema_version) const;

private:
    mutable std::mutex mutex_;
    std::vector<std::shared_ptr<const IRecoveryCommandFactory>> factories_;
};

/// Executes only validated, rollback-safe recovery plans; committed and rolled-back histories are skipped.
class RecoveryExecutor {
public:
    /// Reconstructs the journal plan, preflights unsafe histories, then durably rolls back eligible transactions.
    [[nodiscard]] static Result<void> recover(
        ITransactionJournal& journal,
        const RecoveryCommandRegistry& registry);
};

} // namespace forge::core
