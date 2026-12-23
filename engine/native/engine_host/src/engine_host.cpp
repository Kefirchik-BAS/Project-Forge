#include <forge/engine_host/engine_host.hpp>

#include <new>
#include <utility>

namespace forge::engine_host {

EngineHost::EngineHost(
    std::unique_ptr<forge::platform::host::FileTransactionJournal> journal,
    const std::size_t maximum_commands)
    : journal_(std::move(journal)),
      transaction_manager_(std::make_unique<forge::core::TransactionManager>(
          *journal_, maximum_commands)) {}

EngineHost::~EngineHost() = default;

forge::core::Result<std::unique_ptr<EngineHost>> EngineHost::start(
    forge::platform::IFileSystem& filesystem,
    forge::platform::ProjectPath journal_path,
    const forge::core::RecoveryCommandRegistry& recovery_registry,
    const std::uint64_t maximum_journal_bytes,
    const std::size_t maximum_commands,
    std::vector<std::unique_ptr<IEngineModule>> modules) {
    auto journal = forge::platform::host::FileTransactionJournal::open(
        filesystem, std::move(journal_path), maximum_journal_bytes);
    if (!journal) {
        return forge::core::Result<std::unique_ptr<EngineHost>>::failure(journal.error());
    }

    // Startup is not considered successful until all recoverable transactions have been rolled back.
    try {
        const auto recovered = forge::core::RecoveryExecutor::recover(*journal.value(), recovery_registry);
        if (!recovered) {
            return forge::core::Result<std::unique_ptr<EngineHost>>::failure(recovered.error());
        }
    } catch (const std::bad_alloc&) {
        return forge::core::Result<std::unique_ptr<EngineHost>>::failure(forge::core::Error{
            forge::core::ErrorCode::OutOfMemory,
            "engine_host.start",
            "Unable to allocate while validating or recovering the project journal."});
    } catch (...) {
        return forge::core::Result<std::unique_ptr<EngineHost>>::failure(forge::core::Error{
            forge::core::ErrorCode::InternalError,
            "engine_host.start",
            "Unexpected exception while validating or recovering the project journal."});
    }

    try {
        auto host = std::unique_ptr<EngineHost>(
            new EngineHost(std::move(journal).value(), maximum_commands));
        for (auto& module : modules) {
            const auto registered = host->module_manager_.register_module(std::move(module));
            if (!registered) {
                return forge::core::Result<std::unique_ptr<EngineHost>>::failure(registered.error());
            }
        }
        const auto modules_started = host->module_manager_.start_all();
        if (!modules_started) {
            return forge::core::Result<std::unique_ptr<EngineHost>>::failure(modules_started.error());
        }
        return forge::core::Result<std::unique_ptr<EngineHost>>::success(std::move(host));
    } catch (const std::bad_alloc&) {
        return forge::core::Result<std::unique_ptr<EngineHost>>::failure(forge::core::Error{
            forge::core::ErrorCode::OutOfMemory,
            "engine_host.start",
            "Unable to allocate the initialized EngineHost instance."});
    } catch (...) {
        return forge::core::Result<std::unique_ptr<EngineHost>>::failure(forge::core::Error{
            forge::core::ErrorCode::InternalError,
            "engine_host.start",
            "Unexpected failure while constructing the initialized EngineHost instance."});
    }
}

forge::core::TransactionManager& EngineHost::transactions() noexcept {
    return *transaction_manager_;
}

forge::core::ITransactionJournal& EngineHost::journal() noexcept {
    return *journal_;
}

ModuleManager& EngineHost::modules() noexcept {
    return module_manager_;
}

} // namespace forge::engine_host
