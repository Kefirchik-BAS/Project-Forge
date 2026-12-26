# AI Agent Protocol

**Статус:** Draft 1.0

## 1. Назначение

Протокол определяет, как локальные и облачные модели получают контекст проекта, предлагают действия и применяют изменения через безопасные инструменты Project Forge.

## 1.1 Первый реализованный срез

[AI-LOCAL-01/02/03/04](Local-Advisor.md) — локальный текстовый консультант редактора. Он отправляет только проверенный ограниченный снимок активной сцены и явный вопрос в доверенный direct llama-server или Ollama с подтверждённым отключением облака по loopback; модель не получает инструменты. Это read-only UI и адаптер, не реализация AI Worker, IPC broker, разрешений или транзакций. Авторитетные проектные данные не изменяются.

**AI-DRAFT-01:** отдельный opt-in черновик абсолютной позиции 2D из локальной модели. Доверенный host валидирует [строгий контракт](schemas/advisor-move2d.schema.json) и отображает только числовой preview; нет dispatch, Apply, файлов или авторитетных изменений. Это не реализация Tool Broker.

**AI-APPLY-01:** первый узкий host-owned Apply через явную кнопку после preview; привязка к точному текущему снимку и выбранной цели, повторная проверка, одна обратимая in-memory правка. Модель не вызывает tool, не получает право на запись и не сохраняет проект. Универсальный Tool Broker не реализован.

**AI-CREATE-01:** host-owned узкий Apply для одного нового корневого 2D объекта из [типизированного черновика](schemas/advisor-create2d.schema.json). Явная кнопка, повторная авторизация текущим снимком, доверенный UUID, три фиксированных пресета, один обратимый шаг. Нет модельных tool calls или файловых действий.

**AI-LAYOUT-01:** host-owned ограниченный пакет из 2–6 корневых объектов, [общая схема](schemas/advisor-layout2d.schema.json), единый preview и явное подтверждение. Все элементы повторно валидируются до одной in-memory операции; нет частичного применения, файловых транзакций или универсального Tool Broker.

**AI-CREATE3D-01:** один визуальный 3D примитив из [строгого черновика](schemas/advisor-create3d.schema.json), host подтверждает и повторно валидирует точный снимок; одной операцией Undo/Redo без физики, записи файлов, модельных инструментов или автоматического сохранения. Существующие OBJ host проверяет только локально для общего лимита геометрии. AI-CREATE3D-02 показывает проверенную фигуру отдельно в read-only 3D окне; поворот ракурса не является инструментом модели и не изменяет сцену.

**AI-LAYOUT3D-01:** [строгая группа 2–6 встроенных 3D фигур](schemas/advisor-layout3d.schema.json), общий перспективный предпросмотр, целиком проверенная host-транзакция в памяти после явного подтверждения, один Undo/Redo. Не универсальный Tool Broker; без модельных ID, файлов, физики или частичных правок.

**AI-MOVE3D-01:** [строгий черновик позиции XYZ](schemas/advisor-move3d.schema.json) одного выбранного неподвижного встроенного визуального примитива. Только host привязывает цель и подтверждает изменение; одно Undo/Redo, без сохранения, физики, файлов и вызова инструментов.

## 2. Components

- Provider Adapter: Local, Cloud, Custom.
- Model Router: выбор модели по задаче и policy.
- Context Builder: собирает разрешённые данные.
- Agent Coordinator: распределяет задачу между ролями.
- Tool Registry: список схем и разрешений.
- Policy Engine: проверяет право действия.
- Transaction Manager: применяет изменения.
- Audit Log: фиксирует действия и результаты.

Authoritative Tool Registry, Policy Engine, Transaction Manager and Audit Log reside on the trusted Editor/Project Intelligence host side. AI Worker and model output are untrusted request sources: they may propose tool calls but cannot grant permissions, open arbitrary project paths or commit file changes directly. Tool requests cross the versioned IPC boundary and are schema-validated and authorized again by the host.

## 3. Agent roles

Coordinator, Designer, Programmer, Artist, Animator, Level Designer, Audio Designer, QA, Project Organizer. Роли не являются отдельными уровнями доверия: permissions определяются policy пользователя.

## 4. Tool contract

Каждый tool имеет:
- toolId и schemaVersion;
- input JSON Schema;
- output schema;
- required permissions;
- timeout;
- cancellation behavior;
- resource limits;
- side-effect classification;
- idempotency policy.

Базовые инструменты:
project.inspect, project.validate, project.organize.preview, project.organize.apply, scene.create, scene.modify, scene.validate, asset.generate, asset.import, asset.inspect, animation.create, graph.create, graph.validate, script.create, script.refactor, script.validate, build.run, test.run, diagnostics.get.

## 5. Permission levels

The per-tool tier, side effects and execution host are defined in [AI Tool Catalog](AI-Tool-Catalog.md).

- Read: анализ и чтение разрешённого контекста.
- Draft: создать предложение/diff/preview без записи в authoritative project state.
- Apply: применить ограниченные изменения через transaction после подтверждения или в рамках заранее разрешённой политики.
- Execute: запустить одобренные build/test jobs в ограниченном worker; подтверждение на каждый запуск по умолчанию. Это не даёт произвольный shell/process access.
- Destructive/System: удаление, массовая перезапись, установка зависимостей, внешние пути и системные действия — отдельное подтверждение.

Policy применяется host-side до вызова инструмента. Tool Broker выводит tier из зарегистрированного tool definition; модель не может выбрать или повысить tier. Prompt text не является источником разрешений. `build.run` and `test.run` требуют Execute; arbitrary command execution is never exposed as an AI tool.

## 6. Workflow

1. Получить задачу.
2. Определить scope и требуемые tools.
3. Собрать минимальный разрешённый контекст.
4. Сформировать план.
5. Показать план, если есть side effects.
6. Выполнить validation.
7. Получить подтверждение, если требуется.
8. Применить через transaction.
9. Проверить состояние проекта.
10. Вернуть отчёт с файлами, diagnostics и rollback ID.

## 7. Context and privacy

- Пользователь выбирает provider.
- Перед cloud request показывается состав отправляемых данных.
- Secret files и excluded paths не попадают в context.
- Provider credentials хранятся в OS secure storage.
- Логи редактируют ключи и секреты.
- Локальная модель должна работать без сетевого доступа, если её runtime это поддерживает.

## 8. Resource policy

Задаются limits:
- max tokens/context;
- max wall-clock time;
- max concurrent jobs;
- max tool calls;
- max files read/write;
- max generated asset size;
- max estimated cost for cloud provider.

Каждая задача поддерживает cancellation и progress events.

## 9. Failure handling

- Provider unavailable: retry/fallback only under configured policy.
- Invalid tool arguments: schema error, no side effects.
- Tool timeout: cancel and inspect transaction state.
- Validation failure: rollback.
- Partial failure: return per-operation status and rollback where possible.
- Ambiguous result: do not claim success until project state is verified.

## 10. Audit

Audit record contains task ID, provider/model, tool calls, permission decisions, files affected, hashes, transaction ID, diagnostics and timestamps. Sensitive prompt/context payloads are not stored by default.

## 11. Acceptance

- Read-only agent cannot write.
- Cloud request excludes secret paths.
- Invalid schema causes no mutation.
- Apply produces transaction and rollback.
- build.run/test.run require Execute authorization and cannot accept arbitrary shell strings or executable paths.
- Cancellation stops supported long-running tasks.
- Final report matches actual project state.

## 12. Dependencies and data ownership

AI agents depend on AI Core, provider adapters, project context services, permission broker and the public Tools/Commands surface. Agents do not own authoritative project, scene, asset or source-code state. They own only ephemeral plans, conversation/task context and generated drafts. Committed changes are owned by the target module and recorded through the transaction journal. Provider credentials remain in OS secure storage and are never included in prompts, logs or project files.

## 13. Performance and resource constraints

Model routing must account for CPU, RAM, VRAM, context length, concurrency, latency and provider cost limits. Tasks have queue limits, deadlines, cancellation and progress reporting. Context gathering is incremental and scoped to the task. The system must not silently upload project data to a cloud provider; provider/data-sharing scope is shown before the first applicable operation.

Acceptance extension: cancellation, provider loss, quota exhaustion, context budget, local-only mode and permission-revocation tests.

## 14. Agent task lifecycle

Agent task states: Queued → ContextGathering → Planning → AwaitingApproval (when required) → ExecutingTools → Verifying → Completed/Failed/Cancelled. A task may not skip required permission gates. Cancellation stops new tool calls and requests cancellation of active operations; it does not pretend an already committed transaction was rolled back. Partial work is either rolled back by its transaction or clearly reported as retained. Agent process/provider failure leaves an auditable task state and recoverable operation IDs.

Acceptance extension: approval denial, cancellation during tool execution, provider crash, stale project snapshot and rollback verification.


## 15. Security and trust boundary

- Agent plans and provider output are untrusted; tool authority is determined only by the host-side Tool Broker and permission registry.
- Agent context is scoped to the current project/task and excludes secrets, configured private paths and unrelated workspaces.
- Local/cloud provider choice and data-sharing scope are explicit; no silent cloud upload is permitted.
- Agents cannot execute arbitrary shell commands or mint ProcessGrantId; build/test work is delegated to the restricted Build Worker.
- Tool inputs and outputs are schema-validated, audited and checked against the current project snapshot; mutations require preview/confirmation and transaction verification.
- Agent memory/task logs redact credentials and respect retention/clear controls.