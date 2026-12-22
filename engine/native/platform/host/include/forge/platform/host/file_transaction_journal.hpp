#pragma once

#include <forge/core/transaction.hpp>
#include <forge/platform/filesystem.hpp>

#include <cstdint>
#include <memory>
#include <mutex>
#include <string>
#include <unordered_map>
#include <unordered_set>
#include <vector>

namespace forge::platform::host {

/// Adapts the root-scoped Platform filesystem to Core's append/flush transaction journal contract.
/// The filesystem capability must outlive this adapter. Use one adapter instance as the exclusive writer for a journal path; this class does not coordinate separate instances or processes.
class FileTransactionJournal final : public forge::core::ITransactionJournal {
public:
    /// Sets the default maximum encoded journal size to 64 MiB.
    static constexpr std::uint64_t kDefaultMaximumJournalBytes = 64ULL * 1024ULL * 1024ULL;

    /// Opens and validates an existing journal, or prepares a new journal at the supplied project path.
    [[nodiscard]] static forge::core::Result<std::unique_ptr<FileTransactionJournal>> open(
        IFileSystem& filesystem,
        ProjectPath path,
        std::uint64_t max_file_bytes = kDefaultMaximumJournalBytes);

    /// Appends one validated record to the bounded in-memory staging buffer.
    [[nodiscard]] forge::core::Result<void> append(
        const forge::core::JournalEntry& entry) override;

    /// Persists all staged records through the filesystem's durable append boundary.
    [[nodiscard]] forge::core::Result<void> flush() override;

    /// Reads and validates the durable journal in append order; staged or poisoned journals are rejected.
    [[nodiscard]] forge::core::Result<std::vector<forge::core::JournalEntry>> read_all() const override;

private:
    /// Constructs the adapter after its path and size limit have been supplied.
    FileTransactionJournal(IFileSystem& filesystem, ProjectPath path, std::uint64_t max_file_bytes);

    /// Loads existing bytes, validates the FJNL stream and reconstructs sequence/terminal tracking.
    [[nodiscard]] forge::core::Result<void> initialize();

    IFileSystem& filesystem_;
    ProjectPath path_;
    const std::uint64_t max_file_bytes_;
    mutable std::mutex mutex_;
    std::uint64_t persisted_bytes_{0};
    std::vector<std::uint8_t> pending_bytes_;
    std::unordered_map<std::string, std::uint64_t> last_sequences_;
    std::unordered_set<std::string> terminal_transactions_;
    std::unordered_set<std::string> active_transactions_;
    std::unordered_set<std::string> recovery_only_transactions_;
    std::unordered_set<std::string> inspection_transactions_;
    bool poisoned_{false};
    bool recovery_required_{false};
};

} // namespace forge::platform::host
