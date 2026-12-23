#include <forge/core/transaction.hpp>

#include <exception>
#include <utility>

namespace forge::core {
namespace {

/// Builds a stable error for malformed command batches and journal metadata.
[[nodiscard]] Error transaction_error(
    const ErrorCode code,
    const std::string_view message) {
    return Error{code, "core.transaction", std::string(message)};
}

/// Converts an unexpected command exception into a typed transaction failure.
[[nodiscard]] Error command_exception(const std::string_view phase) {
    return Error{
        ErrorCode::InternalError,
        "core.transaction",
        std::string("Command threw an exception during ") + std::string(phase) + "."};
}

} // namespace

TransactionManager::TransactionManager(
    ITransactionJournal& journal,
    const std::size_t maximum_commands) noexcept
    : journal_(journal),
      maximum_commands_(maximum_commands == 0 ? 1 : maximum_commands) {}

Result<void> TransactionManager::persist(JournalEntry entry, std::uint64_t& sequence) {
    entry.sequence = sequence;
    Result<void> appended = Result<void>::success();
    try {
        appended = journal_.append(entry);
    } catch (...) {
        return Result<void>::failure(Error{
            ErrorCode::IoError, "core.transaction.journal", "Journal append threw an exception."});
    }
    if (!appended) {
        return Result<void>::failure(appended.error());
    }

    // The append order is authoritative even when the durability flush fails.
    // Never reuse a sequence number for a record that may already be visible to recovery.
    ++sequence;
    Result<void> flushed = Result<void>::success();
    try {
        flushed = journal_.flush();
    } catch (...) {
        return Result<void>::failure(Error{
            ErrorCode::IoError, "core.transaction.journal", "Journal flush threw an exception."});
    }
    if (!flushed) {
        return Result<void>::failure(flushed.error());
    }
    return Result<void>::success();
}

Result<void> TransactionManager::rollback(
    const Uuid& transaction_id,
    const std::vector<ICommand*>& commands,
    const std::vector<Uuid>& command_ids,
    const std::size_t prepared_count,
    std::uint64_t& sequence,
    const Error& cause) {
    Error first_rollback_error{};
    bool rollback_failed = false;

    JournalEntry rolling_back{};
    rolling_back.transaction_id = transaction_id;
    rolling_back.event = JournalEvent::TransactionRollingBack;
    rolling_back.diagnostic_id = Uuid::generate_v7();
    rolling_back.error_code = cause.code;
    const auto begin_record = persist(rolling_back, sequence);
    if (!begin_record) {
        first_rollback_error = begin_record.error();
        rollback_failed = true;
    }

    for (std::size_t index = prepared_count; index > 0; --index) {
        const std::size_t command_index = index - 1;
        Result<void> rolled_back = Result<void>::success();
        try {
            rolled_back = commands[command_index]->rollback();
        } catch (...) {
            rolled_back = Result<void>::failure(command_exception("rollback"));
        }

        JournalEntry entry{};
        entry.transaction_id = transaction_id;
        entry.command_id = command_ids[command_index];
        entry.command_type = std::string(commands[command_index]->command_type());
        entry.command_schema_version = commands[command_index]->schema_version();
        entry.event = rolled_back
            ? JournalEvent::CommandRolledBack
            : JournalEvent::CommandRollbackFailed;
        entry.diagnostic_id = Uuid::generate_v7();
        entry.error_code = rolled_back ? cause.code : rolled_back.error().code;
        const auto persisted = persist(std::move(entry), sequence);

        if (!rolled_back || !persisted) {
            if (!rollback_failed) {
                first_rollback_error = !rolled_back ? rolled_back.error() : persisted.error();
            }
            rollback_failed = true;
        }
    }

    JournalEntry finished{};
    finished.transaction_id = transaction_id;
    finished.event = rollback_failed
        ? JournalEvent::TransactionRollbackFailed
        : JournalEvent::TransactionRolledBack;
    finished.diagnostic_id = Uuid::generate_v7();
    finished.error_code = rollback_failed ? first_rollback_error.code : cause.code;
    const auto finish_record = persist(std::move(finished), sequence);
    if (!finish_record && !rollback_failed) {
        first_rollback_error = finish_record.error();
        rollback_failed = true;
    }

    if (rollback_failed) {
        {
            std::lock_guard lock(state_mutex_);
            indeterminate_ = true;
        }
        return Result<void>::failure(Error{
            ErrorCode::InternalError,
            "core.transaction.rollback",
            std::string("Transaction failed: ") + cause.message +
                "; rollback or rollback journaling also failed: " + first_rollback_error.message});
    }

    return Result<void>::success();
}

Result<Uuid> TransactionManager::execute(std::vector<ICommand*> commands) {
    {
        std::lock_guard lock(state_mutex_);
        if (active_) {
            return Result<Uuid>::failure(
                transaction_error(ErrorCode::InvalidState, "A transaction is already active."));
        }
        if (indeterminate_) {
            return Result<Uuid>::failure(transaction_error(
                ErrorCode::InvalidState,
                "The previous commit outcome is indeterminate; journal recovery is required."));
        }
        active_ = true;
    }

    struct ActiveReset {
        TransactionManager& owner;
        ~ActiveReset() {
            std::lock_guard lock(owner.state_mutex_);
            owner.active_ = false;
        }
    } active_reset{*this};

    if (commands.empty()) {
        return Result<Uuid>::failure(
            transaction_error(ErrorCode::InvalidArgument, "A transaction must contain at least one command."));
    }
    if (commands.size() > maximum_commands_) {
        return Result<Uuid>::failure(
            transaction_error(ErrorCode::ResourceExhausted, "The transaction exceeds its command limit."));
    }

    std::vector<Uuid> command_ids;
    std::vector<std::vector<std::uint8_t>> command_payloads;
    command_ids.reserve(commands.size());
    command_payloads.reserve(commands.size());

    for (const ICommand* command : commands) {
        if (command == nullptr) {
            return Result<Uuid>::failure(
                transaction_error(ErrorCode::InvalidArgument, "A transaction contains a null command."));
        }
        const std::string_view type = command->command_type();
        if (type.empty() || type.size() > 128 || command->schema_version() == 0) {
            return Result<Uuid>::failure(
                transaction_error(ErrorCode::InvalidArgument, "Command type or schema version is invalid."));
        }
        Result<void> validation = Result<void>::success();
        try {
            validation = command->validate();
        } catch (...) {
            validation = Result<void>::failure(command_exception("validation"));
        }
        if (!validation) {
            return Result<Uuid>::failure(validation.error());
        }

        Result<std::vector<std::uint8_t>> payload =
            Result<std::vector<std::uint8_t>>::failure(transaction_error(
                ErrorCode::InternalError, "Command payload serialization did not run."));
        try {
            payload = command->serialize_payload();
        } catch (...) {
            return Result<Uuid>::failure(command_exception("payload serialization"));
        }
        if (!payload) {
            return Result<Uuid>::failure(payload.error());
        }
        if (payload.value().size() > kMaximumCommandPayloadBytes) {
            return Result<Uuid>::failure(transaction_error(
                ErrorCode::ResourceExhausted, "Command payload exceeds the configured one-megabyte limit."));
        }

        command_ids.push_back(Uuid::generate_v7());
        command_payloads.push_back(std::move(payload).value());
    }

    const Uuid transaction_id = Uuid::generate_v7();
    std::uint64_t sequence = 1;

    JournalEntry started{};
    started.transaction_id = transaction_id;
    started.event = JournalEvent::TransactionStarted;
    started.diagnostic_id = Uuid::generate_v7();
    const auto start_record = persist(std::move(started), sequence);
    if (!start_record) {
        return Result<Uuid>::failure(start_record.error());
    }

    std::size_t prepared_count = 0;
    for (std::size_t index = 0; index < commands.size(); ++index) {
        Result<void> prepared = Result<void>::success();
        try {
            prepared = commands[index]->prepare();
        } catch (...) {
            prepared = Result<void>::failure(command_exception("prepare"));
        }

        if (!prepared) {
            const auto rollback_result = rollback(
                transaction_id, commands, command_ids, prepared_count, sequence, prepared.error());
            return Result<Uuid>::failure(
                rollback_result ? prepared.error() : rollback_result.error());
        }

        ++prepared_count;

        Result<std::vector<std::uint8_t>> rollback_data =
            Result<std::vector<std::uint8_t>>::failure(transaction_error(
                ErrorCode::InternalError, "Rollback data serialization did not run."));
        try {
            rollback_data = commands[index]->serialize_rollback_data();
        } catch (...) {
            const Error serialization_error = command_exception("rollback-data serialization");
            const auto rollback_result = rollback(
                transaction_id, commands, command_ids, prepared_count, sequence, serialization_error);
            return Result<Uuid>::failure(
                rollback_result ? serialization_error : rollback_result.error());
        }
        if (!rollback_data) {
            const auto rollback_result = rollback(
                transaction_id, commands, command_ids, prepared_count, sequence, rollback_data.error());
            return Result<Uuid>::failure(
                rollback_result ? rollback_data.error() : rollback_result.error());
        }
        if (rollback_data.value().size() > kMaximumCommandPayloadBytes) {
            const Error size_error = transaction_error(
                ErrorCode::ResourceExhausted, "Command rollback data exceeds the one-megabyte limit.");
            const auto rollback_result = rollback(
                transaction_id, commands, command_ids, prepared_count, sequence, size_error);
            return Result<Uuid>::failure(rollback_result ? size_error : rollback_result.error());
        }

        JournalEntry entry{};
        entry.transaction_id = transaction_id;
        entry.command_id = command_ids[index];
        entry.command_type = std::string(commands[index]->command_type());
        entry.command_schema_version = commands[index]->schema_version();
        entry.event = JournalEvent::CommandPrepared;
        entry.diagnostic_id = Uuid::generate_v7();
        entry.command_payload = command_payloads[index];
        entry.rollback_data = std::move(rollback_data).value();
        const auto prepared_record = persist(std::move(entry), sequence);
        if (!prepared_record) {
            const auto rollback_result = rollback(
                transaction_id, commands, command_ids, prepared_count, sequence, prepared_record.error());
            return Result<Uuid>::failure(rollback_result ? prepared_record.error() : rollback_result.error());
        }
    }

    JournalEntry all_prepared{};
    all_prepared.transaction_id = transaction_id;
    all_prepared.event = JournalEvent::TransactionPrepared;
    all_prepared.diagnostic_id = Uuid::generate_v7();
    const auto prepared_record = persist(std::move(all_prepared), sequence);
    if (!prepared_record) {
        const auto rollback_result = rollback(
            transaction_id, commands, command_ids, prepared_count, sequence, prepared_record.error());
        return Result<Uuid>::failure(rollback_result ? prepared_record.error() : rollback_result.error());
    }

    for (std::size_t index = 0; index < commands.size(); ++index) {
        Result<void> applied = Result<void>::success();
        try {
            applied = commands[index]->execute();
        } catch (...) {
            applied = Result<void>::failure(command_exception("execute"));
        }

        if (!applied) {
            const auto rollback_result = rollback(
                transaction_id, commands, command_ids, prepared_count, sequence, applied.error());
            return Result<Uuid>::failure(rollback_result ? applied.error() : rollback_result.error());
        }

        JournalEntry entry{};
        entry.transaction_id = transaction_id;
        entry.command_id = command_ids[index];
        entry.command_type = std::string(commands[index]->command_type());
        entry.command_schema_version = commands[index]->schema_version();
        entry.event = JournalEvent::CommandApplied;
        entry.diagnostic_id = Uuid::generate_v7();
        const auto applied_record = persist(std::move(entry), sequence);
        if (!applied_record) {
            const auto rollback_result = rollback(
                transaction_id, commands, command_ids, prepared_count, sequence, applied_record.error());
            return Result<Uuid>::failure(rollback_result ? applied_record.error() : rollback_result.error());
        }
    }

    JournalEntry committed{};
    committed.transaction_id = transaction_id;
    committed.sequence = sequence;
    committed.event = JournalEvent::TransactionCommitted;
    committed.diagnostic_id = Uuid::generate_v7();

    // An append failure is known not to have committed the marker, so rollback is still safe.
    Result<void> commit_appended = Result<void>::success();
    try {
        commit_appended = journal_.append(committed);
    } catch (...) {
        commit_appended = Result<void>::failure(Error{
            ErrorCode::IoError, "core.transaction.journal", "Commit marker append threw an exception."});
    }
    if (!commit_appended) {
        const auto rollback_result = rollback(
            transaction_id, commands, command_ids, prepared_count, sequence, commit_appended.error());
        return Result<Uuid>::failure(
            rollback_result ? commit_appended.error() : rollback_result.error());
    }

    // Once appended, a failed flush leaves the commit marker's durability uncertain.
    // Rolling back now could contradict a marker that recovery later finds durable.
    ++sequence;
    Result<void> commit_flushed = Result<void>::success();
    try {
        commit_flushed = journal_.flush();
    } catch (...) {
        commit_flushed = Result<void>::failure(Error{
            ErrorCode::IoError, "core.transaction.journal", "Commit marker flush threw an exception."});
    }
    if (!commit_flushed) {
        {
            std::lock_guard lock(state_mutex_);
            indeterminate_ = true;
        }
        return Result<Uuid>::failure(Error{
            ErrorCode::IoError,
            "core.transaction.journal",
            "Commit marker was appended but its durability flush failed; outcome is indeterminate and recovery is required."});
    }

    return Result<Uuid>::success(transaction_id);
}

bool TransactionManager::is_active() const {
    std::lock_guard lock(state_mutex_);
    return active_;
}

bool TransactionManager::is_indeterminate() const {
    std::lock_guard lock(state_mutex_);
    return indeterminate_;
}

} // namespace forge::core
