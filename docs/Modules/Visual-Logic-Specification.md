# Visual Logic Specification

**Статус:** Draft 1.0

## 1. Цель

Visual Logic позволяет создавать игровое поведение без ручного написания C#. Графы сохраняются в проекте, валидируются и исполняются одинаково в preview и standalone runtime.

## 2. Graph model

Graph содержит:
- graph_id и schema_version;
- variables;
- functions;
- events;
- nodes;
- ports;
- connections;
- exposed_parameters;
- debug metadata.

### 2.1 Graph data contracts

- GraphParameter: stable UUID, name, data_type and optional default_value.
- GraphFunction: stable UUID, name, input_parameters, output_parameters and entry_node_id; optional description.
- GraphEvent: stable UUID, event_type_id, name, payload_parameters and entry_node_id.
- ExposedParameter: stable UUID, display name, data_type and variable_id linking to a graph variable.
- Function/event entry_node_id must resolve to a node in the same graph. ExposedParameter.variable_id must resolve to a declared variable. These cross-reference and type-compatibility rules are semantic validation, not JSON Schema-only checks.

Node имеет node_type_id, node_version, position, properties и ports. Port имеет direction, data_type, cardinality и default_value. Connection ссылается на стабильные node/port IDs, не на экранные координаты.

## 3. Типовая система

Базовые типы: Bool, Int32, Int64, Float, Double, String, Vector2, Vector3, Color, EntityRef, AssetRef, ObjectRef и typed arrays.

- Неявные narrowing conversions запрещены.
- Безопасные widening conversions могут быть доступны с явной пометкой.
- Nullability проверяется.
- Generic/custom types регистрируются через SDK.
- Несовместимое соединение блокируется до запуска.

## 4. Категории узлов

Events, Flow Control, Conditions, Math, Variables, Functions, Entity/ECS, Input, Physics, Animation, Audio, UI, Timers, AI Tools (permission-gated), Custom.

## 5. Validation

Проверки:
- missing required input;
- type mismatch;
- missing node/port;
- invalid reference;
- unreachable nodes;
- cycles in execution flow;
- unsafe/infinite loops;
- duplicate IDs;
- unsupported node version;
- invalid event signature.

Data-flow cycles могут быть допустимы только при явном Delay/Frame boundary или bounded iteration node.

## 6. IR

Pipeline:
Graph Parser → Validator → Type Checker → IR Builder → IR Verifier → Runtime Module.

IR должен быть versioned, backend-neutral и сериализуемым для кэша. Он не содержит ссылок на editor UI objects.

## 7. Runtime semantics

- Event graph запускается от событий.
- Execution flow имеет явные лимиты шагов на один tick.
- Data nodes вычисляются по dependency graph.
- Delay/Timer nodes хранят state в world-owned runtime storage.
- Cancellation и world unload очищают graph state.
- Ошибка узла формирует diagnostic с graph/node/entity IDs.

## 8. Debugger

- breakpoints;
- step node;
- step over function;
- current execution path;
- variable watch;
- node value preview;
- execution history с ограниченным buffer.

## 9. Persistence and migration

Graph хранится в JSON с ключами snake_case и валидируется по `schemas/forgeGraph.schema.json`. Node definitions имеют version. Миграция неизвестного node type не удаляет его: узел сохраняется как MissingNode с исходными данными и диагностикой.

## 10. Acceptance

- create/connect/save/load graph;
- type mismatch blocked;
- invalid cycle reported;
- graph executes in editor preview and standalone with same semantics;
- breakpoint pauses correct graph instance;
- missing custom node preserves source data;
- execution budget prevents infinite graph from hanging runtime.


## 11. Ownership and lifecycle

The editor graph document is owned by the project/serialization layer. Compiled IR is an immutable build artifact owned by the Visual Logic compiler/cache. Runtime graph instances own execution state, variable storage and event subscriptions. The debugger observes runtime snapshots and must not mutate compiler-owned IR.

Graph lifecycle: Draft → Validating → Valid → Compiling → Compiled → Instantiated → Running/Paused → Disposed. Any graph edit invalidates dependent compiled artifacts by content hash. Failed compilation preserves the last valid compiled artifact but marks it stale.

## 12. Performance constraints

- Incremental validation recompiles only affected graph regions where dependency analysis permits.
- Runtime execution has instruction/time budgets and cancellation safeguards.
- Graph loops have explicit cycle semantics; unbounded execution is prohibited without a budget.
- Debug snapshots are bounded and sampled.
- Track node count, edge count, validation time, compile time, execution time and memory.

## 13. Testing and acceptance extension

Add positive/negative fixtures for type checking, missing ports, invalid references, cycles, migration and deterministic IR. Runtime tests cover instruction budgets, cancellation, event ordering, debugger pause/resume and preservation of the last valid compiled artifact.


## 14. Error and recovery model

Stable graph diagnostics include graph schema invalid, missing node/port, incompatible port type, unresolved asset/function reference, invalid cycle, unsupported node version, compile failed, runtime budget exceeded, cancelled and stale compiled artifact. Validation/compile failure preserves the last valid compiled artifact but marks it stale; runtime budget exhaustion pauses or terminates the current graph instance without hanging the game. Diagnostics include graph/node IDs and source location where available. No partially compiled artifact becomes active.

## 15. Security boundary

- Graphs are data, not trusted executable code; only validated IR may execute.
- Runtime node execution is bounded by instruction/time/memory budgets and cancellation.
- Native calls, filesystem, process, network and editor authority are unavailable unless a separately reviewed node capability is granted through the host.
- Imported/custom node definitions are untrusted and must pass schema, version and provenance checks before registration.
- Debugger snapshots are read-only and bounded; graph data cannot bypass Tool Broker permissions.

## 16. Реализованный вертикальный срез VL-01

Managed-библиотека `engine/managed/ProjectForge.VisualLogic` не зависит от Avalonia, native ABI и файловой системы. `GraphJson` принимает forgeGraph v1 (UTF-8 до 1 МиБ), сохраняет неизвестные payloads и не исполняет источник. `GraphCompiler` публикует только IR v1 поддерживаемого подмножества:

- `forge.event.start` (один), `forge.event.trigger_enter` (один на UUID сущности, свойство `entity_id`); payload parameters в этом срезе пусты.
- `forge.variable.set_int`, `forge.variable.add_int`, `forge.flow.branch_int_ge` с `variable_id` и Int32 `value`.
- `forge.flow.message` с текстом до 300 символов и `forge.flow.end`.
- Flow-порты: `in` (multiple), `out` (single), у ветвления вместо out — `true` и `false`. Событие не имеет входа, end не имеет выхода. Все выходы должны быть соединены; недостижимые узлы и циклы отклоняются.
- До 256 узлов, 512 соединений, 32 локальных Int32 переменных, 64 событий. Функции, exposed parameters, другие типы и версии отклоняются с диагностикой GRAPH_*; исходник не переписывается.
- `CompiledGraph.Instantiate` создаёт независимое состояние; результат события содержит последнее сообщение и путь исполнения. Лимит шагов (до 256), checked-арифметика, атомарное применение значений: неуспешный dispatch ничего не фиксирует. Никаких внешних полномочий.
- `tests/EditorHistory/VisualLogicSmoke.cs` проверяет компиляцию, round-trip, раздельные миры, ветвление, ошибки ссылок, портов, циклов, типов, неизвестных узлов и бюджеты.

Это пока не весь Visual Logic, не редактор и не интеграция с runtime F5/Game.exe. Следующий срез: получение события от игрового мира, сохранение графа в проекте, подключение к экспорту и визуальная настройка.


## 17. Вертикальный срез VL-02: сцена и игровой runtime

- Для каждой сцены допускается один граф `Scripts/Logic/<scene_uuid без дефисов>.forgeGraph`. Проектный каталог проверяется до F5/экспорта, включая уникальность GraphId и общий лимит 16 МиБ. События trigger_enter ссылаются только на существующие триггеры конкретной сцены (отключённые объекты не генерируют события).
- При запуске F5 и Game.exe создаётся новый GraphInstance до наблюдения триггеров. Сообщение отображается отдельным текстом HUD. Вход в триггер исполняется до его стандартного действия; суммарно до 256 инструкций за managed update/F6. Ошибка графа прекращает его исполнение, показывая код и UUID узла, но не останавливает ECS и физику.
- Переход на уровень и повтор создают новый экземпляр. Значения графа пока не входят в контрольную точку и не сохраняются на диск. Графы не могут вызывать произвольные методы движка.
- Экспорт и копирование проекта из примера включают только проверенные графы текущего каталога. Копирование отдельной сцены выдаёт новый GraphId, сохраняет локальные узлы/переменные и переназначает ссылки на скопированные сущности-триггеры.
- Adventure содержит два реальных графа подсказок. Portable compiler smoke и WindowSmoke проверяют F5, экспорт, смену уровня, создание шаблона и копирование графа.

## 18. Вертикальный срез VL-03: визуальное редактирование

- В сохранённой сцене нажмите «Граф логики…». Если файла нет, создаётся черновик с готовой цепочкой старт → сообщение → завершение. Исходный файл появится только после сохранения.
- Выберите тип в панели и добавьте узел. Перемещайте узел за заголовок; нажмите выход, затем вход другого узла для связи. Выбранный выход можно отсоединить. Новая связь заменяет прежнюю связь этого выхода; циклы запрещены. Цвета отличают истинную и ложную ветки.
- Инспектор поддерживает текст, выбор сущности-триггера, переменной и значение Int32; изменение подтверждается кнопкой «Применить». Локальные переменные создаются и изменяются с именем и начальным значением; удаление используемых переменных заблокировано. Undo/redo хранит до 100 неизменяемых снимков графа, включая перемещение и удаление узлов.
- «Проверить» компилирует черновик без исполнения. Ошибка выделяет соответствующий узел, когда известен его UUID. «Сохранить» компилирует и атомарно заменяет только неизменившийся исходник. Отмена закрывает без записи. Неподдерживаемый формат не переписывается.
- Граф редактируется отдельно от сцены, поэтому перед открытием сохраняется сцена (Ctrl+S). Расширение действий, подграфы и отладчик исполнения — следующие итерации.

## 19. Вертикальный срез VL-04: игровое состояние из графа

- Событие выхода из триггера привязывается независимо от входа к тому же объекту. Используются только реальные записанные переходы; при портале, завершении игры и исчезновении собранного объекта новые события не синтезируются. Копирование сцены переназначает ссылки обоих типов.
- Три узла: изменение здоровья на целое число от −100 до 100, победа, поражение. Значения ограничены 0–100; нулевое здоровье завершает игру поражением. Изменение здоровья включает индикатор даже в сцене без аптечек и зон урона.
- Успешное исполнение события возвращает ограниченный список типизированных команд. Неуспешная компиляция или исполнение не публикуют команды. Runtime применяет команды последовательно; первый терминальный исход блокирует последующие команды и стандартное действие того же триггера. Узел «Победа» может явно завершить игру без сбора всех объектов.
- Start исполняется после инициализации игрового состояния и до первого наблюдения триггеров, также в сценах без игрока. Состояние новых миров, повтора и перехода остаётся изолированным.
- Узлы доступны в визуальном редакторе и в той же библиотеке для F5/Game.exe. Проверены типы, диапазон, бюджет, публикация команд и прохождение Adventure с переопределённым порталом.

## 20. Вертикальный срез VL-05: инспекция графа в F5

- В предпросмотре сцены с графом открывается панель «Отладка графа»: тип последнего успешно исполненного события, UUID триггера, текущие локальные Int32 и узлы маршрута в порядке исполнения. Видны типы и UUID узлов. После F6 обновляется тот же снимок.
- При отказе графа показываются последняя успешная трасса, неизменённые значения и причина отказа. Снимки не дают права изменять IR, значения или объекты мира. Панель обновляется по ревизии графа, не выделяет снимки каждый кадр и отсутствует в Game.exe.
- После перезапуска или смены уровня отладчик работает с новым экземпляром графа. Breakpoints и пошаговое исполнение отдельных узлов внутри события остаются следующим этапом.

## 21. Вертикальный срез VL-06: события таймера

- Узел «Таймер»: 1–36000 фиксированных тиков (60 тиков = 1 секунда игрового времени), одноразовый либо повторяемый. Интервал отсчитывается с создания экземпляра мира, а не с открытия редактора.
- F5 и Game.exe продвигают таймеры только на реально выполненные native fixed steps; пауза не продвигает часы, F6 выполняет один тик. Миры с таймерами разбивают догоняющее обновление на шаги как платформенный runtime. После наблюдения движения/триггеров данного шага срабатывают таймеры, срок которых наступил, в порядке регистрации событий.
- Общий бюджет графа на managed update/F6 расходуется совместно входами, выходами и таймерами. Одно событие не публикуется частично при ошибке; первое терминальное состояние или переход прекращают новые события. Таймер нельзя запустить дважды за один тик. Повтор/смена уровня создают новые часы.
- В редакторе задаются интервал и флаг повтора, отладчик показывает событие «Таймер». Проверки охватывают интервалы, одноразовое/повторное исполнение, порядок, бюджет, F6 и фактические тики Update.

## 22. Вертикальный срез VL-07: переход между сценами из графа

- Узел «Перейти в сцену» выбирает другую сцену проекта по имени, сохраняет её UUID, не путь. Может использоваться после событий, условий и таймеров. Текущая или отсутствующая сцена отклоняется.
- Граф создаёт типизированную команду перехода только после успешного события. Runtime использует существующий механизм смены мира F5/Game.exe. Первый терминальный исход/переход прекращает остальные команды и стандартное действие того же триггера. Взаимные автоматические переходы требуют авторской задержки/условия.
- Перед сохранением каталог перепроверяется; перед F5 и экспортом целевые UUID всех графов проверяются в точном каталоге сцены. Дублирование сохраняет межсценовые ссылки и переназначает локальные триггеры.
- Тест самостоятельной игры переходит с обычного триггера через граф на второй уровень, возвращается через обычный портал; проверяет недействительную/собственную цель, точные экспортированные исходники и копирование сцены.

## 23. Вертикальный срез VL-08: клавиатурные события

- Узлы «Клавиша нажата» и «Клавиша отпущена» используют стабильные физические клавиши A–Z, 0–9, пробел, Enter и стрелки, независимо от раскладки. Escape, модификаторы и функциональные клавиши остаются за управлением редактора/игры. Для каждого направления событие данной клавиши может быть зарегистрировано один раз.
- F5 и Game.exe принимают события даже без назначенного игрока. Повтор ОС не создаёт лишнее событие; при утрате фокуса очередь и удерживаемые клавиши сбрасываются без синтетических игровых отпусканий. Очередь из 128 переходов ограничена, при переполнении граф отключается с диагностикой до исполнения событий переполненного шага.
- Переходы выполняются в порядке получения после успешного native fixed step и до наблюдения игровых триггеров/таймеров этого шага. События клавиатуры, триггеров и таймеров используют один общий бюджет managed update/F6. При паузе F5 можно подготовить ввод для F6; пауза Game.exe не принимает игровые клавиши.
- Отладчик показывает имя физической клавиши и маршрут. Проверки включают дубликаты событий, отсутствие незапрошенного повтора, фокус, ограничение очереди, настоящий ввод в окне без игрока и изоляцию миров.


## 24. Вертикальный срез VL-09: целочисленная арифметика

- Дополнительные встроенные узлы: subtract_int, multiply_int, divide_int, modulo_int (с префиксом forge.variable), branch_int_gt/lt/le/eq/ne (forge.flow). Все целочисленные узлы принимают UUID локальной переменной и ровно один операнд: прежнюю константу Int32 value либо operand_variable_id (UUID другой или той же переменной). Второе значение читается из текущего транзакционного состояния; ветки true/false обязательны.
- Деление округляется к нулю, остаток сохраняет знак делимого; остаток от деления на −1 равен 0, включая Int32.MinValue. Нулевой делитель-константа отклоняется до исполнения (GRAPH_DIVIDE_ZERO); при нулевом значении переменной событие атомарно прекращается с тем же кодом. Переполнение даёт GRAPH_OVERFLOW, не публикуются частичные изменения состояния и команды. Форматы ранее поддерживаемых узлов/портов не изменены.
- Все операции доступны в визуальном редакторе и отладчике. Portable smoke проверяет обе ветви всех шести сравнений, знаковые операции, нулевой делитель, переполнение и атомарность, WindowSmoke — создание, редактирование и проверку узлов через черновик.


## 25. Вертикальный срез VL-10: управление видимостью объектов

- Узел forge.game.set_visible содержит entity_id включённого объекта текущей сцены и Boolean visible. Инспектор показывает имя и UUID-подсказку, чтобы отличать одинаковые названия; флажок выбирает показ или скрытие.
- Команда публикуется только при успешном событии, применяется к изолированному runtime-состоянию. Не изменяются ECS и Transform, коллизионная геометрия, события триггеров или камера. Скрытие не эквивалентно удалению, отключению или возврату собранного предмета. F8 сохраняет геометрию скрытых препятствий.
- F5 и Game.exe исключают скрытые сущности из обычной/нативной отрисовки, сохраняя снимок их положения для камеры и отладки. Каждое создание мира сбрасывает скрытые состояния, затем исполняет Start графа.
- При копировании сцены локальные UUID команд переназначаются. Отсутствующие или отключённые объекты отклоняются при сохранении, F5 и экспорте. Тесты проверяют тип и контекст, реальную видимость в окне, сохранение геометрии, клавиатурное событие и копирование.


## 26. Вертикальный срез VL-11: числовые сообщения HUD

- forge.flow.message_int принимает text (Unicode-префикс 0–280 символов) и UUID локальной Int32-переменной. В событии значение читается из текущего транзакционного состояния, форматируется десятичным числом без локалезависимых разделителей. Сообщение не является шаблоном, кодом или выражением.
- forge.flow.clear_message без параметров публикует пустую строку. Отсутствие нового сообщения по-прежнему оставляет прежний HUD, очистка скрывает его. При нескольких сообщениях одного события используется последнее успешное. Ошибка события не заменяет HUD частичным сообщением.
- В редакторе выбираются переменная и префикс, удаление используемой переменной блокируется. F5 и Game.exe используют общий существующий HUD. Тесты проверяют счётчик, очистку, отсутствие действия, недопустимый префикс, неизвестную переменную и фактический текст в оконном предпросмотре.


## 27. Вертикальный срез VL-12: события кнопок

- forge.event.ui_click имеет ровно один параметр button_id (UUID HUD-кнопки текущей сцены) и порт out. Одна регистрация на кнопку; отсутствующая кнопка и дублирующие события отклоняются при компиляции. При копировании сцены локальные UUID элементов HUD сохраняются вместе со ссылками.
- Runtime объединяет активации кнопок и клавиатурные переходы в одной FIFO очереди до 128 событий, исполняемой при успешном фиксированном тике с общим бюджетом графа. Сброс фокуса и мира удаляет накопленные активации. Инспектор показывает имя кнопки, отладчик — последнее событие, UUID и трассу. Обычный 2D Game.exe использует тот же runtime.


## 28. Вертикальный срез VL-13: видимость HUD

- forge.ui.set_visible имеет UUID element_id и Boolean visible; допустимы только элементы HUD текущей сцены. Компилятор проверяет контекст, граф публикует типизированный GraphGameCommandKind.SetHudVisible только после успешного события.
- Состояние видимости принадлежит миру и сбрасывается при новом запуске или смене сцены. Скрытие блокирует новые клики, но не удаляет сам элемент и не влияет на физику. Граф редактора хранит UUID и разрешает ссылки после копирования сцены.


## 29. Вертикальный срез VL-14: общие значения сеанса

- Узлы forge.session.store_int и forge.session.load_int имеют ровно два параметра: UUID локальной Int32-переменной (variable_id) и строковый key. Сохранение копирует локальное значение в общий слот, загрузка копирует слот в локальную переменную. Это не переменная-ссылка и не автоматическая синхронизация. Имя длиной 1–48 символов состоит из букв, цифр, _, -, .; сравнение Ordinal с учётом регистра. Отсутствующий слот читается как ноль.
- Каждый экземпляр игры владеет одним GraphSessionState с максимум 64 записанными именами. Последовательное выполнение событий в игровом потоке использует независимый снимок. Новое имя сверх лимита отклоняет всё событие с GRAPH_SESSION_LIMIT. При ошибке не меняются ни локальные, ни общие числа, ни команды игрового мира.
- F5 и самостоятельная игра передают сеанс при смене сцены; локальные переменные, таймеры, видимость и другие состояния мира создаются заново. Контрольная точка хранит отдельный снимок общих значений на момент активации после графового события входа; восстановление копирует снимок. Затем Start новой сцены выполняется как обычно и может изменить значения. Полный повтор без контрольной точки и новый запуск создают пустой сеанс. Проект и экспорт не содержат записанных во время игры значений. Дисковое сохранение не реализовано.
- Adventure записывает номер этапа при контрольной точке, переходе и опасной зоне и загружает его при старте уровня. Portable-тесты проверяют считывание, изоляцию, лимит и откат; оконные тесты проверяют перенос в Game.exe и восстановление снимка.


## 30. Вертикальный срез VL-15: отладка общих чисел

- F5 показывает отдельный список общего состояния по имени (Ordinal), отдельно от локальных Int32. Снимок хранит только копии пар; просмотр не меняет ни граф, ни сеанс. В уровне без локального графа панель доступна, когда в сеансе есть значения. В Game.exe отладчик не отображается.
- HUD может напрямую читать именованное общее число (UI-07): в отличие от узла load_int, он не изменяет локальную переменную, не требует локального графа и получает последнее успешно опубликованное значение.


- AUD-04: forge.audio.play (asset_path, volume Int32 0–100) и forge.audio.stop (asset_path) принимают только канонические плоские WAV пути Assets/Audio. Компилятор запрещает обход каталога, неоднозначные имена и более 16 уникальных ресурсов. Код графа не открывает файлы и устройства; успешные события возвращают типизированные PlayAudio/StopAudio, которые обрабатывает владелец сцены.

- AUD-05: forge.audio.play принимает необязательный Boolean loop (старые графы работают как one-shot); forge.audio.set_volume (asset_path, volume Int32 0–100) публикует отдельную команду и не запускает клип. Узлы используют тот же лимит 16 уникальных WAV.

### Камера в графе сцены

| Тип узла | Данные | Результат |
|---|---|---|
| `forge.camera.follow_entity` | `entity_id`, UUID включённого объекта этой сцены | Включает слежение за целью. При копировании сцены UUID переназначается. |
| `forge.camera.zoom_percent` | `percent`, Int32 от 15 до 400 | Задаёт абсолютный масштаб в процентах. |
| `forge.camera.reset` | Без параметров | Восстанавливает цель и масштаб из файла сцены или свободный вид по центру. |

Команды применяются после успешного события в порядке обхода. До отрисовки мир хранит только признак сброса и последние значения цели и масштаба после сброса. Повторная отрисовка не отменяет ручное управление. Переход на другой уровень создаёт новый мир. [Пример с триггером и клавишей](Camera-2D.md).


## VL-16 — Снимок игровых счётчиков

Узел `forge.game.read_int` v1 имеет вход/выход Flow и два точных свойства: UUID существующей локальной Int32-переменной (`variable_id`) и источник (`source`: health, collected, goal). Редактор предоставляет список источников и переменных, сохраняет узел обычным графом с undo/redo. Компилятор отклоняет произвольные источники и несуществующие переменные.

При Start, TriggerEnter/Exit, KeyDown/Up, UiClick и Timer host передаёт неизменяемую копию текущих здоровья, количества собранных и общего числа предметов. Значения фиксируются **на начало каждого события**: отложенные ChangeHealth и другие команды этого события исполняются только после успешного графа; preset триггера также исполняется после графа. Например, вход в зону предмета ещё не включает этот предмет в число собранных, а последующее событие или таймер видит обновлённый счёт. Результат записывается в обычную локальную переменную, откуда его можно использовать в сравнении, арифметике, сообщении, HUD или сеансе. Отсутствующий/некорректный host snapshot завершает событие GRAPH_CONTEXT без частичного изменения переменных, сеанса или публикации команд. Никакого произвольного доступа к состоянию ядра.


## VL-17 — Навигация и копирование узлов

Поиск по локализованному названию, отображаемому содержимому, стабильному типу и UUID фильтрует список всех узлов текущего черновика без изменения документа. Выбор результата и команда перехода выделяют исходную карточку и прокручивают холст; вооружённый выход отменяется, чтобы поиск не создавал связь.

Копирование доступно для обычных узлов в пределах лимита 256. Создаётся независимая карточка с новым UUID и копией свойств, привязки к существующим локальным переменным остаются прежними. Связи и регистрации событий не копируются; уникальные стартовые и прочие event-узлы исключены. Пока пользователь не соединит копию, проверка графа может сообщать о неполной цепочке и сохранение не выполняется. Действие имеет один undo/redo.


### VL-18 — управление анимацией

`forge.animation.control` (v1): вход/выход Flow, точные свойства `entity_id` (UUID активного объекта с authored SpriteAnimation2D) и `action` (pause/resume/restart). Проверяется при сохранении/loading/export/inspection; при копировании сцены UUID переносится. Успешный event dispatch возвращает ограниченную команду, ошибочный не публикует её. Host применяет действие к существующему cursor: pause удерживает кадр и фазу, resume продолжает фазу, restart сбрасывает фазу в выбранный начальный кадр и снимает паузу. Действия применяются в установленном порядке диспетчеризации, последующие реальные фиксированные тики могут продвинуть кадр. Не меняет ECS identity, physics, visibility или authored scene; transient state не записывается в checkpoint, новая world/Start создаёт новое состояние.

VL-19: `forge.animation.select_clip` (v1), Flow in/out, exact UUID properties `entity_id`, `clip_id`. The latter belongs to the enabled target entity, not a global ID; missing/wrong-owner references reject the graph. The deferred typed command changes the cursor to another authored clip (same clip is a no-op; restart remains separate). Copying scenes remaps entity UUID but preserves entity-local clip IDs. All dependencies enter export.


### VL-20: actual player movement events

`forge.event.movement_start` and `forge.event.movement_stop` have no properties or payload and one flow output each; at most one entry per type. The host observes completed controlled-player displacement once per actual fixed tick. No initial stop, repeat on held input, zero-step events or events without a controlled player. At a wall or scene bound movement stops even when a key is held. Motion transitions are dispatched after automatic clip switching and before timers, under the same event budget and deferred-command rules. This lets a graph override the automatic clip at the transition or show UI, audio or gameplay responses. The event also works with no animation component.


### VL-21: player speed modifier and movement snapshot

`forge.player.speed_percent` has the exact Int32 property `percent` from 0 to 400. It sets a noncompounding modifier of the authored player speed (100% restores, 0% stops input-driven displacement, without disabling gravity or external physics). Effective speed is capped at 10,000 scene units/sec. The solver sees the modifier at its next movement calculation; a world without a configured player ignores the command. Commands are deferred until the event succeeds, and a fresh world begins with the authored speed. The `forge.game.read_int` node also supports `speed_percent` (current requested modifier, 0 without player) and `player_moving` (0/1 actual previous completed motion observation, including the current edge when triggered by a movement event). Like health/collected/goal, both values are sampled at event start. They do not read commands deferred inside that event or edit scene files.


### VL-22 — Импульс динамического тела 2D

`forge.physics2d.apply_impulse` (node v1, Flow in/out) принимает `entity_id` активного динамического тела и два Int32 `x_tenths`, `y_tenths` от −1000 до 1000, не оба нулевые. 10 соответствует 1 Н·с; Y вниз. Компилятор сцены, инспектор, аудит и экспорт проверяют реальную цель (не static, trigger или kinematic). Копирование сцены переназначает UUID. IR выдаёт типизированную команду только после успешного события; хост применяет её через существующий solver ABI на безопасной границе, не записывает Transform2D и не меняет файлы сцены. При недоступной цели граф изолирован с GRAPH_PHYSICS. Активное управление игроком может изменять скорость последующего тика; импульс не является постоянной силой. F7/F6 и одноразовые таймеры следуют обычным правилам игрового времени.


### VL-23 — непрозрачность объекта по событию

`forge.sprite.set_opacity` v1: вход и выход Flow, обязательный UUID активного объекта `entity_id`, ровно одно из целого `percent` (0–100) или UUID локальной Int32-переменной `operand_variable_id`. Компилятор проверяет цель, тип, диапазон и переменную, копирование сцены переназначает UUID объекта. Переменная читается из текущей транзакции (имеются изменения ранних узлов), результат ограничивается 0–100. Успешные события публикуют типизированную команду SetOpacity; при превышении бюджета команда не применяется. Runtime меняет только непрозрачность снимка для обоих 2D-адаптеров, сохраняет параллакс, независимую видимость, трансформ, камеру, физику и данные сцены. Повторный запуск сцены использует авторские значения, затем события Start. С таймером и арифметикой можно создавать появление/исчезновение без произвольного кода.


### VL-24 — события контактов 2D (реализация)

`forge.event.contact_enter` / `forge.event.contact_exit` (version 1, порт out) принимают UUID двух разных физических тел: `entity_id` — активное динамическое, `other_entity_id` — любое другое активное твёрдое. Сенсоры, отсутствующие, отключённые, декоративные объекты и пары тела с самим собой запрещены при проверке сцены. Пара неориентированная: обратный выбор не создаёт дубликат события того же типа. При копировании сцены переназначаются оба UUID. Инспектор показывает два выбора; Undo/Redo сохраняет весь узел.

Хост F5/Game.exe сравнивает bounded read-only snapshots ABI 1.6 по авторским парам после каждого реально завершённого fixed step, независимо от игрока. При catch-up обновление делится на фиксированные шаги; пауза не меняет снимок, F6 даёт один шаг. Выходы обрабатываются перед входами, внутри группы — стабильный порядок UUID; все события используют общий бюджет текущего обновления и прекращаются при terminal outcome/scene change. Недоступный/ошибочный снимок изолирует граф, не создавая ложного выхода; ECS/solver продолжают работать. Это контакты решателя (включая speculative пары), а не точная геометрическая проверка пересечения; отдельные события sensor добавлены в VL-25; очередь всех native contacts остаётся отдельным этапом. Отладчик сохраняет оба UUID пары.


### VL-25: события native Box2D сенсора

`forge.event.sensor_enter` / `forge.event.sensor_exit` (version 1, порт out) принимают направленную пару: `entity_id` — активный сенсор, `other_entity_id` — другое активное динамическое тело. Обе ссылки проверяются по сцене; направление не канонизируется, узлы не дублируют обычный триггер или solid-contact event. Инспектор показывает подходящие объекты, Undo/Redo и копирование сцены сохраняют обе ссылки. F5/Game.exe опрашивает снимки ABI 1.7 после реального fixed tick/F6, включая catch-up и сцену без управляемого игрока. Снимки всех авторских пар проверяются до событий; сначала выходы, затем входы, в каждой группе solid pairs перед sensor pairs, стабильный порядок UUID. Используется общий бюджет графа и отладчик с направленными UUID сенсора/посетителя. Недоступные снимки изолируют граф без ложных выходов. Legacy-триггеры работают без изменений.

### VL-26: условие пересечения отрезка с коллайдером 2D

`forge.physics2d.branch_ray` (version 1, вход in и обязательные выходы true/false) читает текущие native позиции двух разных активных сущностей этой сцены: `entity_id`, `other_entity_id`. Поля `layer` (Int32 1–8), `mask` (Int32 0–255), `include_sensors` (Boolean). Запрос идёт через ABI 1.8 к геометрии Box2D, начальное тело исключено; начальное перекрытие не считается попаданием, остальные тела включая конечное учитываются по взаимным маскам. True — есть пересечение, False — успешно завершённый промах. Мир без solver, старый ABI, совпавшие позиции, отсутствующая сущность или превышение native бюджета дают GRAPH_PHYSICS с UUID узла, без фиксации частичных результатов dispatch. Команды графа всё ещё отложенные; query read-only, не двигает мир. Условие работает при любом событии, включая Start и Timer/F6, через общий бюджет инструкций и отладчик F10; UI в RU/EN, undo/redo, сохранение, копирование сцены переназначает обе ссылки.


### VL-27: перекрытие области Physics 2D

`forge.physics2d.branch_area` (version 1, вход in, выходы true/false) вычисляет текущий ориентированный прямоугольник по позиции и повороту живой сущности `entity_id`, исключая её собственное тело. Поля `half_width` и `half_height` — Int32 1–50000 (world units, независимы от масштаба сущности), `layer` 1–8, `mask` 0–255 и Boolean `include_sensors`. True — геометрическая область содержит хотя бы одну подходящую форму Box2D, False — успешно прочитанная пустая область. Начальное перекрытие учитывается; запрос narrow phase, не AABB или снимок сенсоров. ABI 1.9 проверяет live World, лимит 4096 форм; недоступность, неправильная геометрия, старый ABI или отсутствующий центр дают GRAPH_PHYSICS c UUID узла, без частичной фиксации dispatch. Поддерживает RU/EN, undo/redo, дублирование графа и перенос UUID при копии сцены, обычный бюджет и F10.

### VL-28: фактическая длина и разрыв соединения 2D

- `forge.physics2d.branch_joint_length` (version 1, вход in, true/false): `entity_id` — UUID активного твёрдого тела-владельца, `length` — целый порог 1–50000 единиц сцены. True, когда живое соединение Box2D имеет фактическую длину не меньше порога. Отсутствие связи в доступном solver — false, недоступная физика или неверная сущность — GRAPH_PHYSICS, а не ложный результат.
- `forge.physics2d.break_joint` (version 1, in/out): `entity_id` — UUID владельца. Подготавливает типизированную команду разрыва только при наличии связи. Команда выполняется после успешного события; повторный разрыв отсутствующей связи безвреден. Никаких изменений авторского файла сцены. Условие в том же событии читает состояние до отложенных команд, следующее событие видит разрыв.

Инспектор выбирает твёрдое тело (исключая сенсоры), условие редактирует порог; при копировании сцены UUID обновляются. F5/Game.exe используют тот же native joint solver ABI 1.10 и отладчик графа.
