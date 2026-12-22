#include <forge/platform/host/file_transaction_journal.hpp>

#include <forge/core/journal_codec.hpp>
#include <forge/core/recovery.hpp>

#include <new>
#include <string>
#include <utility>

namespace forge::platform::host {
namespace {

using forge::core::Error;
using forge::core::ErrorCode;
using forge::core::JournalEvent;
using forge::core::Result;

/// Converts a Platform failure into the stable Core error vocabulary.
[[nodiscard]] Error map_platform_error(const PlatformError& error) {
    ErrorCode code = ErrorCode::IoError;
    switch (error.code) {
    case PlatformErrorCode::InvalidPath:
        code = ErrorCode::InvalidArgument;
        break;
    case PlatformErrorCode::NotFound:
        code = ErrorCode::NotFound;
        break;
    case PlatformErrorCode::AlreadyExists:
        code = ErrorCode::AlreadyExists;
        break;
    case PlatformErrorCode::OperationCancelled:
        code = ErrorCode::Cancelled;
        break;
    case PlatformErrorCode::Timeout:
        code = ErrorCode::Timeout;
        break;
    case PlatformErrorCode::UnsupportedCapability:
        code = ErrorCode::Unsupported;
        break;
    case PlatformErrorCode::ResourceExhausted:
        code = ErrorCode::ResourceExhausted;
        break;
    case PlatformErrorCode::InvalidState:
        code = ErrorCode::InvalidState;
        break;
    case PlatformErrorCode::AccessDenied:
    case PlatformErrorCode::SharingViolation:
    case PlatformErrorCode::DeviceUnavailable:
    case PlatformErrorCode::IoError:
        code = ErrorCode::IoError;
        break;
    }
    return Error{code, "platform.transaction_journal", error.message};
}

/// Creates a stable Core error for invalid journal lifecycle or adapter state.
[[nodiscard]] Error journal_error(const ErrorCode code, const std::string& message) {
    return Error{code, "platform.transaction_journal", message};
}

/// Reports whether an event permanently closes the transaction's journal history.
[[nodiscard]] bool is_terminal_event(const JournalEvent event) noexcept {
    return event == JournalEvent::TransactionCommitted ||
           event == JournalEvent::TransactionRolledBack ||
           event == JournalEvent::TransactionRollbackFailed;
}

} // namespace

FileTransactionJournal::FileTransactionJournal(
    IFileSystem& filesystem,
    ProjectPath path,
    const std::uint64_t max_file_bytes)
    : filesystem_(filesystem),
      path_(std::move(path)),
      max_file_bytes_(max_file_bytes) {}

Result<std::unique_ptr<FileTransactionJournal>> FileTransactionJournal::open(
    IFileSystem& filesystem,
    ProjectPath path,
    const std::uint64_t max_file_bytes) {
    if (max_file_bytes == 0) {
        return Result<std::unique_ptr<FileTransactionJournal>>::failure(
            journal_error(ErrorCode::InvalidArgument, "The journal file size limit must be non-zero."));
    }

    try {
        auto journal = std::unique_ptr<FileTransactionJournal>(
            new FileTransactionJournal(filesystem, std::move(path), max_file_bytes));
        const auto initialized = journal->initialize();
        if (!initialized) {
            return Result<std::unique_ptr<FileTransactionJournal>>::failure(initialized.error());
        }
        return Result<std::unique_ptr<FileTransactionJournal>>::success(std::move(journal));
    } catch (const std::bad_alloc&) {
        return Result<std::unique_ptr<FileTransactionJournal>>::failure(
            journal_error(ErrorCode::OutOfMemory, "Unable to allocate the file-backed journal adapter."));
    } catch (...) {
        return Result<std::unique_ptr<FileTransactionJournal>>::failure(
            journal_error(ErrorCode::InternalError, "Unexpected failure while opening the file-backed journal."));
    }
}

Result<void> FileTransactionJournal::initialize() {
    const auto present = filesystem_.exists(path_);
    if (!present) {
        return Result<void>::failure(map_platform_error(present.error()));
    }
    if (!present.value()) {
        return Result<void>::success();
    }

    const auto bytes = filesystem_.read_file(path_, max_file_bytes_);
    if (!bytes) {
        return Result<void>::failure(map_platform_error(bytes.error()));
    }

    auto decoded = forge::core::decode_journal_stream(bytes.value());
    if (!decoded) {
        return Result<void>::failure(decoded.error());
    }
    if (decoded.value().has_truncated_tail) {
        return Result<void>::failure(journal_error(
            ErrorCode::IoError,
            "The journal ends with a torn record; it must be inspected before any further append."));
    }

    const auto recovery = forge::core::build_recovery_plan(decoded.value().entries);
    if (!recovery) {
        return Result<void>::failure(recovery.error());
    }
    for (const auto& transaction : recovery.value()) {
        const std::string key = transaction.transaction_id.to_string();
        if (transaction.disposition == forge::core::RecoveryDisposition::RequiresRollback) {
            recovery_required_ = true;
            recovery_only_transactions_.insert(key);
            active_transactions_.insert(key);
        } else if (transaction.disposition == forge::core::RecoveryDisposition::RequiresInspection) {
            recovery_required_ = true;
            inspection_transactions_.insert(key);
        } else if (transaction.disposition == forge::core::RecoveryDisposition::Committed ||
                   transaction.disposition == forge::core::RecoveryDisposition::RolledBack) {
            terminal_transactions_.insert(key);
        }
    }

    persisted_bytes_ = static_cast<std::uint64_t>(bytes.value().size());
    for (const auto& entry : decoded.value().entries) {
        const std::string key = entry.transaction_id.to_string();
        last_sequences_[key] = entry.sequence;
        if (is_terminal_event(entry.event)) {
            terminal_transactions_.insert(key);
        }
    }
    return Result<void>::success();
}

Result<void> FileTransactionJournal::append(const forge::core::JournalEntry& entry) {
    std::lock_guard lock(mutex_);
    if (poisoned_) {
        return Result<void>::failure(journal_error(
            ErrorCode::InvalidState,
            "The journal adapter is poisoned after an uncertain storage failure and must be reopened."));
    }
    try {
        auto encoded = forge::core::encode_journal_entry(entry);
        if (!encoded) {
            return Result<void>::failure(encoded.error());
        }

        const std::string key = entry.transaction_id.to_string();
        const auto previous = last_sequences_.find(key);
        const bool is_new_transaction = previous == last_sequences_.end();
        bool sequence_gap = false;
        if (previous == last_sequences_.end()) {
            if (recovery_required_) {
                return Result<void>::failure(journal_error(
                    ErrorCode::InvalidState,
                    "New transactions are blocked until all unresolved journal histories are recovered."));
            }
            if (entry.sequence != 1 || entry.event != JournalEvent::TransactionStarted) {
                return Result<void>::failure(journal_error(
                    ErrorCode::InvalidState,
                    "A new transaction must begin with TransactionStarted at sequence one."));
            }
            if (!active_transactions_.empty()) {
                return Result<void>::failure(journal_error(
                    ErrorCode::InvalidState,
                    "A new transaction cannot start while another transaction is unfinished."));
            }
        } else {
            if (inspection_transactions_.contains(key)) {
                return Result<void>::failure(journal_error(
                    ErrorCode::InvalidState,
                    "This transaction requires manual inspection and cannot be modified automatically."));
            }
            if (recovery_only_transactions_.contains(key) &&
                entry.event != JournalEvent::TransactionRollingBack &&
                entry.event != JournalEvent::CommandRolledBack &&
                entry.event != JournalEvent::CommandRollbackFailed &&
                entry.event != JournalEvent::TransactionRolledBack &&
                entry.event != JournalEvent::TransactionRollbackFailed) {
                return Result<void>::failure(journal_error(
                    ErrorCode::InvalidState,
                    "An interrupted transaction may only receive recovery rollback records."));
            }
            if (terminal_transactions_.contains(key) || !active_transactions_.contains(key) ||
                entry.sequence <= previous->second) {
                return Result<void>::failure(journal_error(
                    ErrorCode::InvalidState,
                    "The transaction is terminal, inactive or its journal sequence is not increasing."));
            }
            sequence_gap = previous->second != UINT64_MAX &&
                           entry.sequence != previous->second + 1U;
        }

        const std::uint64_t pending_size = static_cast<std::uint64_t>(pending_bytes_.size());
        const std::uint64_t encoded_size = static_cast<std::uint64_t>(encoded.value().size());
        if (persisted_bytes_ > max_file_bytes_ ||
            pending_size > max_file_bytes_ - persisted_bytes_ ||
            encoded_size > max_file_bytes_ - persisted_bytes_ - pending_size) {
            return Result<void>::failure(journal_error(
                ErrorCode::ResourceExhausted, "Appending this record would exceed the journal size limit."));
        }

        pending_bytes_.insert(
            pending_bytes_.end(), encoded.value().begin(), encoded.value().end());
        last_sequences_[key] = entry.sequence;
        if (is_new_transaction) {
            active_transactions_.insert(key);
        }
        if (is_terminal_event(entry.event)) {
            terminal_transactions_.insert(key);
            active_transactions_.erase(key);
            recovery_only_transactions_.erase(key);
            if (entry.event == JournalEvent::TransactionRollbackFailed) {
                inspection_transactions_.insert(key);
            }
            recovery_required_ = !recovery_only_transactions_.empty() ||
                                 !inspection_transactions_.empty();
        }
        if (sequence_gap) {
            recovery_required_ = true;
            inspection_transactions_.insert(key);
        }
        return Result<void>::success();
    } catch (const std::bad_alloc&) {
        poisoned_ = true;
        return Result<void>::failure(
            journal_error(ErrorCode::OutOfMemory, "Unable to stage the journal record safely."));
    } catch (...) {
        poisoned_ = true;
        return Result<void>::failure(
            journal_error(ErrorCode::InternalError, "Unexpected failure while staging a journal record."));
    }
}

Result<void> FileTransactionJournal::flush() {
    std::lock_guard lock(mutex_);
    if (poisoned_) {
        return Result<void>::failure(journal_error(
            ErrorCode::InvalidState,
            "The journal adapter is poisoned after an uncertain storage failure and must be reopened."));
    }
    if (pending_bytes_.empty()) {
        return Result<void>::success();
    }

    try {
        const auto persisted = filesystem_.append_file_durable(path_, pending_bytes_, max_file_bytes_);
        if (!persisted) {
            // Durable append may have written some or all bytes before reporting a flush failure.
            // Never retry or append behind a potentially torn tail in this process.
            poisoned_ = true;
            pending_bytes_.clear();
            return Result<void>::failure(map_platform_error(persisted.error()));
        }

        persisted_bytes_ += static_cast<std::uint64_t>(pending_bytes_.size());
        pending_bytes_.clear();
        return Result<void>::success();
    } catch (...) {
        // An exception has the same uncertain-write semantics as a failed durable append.
        poisoned_ = true;
        pending_bytes_.clear();
        return Result<void>::failure(journal_error(
            ErrorCode::IoError, "The filesystem threw while durably appending the journal."));
    }
}

Result<std::vector<forge::core::JournalEntry>> FileTransactionJournal::read_all() const {
    std::lock_guard lock(mutex_);
    if (poisoned_ || !pending_bytes_.empty()) {
        return Result<std::vector<forge::core::JournalEntry>>::failure(journal_error(
            ErrorCode::InvalidState,
            "The journal cannot be read while writes are staged or storage state is uncertain."));
    }
    try {
    const auto present = filesystem_.exists(path_);
    if (!present) {
        return Result<std::vector<forge::core::JournalEntry>>::failure(map_platform_error(present.error()));
    }
    if (!present.value()) {
        if (persisted_bytes_ == 0) {
            return Result<std::vector<forge::core::JournalEntry>>::success({});
        }
        return Result<std::vector<forge::core::JournalEntry>>::failure(
            journal_error(ErrorCode::NotFound, "The previously opened journal file is no longer present."));
    }

    const auto bytes = filesystem_.read_file(path_, max_file_bytes_);
    if (!bytes) {
        return Result<std::vector<forge::core::JournalEntry>>::failure(map_platform_error(bytes.error()));
    }
    if (static_cast<std::uint64_t>(bytes.value().size()) != persisted_bytes_) {
        return Result<std::vector<forge::core::JournalEntry>>::failure(journal_error(
            ErrorCode::InvalidState,
            "The journal file size changed outside this adapter; exclusive writer ownership is required."));
    }

    auto decoded = forge::core::decode_journal_stream(bytes.value());
    if (!decoded) {
        return Result<std::vector<forge::core::JournalEntry>>::failure(decoded.error());
    }
    if (decoded.value().has_truncated_tail) {
        return Result<std::vector<forge::core::JournalEntry>>::failure(journal_error(
            ErrorCode::IoError, "The journal contains a torn trailing record and requires inspection."));
    }
    const auto recovery = forge::core::build_recovery_plan(decoded.value().entries);
    if (!recovery) {
        return Result<std::vector<forge::core::JournalEntry>>::failure(recovery.error());
    }
    return Result<std::vector<forge::core::JournalEntry>>::success(std::move(decoded.value().entries));
    } catch (const std::bad_alloc&) {
        return Result<std::vector<forge::core::JournalEntry>>::failure(
            journal_error(ErrorCode::OutOfMemory, "Unable to allocate while reading the transaction journal."));
    } catch (...) {
        return Result<std::vector<forge::core::JournalEntry>>::failure(
            journal_error(ErrorCode::IoError, "The filesystem threw while reading the transaction journal."));
    }
}

} // namespace forge::platform::host
