#pragma once

#include <forge/core/result.hpp>
#include <forge/core/uuid.hpp>

#include <cstddef>
#include <cstdint>
#include <mutex>
#include <string>
#include <string_view>
#include <vector>

namespace forge::core {

/// Identifies a durable state transition in the transaction journal.
enum class JournalEvent : std::uint8_t {
    TransactionStarted,
    CommandPrepared,
    TransactionPrepared,
    CommandApplied,
    TransactionCommitted,
    TransactionRollingBack,
    CommandRolledBack,
    CommandRollbackFailed,
    TransactionRolledBack,
    TransactionRollbackFailed
};

/// Stores one append-only transaction journal record with stable identifiers and typed status.
struct JournalEntry {
    std::uint64_t sequence{0};
    Uuid transaction_id{Uuid::nil()};
    Uuid command_id{Uuid::nil()};
    std::string command_type;
    std::uint32_t command_schema_version{0};
    JournalEvent event{JournalEvent::TransactionStarted};
    Uuid diagnostic_id{Uuid::nil()};
    ErrorCode error_code{ErrorCode::InternalError};
    std::vector<std::uint8_t> command_payload;
    std::vector<std::uint8_t> rollback_data;
};

/// Defines the durable journal boundary; implementations must make flush confirm persistence.
class ITransactionJournal {
public:
    /// Destroys the journal interface without imposing storage ownership.
    virtual ~ITransactionJournal() = default;

    /// Appends one record in transaction order without silently rewriting earlier records.
    [[nodiscard]] virtual Result<void> append(const JournalEntry& entry) = 0;

    /// Flushes all previously appended records to the journal's durability boundary.
    [[nodiscard]] virtual Result<void> flush() = 0;

    /// Reads the journal in its original append order for future startup recovery.
    [[nodiscard]] virtual Result<std::vector<JournalEntry>> read_all() const = 0;
};

/// Defines a versioned operation that can be validated, prepared, applied and rolled back.
class ICommand {
public:
    /// Destroys the command interface without taking ownership of external resources.
    virtual ~ICommand() = default;

    /// Returns the stable command type identifier stored in the journal.
    [[nodiscard]] virtual std::string_view command_type() const noexcept = 0;

    /// Returns the command payload schema version.
    [[nodiscard]] virtual std::uint32_t schema_version() const noexcept = 0;

    /// Checks arguments and preconditions without mutating external state.
    [[nodiscard]] virtual Result<void> validate() const = 0;

    /// Serializes the versioned command payload required to reconstruct this operation during recovery.
    [[nodiscard]] virtual Result<std::vector<std::uint8_t>> serialize_payload() const = 0;

    /// Acquires rollback resources; failure must leave no resources owned by this command.
    [[nodiscard]] virtual Result<void> prepare() = 0;

    /// Serializes opaque rollback data after preparation, such as backup identifiers or prior values.
    [[nodiscard]] virtual Result<std::vector<std::uint8_t>> serialize_rollback_data() const = 0;

    /// Applies the operation; failure must restore any partial mutation before returning.
    [[nodiscard]] virtual Result<void> execute() = 0;

    /// Reverses a prepared command and releases its rollback resources; safe before or after execute.
    [[nodiscard]] virtual Result<void> rollback() noexcept = 0;
};

/// Maximum serialized command or rollback payload size accepted by the initial Core implementation.
inline constexpr std::size_t kMaximumCommandPayloadBytes = 1024U * 1024U;

/// Serializes transactions, journals each durable phase and rolls prepared commands back in reverse order.
class TransactionManager {
public:
    /// Creates a manager over a caller-owned journal and clamps a zero command limit to one.
    explicit TransactionManager(ITransactionJournal& journal, std::size_t maximum_commands = 256) noexcept;

    /// Validates and executes one command batch, returning its generated transaction UUID on commit.
    [[nodiscard]] Result<Uuid> execute(std::vector<ICommand*> commands);

    /// Reports whether a transaction is currently executing.
    [[nodiscard]] bool is_active() const;

    /// Reports whether a commit marker was appended but its durability flush failed.
    [[nodiscard]] bool is_indeterminate() const;

private:
    /// Appends and flushes one journal record before the transaction advances.
    [[nodiscard]] Result<void> persist(JournalEntry entry, std::uint64_t& sequence);

    /// Rolls prepared commands back in reverse order and records the recovery outcome.
    [[nodiscard]] Result<void> rollback(
        const Uuid& transaction_id,
        const std::vector<ICommand*>& commands,
        const std::vector<Uuid>& command_ids,
        std::size_t prepared_count,
        std::uint64_t& sequence,
        const Error& cause);

    ITransactionJournal& journal_;
    const std::size_t maximum_commands_;
    mutable std::mutex state_mutex_;
    bool active_{false};
    bool indeterminate_{false};
};

} // namespace forge::core
