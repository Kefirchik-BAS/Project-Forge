#include <forge/core/recovery_executor.hpp>

#include <limits>
#include <new>
#include <string>
#include <utility>

namespace forge::core {
namespace {

/// Creates a stable typed error for recovery registry and execution failures.
[[nodiscard]] Error recovery_execution_error(
    const ErrorCode code,
    const std::string& message) {
    return Error{code, "core.transaction.recovery_executor", message};
}

/// Appends and durably flushes one recovery record before the executor advances.
[[nodiscard]] Result<void> persist_recovery_record(
    ITransactionJournal& journal,
    JournalEntry entry) {
    try {
        const auto appended = journal.append(entry);
        if (!appended) {
            return Result<void>::failure(appended.error());
        }
        const auto flushed = journal.flush();
        if (!flushed) {
            return Result<void>::failure(flushed.error());
        }
    } catch (...) {
        return Result<void>::failure(recovery_execution_error(
            ErrorCode::IoError, "The transaction journal threw while persisting a recovery record."));
    }
    return Result<void>::success();
}

/// Creates a recovery journal entry with a fresh diagnostic correlation identifier.
[[nodiscard]] JournalEntry recovery_record(
    const Uuid& transaction_id,
    const std::uint64_t sequence,
    const JournalEvent event,
    const ErrorCode error_code = ErrorCode::InternalError) {
    JournalEntry entry{};
    entry.transaction_id = transaction_id;
    entry.sequence = sequence;
    entry.event = event;
    entry.diagnostic_id = Uuid::generate_v7();
    entry.error_code = error_code;
    return entry;
}

} // namespace

Result<void> RecoveryCommandRegistry::register_factory(
    std::shared_ptr<const IRecoveryCommandFactory> factory) {
    if (!factory || factory->command_type().empty() ||
        factory->command_type().size() > 128 || factory->schema_version() == 0) {
        return Result<void>::failure(recovery_execution_error(
            ErrorCode::InvalidArgument, "Recovery factory identity or schema version is invalid."));
    }

    std::lock_guard lock(mutex_);
    for (const auto& registered : factories_) {
        if (registered->command_type() == factory->command_type() &&
            registered->schema_version() == factory->schema_version()) {
            return Result<void>::failure(recovery_execution_error(
                ErrorCode::AlreadyExists, "A recovery factory is already registered for this type and schema version."));
        }
    }

    try {
        factories_.push_back(std::move(factory));
    } catch (const std::bad_alloc&) {
        return Result<void>::failure(recovery_execution_error(
            ErrorCode::OutOfMemory, "Unable to register the recovery command factory."));
    }
    return Result<void>::success();
}

std::shared_ptr<const IRecoveryCommandFactory> RecoveryCommandRegistry::find(
    const std::string_view command_type,
    const std::uint32_t schema_version) const {
    std::lock_guard lock(mutex_);
    for (const auto& factory : factories_) {
        if (factory->command_type() == command_type &&
            factory->schema_version() == schema_version) {
            return factory;
        }
    }
    return {};
}

Result<void> RecoveryExecutor::recover(
    ITransactionJournal& journal,
    const RecoveryCommandRegistry& registry) {
    Result<std::vector<JournalEntry>> read = Result<std::vector<JournalEntry>>::failure(
        recovery_execution_error(ErrorCode::InternalError, "Journal read did not run."));
    try {
        read = journal.read_all();
    } catch (...) {
        return Result<void>::failure(recovery_execution_error(
            ErrorCode::IoError, "The transaction journal threw while reading recovery history."));
    }
    if (!read) {
        return Result<void>::failure(read.error());
    }

    auto plan = build_recovery_plan(read.value());
    if (!plan) {
        return Result<void>::failure(plan.error());
    }

    // Preflight the complete journal before performing any external rollback side effects.
    for (const RecoveryTransaction& transaction : plan.value()) {
        if (transaction.disposition == RecoveryDisposition::RequiresInspection) {
            return Result<void>::failure(recovery_execution_error(
                ErrorCode::InvalidState,
                "At least one transaction history requires manual inspection; automatic recovery was not started."));
        }
    }

    for (const RecoveryTransaction& transaction : plan.value()) {
        if (transaction.disposition == RecoveryDisposition::Committed ||
            transaction.disposition == RecoveryDisposition::RolledBack) {
            continue;
        }
        if (transaction.disposition != RecoveryDisposition::RequiresRollback) {
            return Result<void>::failure(recovery_execution_error(
                ErrorCode::InvalidState, "The recovery planner returned an unsupported transaction disposition."));
        }

        std::uint64_t records_needed = 1U; // Terminal transaction outcome.
        if (!transaction.rollback_started) {
            ++records_needed;
        }
        for (const RecoveryCommand& command : transaction.commands) {
            if (!command.rollback_recorded) {
                ++records_needed;
            }
        }
        if (transaction.last_sequence >
            std::numeric_limits<std::uint64_t>::max() - records_needed) {
            return Result<void>::failure(recovery_execution_error(
                ErrorCode::ResourceExhausted, "The transaction journal has insufficient sequence space for recovery."));
        }
        std::uint64_t sequence = transaction.last_sequence + 1U;
        std::uint64_t remaining_records = records_needed;

        if (!transaction.rollback_started) {
            const auto marker = persist_recovery_record(
                journal,
                recovery_record(
                    transaction.transaction_id, sequence, JournalEvent::TransactionRollingBack));
            if (!marker) {
                return marker;
            }
            --remaining_records;
            if (remaining_records > 0) {
                ++sequence;
            }
        }

        bool rollback_failed = false;
        Error first_rollback_error{};
        for (auto command = transaction.commands.rbegin();
             command != transaction.commands.rend(); ++command) {
            if (command->rollback_recorded) {
                continue;
            }

            Error command_error{};
            bool command_rolled_back = false;
            const auto factory = registry.find(command->command_type, command->schema_version);
            if (!factory) {
                command_error = recovery_execution_error(
                    ErrorCode::Unsupported,
                    "No recovery factory is registered for command type '" +
                        command->command_type + "' schema " +
                        std::to_string(command->schema_version) + ".");
            } else {
                Result<std::unique_ptr<IRecoveryCommand>> instance =
                    Result<std::unique_ptr<IRecoveryCommand>>::failure(
                        recovery_execution_error(ErrorCode::InternalError, "Recovery factory did not run."));
                try {
                    instance = factory->create();
                } catch (...) {
                    instance = Result<std::unique_ptr<IRecoveryCommand>>::failure(
                        recovery_execution_error(ErrorCode::InternalError, "Recovery factory threw an exception."));
                }

                if (!instance) {
                    command_error = instance.error();
                } else if (!instance.value()) {
                    command_error = recovery_execution_error(
                        ErrorCode::InternalError, "Recovery factory returned a null command instance.");
                } else {
                    Result<void> restored = Result<void>::success();
                    try {
                        restored = instance.value()->restore(
                            command->command_payload, command->rollback_data);
                    } catch (...) {
                        restored = Result<void>::failure(recovery_execution_error(
                            ErrorCode::InternalError, "Recovery command threw while restoring its payload."));
                    }
                    if (!restored) {
                        command_error = restored.error();
                    } else {
                        const auto rolled_back = instance.value()->rollback();
                        if (!rolled_back) {
                            command_error = rolled_back.error();
                        } else {
                            command_rolled_back = true;
                        }
                    }
                }
            }

            const JournalEvent event = command_rolled_back
                ? JournalEvent::CommandRolledBack
                : JournalEvent::CommandRollbackFailed;
            JournalEntry record = recovery_record(
                transaction.transaction_id,
                sequence,
                event,
                command_rolled_back ? ErrorCode::InternalError : command_error.code);
            record.command_id = command->command_id;
            record.command_type = command->command_type;
            record.command_schema_version = command->schema_version;
            const auto persisted = persist_recovery_record(journal, std::move(record));
            if (!persisted) {
                // A rollback may have completed before its result became durable. The command's
                // recovery rollback contract therefore requires idempotence across retries.
                return persisted;
            }
            --remaining_records;
            if (remaining_records > 0) {
                ++sequence;
            }

            if (!command_rolled_back) {
                if (!rollback_failed) {
                    first_rollback_error = command_error;
                }
                rollback_failed = true;
            }
        }

        const JournalEvent terminal_event = rollback_failed
            ? JournalEvent::TransactionRollbackFailed
            : JournalEvent::TransactionRolledBack;
        const ErrorCode terminal_error = rollback_failed
            ? first_rollback_error.code
            : ErrorCode::InternalError;
        const auto terminal = persist_recovery_record(
            journal,
            recovery_record(transaction.transaction_id, sequence, terminal_event, terminal_error));
        if (!terminal) {
            return terminal;
        }

        if (rollback_failed) {
            return Result<void>::failure(recovery_execution_error(
                first_rollback_error.code,
                "Recovery completed with one or more failed command rollbacks; manual inspection is required."));
        }
    }

    return Result<void>::success();
}

} // namespace forge::core
