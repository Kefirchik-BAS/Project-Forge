# In-Game UI Specification

**Статус:** Draft 1.0  
**Важно:** Forge Editor UI на Avalonia и UI создаваемой игры — разные подсистемы.

## 1. Назначение

In-Game UI позволяет создавать интерфейс самой игры: меню, HUD, настройки, диалоги, инвентарь и интерактивные элементы. Он не использует Avalonia и не зависит от Editor process.

## 2. Архитектура

- UI Scene/Canvas — контейнер интерфейса.
- UI Element — базовый элемент и hierarchy node.
- Layout — anchors, offsets, size constraints и layout groups.
- Renderer Adapter — вывод через Forge Renderer API.
- Input Adapter — взаимодействие через Forge Input.
- Text Service — шрифты, shaping и текстовые ресурсы.
- UI Events — pointer, focus, submit, cancel и value changed.
- Accessibility metadata — labels, roles, navigation order.

## 3. Первый базовый набор

- Canvas;
- Panel/Container;
- Image;
- Text;
- Button;
- Toggle;
- Slider;
- ProgressBar;
- ScrollView;
- LayoutGroup.

Более сложные controls (TreeView, DataGrid, rich text editor) не входят в базовый игровой UI.

## 4. Layout

- anchors relative to parent/screen;
- offsets and size;
- min/max constraints;
- horizontal/vertical layout groups;
- padding and spacing;
- aspect ratio constraint;
- safe-area insets where platform provides them;
- resolution scaling.

Layout calculation выполняется отдельно от draw submission. Циклические layout dependencies диагностируются.

## 5. Input and navigation

- pointer hit testing;
- focus;
- keyboard/gamepad navigation;
- submit/cancel;
- modal layer;
- input context integration;
- deterministic z-order and event propagation.

UI input имеет приоритет над Gameplay context, когда UI modal/active и настроен как input consumer.

## 6. Text and localization

Text elements используют font assets и localization keys. Локализованный текст не должен быть жёстко встроен в component logic. Runtime поддерживает Unicode strings; shaping/complex scripts проверяются отдельными tests.

## 7. Performance

- batch compatible UI draw commands;
- cache layout until dirty;
- virtualize large scroll lists in a later extension;
- avoid per-frame allocation;
- expose UI element count and layout/render timings in profiler.

## 8. Serialization and editing

UI hierarchy сериализуется как часть scene/prefab. Изменения через Editor идут командами с Undo/Redo. Runtime-only transient state не записывается в scene unless explicitly marked.

## 9. C# and Visual Logic integration

UI events can invoke C# methods or Visual Logic graph events through stable IDs. UI components do not hold raw managed delegate pointers in Native memory; registrations have explicit lifetime tokens.

## 10. Accessibility

- keyboard/gamepad navigation;
- focus indicators;
- configurable text scaling;
- semantic labels/roles;
- status is not communicated by color alone;
- contrast settings are available where applicable.

Screen-reader integration is platform-specific and requires dedicated validation before claiming full support.

## 11. Acceptance tests

- create canvas with text/image/button;
- layout adapts to two aspect ratios;
- button receives mouse and keyboard/gamepad activation;
- focus and modal navigation work;
- scene save/load preserves hierarchy;
- localization key resolves at runtime;
- UI remains usable at configured UI scale;
- no per-frame allocation in stable static UI scene beyond documented exceptions.


## 12. Dependencies and lifecycle

In-Game UI depends on Core, Renderer, Input and Resource Management public contracts. It must not depend on Avalonia or Editor assemblies. UI document states: Loaded → Instantiated → Active → Suspended → Disposed. Layout and tree mutations are staged at safe points; event dispatch uses a stable snapshot so handlers cannot invalidate active iteration.

## 13. Error handling

Stable categories: invalid_ui_document, missing_resource, unsupported_widget, invalid_layout_constraint, focus_target_missing, binding_failed, event_handler_failed. A failed optional widget is isolated where possible; malformed root documents fail validation before activation. Errors include document/widget IDs and diagnostic IDs without leaking private source content.

## 14. Acceptance extension

Test UI document lifecycle, focus/navigation, event reentrancy, missing resources, layout overflow, scale/DPI changes and disposal with pending asynchronous resource requests.


## 15. Первый реализованный срез UI-01

- Managed-библиотека ProjectForge.GameUI независимо от Avalonia, native ABI и файловой системы валидирует HudDocument v1 и рассчитывает статические текстовые прямоугольники. До 64 текстовых элементов, UUID, Unicode-текст до 300 символов, привязка к четырём углам или центру, отступы/смещение, размеры и шрифт в логических единицах 960×540, RGB. Масштаб равномерный; прямоугольники остаются в пределах viewport.
- SceneHud хранит документ как версионированное значение forge.ui.hud в scene.settings. Старые сцены без HUD работают как прежде. Неизвестная версия, неожиданные поля, неправильные размеры и UUID отклоняются до сохранения, F5 и экспорта. Копирование сцены сохраняет локальные UUID элементов, остальные настройки не изменяются.
- В редакторе «Интерфейс игры (HUD)…» открывает отдельный текстовый редактор с предпросмотром. Добавление и удаление, выбор привязки и параметров, сохранение как одна команда истории сцены (Ctrl+Z), отмена закрывает черновик. Ctrl+S сохраняет проект.
- Обычный 2D F5 и Game.exe используют временный пассивный адаптер HudPreviewCanvas, отдельный от мира и его камеры, с перерасчётом при изменении документа/размера, без создания контролов на каждом кадре. Это не финальный native UI backend: в HWND GPU-диагностике HUD не выводится, пока не реализуется Renderer UI adapter. Никаких интерактивных элементов или заявлений о полноценной системе доступности пока нет.
- Portable smoke проверяет два разрешения, портретный аспект, границы и ошибки; WindowSmoke — модальное редактирование, сериализацию, копирование сцены, F5 и фактическую отрисовку текста из экспортированной игры.


## 16. Вертикальный срез UI-02: кнопки

- HudDocument v1 допускает необязательный массив buttons (старые документы загружаются с пустым массивом). До 32 кнопок, те же логические размеры/привязки, подпись и RGB-цвета текста и фона; UUID уникальны среди всех элементов документа. Кнопки располагаются поверх статических текстов.
- Редактор HUD добавляет, проверяет и удаляет кнопки; черновик по-прежнему отдельный. Кнопка, на которую ссылается граф, не удаляется из сцены до удаления события. Связь задаётся в графе выбором имени и UUID кнопки.
- В обычном 2D F5/Game.exe Avalonia adapter использует Button, а текстовые области не перехватывают мышь. Событие не выполняется при нажатии немедленно: оно попадает в очередь фиксированного тика. В игре на паузе активации не принимаются; F6 в редакторе может обработать накопленный ввод. Потеря фокуса очищает очередь. Нативный HWND/рендерер пока не отображает authored HUD.
- Проверки включают перенос через JSON, одинаковые UUID и цвет, расположение по центру, реальную кнопку окна, очередь событий, F6, потерю фокуса и копирование сцены с графом.


## 17. Вертикальный срез UI-03: привязки чисел

- HudText v1 может содержать необязательный binding с enum source: Health, Collected, Goal, GraphInt. Только GraphInt содержит UUID variable_id локальной Int32-переменной. Текст — буквальный префикс 0–280 символов, без шаблонов или выражений. Кнопки сохраняют статическую подпись.
- GameUI форматирует число инвариантно; если источник недоступен, показывает «—», а не выдуманное значение. Для редакторного предпросмотра предусмотрены явно фиксированные примеры. Источник выбирается в окне HUD, переменная — по имени и UUID.
- При загрузке сцены с графом, F5 и экспорте проверяются все graph-local ссылки; нельзя удалить используемую переменную через редактор или заменить граф документом без неё. Копирование сохраняет UUID переменных и HUD-привязок локально.
- Runtime считывает только сохранённое состояние здоровья, счётчиков и графовых переменных без создания snapshot отладчика. При остановке графа из-за ошибки остаётся последнее подтверждённое значение. Временный Avalonia adapter меняет TextBlock только при изменении числа, не пересоздавая остальной HUD.
- Проверки включают инвариантное форматирование, JSON, недействительные источники и ссылки, реальную настройку и обновление счётчика кликов, сбор/перезапуск Game.exe. Родной GPU UI остаётся отдельным будущим этапом.


## 18. Вертикальный срез UI-04: шкалы

- HudDocument v1 допускает необязательный массив meters (до 16) с теми же привязками и UUID, обязательным числовым binding, целочисленным min < max, RGB-цветами fill/background и буквальной подписью. Модуль GameUI рассчитывает нормализованное заполнение 0–1 с промежуточным Double без переполнения Int32; неизвестное значение даёт пустую шкалу и «—».
- Окно HUD редактирует источник, диапазон и цвета, предпросмотр показывает тестовые значения. Сохранение и дублирование элементов уровня используют тот же формат. GraphInt проверяется при загрузке/сохранении графа также для шкал.
- В обычном F5/Game.exe шкала пассивна, не мешает кнопкам или сцене; она обновляется только при изменении числа и не пересоздаёт дерево контролов. Native renderer UI пока не поддерживается.
- Проверки включают JSON, экстремальные диапазоны Int32, ограничение заполнения, неверный диапазон/цвет/ссылку, реальный редактор, F6 и обновление счётчика; экспортированная игра проверяет заполнение шкалы после сбора и сброса.


## 19. Вертикальный срез UI-05: видимость

- Граф может изменять видимость любого authored HUD-элемента по UUID, не меняя документ и не затрагивая ECS или кадр камеры. Начальный видимый набор восстанавливается при создании мира и затем исполняет Start графа.
- Runtime-адаптер меняет IsVisible существующего контрола без пересоздания; скрытые кнопки не принимают новые активации. Уже принятые пользовательские события остаются в очереди до фиксированного тика. Числовые привязки скрытой шкалы или текста продолжают отражать актуальное состояние.
- Редактор выбирает цель по подписи и UUID; перед удалением элемента нужно удалить его графовые ссылки. Скопированная сцена сохраняет локальные HUD UUID. Проверены типизированная команда, неверная ссылка/тип, реальные скрытие/показ кнопки и её повторная активация в F5.


## 20. Вертикальный срез UI-06: изображения

- HudDocument v1 допускает необязательный массив images (до 32). HudImage имеет UUID, экранную привязку, размеры, PNG/JPEG asset_path под Assets/Sprites, stretch для выбора вписывания с пропорциями или заполнения. Text/FontSize/Color — запасная подпись при ошибке декодирования; числовая привязка для изображения запрещена.
- Редактор выбирает ранее импортированный ресурс, не изменяя исходный файл. Простой список ограничен 4096 прямыми ресурсами и сохраняет текущие ссылки; пропорции и запасная подпись видны в предпросмотре. Отсутствующие и перенаправленные пути отклоняются при сохранении через окно HUD и до F5/экспорта.
- ProjectBitmapCache объединяет прежний 256 MiB ограниченный кеш спрайтов/HUD игрового окна и 64 MiB кеш редактора HUD, одинаково валидирует путь и ограничения файла/размера, освобождает Bitmap при закрытии. При ошибке декодирования показывается запасная подпись вместо подмены ресурса.
- Экспорт добавляет изображения всех уровней в общий набор ресурсов, включая HUD-only; копирование шаблона проверяет их существование. Узел видимости HUD применим к изображениям, они не перехватывают мышь.
- Тесты: синтаксис путей и запрет выхода из каталога, JSON/UUID, предпросмотр, копирование сцены, F5 и реальная загрузка HUD-only изображения в Game.exe; отсутствующий файл блокирует экспорт.


## UI-07. Прямая привязка к общему значению

- Источник SessionInt (числовое значение enum 4) имеет единственное поле session_key, имя по правилам GraphSessionState. UUID local variable недопустим. Другие источники не принимают session_key. Число по умолчанию ноль, даже если у сцены нет графа.
- Поле имени активируется при выборе источника «Общее число сеанса» в инспекторе HUD. Текст и шкала используют свежий снимок при обычном Render, без пересоздания контролов. Универсальный модуль GameUI не зависит от реализации графов; адаптер читает число из текущего сеанса.
- Adventure показывает этап на обоих уровнях прямой привязкой. Тесты проверяют сериализацию, некорректные поля, предпросмотр редактора, реальную шкалу после клика, а также обновление текста при переходе в Game.exe.


### Player movement HUD sources

Two optional integer bindings expose the world-local requested player speed percentage (0–400; zero without a controlled player) and actual movement status (0/1). Text and meter widgets can display them without a graph variable; serialized source IDs are appended to preserve existing values. Preview samples are 100 and 1. Bindings allow neither a variable UUID nor a session key.


## UI-08: девятисегментные изображения

- У изображения HUD есть необязательное свойство `nine_slice` (left/top/right/bottom, целые пиксели 0–1024, не все нули). Отдельная галочка и четыре поля в инспекторе; простой stretch отключён. Без свойства остался прежний HudDocument v1, старые изображения и их пропорции не изменены.
- Все четыре границы задаются по исходному изображению. Суммы двух противоположных границ меньше ширины/высоты. Геометрия GameUI делит изображение на максимум девять областей: углы сохраняют размер по масштабу логического HUD, центр и края растягиваются; если прямоугольник слишком мал, противоположные границы пропорционально сжимаются. Нулевые области пропускаются.
- Общий Avalonia-адаптер использует точные исходные пиксели, без девяти отдельных контролов, дополнительных текстур, перехвата мыши и изменений исходника. Применяется в редакторе, F5 и отдельном игровом окне, включая вращение и графовую видимость. Отсутствующий или несовместимый ресурс не пропускает запуск/экспорт; ошибка декодирования в предпросмотре оставляет запасную подпись.


## UI-09: готовая рамка-пример

- Кнопка «Добавить рамку-пример» создаёт оригинальное обрамление 96×96 с прозрачным внешним контуром и готовыми границами 24 пикселя. Новый элемент HUD 300×180 по центру сразу выбран и доступен для перетаскивания, изменения размеров и замены исходного изображения.
- PNG создаётся только при явном нажатии, в существующем непренаправленном Assets/Sprites с уникальным именем. Исключено перезаписывание пользовательского ресурса; общий генератор с примером автотайлов. Отмена HUD не записывает элементы в сцену, но явно импортированный файл остаётся (подсказка на кнопке).

## HUD-PANEL-COORD-01. Фокус игровых панелей

Необязательное поле `focus_policy` в HudDocument v1: 0 — независимый элемент (отсутствует в старом JSON), 1 — участник модальной панели (требуется непустое точное имя `screen`), 2 — скрывать при активной модальной панели. Остальные свойства и начальная видимость не изменяются. Элементы режима 1 с одинаковым точным именем образуют одну панель; панель считается открытой, пока хотя бы один её участник логически видим. Последняя открытая панель имеет фокус. После закрытия она возвращает фокус предыдущей логически открытой панели. При одновременном открытии через условия сессии порядок групп определяется точным порядком имён. Модальность относится к HUD, не блокирует движение игрока или произвольные клавиши.

Настройка «Фокус интерфейса» в редакторе элемента; выбор имени существующей группы или ввод нового. В менеджере экранов можно явно применить режим ко всем элементам выбранной группы; смешанная группа не изменяется без выбора. Для открывающей подсказки используйте «Скрывать при модальном окне», а постоянному счётчику оставьте независимый режим. Смена/разгруппирование не переписывает граф; при удалении имени модальные элементы становятся независимыми. Новые мастера панелей выбирают режимы автоматически. Ранее сохранённые сцены не меняются без явной правки.

Рендеринг и очередь кликов используют одну эффективную видимость; подавленный элемент не может принимать/исполнять клик, включая уже поставленный в очередь. Фокус не меняет значения ключей, внутренние переменные панели, графовую видимость или формат контрольных точек. В авторском холсте все элементы остаются доступными для редактирования.
