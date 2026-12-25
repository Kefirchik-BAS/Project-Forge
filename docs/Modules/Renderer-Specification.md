# Renderer Specification

**Статус:** Draft 1.0  
**Основа:** TDD 1.2, ADR-0004.

## 1. Цель

Forge Renderer предоставляет backend-neutral графический API для runtime и editor viewport. bgfx — реализация backend, а не публичная зависимость игровых проектов.

## 2. Архитектура

- Renderer Frontend: public API, resource handles, validation.
- Render Graph: pass dependencies, resource lifetimes, transient resources.
- Renderer2D: sprites, shapes, text batches, layers.
- Renderer3D: meshes, cameras, materials, lights.
- Shader System: source, defines, compilation, cache.
- Backend: bgfx.
- Diagnostics: GPU timings, resource counts, memory estimates.

## 3. Public abstractions

- GraphicsDevice;
- RenderContext;
- RenderTarget;
- Texture;
- Buffer;
- Shader;
- Material;
- Camera;
- Mesh;
- SpriteBatch;
- RenderPass;
- RendererCapabilities.

Каждый resource имеет typed handle, generation и explicit release/lifetime policy.

## 4. Backend initialization

1. Получить native window handle от Platform layer.
2. Запросить доступные renderer backends.
3. Выбрать backend по платформенной политике и пользовательским настройкам.
4. Создать bgfx instance и swap chain.
5. Проверить обязательные capabilities.
6. Создать базовые render targets.
7. Отправить Ready event.

При отсутствии поддерживаемого backend Engine Host возвращает диагностический отчёт с доступными GPU/driver данными.

## 5. Backend policy

- Windows initial compatibility backend: Direct3D 11.
- Direct3D 12/Vulkan — дополнительные варианты после тестов и capability checks.
- Linux/macOS — выбираются после platform validation.
- WebGL2 — отдельный experimental target, пока не пройдены web integration tests.

Renderer API не обещает одинаковую производительность или одинаковый набор возможностей всех backend. Capabilities доступны через query API.

## 6. Frame model

Frame:
1. Collect render commands.
2. Build/validate graph.
3. Resolve resource dependencies.
4. Submit passes.
5. Present.
6. Collect GPU timing and diagnostics.

Render thread affinity документируется. Editor UI thread не вызывает bgfx API напрямую.

## 7. 2D pipeline — first release

- orthographic camera;
- sprite texture;
- tint/alpha;
- pivot;
- sorting layer/order;
- source rect/atlas region;
- batching;
- resize/DPI;
- texture filtering;
- debug overlay.

Базовая корректность важнее сложных post effects. Сначала обеспечить правильную прозрачность, порядок слоёв и стабильное позиционирование.

### TileMap-01: фон сцены 2D

- Версионированное значение `Settings["forge.tilemap2d"]`: объект `Version: 1`, `CellSize`, `Cells` (массив уникальных `X`, `Y`, `AssetPath`). Старые сцены без ключа имеют пустую карту. Клетки сериализуются по Y, X; координаты обозначают центр клетки, допустимы только края в пределах ±10000.
- Разреженные чанки 16×16 с floor-делением отрицательных координат; запрос видимости отбирает пересекающиеся чанки и клетки. Ограничения: 8–256 единиц на клетку, 16384 клетки, 1024 символа пути и 1048576 символов всех ссылок.
- Один неинтерактивный Avalonia drawing surface рисует видимые клетки перед сущностями; нативный SpriteBatch отправляет видимые тайлы первой группой в слой −1000, затем спрайты (стабильная сортировка). При превышении вместимости 4096 команд нативный viewport сообщает ограничение и возвращается к Avalonia.
- Общие координаты и изображение целиком растягиваются на клетку. Используются кэш изображений проекта и безопасная проверка путей; аудит отображает ссылки TileMap2D, экспорт включает только используемые ресурсы, неподдерживаемые ссылки отклоняются до запуска.
- Декоративные тайлы не имеют ECS-идентичностей, физики или логики. Atlas/source rect, terrain/autotiling и нативные чанковые mesh batches — отдельные последующие задачи.

### TileMap-02: статические коллизии тайлов

- Формат `Version: 2` добавляет необязательный булев `Solid` у клетки (по умолчанию false); карты v1 декоративны. Если твёрдых клеток нет, запись остаётся v1.
- Кисть с флагом «Твёрдые» задаёт геометрию всей клетки, независимо от альфа-канала. Неперекрывающиеся прямоугольники строятся детерминированно по строкам и столбцам; отверстия сохраняются, лимит 512 областей. Переполнение отменяет весь мазок.
- При запуске создаются скрытые статические ECS-тела **только для объединённых областей**, на слое 1 с маской 255 и обычным материалом. Идентификаторы вычисляются по прямоугольнику и проверяются на конфликт с авторскими UUID. Прокси доступны native SDK-запросам/контактам и F8, но не появляются в списке авторских объектов, шаблонах или графах; изменять позу физически управляемых тел через SDK нельзя. При каждом переходе или восстановлении мир заново строит тела по карте. Кинематический режим без Box2D использует те же прямоугольники и фильтрацию.
- Раздельные коллайдеры на слой, one-way и сложный контур каждой клетки пока не поддерживаются.

### TileMap-03: фильтрация коллизий всей карты

Формат v3 хранит целочисленные `CollisionLayer` (1–8) и `CollisionMask` (0–255), включая настройки пустой карты. Старые карты v1/v2 сохраняют слой 1 и маску 255; запись без нестандартных значений использует v1/v2. Все сгенерированные статические тела получают эти параметры; кинематический и Box2D режимы используют обычную двустороннюю фильтрацию. В редакторе настройки карты сохраняются одним изменением сцены, отмена восстанавливает и карту, и фильтр.


### TileMap-04: визуальные слои

- Четыре фиксированных слоя: 0 — пол, 1 — детали фона, 2 — передний план, 3 — детали переднего плана. Ключ клетки — (слой, X, Y); единые лимиты 16384 клеток и 512 прямоугольников, без дублирования твёрдой геометрии при перекрытии. v4 сохраняет номер слоя и фильтры, v1–3 читаются как слой 0.
- Кисть/ластик и история сохраняют точный слой; прочие слои показаны с прозрачностью 35% по выбору. Основной редактор рисует передний план с прозрачностью 65% и позволяет скрыть его без изменения сцены.
- CPU: фон, сущности, передний план, диагностика; GPU: стабильный порядок фоновых/передних команд на слоях −1000/+1000 до/после спрайтов. Game.exe и F5 используют полную прозрачность самих изображений.


### TileMap-05: инструменты редактирования карты

- Свободная кисть до 256 клеток; линия и контур/заливка прямоугольника перестраиваются от начала перетаскивания. Максимум 24×18 = 432 клетки в фигуре или заливке текущей страницы. Весь жест проверяется по общим лимитам карты и коллизий до изменения.
- Заливка ищет четырёхсвязные клетки с тем же ресурсом и флагом твёрдости (или пустые), только выбранного слоя и текущей страницы. ПКМ выполняет тот же выбор как ластик; СКМ восстанавливает материал и твёрдость без изменения истории.
- Каждый завершённый жест — один шаг локального undo/redo; формат v1–4 и runtime неизменны.


### TileMap-06: палитра и нарезка набора тайлов

- Палитра показывает 24 миниатюры за страницу с поиском по имени; отдельные уменьшенные bitmap освобождаются при смене страницы и закрытии, не занимая кэш полноразмерных спрайтов сцены.
- Выбранный атлас до 4096² можно разделить на равномерную сетку 2–256 тайлов: предпросмотр, число и размер в пикселях. Импорт использует безопасное создание отдельных PNG, уникальные пути, очищает частичный результат при ошибке, не изменяет источник. Новые ресурсы остаются при отмене карты, первый выбран для кисти.
- Формат карты не меняется. Это нарезка набора в отдельные PNG, а не нативный UV-атлас или изменение SpriteBatch ABI.


### Renderer-UV: нативные регионы текстуры

- ABI 1.12: Forge_DrawSpriteRegions принимает до 4096 команд (56 байт): прежний ForgeSpriteDraw и четыре нормализованные UV-координаты. Конечный прямоугольник в диапазоне [0,1], без отражений; совпадающие границы выбирают постоянную координату texel. Старая функция и размер команды 40 байт сохраняются.
- Геометрия, камера, наклон, цвет, alpha и стабильная сортировка слоя не меняются. Разные области одной текстуры объединяются в прежние смежные группы SpriteBatch; backend меняет только UV вершин. Фильтрация текстуры остаётся прежней (для атласа с линейной фильтрацией учитывайте границы соседних тайлов).
- Тест нативного окна проверяет неправильные диапазоны, две половины одной текстуры и на Linux X11 считывает красный/зелёный пиксели, фон и растянутый texel. Нативный C ABI доступен независимо от managed-адаптера; TileMap-07 использует этот контракт.


### TileMap-07: прямые регионы атласа

- Выбор клетки сетки сохраняет прямоугольник X/Y/Width/Height в пикселях исходного изображения, без создания файлов. Размер источника ограничен при выборе; прямоугольник непустой, в пределах 4096² и фактического изображения. Редактор/запуск/экспорт проверяют границы, аудит проекта сообщает PI_TILE_REGION при повреждённом или слишком маленьком атласе.
- Формат SceneTileMap v5 появляется только при наличии регионов; карты v1–v4 остаются совместимыми и не допускают регионов. Ссылки на ту же текстуру дедуплицируются как раньше, столкновения по-прежнему используют целую клетку.
- Avalonia рисует исходный прямоугольник с точечной фильтрацией. GPU использует Forge_DrawSpriteRegions, координаты центров крайних texel исключают смешивание с соседними ячейками при линейной фильтрации; 1×1 допускает совпадающие UV. Обычные спрайты сохраняют прежние UV; старый нативный ABI при наличии регионов возвращает предпросмотр к Avalonia с объяснением.
- Кисть, ластик, пипетка, заливка и история сохраняют конкретную область; палитра и кнопка «Весь спрайт» выбирают целое изображение. Отдельная нарезка PNG остаётся явным альтернативным действием.


### TileMap-08: быстрый выбор области и готовый атлас

- Если пиксельная область точно соответствует равномерной сетке источника (2–256 плиток), её координаты и размеры восстанавливают число столбцов, строк и выбранную клетку. Пипетка и последний выбор в текущем окне позволяют восстановить неквадратную сетку, а стрелки циклически меняют кисть по строкам без истории карты. Невыровненные области остаются допустимыми, но не участвуют в таком переключении.
- Шаблон «2D · Тайловый лабиринт» генерирует непосредственно один PNG 144×96 с тремя непрозрачными и тремя прозрачными плитками; карта использует шесть регионов 48×48. Четыре слоя, маршрут и физика прежние; существующие проекты не меняются.


### TileMap-09: ориентация тайлов

- Формат v6 добавляет QuarterTurns 0–3 и два независимых флага отражения текстуры по осям. Сначала локальное отражение, затем поворот по часовой стрелке вокруг центра клетки. Квадратная форма коллизии не меняется. Нулевое значение не записывается; v1–v5 остаются прежними.
- Кисть, предпросмотр, пипетка, заливка и история используют одинаковую ориентацию. Она не изменяет исходное изображение, ссылку на регион или геометрию физики.
- ABI 1.13 принимает битовые флаги отражения только в Forge_DrawSpriteRegions, даже для целой текстуры; прежний контракт Forge_DrawSprites не меняется. Поворот использует прежний degrees. Avalonia и GPU используют одинаковую последовательность; старый ABI при отражённых тайлах сообщает о несовместимости и возвращается к Avalonia.


### TileMap-10: кисти проекта

- До 32 именованных пресетов (имя до 48 знаков, уникальные без учёта регистра) в редакторском Settings/TileBrushes.json v1. Пресет хранит путь к PNG/JPEG, необязательный регион, ориентацию, твёрдость и выбранный визуальный слой; размер сетки и фильтры физики остаются свойствами карты, не кисти.
- Сохранение и удаление пресета — явные отдельные действия, сохраняются сразу, даже при отмене правки карты. Выбор кисти и работа с каталогом не меняют сцену и не попадают в историю мазков. При выборе проверяются ресурс и границы, отсутствующие пресеты остаются доступными для удаления.
- Ограничение файла 128 КиБ, строгая структура, запрет перенаправленных путей, атомарное обновление и проверка снимка при внешних изменениях. Повреждённый каталог не перезаписывается; диагностика проекта показывает PI_TILE_BRUSH_CATALOG и PI_TILE_BRUSH_SOURCE. Аудит учитывает ссылки кистей; Game.exe не получает редакторский каталог и неэкспортированные ресурсы, используемые только кистью.

### TileMap-11: штамп области

- Режим «Копировать область» снимает прямоугольник до 24×18 клеток выбранного визуального слоя с нормализованными относительными координатами (не менее одной занятой клетки). Снимок в памяти окна не меняет исходник и историю, не является именованной кистью и исчезает при закрытии окна.
- «Штамп области» повторяет снимок на выбранном слое от верхнего левого угла; страницы и слой можно менять. Предпросмотр показывает реальные текстуры/регионы, ориентацию и рамку твёрдых клеток. Размещение за границей страницы отклоняется целиком. По умолчанию пустые клетки прозрачны; опция «Стирать пустоты» удаляет только клетки назначения этого слоя, не затрагивая другие слои или файлы.
- Сохранение формы, каждой ссылки, региона, ориентации и твёрдости; предварительная проверка ресурсов, границ и общих лимитов клеток, символов путей и объединённых коллизий. Вставка — одна запись undo/redo; отсутствие изменений не создаёт запись. Сериализация, ABI и игровой экспорт карты остаются без изменений.

### SpriteAtlas-01: статичный спрайт из атласа

- Необязательный редакторский/игровой компонент `forge.sprite_region2d` v1 содержит ровно четыре целочисленных поля x/y/width/height, в пикселях. Требуется обычный `forge.sprite2d`; исходник и ABI ECS остаются прежними. Регион положительного размера в пределах атласа до 4096×4096, выбран через равномерную сетку. Замена/снятие спрайта очищает регион; отмена восстанавливает точное состояние. Анимация имеет приоритет; статичный регион сохранён для возврата после удаления анимации.
- Габариты объекта, выбор, предпросмотр, относительная форма автоматической маски коллайдера используют размеры региона. Avalonia рисует Crop поверх общего Bitmap, GPU использует обычный Forge_DrawSpriteRegions (ABI 1.12+), UV и одна текстура на источник. Неактуальный регион даёт диагностику `PI_SPRITE_REGION` и блокирует запуск/экспорт, пока ссылка не исправлена. Сохраняются prefab и копии сцены, экспорт копирует исходник как прочие спрайты без дополнительных PNG.
- Кисть TileMap поддерживает собственные области и ориентацию. Прямые регионы в кадрах анимации и инструментах объектов описаны далее.

### SpriteAtlas-02: прямые кадры анимации

- Необязательный массив regions в каждом именованном клипе v6 соответствует массиву frames по длине и порядку: null означает целое изображение, объект X/Y/Width/Height — строго проверяемый регион. UUID клипов, default/moving, FPS, loop, motion-only, ping-pong, reverse и лимиты прежние. v1–v5 остаются совместимыми; при отсутствии регионов запись сохраняет прежний формат.
- «Добавить кадры из атласа без нарезки» использует проверенную равномерную сетку, порядок слева направо/сверху вниз, допускает смесь обычных кадров и областей. Перемещение, удаление, дублирование клипа, undo/redo сохраняют пару путь/регион. Курсор вычисляет точный индекс, даже когда путь совпадает между соседними кадрами; native Sprite2D обновляет путь только при его изменении, обе системы отображения получают активный регион из managed snapshot.
- Предпросмотр клипа и сцены, F5 и Game.exe используют тот же источник, диагностика проверяет все регионы, экспорт копирует один исходник. Автоматический коллайдер объединяет/пересекает различные области независимо, декодирует каждый исходник единожды и сохраняет лимит 64 Ми пикселей сканирования.

### SpriteAtlas-03: выбор области в библиотеке и инструментах объектов

- Библиотека использует временную пару путь/регион, не добавляя файлов или записей истории. Миниатюра использует исходный Bitmap и CroppedBitmap; при фильтрации и обновлении сохраняется только допустимая область того же ресурса. Другой ресурс или явное «Использовать весь спрайт» сбрасывает область. Для выровненных регионов ◀/▶ перемещаются по сетке циклически; активная кисть без незавершённого мазка сохраняется, незавершённые операции отменяются.
- Назначение группе, ghost и одиночное/повторное размещение передают тот же компонент v1; штамп и свободная кисть вписывают именно область в мировую клетку и при включённом флаге добавляют обычный статический прямоугольный коллайдер. Пипетка берёт исходный путь и отображаемую область статичного объекта или начального кадра анимации.
- Дубликаты и ластик сравнивают пару путь/область (null = весь спрайт), а не только путь. Ластик сохраняет существующие проверки координат, масштаба, компонентов, ролей, графа и защиты редактора. Каждое изменение сцены атомарно и отменяемо; выбор области сам по себе не изменяет сцену или ресурсы. Формат сцены и ABI не изменены.

### Particles-01: непрерывные визуальные источники 2D

- Необязательный компонент `forge.particle_emitter2d` v1: восемь проверяемых целых `rate` (1–120/с), `lifetime_ticks` (1–300), `speed` (0–1000 мировых единиц/с), `direction` (−360…360°), `spread` (0–360°), `gravity` (−1000…1000 ед./с²), `size` (1–64 ед.) и `rgb` (0–0xFFFFFF). Поворот объекта прибавляется к направлению; положительная ось Y — вниз. Модальный инспектор применяет только полностью допустимый набор, одним шагом истории. Scene load/save, prefab, F5 и Game.exe используют тот же компонент.
- Независимая managed-модель ProjectForge.Gameplay на фактически выполненных fixed ticks 60 Гц. Дробная частота учитывается целочисленным остатком; устойчивый UUID seed и xorshift32 обеспечивают воспроизводимое распределение углов. Выпущенные частицы остаются в мировом пространстве, полунеявно интегрируют гравитацию, линейно затухают и удаляются в конце срока жизни. Пауза не продвигает эффект, шаг продвигает один такт; скрытый/исчезнувший источник не выпускает новые, старые затухают. Disabled source не регистрируется.
- До 32 авторских источников, 128 частиц на источник и 512 в мире; переполнение пропускает испускание без накопления очереди. Неподвижный snapshot без ECS-сущностей; кадр ограничивается оставшейся ёмкостью 4096 команд после всех объектов и тайлов. Оба рендерера отсекают по камере и рисуют квадраты RRGGBBAA поверх спрайтов, но под foreground tiles (нативный слой 1000, стабильный порядок). GPU использует ранее существующую белую текстуру. Источник только с Transform2D и эмиттером не рисует placeholder.
- Косметические эффекты не участвуют в коллизиях, сохранениях и checkpoint state; пересоздание мира сбрасывает симуляцию. Пока нет пользовательских текстур, пакетных всплесков, локального пространства, графовых команд, освещения и material blend modes; последующие этапы расширяют контракт без изменения старых сцен.


## 8. 3D pipeline — later milestone

- mesh buffers;
- vertex layouts;
- material instances;
- camera projections;
- depth testing;
- basic lighting;
- shadow mapping;
- environment;
- LOD and instancing.

Не добавлять 3D функции в публичный API до проверки реальных сценариев.

## 9. Shader pipeline

- shader source хранится в проекте;
- compiler/toolchain revision закрепляется;
- output включает backend profile, defines, source hash и compiler version;
- shader cache invalidates при изменении любого из этих параметров;
- ошибки компиляции содержат файл, строку и backend;
- runtime fallback material используется только если он безопасен и явно зарегистрирован.

## 10. Resource lifecycle

- GPU resources создаются и уничтожаются через renderer service.
- Деструкторы игровых объектов не вызывают GPU API из произвольного потока.
- Уничтожение откладывается до безопасной точки кадра.
- Device loss приводит к recovery attempt или controlled shutdown.
- Texture streaming и async upload не блокируют UI.

## 11. Editor viewport

Renderer живёт в Engine Host. Editor viewport передаёт native host handle и viewport dimensions. Windows embedding реализуется отдельным adapter. Fallback — отдельное окно preview. Сцена должна оставаться редактируемой при отдельном окне.

## 12. Performance

- batching для 2D;
- instancing для 3D;
- resource cache;
- shader cache;
- asynchronous asset upload;
- GPU memory counters;
- frame timing CPU/GPU;
- render graph transient resource reuse.

Числовые бюджеты фиксируются после baseline benchmark, чтобы не выдумывать цифры без измерений.

## 13. Testing

- backend init/shutdown smoke;
- render-to-texture tests;
- sprite pixel/golden image tests;
- alpha/sorting/pivot tests;
- resize/DPI tests;
- resource lifetime tests;
- shader compilation/cache invalidation tests;
- GPU loss/error handling;
- performance scenes with published hardware/software configuration.

## 14. Acceptance criteria for first 2D renderer

- Editor/Engine Host создаёт render surface.
- 2D camera отображает texture-backed sprite.
- Pivot, scale, rotation, alpha и sorting работают.
- Несколько тысяч sprites могут быть отрисованы в benchmark сцене; целевые значения фиксируются после профилирования.
- Renderer корректно реагирует на resize.
- Ошибка GPU resource creation отображается как diagnostic, а не crash.
- Renderer API не раскрывает bgfx handles в public SDK.
## 15. Scope and security boundary

In scope: graphics abstraction, device lifecycle, render graph, 2D/2.5D/3D submission, shader/material/resource handles, camera and lighting contracts.

Out of scope: physics simulation, scene document ownership, asset source decoding/import, Editor widget layout and direct OS window ownership.

Security:
- Runtime loads validated compiled shader artifacts; shader compilation is a build/import job, not arbitrary runtime process execution.
- Shader/resource sizes and GPU allocations are bounded and validated.
- Backend handles remain opaque; user scripts cannot issue raw GPU commands.
- Device loss and malformed resource data enter controlled recovery paths.


## 16. Error and recovery model

Stable renderer diagnostic categories include backend unavailable, device creation failed, surface lost, device lost, unsupported capability, shader artifact invalid, resource upload failed, GPU budget exceeded and frame submission failed. Recoverable surface/device loss triggers bounded recreation and resource rehydration from validated CPU-side descriptors; non-recoverable device failure transitions the renderer to Failed and reports affected resources. A failed resource creation never publishes a partially initialized handle. The last valid frame may be retained only as a presentation fallback, not as evidence that rendering remains operational.

## 17. Implementation snapshot — 2026-12-23

The first native backend foundation is present in `engine/native/renderer`:
- Backend-neutral `Renderer` interface with a private bgfx implementation.
- Native surface validation, Windows Direct3D 11 selection and an initial Linux X11 surface adapter.
- Device/swap-chain initialization, resize, frame begin/end and owner-thread validation.
- Opaque Engine-scoped RGBA8 texture handles with bounded CPU pixel upload (256 MiB maximum), owner-thread enforcement, process-unique identifiers that are never reused after device recreation, stale-handle rejection and explicit release; renderer teardown releases any remaining textures.
- ABI 1.2 exposes renderer create/destroy/resize/backend query, explicit frame lifecycle calls and opaque RGBA8 texture create/destroy. The Windows Editor now hosts a child HWND through Avalonia `NativeControlHost` and exposes a GPU-diagnostics toggle in Runtime Preview; it is available only in an explicitly bgfx-enabled development build (`run-editor.ps1 -EnableNativeRenderer`).
- Current `Forge_RenderFrame` emits only a native bgfx debug-text diagnostic overlay with backend name and ECS entity count.

Not implemented yet: a dedicated render thread/scheduler, GPU buffer handles, shader compilation/cache, camera transforms, SpriteBatch, texture-backed sprite submission, render graph, device-loss recovery, GPU timing and pixel-readback validation. The native-window smoke test now passes on Windows 2022 using the D3D11 backend and on Ubuntu 24.04 using OpenGL 4.3 under Xvfb/Mesa software rendering. It verifies device/swap-chain creation, backend query, diagnostic frame submission, resize and teardown; it does not perform pixel readback or measure physical-GPU performance. The Avalonia Windows child-HWND viewport is compile-verified but still needs a manual interactive check. Linux has an X11 backend and smoke surface, but no Avalonia X11 display-handle adapter yet. A successful source build is not runtime device or pixel-output verification.

### CAMERA-01 — камера предпросмотра 2D

Редактор сохраняет цель по UUID сущности в настройках сцены (`forge.camera.target`) и начальный масштаб (`forge.camera.zoom`, 0.15–4). Старые сцены без этих настроек открываются со свободной камерой. При удалении цели оба значения удаляются в той же операции истории. Отключённая или отсутствующая в runtime цель не вызывает ошибку.

Каждый кадр F5 центрируется по текущему native Transform2D из ECS snapshot, а не по редактируемому объекту или выделению. Avalonia grid/markers и native sprite view используют один центр и масштаб. При слежении колесо масштабирует вокруг цели; средняя кнопка или Fit All в Avalonia освобождают камеру. Переключатель в игровом окне восстанавливает слежение без изменения сцены. GPU diagnostics всегда стартует со свободной камерой. Это редакторский вертикальный срез, а не новая ABI или полноценная runtime Camera ECS-система.


## 2D sprite presentation — текущий вертикальный срез

- Необязательный компонент сцены `forge.sprite_presentation2d` v1: три целочисленных поля `opacity_percent` (0–100), `parallax_x_percent`, `parallax_y_percent` (0–200). v2 добавляет целое поле `render_layer` (−1000…1000); v1 читается со слоем 0. Отсутствие — 100/100/100/0; сброс удаляет компонент. Проверка при сохранении, загрузке сцены и prefab.
- Для каждой оси отображаемая мировая координата равна `position + cameraCenter * (1 - factor/100)`. Далее обычная камера вычитает свой центр и применяет zoom. При 0% объект не смещается от движения камеры, но масштабируется; при 100% совпадает с исходным положением. Факторы независимы.
- Оба текущих runtime-адаптера (Avalonia F5/Game.exe и native GPU preview) получают одинаковые снимки и используют одну формулу. Native передаёт округлённую alpha 0–255 в существующий RGBA tint; Avalonia использует долю 0–1. F5 и Game.exe с корректной текстурой не рисуют диагностическую подложку или рамку.
- Настройка не меняет мировые трансформы, UUID, анимацию, коллайдеры, цель камеры, игровые события или порядок ECS. Слой задаёт только стабильный порядок отрисовки: меньшие значения сзади, при равных — исходный порядок сцены. Редактор, выбор мышью, пипетка, F5 и native GPU одинаково соблюдают слой. В редакторе положение остаётся авторским, альфа применяется только к картинке; параллакс проверяется в F5. Это управляемый адаптер представления, не новый нативный ECS-компонент, tilemap, материал, shader graph или экранный HUD.
