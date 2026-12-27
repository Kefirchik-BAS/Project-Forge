# Plugin SDK Specification

**Статус:** Draft 1.0  
**Основа:** TDD 1.2, ADR-0006, ADR-0007.

## 1. Цель

Плагины расширяют Editor, Runtime tools, import/export, AI providers, templates и asset tools без загрузки недоверенного кода в основной процесс.

## 2. Plugin package

Package manifest:
- pluginId (UUID);
- name, version, author;
- type;
- engineCompatibility;
- sdkCompatibility;
- entryPoint;
- dependencies;
- permissions;
- license;
- packageHash;
- optional signature;
- declared resource limits.

Package format — архив с manifest и payload. Extraction защищён от path traversal, symlink escape и archive bombs.

## 3. Plugin lifecycle

Discovered → Validating → Installed → Starting → Ready → Stopping → Disabled/Failed.

- install не равен enable;
- first launch показывает permissions;
- plugin update может быть откатан;
- failed plugin можно отключить без удаления пользовательских данных;
- uninstall показывает файлы/данные, которые останутся.

## 4. Process isolation

- Plugin Host отдельный от Editor/Engine Host.
- Каждый plugin получает отдельный IPC session.
- Падение процесса закрывает только его функции.
- Plugin не получает произвольный process/file/network access по умолчанию.
- ОС sandbox может иметь разные гарантии; UI показывает фактический уровень изоляции, не обещая абсолютную защиту.

The effective OS sandbox profile is specified in [Platform Sandbox Matrix](../Security/Platform-Sandbox-Matrix.md). The host must report the controls actually applied; process separation alone must never be shown as a complete sandbox. Windows 11 is the first target; Linux/macOS profiles are future release gates.

## 5. Permissions

Возможные capabilities:
- project.read;
- project.write;
- assets.read;
- assets.write;
- editor.ui.register;
- editor.commands.register;
- runtime.events.subscribe;
- network.access;
- filesystem.external.read;
- filesystem.external.write;
- process.launch;
- ai.provider.register.

Опасные capabilities требуют явного согласия и объяснения. Permissions проверяются host-side, а не только самим плагином.

## 6. IPC

Plugin protocol versioned. Request/response/event, cancellation, timeout, bounded queues, diagnostics. Message size defaults to 8 MiB; large assets передаются через session-scoped broker staging: opaque transfer_id, declared byte_size and SHA-256. Arbitrary peer-supplied paths are forbidden; the receiver obtains bytes only through the authorized transfer broker.

## 7. SDK surface

- register command;
- register menu/panel/inspector;
- register importer/exporter;
- register asset processor;
- register AI provider/agent tool;
- subscribe to declared events;
- access project through permission-checked APIs.

SDK не предоставляет raw pointer к Editor/Engine internals.

## 8. Trust and supply chain

- package hash verified;
- origin displayed;
- license displayed;
- dependencies resolved and shown;
- signature validated when available;
- unsigned packages explicitly labeled;
- third-party packages are untrusted by default;
- install/update rollback supported.

## 9. Compatibility

Semantic versioning. Plugin declares supported engine and SDK range. Breaking SDK changes require major version. Incompatible plugin is disabled with migration guidance.

## 10. Acceptance

- install from local package;
- inspect manifest and permissions;
- deny a permission and verify blocked call;
- crash plugin and keep Editor alive;
- timeout hung plugin;
- rollback failed update;
- reject path traversal archive;
- verify package hash mismatch;
- run compatibility test against SDK sample plugin.

## 11. Dependency and performance contract

A plugin declares all SDK and plugin dependencies in its manifest. Dependencies are resolved before process launch; undeclared runtime discovery is denied. The plugin process receives only capability-scoped IPC endpoints. It never links to private Engine Host implementation.

Host limits CPU time, memory, message rate, payload size, concurrent operations and startup time. Quotas are configurable by trust policy and must be enforced by the host, not trusted to plugin self-reporting. Exceeding a quota produces a stable diagnostic and may terminate the plugin process.

Acceptance extension: dependency-conflict, quota-exhaustion, hung-plugin, crash-restart and unauthorized-capability tests.


## 12. Error model and recovery

Stable host diagnostic categories:
- `plugin.manifest_invalid`;
- `plugin.signature_invalid`;
- `plugin.hash_mismatch`;
- `plugin.dependency_conflict`;
- `plugin.permission_denied`;
- `plugin.protocol_mismatch`;
- `plugin.handshake_failed`;
- `plugin.timeout`;
- `plugin.quota_exceeded`;
- `plugin.process_crashed`;
- `plugin.operation_failed`;
- `plugin.incompatible_sdk`.

Every failure includes plugin ID, operation/session ID, diagnostic ID, retryability and a safe next action. Invalid packages fail before installation; permission failures are denied host-side; timeout/quota violations may terminate the plugin process; process crashes transition the plugin session to Failed and revoke its capabilities. Restart is a new session with a new endpoint and fresh permission check. The host never retries non-idempotent plugin operations without an operation-status query.

### Общие переменные C# и Visual Logic (SDK-GRAPH-01)

`IWorld.TryReadSessionInt(key, out int value)` и `IWorld.TryWriteSessionInt(key, value)` подключают доверенное, уже зарегистрированное `GameBehaviour` к существующей `GraphSessionState`. В графе используйте узлы загрузки/сохранения целого числа с тем же точным ключом, в HUD — источник `SessionInt`.

```csharp
protected override void OnCreate()
{
    if (World.TryReadSessionInt("Quest.Stage", out int stage))
        World.TryWriteSessionInt("Quest.Stage", Math.Clamp(stage, 0, 10));
}
```

Ключ регистрозависимый: 1–48 букв/цифр, `_`, `-`, `.`; до 64 ключей. Пустое значение означает 0. Изменение предсуществующего ключа разрешено при полном бюджете, создание нового — нет. Чтение/запись возвращают `false` на недоступном или устаревшем мире, неправильном потоке и недопустимом ключе. Запись видна следующим событиям графа и HUD; состояние передаётся при переходе сцены и клонируется для контрольной точки. Отдельная игра начинает новую сессию. Графовые события сохраняют собственную транзакционную семантику; вызовы C# синхронны и не заменяют авторский граф. Сторонние файлы C# редактор пока не компилирует и не загружает автоматически.


### Каталог C#-узлов Int32 (SDK-GRAPH-08)

SDK предоставляет `GraphIntEndpointDescriptor`, `GraphIntEndpointDirection`, `GraphIntEndpointCatalog`: точные mode/идентификатор/направление, копия деклараций для UI, проверка доступности без рефлексии. Набор встроенный и доверенный. Расширение пользовательским кодом или автоматическая загрузка сборок ещё не поддерживаются; описание не даёт разрешения исполнять произвольный метод. Команда и событие маршрутизируются только через уже авторскую привязку режима.
