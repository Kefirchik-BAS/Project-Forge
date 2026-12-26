# AI Tool Catalog

**Статус:** Draft 1.0  
**Основа:** TDD 1.2, AI Agent Protocol, Security Specification.

## 1. Назначение

Каталог фиксирует минимальные права и execution boundary каждого AI tool. Название инструмента или prompt не предоставляет разрешение. Authoritative Tool Broker в Editor/Project Intelligence проверяет schema, permission, project scope and current snapshot before dispatch.

**AI-LOCAL-01/02/03/04:** первый [текстовый консультант](Local-Advisor.md) не вызывает ни одного инструмента этого каталога. Сводка строится доверенным UI из ограниченного снимка текущей сцены, tool/function output отклоняется. Версионированный broker и permission tiers остаются обязательными для следующего этапа с реальными действиями.

**AI-DRAFT-01:** preview-only, строго ограниченное предложение позиции 2D ([схема](schemas/advisor-move2d.schema.json)). Ни один tool из каталога не регистрируется/не вызывается; модель не выбирает цель или права, не выдаёт команды и не меняет данные.

**AI-APPLY-01:** отдельный доверенный интерфейс подтверждения одной позиции 2D, не model tool. Проверяет локальный снимок и защиту, создаёт одну операцию истории; нет доступа к arbitrary files, командам или автоматическому сохранению.

**AI-CREATE-01:** отдельный подтверждаемый host-owned маршрут создания одного 2D объекта с фиксированным типом, не произвольный model tool. [Схема](schemas/advisor-create2d.schema.json) не принимает ID, пути, привязки и команды; host проверяет текущий снимок, лимит, имя, создаёт локальный UUID и одну операцию Undo/Redo.

**AI-LAYOUT-01:** ограниченная группа 2D объектов по [строгой схеме](schemas/advisor-layout2d.schema.json), host проверяет весь набор и меняет только текущий документ одной операцией Undo/Redo после отдельного явного подтверждения. Не произвольный model tool; никаких файлов, команд или частичных результатов.

**AI-CREATE3D-01:** один визуальный 3D примитив из [строгого черновика](schemas/advisor-create3d.schema.json), host подтверждает и повторно валидирует точный снимок; одной операцией Undo/Redo без физики, записи файлов, модельных инструментов или автоматического сохранения. Существующие OBJ host проверяет только локально для общего лимита геометрии. AI-CREATE3D-02 показывает проверенную фигуру отдельно в read-only 3D окне; поворот ракурса не является инструментом модели и не изменяет сцену.

**AI-LAYOUT3D-01:** [строгая группа 2–6 встроенных 3D фигур](schemas/advisor-layout3d.schema.json), общий перспективный предпросмотр, целиком проверенная host-транзакция в памяти после явного подтверждения, один Undo/Redo. Не универсальный Tool Broker; без модельных ID, файлов, физики или частичных правок.

**AI-MOVE3D-01:** [строгий черновик позиции XYZ](schemas/advisor-move3d.schema.json) одного выбранного неподвижного встроенного визуального примитива. Только host привязывает цель и подтверждает изменение; одно Undo/Redo, без сохранения, физики, файлов и вызова инструментов.

## 2. Permission tiers

| Tier | Разрешённое поведение | Ограничения |
|---|---|---|
| Read | Читать разрешённый контекст, анализировать и валидировать | Никаких изменений |
| Draft | Создавать план, diff или временный preview | Не записывать в authoritative project state |
| Apply | Применять ограниченные изменения через transaction/journal | Только заявленный scope; destructive sub-operations требуют отдельного tier |
| Execute | Запускать одобренные build/test jobs в ограниченном worker | Явное подтверждение для каждого запуска или заранее заданная project policy; не даёт произвольный shell/process access |
| Destructive/System | Удалять/массово перезаписывать, менять зависимости, работать вне разрешённых roots или выполнять системные операции | Отдельное подтверждение с preview и recovery plan |

Permission tier — это верхний уровень политики, а не техническая capability. Platform.Host и Worker Hosts дополнительно enforce scoped capabilities.

## 3. Tool matrix

| Tool ID | Tier | Side effects | Execution boundary |
|---|---|---|---|
| `project.inspect` | Read | None | Editor/Project Intelligence |
| `project.validate` | Read | Diagnostics only | Editor/Project Intelligence |
| `project.organize.preview` | Draft | Change plan/diff only | Editor/Project Intelligence |
| `project.organize.apply` | Apply | Transactional moves/renames/formatting; no implicit deletion | Editor/Project Intelligence |
| `scene.create` | Apply | Create scene through project transaction | Editor Tool Broker → Engine Host |
| `scene.modify` | Apply | Modify scene through commands/transaction | Editor Tool Broker → Engine Host |
| `scene.validate` | Read | Diagnostics only | Engine Host / Project Intelligence |
| `asset.generate` | Draft | Temporary generated candidate; no project commit | AI Worker / provider adapter |
| `asset.import` | Apply | Import, validate and register asset outputs | Asset Worker → Resource Manager |
| `asset.inspect` | Read | Metadata/diagnostics only | Asset Worker / Resource Manager |
| `animation.create` | Apply | Create animation asset/metadata through transaction | Editor Tool Broker / Asset Pipeline |
| `graph.create` | Apply | Create or update graph asset through transaction | Editor Tool Broker |
| `graph.validate` | Read | Diagnostics only | Project Intelligence |
| `script.create` | Apply | Create source file through transaction | Editor Tool Broker |
| `script.refactor` | Apply | Apply reviewed code diff through transaction | Editor Tool Broker |
| `script.validate` | Read | Diagnostics only | Project Intelligence / Roslyn |
| `build.run` | Execute | Build artifacts in selected output/staging directory | Build Worker |
| `test.run` | Execute | Test reports and isolated test outputs; executes project code | Build Worker restricted test-runner mode |
| `diagnostics.get` | Read | Read diagnostics only | Editor/Engine Host |

## 4. Mandatory enforcement

- Tool arguments and results are validated against versioned schemas before dispatch/acceptance.
- AI Worker may propose a tool request but cannot select or elevate its permission tier.
- Tool Broker derives the required tier from the registered tool definition, not from model-supplied fields.
- Apply operations include a transaction ID, before/after diff, scope and rollback strategy.
- Execute operations use fixed allowlisted job types; no arbitrary executable path, shell string or command-line passthrough is accepted from the model.
- Build/test jobs receive bounded time, memory, process count, output and filesystem scopes. Test execution is treated as execution of untrusted project code. Process launch accepts only a verified toolchain grant or a hash-bound artifact grant from the current job, issued by the trusted Editor-side Build Supervisor; AI Worker cannot mint or broaden grants.
- Destructive/System actions require a separate confirmation and recovery plan.
- Cloud provider use and data transfer require the separate provider/data-sharing policy; Read permission does not imply consent to upload data.
- Cancellation prevents new operations; already committed transactions are not reported as rolled back unless rollback is verified.
- Audit records include tool ID/version, tier, permission decision, transaction/job ID, files/resources affected and final verification state.

## 5. Confirmation defaults

- Read and Draft: no confirmation unless the data-sharing policy requires it.
- Apply: preview/confirmation by default; user may pre-authorize narrowly scoped safe operations.
- Execute: confirmation per run by default; project-level pre-authorization may be configured for specific build/test profiles.
- Destructive/System: explicit confirmation every time; no blanket model-level permission.

## 6. Open validation

- Define exact per-tool input/output JSON Schemas before implementation.
- Prove Tool Broker permission enforcement with adversarial tests.
- Prove build/test worker isolation and process/file quotas on each supported OS.
- Verify transaction rollback and cancellation behavior under worker crash.
