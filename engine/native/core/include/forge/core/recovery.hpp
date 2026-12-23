#pragma once

#include <forge/core/transaction.hpp>

#include <cstdint>
#include <string>
#include <vector>

namespace forge::core {

/// Describes what startup recovery must do with one transaction reconstructed from its journal.
enum class RecoveryDisposition : std::uint8_t {
    Committed,
    RolledBack,
    RequiresRollback,
    RequiresInspection
};

/// Retains the serialized operation and rollback material needed by a registered recovery handler.
struct RecoveryCommand {
    Uuid command_id{Uuid::nil()};
    std::string command_type;
    std::uint32_t schema_version{0};
    std::vector<std::uint8_t> command_payload;
    std::vector<std::uint8_t> rollback_data;
    bool applied{false};
    bool rollback_recorded{false};
    bool rollback_failed{false};
};

/// Describes one transaction's verified journal state without executing recovery side effects.
struct RecoveryTransaction {
    Uuid transaction_id{Uuid::nil()};
    RecoveryDisposition disposition{RecoveryDisposition::RequiresRollback};
    std::uint64_t last_sequence{0};
    bool rollback_started{false};
    ErrorCode failure_code{ErrorCode::InternalError};
    std::vector<RecoveryCommand> commands;
};

/// Builds a validated recovery plan from complete journal records in append order.
[[nodiscard]] Result<std::vector<RecoveryTransaction>> build_recovery_plan(
    const std::vector<JournalEntry>& entries);

} // namespace forge::core
