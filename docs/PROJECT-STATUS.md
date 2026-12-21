# Project Forge — Project Status

**Версия статуса:** 1.0  
**Последнее обновление:** 21 декабря 2026  
**Основной репозиторий:** https://github.com/Kefirchik-BAS/Project-Forge  
**Текущая фаза:** TDD 1.2 — документация и архитектурная проверка  
**Реализация кода:** Не начиналась; начало запрещено до отдельного согласования владельца проекта.

## 1. Краткое состояние

| Область | Статус | Что это означает |
|---|---|---|
| Product vision and scope | Baseline | Основные продуктовые требования записаны в TDD |
| Core architecture | Draft baseline | Архитектура описана, часть вопросов требует прототипов |
| Module system | Draft baseline | Добавлена единая спецификация модульных границ |
| Module specifications | Draft | Спецификации подготовлены; идёт перекрёстная проверка |
| Data formats | Draft + schemas | Четыре JSON Schema опубликованы; полная schema validation не запускалась |
| Native ABI / IPC | Draft + schemas | Контракты описаны; implementation tests ещё нет |
| Security | Draft | Модель угроз и политики описаны, platform sandbox не подтверждён |
| Build/dependencies | Draft inventory | Кандидаты записаны; точные lock versions/hashes не зафиксированы |
| UX | Draft | Режимы и рабочие процессы описаны |
| Testing strategy | Draft | Тестовые уровни и gates описаны; CI ещё не создан |
| Code implementation | Not started | Никакого рабочего кода движка пока нет |
| Product owner decisions | Open | Лицензия и коммерческая модель требуют решения владельца |

## 2. Завершено в документационной фазе

- [x] TDD 1.2 подготовлен как общий архитектурный baseline.
- [x] Architecture, Native Core, Managed Runtime, Renderer, Physics, ECS specifications созданы.
- [x] Scene/Data Formats, Asset Pipeline, Visual Logic specifications созданы.
- [x] Plugin SDK, AI Agent Protocol, Project Intelligence specifications созданы.
- [x] UX, Testing, Security, Build specifications созданы.
- [x] Audio, Input, In-Game UI specifications добавлены.
- [x] Native ABI и IPC protocol specifications добавлены.
- [x] Coordinate system and units document добавлен.
- [x] JSON Schema для project, scene, prefab, graph, IPC envelope и IPC error добавлены.
- [x] Dependency inventory и supply-chain review policy добавлены.
- [x] Owner Decisions Register создан.
- [x] Cross-document audit report создан и дополнен.
- [x] Главный README связан с TDD, аудитом и owner decisions.
- [x] Добавлен CHANGELOG с историей документационных изменений и фактическими проверками.

**Важно:** «создано» означает, что документ находится в репозитории. Это не означает, что все его положения прошли технический эксперимент или окончательное утверждение.

## 3. Текущая работа

**Текущий workstream: DOC-03 — Cross-document consistency and contract hardening.**

DOC-02 (Module system and engineering governance) завершил основной baseline: модульные границы, реестр, зависимости, process modes и правила документации функций зафиксированы. Дальше проверяется их согласованность со всеми остальными спецификациями.

- [x] Определить различия Subsystem / Module / Assembly / Plugin.
- [x] Создать реестр модулей и матрицу контрактов.
- [x] Добавить отдельные Platform, Resource Management, Animation и Serialization specifications.
- [x] Добавить явные lifecycle/ownership/performance/error/test addenda для модулей.
- [x] Опубликовать machine-readable registry 21 модуля и JSON Schema.
- [x] Выполнить одноразовую статическую проверку: уникальность ID, разрешение внутренних dependencies, корректность execution modes, отсутствие cross-boundary in-process edges и cycles.
- [x] Проверить существование всех 20 уникальных specification paths из module registry.
- [x] Найти и устранить две потенциальные dependency cycles в архитектурных документах.
- [x] Определить направление зависимостей и запрет циклов.
- [x] Описать module lifecycle, ownership, failure isolation и versioning.
- [x] Установить обязательное документирование каждой функции.
- [x] Установить Definition of Done и требования к work log.
- [x] Проверить наличие явных контрактов purpose, dependencies, ownership, lifecycle, errors, performance, tests and acceptance в module specifications; cross-cutting UX/Security documents проверяются по их собственным критериям.
- [x] Исправить дублирующую ссылку в docs index и распределение JSON Schema по фактическим каталогам.
- [x] Удалить повторно вставленные идентичные contract sections в Serialization, Animation, Input и Visual Logic.
- [x] Выполнить повторный duplicate-heading/paragraph scan по 30 основным спецификациям и индексам: повторных заголовков и длинных повторяющихся параграфов не обнаружено.
- [x] Добавить в TDD явный approval gate: согласование документации плюс отдельное разрешение на реализацию.
- [x] Добавить Platform.Host IProcessService в Build Worker dependency graph и описать ограниченный запуск toolchain binaries.
- [x] Согласовать Native ABI buffer token, buffer pointer lifetime, diagnostics-after-shutdown semantics и canonical function names между ABI, Native Core и TDD.
- [x] Добавить AI Tool Catalog и отдельный Execute tier для build/test, разграничив Apply, Execute and Destructive/System.
- [x] Назначить Editor-side Build Supervisor единственным issuer для ProcessGrantId; worker/AI/model не могут выпускать или расширять grants.
- [x] Уточнить Native ABI UUID representation, component input byte length, SaveScene path restrictions and world update/step semantics.
- [x] Согласовать process topology и IPC/security boundaries для Asset Worker, AI Worker/Tool Broker и runtime Plugin Host.
- [x] Добавить Build Worker → Asset Worker IPC dependency и расположить asset cook после запуска headless Engine Host/Resource Manager.
- [x] Уточнить Visual Logic Graph schema: функции, события, параметры и exposed parameters; определить offline `$ref` and format-assertion requirements.
- [x] Создать machine-readable schema fixture set: 19 positive/negative structural and semantic cases.
- [x] Статически проверить JSON syntax всех 7 schema files, уникальность `$id`, Draft 2020-12 declarations, разрешение локальных `$ref` (включая prefab → scene) и наличие schema paths для всех fixtures.
- [x] Ужесточить Module Registry schema для canonical IDs/SemVer и описать safe repository-relative specification path checks.
- [x] Добавить module passport metadata в registry: stable ID, contract version, status, kind, execution boundary, dependencies, external contracts and specification path.
- [x] Проверить и согласовать Build Worker → Platform.Host dependency и process execution contract в TDD, Architecture, Module Registry, Platform, Build и Security.
- [ ] Проверить согласованность остальных терминов, API names, ошибок, versioning и lifecycle между документами.
- [ ] Подключить постоянный module manifest validator и dependency-cycle check к CI после начала implementation infrastructure.
- [ ] Запустить 19 schema fixtures через специализированный Draft 2020-12 validator; отдельно подтвердить `$ref` resolution, format assertion, IPC uint64 and graph semantic validation.
- [ ] Запустить module registry semantic validator для canonical IDs, safe paths, uniqueness, dependency existence and DAG.
- [ ] Свести открытые вопросы в единый блокер-лист с приоритетами и владельцами.
- [ ] Подготовить единый пакет TDD 1.2 для owner review.

## 4. Следующие workstreams

| ID | Работа | Приоритет | Условие начала |
|---|---|---:|---|
| DOC-03 | Полный cross-document audit и устранение противоречий | P0 | Текущая фаза |
| DOC-04 | JSON Schema validator + fixtures + migration cases | P0 | Текущая фаза |
| DOC-05 | Module passports and API contract matrix | P0 | Текущая фаза |
| DOC-06 | Final TDD 1.2 approval package | P0 | После DOC-03–05 |
| OWNER-01 | Решение по лицензии репозитория | P1 | До публичного релиза/внешнего вклада |
| OWNER-02 | Коммерческая модель | P1 | До публичного объявления продукта |
| SPIKE-01 | Native hostfxr lifecycle and ABI proof | P1 | Только после согласования документации |
| SPIKE-02 | Avalonia viewport embedding proof | P1 | Только после согласования документации |
| SPIKE-03 | bgfx/shader toolchain clean build | P1 | Только после согласования документации |
| SPIKE-04 | Box2D/Jolt adapter scheduling proof | P1 | Только после согласования документации |
| IMPL-01 | Build infrastructure and CI | P0 | После согласования документации и отдельного разрешения |

## 5. Технические вопросы, требующие прототипа

Это не забытые задачи и не повод сейчас писать код. Они сознательно отмечены как Validation Required:

- .NET hostfxr lifecycle, native/managed ownership, callback lifetime.
- Native viewport embedding inside Avalonia editor.
- bgfx initialization, shader compiler compatibility and packaging.
- Box2D and Jolt integration with Forge Job System.
- Plugin process sandbox guarantees per OS.
- Hot Reload and safe unloading of game assemblies.
- Desktop-to-web runtime portability.

Для каждого proof-of-concept будут отдельная цель, минимальный scope, тестовый сценарий, критерий успеха и решение продолжать/изменить архитектуру.

## 6. Продуктовые решения владельца

Открыты в Owner Decisions Register:
- OD-001: лицензия исходного кода.
- OD-002: коммерческая модель.

Остальные вопросы пока зафиксированы как baseline или рекомендация и не требуют прерывать текущую документационную работу.

## 7. Правила обновления этого файла

- Обновлять при завершении/начале каждого workstream.
- Не ставить Done без commit и проверяемого результата.
- Для тестов указывать Passed / Failed / Not Run, а не общую фразу «проверено».
- Отдельно указывать, если результат основан только на чтении документации.
- Не удалять старые записи из Work Log; исправления добавлять новой записью.
- Перед передачей работы пользователю указывать готовое, текущее, следующее и блокеры.

## 8. Work Log

### 2026-12-21 — DOC-03 (continued)
- Статическая проверка подтвердила: все 7 schema JSON parse, все `$id` уникальны, все `$ref` разрешаются через локальные schema files; fixture set содержит 19 корректно разобранных cases и все schema paths существуют. Полная Draft 2020-12 validation не запускалась.
- Добавлен AI Tool Catalog с permission tier, side effects and execution boundaries; build.run/test.run выделены в Execute и требуют host authorization, Build Worker grants ограничены toolchain manifest или hash-bound artifact текущего job.
- Выполнен repository-wide duplicate heading/long-paragraph scan по 30 основным документам (module specs, architecture, API, TDD, security, testing, docs index): повторных заголовков и длинных дублирующихся параграфов не обнаружено.
- Module Registry schema patterns tightened for canonical dot-separated IDs and SemVer; safe relative specification paths defined as semantic validation.
- Создан `tests/Contract/SchemaFixtures/fixtures.json`: 19 тест-кейсов (7 positive, 7 structural-negative, 5 semantic-negative); выполнение validator ещё не запускалось.
- Visual Logic schema contract расширен GraphFunction/GraphEvent/GraphParameter/ExposedParameter; добавлены offline `$ref` resolution, format assertion and semantic validation requirements в Serialization/Testing.
- Process topology audit выявил отсутствующий Asset Worker в process list и недоопределённую host-side AI tool authority; добавлены Asset Worker, AI Worker → Project Intelligence/Tool Broker и Engine Host ↔ Plugin Host IPC paths, синхронизированы TDD/Architecture/IPC/Security/module specs.
- Native ABI contract дополнен 16-byte ForgeUuid (RFC 9562/network order), explicit component payload length, project-relative SaveScene path validation и раздельной семантикой frame update/single fixed step.
- Native ABI audit обнаружил отсутствие buffer_token в ForgeBuffer при наличии Forge_ReleaseBuffer; добавлен токен и описан lifetime pointer до release/shutdown.
- Согласованы thread-local diagnostics functions после shutdown и canonical ABI names между Native ABI, Native Core и TDD.
- После добавления Build → Platform.Host выполнена повторная статическая проверка registry: 21 уникальный module ID, отсутствуют unresolved dependencies и dependency cycles.
- Обнаружено, что Build Worker использует компиляторы и инструменты, но не имел явной зависимости от Platform.Host; добавлен IProcessService contract и синхронизированы TDD, Architecture, Module Registry/Matrix, Platform, Build и Security.
- Обнаружены повторно вставленные дублирующие секции в Serialization, Animation, Input и Visual Logic; повторные копии удалены, оригинальные контракты сохранены.
- В TDD добавлен раздел 29 с обязательными критериями завершения документации и отдельным approval gate перед реализацией.
- Проверка дублирования выполнена для четырёх затронутых документов; полный repository-wide duplicate-content scan ещё не проводился.

### 2026-12-21 — DOC-03 (continued)
- Cross-check обнаружил дублирующую ссылку на module registry и ошибочную классификацию `module-registry.schema.json` как DataFormats schema; docs index исправлен.
- Повторно просмотрены module registry, contract matrix, Plugin SDK, AI Agent Protocol, Project Intelligence, Build, IPC и Native ABI: process boundaries и внешние контракты сопоставлены; несогласованности по этим проверенным участкам не обнаружены.
- Полная JSON Schema Draft 2020-12 validation не запускалась; задача остаётся открытой.

### 2026-12-21 — DOC-02 (continued)
- Cross-audit выявил потенциальные циклы Core ↔ Platform и Resource Management ↔ Asset Pipeline; dependency inversion и ownership direction исправлены в документации.
- Добавлены явные lifecycle/performance/ownership/error/test addenda для модулей.
- Машиночитаемый реестр дополнен явным различием in_process и ipc; проверена согласованность process boundaries.

### 2026-12-21 — DOC-02
- Добавлена спецификация модульной системы.
- Добавлен реестр модулей и матрица архитектурных зависимостей.
- Добавлены отдельные Platform, Resource Management, Animation и Serialization specifications.
- Добавлен стандарт разработки, комментариев функций и Definition of Done.
- Создан единый status tracker.
- Добавлен CHANGELOG для заметных изменений.
- Код движка не создавался.
- Техническая сборка и тесты не запускались.
- Добавлен CHANGELOG, отражающий фактические изменения и ограничения проверок.
- Финально проверены дерево репозитория, JSON syntax, module registry graph и навигационные ссылки.
- Финальная статическая проверка репозитория: 46 файлов в дереве; все 8 JSON-файлов успешно разобраны; 21 уникальный module ID; все внутренние зависимости разрешены; все dependency modes заданы; некорректных in-process process-boundary edges и циклов нет; все 20 уникальных specification paths существуют; проверены ссылки README и docs index (относительный ../CHANGELOG.md корректно ведёт в корень репозитория). Это одноразовая проверка, не CI и не полноценный JSON Schema Draft 2020-12 validator.
