# Managed Runtime Specification

**Статус:** Draft 1.0  
**Основа:** TDD 1.2, ADR-0003, ADR-0008, ADR-0010.

## 1. Назначение

Managed Runtime обеспечивает C# SDK, загрузку игровых сборок, вызовы Native API, обработку исключений и lifecycle игровых скриптов. Редактор и игровой runtime используют .NET, но игровые сборки не получают доступ к внутренним объектам Native Core.

## 2. Технологическая линия

- .NET 10 LTS;
- C# 14;
- официальный native hosting API .NET (hostfxr/nethost);
- Avalonia 12 для Editor UI;
- точные SDK/runtime patch версии фиксируются в global.json и runtime manifest перед реализацией.

Сборка должна проверять наличие ожидаемого runtime либо включать self-contained runtime для релизного приложения согласно размеру и лицензированию.

## 3. Hosting

Engine Host — native executable. При запуске:
1. Проверяет runtime manifest проекта.
2. Находит совместимый .NET runtime.
3. Инициализирует hostfxr.
4. Загружает Forge.ManagedRuntime bootstrap assembly.
5. Передаёт только versioned ABI bridge и opaque engine handles.
6. Получает handshake с версиями SDK и runtime.

Если runtime отсутствует или несовместим, Engine Host возвращает понятную диагностику с инструкцией восстановления.

## 4. Native/Managed boundary

- Только C ABI.
- Не передавать C++ object pointers в C#.
- Не передавать GC object references в Native Core.
- Managed objects представлены безопасными handles.
- Callback registration имеет token и явное unregister.
- Native callbacks не удерживают managed delegates без GCHandle/lifetime contract.
- Все буферы имеют длину и encoding.
- Исключения перехватываются до возврата в Native.

## 5. Game assemblies

Каждый игровой проект содержит:
- project manifest;
- C# source;
- SDK reference;
- build configuration;
- generated assembly metadata.

Assembly имеет manifest с:
- target framework;
- SDK version;
- assembly version;
- content hash;
- dependencies;
- capability declarations.

Загрузка выполняется только после проверки совместимости и успешной сборки.

## 6. Script lifecycle

Базовые callbacks:
- OnCreate;
- OnEnable;
- OnStart;
- OnUpdate;
- OnFixedUpdate;
- OnDisable;
- OnDestroy.

Порядок callbacks одинаков в Editor Preview и standalone runtime: OnCreate вызывается один раз после привязки; OnEnable — при включении; OnStart — один раз перед первым enabled update; OnUpdate/OnFixedUpdate выполняются в своих фазах; OnDisable вызывается при выключении; OnDestroy — один раз перед уничтожением. Повторное enable/disable не повторяет OnCreate/OnStart. При уничтожении включённого поведения сначала вызывается OnDisable, затем OnDestroy. Исключение в callback фиксируется и изолируется согласно разделу 7.

Скрипты не должны создавать скрытые глобальные зависимости от порядка загрузки. Entity references проверяются на validity перед использованием.

## 7. Exceptions and diagnostics

- Исключения перехватываются на границе callback.
- Диагностика содержит assembly, type, method, entity UUID, stack trace и correlation ID.
- Повторяющиеся исключения могут приводить к отключению конкретного script instance, но не всего Engine Host.
- Native access violation не может быть безопасно перехвачена managed runtime; такие ошибки считаются критическими и требуют crash diagnostics.

## 8. Hot Reload strategy

Hot Reload не является обязательным условием первого vertical slice.

Порядок исследования:
1. Проверить возможности .NET Hot Reload для используемого hosting scenario.
2. Проверить обновление методов без изменения layout/types.
3. Определить поведение при изменении полей, базовых классов и ссылок.
4. Разработать safe reload с сохранением сериализуемого script state.
5. Если безопасный reload невозможен, использовать controlled assembly reload/restart с сохранением сцены.

Нельзя обещать бесшовную перезагрузку до тестов на реальном Engine Host.

## 9. Debugging

Цель: интеграция с .NET debugger через поддерживаемый debug adapter. Минимальный набор:
- breakpoints;
- step in/over/out;
- locals/watch;
- call stack;
- exception break;
- attach/detach к Editor Preview и standalone game.

Это отдельный milestone после базового C# runtime.

## 10. Public SDK principles

- Простые API для новичка.
- Стабильные и типизированные контракты.
- Backend-neutral types.
- XML documentation и примеры.
- Сохранение binary/source compatibility в рамках SDK major.
- API analyzer предупреждает об устаревших и опасных вызовах.

Начальные интерфейсы: IEngine, IWorld, Entity handle, IComponent, GameBehaviour, ISceneService, IAssetService, IInput, IPhysicsWorld2D, IPhysicsWorld3D, IAnimationService, IAnimationController, IAudioService. Entity/Behaviour — утверждённый основной стиль API; advanced ECS API предоставляется отдельно. Сигнатуры описаны в [Managed Game SDK Specification](../API/Managed-Game-SDK-Specification.md) и остаются Draft до технического review и contract tests.

## 11. Security

Игровой C# код является пользовательским исполняемым кодом. Он не должен запускаться с повышенными правами. Права на файловую систему, сеть и процессы должны быть явными возможностями проекта/runtime policy. Для стороннего непроверенного кода требуется предупреждение и режим ограничений.

## 12. Acceptance tests

- Engine Host поднимает .NET runtime и проходит handshake.
- Callback order (including disable/destroy) is identical in Editor Preview and standalone runtime.
- Managed assembly загружается и вызывает lifecycle callbacks.
- Ошибка скрипта отображается в Editor с entity и stack trace.
- Невалидный handle не приводит к crash.
- Несовместимая версия SDK отклоняется с понятной ошибкой.
- Shutdown корректно выгружает runtime.
- Hot Reload остаётся отдельной проверкой и не блокирует первый релиз.


## 13. Performance and memory constraints

- CLR startup and first assembly load are measured separately from steady-state frame cost.
- Managed/native crossings are batched where practical; high-frequency per-entity P/Invoke is prohibited unless profiling justifies it.
- Game assemblies have explicit load contexts and ownership; collectible unload is not assumed to work until verified by tests.
- Managed allocations in hot update callbacks are tracked; the SDK provides allocation diagnostics in development builds.
- GC pauses, native heap use and assembly reload time are included in reference profiling.
- The runtime must expose cancellation and progress for assembly discovery/build/load operations.

Acceptance extension: runtime performance reports include startup, script dispatch, GC and interop costs on reference projects.


## 14. SAVE-01: сохранение достигнутой контрольной точки

Первый практический срез модуля ProjectForge.Gameplay. Только самостоятельная игра (Game.exe) в меню Esc или после победы/поражения предлагает «Сохранить контрольную точку» и «Загрузить сохранение». Сохраняется последний достигнутый checkpoint, не произвольный кадр; кнопка записи недоступна до входа в триггер контрольной точки. Выход или запуск игры ничего не записывает; F5 не использует этот слот. После загрузки создаётся новый мир, как при повторе с checkpoint: здоровье снова 100, граф Start запускается заново; динамическая физика, локальные переменные/таймеры, анимация и текущие аудиоголоса не сериализуются.

В исходном SAVE-01 на Windows один локальный слот на UUID проекта: %LOCALAPPDATA%/ProjectForge/Saves/<project_id без дефисов>/checkpoint.json. Перенос или новая сборка того же проекта сохраняет идентичность, новые проекты из шаблона имеют независимый UUID. Версия 1, format forge-checkpoint, поля snake_case: project_id, scene_id, player_id, zone_id, x, y, collected, used_healing, session (список key/value Int32). Лимиты 512 КиБ, до 4096 UUID на категорию, 64 ключа сеанса, конечные координаты ±10000. Неизвестные/повторные поля, дублирующиеся идентификаторы, неправильная версия, чужой проект, отсутствующие или несовместимые сущности отклоняются. Чтение ограничено точной длиной файла; запись сначала валидируется и публикуется атомарной заменой файла внутри фиксированной папки, без ссылок/перенаправлений. При повреждении слота или несовместимости сцены действующий игровой мир сохраняется. Автосохранение и дополнительные слоты расширены в SAVE-02/03; миграции и полное состояние ECS остаются следующими этапами.


## 15. SAVE-02: независимые слоты

Игра предоставляет три локальных слота, выбираемых в меню паузы/завершения. При выборе пустого слота кнопка загрузки отключена; занятый слот явно предупреждает о замене при сохранении. Первый слот сохраняет прежний путь checkpoint.json, второй и третий — checkpoint-2.json и checkpoint-3.json в том же каталоге UUID проекта. Идентификатор слота ограничен диапазоном 1–3, имя файла не приходит из графа или поля ввода, запись не изменяет другие слоты. Игровые клавиши не перехватываются в меню паузы, в том числе при выборе слота. Автосохранение описано в SAVE-03; миграции остаются отдельным этапом.


## 16. SAVE-03: опциональное автосохранение

Свойство сцены `forge.game.autosaveCheckpoint` (логическое, по умолчанию false) редактируется
флажком в блоке управления игроком; изменение записывается вместе со сценой и поддерживает undo/redo.
При действительно новом достижении контрольной точки в Game.exe сохраняется последний снимок
в отдельный `checkpoint-auto.json` рядом с ручными слотами. Слот доступен только для загрузки
в меню паузы/завершения. Ручные слоты 1–3 не изменяются. Восстановление точки не считается новым
достижением; чтобы сохранить её вновь, нужно выйти и войти. Автосохранение проверяется после тика
и до перехода сцены. Ошибка записи отображается без остановки игры и повторной попытки каждый кадр.
F5 не запускает файловый наблюдатель даже для сцены с включённым автосохранением.


## 17. SDK-01: переносимое ядро lifecycle

`ProjectForge.ManagedRuntime.BehaviourRuntime` принимает уже созданные доверенные
`GameBehaviour` из отдельной сборки `ProjectForge.GameSdk`. Адаптер
`IEntityLifetime` проверяет UUID мира, сущности и поколение; это контракт к реальной ECS,
а не дополнительное хранилище сущностей. Callback-порядок соответствует разделу 6,
невалидные привязки удаляются, операции ограничены потоком симуляции, реентрантное изменение
реестра отклоняется. Исключение отключает только данный экземпляр, диагностика ограничена
256 записями (assembly/type/callback/entity/correlation/stack). Максимум 4096 привязок.
Создание/загрузка пользовательских C# сборок, проверка capabilities, interop с Native Core,
типизированные компоненты и вызов из F5/Game.exe требуют следующих этапов.


## 18. SDK-02: первый мост к настоящему Native World

Общий `EngineRuntimeService` использует ABI для проверки UUID существующего opaque handle
и чтения типизированной копии Transform2D. Внутренний host-only метод привязывает уже созданное
доверенное поведение без загрузки файлов. Для неизменяемого набора сущностей текущего мира
generation 1 ограничено уникальным world UUID; при будущем create/destroy понадобится
переназначение поколений. При активных поведениях обновления нарезаются по 1/60; обработчик fixed
вызывается после каждого реально исполненного шага, update — один раз на неприостановленный кадр,
Step на паузе вызывает только fixed. Уничтожение callbacks происходит до native shutdown.
Загрузка пользовательских сборок, изменение компонентов и интеграция инспектора остаются открытыми.


## SDK-03: запись Transform2D

`Entity.TrySet<T>(in T)` заменяет только поддерживаемый существующий компонент;
`Set<T>` сообщает об отказе исключением. Не добавляет компоненты неявно. Native bridge
разрешает запись Transform2D только объектам без коллайдера, не назначенным игроком:
поза физического тела и кеши контактов принадлежат физике. Позиции ограничены ±10000,
масштаб (0; 10], все поля конечны. Native Core повторно проверяет значения.
Запись происходит в текущем ECS, не в файле сцены; snapshot отображает новые данные.
Устаревший handle, другой поток, отсутствующий адаптер записи или неподдерживаемый тип
возвращают false. Загрузка внешних сборок и изменение иных компонентов пока не включены.


## SDK-04: встроенные поведения декора

Компонент сцены `forge.decor_behaviour2d` v1 содержит ровно mode/rate/amplitude.
Режим rotate: −720…720 градусов/сек, amplitude=0; bob: 0.1…5 циклов/сек,
амплитуда 1…500 единиц. Неизвестный режим или неверные поля отклоняются при загрузке.
Инспектор добавляет/удаляет компонент с undo/redo, prefab сохраняет его как данные.
Общий runtime после назначения игрока создаёт только встроенные RotateDecoration/BobDecoration,
для включённых объектов без коллайдера и управления. F5 не назначает декорацию игроком
по одному лишь выделению; явная роль игрока имеет приоритет. Симуляция использует fixed callbacks,
пауза останавливает движение, новый world восстанавливает исходное положение. Физические объекты
не изменяются даже если компонент сохранился после назначения коллайдера. Нет загрузки DLL,
пути к скриптам или выполнения пользовательского кода.


## SDK-05: диагностика C#-поведений в F5

Кнопка «C# скрипты» или F10 открывает read-only панель состояний: UUID объекта, тип, ожидание старта, работа, выключение или изоляция при исключении. Ошибки содержат фазу, сообщение, correlation ID и managed stack. Панель хранит последние 12 диагностик текущего мира даже в закрытом виде, показывает до 32 экземпляров (ошибочные первыми) и общий счётчик. Ревизия меняется только при изменении lifecycle, поэтому нет копирования списка экземпляров каждый кадр. Пауза и шаг не меняются при открытии или закрытии панели. Содержимое не записывается в проект и не экспортируется; новый F5 начинает диагностику заново. Game.exe не показывает элементы отладки. Загрузка внешних сборок и breakpoint debugging остаются вне этого среза.


## SDK-06: редактируемый пример «Живой декор»

Стартовое меню создаёт независимую копию 2D-Demo с вращающимся и парящим кристаллами, отключёнными коллайдерами декора, роботом и камерой. Два prefab в новой папке содержат уже настроенные доверенные поведения. README локализован и объясняет F5/F6/F7/F10 и редактирование параметров. Исходный упакованный пример не изменяется; отдельные сборки физики продолжают использовать исходную сцену. Внешний C# код не компилируется и не исполняется.


## SDK-07: разрешение ссылок и read-only Sprite2D

Доверенное поведение получает protected World: узкий IWorld с идентификатором текущего экземпляра мира и TryGetEntity(EntityId, out Entity). Host adapter возвращает текущее поколение по UUID; lease независимо проверяет мир, поток, native UUID и lifetime. Пустая/отсутствующая ссылка, чужой поток и завершённый мир возвращают false; повторное использование UUID не восстанавливает старые handles. В текущем scene runtime структура фиксирована, поэтому индекс UUID создаётся один раз; будущие структурные операции должны обновлять индекс и поколения. Sprite2D содержит текущий валидированный project-relative путь кадра из Native ECS, не файлы, не абсолютные пути и не состояние видимости. Запись Sprite2D не поддерживается (анимация владеет кадром). Сервис host-only: загрузка внешних сборок, создание/удаление компонентов, query API и поиск по имени пока не реализованы.
