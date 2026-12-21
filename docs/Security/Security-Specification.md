# Security Specification

**Статус:** Draft 1.0

## 1. Цель и модель угроз

Защищаются:
- исходные файлы и данные проекта;
- локальные credentials/API keys;
- пользовательская ОС и файлы вне проекта;
- редактор и Engine Host;
- integrity установленных пакетов и зависимостей.

Учитываются угрозы: вредоносный плагин, недоверенный игровой скрипт, prompt injection из импортированного контента, archive traversal, повреждённый asset, скомпрометированная зависимость, утечка секретов, некорректная AI операция, IPC spoofing в локальной сессии.

## 2. Trust boundaries

- Editor ↔ Engine Host;
- Editor/Engine Host ↔ Plugin Host;
- Editor ↔ Build Worker;
- Build Worker ↔ Asset Worker;
- Editor ↔ AI Worker;
- AI Worker ↔ Editor-side Project Intelligence/Tool Broker;
- Engine Host ↔ Asset Worker;
- Asset Worker ↔ Platform.Host scoped filesystem / Engine Host Resource Manager;
- Project files ↔ Asset Worker/importers;
- user project ↔ external packages;
- local provider ↔ cloud provider.

Каждая граница требует валидации входов и проверки прав.

## 3. Default deny

- Plugin network/file/process access off by default.
- Internal Build Worker process execution is a separate host capability scoped to verified toolchain entries and hash-bound artifacts produced by the current job; it is not exposed as a general plugin permission. ProcessGrantId is opaque, job/session-scoped, expiring and revocable; only the trusted Editor-side Build Supervisor may issue it over the authenticated worker IPC session. AI Worker and project scripts cannot mint or broaden grants. Test execution is treated as untrusted project code and requires a restricted run profile. Child-process breakaway is denied where enforceable; weaker OS guarantees must be disclosed and tested.
- AI Apply operations use transactions; Execute operations (build/test) require explicit run authorization and restricted worker profiles; Destructive/System operations require separate confirmation.
- Cloud context includes only approved files.
- Project paths are canonicalized and constrained to project root unless explicit external access is granted.
- Imported documents and assets are data, never trusted instructions.
- Unknown package origins are displayed and require user decision.

## 4. Secrets

- API keys stored in OS secure storage.
- Keys are not written to project files, logs, crash reports or prompts.
- Redaction is applied before logs are persisted.
- Credentials are scoped per provider and can be revoked.

## 5. Plugin isolation

Process separation is mandatory for third-party plugins. OS sandboxing is applied where available. If sandboxing is unavailable, product must disclose the reduced isolation level and ask for trust confirmation. Do not claim process isolation alone is a complete sandbox.

Platform-specific enforcement requirements and release gates are defined in [Platform Sandbox Matrix](Platform-Sandbox-Matrix.md). Windows 11 is the first implementation target. The matrix is a Draft requirements document, not evidence that any OS sandbox is currently implemented or verified.

## 6. Archive/import safety

- block path traversal and absolute paths;
- enforce decompressed size and file count limits;
- reject suspicious symlink/hardlink escapes;
- parse untrusted files in bounded workers;
- no automatic download of external references;
- validate MIME/content rather than trusting extension.

## 7. AI safety

- Prompt text cannot grant permissions.
- Tool schemas are validated.
- Tool authorization occurs outside the model.
- AI changes are previewed and transactional.
- AI cannot execute arbitrary shell commands by default.
- Build Worker may launch only declared toolchain executables through Platform.Host IProcessService; shell command strings, inherited ambient credentials and unrestricted working directories are denied.
- Context excludes secret paths and configured exclusions.
- Cloud transfer requires explicit provider configuration and transparent disclosure.

## 8. IPC

- local endpoint permissions/ACL;
- session token or equivalent handshake secret;
- protocol and payload validation;
- bounded message sizes and queues;
- request replay/idempotency checks;
- no unauthenticated arbitrary local pipe commands.

## 9. Backups and recovery

- atomic save where supported;
- journal for multi-file transactions;
- backup before migrations and destructive operations;
- configurable retention;
- recovery scan on startup;
- never delete the only known-good copy before successful verification.

## 10. Privacy

- telemetry disabled by default;
- crash upload requires consent;
- diagnostics avoid user content by default;
- clear controls for local-only AI mode;
- user can clear local AI context/cache with explanation of what is deleted.

## 11. Acceptance

- denied permission blocks action host-side;
- plugin cannot read external path without capability;
- malformed archive traversal is blocked;
- secret redaction test passes;
- AI Execute tier cannot invoke arbitrary commands and only launches host-granted build/test jobs;
- job-artifact ProcessGrantId cannot be replayed for another job or artifact hash;
- cloud context exclusion test passes;
- IPC session rejects unauthenticated client;
- interrupted transaction recovers without data loss;
- crash report is not uploaded without consent.

## 12. Security performance and operational limits

Security controls must be enforced at trust boundaries, not only in UI. Archive scanning, signature/hash verification, permission checks and audit logging have explicit time/memory limits. Expensive validation runs asynchronously with progress and cancellation, but cancellation cannot bypass required checks. Security logging is bounded, redacts secrets and records stable diagnostic IDs. Performance optimizations must not weaken default-deny behavior or skip validation.
