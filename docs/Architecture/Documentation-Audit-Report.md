# Documentation Audit Report — TDD 1.2 baseline

**Статус:** Cross-document baseline review complete; owner approval package preparation pending  
**Проверка:** Cross-document consistency review  
**Код:** не создавался; реализация не запускалась.

## 1. Вывод

Первый комплект спецификаций задаёт пригодное архитектурное направление, но до статуса implementation-ready ему не хватало нескольких контрактов и согласования терминов. Ни один пункт ниже не означает, что соответствующая функция уже реализована.

## 2. Обнаруженные несогласованности и исправления

| ID | Проблема | Исправление / статус |
|---|---|---|
| AUD-001 | TDD описывает audio, input и in-game UI, но не было отдельных модульных спецификаций | Добавлены Audio, Input и In-Game UI specifications |
| AUD-002 | Не была единообразно зафиксирована система координат между Renderer, Physics и Import Pipeline | Добавлена единая coordinate convention; требуется fixture test на этапе реализации |
| AUD-003 | IPC envelope использовал разные имена полей и не везде совпадали с TDD | Закрыто: snake_case, handshake, limits и broker-managed staging transfer описаны в IPC Protocol Specification и синхронизированы с TDD |
| AUD-004 | ECS storage strategy описана как открытая альтернатива, хотя решение о собственной ECS уже принято | Закрыто на уровне baseline: archetype/chunk storage с entity-location table; tuning остаётся измеряемой задачей |
| AUD-005 | TDD roadmap размещал runtime/editor после нескольких engine subsystems, но спецификации подразумевали интеграцию viewport раньше | Roadmap остаётся последовательностью вертикальных зависимостей; отдельное preview window допустимо до полноценного embedding |
| AUD-006 | ADR-0008/0010/0011/0012 имели статус Proposed baseline, тогда как TDD и module specs использовали их как baseline | Закрыто: статусы обновлены до Accepted baseline с явными условиями проверки реализации |
| AUD-007 | Windows 10 22H2 указан как минимальная конфигурация без оговорки о завершении поддержки ОС | Закрыто: Windows 11 — официальный target; Windows 10 — legacy compatibility only |
| AUD-008 | В спецификации Physics не было согласованной общей системы координат | Закрыто документом Coordinate System и ADR-0015; adapter conformance tests обязательны |
| AUD-009 | JSON number не может без потери точности представлять весь uint64 sequence range | Закрыто: IPC sequence передаётся десятичной строкой; диапазон проверяется receiver-side |
| AUD-010 | AI permission level назывался Modify в TDD и Apply в tool protocol | Закрыто: единое имя уровня — Apply |
| AUD-011 | Базовая In-Game UI подсистема не имела roadmap milestone | Закрыто: добавлена в M9; это отдельный runtime UI, не Avalonia Editor UI |
| AUD-012 | Platform implementation и Core могли образовать циклическую compile-time зависимость через diagnostics/jobs | Закрыто на уровне контракта: Core зависит от Platform.Contracts; Platform.Host реализует contracts и зависит от Core; contracts не зависят от Core |
| AUD-013 | Asset Pipeline и Resource Management могли образовать обратную зависимость | Закрыто: Asset Pipeline публикует imported assets в Resource Manager; Resource Manager не зависит от import pipeline |
| AUD-014 | В отдельных module specs lifecycle, ownership, performance или test contracts были неявными | Закрыто на уровне документации: добавлены явные contract addenda; физические assembly boundaries и измеримые budgets остаются validation tasks |
| AUD-015 | Docs index дублировал ссылку на module registry и ошибочно относил module-registry schema к DataFormats | Закрыто: удалён дубль; каталог схем приведён к фактическому расположению файлов в Architecture, API и DataFormats. Это исправление навигации, не schema validation |
| AUD-016 | Serialization, Animation, Input и Visual Logic specifications содержали повторно вставленные идентичные contract sections с дублирующей нумерацией | Закрыто: удалены только повторные копии; исходные контракты сохранены по одному экземпляру. Проверка охватила эти четыре файла, не весь репозиторий |
| AUD-017 | Build Worker запускает compiler/toolchain processes и управляет временными файлами, но его зависимость от Platform.Host и ограничения process launch были неявными | Закрыто на уровне документации: Build Worker зависит от Platform.Host IProcessService; запуск только через verified toolchain allowlist, argv array, scoped environment/working directory, bounded output/resources, timeout and process-tree cancellation. Shell execution запрещён |
| AUD-018 | Native ABI ForgeBuffer описывал Forge-owned output, но не содержал release token; Native Core/TDD не полностью совпадали с ABI по diagnostic functions и canonical names | Закрыто на уровне контракта: добавлен buffer_token и pointer lifetime; уточнён thread-local diagnostics lifetime after shutdown; TDD и Native Core синхронизированы с canonical ABI functions |
| AUD-019 | Native ABI использовал UUID, component payload, SaveScene path и world update semantics без достаточной типовой/поведенческой конкретики | Закрыто на уровне контракта: введён ForgeUuid (16 bytes, RFC 9562/network order), explicit input payload size, scoped project-relative SaveScene path, distinct frame-update and single-fixed-step semantics |
| AUD-020 | Process topology, IPC endpoint inventory и security boundaries не полностью отражали Asset Worker и host-side AI tool execution; runtime plugins также требовали Engine Host IPC path | Закрыто на уровне документации: добавлен Forge Asset Worker, AI Worker → Editor Tool Broker boundary, Engine Host ↔ Plugin Host path; TDD, Architecture, IPC, Security and module specs синхронизированы |
| AUD-021 | Visual Logic schema оставляла functions/events как произвольные объекты и не описывала exposed_parameters; schema validator policy не требовала offline `$ref` resolution и format assertion | Закрыто на уровне документации: определены GraphFunction/GraphEvent/GraphParameter/ExposedParameter; Serialization и Testing требуют Draft 2020-12, offline local refs, format assertion and semantic fixtures. Полная проверка validator ещё не запускалась |
| AUD-022 | До этого не было набора положительных/отрицательных fixtures для структурной и semantic validation | Закрыто на уровне тестовых данных: создан fixture set из 19 кейсов (7 positive, 7 structural-negative, 5 semantic-negative); запуск специализированного validator остаётся открытым

| AUD-023 | Module Registry schema допускала неканонические module IDs и слишком свободные version strings; безопасная проверка specification paths была неявной | Закрыто на уровне контракта: ужесточены module ID и SemVer patterns; semantic validator обязан проверять repo-relative path, отсутствие traversal и существование specification file |
| AUD-024 | AI tool permissions не отделяли запись изменений от запуска build/test code; риск смешения Apply и process execution | Закрыто на уровне документации: создан AI Tool Catalog; добавлен Execute tier для build.run/test.run; host-side Tool Broker выводит tier из регистрации, а Build Worker принимает только ProcessGrantId для verified toolchain или hash-bound artifact текущего job |
| AUD-025 | ProcessGrantId имел lifecycle/scope, но не был назначен единственный доверенный issuer; worker/model could otherwise appear able to mint grants | Закрыто на уровне контракта: issuer назначен Editor-side Build Supervisor; выдача только через authenticated IPC; Build Worker, AI Worker и project scripts не могут mint/broaden grants |
| AUD-026 | Build Worker выполняет asset cook, но dependency на Asset Pipeline отсутствовала; build graph размещал cook до Engine Host/Resource Manager startup | Закрыто на уровне документации: Build Worker → Asset Worker добавлен как IPC dependency; Asset Worker → Resource Manager остаётся IPC; asset cook перенесён после запуска Engine Host в headless build-service mode |
| AUD-027 | Публичные поверхности ряда модулей были распределены по спецификациям без единой сводной API/ownership картины | Закрыто на уровне логической архитектурной карты: создана Module API Contract Matrix для всех 21 модулей. Exact signatures, parameter/result schemas and per-module API freeze остаются открытыми до API review |
| AUD-028 | Managed Runtime перечислял начальные интерфейсы без пользовательского API flow, entity/component lifetime и beginner/advanced separation | Закрыто на уровне draft proposal: добавлена Managed Game SDK Specification с Entity/Behaviour facade и typed runtime services; основной UX стиль вынесен в OD-008 и требует owner approval до API freeze |
| AUD-029 | forge.scene указывал на Scene Data Formats как на единственную module specification, хотя формат данных не описывает runtime ownership/lifecycle/instantiation contract | Закрыто: добавлена отдельная Scene Module Specification; registry and matrix теперь различают module behavior contract и serialized data formats |

## 3. Дополнения к спецификациям

- Добавлены Native ABI и IPC Protocol specifications.
- Добавлены machine-readable JSON Schema Draft 2020-12 для project, scene, prefab, visual graph и IPC contracts. Историческая первичная проверка JSON syntax была заменена authoritative validation, зафиксированной в AUD-064.
- IPC sequence представлен десятичной строкой, чтобы не терять точность 64-bit значения в JSON; принимающий код обязан проверить диапазон uint64.
- Зафиксированы отдельные Audio, Input и In-Game UI specifications.
- Опубликованы machine-readable module registry и JSON Schema; registry задаёт in-process/IPC dependency modes. Актуальная повторная проверка подтвердила 22 уникальных module ID, отсутствие отсутствующих внутренних зависимостей, некорректных process-boundary edges и циклов. Реестр использует 21 уникальный specification path; два модуля намеренно ссылаются на общую Platform specification. Registry прошёл authoritative JSON Schema validation (AUD-064); отсутствие постоянного CI semantic validator остаётся отдельной задачей.
- Сериализуемые поля нормализуются к snake_case.

## 4. Подтверждённые upstream сведения

На дату аудита:
- .NET 10 — активная LTS-линия; .NET 11 — активная STS-линия. Для продукта выбрана LTS-линия .NET 10 как baseline, patch обновляется по поддерживаемому каналу.
- Avalonia 12 рекомендует .NET 10; Windows 10 22H2 обозначена в Avalonia platform matrix как Tier 2, Windows 11 — Tier 1.
- Windows 10 Home/Pro завершила обычную поддержку 14 октября 2025 года. Поэтому техническая совместимость не означает, что Windows 10 остаётся рекомендуемой безопасной ОС.
- Upstream Box2D release page показывает v3.2.0 как latest stable release на момент проверки.
- Upstream Jolt release page показывает v5.7.0 как latest release на момент проверки.
- bgfx заявляет D3D11/D3D12/Vulkan/Metal/OpenGL/WebGL2 и Wasm/Emscripten support; это не подтверждает готовность Forge web export.

Источники:
- https://dotnet.microsoft.com/en-us/platform/support/policy
- https://docs.avaloniaui.net/docs/avalonia12-breaking-changes
- https://docs.avaloniaui.net/docs/supported-platforms
- https://learn.microsoft.com/en-us/lifecycle/products/windows-10-home-and-pro
- https://github.com/erincatto/box2d/releases
- https://github.com/jrouwe/JoltPhysics/releases
- https://github.com/bkaradzic/bgfx

## 5. Вопросы, которые нельзя честно закрыть только документацией

1. Native/Managed hostfxr lifecycle, callback lifetime and memory ownership — minimal native/managed spike required.
2. Avalonia native viewport embedding — Windows spike with resize, DPI, focus and input capture.
3. bgfx initialization, shaderc revision and shader profiles — clean build spike.
4. Box2D task scheduling integration with Forge Job System — adapter test.
5. Jolt allocator/thread pool integration — adapter test.
6. C# Hot Reload/unload — runtime experiment; not a first-slice blocker.
7. Plugin OS sandbox guarantees — platform-specific security validation.
8. Web export — separate proof of concept after desktop vertical slice.

## 6. Правила закрытия

- A design question can be marked Closed only when its contract is explicit and consistent.
- A prototype-dependent question is marked Validation Required until a test artifact exists.
- A product decision is marked Owner Decision and is not silently inferred.
- No code implementation begins until the complete documentation package is reviewed and approved by the project owner.

## 7. Следующий аудитный проход

- Прототипировать hostfxr lifecycle, native viewport embedding, bgfx/shader toolchain и physics task scheduling после согласования документации.
- Зафиксировать точные upstream commit hashes и dependency lock после clean-build проверки; сейчас опубликованы candidate versions и review policy.
- Уточнить platform-specific sandbox guarantees для Plugin Host.
- OD-008 принят владельцем; сохранить его как baseline при последующем API freeze. OD-001/OD-002 остаются owner decisions до первого публичного релиза/внешнего вклада и коммерческого объявления соответственно.
- Выполнить финальную терминологическую проверку и review всех документов как единого пакета.
- Logical public surfaces, responsibilities, ownership and high-level Draft signatures are documented for all modules. Exact source-level signatures, parameter/result schemas and generated headers are frozen per implementation milestone after explicit implementation authorization and before the corresponding stable package; do not treat this as a pre-approval code prerequisite.
- Проверить OS-level enforcement и child-process containment для Execute/test.run; текущие ProcessGrantId and Build Supervisor policy — contract, not proof of sandbox.
- Authoritative Draft 2020-12 validation завершена: 10 schemas pass metaschema, 101 references resolve, 152/152 schema-stage fixture expectations match. Не дублировать этот пункт как открытый; maintained semantic validator и migration execution tests остаются отдельными задачами.
- Создать поддерживаемый semantic module-registry validator и подключить его к CI: canonical IDs, safe specification paths, unique IDs, dependency existence, process_role/mode consistency and DAG. Одноразовый smoke-check AUD-065 не заменяет постоянный validator.
- На этапе ABI prototype подтвердить buffer token generation/release, thread-local error context, UUID layout, path enforcement and shutdown cleanup tests; документ не заменяет ABI layout/runtime tests.
- На этапе process integration проверить реальные IPC ACL/peer authentication, Asset Worker crash isolation и host-side AI Tool Broker enforcement; документационная карта не доказывает runtime isolation.
- Проверить реализацию и enforceability IProcessService/Build Worker restrictions в prototype; документационный контракт сам по себе не доказывает OS-level enforcement.
- Machine-readable registry: 22 уникальных module ID, 21 уникальный specification path, все paths существуют; отсутствуют missing dependencies, invalid process-boundary edges и in-process cycles. Registry прошёл Draft 2020-12 schema validation; пять семантических инвариантов проверены отдельным временным smoke-check. Постоянный semantic validator/CI integration ещё не создан.



| AUD-043 | 31 IPC commands had a policy matrix but no machine-readable argument contract | Исправлено: added 31 `$defs` in `ipc-command-arguments.schema.json`, a complete command-to-schema mapping and 36 positive/negative argument fixtures; all 52 fixture expectations matched lightweight checks |
| AUD-042 | IPC envelope accepted arbitrary non-empty message_type strings despite the canonical lowercase dot-separated taxonomy | Исправлено: added message_type pattern to envelope schema and negative fixture `ipc-envelope.invalid.message-type`; all 88 fixture expectations match lightweight checks |
| AUD-041 | IPC command namespace не имел единой таблицы владельцев, policy tiers/capabilities, idempotency и timeout defaults | Исправлено: добавлена registration matrix для 31 command; argument schemas and fixtures are now published, while command-specific result schemas and platform enforcement tests remain pending |
| AUD-040 | IPC message taxonomy had no machine-readable common payload definitions or fixtures for operation/transfer variants | Исправлено: added `ipc-message-payloads.schema.json` with 19 `$defs` and 31 new fixtures; lightweight subset/semantic checks matched all 51 fixture expectations (46 structural, 5 semantic) and the full 22-module registry instance with 0 mismatches. Full Draft 2020-12 engine validation remains pending |
| AUD-039 | Новая ошибка `unsupported_message` была добавлена в IPC error schema, но не имела положительного fixture | Исправлено: добавлен `ipc-error.valid.unsupported-message`; fixture set расширен до 20 cases (8 positive, 7 structural-negative, 5 semantic-negative) |
| AUD-038 | IPC Protocol Specification перечисляла прежние generic message names, а sender_id не имел однозначной связи с process role/instance | Исправлено: создан IPC Message Catalog, canonical session/operation names согласованы; sender principal задан как `process_role:process_instance_uuid` и сверяется с trusted launch descriptor |
| AUD-037 | Native ABI exposed function groups but lacked a consolidated exact-signature draft, numeric result values and operation/buffer lifetime details | Исправлено на уровне proposed contract: создан Native ABI Function Catalog с C declarations, result values, struct layouts, operation query/cancel, diagnostic buffers and per-function affinity/concurrency. ABI freeze and compile/layout tests remain pending |
| AUD-036 | Headless Engine Host is used by Build Worker, but launch authorization and runtime-manifest binding were not explicit in the Build/Engine Host contract | Исправлено: Build Worker requests a headless session through authenticated IPC; Editor-side Build Supervisor issues a ProcessGrantId bound to the verified Engine Host executable and current job/session |
| AUD-035 | Native Core называл thread affinity терминами thread-safety, тогда как Native ABI использовал отдельные affinity labels; это смешивало две независимые гарантии | Исправлено: единые affinity labels (`AnyThread`, `EngineThread`, `SimulationThread`, `RenderThread`) согласованы; concurrency guarantees (`ThreadSafe`, `SerializedByEngine`, `WorldLocked`) описываются отдельно |
| AUD-034 | Project Intelligence использовал Core Commands/Transactions по тексту, но не декларировал dependency edge и не имел отдельного stable error/recovery catalog | Исправлено: добавлена dependency `forge.project.intelligence` → `forge.core` in-process, обновлена contract matrix, добавлены ownership and stable diagnostic categories |
| AUD-033 | Engine Host был process-level частью TDD/Architecture, но отсутствовал как отдельный process-host module; Editor/Build Worker process dependencies were incomplete in the registry | Исправлено: добавлен `forge.engine.host` passport; Editor → Engine Host/AI/Build/Plugin Host IPC and Project Intelligence in-process dependencies are explicit; Build Worker → Engine Host and Engine Host → Asset Worker/Plugin Host IPC edges are registered |
| AUD-032 | UX Specification использовалась как единственный паспорт Editor, а Animation/Plugin/Build не имели достаточно явных стабильных error/recovery categories | Исправлено на уровне документации: создан Editor Module Specification; добавлены explicit error/recovery contracts для Animation, Plugin Host and Build Worker. Runtime behavior remains untested |


| AUD-044 | Managed Game SDK and Managed Runtime did not fully agree on the primary API decision, advanced system surface and Behaviour callback teardown order | Исправлено на уровне документации: OD-008 approved; Entity/Behaviour is primary, advanced ECS is professional layer over the same ECS; system lifecycle/access declarations and exact Behaviour callback order are now documented in SDK and runtime specs, TDD, module API matrix and owner register. Contract tests remain pending |

## 5. Дополнительные находки DOC-03 — schema patterns and process roles

| ID | Проблема | Исправление / статус |
|---|---|---|
| AUD-030 | Module Registry JSON Schema содержала лишнее экранирование в regex для module IDs и SemVer; корректные значения могли не проходить pattern validation | Исправлено: escaping приведён к JSON Schema pattern для точек-разделителей. JavaScript RegExp smoke checks приняли `forge.core`, `0.1.0`, `1.2.3` и отклонили тестовые неканонические значения. Полный Draft 2020-12 validator всё ещё не запускался |
| AUD-031 | Поле `execution_boundary: worker_process` не различало Build Worker, Asset Worker, AI Worker и Plugin Host, из-за чего нельзя было проверить, что IPC edge действительно пересекает границу процессов | Исправлено на уровне архитектурного контракта: добавлено обязательное `process_role` в каждый module passport и JSON Schema; Build Worker и Asset Worker имеют разные роли. Dependency mode теперь проверяется по роли, а не только по broad boundary |

### 5.1 Process-role semantic validation

- `process_role: null` означает reusable library, которую разрешено загружать в одобренные процессы.
- `in_process` допустим, если provider — reusable library либо consumer/provider имеют одинаковый non-null process role.
- `ipc` обязателен между разными non-null process roles.
- Cross-role `in_process`, same-role `ipc`, library → process-hosted dependency, missing dependencies, duplicate IDs and cycles — ошибки semantic validation.
- Registry now declares 22 modules, 22 unique IDs and 21 unique specification paths after adding `forge.engine.host`. Latest repeat static semantic validation: 0 duplicate IDs, 0 missing dependencies, 0 invalid dependency modes and 0 dependency cycles. Full Draft 2020-12 validator remains Not Run.

- Повторная одноразовая semantic validation после добавления `process_role`: 21 modules, 21 unique IDs, canonical ID/SemVer patterns pass, 0 missing dependencies, 0 invalid process-role/dependency-mode edges, 0 cycles; registry содержит 20 unique specification paths.
- Все 9 schema JSON parse, все `$id` уникальны, 66 локальных/относительных `$ref` разрешены. Fixture manifest: 88 unique cases (63 schema-pass, 20 schema-fail, 5 semantic-fail); fixtures не запускались JSON Schema engine.

**Граница доказательств:** pattern smoke checks и custom registry graph checks не являются полной проверкой JSON Schema Draft 2020-12. Специализированный validator и authoritative execution of 88 fixtures remains Not Run.


### AUD-046 — Native ABI overview signature drift

The Native ABI overview used shorthand signatures that no longer reflected the exact Function Catalog for diagnostic UUID output, world update result, asynchronous scene operation IDs, nullable entity UUID input and component buffer sizing. Updated the overview to match the ABI 1.0 catalog and explicitly designated the catalog as the proposed exact-signature inventory. No native header or implementation was generated; ABI layout and runtime tests remain pending.

### AUD-048 — module/API inventory cross-check

A fresh static comparison found exact agreement between the machine-readable module registry and Module API Contract Matrix (22/22 IDs, no missing/extra rows), between the 24 exported Native ABI Function Catalog entries and the ABI overview, and between the 31 IPC command namespace entries, policy rows and argument schema mappings. All 19 common IPC payload definitions are present. This does not constitute C/C++ header compilation, managed interop tests, IPC runtime tests or schema-engine validation.

### AUD-047 — schema graph and fixture manifest integrity recheck

A fresh read-only pass over all 9 published schema files confirmed valid JSON parsing, 9 unique $id values and 66 resolvable local/relative $ref targets. The fixture manifest contains 88 unique fixture IDs (63 schema-pass, 20 schema-fail, 5 semantic-fail expectations); every referenced schema path and schema_ref fragment resolves. This is a structural/reference integrity check only. Authoritative Draft 2020-12 validation, format assertion behavior and execution of all fixtures remain Not Run.

### AUD-045 — IPC schema inventory documentation lag

The IPC Protocol Specification still described common per-message payload schemas as future work even though ipc-message-payloads.schema.json had already been published. Corrected section 12 to enumerate the 19 common payload definitions, 31 command-specific argument definitions and 9 shared primitive definitions. Explicitly retained command-specific result schemas as an open item: the generic response schema validates status/shape but does not yet constrain each command's result object. This is a documentation reconciliation; authoritative Draft 2020-12 validation remains Not Run.

### 5.2 Current registry count reconciliation — 2026-12-21

An earlier audit snapshot recorded 21 modules before Engine Host was added. The current repository registry and Module API Contract Matrix each contain 22 module entries. The current registry has 22 unique IDs and 21 unique specification paths because Platform Contracts and Platform Host share the Platform specification document. A fresh read-only graph check found no duplicate IDs, missing dependencies, invalid process-role/dependency-mode edges or cycles. This supersedes older summary counts; historical entries remain as dated snapshots. This check is not a full JSON Schema validator and is not continuously enforced by CI.


### AUD-049 — registry specification-path coverage and IPC command-result contracts

A fresh read-only comparison of the current module registry against the recursive repository tree confirmed 22 module entries, 21 unique specification paths, and zero missing specification files. The shared Platform specification path is intentional for Platform Contracts and Platform Host. This closes the previously pending path-existence check; it does not certify the completeness or implementation readiness of each specification.

Published `docs/API/schemas/ipc-command-results.schema.json` with 31 command-specific final-result definitions and added an exhaustive command-to-result-schema mapping to the IPC Message Catalog. The mapping rule retains the originating command identifier through asynchronous operations so terminal results can be validated against the correct schema. This closes the missing-documentation/schema-inventory item only. All result schemas are Draft; fixtures, authoritative Draft 2020-12 validation, runtime validation, and protocol freeze remain pending.


### AUD-050 — IPC command-result fixture coverage

Added 62 fixtures for the 31 command-specific final-result schemas: one minimal positive and one missing-required-field negative case per command. The fixture manifest now contains 150 unique IDs (94 schema-pass, 51 schema-fail, 5 semantic-fail). A local lightweight structural smoke-check over the 62 new result fixtures matched all expected outcomes. This check is intentionally limited to the result schema subset and does not replace an authoritative JSON Schema Draft 2020-12 validator; format assertion, all 150 fixtures, and semantic validators remain pending.


### AUD-051 — platform-specific plugin sandbox enforcement requirements

The Security and Plugin SDK specifications required process isolation and acknowledged OS sandboxing, but did not define platform-specific minimum controls or verification gates. Added `docs/Security/Platform-Sandbox-Matrix.md`: Windows 11 first-target requirements (restricted worker identity, AppContainer where compatible, Job Object limits, explicit handle inheritance, brokered filesystem/IPC, default-deny network), future Linux/macOS evaluation requirements, effective-profile reporting, failure behavior and release gates. This is a requirements/verification plan only. No OS sandbox was implemented or tested; plugin execution remains blocked from being described as safely sandboxed until real platform tests pass.


### AUD-052 — consolidated JSON Schema and fixture inventory

Re-read all ten current JSON Schema files across DataFormats, API and Architecture. All ten parse as JSON, declare ten unique `$id` values and contain 100 local/relative `$ref` references; every reference target and pointer resolved in a static traversal. The fixture manifest contains 150 unique IDs: 94 schema-pass, 51 schema-fail and 5 semantic-fail (145 structural plus 5 semantic fixtures). A lightweight structural smoke-check was run for the 62 newly added IPC command-result fixtures and matched their expected outcomes. The other fixtures were not executed as a complete suite. Authoritative Draft 2020-12 validation, format assertion, semantic validator execution and CI enforcement remain pending.


### AUD-053 — accepted IPC operation metadata validation

The generic accepted-response branch previously allowed an arbitrary result object, despite the catalog describing bounded operation metadata. Added the strict `accepted_operation_metadata` definition (phase and cancellable required; bounded optional queue position and acceptance timestamp) and linked the accepted response branch to it. Added one positive and one negative fixture; both matched expected outcomes in a lightweight structural smoke-check. The common IPC payload schema now has 20 definitions. The full schema suite remains unexecuted by an authoritative Draft 2020-12 validator.


### AUD-054 — ECS scheduler and Managed Game SDK execution contract

Cross-review found that the Managed Game SDK described a non-baseline exception for partitioned concurrent execution without exposing an opt-in API, while the ECS module specification listed phases but did not define their order or callback-scoped context rules. Aligned both documents: the first release never invokes one system instance concurrently; partitioned execution is deferred. Added the ordered ECS phases and clarified that PhysicsSync is the ECS/Physics integration boundary, not a second physics step. Defined callback-scoped SystemContext/query/view lifetime and shared structural command-buffer barrier rules. This is a documentation contract alignment; scheduler behavior and concurrency guarantees still require implementation contract tests.


### AUD-055 — explicit ECS/Physics fixed-step ordering

The new ECS phase sequence described PhysicsSync as both synchronization and result collection, while the Physics module only required a deterministic relative phase. Clarified the shared fixed-tick contract: ECS FixedUpdate systems → Physics pre-step sync → one backend fixed step → post-step state/contact publication → ECS PhysicsSync systems. Added a matching acceptance assertion. This removes ambiguity at the module boundary; deterministic runtime behavior still requires adapter conformance tests.


### AUD-056 — module specification error/security contract review

Reviewed the 21 unique specification documents referenced by the 22-module registry and checked their section structure for responsibility, API/ownership, lifecycle, error/recovery, performance and acceptance coverage. Added explicit error/recovery contracts where they were missing or only implicit in ECS, Renderer and Audio specifications. Added explicit security boundaries for Visual Logic, Project Intelligence, Build Worker, Serialization and AI Agent Protocol. Existing platform, native core, scene, resource, asset, physics, animation, input, editor, engine-host and plugin specifications already contained corresponding controls or acceptance coverage. This is a documentation/section-coverage review, not a proof of implementation or runtime enforcement. Exact public signatures, measurable budgets and platform security tests remain open validation work.


### AUD-057 — Managed Game SDK query and system context surface

The SDK described disposable query scopes and callback-scoped SystemContext but did not show their public type shapes. Added stack-only ref struct query/snapshot and enumerator declarations, a fixed SystemPhase enum, stack-only SystemContext and EntityCommandBuffer proposals, and clarified that queries yield Entity handles rather than native component pointers. This reduces ambiguity around lifetime/await safety and structural mutation. The declarations remain Draft pending C# compiler/API analyzer and contract tests; no generated SDK assembly exists.


### AUD-058 — structural command-buffer visibility and reserved entity handles

Clarified the Managed SDK/ECS barrier semantics: command buffers commit atomically at the end of the current system phase before the next phase starts; queued changes are invisible to other systems in the same phase. EntityCommandBuffer.CreateEntity returns a reserved handle that becomes live only after successful commit; failed batches invalidate reserved handles and emit diagnostics. SystemContext now specifies monotonic frame index, zero-based fixed-step index and phase-appropriate delta time. This is a Draft behavior contract; scheduler/command-buffer tests remain pending.


### AUD-059 — Owner Decision OD-008 status synchronization

Updated OD-008 to reflect the current documentation: query lifetime, callback-scoped SystemContext, scheduler phases and structural command barriers are now explicitly described as Draft contracts. Exact public signatures, exception/result conventions, generated XML documentation and compiler/API analyzer validation remain open; the product direction remains approved and the SDK is not frozen. No new owner decision was made.


### AUD-060 — final registry/schema/fixture reference integrity recheck

After the accepted-response metadata and documentation updates, re-read the current repository tree and all ten JSON Schema files. Results: 10 valid JSON documents, 10 unique `$id` values, 101 local/relative `$ref` references and zero unresolved files/pointers. The fixture manifest contains 152 unique IDs (95 schema-pass, 52 schema-fail, 5 semantic-fail); every fixture schema path and `schema_ref` resolves. The module registry contains 22 unique module IDs, 21 unique specification paths and zero missing specification files. This is static syntax/reference/manifest integrity only; it is not authoritative JSON Schema validation or runtime testing.

### AUD-061 — complete IPC command argument/result mapping

Compared the IPC Message Catalog with the command argument and command result schemas. All 31 baseline command IDs have exactly one argument definition and one final-result definition; the catalog contains 62 mapping rows (31 argument + 31 result), 31 unique command IDs and zero mapping mismatches. The argument schema has 9 shared definitions and the result schema has 6 shared definitions in addition to the 31 command-specific definitions. This is a static inventory check; command behavior and payload compatibility remain untested.


### AUD-062 — module API matrix synchronization with Managed Game SDK/ECS

Updated the ECS and Scripting rows of the Module API Contract Matrix to include the newly specified ordered system phases, stack-only SystemContext, typed query snapshots and structural command-buffer surface. This keeps the 22-row matrix aligned with the detailed Managed Game SDK and ECS specifications. Exact implementation signatures remain Draft and require compiler/API analyzer plus contract tests.


### AUD-063 — implementation approval gate versus post-approval validation

The TDD previously required SDK contract tests and a clean integration build as part of the pre-code documentation gate, while also prohibiting code before documentation approval. That created a circular prerequisite. Clarified the sequence: pre-approval requires complete, reviewed Draft API surfaces/signatures, authoritative JSON Schema validation, dependency provenance/license review and prototype acceptance plans. After explicit owner authorization, implementation-stage compiler/API analyzer checks, contract tests, exact per-module signature freeze, dependency lock and clean integration builds run before the corresponding stable package/release. No code is authorized by this clarification; the owner approval gate remains mandatory.


### AUD-064 — authoritative JSON Schema Draft 2020-12 validation

Validated the uploaded repository snapshot (confirmed byte-for-byte against the current GitHub blobs for Project Status, this audit report, TDD 1.2, the fixture manifest and the IPC command-result schema). ZIP CRC test passed. All 10 JSON Schema documents declare Draft 2020-12 and pass the Draft202012Validator metaschema check. All 101 `$ref` references resolve through the validator registry, including cross-file references. Executed the full fixture manifest against each fixture's declared `schema_ref` using Python `jsonschema 4.26.0` with `FormatChecker`: 95 schema-positive fixtures passed, 52 schema-negative fixtures were rejected as expected, and all 5 semantic-negative fixtures passed the schema layer as required by the fixture-set design. Total: 152/152 expected schema-stage outcomes, zero mismatches. The actual module registry also validates against its Draft 2020-12 schema. The 5 semantic-negative cases were not run through a separate semantic validator: no implementation or semantic-validation runner is present in this documentation-only archive. This audit proves schema-stage behavior, not IPC runtime behavior, semantic-rule enforcement, migration execution or engine implementation.


### AUD-065 — semantic fixture invariant smoke-check

Ran a temporary, independent semantic smoke-check for the five semantic-negative fixtures using the invariants described by their fixture IDs: uint64 sequence range, graph function entry-node reference integrity, unique module IDs, dependency target existence and acyclic in-process module dependencies. All five invalid fixtures were rejected by the corresponding predicate. Separately checked the real module registry: 22 module IDs are unique, all dependency targets exist and the in-process dependency graph has no cycles. This is a focused audit script, not a maintained project semantic validator, not a runtime integration test and not a migration test suite. A reusable semantic validation runner remains an implementation/tooling task.

### AUD-066 — validation status reconciliation across documentation

A final consistency pass found current-state text in the Testing Specification, TDD IPC fixture section, documentation index and audit backlog that still described authoritative Draft 2020-12 execution as pending or repeated already-completed schema checks as open work. Updated the active statements to reflect AUD-064 (10/10 schemas, 101/101 references, 152/152 schema-stage fixture outcomes) and AUD-065 (temporary semantic smoke-check only). Historical audit entries were retained as historical snapshots. The remaining DOC-04 work is a maintained semantic-validation runner/CI integration plus executable migration compatibility, upgrade, failure-recovery and preservation tests; no migration behavior or engine runtime is claimed as tested.

### AUD-067 — migration test coverage contract

Added `docs/DataFormats/Migration-Test-Matrix.md` with 17 migration scenarios covering current-version no-op, real one/multi-step upgrades, missing/ambiguous links, downgrade policy, determinism, idempotence, unknown-field preservation, destructive changes, reference integrity, validation failure, crash recovery, concurrency, cancellation, offline schema resolution and hostile input limits. The matrix explicitly does not invent historical schema versions or claim executable migration handlers. It defines fixture evidence and release acceptance; actual migration fixtures, maintained runner and execution remain pending until real schema-version transitions and implementation exist.

### AUD-068 — IPC and owner-decision status reconciliation

The active IPC Message Catalog and IPC Protocol Specification still described authoritative schema execution as pending, despite AUD-064. Updated both to state that schema-stage validation is complete while keeping semantic-layer execution, protocol freeze, platform peer-authentication proof and runtime contract tests open. Updated ADR-0012 to reflect completed schema-stage validation while retaining semantic/migration execution as outstanding. Reconciled the Engine Host passport status with the completed documentation baseline review: lifecycle/API passport review is complete; exact signature freeze and platform prototype validation remain future gates. Historical audit entries and dated snapshots were not rewritten. Project Status now correctly lists OD-008 as approved and OD-001/OD-002 as the only current owner decisions that may later require explicit choices.

### AUD-069 — semantic validation contract coverage

Added `docs/Testing/Semantic-Validation-Catalog.md` with nine stable semantic rule IDs covering IPC uint64 range, graph entry/variable references, module ID uniqueness, dependency existence, process-role/mode compatibility, safe specification paths, dependency DAG and stable identity/reference behavior. Mapped all five existing semantic-negative fixtures to their schema-pass/semantic-fail expectations, and explicitly identified uncovered rules requiring additional fixtures. Defined deterministic execution order, read-only failure behavior, bounded parsing, diagnostics and required boundary tests. This is a documentation contract only; no maintained validator or semantic test execution is claimed.

### AUD-070 — TDD history and testing section structure

The TDD change history contained two misplaced duplicate version labels (1.2.21 and 1.2.22) ahead of later 1.2.38–1.2.40 entries. Removed the duplicate summary blocks, merged the original SDK proposal context into the approved SDK-direction entry, and restored descending history order. Also corrected duplicate section numbering in the Testing Specification after adding the semantic validation contract. No technical behavior or approval state changed.

### AUD-071 — final supporting-document index synchronization

Verified that TDD 1.2 supporting specification map, docs index, Testing Specification and Project Status all reference the new Semantic Validation Catalog and Migration Test Matrix. Confirmed the Testing Specification heading sequence is unique and the TDD history is descending from 1.2.42 through 1.2.1 without duplicate version labels. No code, migration execution or semantic validator implementation is claimed.

### AUD-072 — repository documentation link integrity

Checked all 47 Markdown documents under docs/ plus the root README and CHANGELOG against the current GitHub tree. Parsed 50 relative Markdown file links, resolved dot segments and URI-encoded paths, and confirmed every referenced repository file exists. Result: 50 documents scanned, 50 links checked, zero broken relative links. External URLs and anchor destinations were not network-verified by this check.

### AUD-073 — API freeze sequencing consistency

Clarified the active audit follow-up item for module APIs. The pre-approval documentation gate requires complete logical public surfaces, ownership, behavior and reviewed Draft proposals; exact source-level signatures, generated headers and compiler/contract tests are post-authorization implementation gates before stable packages. This matches TDD section 29 and the Module API Contract Matrix and avoids reintroducing a circular pre-code requirement.

### AUD-074 — duplicate heading scan

Scanned all 48 Markdown documents under docs/ for duplicate exact Markdown heading text within each file. Result: zero duplicate headings across all 48 documents. This structural check complements the focused TDD history ordering and Testing Specification section-numbering corrections in AUD-070; it does not replace prose/API semantic review.

### AUD-075 — final API and registry inventory cross-check

Re-ran exact current-tree comparisons: module registry and Module API Contract Matrix each contain 22 unique IDs with exact set equality; Native ABI Function Catalog and overview contain the same 24 function names; IPC policy, argument-schema and result-schema mappings each contain the same 31 command IDs with exact set equality. No missing or extra entries were found. This is documentation/inventory consistency evidence, not compiled ABI, IPC runtime or contract-test evidence.

### AUD-076 — TDD 1.2 owner review package

Published `docs/TDD/TDD-1.2-Approval-Package.md` as the consolidated review entry point. It summarizes the approved product/architecture baseline, exact documentation validation evidence, remaining implementation/release gates, deferred owner decisions and the two separate approvals required: documentation approval and implementation authorization. The package explicitly states that no implementation has started and that neither approval is inferred. This closes documentation package preparation, not the owner approval gate.

### AUD-077 — owner package evidence refresh

Updated the TDD 1.2 Owner Review Package after its addition increased the repository documentation set to 48 Markdown files under docs/ plus root README and CHANGELOG. The final scan covers 50 documents and 50 relative file links with zero broken links; duplicate-heading scan covers all 48 docs Markdown files with zero duplicates. The package's evidence table now matches these final counts.
