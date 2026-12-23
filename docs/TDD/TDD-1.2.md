# Project Forge — Technical Design Document 1.2

**Статус:** Approved Architecture Baseline (owner-approved; implementation in progress)  
**Версия:** 1.2  
**Дата:** 21 декабря 2026  
**Репозиторий:** https://github.com/Kefirchik-BAS/Project-Forge  
**Предыдущая версия:** TDD 1.1

> Этот документ фиксирует базовую архитектуру и решения для подготовки реализации. Он не означает, что код уже существует или что перечисленные технологии прошли интеграционную сборку именно в Project Forge. Точные версии пакетов и commit SHA сторонних библиотек будут зафиксированы в dependency lock после проверки сборки на целевой платформе. Реализация требует двух отдельных решений владельца: согласования документационной базы и явного разрешения начать разработку. Оба решения получены 21 декабря 2026 (OD-009/OD-010); M1 build infrastructure находится в работе.

---

## 1. Назначение продукта

Project Forge — универсальный игровой движок с визуальным редактором, ориентированный на создание 2D-, 2.5D- и 3D-игр. Продукт должен быть доступен начинающим пользователям, но не ограничивать разработчиков, которым нужны код, профилирование и расширение системы.

### 1.1 Продуктовые цели

1. Создание игрового проекта без ручной настройки сложной инфраструктуры.
2. Редактирование сцен, объектов, компонентов, ресурсов и анимаций.
3. Визуальное программирование наряду с C#.
4. Запуск игры из редактора и отдельная сборка игры без редактора.
5. Инструменты анализа проекта, автоматической проверки и безопасного исправления.
6. AI Studio для создания и изменения сцен, ассетов, графов, кода и игровых систем по текстовым и голосовым заданиям.
7. Поддержка локальных и облачных AI-провайдеров на равных правах.
8. Расширение через плагины, шаблоны и локальные пакеты.
9. Предсказуемые обновления, миграции, резервные копии и восстановление.

### 1.2 Не является целью первого релиза

- Одновременная реализация всех платформ и всех типов игр.
- Полный набор профессиональных инструментов для каждой отрасли 3D-производства.
- Обязательная облачная инфраструктура.
- Запуск стороннего кода с неограниченными правами.
- Автоматическое применение ИИ любых изменений без проверки и отката.

---

## 2. Принципы проектирования

- **Vertical slice first:** сначала полностью работающий путь от создания проекта до запуска игры.
- **2D-first, not 2D-only:** первый полноценный игровой конвейер — 2D; архитектура учитывает 2.5D/3D.
- **Один публичный игровой язык:** C#.
- **Backend abstraction:** игровые системы не зависят напрямую от bgfx, Box2D или Jolt.
- **Process isolation:** редактор, Engine Host и сторонние плагины не обязаны находиться в одном процессе.
- **Local-first:** проект и базовые функции доступны без облака.
- **Undoable operations:** действия редактора и ИИ должны быть отменяемыми, где это технически возможно.
- **Explicit permissions:** операции с файлами, зависимостями, командами и внешними сервисами ограничены разрешениями.
- **Observable quality:** функции имеют тесты, метрики, диагностические сообщения и критерии приёмки.
- **No false readiness:** неподтверждённая функция не маркируется как готовая.

---

## 3. Целевые платформы и системные требования

### 3.1 Приоритет платформ

| Приоритет | Платформа | Статус |
|---|---|---|
| 1 | Windows 11 x64 | Официальная платформа разработки, тестирования и desktop-релиза |
| 2 | Windows 10 22H2 x64 (legacy) | Best-effort compatibility only; no OS security support from Microsoft |
| 3 | Linux x64 | После стабилизации Windows |
| 4 | macOS ARM64/x64 | После стабилизации Windows |
| 5 | WebAssembly export | Отдельный этап; не равен запуску редактора в браузере |
| 6 | Mobile/консоли | Не входят в первый релиз |

### 3.2 Предварительный профиль Windows

**Официальный профиль первой desktop-сборки:**
- Windows 11 x64 на поддерживаемой Microsoft версии.

**Legacy compatibility profile:**
- Windows 10 22H2 x64 может использоваться для дополнительной совместимости, но не является рекомендуемой безопасной ОС: обычная поддержка Windows 10 Home/Pro завершилась 14 октября 2025 года. Совместимость Forge с Windows 10 не означает поддержку самой ОС.

**Аппаратные ориентиры:**
- CPU x64 с поддержкой SSE2;
- 16 GB RAM;
- GPU с поддерживаемым bgfx backend и актуальным драйвером;
- 10 GB свободного места для редактора и базовых инструментов; проекты и кэш требуют дополнительного места.

**Рекомендуемый профиль:**
- Windows 11 x64;
- 8 физических CPU-ядер или эквивалентная производительность;
- 32 GB RAM;
- GPU с 8 GB VRAM или больше;
- SSD/NVMe.

Это стартовые продуктовые ориентиры, а не результаты нагрузочного тестирования. Окончательные минимальные требования должны быть подтверждены тестами первого релизного кандидата. Система с 10 GB VRAM, как и RTX 3080, должна входить в тестовую матрицу, но не является единственной целевой конфигурацией.

### 3.3 Ограничение первого релиза

Первая официальная сборка оптимизируется и сертифицируется прежде всего для Windows x64. Поддержка других ОС не должна заявляться только на основании того, что отдельная библиотека их поддерживает.

---

## 4. Технологическая база

| Область | Базовое решение | Комментарий |
|---|---|---|
| Native core | C++20 | C++ для ядра, платформенного слоя и низкоуровневых backend |
| Managed | .NET 10 LTS / C# 14 | LTS-линия; обновления SDK и patch должны быть актуальными |
| Editor UI | Avalonia 12 | Точная стабильная patch-версия фиксируется перед сборкой |
| Renderer | bgfx | Используется только через Forge Renderer API |
| 2D physics | Box2D 3.2.0 candidate | C API; адаптер Forge Physics; exact source hash locked after integration build |
| 3D physics | Jolt Physics 5.7.0 candidate | C++; адаптер Forge Physics; exact source hash locked after integration build |
| Audio | miniaudio | Первый backend; Forge Audio API скрывает реализацию |
| Build | CMake + MSBuild/dotnet | CMake для Native, .NET SDK для Managed |
| IPC | Named Pipes (Windows), Unix Domain Sockets (Unix) | Версионируемый framed protocol |
| Project metadata | JSON | Человекочитаемые данные и manifests |
| Asset index | SQLite | Локальный индекс, не источник истины для содержимого проекта |
| Tests | Native unit/integration + .NET test projects + E2E | Автоматизация в CI |

### 4.1 Политика фиксации версий

- Для библиотек с релизами используется стабильный релиз, а не плавающая ветка.
- Для библиотек, где стабильный релиз не даёт достаточной гарантии, фиксируется проверенный commit SHA.
- Зависимости и лицензии регистрируются в `third_party/manifest`.
- Обновление зависимости выполняется отдельно, с changelog, тестами и возможностью отката.
- Не использовать nightly/pre-release в релизном runtime без отдельного ADR.
- Не включать бинарные файлы неизвестного происхождения.

### 4.2 Проверенные исходные сведения на дату документа

- .NET 10 обозначен Microsoft как LTS и поддерживается до ноября 2028 года: https://dotnet.microsoft.com/en-us/platform/support/policy
- Документация Avalonia 12 рекомендует .NET 10: https://docs.avaloniaui.net/docs/avalonia12-breaking-changes
- bgfx заявляет несколько графических backend, включая Direct3D 11/12, Vulkan, Metal, OpenGL и WebGL 2: https://github.com/bkaradzic/bgfx
- Box2D 3.2.0 опубликован как стабильный релиз; библиотека использует C API: https://github.com/erincatto/box2d/releases
- Jolt — многопоточная C++ библиотека физики с MIT-лицензией: https://github.com/jrouwe/JoltPhysics
- miniaudio — кроссплатформенная библиотека аудио без внешних зависимостей, public domain/MIT: https://miniaud.io/

Ссылки подтверждают заявленные upstream-возможности и не заменяют интеграционные тесты Project Forge.

---

## 5. Высокоуровневая архитектура

Проект использует гибридную архитектуру Native C++ + Managed .NET.

### 5.1 Процессы

1. **Forge Editor** — UI, рабочие пространства, инспекторы, Asset Browser, визуальные редакторы, Project Intelligence и AI Studio UI. В Editor размещается authoritative Tool Broker/Policy Engine/Transaction Manager.
2. **Forge Engine Host** — игровой runtime, Native Core, ECS, renderer, physics, audio и managed game runtime.
3. **Forge Plugin Host** — отдельный процесс для каждого стороннего плагина или изолированной группы плагинов.
4. **Forge Build Worker** — отдельный процесс сборки и запуска одобренных test jobs, чтобы длительная компиляция/проверки не блокировали UI.
5. **Forge Asset Worker** — отдельный ограниченный процесс для импорта и обработки недоверенных исходных assets.
6. **Forge AI Worker** — отдельный процесс для agent orchestration и локальных/облачных provider adapters; tool requests выполняются только через host-side broker.

### 5.1.1 Logical process roles

Широкий тип `execution_boundary` не различает несколько независимых worker processes. Поэтому каждый модуль дополнительно фиксирует `process_role` в machine-readable registry:

| Process role | Modules |
|---|---|
| `engine_host` | Engine Host composition root; Resources, Scene, Renderer, Physics, Animation, Audio, Input, In-Game UI, Scripting, Visual Logic |
| `editor` | Editor, Project Intelligence |
| `build_worker` | Build |
| `asset_worker` | Asset Pipeline |
| `ai_worker` | AI orchestration/provider worker |
| `plugin_host` | Plugin Host; отдельные process instances по plugin/trust group |
| `null` | Reusable libraries: Platform.Contracts, Core, Platform.Host, Serialization, ECS |

Dependency mode rules:
- `in_process`: provider is a reusable library (`process_role: null`) or both modules share the same non-null role;
- `ipc`: modules have different non-null roles;
- a reusable library cannot depend on a process-hosted module;
- broad `worker_process` does not mean two modules share one process: Build Worker and Asset Worker are separate roles and communicate only over IPC.

`process_role` is a logical deployment role, not an operating-system PID. Plugin Host may have multiple isolated process instances under the same role.

### 5.2 Границы ответственности

**Editor**
- отображает состояние проекта;
- формирует команды и транзакции;
- показывает диагностику;
- не владеет памятью игровых объектов runtime;
- не загружает сторонние плагины в свой процесс;
- содержит Build Supervisor, который проверяет toolchain/job artifact grants и выдаёт ProcessGrantId по authenticated IPC; AI Worker не может выпускать или повышать эти grants.

**Engine Host**
- владеет игровым миром и ресурсами runtime;
- выполняет симуляцию и рендеринг;
- загружает игровые C# сборки;
- отправляет редактору события, статистику и диагностические данные.

**Build Worker**
- запускает только toolchain binaries из verified manifest и hash-bound artifacts текущего build/test job;
- запрашивает asset cook у Asset Worker по IPC до упаковки, не вызывая importer internals напрямую;
- для headless runtime validation запрашивает Engine Host session; запуск verified Engine Host executable разрешается только отдельным ProcessGrantId от Editor-side Build Supervisor;
- использует argv, bounded environment/output/resources, timeout and process-tree cancellation;
- не принимает arbitrary shell commands or executable paths.

**Asset Worker**
- получает исходные данные через разрешённые project-root file capabilities или session-scoped transfer IDs;
- выполняет import/convert/validate в ограниченных ресурсах;
- регистрирует готовые outputs в Resource Manager через IPC;
- не получает произвольный доступ к файловой системе.

**AI Worker**
- строит планы и формирует typed tool requests;
- получает только минимальный разрешённый контекст;
- не выполняет прямую запись в проект и не владеет policy/transaction authority;
- вызывает Editor Tool Broker через IPC.

**Native Core**
- жизненный цикл;
- потоки и задачи;
- время;
- события;
- память;
- ECS;
- ресурсы;
- платформенные адаптеры;
- C ABI.

**Managed Runtime**
- публичный C# SDK;
- игровые скрипты;
- managed-инструменты runtime;
- сериализация и интеграция с редактором там, где это оправдано.

### 5.3 Схема взаимодействия

```text
+----------------------+ <--- IPC ---> +-------------------------+
|     Forge Editor     |                |     Forge Engine Host   |
| Avalonia / C#        |                | Native Core / ECS        |
| Project Intelligence |                | Renderer / Physics       |
| AI Studio UI / Broker|                | Audio / C# Runtime       |
+----+----------+------+                +-----+-----------+-------+
     |          |                             |           |
     | IPC      | IPC                         | IPC       | C ABI / hostfxr
     v          v                             v           v
+---------+ +-------------+             +-----------+ +------------------+
| AI      | | Build       |             | Asset     | | Managed Game SDK |
| Worker  | | Worker      |             | Worker    | | User C# Assemblies|
+----+----+ +-------------+             +-----------+ +------------------+
     |
     +---- IPC ----> Editor-side Project Intelligence / Tool Broker

Forge Editor / Engine Host <---- IPC ----> Forge Plugin Host(s)
```

Build Worker также вызывает Asset Worker по IPC для asset cooking; Asset Worker использует Resource Manager Engine Host по отдельному IPC contract.

### 5.4 Отказоустойчивость

- Падение плагина не должно завершать редактор.
- Падение Engine Host не должно уничтожать файлы проекта.
- Перед массовыми изменениями выполняется транзакционный журнал и/или резервная копия.
- Редактор должен уметь предложить перезапуск Engine Host и восстановить последнее сохранённое состояние сцены.
- Ошибка AI Worker/Provider не должна блокировать ручное редактирование.
- Падение Asset Worker не должно повреждать исходные assets или удалять предыдущие успешные импортированные outputs.

---

## 6. Native Core

### 6.1 Модули

- Core Lifecycle
- Memory/Allocator
- Job System
- Time/Frame Scheduler
- Event Bus
- Logging/Diagnostics
- Command System
- Transaction System
- Platform Abstraction
- ECS
- Resource Handles
- Serialization Bridge
- Native API

### 6.2 Жизненный цикл Engine Host

1. Проверка конфигурации и версии проекта.
2. Инициализация логирования и диагностик.
3. Инициализация платформенного слоя.
4. Создание job system и memory services.
5. Загрузка renderer backend.
6. Инициализация physics/audio по конфигурации проекта.
7. Создание World и загрузка сцены.
8. Запуск managed runtime и игровых сборок.
9. Выполнение фиксированного simulation tick и render loop.
10. Корректное завершение: остановка задач, выгрузка сцен, освобождение ресурсов, запись диагностик.

Каждый этап должен быть обратимым при ошибке. Частично созданный Engine Host не считается успешно запущенным.

### 6.3 Память и владение

- Native heap и GPU resources принадлежат Native Core/соответствующим backend.
- Managed heap принадлежит CLR.
- Между границами передаются handles, значения и явно описанные буферы.
- Нельзя освобождать память не тем компонентом, который её выделил.
- Любой opaque handle имеет тип, поколение и проверку актуальности.
- В debug builds включаются проверки use-after-free, stale handles и двойного освобождения там, где это возможно.

### 6.4 C ABI

- C ABI — единственная публичная граница Native/Managed.
- Используются fixed-width integer, float, POD structs и opaque handles.
- Каждая структура содержит `struct_size` и/или версию, если она может расширяться.
- Исключения C++ не пересекают ABI.
- Ошибка возвращается через стабильный enum и диагностический текст/ID.
- Память, возвращаемая API, освобождается только специальной функцией Forge.
- В ABI запрещены STL, C++ классы, шаблонные типы и неявное владение указателями.

Начальные группы и canonical function names определены в Native ABI Specification:
- Version/diagnostics: `Forge_GetApiVersion`, `Forge_GetLastError`, `Forge_GetDiagnosticId`;
- Engine lifecycle: `Forge_Initialize`, `Forge_Shutdown`, `Forge_GetEngineState`;
- World lifecycle: `Forge_CreateWorld`, `Forge_DestroyWorld`, `Forge_UpdateWorld`, `Forge_StepWorld`;
- Scene: `Forge_LoadScene`, `Forge_SaveScene`;
- Entity/component data: `Forge_CreateEntity`, `Forge_DestroyEntity`, `Forge_GetEntityUuid`, `Forge_GetComponentData`, `Forge_SetComponentData`;
- Frame: `Forge_BeginFrame`, `Forge_RenderFrame`, `Forge_EndFrame`;
- Resource/operations: `Forge_ReleaseBuffer`, `Forge_CancelOperation`.

The Native ABI Specification is authoritative for names and ownership/threading contracts; exact C declarations are published in the generated public header and pass ABI layout tests.

---

## 7. ECS

### 7.1 Базовая модель

Собственная ECS на первом этапе. Основные понятия:
- Entity — стабильный ID сущности;
- Component — данные;
- System — обработка компонентов;
- World — контейнер сущностей, компонентов и систем;
- Query — выборка сущностей по составу компонентов;
- Command Buffer — отложенные изменения структуры мира во время итерации.

### 7.2 Требования

- поколение ID защищает от повторного использования устаревших handles;
- данные компонентов хранятся компактно и по возможности последовательно;
- сериализация не зависит от внутреннего layout памяти;
- редактор обращается к миру через команды и безопасные snapshots;
- системные зависимости задаются явно;
- структурные изменения во время обхода query выполняются через command buffer;
- multi-threading разрешён только при явных правилах доступа к компонентам.

### 7.3 Первоначальные компоненты

Transform, Camera, SpriteRenderer, MeshRenderer, Rigidbody2D, Collider2D, Rigidbody3D, Collider3D, Animator, AudioSource, AudioListener, Light, Script, UIElement, NavigationAgent.

Список расширяемый; не каждый компонент обязан быть доступен в первом 2D milestone.

### 7.4 System scheduler contract

System phases: PreUpdate → FixedUpdate (zero or more fixed-timestep passes) → PhysicsSync → Update → Animation → PostUpdate → RenderPrep. Between FixedUpdate and PhysicsSync, the Physics module performs ECS-to-backend pre-step synchronization, exactly one backend step per fixed tick, and post-step state/contact publication. PhysicsSync systems consume those completed results; they do not execute the solver. Systems declare read/write component access before registration. SystemContext, EntityCommandBuffer, query enumerators and component views are stack/callback-scoped and cannot be retained across callbacks, frames or awaits. Command buffers commit atomically at the end-of-phase barrier before the next phase; queued changes are invisible to other systems in the same phase. EntityCommandBuffer.CreateEntity returns a reserved handle that becomes live only after successful commit; failed batches invalidate reserved handles and emit diagnostics. The first release never invokes one system instance concurrently; user-defined partitioned execution is deferred. Different systems may run in parallel only when access declarations and service capabilities prove the schedule safe.

---

## 8. Renderer

### 8.1 Архитектура

Forge Renderer API → Render Graph → bgfx backend.

Игровые системы не вызывают bgfx напрямую. Backend можно заменить без изменения публичного игрового API.

### 8.2 Функции

- Graphics Device и capability query;
- render targets и resource lifetime;
- Render Graph с явными зависимостями проходов;
- texture, buffer, shader и material resources;
- camera/view management;
- 2D batching и sprite rendering;
- 3D mesh rendering;
- lighting/shadows поэтапно;
- post-processing;
- debug drawing;
- GPU profiling и memory accounting.

### 8.3 Первый renderer milestone

- окно и swap chain;
- очистка кадра;
- камера 2D;
- текстура и sprite;
- alpha blending;
- сортировка слоёв;
- базовый batching;
- resize и DPI handling;
- корректное освобождение GPU ресурсов;
- диагностический overlay FPS/frame time.

### 8.4 Шейдеры

- исходники шейдеров хранятся в текстовом виде;
- сборка выполняется инструментами, закреплёнными для конкретной ревизии bgfx;
- бинарные shader artifacts кэшируются по hash исходника, defines, backend и версии compiler;
- несовместимый shader artifact должен приводить к диагностике и повторной компиляции, а не к аварийному завершению;
- runtime не компилирует пользовательские шейдеры без явного build/import этапа.

### 8.5 Backend и Web

Desktop: выбирать backend по платформе и поддерживаемым возможностям; на Windows первоначально приоритет Direct3D 11 для совместимости, Direct3D 12/Vulkan — после проверки.

Web export не считается гарантированным только потому, что upstream bgfx перечисляет WebGL 2. Для web требуется отдельный тестовый прототип с Emscripten, asset packaging, shader pipeline и ограничениями браузера.

---

## 9. Physics

### 9.1 Общий API

Forge Physics API скрывает backend, но не стирает различия 2D и 3D. В API предусмотрены capability flags и отдельные типизированные интерфейсы.

### 9.2 2D

- Backend: Box2D 3.x.
- Миры 2D независимы от 3D миров.
- Фиксированный шаг симуляции.
- Body, Shape/Collider, Material, Joint.
- Raycast, shape cast, overlap queries.
- Contact events.
- Collision layers/masks.
- Physics debug draw.

### 9.3 3D

- Backend: Jolt Physics.
- Rigid bodies, shapes, constraints.
- Character controller.
- Raycast/shape queries.
- Broadphase/object layers.
- Contact events.
- Debug visualization.
- Ragdoll/vehicle capabilities — поэтапно.

### 9.4 Правила

- Сериализуются параметры Forge, а не внутренние структуры Box2D/Jolt.
- Единицы измерения и преобразование координат документированы.
- Симуляция использует fixed timestep; render interpolation отделена.
- Контакты передаются как события с безопасными идентификаторами.
- Physics backend не изменяет ECS напрямую вне согласованной фазы синхронизации.
- На каждом fixed tick порядок строго задан: ECS FixedUpdate → Physics pre-step sync → backend fixed step → post-step state/contact publication → ECS PhysicsSync. Editor Preview и standalone runtime используют один порядок.

---

## 10. Animation

Подсистемы:
- Sprite animation;
- skeletal animation;
- state machines;
- blend trees;
- animation layers;
- IK;
- animation events;
- retargeting;
- procedural animation.

Первый релизный путь: sprite sheets, frame metadata, animation clips, playback, events и preview. Скелетная анимация и retargeting — последующие milestones.

Asset metadata должна поддерживать pivots, frame duration, directions, layers, attachment points, hitboxes и event markers.

---

## 11. Audio

### 11.1 Backend

miniaudio — базовый backend. Forge Audio API отделяет игровые объекты от реализации аудиоустройств.

### 11.2 Функции

- Audio Device/Engine;
- Audio Source и Listener;
- mixer buses;
- volume/pitch/pan;
- spatial audio;
- streaming;
- basic effects;
- audio events;
- device hot-plug/error recovery.

### 11.3 Требования

Audio callback не выполняет блокирующие операции, файловый ввод-вывод или выделение больших объёмов памяти. Загрузка и декодирование выполняются асинхронно. При отсутствии устройства игра должна корректно работать в silent mode с диагностикой.

---

## 12. Resource и Asset Pipeline

### 12.1 Pipeline

Импорт и обработка выполняются в отдельном Forge Asset Worker. Worker читает только разрешённые project-root inputs или session-scoped transfer IDs, а готовые outputs передаёт Resource Manager через IPC broker. Asset Worker не открывает произвольные пользовательские пути.

Discover → Validate → Import → Convert → Optimize → Generate Metadata → Cache → Register → Reimport.

### 12.2 Поддерживаемые типы

- Изображения: PNG, JPEG, TIFF, EXR; дополнительные форматы после проверки decoder и лицензий.
- 2D: sprite sheets, atlases, nine-slice, tile sets.
- 3D: glTF/GLB как предпочтительный interchange; FBX — через проверенный importer с явным учётом лицензии и ограничений.
- Аудио: WAV, OGG, FLAC; MP3 — только при наличии корректного decoder и проверки лицензирования.
- Видео: отдельный optional importer, не блокирующий базовый релиз.
- Шрифты: TTF/OTF.
- Материалы, шейдеры, анимации, сцены и prefab.

### 12.3 Идентичность и зависимости

- UUID — идентификатор ресурса; путь не является идентичностью.
- Asset database — индекс, который можно пересоздать из файлов.
- Import settings хранятся рядом с проектным описанием ресурса.
- Reimport детерминирован для одинакового источника, настроек и версии importer.
- Hash используется для кэша и обнаружения изменений.
- Broken reference отображается как диагностика и не удаляется автоматически.

### 12.4 AI asset workflow

ИИ может создавать draft assets и metadata, но перед применением выполняются:
- проверка формата;
- проверка размера и целостности;
- проверка ссылок;
- просмотр пользователем;
- запись операции в transaction journal.

---

## 13. Scene, Prefab и Project Formats

### 13.1 Форматы

- `.forgeproj` — проект;
- `.forgeScene` — сцена;
- `.forgePrefab` — prefab;
- `.forgeAsset` — описание импортированного ресурса;
- `.forgeGraph` — visual logic graph;
- `.forgeAnim` — animation clip/state machine;
- `.forgeMat` — материал;
- `.forgeShader` — shader source/metadata;
- `.forgeTemplate` — template manifest;
- `.forgePlugin` — plugin package manifest;
- `.forgePackage` — пакет ресурсов/расширений.

### 13.2 Общие поля

- `schema_version`;
- `id` (UUID);
- `type`;
- `name`;
- `dependencies`;
- `content_hash` или checksum, если применимо;
- `metadata`.

### 13.3 Правила форматов

- Редактируемые данные хранятся в JSON с UTF-8.
- Большие/оптимизированные runtime данные могут быть бинарными.
- Unknown fields сохраняются при чтении/записи, где возможно.
- Миграция выполняется копированием/backup исходного файла до изменения.
- Путь хранится относительно корня проекта, если это возможно.
- Абсолютные пути и machine-specific settings не должны попадать в portable project без явного согласия.

Нормативные JSON Schema Draft 2020-12 размещены в `docs/DataFormats/schemas/`; scene/project/prefab/graph serializer обязан валидировать данные по соответствующей схеме. Правила миграций описаны в Scene Format Specification.

---

## 14. Managed Runtime и C# SDK

### 14.1 Роль

C# — основной язык игровых скриптов. Игровые сборки загружаются Engine Host в CLR, который поднимается через официальный native hosting API .NET.

### 14.2 API

Публичные интерфейсы и классы должны покрывать:
- Engine;
- World;
- Entity;
- Component;
- Scene;
- Asset;
- Input;
- Physics;
- Animation;
- Audio;
- UI;
- Events;
- Debug/Diagnostics.

Публичный SDK не раскрывает Native pointers и backend-типы.

### 14.3 Сборки и отладка

- Каждая игра компилируется в отдельную managed assembly.
- Версия SDK фиксируется в проекте.
- Ошибки компиляции и runtime exceptions отображаются в редакторе с привязкой к скрипту.
- Hot Reload рассматривается как возможность, но не обещается до проверки ограничений CLR и ссылок на объекты.
- Безопасная перезагрузка игрового scripting context должна иметь стратегию сохранения/восстановления состояния.
- Пользовательские сборки не получают автоматически доступ к редактору, файловой системе хоста или сетевым секретам.

### 14.4 Ошибки

Исключение пользовательского скрипта не должно разрушать Native Core. Исключения перехватываются на managed boundary, преобразуются в диагностику и привязываются к entity/script/stack trace.

---

## 15. Visual Logic

### 15.1 Модель

Graph → Node → Port → Connection → Variable → Function → Event.

Узлы имеют строгие типы. Соединения проверяются до запуска.

### 15.2 Компиляция и исполнение

Graph Validator → Type Checker → Intermediate Representation (IR) → Runtime Module.

На первом этапе используется IR runtime, а не генерация C# исходника для каждого графа. Это позволяет обеспечить одинаковую семантику в editor preview и game runtime. C# code generation может быть добавлен позже как дополнительная возможность.

### 15.3 Требования

- строгая типизация;
- проверка незаполненных обязательных входов;
- обнаружение несовместимых типов;
- поиск недостижимых узлов;
- контроль циклов и лимитов исполнения;
- debugger: breakpoints, step, variable inspection;
- custom nodes через SDK;
- версионирование графов и миграции.

---

## 16. Project Intelligence

Подсистема автоматически проверяет код, визуальные графы, структуру проекта и зависимости.

### 16.1 Анализаторы

- Code Analysis: compiler errors, warnings, unused symbols, complexity, duplication, API misuse.
- Graph Analysis: invalid ports, missing references, unreachable nodes, unsafe cycles.
- Architecture Analysis: dependency direction, cycles, module boundaries.
- Asset Analysis: broken references, duplicate imports, unsupported formats, missing metadata.
- Project Organization: naming, folder structure, orphaned files, large modules.
- Performance Hints: expensive operations and suspicious allocations.
- Documentation Hints: missing descriptions and stale docs.

### 16.2 Режимы

1. Analyze — только отчёт.
2. Preview — план изменений с перечнем файлов и diff.
3. Apply — применение через транзакцию с backup и rollback.

Удаление файлов, изменение публичного API, массовое перемещение и добавление зависимостей требуют отдельного подтверждения.

### 16.3 Архитектура

Analysis Coordinator → Specialized Analyzers → Diagnostics Store → Suggestion Engine → Change Planner → Transaction Manager → Apply/Rollback.

Анализ выполняется в фоне и инкрементально. UI не блокируется.

---

## 17. AI Studio и агенты

### 17.1 Равноправные провайдеры

- Local Provider;
- Cloud Provider;
- Custom Provider.

Model Router выбирает модель по задаче, доступности, качеству, скорости, стоимости и пользовательским настройкам. Локальная работа не должна требовать входа в облачный аккаунт.

### 17.2 Агенты

- Coordinator;
- Game Designer;
- Programmer;
- Artist;
- Animator;
- Level Designer;
- Audio Designer;
- QA/Tester;
- Project Organizer.

Агенты — роли и наборы инструментов, а не произвольные процессы с безграничными правами.

### 17.3 Инструменты

- project.inspect / validate;
- project.organize.preview / apply;
- scene.create / modify / validate;
- asset.generate / import / inspect;
- animation.create;
- graph.create / validate;
- script.create / refactor / validate;
- build.run;
- test.run;
- diagnostics.get.

### 17.4 Политика доступа

- Read — анализ и контекст.
- Draft — подготовка изменений без применения.
- Apply — применение после подтверждения или в рамках заранее заданных безопасных правил.
- Execute — build.run/test.run в ограниченном Build Worker; подтверждение каждого запуска по умолчанию, без arbitrary shell/process access.
- Destructive/System — удаление, установка зависимостей, системные команды и действия вне корня проекта требуют отдельного подтверждения.

ИИ не обращается напрямую к памяти Native Core. Все изменения проходят через инструменты, API, валидацию и транзакции. Каждое действие журналируется.

### 17.5 Контекст и приватность

- Пользователь явно выбирает локальные и облачные модели.
- Для облачного запроса показывается, какие данные проекта отправляются.
- API keys хранятся в системном secure storage.
- Секреты и файлы, исключённые пользователем, не передаются в контекст.
- Должны быть лимиты времени, токенов, стоимости и параллельных задач.

---

## 18. Plugin System

### 18.1 Типы плагинов

Editor, Runtime, Importer, Exporter, Renderer, Physics, AI Provider, AI Agent, Template Pack, Asset Tool.

### 18.2 Manifest

Минимальные поля:
- plugin UUID;
- name, version, author;
- plugin type;
- engine compatibility range;
- SDK version;
- entry point;
- dependencies;
- permissions;
- license;
- package hash;
- signature metadata, если подпись предоставляется.

### 18.3 Изоляция

- Сторонние плагины запускаются вне процесса Editor.
- IPC protocol versioned.
- У каждого плагина ограниченные права, timeout, memory/CPU budget (где поддерживается) и cancellation.
- Editor может отключить зависший плагин.
- Плагин не получает произвольный доступ к файлам проекта; доступ выдаётся через разрешённые API.
- Пакеты проверяются на целостность, происхождение, лицензии и зависимости.
- Установка/обновление поддерживает rollback.

### 18.4 Local-first Library

Пользователь может устанавливать плагины и шаблоны из локального файла. Онлайн-каталог — необязательное расширение.

---

## 19. IPC и протокол

### 19.1 Транспорт

- Windows: Named Pipes.
- Linux/macOS: Unix Domain Sockets.
- Транспорт скрыт за интерфейсом.
- Сообщения имеют length prefix, чтобы границы пакетов не зависели от сетевых чтений.

### 19.2 Envelope

Каждое сообщение содержит поля в snake_case:
- protocol_version;
- message_id;
- correlation_id (nullable);
- sender_id;
- message_type;
- payload;
- sequence (monotonic decimal string with uint64 range within channel);
- optional deadline_utc;
- optional cancellation_id;
- optional trace_id.

Сериализация control messages — UTF-8 JSON. Максимальный размер inline control message — 8 MiB. Большие payloads передаются через broker-managed staging transfer: отправитель создаёт временный transfer object, IPC передаёт одноразовый opaque transfer_id, размер и SHA-256; получатель забирает данные через разрешённый transfer API. Произвольные файловые пути и прямой доступ к shared memory не передаются в payload. Shared memory рассматривается только для будущих высокочастотных потоков после отдельного threat review.

### 19.3 Семантика

- request/response;
- event stream;
- cancellation;
- timeout;
- error code + diagnostics;
- protocol negotiation;
- bounded queues и backpressure.

Accepted response не является финальным результатом команды. Его optional result ограничен `accepted_operation_metadata` (обязательные `phase` и `cancellable`; optional bounded queue position and acceptance timestamp). Successful final result валидируется по command-specific schema; failed response содержит только stable error object.

### 19.4 Machine-readable command contracts

- `ipc-message-payloads.schema.json` содержит 19 common message payload definitions и один helper `accepted_operation_metadata` (20 `$defs` total).
- `ipc-command-arguments.schema.json` содержит отдельный argument definition для каждой из 31 baseline commands.
- `ipc-command-results.schema.json` содержит отдельный successful final-result definition для каждой из 31 baseline commands.
- IPC Message Catalog является authoritative command-to-schema mapping. Operation registry сохраняет исходный command ID до terminal completion, чтобы выбрать корректную result schema.
- Fixture manifest содержит 161 cases: 96 schema-pass, 53 schema-fail, 12 semantic-fail. Maintained CI validator подтверждает все 161 schema-stage outcomes, 102 offline `$ref`, все десять semantic rule IDs, актуальный 22-module registry и пустой third-party manifest (Windows CI run #82). Migration execution and runtime integration remain future release gates.

JSON используется для control plane, а не для кадров/больших бинарных данных. Большие ресурсы передаются через broker-managed staging transfer с одноразовым ID, ограничением размера, TTL, проверкой SHA-256 и удалением после подтверждения/истечения срока. Shared memory и backend-specific shared resources не входят в первый IPC contract.

---

## 20. Command, Transaction и Undo/Redo

Все изменяющие операции редактора должны быть выражены командами.

Транзакция включает:
1. Validate — проверить входы и права.
2. Prepare — рассчитать изменения и проверить конфликты.
3. Journal — сохранить исходное состояние/операции.
4. Apply — применить пакет изменений.
5. Verify — проверить инварианты.
6. Commit — подтвердить операцию.
7. Rollback — восстановить исходное состояние при ошибке.

Undo/Redo строится на командах и транзакциях, а не на независимых ad hoc обработчиках.

---

## 21. Editor UX

### 21.1 Принципы

- Начинающий пользователь не должен видеть всю сложность движка сразу.
- Профессиональные инструменты доступны без искусственных ограничений.
- Панели можно переставлять, скрывать и сохранять в workspace.
- Важные действия доступны через Command Palette и поиск.
- Подсказки объясняют не только «что нажать», но и «что произойдёт».
- Длительные задачи показывают прогресс, отмену и диагностический результат.

### 21.2 Режимы

Beginner, General, 2D, 2.5D, 3D, Animation, Programming, Visual Logic, AI Studio, Technical Artist, Debugging.

### 21.3 Основные области

Project, Create, Scene, Assets, Animation, Logic, AI Studio, Tools, Build, Help.

### 21.4 Обязательные удобства

- Undo/Redo;
- Command Palette;
- поиск по проекту;
- автосохранение и восстановление;
- диагностика;
- контекстные подсказки;
- project health;
- горячие клавиши;
- доступность и масштабирование UI;
- понятные ошибки с кнопкой перехода к проблеме.

---

## 22. Build System и упаковка

### 22.1 Разделение

- Editor Build;
- Engine Runtime Build;
- Game Development Build;
- Game Release Build;
- Headless/CI Build.

### 22.2 Инструменты

- CMake для Native;
- .NET SDK/MSBuild для Managed;
- Build Worker запускает инструменты только через Platform.Host IProcessService: executable allowlist/toolchain manifest, argv array, scoped working directory/environment, bounded output, timeout and process-tree cancellation; shell execution is запрещён.
- единая orchestration команда для сборки всего репозитория;
- lock-файлы для зависимостей;
- reproducible build metadata;
- build manifest с версиями компилятора, SDK, библиотек и параметрами.

### 22.3 Результаты сборки игры

Игра должна запускаться без установленного редактора. Release package включает только runtime и используемые ресурсы, необходимые для запуска игры.

### 22.4 Web export

Отдельный build target. Он должен иметь таблицу поддерживаемых функций, потому что браузер ограничивает файловую систему, потоки, память, аудио и графические API. Нельзя обещать, что любой desktop проект экспортируется в web без изменений.

---

## 23. Testing и Quality Gates

### 23.1 Типы тестов

- Unit;
- Integration;
- Contract;
- ABI compatibility;
- Renderer;
- Physics;
- Audio;
- Serialization/Migration;
- Asset Import;
- Plugin isolation/security;
- AI tool behavior;
- Project Intelligence;
- Performance/Stress;
- End-to-End;
- Visual regression.

### 23.2 Обязательные gates

Pull request или release candidate не проходит, если:
- проект не собирается;
- критические unit/integration тесты падают;
- ABI/IPC contract несовместим без изменения версии;
- сериализация теряет неизвестные поля в обязательных сценариях;
- JSON Schema Draft 2020-12 validation, offline `$ref` resolution, format assertion or semantic validators fail;
- повреждаются ресурсы или ссылки;
- критические security checks провалены;
- smoke test не может создать и запустить sample game;
- any schema fixture has an unexpected structural or semantic validation result.

### 23.3 Референсные проекты

- 2D Platformer;
- 2D Top-Down Shooter;
- 2.5D Adventure;
- 3D Test Scene.

### 23.4 Визуальная регрессия

Снимки сцен сравниваются с эталонами с допуском на небольшие графические различия. Тест должен сообщать diff image и метрики, а не только pass/fail.

---

## 24. Безопасность и восстановление

- сторонние плагины недоверенные по умолчанию;
- AI tool permissions — deny by default для опасных операций;
- пользовательские проекты открываются с предупреждением при наличии исполняемых сторонних компонентов;
- секреты хранятся в системном secure storage;
- операции массового изменения имеют journal/backup;
- импортируемые архивы проверяются на traversal, чрезмерный размер и подозрительные структуры;
- пакеты имеют hash и источник;
- логи не должны содержать API keys и чувствительные данные;
- crash reports отправляются только с явным согласием;
- телеметрия по умолчанию выключена;
- пользователь может отключить AI/cloud функции и продолжить ручную работу.

---

## 25. Performance targets — стартовые цели

Цели ниже являются проектными ориентирами, которые необходимо измерить и уточнить на вертикальном срезе. Они не являются обещанием производительности до тестирования.

| Метрика | Начальная цель |
|---|---|
| Editor UI responsiveness | 95% обычных UI действий < 100 ms |
| IPC command round-trip (локальная команда без тяжёлой операции) | p95 < 10 ms |
| Runtime frame pacing | стабильные 60 FPS в базовом sample на рекомендуемом профиле |
| Frame time budget at 60 FPS | 16.67 ms |
| Editor idle CPU | минимизировать; целевой уровень определяется профилированием |
| Asset import | асинхронно, с отменой и прогрессом |
| Project analysis | incremental; не блокирует ввод |
| Memory | отдельные budgets для Editor, Engine Host, AI Provider и Plugin Host |
| GPU | отслеживать VRAM allocations и корректно обрабатывать allocation failure |

Нагрузочные тесты должны публиковать конфигурацию машины, сцену, размер данных и методику измерения.

---

## 26. Roadmap

### M0 — Documentation Baseline
- TDD 1.2;
- ADR;
- module specifications;
- data formats;
- threat model;
- acceptance criteria.

### M1 — Build Infrastructure
- repository layout;
- CMake/.NET solution;
- dependency management;
- CI;
- test harness;
- packaging skeleton.

### M2 — Native Core + Platform
- lifecycle;
- logging;
- memory;
- job system;
- platform window/input;
- C ABI smoke test.

### M3 — ECS + Resources + Serialization
- world/entity/components;
- handles;
- scene loading;
- resource registry;
- format migration.

### M4 — 2D Renderer
- bgfx initialization;
- 2D camera;
- sprite;
- texture import;
- batching;
- debug overlay.

### M5 — 2D Physics + Animation + Audio
- Box2D adapter;
- fixed timestep;
- sprite animation;
- audio playback and mixer.

### M6 — Runtime + C# Scripting
- Engine Host;
- CLR hosting;
- game assembly loading;
- C# SDK;
- game launch.

### M7 — First Editor
- Avalonia shell;
- project creation;
- scene hierarchy;
- inspector;
- asset browser;
- embedded/adjacent game viewport;
- save/load;
- run/stop.

### M8 — 2D Vertical Slice Release
- create project;
- create scene;
- add sprite;
- add behavior;
- run game;
- build standalone game;
- test and package.

### M9 — Editor Workflow, In-Game UI and Visual Logic
- command/undo;
- in-game UI foundation (Canvas, Text, Image, Button, focus/navigation);
- graph editor;
- IR;
- debugger.

### M10 — Asset Studio and Animation
- import pipeline;
- sprite sheet tooling;
- skeletal foundation;
- animation editor.

### M11 — Project Intelligence
- code/graph/asset analysis;
- project health;
- preview/apply transaction.

### M12 — AI Studio
- providers;
- context;
- agents;
- tool protocol;
- permissions;
- audit and rollback.

### M13 — Plugins and Local Library
- Plugin Host;
- SDK;
- package format;
- install/disable/update.

### M14 — 2.5D and 3D
- 3D renderer;
- Jolt adapter;
- materials;
- lighting;
- 3D scene tools.

### M15 — Hardening and Desktop Release
- performance;
- security;
- compatibility;
- recovery;
- installer;
- docs;
- release candidate.

### M16 — Web Export
- Emscripten pipeline;
- renderer compatibility;
- browser runtime;
- web package and hosting instructions.

---

## 27. Release definition

A milestone is complete only when all apply:
- features implemented;
- acceptance criteria pass;
- automated tests pass;
- manual QA checklist completed;
- sample projects updated;
- documentation updated;
- known limitations recorded;
- dependency licenses verified;
- recovery/rollback path tested where applicable.

**First public milestone:** a stable Windows desktop editor capable of creating, saving, running and packaging a simple 2D game. It is not marketed as a complete universal engine until the 2.5D/3D and advanced workflows have passed their own release gates.

---

## 28. Открытые вопросы, которые требуют прототипа или отдельной спецификации

Следующие пункты намеренно не маскируются общими формулировками. Они должны быть закрыты до соответствующего milestone:

1. Native/Managed memory ownership and CLR unload behavior.
2. Надёжное встраивание renderer window в Avalonia на каждой ОС.
3. Совместимость и точная ревизия bgfx/shaderc/toolchain.
4. Конкретные Box2D/Jolt commits и capability matrix.
5. ECS archetype/chunk storage contract зафиксирован; tuning, chunk sizing и scheduler race validation остаются benchmark/test tasks.
6. Project/scene/prefab/graph JSON Schema опубликованы; миграционные transforms и compatibility fixtures требуют implementation tests.
7. C# debugger и Hot Reload strategy.
8. Visual Logic IR schema и deterministic execution rules.
9. IPC envelope, 8 MiB control-message limit, handshake, cancellation, bounded queues and staged binary transfer описаны; numeric queue quotas требуют load tests.
10. Plugin sandbox OS enforcement remains unverified; platform-specific requirements and release gates are defined in `docs/Security/Platform-Sandbox-Matrix.md`.
11. Asset importer licenses and supported format matrix.
12. Web export support matrix and browser constraints.
13. Networking/multiplayer scope — после desktop 2D vertical slice.
14. Navigation, terrain, particles, advanced UI controls, shader graph and advanced rendering milestones; базовый In-Game UI contract вынесен в отдельную спецификацию.
15. Localization, accessibility and documentation language policy.
16. Backup retention and crash recovery policy.
17. Product license, distribution model and third-party contribution policy.

Решения по пунктам 1–10 должны быть представлены в соответствующих спецификациях до реализации зависимых модулей. Для остальных допускается поэтапное закрытие до соответствующего milestone.

---

## 29. Documentation completion and implementation authorization gate

Реализация начинается только после выполнения всех условий:

1. TDD, module specifications, API contracts, data formats, security, UX, build and testing documents образуют согласованный пакет.
2. Cross-document audit не содержит незакрытых P0 contradictions; все оставшиеся вопросы классифицированы как design task, prototype validation или owner decision.
3. Module Registry, Contract Matrix, Architecture Specification и Build Specification согласованы по module IDs, dependency direction, process boundaries and ownership.
4. Все опубликованные JSON Schema проходят проверку совместимым Draft 2020-12 validator; проверены внутренние и внешние `$ref`, а positive/negative fixtures подтверждают ожидаемое schema-stage поведение. Semantic invariants имеют отдельные тестовые контракты и должны быть проверены поддерживаемой semantic-validation suite до соответствующего стабильного релиза; одноразовый audit smoke-check не заменяет эту suite. Migration compatibility/upgrade tests также выполняются как implementation-stage validation до выпуска форматов/мигратора.
5. Dependency inventory contains canonical upstream sources, license/provenance review, candidate version/revision and a documented integrity-verification plan. Exact lock and final hashes are produced during M1 after source retrieval and a clean integration build; this post-approval build task is not a pre-code gate.
6. Для prototype-dependent risks определены отдельные цели, scope, acceptance criteria и rollback/decision path. Прототипы выполняются после разрешения на реализацию и до начала зависимых production milestones.
7. Все решения владельца, влияющие на ближайший milestone, явно приняты или вынесены за его scope с объяснением последствий. OD-008 (primary C# Game SDK interaction style) принят: Entity/Behaviour является основным API, advanced ECS — профессиональным уровнем поверх той же ECS. Публичные API surfaces и Draft signatures должны быть описаны и пройти документационное review до approval; compiler/API analyzer, contract tests и окончательная API freeze выполняются после разрешения на реализацию, но до публикации стабильного SDK. Эти implementation tests не являются предварительным условием для начала кода.
8. Владелец проекта явно согласовал документационный пакет и отдельно разрешил начало реализации.

До выполнения пунктов 1–7 документация остаётся Draft. Пункт 8 — обязательный внешний approval gate; молчание или продолжение обсуждения не считается согласием. Разрешение на реализацию не означает автоматического разрешения на публикацию, коммерческое распространение или включение сторонних материалов.

## 30. Supporting specification map

Детальные контракты модулей и правила работы находятся в отдельных документах:
- Architecture: Architecture Specification, Module System Specification, Module Registry and Contract Matrix, Module API Contract Matrix.
- Native/Platform: Native Core, Platform, Native ABI and IPC Protocol specifications.
- C# Game SDK: Managed Runtime and Managed Game SDK specifications; Entity/Behaviour is the approved primary facade, with advanced ECS APIs as a professional layer.
- Runtime: Managed Runtime, Managed Game SDK, ECS, Scene Module, Scene/Data Formats, Resource Management, Animation, Renderer, Physics, Audio, Input and In-Game UI specifications.
- Creation tools: Asset Pipeline, Serialization and Migration, Migration Test Matrix, Visual Logic and Plugin SDK specifications.
- Intelligence: AI Agent Protocol, AI Tool Catalog and Project Intelligence specifications.
- Product quality: UX, Testing, Security and Platform Sandbox Matrix, Build and Development Workflow standards.
- Validation contracts: [Semantic Validation Catalog](../Testing/Semantic-Validation-Catalog.md) and [Migration Test Matrix](../DataFormats/Migration-Test-Matrix.md) define semantic and migration test coverage beyond structural schemas.
- Live project state: docs/PROJECT-STATUS.md.

## 31. История изменений

### 1.2.46 — M1 build and validation infrastructure baseline
- Started implementation after separate owner authorization OD-010; work is isolated on `implementation/m1-build-infrastructure`.
- Added CMake C++20/Visual Studio 2022 x64 and .NET 10 build probes, PowerShell diagnostics/build scripts, hashed artifact manifest and Windows CI.
- Added an offline Draft 2020-12 validator with ten semantic rules, 161 fixtures, 6 unit tests and hash-locked PyPI toolchain; added third-party manifest schema/semantic admission checks; Windows CI run #82 passed.
- CI artifacts and manifest SHA-256 values were independently verified. Engine Core, Editor, Engine Host and runtime functionality remain unimplemented.

### 1.2.45 — TDD 1.2 owner review package
- Published TDD-1.2-Approval-Package.md with product/architecture summary, validation evidence, remaining gates and deferred owner decisions.
- Explicitly separates documentation approval from implementation authorization; neither is inferred. Audit AUD-076 recorded.

### 1.2.44 — cross-document consistency pass closure
- Closed DOC-03 after exact inventory checks: 22/22 module IDs, 24/24 Native ABI functions and 31/31 IPC policy/argument/result mappings match.
- All 47 docs Markdown files have no duplicate headings; 39 relative links across 49 repository documents resolve.
- Active schema, owner-decision and API-freeze status statements are reconciled. Audit AUD-075 recorded; implementation remains blocked by owner approval.

### 1.2.43 — module API freeze sequencing clarification
- Clarified that pre-approval requires reviewed logical API surfaces and Draft proposals; exact source signatures, generated headers and compiler/contract tests are post-authorization gates before stable packages.
- Synchronized the active audit follow-up with TDD section 29 and Module API Contract Matrix. Audit AUD-073 recorded.

### 1.2.42 — semantic and migration validation contracts
- Added Semantic Validation Catalog with nine stable rule IDs, five existing semantic fixture mappings and explicit missing-coverage requirements (AUD-069).
- Added Migration Test Matrix with 17 migration scenario classes; no historical schema versions or executable migrations are invented (AUD-067).
- Corrected IPC schema validation status, documentation history ordering and Testing Specification section numbering (AUD-068/AUD-070).
- These additions are documentation contracts; maintained semantic validator, migration execution and CI remain pending.

### 1.2.41 — IPC schema and owner-decision status reconciliation
- IPC Message Catalog and Protocol Specification now reflect authoritative schema-stage validation (AUD-064); semantic validation, protocol freeze, OS peer-authentication proof and runtime tests remain open.
- Reconciled ADR-0012 and Engine Host passport status; OD-008 is approved and OD-001/OD-002 remain deferred owner decisions.
- No runtime implementation, protocol freeze or platform security proof is claimed. Audit AUD-068 recorded.

### 1.2.40 — semantic fixture invariant smoke-check
- All five semantic-negative fixtures were independently checked against their stated invariants and correctly rejected.
- Actual module registry: 22 unique IDs, no missing dependencies and no in-process cycles.
- This is audit evidence only; maintained semantic validation and migration tests remain pending.

### 1.2.39 — authoritative JSON Schema validation
- All 10 Draft 2020-12 schemas pass metaschema checks; all 101 references resolve.
- All 152 fixture schema-stage expectations match (95 positive, 52 negative, 5 semantic fixtures pass schema gate); zero mismatches.
- Separate semantic-rule execution and migration tests remain pending.

### 1.2.38 — Managed Game SDK stack-only query/context types
- Added Draft ref-struct shapes for EntityQuery snapshots/enumerators, SystemPhase, SystemContext and EntityCommandBuffer.
- Query scopes cannot cross await or structural barriers; queries return Entity handles rather than native pointers.

### 1.2.37 — structural command-buffer visibility
- Structural command buffers commit atomically at the end-of-phase barrier before the next phase; same-phase systems do not observe queued mutations.
- Reserved entity handles become live only after successful commit and are invalidated on failed batch.

### 1.2.36 — ECS/Physics fixed-step and SDK scheduler alignment
- Зафиксирован порядок ECS FixedUpdate → Physics pre-sync → backend step → post-step publication → ECS PhysicsSync.
- Уточнено, что один system instance не вызывается конкурентно в первом baseline; partitioned execution deferred.

### 1.2.35 — platform sandbox requirements
- Added Platform Sandbox Matrix for Windows 11 first target and future Linux/macOS release gates; no OS sandbox implementation is claimed.

### 1.2.34 — accepted IPC operation metadata
- Accepted response metadata now has a strict schema; common payload schema contains 19 message payload definitions plus one shared helper (20 `$defs` total).
- Added positive/negative accepted-response fixtures.

### 1.2.33 — IPC command result schemas and fixtures
- Added 31 command-specific final-result schema definitions and exhaustive catalog mapping.
- Fixture manifest expanded to 152 unique IDs: 95 schema-pass, 52 schema-fail, 5 semantic-fail; authoritative Draft 2020-12 validation remains pending.

### 1.2.32 — IPC command argument schemas
- Добавлен `ipc-command-arguments.schema.json` с 31 command-specific `$defs`; catalog maps every command ID to its schema reference.
- Добавлены 31 positive and 5 negative command argument fixtures; общий suite содержит 88 cases: 63 schema-pass, 20 schema-fail, 5 semantic-fail.
- Все 83 structural expectations и 5 semantic checks совпали в lightweight subset/semantic validation без mismatch; official Draft 2020-12 validator remains pending.

### 1.2.30 — canonical IPC message type validation
- `ipc-envelope.schema.json` теперь проверяет canonical lowercase dot-separated `message_type`; добавлен negative fixture для uppercase identifier.
- Fixture suite расширен до 52 cases: 32 schema-pass, 15 schema-fail, 5 semantic-fail. Все 52 ожидаемых результата совпали в lightweight subset/semantic checks; authoritative Draft 2020-12 validator remains pending.

### 1.2.29 — IPC command registration policy matrix
- Для 31 IPC command зафиксированы owner, policy tier/capability, idempotency class, timeout and confirmation default.
- Command-specific arguments/results schemas, negotiated production quotas and platform-specific peer/transfer isolation tests remain pending.

### 1.2.28 — IPC common payload schemas and fixture expansion
- Добавлен `ipc-message-payloads.schema.json` с 19 common `$defs` для handshake, request/response, event, operation and transfer payloads.
- Fixture suite расширен до 51 cases: 32 schema-pass, 14 schema-fail, 5 semantic-fail. Lightweight subset smoke-check совпал со всеми 46 structural expectations без mismatch; полный 22-module registry instance также прошёл subset validation без ошибок. All five semantic cases were schema-valid and rejected by their named semantic checks; authoritative Draft 2020-12 validator remains pending.
- Schema inventory now contains 8 unique Draft 2020-12 schemas and 14 local/relative `$ref` references.

### 1.2.27 — IPC error fixture extension
- Добавлен positive schema fixture для `unsupported_message`; общий fixture manifest после добавления common payload schemas содержит 51 unique cases: 32 schema-pass, 14 schema-fail, 5 semantic-fail.

### 1.2.26 — IPC message taxonomy draft
- Добавлен IPC Message Catalog: canonical session/request/response/operation/transfer message types and initial command namespace.
- `sender_id` теперь имеет вид `process_role:process_instance_uuid` и сверяется с OS-authenticated peer и trusted launch descriptor; `unsupported_message` добавлен в стабильный error schema.
- IPC Protocol Specification синхронизирована с canonical message names; per-message payload schemas remain pending.

### 1.2.25 — Native ABI function catalog draft
- Добавлен Native ABI Function Catalog Draft 0.1.0: exact proposed C declarations, numeric ForgeResult values, public structs, operation polling/cancellation, buffer ownership and thread/concurrency semantics.
- Native Core and Native ABI post-shutdown allowlist синхронизированы; generated header, ABI layout tests and contract freeze remain behind the TDD approval gate.

### 1.2.24 — explicit Engine Host process module
- Добавлен `forge.engine.host` как process-host module: lifecycle, module composition, IPC sessions, runtime modes and crash recovery.
- Editor теперь явно зависит от Project Intelligence in-process и Engine Host/AI/Build/Plugin Host по IPC; Build Worker явно зависит от Engine Host для headless build-service sessions.
- Registry, module API matrix, architecture and TDD process-role map синхронизированы; module count увеличен с 21 до 22.

### 1.2.23 — module process-role and contract audit
- Добавлен обязательный `process_role` в machine-readable module registry and schema; process-role/mode invariants описаны в Module System, Registry and API Contract Matrix.
- Разведены Build Worker и Asset Worker, несмотря на общий broad `worker_process` boundary; cross-role dependencies требуют IPC.
- Исправлено лишнее escaping в registry ID/SemVer patterns; pattern smoke checks passed.
- Создан отдельный Editor Module Specification; добавлены explicit error/recovery contracts для Animation, Plugin Host and Build Worker.
- Повторная static semantic validation: 21 unique modules, 20 unique specification paths, no missing dependencies, invalid dependency modes or cycles. Full JSON Schema engine validation remains pending.

### 1.2.22 — current module registry reconciliation
- Re-read the current registry from the repository: 22 modules, 22 unique IDs and 21 unique specification paths (Platform Contracts and Platform Host intentionally share one specification).
- Revalidated dependency references and process-role/mode invariants: 0 missing dependencies, 0 invalid edges and 0 cycles.
- Corrected current Project Status and audit summaries; older 21-module figures remain historical snapshots from before Engine Host was added.
- This is a one-time static graph check, not authoritative JSON Schema Draft 2020-12 validation or CI enforcement.

### 1.2.21 — approved C# Game SDK direction
- Owner decision OD-008 approved: Entity/Behaviour is the primary C# Game SDK facade; advanced ECS is a professional API layer over the same ECS.
- The earlier Draft 0.1 proposal established the Entity/Behaviour facade, lifecycle, runtime services, threading and handle rules; Draft 0.2 subsequently refined identity/query semantics and advanced system contracts.
- Managed Game SDK Draft 0.2 adds system lifecycle, read/write access declarations, callback-scoped SystemContext, query lifetime and deferred structural-change rules.
- Managed Runtime callback ordering is aligned with the SDK; module API matrix and audit report updated.
- Public signatures remain draft until technical review and contract tests; implementation remains blocked by the separate documentation approval gate.

### 1.2.20 — module API surface and ownership matrix
- Добавлена единая логическая API/ownership matrix для всех 21 модулей.
- Зафиксировано различие logical surface и frozen signatures; exact declarations, parameter/result schemas and API version freeze остаются отдельными contract tasks.

### 1.2.19 — build graph asset cook ordering
- Asset cooking moved after Engine Host headless build-service startup because Resource Manager is hosted there.
- TDD topology explicitly shows Build Worker → Asset Worker → Resource Manager IPC path.

### 1.2.18 — Build Worker asset cook dependency
- Build Worker получил явную IPC dependency на Asset Worker для asset cook до packaging.
- Разделены обязанности: Build Worker оркестрирует build/test/package, Asset Worker выполняет import/cook; registry, matrix, IPC, security and build specs синхронизированы.

### 1.2.17 — trusted process grant issuer
- ProcessGrantId issuer assigned to Editor-side Build Supervisor; grants are sent only over authenticated worker IPC.
- Build Worker cannot mint or broaden grants; AI Worker and project scripts cannot issue process capabilities.

### 1.2.16 — ProcessGrantId lifecycle and descendant containment
- ProcessGrantId определён как opaque job/session-scoped capability с executable identity/hash, run profile, filesystem/environment scope, quotas, expiry and revocation.
- Зафиксированы invocation limits, non-persistence, descendant supervision and breakaway denial; platform-specific enforcement остаётся prototype/security validation.

### 1.2.15 — AI Execute permission and job-bound process grants
- Добавлен отдельный Execute tier для build.run/test.run; он не эквивалентен Apply и не предоставляет произвольный process access.
- Build Worker process grants разделены на verified toolchain executables и hash-bound artifacts текущего job; test execution считается запуском недоверенного project code.

### 1.2.14 — module registry schema hardening
- Module ID and SemVer patterns tightened to reject non-canonical IDs and leading-zero version segments.
- Specification paths documented as repository-relative and subject to safe-path/existence semantic checks.

### 1.2.13 — schema validation fixture baseline
- Добавлен machine-readable fixture set из 19 случаев: 7 positive, 7 schema-negative и 5 semantic-negative.
- Зафиксирован порядок проверки: Draft 2020-12 schema first, then semantic validators; local `$ref` only and format assertion enabled.

### 1.2.12 — schema and visual graph contract hardening
- Visual Logic graph schema теперь явно определяет GraphFunction, GraphEvent, GraphParameter and ExposedParameter; cross-reference checks оставлены semantic validation.
- Зафиксированы offline-only `$ref` resolution, format assertion and semantic validation для module registry, IPC uint64 sequence and graph references.
- Testing Specification получила отдельные CI gates для schema fixtures и semantic invariants.

### 1.2.11 — process topology and host-side AI tool authority
- В process topology добавлен Forge Asset Worker; AI Worker отделён от AI Studio UI и использует Editor-side Tool Broker.
- Зафиксированы IPC boundaries Asset Worker ↔ Resource Manager и AI Worker ↔ Project Intelligence/Tool Broker.
- Tool Registry, Policy Engine and Transaction Manager определены как authoritative host-side services; модель/worker не получает прямого доступа к проектным файлам.

### 1.2.10 — Native ABI identity, path and simulation semantics
- Добавлен стабильный 16-byte ForgeUuid с RFC 9562/network byte order.
- Уточнены типы UUID в Scene/Entity ABI, размер входного component payload и project-relative path policy для Forge_SaveScene.
- Разведены семантики Forge_UpdateWorld (frame delta с bounded fixed steps) и Forge_StepWorld (ровно один fixed step).

### 1.2.9 — Native ABI buffer and diagnostic lifetime contract
- ForgeBuffer получил явный buffer_token; определены pointer lifetime, release and shutdown invalidation semantics.
- Зафиксирована thread-local diagnostics context, доступная после shutdown; Native Core and Managed bootstrap согласованы с Native ABI.
- TDD API summary синхронизирован с canonical function names из Native ABI Specification.

### 1.2.8 — build process execution contract
- Build Worker получил явную зависимость от Platform.Host для безопасного запуска toolchain executables и файловых операций.
- Зафиксированы argv-only запуск, allowlist, scoped environment/working directory, output/resource bounds, timeout и process-tree cancellation; shell execution запрещён.

### 1.2.7 — documentation integrity and approval gate
- Устранены повторно вставленные дублирующие contract sections в Serialization, Animation, Input и Visual Logic specifications.
- Добавлен явный gate согласования документации и отдельного разрешения на начало реализации.
- Исправлен docs index: ссылки и расположение module registry schema теперь совпадают с фактическим деревом.

### 1.2.6 — module dependency and contract audit
- Разделены Platform.Contracts и Platform.Host, чтобы исключить compile-time cycle с Core.
- Зафиксировано направление зависимости Asset Pipeline → Resource Management без обратной зависимости.
- Добавлены отдельные Platform, Resource Management, Animation и Serialization specifications.
- Расширены lifecycle, ownership, performance, error and acceptance contracts для модулей.
- Добавлены Module Registry, Code Documentation Standard и Project Status tracker.
- Опубликован machine-readable registry из 21 модуля и его JSON Schema; статическая проверка dependency graph, process-boundary modes и наличия спецификаций прошла без ошибок.

### 1.2.5 — module governance
- Зафиксированы Subsystem/Module/Assembly/Plugin boundaries, dependency rules, module lifecycle and versioning.
- Установлено обязательное документирование каждой функции/метода и Definition of Done.

### 1.2.4 — owner decision register
- Добавлен реестр продуктовых решений, которые нельзя молча принимать за владельца проекта.

### 1.2.3 — product workflow alignment
- Унифицирован уровень применения AI изменений: Apply.
- В roadmap добавлен отдельный milestone базового In-Game UI.

### 1.2.2 — documentation contracts expansion
- Добавлены отдельные спецификации Audio, Input, In-Game UI, Native ABI и IPC.
- Добавлены JSON Schema Draft 2020-12 для project, scene, prefab и visual graph.
- Зафиксированы archetype/chunk ECS baseline и единая система координат.
- Обновлён аудит и список оставшихся прототипных проверок.

### 1.2.1 — documentation consistency pass
- Уточнён официальный Windows target: Windows 11; Windows 10 22H2 переведён в legacy compatibility.
- Зафиксированы candidate revisions Box2D 3.2.0 и Jolt 5.7.0 без заявления об интеграционной проверке.
- Унифицирован IPC envelope и описан безопасный staging transfer для больших payloads.

### 1.2 — 2026-12-21
- Переведены ранее согласованные решения в единую архитектурную baseline.
- Зафиксирована стратегия 2D-first vertical slice.
- Уточнены процессы Editor/Engine Host/Plugin Host.
- Зафиксированы C ABI, IPC, команды и транзакции.
- Уточнены базовые решения по renderer, physics, audio, formats, AI, Project Intelligence и testing.
- Добавлены performance targets как проверяемые ориентиры.
- Разделены подтверждённые upstream сведения, проектные решения и вопросы, требующие прототипа.
