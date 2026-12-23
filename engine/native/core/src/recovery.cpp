#include <forge/core/recovery.hpp>

#include <string_view>
#include <unordered_map>
#include <utility>

namespace forge::core {
namespace {

/// Returns a typed journal-state error for an impossible or contradictory transaction history.
[[nodiscard]] Error invalid_history(const std::string_view message) {
    return Error{ErrorCode::IoError, "core.transaction.recovery", std::string(message)};
}

/// Identifies a command within one transaction using its canonical UUID text.
[[nodiscard]] std::string command_key(const Uuid& command_id) {
    return command_id.to_string();
}

/// Checks that transaction-level records do not accidentally carry command-owned data.
[[nodiscard]] bool has_no_command_data(const JournalEntry& entry) noexcept {
    return entry.command_id.is_nil() && entry.command_type.empty() &&
           entry.command_schema_version == 0 && entry.command_payload.empty() &&
           entry.rollback_data.empty();
}

/// Checks the common stable identity fields required by command-level records.
[[nodiscard]] bool has_command_identity(const JournalEntry& entry) noexcept {
    return !entry.command_id.is_nil() && !entry.command_type.empty() &&
           entry.command_type.size() <= 128 && entry.command_schema_version != 0 &&
           entry.command_payload.size() <= kMaximumCommandPayloadBytes &&
           entry.rollback_data.size() <= kMaximumCommandPayloadBytes;
}

struct WorkingTransaction {
    RecoveryTransaction result;
    std::unordered_map<std::string, std::size_t> command_indices;
    bool prepared_phase{false};
    bool rolling_back{false};
    bool terminal{false};
    bool requires_inspection{false};
};

} // namespace

Result<std::vector<RecoveryTransaction>> build_recovery_plan(
    const std::vector<JournalEntry>& entries) {
    std::vector<WorkingTransaction> transactions;
    std::unordered_map<std::string, std::size_t> transaction_indices;

    for (const JournalEntry& entry : entries) {
        if (entry.transaction_id.is_nil() || entry.sequence == 0) {
            return Result<std::vector<RecoveryTransaction>>::failure(
                invalid_history("Journal record has a nil transaction UUID or zero sequence."));
        }

        const std::string transaction_key = entry.transaction_id.to_string();
        auto transaction_position = transaction_indices.find(transaction_key);
        if (transaction_position == transaction_indices.end()) {
            if (entry.event != JournalEvent::TransactionStarted || entry.sequence != 1 ||
                !has_no_command_data(entry)) {
                return Result<std::vector<RecoveryTransaction>>::failure(
                    invalid_history("A transaction must begin with a clean TransactionStarted record at sequence one."));
            }

            WorkingTransaction working{};
            working.result.transaction_id = entry.transaction_id;
            working.result.last_sequence = 1;
            const std::size_t new_index = transactions.size();
            transactions.push_back(std::move(working));
            transaction_indices.emplace(transaction_key, new_index);
            continue;
        }

        WorkingTransaction& working = transactions[transaction_position->second];
        if (working.terminal || entry.sequence <= working.result.last_sequence) {
            return Result<std::vector<RecoveryTransaction>>::failure(
                invalid_history("Journal transaction contains a terminal-state append or non-increasing sequence."));
        }
        // A missing sequence can follow an uncertain durability flush. Preserve the history,
        // but never permit automatic recovery when an intermediate record may be absent.
        if (entry.sequence != working.result.last_sequence + 1U) {
            working.requires_inspection = true;
        }
        working.result.last_sequence = entry.sequence;

        const auto find_command = [&working, &entry]() -> RecoveryCommand* {
            const auto found = working.command_indices.find(command_key(entry.command_id));
            if (found == working.command_indices.end()) {
                return nullptr;
            }
            return &working.result.commands[found->second];
        };

        switch (entry.event) {
        case JournalEvent::TransactionStarted:
            return Result<std::vector<RecoveryTransaction>>::failure(
                invalid_history("TransactionStarted may appear only once at sequence one."));

        case JournalEvent::CommandPrepared: {
            if (working.prepared_phase || working.rolling_back || !has_command_identity(entry)) {
                return Result<std::vector<RecoveryTransaction>>::failure(
                    invalid_history("CommandPrepared is invalid in the current transaction phase."));
            }
            const std::string key = command_key(entry.command_id);
            if (working.command_indices.contains(key)) {
                return Result<std::vector<RecoveryTransaction>>::failure(
                    invalid_history("A command UUID is prepared more than once in one transaction."));
            }
            RecoveryCommand command{};
            command.command_id = entry.command_id;
            command.command_type = entry.command_type;
            command.schema_version = entry.command_schema_version;
            command.command_payload = entry.command_payload;
            command.rollback_data = entry.rollback_data;
            working.command_indices.emplace(key, working.result.commands.size());
            working.result.commands.push_back(std::move(command));
            break;
        }

        case JournalEvent::TransactionPrepared:
            if (working.prepared_phase || working.rolling_back || working.result.commands.empty() ||
                !has_no_command_data(entry)) {
                return Result<std::vector<RecoveryTransaction>>::failure(
                    invalid_history("TransactionPrepared is invalid or has no prepared commands."));
            }
            working.prepared_phase = true;
            break;

        case JournalEvent::CommandApplied: {
            if (!working.prepared_phase || working.rolling_back || !has_command_identity(entry) ||
                !entry.command_payload.empty() || !entry.rollback_data.empty()) {
                return Result<std::vector<RecoveryTransaction>>::failure(
                    invalid_history("CommandApplied is invalid in the current transaction phase."));
            }
            for (const RecoveryCommand& prior : working.result.commands) {
                if (prior.command_id == entry.command_id) {
                    break;
                }
                if (!prior.applied) {
                    return Result<std::vector<RecoveryTransaction>>::failure(
                        invalid_history("CommandApplied records must follow the original command preparation order."));
                }
            }
            RecoveryCommand* command = find_command();
            if (command == nullptr || command->applied ||
                command->command_type != entry.command_type ||
                command->schema_version != entry.command_schema_version) {
                return Result<std::vector<RecoveryTransaction>>::failure(
                    invalid_history("CommandApplied does not match one unique prepared command."));
            }
            command->applied = true;
            break;
        }

        case JournalEvent::TransactionCommitted: {
            if (!working.prepared_phase || working.rolling_back || !has_no_command_data(entry)) {
                return Result<std::vector<RecoveryTransaction>>::failure(
                    invalid_history("TransactionCommitted is invalid in the current phase."));
            }
            for (const RecoveryCommand& command : working.result.commands) {
                if (!command.applied) {
                    return Result<std::vector<RecoveryTransaction>>::failure(
                        invalid_history("TransactionCommitted is missing an applied command record."));
                }
            }
            working.result.disposition = RecoveryDisposition::Committed;
            working.terminal = true;
            break;
        }

        case JournalEvent::TransactionRollingBack:
            if (working.rolling_back || !has_no_command_data(entry)) {
                return Result<std::vector<RecoveryTransaction>>::failure(
                    invalid_history("TransactionRollingBack is duplicated or carries command data."));
            }
            working.rolling_back = true;
            working.result.rollback_started = true;
            break;

        case JournalEvent::CommandRolledBack:
        case JournalEvent::CommandRollbackFailed: {
            if (!has_command_identity(entry) || !entry.command_payload.empty() ||
                !entry.rollback_data.empty()) {
                return Result<std::vector<RecoveryTransaction>>::failure(
                    invalid_history("Rollback command record has invalid identity or unexpected payload data."));
            }
            if (!working.rolling_back) {
                // A failed append/flush of TransactionRollingBack can leave valid rollback records without its marker.
                working.rolling_back = true;
                working.result.rollback_started = true;
                working.requires_inspection = true;
            }
            RecoveryCommand* command = find_command();
            if (command == nullptr) {
                // A prepare record may be absent when its append failed atomically or rollback-data
                // serialization failed after in-memory preparation. Such history is never auto-replayed.
                RecoveryCommand unjournaled_command{};
                unjournaled_command.command_id = entry.command_id;
                unjournaled_command.command_type = entry.command_type;
                unjournaled_command.schema_version = entry.command_schema_version;
                unjournaled_command.rollback_recorded = true;
                unjournaled_command.rollback_failed =
                    entry.event == JournalEvent::CommandRollbackFailed;
                working.command_indices.emplace(
                    command_key(entry.command_id), working.result.commands.size());
                working.result.commands.push_back(std::move(unjournaled_command));
                working.requires_inspection = true;
                command = &working.result.commands.back();
            } else {
                if (command->rollback_recorded ||
                    command->command_type != entry.command_type ||
                    command->schema_version != entry.command_schema_version) {
                    return Result<std::vector<RecoveryTransaction>>::failure(
                        invalid_history("Rollback record does not match one unique prepared command."));
                }
                for (auto prior = working.result.commands.rbegin();
                     prior != working.result.commands.rend(); ++prior) {
                    if (prior->rollback_recorded) {
                        continue;
                    }
                    if (prior->command_id != entry.command_id) {
                        return Result<std::vector<RecoveryTransaction>>::failure(
                            invalid_history("Command rollback records must follow reverse preparation order."));
                    }
                    break;
                }
                command->rollback_recorded = true;
                command->rollback_failed = entry.event == JournalEvent::CommandRollbackFailed;
            }
            if (command->rollback_failed) {
                working.requires_inspection = true;
                working.result.failure_code = entry.error_code;
            }
            break;
        }

        case JournalEvent::TransactionRolledBack:
            if (!working.rolling_back || !has_no_command_data(entry)) {
                return Result<std::vector<RecoveryTransaction>>::failure(
                    invalid_history("TransactionRolledBack requires a rollback phase."));
            }
            for (const RecoveryCommand& command : working.result.commands) {
                if (!command.rollback_recorded || command.rollback_failed) {
                    return Result<std::vector<RecoveryTransaction>>::failure(
                        invalid_history("TransactionRolledBack is missing a successful command rollback record."));
                }
            }
            working.result.disposition = RecoveryDisposition::RolledBack;
            working.terminal = true;
            break;

        case JournalEvent::TransactionRollbackFailed:
            if (!has_no_command_data(entry)) {
                return Result<std::vector<RecoveryTransaction>>::failure(
                    invalid_history("TransactionRollbackFailed must be a transaction-level record."));
            }
            working.result.disposition = RecoveryDisposition::RequiresInspection;
            working.result.failure_code = entry.error_code;
            working.requires_inspection = true;
            working.terminal = true;
            break;
        }
    }

    std::vector<RecoveryTransaction> plan;
    plan.reserve(transactions.size());
    for (WorkingTransaction& working : transactions) {
        if (!working.terminal) {
            working.result.disposition = working.requires_inspection
                ? RecoveryDisposition::RequiresInspection
                : RecoveryDisposition::RequiresRollback;
        } else if (working.requires_inspection) {
            working.result.disposition = RecoveryDisposition::RequiresInspection;
        }
        plan.push_back(std::move(working.result));
    }

    return Result<std::vector<RecoveryTransaction>>::success(std::move(plan));
}

} // namespace forge::core
