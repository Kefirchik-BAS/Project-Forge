#pragma once

#include <forge/core/recovery_executor.hpp>
#include <forge/core/transaction.hpp>
#include <forge/engine_host/module_manager.hpp>
#include <forge/platform/host/file_transaction_journal.hpp>

#include <cstddef>
#include <cstdint>
#include <memory>
#include <vector>

namespace forge::engine_host {

/// Owns the durable transaction journal and Core transaction manager after startup recovery succeeds.
class EngineHost final {
public:
    /// Opens the project journal, completes safe recovery, and only then exposes a ready transaction manager. The filesystem capability must outlive the returned host.
    [[nodiscard]] static forge::core::Result<std::unique_ptr<EngineHost>> start(
        forge::platform::IFileSystem& filesystem,
        forge::platform::ProjectPath journal_path,
        const forge::core::RecoveryCommandRegistry& recovery_registry,
        std::uint64_t maximum_journal_bytes =
            forge::platform::host::FileTransactionJournal::kDefaultMaximumJournalBytes,
        std::size_t maximum_commands = 256,
        std::vector<std::unique_ptr<IEngineModule>> modules = {});

    /// Destroys the transaction manager before releasing the journal adapter.
    ~EngineHost();

    /// Returns the transaction manager after successful startup recovery.
    [[nodiscard]] forge::core::TransactionManager& transactions() noexcept;

    /// Returns the durable journal owned by this EngineHost instance.
    [[nodiscard]] forge::core::ITransactionJournal& journal() noexcept;

    /// Returns the module lifecycle manager after all supplied modules have started.
    [[nodiscard]] ModuleManager& modules() noexcept;

private:
    /// Constructs the ready host from an already opened and recovered journal.
    EngineHost(
        std::unique_ptr<forge::platform::host::FileTransactionJournal> journal,
        std::size_t maximum_commands);

    // Declaration order ensures the transaction manager is destroyed before its journal.
    std::unique_ptr<forge::platform::host::FileTransactionJournal> journal_;
    std::unique_ptr<forge::core::TransactionManager> transaction_manager_;
    ModuleManager module_manager_;
};

} // namespace forge::engine_host
