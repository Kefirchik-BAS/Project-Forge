# Changelog

Все заметные изменения Project Forge фиксируются здесь. Формат ориентирован на Keep a Changelog; версия продукта будет объявлена после появления первого полноценного проверенного вертикального среза.

## [Unreleased] — 2026-12-25

- SDK-16 / VL-25: GameBehaviour.OnSensorEnter/OnSensorExit и узлы «Вход в сенсор Box2D» / «Выход из сенсора Box2D». Реальные снимки сенсоров после fixed step/F6, без повторов и привязки к игроку. C# сохраняет поколения и изоляцию ошибок; граф выбирает активный сенсор и динамического посетителя, поддерживает undo/redo, оба UUID при копировании сцены, общий бюджет и отладчик. Legacy-триггеры остаются независимыми.

- PHYS/SDK-15: ABI 1.7 и C# Entity.TryGetSensorOverlaps читают уникальных посетителей сенсоров из снимка Box2D после fixed step/F6. Составные сенсоры, маски, удаление тел и лимиты обработаны; короткий или ошибочный запрос не изменяет буфер. В opt-in мире нативные сенсоры работают параллельно с существующими игровыми триггерами. Слишком узкие/крупные legacy-зоны и миры без solver не предоставляют снимок, но сохраняют прежнее поведение.

- RENDER-2D: сохраняемый слой отрисовки спрайта −1000…1000, независимый от физического слоя. Редактор, выбор, пипетка, контекстное меню, F5/Game.exe и native GPU соблюдают стабильный порядок; v1 сохраняет слой 0, v2 поддерживает новый параметр, undo/redo и prefab. Шаблон камеры демонстрирует слои дальнего фона и тумана.

- SDK-14: C# GameBehaviour поддерживает OnSolidContactBegin/OnSolidContactEnd на реальных снимках Box2D после fixed step; порядок выхода перед входом, поколения сущностей, изоляция ошибок, только при переопределении методов. Недоступный снимок не создаёт ложных выходов.

- DEMO-2D: в экспериментальном Box2D-редакторе появился шаблон «Лаборатория контактов» с динамическим роботом, площадкой, ограничителями, новым PNG панели, маяком и двумя счётчиками HUD. F5/Space показывает вход, выход и повторный контакт через редактируемый граф VL-24. Обычная сборка без Box2D не предлагает этот шаблон; Examples остаются неизменными.
- Исправлено растяжение спрайта: редактор и F5 сохраняют исходные пропорции до применения независимых масштабов X/Y; размеры согласованы с GPU-предпросмотром.

- VL-24: события «Начало контакта 2D» / «Конец контакта 2D» между выбранным динамическим телом и другим твёрдым телом. Работают без игрока, по снимкам реальных solver contacts Box2D после каждого fixed tick и F6; стабильная дедупликация пары, без повторов в покое. Инспектор двух UUID, undo/redo, переназначение при копировании сцены, общий бюджет графа и отладчик. Сенсоры не включаются; при недоступном snapshot граф изолирован без ложных выходов.

- PHYS/SDK-13: ABI 1.6 и C# Entity.TryGetSolidContacts возвращают снимок уникальных тел из реальных контактов Box2D после fixed step/F6. Сенсоры и подавленные one-way manifolds исключены; speculative pairs могут быть разделены. Размер ограничен, короткий буфер не перезаписывается, проверяются мир, поколение и поток. Это основа для событий столкновения, не события входа/выхода.

- DEMO-2D: шаблон «Камера и триггеры» теперь содержит дальний горный слой, плавно появляющийся туман, независимый параллакс и редактируемый граф с повторяемым таймером. Два оригинальных PNG создаются только в новом проекте; исходный пример не меняется. F5 показывает текстуры без диагностической подложки и рамки, как в Game.exe.

- VL-23: узел «Непрозрачность объекта (%)» с константой или Int32-переменной. Значение переменной ограничивается 0–100%; таймер и арифметика позволяют делать плавное появление/исчезновение без C#. Параллакс, коллайдеры, видимость и исходная сцена не меняются.

- RENDER-2D: в инспекторе объекта непрозрачность 0–100% и независимый параллакс X/Y 0–200%, undo/redo и сброс. Факторы действуют только на отображение, не на ECS или физику; F5 и native GPU используют одну формулу. В Game.exe спрайты без диагностической рамки и подложки.

- VL-22: узел «Импульс тела 2D» прикладывает однократный импульс к выбранному активному динамическому телу Box2D при успешном событии. Две оси в десятых Н·с, валидация цели, undo/redo графа, переназначение при копировании сцены.

- SDK-12: World.Query<T>() и Query<T1,T2>() возвращают ограниченный stack-bound снимок объектов с одним или двумя компонентами реальной ECS. Порядок сцены сохраняется, актуальность поколений и потока проверяется, Dispose инвалидирует перечислители.

- SDK-11: C# получает read-only снимок тела физики 2D непосредственно из native solver: тип движения, линейная и угловая скорость, масса и модуль скорости. Для триггеров и сцен без Box2D возвращается false; запись в состояние тела запрещена.

- ASSET-05: пипетка берёт отображаемый спрайт с переднего видимого объекта сцены, раскрывает ресурс в библиотеке и включает кисть; основной спрайт можно назначить группе объектов одним undo/redo без изменения трансформов или клипов. Заблокированная группа не редактируется.

- ASSET-04: пакетный импорт PNG/JPEG в библиотеку до 128 файлов; проверка формата и размеров до декодирования, атомарная публикация отдельных изображений, отказ от перезаписи, отчёт пропусков. Обычный импорт одного спрайта использует тот же валидатор и назначает ресурс только при неизменном выборе.

- EDIT-22: ластик выбранного спрайта по сетке, одно действие undo/redo за мазок. Защита объектов с особыми компонентами, изменёнными коллайдерами, скрытых/заблокированных, родителей/детей, игрока, камеры и UUID из графа. Файлы ресурсов и графов не меняются.

- EDIT-21: свободная кисть спрайтов по сетке, соединение пропущенных клеток между событиями указателя, предпросмотр мазка, исключение дублей, опциональный статический коллайдер и один undo/redo за мазок.

- COLL-01: генерация статической маски коллайдера по всем кадрам всех клипов (объединение или пересечение непрозрачных клеток), с редактированием и undo.

- VL-21: узел управления скоростью игрока 0–400% от авторской; чтение модификатора и факта движения в переменные графа, текст и индикаторы HUD. Ускорение, замедление и блокировка движения без изменения сцены.

- ANIM-08/VL-20: события графа начала и остановки реального движения; выбор отдельного клипа реального движения игрока и автоматический возврат к начальному при остановке. Пауза, граница сцены и пошаговый режим учитываются; настройка v5 с undo/redo и совместимостью v1–4.

- ANIM-07/VL-19: до 16 именованных клипов на объект с UUID, редактированием/дублированием и выбором начального клипа. Узел графа выбирает клип своего объекта; повторный выбор сохраняет фазу. Экспорт, шаблоны, аудит и копирование сцен учитывают все клипы.

- VL-18 / ANIM-06: узел управления анимацией (пауза, продолжение, перезапуск) для активного объекта с клипом. Команды успешного события применяются к текущему ECS-спрайту, не меняя сцену; проверка UUID и переназначение при копировании.

- ANIM-04/05: отдельный предпросмотр клипа с воспроизведением, паузой, шагом и сбросом без запуска игры; режимы туда-обратно и обратного направления для клипов, независимо от цикла и движения; фиксированные тики, без дублей крайних кадров, сохранение/undo, шаблоны и импорт листов.

- PI-01/02: Файл → Сводка и диагностика проекта; фоновый отменяемый отчёт по сценам с активными правками, объектам/компонентам, HUD и графам, ссылки на спрайты/WAV, порталы, ошибки отдельных файлов, шаблоны и графы без подтверждённой сцены-владельца. Без изменения файлов, выполнения кода или ИИ.

- VL-17: поиск узлов визуального графа по имени, содержанию, типу и UUID с переходом на карточку; копирование обычного узла с параметрами и новой идентичностью, без связей и событий, одним undo/redo.

- VL-16: узел «Прочитать число из игры» переносит здоровье, собранное или общее количество предметов в локальную Int32-переменную. Снимок на начало события, доступен арифметике, условиям, HUD и отладчику; команды этого события остаются отложенными.

- SDK-10: «Движение по управлению игрока» для декоративных объектов без коллизий, отдельная скорость 1–1000 ед./сек, диагональ нормализуется, пауза и потеря фокуса останавливают движение. Четвёртый кристалл и prefab в учебном примере.
- SDK-09: C# World.TryGetMovementInput возвращает копию четырёх held-действий текущего native World, учитывает переназначенные клавиши и фокус; не даёт глобального доступа к клавиатуре или записи ввода.

- ASSET-02: Файл → Проверка аудиоресурсов: WAV и ссылки узлов воспроизведения, остановки и громкости из сохранённых графов всех сцен. Недоступные, отсутствующие и некорректные клипы отображаются с диагностикой; неизвестные ссылки не являются разрешением на удаление. Без проигрывания и изменения файлов.

- ASSET-01: Файл → Проверка спрайтов: ссылки сцен, кадров, HUD и prefab, включая несохранённую сцену; отсутствующие/недоступные и без известных ссылок, поиск, только чтение. Никаких удалений.

- SDK-08: орбита декоративного объекта вокруг игрока через World.TryGetEntity, радиус и угловая скорость, компактные поля инспектора, третий кристалл и prefab в учебном примере.

- SDK-07: C# World.TryGetEntity разрешает UUID только в текущем мире и реальном поколении ECS; Sprite2D доступен как read-only снимок активного кадра, без путей вне проекта. Индексация UUID для скриптов.

- SDK-06: новый стартовый шаблон «2D · Живой декор (C#)» с вращающимся и парящим кристаллами, готовыми prefab, управляемым роботом и локальной инструкцией.

- SDK-05: F10 в предпросмотре открывает панель C# с состоянием экземпляров, UUID, фазой и стеком ошибок; изолированные скрипты не останавливают остальные. В Game.exe панель скрыта.

- SDK-04: встроенные C# поведения вращения и колебания декора, сворачиваемый инспектор, параметры, undo/redo, сохранение, prefab и запуск в F5/Game.exe.

- SDK-03: Entity.Set/TrySet меняют Transform2D непосредственно в native ECS для декоративных объектов; физические и управляемые объекты защищены, невалидные значения отклоняются.

- SDK-02: подключение доверенных C# GameBehaviour к реальному native World, чтение копии Transform2D через ABI, фазы кадра/фиксированного тика, пауза и закрытие. Внешние сборки пока не загружаются.

- SDK-01: предварительные отдельные C# GameSdk и ManagedRuntime, Entity identity и GameBehaviour lifecycle, изоляция callback-ошибок и ограниченные диагностики. Загрузки пользовательских сборок и native bridge пока нет.

- **SAVE-03:** необязательное автосохранение при новом достижении контрольной точки, отдельный слот только для загрузки, уведомление об ошибке без остановки игры. F5 не записывает файлы.

- Gameplay SAVE-02: три независимых слота с индикатором заполненности, предупреждением о замене, сохранением совместимости первого слота и управлением клавиатурой в меню паузы.

- На стартовом экране появился редактируемый пример «2D · Камера и триггеры» с двумя зонами и финишем. Редактор графа возвращает вид к началу, если после отмены на экране не осталось узлов. Добавлена кнопка «К началу». Для автоматической вставки зоны исключены одноразовые и завершающие действия.

- В F5 клавиша F9 показывает живую цель, центр, масштаб, видимый размер мира и границы. В редакторе доступны пять форматов кадра, включая вертикальный.

- Визуальная логика камеры. Три узла управляют слежением за объектом, масштабом и возвратом к исходному виду. Шаблон «Зона камеры» вставляет две цепочки событий одной операцией.

- Камера 2D: смещение, свободная зона, плавное слежение и ограничение по краям уровня в F5 и Game.exe. Три пресета, расчёт границ по объектам и рамка в редакторе. Восстановлены локализованные подписи панели камеры, меню аудио и HUD.

- Gameplay SAVE-01: явное локальное сохранение достигнутой контрольной точки и загрузка в Game.exe, включая сцену, позицию, предметы/аптечки и общие Int32-значения. Запись отделена от проекта и F5; повреждённый или несовместимый слот не уничтожает текущую игру.

- Audio AUD-05: циклическое воспроизведение WAV и визуальный узел изменения громкости без перезапуска, со старым поведением one-shot по умолчанию.

- Audio AUD-04: визуальные команды Play/Stop для WAV PCM16, сцена предварительно загружает ограниченный набор голосов, пауза сохраняет их состояние; экспорт включает только упомянутые клипы и опциональный backend с лицензией; экспериментальный пакет объединяет звук и Box2D.

- Audio AUD-03: Play/Pause/Stop выбранного локального WAV в экспериментальном редакторе, приложение загружает backend только из своего каталога, обрабатывает недоступность устройства и освобождает звук при смене ресурса/закрытии. Обычная сборка остаётся без backend.

- Audio AUD-02: opt-in native C ABI с miniaudio 0.11.26, ограниченные PCM16-буферы, Play/Pause/Stop/Loop/Volume, безопасный silent-режим. Отдельная проверка Windows/Linux; пока не интегрирован в обычный редактор.

- Audio AUD-01: каталог аудиоресурсов в меню «Файл», проверяемый импорт локальных WAV PCM16 без перезаписи, метаданные каналов, частоты и длительности; копирование с шаблоном. Воспроизведение пока не включено.

- GameUI UI-07 и VL-15: прямые числовые привязки текста/шкалы HUD к общим значениям сеанса по имени, даже в сцене без графа. Отладчик F5 показывает отдельный отсортированный список общих чисел без изменения состояния. Adventure показывает этап напрямую.

- Visual Logic VL-14: общие Int32-значения игрового сеанса, два узла записи/чтения по одинаковому имени. Переход на другую сцену сохраняет значения, контрольная точка копирует их, новый запуск начинает чистый сеанс. Состояние ограничено 64 ключами, ошибка события не публикует частичные изменения. Adventure переносит номер этапа между уровнями.

- GameUI UI-06: до 16 изображений из ресурсов проекта в HUD, с привязками, размерами, пропорциональным вписыванием или растягиванием, запасной подписью. Единый ограниченный кеш декодирования для спрайтов и HUD, проверка локальных путей и перенос HUD-only ресурсов при экспорте всех уровней. Изображения могут скрываться/показываться из графа.

- GameUI UI-05 и Visual Logic VL-13: узел «Видимость элемента HUD» показывает/скрывает текст, кнопку или шкалу по локальному UUID. Скрытая кнопка не принимает клики, показ восстанавливает существующий контрол; сцена на диске и ECS не меняются. Позволяет управлять меню и подсказками из графа.

- GameUI UI-04: до 16 авторских шкал HUD. Привязка к тем же числовым источникам, настраиваемые мин/макс, цвет заполнения и фона, подпись, размеры и привязка. Значение за пределами диапазона безопасно ограничивает заполнение; F5 и Game.exe обновляют существующую шкалу без пересоздания. Adventure включает шкалу здоровья.

- GameUI UI-03: текст HUD может отображать здоровье, число собранных/всех предметов или локальную Int32-переменную графа с буквальным префиксом. Значения обновляются без пересоздания элементов, не сбрасывая фокус кнопок; привязка проверяется по UUID и переносится при копировании и экспорте. В Adventure добавлены наглядные показатели.

- GameUI UI-02 и Visual Logic VL-12: до 16 экранных кнопок с цветом фона и привязками. Через графовое событие «Кнопка интерфейса нажата» можно связать кнопку с переходом, счётчиком, изменением здоровья и другими поддерживаемыми узлами. В обычном F5/Game.exe активация обрабатывается в общем ограниченном потоке ввода на фиксированном тике; текстовые элементы остаются пассивными. UUID кнопок локальны для сцены, ссылки сохраняются при копировании.

- GameUI UI-01: независимый модуль расчёта HUD и окно «Интерфейс игры» для 32 текстовых элементов. Привязка к углам/центру, отступы, размеры, шрифт и цвет, предпросмотр, undo/redo сцены, сохранение и экспорт. В F5/Game.exe используется временный адаптер обычного 2D; GPU UI и изображения впереди.

- Visual Logic VL-11: сообщение с текущим значением Int32 (например счётчик) и очистка HUD отдельным узлом. Текст Unicode до 280 символов перед значением, без произвольного форматирования и исполнения строк.

- Visual Logic VL-10: узел видимости объекта. Скрывает и показывает отрисовку в F5/Game.exe и native renderer, не изменяя ECS, коллайдеры, триггеры и цель камеры. Ссылки проверяются и переназначаются при копировании сцены.

- Visual Logic VL-09: вычитание, умножение, целочисленное деление и остаток; сравнения >, <, ≤, = и ≠ в дополнение к ≥. Операндом может быть константа или другая Int32-переменная. Нулевой делитель и переполнение не допускают частичной записи переменных.

- Пакетное размещение спрайтов по сетке: два угла, предварительный контур и число клеток, до 256 объектов за один шаг undo/redo. Размер вписывается в клетку, повтор той же картинки в той же позиции пропускается. Опционально создаётся статический коллайдер по размеру изображения. Создаются обычные редактируемые объекты, не специальный TileMap.

- Visual Logic VL-08: графические события нажатия и отпускания физических клавиш, независимые от раскладки и игрока. Обработка по фиксированным тикам, фильтрация повторов, сброс при потере фокуса и ограничение очереди.
- Visual Logic VL-07: узел «Перейти в сцену» с выбором UUID другой сцены. Проверка при сохранении, F5 и экспорте; использует существующий runtime переходов. Проверено переключение уровня из графа и возвращение обычным порталом.
- Visual Logic VL-06: одноразовые и периодические таймеры в графе (1–36000 фиксированных тиков), F5/Game.exe и F6 используют один игровой ход времени. Общий бюджет сохраняется между шагами догоняющего обновления.
- Visual Logic VL-05: панель отладки графа в F5. Показывает последнее событие, узлы в порядке выполнения, UUID, локальные значения и ошибку графа. Снимки только для чтения; отсутствует в Game.exe.
- Visual Logic VL-04: событие выхода из триггера и узлы изменения здоровья, победы и поражения. Команды публикуются только после успешного события, первый терминальный исход блокирует стандартное действие триггера. Начальный граф исполняется после инициализации игрового состояния, поэтому может менять здоровье.
- Visual Logic VL-03: окно «Граф логики» с узлами, цветными связями, перетаскиванием, инспектором параметров, локальными Int32-переменными, undo/redo и проверкой. Создание графа стартует с рабочего шаблона Start → Message → End. Сохранение после успешной компиляции; отмена оставляет исходник неизменным.
- Visual Logic VL-02: графы сцен загружаются из Scripts/Logic по UUID, проверяются перед F5 и экспортом. События старта и входа в триггер исполняются в отдельном состоянии мира с общим бюджетом; HUD отображает текст графа. Смена уровня и повтор создают новый экземпляр. Ошибка останавливает только граф. Экспорт и шаблоны переносят точный исходник, копирование сцены переназначает UUID триггеров. Adventure показывает подсказки из настоящих графов.
- Visual Logic VL-01: отдельная managed-библиотека формата forgeGraph v1, строгая компиляция в IR и изолированные экземпляры. Старт/вход в триггер, Int32, изменение, сравнение/ветвление, текст и завершение; неизвестные узлы сохраняются как данные, но не исполняются. Реальные проверки типов, портов, циклов, ссылок, лимита шагов и атомарного изменения переменных. Подключение к игровому миру и визуальный редактор — следующий этап.
- Стартовый экран: новый пустой проект или шаблон «Робот и маяки» / «Экспедиция». Создаётся независимая редактируемая копия с новым UUID проекта; ссылки на сцены и объекты сохраняются. Исходные Examples не изменяются и существующие проекты не перезаписываются.
- Окно игровых событий: список всех триггеров с действиями, величиной урона/лечения, именами целевых сцен и предупреждениями об отключении, неверной цели и фильтрах слоёв. Выбор фокусирует объект; пресеты создают готовые триггеры с undo. В инспекторе показываются только параметры выбранного действия.
- В предпросмотре и самостоятельной игре появились полосы здоровья и прогресса сбора. Они автоматически обновляются при входе на уровень, получении урона, сборе предметов и перезапуске; в сценах без этих механик HUD не занимает место.
- Копирование выбранной сцены по новому имени: новые UUID сцены и объектов, восстановление родительских связей, игрока и камеры, сохранение назначения порталов, слоёв, параметров и общих ресурсов без перезаписи исходных файлов.
- В обычный Windows-пакет включён готовый двухуровневый пример Adventure («Экспедиция»): порталы, здоровье, урон, аптечка, контрольная точка, сбор кристаллов, опасная зона и финиш. Проверка полного прохождения и возрождения выполняет реальные фиксированные шаги игрового мира.

- Триггер «Переход в другую сцену» (схема 14): выбор целевой сцены по названию, стабильная ссылка UUID. В F5 и Game.exe новый уровень загружается с собственными игроком, камерой, клавишами, физикой и чистым игровым состоянием. Исходная активная сцена редактора остаётся открытой; F6 сохраняет паузу после перехода. Если игрок появился внутри обратного портала, активация возможна только после выхода и повторного входа. Недействительные цели блокируют запуск/экспорт с диагностикой.

- Экспорт Windows теперь включает все сцены проекта (до 256), их уникальные UUID и общие используемые спрайты/кадры без дублирования. Активный черновик остаётся стартовой сценой экспортированной игры; исходные Main и остальные сцены не меняются. Проверяется потребность во физике во всех сценах, дублирующиеся идентификаторы отклоняются. Переходы между сценами — следующий этап.

- Контрольная точка (триггер, схема 13): сохраняет позицию входа и собранные предметы/аптечки в памяти до окончания сеанса. При поражении кнопка «С контрольной точки» восстанавливает позицию, здоровье и сохранённый прогресс в заново созданном мире; остальные тела сбрасываются. F5 и Game.exe используют одну реализацию. Новый запуск начинает игру сначала.

- Игровые триггеры: урон при входе и одноразовая аптечка, настройка 1–100 очков в инспекторе. Схема 12 хранит действие и величину. В F5 и Game.exe отображается здоровье (100 в начале); при нуле — поражение, перезапуск восстанавливает здоровье и аптечки. Прежняя схема 11 и смертельная зона сохранены.

- Файл → Экспорт игры для Windows: текущая сцена, используемые изображения и кадры, запуск через Game.exe. При повторном экспорте создаётся новая папка.
- Игровой режим --play с загрузкой Main.forgeScene, паузой Esc, полноэкранным режимом F11 и перезапуском. Отдельная сборка Collect для Windows с Game.exe.

- Игровые триггеры (схема 11): предметы, финиш, поражение, счётчик и перезапуск. В экспериментальный пакет добавлен пример Collect.
- Box2D: односторонние опоры (схема 10), спуск по команде вниз + пробел, буфер прыжка и короткий допуск после схода с неподвижной опоры. Проверка прохождения, приземления и спуска в F6.

- Box2D: движущиеся платформы с плавным разворотом, прыжок с подвижной опоры и маршрут в F8. Схема 9 для кинематического коллайдера. Обновлён пример Windows.

- F5: на объектах без спрайта отображаются имена из сцены вместо первых восьми символов UUID. Подпись вписывается в маркер и поворачивается вместе с ним.

- F8 в 2D-предпросмотре: составные коллайдеры, триггеры, масса и скорость игрока. Режим платформера и скорость прыжка 0,1–30 м/с в инспекторе. Схема 8, прежние сцены сохраняют управление и скорость 6 м/с.

- F5: шрифт с кириллицей в Windows, перенос заголовка и подсказок, локализация отсутствующего спрайта. Box2D: пресеты материалов, фиксация вращения (схема 7), прыжок с неподвижной опоры по пробелу.

- Box2D: управление динамическим игроком клавишами и стрелками, события статических триггеров. Схема 6 хранит плотность, трение, упругость и множитель гравитации. Сохранено чтение схемы 5.
- Экспериментальная сборка Box2D для Windows: динамические тела в инспекторе, гравитация и столкновения в F5/F6. Схема 5 обозначает динамический коллайдер. Схемы 1–4 сохраняют прежнюю семантику.
- Маски коллайдеров: заливка по четырём соседям, прямоугольник и эллипс с предпросмотром. ПКМ вырезает область, Ctrl+Z отменяет жест целиком.
- ABI 1.5: opt-in 2D-физика отдельного ECS World. Добавление/удаление составных тел, импульс, скорость и чтение массы/скорости; физические позы публикуются перед PhysicsSync на каждом fixed tick и F6. Сохранены старые ABI и обычная сборка без Box2D. Подключение к редактору и сохранение физических параметров сцены ещё впереди.

- Экспериментальный native Box2D 3.2.0: независимые 2D-миры, статические/кинематические/динамические тела, масса по плотности, гравитация, импульсы, составные формы и фильтрация. Исходники закреплены SHA-256, сборка opt-in, отдельный контракт Windows/Linux. F5 пока использует прежний кинематический preview.

- Триггеры 2D: режим без блокировки движения, оранжевая обводка, события входа и выхода с UUID объекта в пределах F5. Учитываются слои и фактически пройденные отрезки движения, в том числе быстрый проход через тонкую зону; события выводятся в журнал редактора. Старые коллайдеры остаются твёрдыми.

- В окне маски доступна обработка силуэта. Очистка мелких областей, заполнение замкнутых отверстий, сохранение крупнейшей части, расширение и сужение, отражения и инверсия поддерживают отмену.

- Маски коллайдеров 16, 32, 64 и 128 клеток по стороне, круглая кисть, Ctrl+Z и Ctrl+Y. В предпросмотре дерево ограничивающих прямоугольников отбирает препятствия перед точной проверкой. Форматы v1 и v2 читаются без конвертации, нестандартное разрешение сохраняется в v3.

- Коллайдеры 2D: смещение локального центра X/Y с учётом масштаба и поворота, восемь слоёв и двусторонняя маска столкновений. Настройки применяются одним действием, сохраняются в сценах и шаблонах. Старый формат v1 сохраняет прежнее поведение; расширенные настройки используют v2.

- В F5 добавлены кинематические столкновения управляемого объекта со статическими препятствиями. В инспекторе доступны прямоугольник, маска по альфа-каналу и ручная кисть 32 × 32. В примере робот сталкивается с кристаллами и маяком.

- В Ubuntu Actions повторно используется компилятор shaderc для Linux, сборка запускается максимум на четырёх ядрах. Шейдеры пересобираются, проверка запуска через Xvfb сохранена.

- В Windows Actions включена параллельная компиляция MSVC и повторное использование shaderc. Шейдеры сцены компилируются при каждой сборке. Сводка показывает режим кэша и время нативной сборки.

- Группы перемещаются по слоям с сохранением порядка. Правая кнопка открывает меню сцены. Скрытие и закрепление действуют до смены сцены и не влияют на F5. Закрепление защищает положение, слой и удаление, но позволяет менять свойства.

- Внутренний буфер объектов проекта. Ctrl+C и Ctrl+X копируют и вырезают группы, Ctrl+V вставляет в центр вида, Ctrl+Shift+V сохраняет координаты, Shift+F показывает выделение.

- Рамка выделяет центры объектов, Ctrl добавляет к выбору. Стрелки сдвигают выделение на единицу, Shift — на шаг сетки. В меню сетки можно изменить шаг, видимость, постоянную привязку и привязать выделение по первому слою.

- Ctrl+A выделяет объекты из отфильтрованного списка. Ctrl+D копирует группу с сохранением связей. В меню правки добавлено выравнивание и равномерное распределение центров.

- Значок Project Forge для Windows, изменение размеров панелей мышью, сохранение раскладки и сброс в настройках.

- SCENE-08: групповое выделение объектов Ctrl-щелчком в viewport и иерархии, общий перенос с учётом камеры и сетки, ограничения общей дельты без нарушения взаимных расстояний, групповое удаление с восстановлением связей через undo/redo. Инспектор компонентов и gizmos одного объекта не применяются к группе.

- ASSET-03. Полупрозрачный спрайт под курсором, Ctrl + щелчок для серии копий, Shift для сетки. Каждая вставка отменяется отдельно.
- ASSET-02: поиск PNG/JPEG по имени, предпросмотр одного выбранного файла с исходными размерами, повторная загрузка исправленных или изменённых файлов. Режим размещения нового спрайта щелчком по сцене учитывает камеру и Shift-сетку; отмена действия и режима не удаляет файлы.

- ANIM-03: перестановка кадров без повторного импорта; режим анимации только при движении управляемого объекта, кадр 0 в покое. Сохранение сцен/шаблонов через компонент v2 с совместимым чтением v1, отмена/повтор и сохранение режима при нарезке листа. Учитывается фактическое изменение позиции, а не только нажатая клавиша.

- ANIM-02: нарезка равномерной сетки PNG/JPEG до 4096×4096 в отдельные PNG по строкам, добавление всех кадров в анимацию одним undoable действием. Ограничение 256 кадров суммарно, сохранение исходника и старых ресурсов, rollback частичной публикации. Это редакторский импорт, не runtime UV atlas.

- DEMO-01: готовый редактируемый пример 2D с роботом, двумя кадрами анимации, маяком, кристаллами и шаблоном; в обычной Windows-сборке в Examples/2D-Demo. Проверяется открытие временной копии, движение, цикл кадров и переключение камеры. GPU-диагностика отдельно.

- CAMERA-01: сохранённая в сцене цель 2D-камеры и начальный масштаб, undo/redo, сброс при удалении цели. F5 центрируется на актуальном native ECS transform в обоих режимах preview; переключатель свободной камеры, автоматическое освобождение при ручном панорамировании/Fit All. Диагностическая сцена GPU не наследует игровые настройки.

- ANIM-01: отдельный компонент 2D-анимации кадров в сцене и шаблонах. До 256 PNG/JPEG кадров из библиотеки проекта, FPS 1–60, цикл или остановка; правка с undo/redo. F5 воспроизводит кадры через Sprite2D ABI по фактически исполненным fixed steps, на паузе не продвигается, F6 выполняет один шаг. Обе визуализации используют один ECS snapshot. Полноценный native Animation module и атласы пока не реализованы.
- Чтение спрайтов в редакторе и preview отклоняет redirected path segments; лимит декодируемого изображения применяется в обеих визуализациях.

- SCENE-07: первая реализация шаблонов объектов в редакторе. Отдельный 2D-объект сохраняется в проектном каталоге Prefabs и может вставляться в любую сцену как независимая копия с новым UUID и сохранением transform/sprite/enabled. Вставка поддерживает undo/redo, набор исходных шаблонов не меняется. Связанные экземпляры, вложенные сущности и overrides не реализованы.

- В боковой панели увеличено место для имени сцены, полное имя доступно при наведении. Счётчик объектов перенесён к заголовку иерархии.

- Added ABI 1.2 opaque ForgeTextureHandle resources and calls to upload tightly packed RGBA8 pixel buffers and release textures. Uploads are bounded to 256 MiB, validated for dimensions/byte count, restricted to the renderer owner thread and outside active frames; renderer teardown releases outstanding textures. Native renderer smoke now uploads and destroys a 2×2 RGBA8 texture, checks invalid bounds/byte counts, rejects uploads during active frames, rejects stale handles, and verifies that texture identifiers are not reused after device recreation. Sprite shaders, batching and pixel output are still pending.

### Renderer foundation
- Added ABI 1.1 renderer surface create/destroy/resize/backend query and explicit frame lifecycle exports. The renderer can be released independently while keeping its Engine session alive. `Forge_RenderFrame` currently submits a native debug overlay with backend and ECS entity count; sprite rendering remains pending.
- Renderer calls are serialized by the Engine session and constrained to the graphics API owner thread; renderer destruction and Engine shutdown refuse cross-thread device release. Renderer API exceptions are contained at the C ABI boundary.
- Updated C/C++ ABI layout and version tests for `ForgeRenderSurface` and ABI minor 1.
- Added a backend-neutral native `Renderer` interface and a private bgfx implementation with bounded native surface validation, device/swap-chain initialization, resize, frame begin/end and thread-affinity checks.
- Windows renderer initialization explicitly selects Direct3D 11 per the renderer compatibility policy; Linux prototype currently requires an X11 display/window pair.
- Added an opt-in Windows 2022 / Ubuntu 24.04 workflow that builds and runs `forge_renderer_smoke` against native HWND/X11 surfaces. Run #51241793577 passed on both platforms at commit `40446fa75d824ee76bcf32c8447fbefe4f6f11cf`.
- The bgfx-enabled shared ABI target now builds successfully on Windows 2022 and Ubuntu 24.04. Runtime Preview includes an optional Windows `NativeControlHost` child-HWND GPU-diagnostics view, while the Avalonia 2D preview remains the default/fallback. The GPU mode can be enabled with `scripts/run-editor.ps1 -EnableNativeRenderer` and automatically falls back when the optional backend is absent. Added a native-window runtime smoke executable that creates the device/swap chain, submits a diagnostic frame, resizes and tears down. It passes on Windows 2022 (D3D11) and Ubuntu 24.04 (OpenGL 4.3 under Xvfb/Mesa software rendering). Pixel readback, physical-GPU performance and the sprite/texture pipeline remain unverified.

## [Unreleased] — 2026-12-21

### M2 — first Native Core and Platform slice
- Added OS-independent Platform.Contracts monotonic clock interface and Platform.Host system monotonic clock implementation.
- Added Native Core typed Error/Result primitives, canonical UUID parse/format, bounded thread-safe structured logger, lifecycle manager with reverse-order rollback, and typed Event Bus with RAII subscriptions, synchronous dispatch and bounded FIFO deferred delivery.
- Added dependency-free Core and Platform unit tests registered through CTest.
- Windows CI run #242 passed all three CTest targets (native build smoke, Core unit suite and Platform clock unit test), including logger text-bound, lifecycle cleanup-failure and Event Bus regression tests (typed subscriptions, exception isolation, reentrancy and queue bounds), along with existing schema/semantic validation, managed build smoke and build-manifest/artifact hash verification.
- Event Bus regression coverage includes critical/noncritical callback failures, exception isolation, reentrancy rejection, queue overflow and FIFO draining.
- CI artifact: `project-forge-m1-build-242.zip`; SHA-256 `d14538c66160f116e226a2cc5ed8df8604d75be5977481c33fa9e1fb02c7aafe`.
- This is the first tested engine-core slice only. Job System, allocators, transactions, filesystem, ECS, renderer, Engine Host, Editor and gameplay remain unimplemented.

### M1 — build infrastructure and CI
- Added reproducible Windows x64 bootstrap build using CMake, MSVC 2022 and .NET 10, with PowerShell prerequisite diagnostics and safe generated-output cleanup.
- Added maintained offline Draft 2020-12 schema, semantic, module-registry and third-party dependency validation; Python CI packages are exact-version and SHA-256 locked.
- Expanded validation to 12 schemas, 102 offline references and 163 fixtures (97 schema-pass, 54 schema-fail, 12 semantic-negative); all ten semantic rules are enforced and ten validator unit tests pass.
- Replaced recursive dependency-cycle detection with deterministic iterative traversal; added tests for deep graphs, duplicate JSON keys, non-standard constants, unsafe paths and dependency cycles.
- Added a build-manifest schema plus PowerShell/Python checks for source commit, expected artifact paths, file sizes and SHA-256 before artifact upload.
- Hardened cleanup against repository escapes, symlinks and junctions.
- Windows CI run #165 passed: native configure/build/CTest (1/1), managed build (0 warnings/0 errors), managed smoke test, manifest verification and artifact upload. This is build-infrastructure evidence only; no engine runtime feature is claimed.
- CI artifact ZIP: `project-forge-m1-build-165.zip`; SHA-256 `3574f38d74c1c74fb61797521264bae6a441f3dff0ed81512bcec310bfd1e7f9`.
- Local Windows 11 owner-machine build, real engine dependency admission, migration execution, installer packaging and code signing remain open.

### Documentation and architecture
- Cross-checked module registry/matrix (22/22), Native ABI function inventory (24/24) and IPC command namespace/policy/schema mapping (31/31); this is static consistency evidence, not implementation testing (AUD-048).

- Rechecked all 9 schemas and 88 fixtures: 9 unique schema IDs, 66 resolvable refs, 88 unique fixture IDs and all schema/schema_ref paths resolve; authoritative Draft 2020-12 execution remains pending (AUD-047).

- Aligned Native ABI overview signatures with the proposed ABI 1.0 Function Catalog (AUD-046); implementation and ABI layout tests remain pending.

- Reconciled IPC Protocol schema inventory with the published 19 common payload definitions and 31 command argument definitions; clarified that command-specific result schemas remain pending (AUD-045).

- Aligned Managed Game SDK and Managed Runtime lifecycle semantics; recorded audit finding AUD-044 as resolved at documentation level, with contract tests still pending.

- Recorded owner approval for Entity/Behaviour as the primary C# Game SDK experience, with advanced ECS APIs as a professional layer over the same ECS implementation.
- Updated Managed Game SDK specification to Draft 0.2 with advanced system contracts, clarified query scope/lifetime, deferred structural mutation and Behaviour lifecycle ordering.
- Updated Project Status, documentation index and Owner Decisions Register to reflect OD-008 approval; public API signatures remain draft pending technical review and contract tests.

- Added 31 command-specific IPC argument schema definitions and a complete command-to-`$defs` mapping; 36 command argument fixtures expand the suite to 88 cases (63 positive, 20 structural-negative, 5 semantic-negative).
- IPC envelope now validates canonical lowercase dot-separated `message_type`; a negative fixture covers uppercase/invalid identifiers. The suite now contains 88 cases (63 positive, 20 structural-negative, 5 semantic-negative).
- Added an IPC command registration matrix for 31 commands: owner, policy tier/capability, idempotency class, timeout and confirmation defaults; command-specific argument/result schemas remain pending.
- The complete 22-module registry instance passed the lightweight schema-subset check with zero mismatches; authoritative Draft 2020-12 validation remains pending.
- Added `ipc-message-payloads.schema.json` with 19 common payload definitions; fixture suite expanded to 51 cases (32 positive, 14 structural-negative, 5 semantic-negative). At that stage, lightweight subset/semantic checks matched all 51 fixture expectations (46 structural, 5 semantic) with zero mismatches; authoritative Draft 2020-12 validation remains pending.
- Extended schema fixture set to 20 unique cases with a positive `unsupported_message` IPC error case (8 positive, 7 structural-negative, 5 semantic-negative); execution remains pending.
- Added a proposed IPC Message Catalog with canonical session, request/response, operation and transfer messages; sender identity is bound to an authenticated process-role/instance principal.
- Added a proposed Native ABI Function Catalog with C signatures, numeric result codes, struct layouts, operation semantics and buffer/thread lifetime rules; ABI freeze remains pending.
- Headless Engine Host sessions for build/test now require a runtime-manifest-verified executable grant issued by the Editor-side Build Supervisor.
- Native Core and Native ABI thread contracts aligned: affinity and concurrency-safety guarantees are now separate dimensions.
- Project Intelligence explicitly depends on Core for Commands/Transactions; its module passport now defines ownership, analyzer isolation and stable error/recovery categories.
- Добавлен `forge.engine.host` как отдельный process-host module с lifecycle, module composition, IPC sessions, runtime modes and crash recovery; Editor/Build/Asset Worker dependencies made explicit.
- Добавлена отдельная Editor Module Specification; UX Specification теперь описывает UX-политику, а Editor passport — process lifecycle, ownership, command/transaction model, Build Supervisor, security and acceptance.
- Добавлены стабильные error/recovery contracts для Animation, Plugin Host и Build Worker.
- Исправлено лишнее экранирование regex в Module Registry JSON Schema; canonical module ID/SemVer smoke checks passed.
- Добавлено обязательное поле `process_role` для различения Engine Host, Editor, Build Worker, Asset Worker, AI Worker и Plugin Host; schema и dependency-mode rules синхронизированы.
- Уточнено, что Build Worker ↔ Asset Worker — IPC между разными процессами, хотя оба имеют общий execution boundary `worker_process`.
- Расширен TDD 1.2 и добавлены спецификации Native ABI и IPC.
- Добавлены отдельные спецификации Platform, Resource Management, Animation, Serialization and Migration.
- Добавлена спецификация модульной системы, реестр модулей и матрица контрактов.
- Опубликован machine-readable registry для 22 модулей и JSON Schema его структуры.
- Зафиксированы in-process и IPC dependency modes, module lifecycle, ownership, failure isolation and versioning.
- Разделены Platform.Contracts и Platform.Host; Asset Pipeline использует Resource Manager по IPC; AI и Build cross-process edges помечены явно.
- Устранены потенциальные циклы Core/Platform и Asset Pipeline/Resource Management на уровне архитектурных контрактов.
- Добавлены контракты lifecycle, performance, errors, ownership and tests для модулей.
- Добавлены правила комментариев для каждой функции/метода, Definition of Done и ведения Work Log.
- Добавлен Project Status tracker и расширен Documentation Audit Report.
- Добавлены JSON Schema для project, scene, prefab, visual graph, IPC envelope и IPC errors.
- Добавлен Dependency Inventory и Owner Decisions Register.
- Исправлена навигация документации: удалена дублирующая ссылка на module registry, уточнено расположение module-registry JSON Schema.
- Удалены повторно вставленные contract sections в Serialization, Animation, Input и Visual Logic specifications.
- В TDD добавлен обязательный gate согласования документации и отдельного разрешения на начало реализации.
- Build Worker получил явный Platform.Host dependency и ограниченный IProcessService contract для безопасного запуска toolchain binaries.
- Native ABI ForgeBuffer дополнен release token и определён pointer lifetime; diagnostic functions and canonical names синхронизированы с Native Core и TDD.
- Native ABI уточнён по ForgeUuid, component payload length, безопасному SaveScene path и различию frame update vs single fixed step.
- Process topology расширена отдельным Asset Worker; host-side AI Tool Broker и IPC/security boundaries согласованы для Asset Worker, AI Worker и runtime plugins.
- Visual Logic Graph schema уточнена для функций, событий и exposed parameters; JSON Schema validation policy теперь требует offline refs, format assertion and semantic fixtures.
- Добавлен machine-readable fixture set из 19 schema/semantic validation cases; выполнение validator остаётся открытым.
- Module Registry schema tightened for canonical module IDs and SemVer; specification paths are constrained by semantic safe-path validation.
- Added AI Tool Catalog and separate Execute tier for build/test; Build Worker process launches now require host-issued toolchain or hash-bound job-artifact grants.
- ProcessGrantId issuer explicitly assigned to Editor-side Build Supervisor; grants are sent over authenticated IPC and cannot be minted/broadened by workers or AI.
- Build Worker → Asset Worker IPC dependency added; asset cook now runs after Engine Host's headless Resource Manager is available.
- Added a logical Module API Contract Matrix covering all 22 modules, their public surfaces, primary operations and state ownership; exact signatures remain unfrozen.
- Added Managed Game SDK Draft 0.1 with Entity/Behaviour facade proposal; OD-008 records the owner choice between beginner-friendly facade and direct ECS-first API.
- Added a dedicated Scene Module Specification and separated runtime scene behavior/ownership from serialized scene/project data formats.
- Clarified persistent EntityId vs runtime handle, typed query lifetime, component operation semantics and animation service/controller separation.
- Static schema integrity check: all 7 schema files parse as JSON, declare Draft 2020-12, have unique `$id`, and all local `$ref` targets resolve; all 19 fixtures parse and reference known schemas. Full schema engine validation remains pending.

### Validation performed
- Повторная одноразовая semantic validation реестра: 21 unique module IDs, 20 unique specification paths, no missing dependencies, invalid process-role/mode edges or dependency cycles.
- Rechecked all 7 Draft 2020-12 schema files as JSON, unique `$id`, and all 11 local/relative `$ref` targets; fixture manifest has 19 unique cases (7 positive, 7 structural-negative, 5 semantic-negative). Full JSON Schema engine validation and fixture execution remain Not Run.
- Все JSON файлы репозитория разобраны как корректный JSON.
- Module registry: 21 уникальный module ID.
- Все внутренние module dependencies разрешаются.
- Dependency graph не содержит циклов.
- In-process/IPC modes заданы; некорректных cross-process in-process edges не обнаружено.
- Все уникальные specification paths, перечисленные в registry, существуют.
- Проверены соответствия module registry и contract matrix для Editor, Project Intelligence, AI, Plugin Host, Asset Pipeline и Build; внешние API и IPC dependencies отражены в external_contracts или dependency edges.
- В четырёх исправленных module specifications повторная проверка подтвердила отсутствие дублирующихся заголовков contract addenda.
- Cross-document check подтвердил, что Build Worker dependency и process-launch policy отражены в TDD, Architecture, Module Registry/Matrix, Platform, Build и Security; это документационная проверка, не OS-level security test.
- Process topology review сверил TDD, Architecture, IPC, Security, Asset Pipeline and Plugin SDK: Asset Worker and AI Worker boundaries documented; runtime IPC routes for Plugin Host included. Runtime isolation remains untested.
- Schema contract review проверил структуру и локальные `$ref` визуального графа; создано 19 validation fixtures. Специализированная Draft 2020-12 validation ещё не запускалась. Registry ID/semver patterns were tightened; semantic safe-path checks remain to be implemented.
- Native ABI contract review подтвердил наличие ForgeBuffer.buffer_token, описанный pointer lifetime и совпадение diagnostic-after-shutdown policy между Native ABI и Native Core; это review документации, не ABI layout/runtime test.
- Проверены типы UUID, explicit payload length, path policy и world stepping semantics; enforcement и layout остаются задачами ABI prototype.
- Проверки выше — одноразовые статические проверки; полноценная JSON Schema Draft 2020-12 validation, CI, сборка и runtime tests ещё не запускались.

### Not changed
- Код движка не создавался.
- Третьесторонние библиотеки не скачивались и не интегрировались.
- Продуктовая лицензия и коммерческая модель остаются открытыми решениями владельца.


### DOC-05 — specification coverage and IPC result schemas
- Confirmed all 21 unique module specification paths in the current registry exist in the repository tree (22 modules; Platform Contracts and Platform Host share one specification).
- Added 31 command-specific IPC final-result schema definitions and exhaustive command mapping; documented async operation command retention for terminal validation.
- Recorded audit AUD-049. Result schemas remain Draft pending authoritative validator execution and fixtures; no runtime behavior is claimed.


### DOC-06 — IPC result fixtures
- Added 62 result-schema fixtures covering all 31 IPC commands (positive minimal case plus missing-required-field negative case).
- Fixture manifest now contains 150 unique cases: 94 schema-pass, 51 schema-fail, 5 semantic-fail.
- A lightweight structural smoke-check of the 62 new result fixtures matched expected outcomes. Authoritative Draft 2020-12 validation of all 150 cases remains pending.


### DOC-07 — platform sandbox requirements
- Added a platform-specific sandbox requirements matrix for third-party plugin workers and untrusted build/test workers.
- Windows 11 is the first target; Linux/macOS controls are future release gates. Effective security profile and fail-closed behavior are specified.
- Updated Security and Plugin SDK specifications. No OS sandbox implementation or runtime verification is claimed; audit AUD-051 recorded.


### DOC-08 — consolidated schema inventory correction
- Re-read all 10 JSON Schema files: 10 unique IDs and 100 resolvable local/relative references.
- Reconciled the fixture manifest to 150 unique IDs (94 pass, 51 fail, 5 semantic-fail). Corrected stale project-status text that had accidentally mixed historical 88-case counts with the new 150-case manifest.
- Clarified that only the 62 newly added IPC result fixtures received a lightweight structural smoke-check in this iteration; full authoritative Draft 2020-12 validation remains pending. Audit AUD-052 recorded.


### DOC-09 — accepted IPC operation metadata
- Restricted the accepted-response result object to a dedicated strict schema; added positive/negative fixtures.
- Common IPC payload schema now contains 20 definitions. Fixture manifest now contains 152 unique cases (95 pass, 52 fail, 5 semantic-fail); the 64 newly added IPC result/response fixtures have lightweight structural smoke-check coverage.
- Authoritative Draft 2020-12 validation of the complete fixture set remains pending; audit AUD-053 recorded.


### DOC-10 — ECS scheduler contract alignment
- Defined first-release system phase order, callback-scoped context/query lifetimes and structural command-buffer barrier rules.
- Removed the unsupported partitioned-concurrency exception from the baseline; one system instance is never concurrently invoked in the first release.
- Synchronized Managed Game SDK and ECS specification; audit AUD-054 recorded. Runtime behavior remains unimplemented and untested.


### DOC-11 — ECS/Physics fixed-step order
- Clarified the shared fixed-tick order: ECS FixedUpdate → Physics pre-sync → backend step → post-step state/contact publication → ECS PhysicsSync.
- Added a cross-module acceptance assertion; runtime adapter conformance remains pending. Audit AUD-055 recorded.


### DOC-13 — module error/security contract coverage
- Reviewed all 21 unique registry specification documents for contract-section coverage.
- Added missing explicit error/recovery sections for ECS, Renderer and Audio; added security-boundary sections for Visual Logic, Project Intelligence, Build Worker, Serialization and AI Agent Protocol.
- Audit AUD-056 recorded. No implementation or runtime enforcement is claimed.


### DOC-14 — Managed Game SDK lifetime contracts
- Added Draft stack-only type shapes for query snapshots/enumerators, system phases, callback context and structural command buffer.
- Clarified query results and lifetime/await restrictions; audit AUD-057 recorded. No SDK code or compiler validation is claimed.


### DOC-15 — structural command visibility
- Clarified end-of-phase atomic command-buffer commits, same-phase visibility, reserved entity handle activation and failure invalidation.
- Specified SystemContext frame/fixed-step metadata; audit AUD-058 recorded. Runtime behavior remains untested.


### DOC-16 — TDD SDK contract synchronization
- Synchronized TDD ECS baseline with Managed Game SDK/ECS query lifetime and structural command-buffer contracts.
- Added TDD history entries for stack-only query/context types and end-of-phase command semantics.


### DOC-17 — OD-008 status reconciliation
- Synchronized owner decision register with the latest Managed Game SDK/ECS contracts; the product direction remains approved, while exact signatures and validation remain Draft.
- Audit AUD-059 recorded; no new owner decision was made.


### DOC-18 — final schema and IPC mapping recheck
- Confirmed 10 schemas, 10 unique IDs, 101 resolvable references, 152 unique fixture IDs and no missing fixture/schema references.
- Confirmed all 22 module IDs and all 21 unique specification paths are present.
- Confirmed 31 IPC commands each have an argument and final-result schema mapping (62 mappings total); audit AUD-060/AUD-061 recorded. Authoritative validator and runtime checks remain pending.


### DOC-19 — module API matrix synchronization
- Updated ECS/Scripting API matrix rows for ordered system phases, callback context, query snapshots and structural command buffers.
- Audit AUD-062 recorded; exact public signatures remain subject to compiler/API analyzer and contract tests.


### DOC-20 — approval gate sequencing
- Clarified documentation approval prerequisites separately from post-approval compiler/API analyzer, contract tests, API freeze, dependency lock and clean-build gates.
- No implementation was started or authorized; explicit owner approval remains required. Audit AUD-063 recorded.


### DOC-21 — authoritative JSON Schema validation
- Validated all 10 Draft 2020-12 schemas; resolved all 101 references.
- Executed all 152 fixture schema-stage expectations with zero mismatches (95 positive, 52 negative, 5 semantic fixtures pass schema gate).
- Semantic-rule execution and migration/runtime tests remain pending. Audit AUD-064 recorded.


### DOC-22 — semantic fixture invariant smoke-check
- Independently smoke-checked all five semantic-negative fixture invariants; all invalid cases were detected.
- Confirmed actual module registry has 22 unique IDs, no missing dependency targets and no in-process dependency cycles.
- Reusable semantic validator and migration test suite remain pending. Audit AUD-065 recorded.

### DOC-23 — validation status reconciliation
- Synchronized active Testing/TDD/docs-index statements with AUD-064 authoritative schema-stage results and AUD-065 temporary semantic smoke-check.
- Clarified remaining maintained semantic-validation, CI and migration compatibility/recovery tests; historical audit snapshots remain intact. AUD-066 recorded.

### DOC-24 — migration test matrix
- Added a 17-scenario migration validation matrix covering version chains, determinism, preservation, rollback, crash recovery, conflicts, cancellation and hostile input.
- The matrix defines fixture evidence without inventing legacy versions or claiming migration implementation. Executable migration tests remain pending. Audit AUD-067 recorded.

### DOC-25 — IPC validation status reconciliation
- Updated IPC Message Catalog, IPC Protocol Specification and ADR-0012 to reflect completed authoritative schema-stage validation while preserving semantic/runtime/protocol release gates.
- Reconciled Engine Host passport review and current owner-decision status. Audit AUD-068 recorded.

### DOC-26 — semantic validation contract
- Added a nine-rule semantic validation catalog for IPC, Visual Logic graphs and module registry invariants.
- Mapped existing semantic fixtures, identified missing coverage, and specified deterministic validation, diagnostics, safety and release tests. Validator implementation remains pending. Audit AUD-069 recorded.

### DOC-27 — documentation history and section structure
- Removed duplicate TDD history version labels and restored descending chronology; corrected Testing Specification section numbering.
- No technical behavior or approval state changed. Audit AUD-070 recorded.

### DOC-28 — validation contract index synchronization
- Added TDD 1.2.42 history entry for the semantic and migration validation contracts.
- Verified docs index, TDD supporting map, Testing Specification and Project Status references; audit AUD-071 recorded.

### DOC-29 — repository documentation link integrity
- Scanned all 47 docs Markdown files plus root README and CHANGELOG for relative Markdown links against the repository tree.
- All 50 documents scanned; 50 relative file links checked; zero broken relative file links. External URLs and anchors were not network-verified. Audit AUD-072 recorded.

### DOC-30 — module API freeze sequencing
- Clarified that exact source-level signatures, generated headers and contract tests are post-authorization implementation gates, not pre-code documentation prerequisites.
- Aligned active audit follow-up with TDD section 29 and Module API Contract Matrix. Audit AUD-073 recorded.

### DOC-31 — duplicate heading scan
- Scanned all 48 docs Markdown files for repeated exact headings within each file; zero duplicates found.
- Audit AUD-074 recorded.

### DOC-32 — cross-document consistency pass closure
- Closed DOC-03 after final module/API/IPC inventory comparisons, duplicate-heading scan and relative-link validation.
- Updated Project Status to DOC-06 approval-package preparation. No implementation started. Audit AUD-075 recorded.

### DOC-33 — TDD 1.2 owner review package
- Published a consolidated owner review package with architecture summary, validation evidence, remaining gates and deferred decisions.
- Separated documentation approval from implementation authorization. No code started. Audit AUD-076 recorded.

### DOC-34 — owner package evidence refresh
- Updated the TDD 1.2 Owner Review Package with final repository scan counts: 50 documents, 50 relative links, zero broken links; 48 docs Markdown files, zero duplicate headings.
- Audit AUD-077 recorded.


## 2026-12-21 — TDD 1.2 documentation baseline approved

- Recorded owner approval of the TDD 1.2 documentation baseline as OD-009.
- Recorded the separate implementation authorization as OD-010; M1 is authorized to begin.


## 2026-12-21 — M1 build infrastructure started

- Added CMake C++20 bootstrap and Visual Studio 2022 x64 configure/build/test presets.
- Added .NET 10 SDK selection and a dependency-free managed build probe.
- Added native/managed smoke probes, PowerShell prerequisite diagnostics and a guarded build script.
- Added Windows GitHub Actions CI for native configure/build/test and managed build/smoke test.
- Added the M1 implementation log. Smoke probes are not engine functionality; CI and local clean-build results remain pending.


### M1 verification — Windows CI run #21
- Windows Server 2022 CI passed native CMake configure/build/CTest and .NET 10 build/self-test.
- Build manifest records CMake 3.31.6 and .NET SDK 10.0.405, source commit `780118419a213656da676e0b3f6ce437a35d7129`, and SHA-256 for both smoke artifacts.
- Downloaded CI artifact was independently checked against the manifest; both file hashes and sizes matched.
- This verifies build infrastructure only. No engine feature or local Windows 11 owner-machine build is claimed.


### M1 verification — Windows CI run #47
- Added a maintained offline Draft 2020-12 schema and semantic validator, nine semantic-negative fixtures and four dependency-free unit tests.
- Hash-locked CI validation packages and recorded PyPI provenance/license/hash review.
- Windows CI passed: 10 schemas, 101 offline references, 156 fixtures (95 schema-pass, 52 schema-fail, 9 semantic-negative), 22 modules, 4 unit tests, native C++20 build/CTest and managed .NET 10 build/self-test.
- Independently verified the uploaded artifact ZIP and both per-file SHA-256 hashes. The build remains infrastructure-only; engine runtime implementation is not claimed.


### M1 verification — Windows CI run #82
- Added a machine-readable third-party dependency manifest and strict schema; SEM-DEP-001 validates canonical IDs, duplicate IDs, resolved dependencies, cycles, HTTPS origins and safe license/patch paths. The current engine/runtime manifest remains intentionally empty.
- Expanded the maintained validator to 11 Draft 2020-12 schemas, 102 offline references and 161 fixtures (96 schema-pass, 53 schema-fail, 12 semantic-negative) across ten semantic rule IDs.
- Six dependency-free semantic/dependency validator unit tests passed; the 22-module registry and empty dependency manifest passed.
- Windows CI run #82 passed native C++20 build/CTest and managed .NET 10 build/self-test. Artifact ZIP and both per-file SHA-256 hashes were independently verified.


### M1 CI run #269 — path hardening verified
- Windows PR CI passed at commit `a6a35f2b65586f73b7f766635c27fdc6d18d415f`.
- 12 schemas and 102 offline references validated; all 163 fixture outcomes matched (97 schema-pass, 54 schema-fail, 12 semantic-negative).
- All 11 validator unit tests passed, including an executed symbolic-link rejection test on the Windows runner.
- Native CMake configure/build/CTest and managed .NET build/self-test passed.
- Build manifest schema, expected source commit, artifact sizes and SHA-256 hashes passed verification.
- Artifact `project-forge-m1-build-269.zip`, ID `17504820486`, size 8,715 bytes; ZIP SHA-256 `c1b78abca3a170e605883b39c2686b42c310aba7435023e11ef591aaea3689d7`.
- Local Windows 11 owner-machine build remains the outstanding M1 acceptance check.


### M2 CI run #258 — HeapAllocator coverage
- Windows CI passed at commit `eb1d344341926d02f3c723d28f34b32604dd7460`.
- Native CMake build and all 3 CTest targets passed: build smoke, Core unit suite and Platform clock suite.
- Core tests include aligned HeapAllocator allocation, per-tag accounting, invalid request rejection and double-release protection.
- Existing schema/semantic validation (12 schemas, 102 offline refs, 163 fixtures, 10 rule IDs, 10 validator unit tests), managed build/self-test and build-manifest/artifact verification passed.


### M1/M2 integration CI run #280
- Windows CI passed on the merged M1/M2 branch at commit `0998eabb706975aaa151d7e6e738a9040087139e`.
- 12 schemas, 102 offline refs, 163 fixtures and 11 validator unit tests passed.
- Native C++20 build and all 3 CTest targets passed (build smoke, Core unit including HeapAllocator, Platform clock); managed .NET build/self-test passed.
- Build manifest and both smoke artifacts passed size/SHA-256 verification.
- Artifact ID `17505121849`, ZIP SHA-256 `e847c75778cdf534504de41438e3534edbee5f50db5c1558772d87e526f28565`.


### M2 CI run #291 — EventBus concurrency hardening
- Windows CI passed at commit `75c939a7d7b498e1f445c8ed6dd13e9c9e33ae07`.
- EventBus returns typed allocation failures, bounds event type names and refuses subscription-ID reuse after exhaustion.
- Added a competing-drain regression test proving a second consumer cannot pop a later event while an earlier callback is active.
- Native build and CTest 3/3 passed; M1 schema/semantic validation (12 schemas, 102 refs, 163 fixtures, 11 validator tests), managed build/self-test and artifact integrity all passed.
- Artifact ID `17504198304`, ZIP SHA-256 `80ce73d381d4ec3223c989d4405c44f7f9667682f0d3cc6c10f4d3489f8061f8`.


### M2 CI run #314 — initial JobSystem implementation
- Windows CI passed at commit `b1e17238219914f10cf91baf33a29b04b44c398f`.
- Added bounded priority-aware workers, dependency gating/failure propagation, cooperative cancellation, timed wait/shutdown and bounded completed history.
- Tests cover priority ordering, successful/failed dependencies, cancellation, pending-job limits, shutdown timeout/retry and history expiry.
- Native C++20 build and CTest 3/3 passed; M1 validator (12 schemas, 102 refs, 163 fixtures, 11 unit tests), managed build/self-test and artifact integrity all passed.
- Artifact ID `17505063799`, ZIP SHA-256 `5dcd31b882c218ddb2cd939acaac6dfb6c48e4841a6c83ad6ac067b4e1cdf03d`.


### M2 — ArenaAllocator
- Implemented fixed-capacity aligned ArenaAllocator with thread-safe cursor/accounting, per-tag stats, explicit reset semantics and typed failures.
- Added regression coverage for invalid parameters, alignment, exhaustion, reset and capacity reuse.
- Windows CI run #325 passed native CTest 3/3 and the full schema/semantic/managed/build-manifest pipeline.


### M2 — PoolAllocator
- Implemented fixed-size aligned PoolAllocator with preallocated slot metadata, typed exhaustion/validation failures, ownership-checked release, exact slot reuse and per-tag statistics.
- Added regression coverage for invalid configuration, alignment, exhaustion, double-free/foreign pointer rejection, reuse and accounting.
- Windows CI run #351 passed native CTest 3/3 and the full schema/semantic/managed/build-manifest pipeline.


### M2 — FrameAllocator (verification pending)
- Added frame-scoped allocator facade with begin/end lifecycle, next-frame reset and typed state errors.
- Added regression tests for frame lifecycle, alignment and reuse. Windows CI run #372 is pending; this change is not yet marked verified.


### M2 — FrameAllocator and Native ABI layout checks
- Windows CI run #390 passed the frame-lifetime allocator tests and added C11 header compatibility plus C++ x64 ABI layout tests.
- CTest 5/5 passed; the complete schema/semantic/managed/build-manifest pipeline passed.
- The ABI remains a public header/layout contract; exported function implementations are not claimed.

### M2 — FrameAllocator and provisional Native ABI contract
- Added frame-scoped allocations over ArenaAllocator with begin/end frame lifecycle, next-frame reclamation, monotonic frame index and typed state errors.
- Added a provisional C-compatible Native ABI header with proposed function declarations, fixed-width handles/result codes and versioned POD structs.
- Added C11 and C++20 ABI conformance tests covering x64 sizes, alignments, field offsets and permanent draft result values.
- Windows CI run #390 passed CTest 5/5, including FrameAllocator, ABI layout and C11 header tests; schema/semantic validation, managed smoke and build-manifest SHA-256 checks also passed.
- No ABI function bodies or managed bridge are implemented yet; the ABI remains a proposed draft.

### M2 — Native ABI result mapping and version query
- Added a constexpr mapping from all Core ErrorCode categories to the draft ForgeResult contract.
- Appended FORGE_UNSUPPORTED = 16 to the result-code catalog.
- Implemented process-independent Forge_GetApiVersion with caller-size validation and forward-compatible prefix writes.
- Added C11 and C++ tests for version values, null/undersized outputs, preservation of trailing caller data and Core error mapping.
- Windows CI run #411 passed CTest 6/6, schema/semantic validation, managed smoke and build-manifest SHA-256 verification.


### M2 — first Native ABI function
- Implemented Forge_GetApiVersion with caller-sized structure validation, null/undersized handling and extension-byte preservation.
- Added runtime tests and compile-time checks for Core ErrorCode-to-ForgeResult mappings.
- Windows CI run #411 passed CTest 6/6 plus schema/semantic validation, managed smoke and artifact hash verification.

### M2 — Thread-local Native ABI diagnostics
- Implemented Forge_GetLastError and Forge_GetDiagnosticId with thread-local error context, bounded UTF-8 buffer semantics and RFC 9562 UUIDv7 correlation IDs.
- Forge_GetApiVersion failures now populate the calling thread's diagnostic context; successful calls and expected size queries do not clear it.
- Added C11 and C++ tests for error text, buffer sizing, UUID layout, stable repeated IDs and cross-thread isolation.
- Windows CI run #431 passed CTest 6/6, schema/semantic validation, managed smoke and build-manifest SHA-256 verification.


### M2 — FixedStepScheduler
- Added fixed-step accumulator with hitch clamping, bounded catch-up, dropped backlog accounting, interpolation alpha, pause/single-step and time scaling.
- Added regression coverage for tick accumulation, hitch limits, pause, single-step, scaling and invalid frame deltas.
- Windows CI run #431 passed CTest 6/6 including the scheduler suite, thread-local ABI diagnostics and the complete schema/semantic/managed/artifact pipeline.


### M2 — Native Core command and transaction primitives
- Added versioned command validation/serialization and opaque rollback-data contracts.
- Added append/flush/read transaction journal interface and a bounded transaction manager with per-phase durability flushes and reverse-order rollback.
- Added tests for commit, execution and journal failures, rollback failure, payload persistence and re-entrant execution.
- Durable file-backed journal, checksums and startup recovery remain future work.


### M2 — Transaction commit durability
- Added explicit indeterminate-commit handling when the final commit marker is appended but cannot be confirmed durable.
- The manager preserves the applied state, blocks further transactions and requires recovery rather than writing contradictory rollback records.
- Added a final-commit-flush failure regression test.

- Windows CI run #475 passed all 7 CTest targets, including the new transaction and indeterminate-commit regression suite. Artifact SHA-256: `bb6fc25a4d1126b6a704cbe5c8da5389c1d2070a7d7ebb3a78efb2b99a7e7611`.


### M2 — FJNL v1 binary journal codec
- Added a portable little-endian framed record format with fixed UUID fields and CRC-32.
- Added strict format, size, event, error and UUID validation; incomplete final records are reported separately from complete-record corruption.
- Added codec round-trip, multi-record, torn-tail, CRC and payload-bound tests.
- Windows CI run #489 passed CTest 8/8; artifact SHA-256: `e2c43277e2ac3460a643fff96c8ccdb7fc58140d784055e919faba2895f8adca`.


### M2 — Transaction recovery planner
- Added a side-effect-free recovery planner that validates journal ordering, command identity/schema and terminal states.
- Added recovery classifications for committed, rolled back, interrupted and incomplete/unsafe histories.
- Added safe handling for rollback records whose prepare record was not durably written; these histories require inspection.
- Windows CI run #507 passed CTest 9/9. Artifact SHA-256: `642e43bcc3bb99f339d94f764e159f7d6141a80893e72dd84458044774017126`.


### M2 — Platform path and filesystem contracts
- Added normalized UTF-8 ProjectPath with traversal, absolute/UNC/device path, reserved-name, invalid-character and length checks.
- Added PlatformResult/PlatformError and root-scoped IFileSystem contract for bounded reads, atomic replacement, durable append, exists, directory creation, file removal and bounded enumeration.
- Added project path and filesystem contract tests; Windows CI run #523 passed CTest 11/11.
- Production Host filesystem, handle-level root/symlink/reparse checks and file-backed journal adapter remain future work.


### M2 — Windows Host sandboxed filesystem
- Added a retained-root, handle-relative Windows filesystem adapter with reparse-point rejection, ancestor pinning and hard-link checks.
- Added bounded read, atomic replacement, durable append, exists, create-directory, remove and bounded enumeration operations.
- Added Windows integration tests for symlink/hard-link escape prevention and filesystem behavior.
- Windows CI run #554 passed CTest 12/12; artifact SHA-256: `cd74393c120bc009b9e82aa37a0d8bb3374bff59f6d8afb3892fe01038e660e0`.

### M2 — FJNL and filesystem contract hardening

- Corrected journal sequence validation to be per-transaction rather than global. Sequence gaps now require manual inspection; duplicate/decreasing values remain rejected.
- Reserved FJNL v1 bytes are reported as unsupported format data before CRC validation.
- Aligned bounded atomic-write and durable-append signatures across Platform.Contracts, Windows Host and the contract probe; both operations enforce file-size limits.
- Windows CI run #582 passed CTest 12/12 and the complete schema, semantic, managed-build, manifest and artifact pipeline. Artifact SHA-256: `df3dedaa29f409e1a489245a6b419ce7cef6d7bf2383420412764a451ea6ca63`.

### M2 — File-backed transaction journal adapter

- Added `Platform.Host::FileTransactionJournal` over the root-scoped filesystem contract, with staged append/flush semantics, bounded storage, FJNL v1 validation and recovery-planner checks on open.
- Uncertain durable append failures poison the adapter; torn tails, invalid histories, duplicate/decreasing sequences and writes after terminal markers fail closed.
- Added adapter tests for multiple transactions, per-transaction sequence spaces, reopen/replay, size limits, partial-write failures and a real TransactionManager commit.
- Windows CI run #596 passed CTest 13/13 and the full schema, semantic, managed-build, manifest and artifact pipeline. Artifact SHA-256: `17b04fd8aa62ad13acc5ff3fb9111753c4842b446c746d1d3cb8dc086fa3c70e`.

### M2 — Journal recovery write gate

- FileTransactionJournal now blocks writes when an opened journal contains unresolved rollback or inspection-required history, while preserving read access for recovery planning.
- A transaction rollback-failed marker also blocks subsequent writes in the current adapter instance.
- Windows CI run #604 passed CTest 13/13 and the full validation, managed-build, manifest and artifact pipeline. Artifact SHA-256: `16775537762c72cd58a40a1179e5a2856452b6e1fcfa37666bc77948ed767f0a`.

### M2 — Transaction journal sequencing gate

- FileTransactionJournal now enforces one active transaction per adapter and switches to inspection-only mode after a sequence gap.
- Added tests for interleaving rejection, gap detection and recovery-plan classification.
- Windows CI run #612 passed CTest 13/13 and the full validation, managed-build, manifest and artifact pipeline. Artifact SHA-256: `cfe8932196d37f7dc482fef61352e201555c02feabb528bc43769a46e5960bdc`.

### M2 — Recovery planner ordering validation

- Recovery planning now rejects out-of-order command application and rollback histories, with a positive reverse-order rollback test.
- Windows CI run #619 passed CTest 13/13 and the full validation, managed-build, manifest and artifact pipeline. Artifact SHA-256: `f5a1985f3931e2c12c82de1c46e991b32027f2d22c98965fa18e4446983d3ac9`.

### M2 — Core transaction recovery executor

- Added a versioned recovery-command registry and journal-driven recovery executor with whole-journal inspection preflight, reverse-order rollback, durable per-command results and restart continuation.
- FileTransactionJournal now permits rollback-only writes for recoverable interrupted transactions while blocking normal execution and new transactions.
- Windows CI run #633 passed CTest 14/14 and the full validation/build/manifest pipeline. Artifact SHA-256: `cc8d8c9099d207b593bd1acaff545ce84626ee9c144e26a81a80e7e3b51378f3`.

### M2 — Recovery preflight hardening

- Recovery preflights all factories and restores rollback context before side effects; missing modules or invalid restore data leave the journal unchanged for retry.
- Actual rollback failures remain durably marked as inspection-required.
- Added safe sequence-capacity preflight for recovery batches.
- Windows CI run #642 passed CTest 14/14 and the full validation/build/manifest pipeline. Artifact SHA-256: `f926c7306cf201bcc3e28e062d0bedfd27320cbf783f3826f6b3fc7f6d48da53`.

### M2 — Whole-journal recovery preflight tests

- Added cross-transaction preflight tests, restore-failure tests and file-journal retry coverage after registering a missing recovery factory.
- Windows CI run #645 passed CTest 14/14 and the full validation/build/manifest pipeline. Artifact SHA-256: `9275f55895220c663c3ea004d8cd315476f8b3dfd856579fd98725cca316eca3`.

### M2 — Engine Host startup bootstrap

- Added the first native EngineHost bootstrap: project journal open, recovery-before-ready and TransactionManager ownership.
- Added startup tests for clean projects, interrupted transactions, missing recovery factories and post-recovery execution.
- Windows CI run #653 passed CTest 15/15 and the full validation/build/manifest pipeline. Artifact SHA-256: `afee99463d9ebb583206bcbba4a65e07d6ef6bf7acdb661f43ece3b719a61d7f`.

### M2 — EngineHost startup exception boundary

- EngineHost now contains recovery startup exceptions and returns typed errors; documented caller-owned dependency lifetimes.
- Windows CI run #656 passed CTest 15/15 and the full validation/build/manifest pipeline. Artifact SHA-256: `15e053f719f6942cbe60aebda8fead08769ce540ade05d77d1f0bab090db4822`.

### M2 — Engine Host module lifecycle manager

- Added static module dependency resolution, semantic-version checks, deterministic startup, reverse shutdown and rollback on initialization failure.
- EngineHost now starts supplied modules only after transaction journal recovery succeeds.
- Windows CI run #669 passed CTest 16/16 and the full validation/build/manifest pipeline. Artifact SHA-256: `d5baa0ce378fbc529f3745574ae1c73278e77e816264c485c9b04d98179e3ece`.

### M2 — ABI layout test include correction

- Corrected the ABI layout test include path to match the ABI module's public include directory.
- Windows CI run #686 passed CTest 16/16 and the full validation, managed-build, manifest and artifact pipeline. Artifact SHA-256: `01cc8ad05d3cfcf8bbb9b99d4349d240e2eb47ad2258c4f2c51addf1f2d6c380`.

### M2 — Linux Platform.Host filesystem

- Added Linux root-capability filesystem operations using descriptor-relative traversal, no-follow opens, hard-link rejection, atomic replacement, durable append and bounded enumeration.
- Added POSIX sandbox integration tests and Ubuntu 24.04 CI alongside Windows 2022.
- Windows and Linux CI run #701 passed CTest 16/16; the Windows artifact SHA-256 is f10cfcb045498dd10374ae3739ff246b68f11565acbe49dbaa2a575d50b3e729.

### M2 — Shared ABI and managed interop bootstrap

- Added a shared forge_abi DLL/SO while retaining the static library for native tests.
- Added a .NET 10 source-generated Cdecl P/Invoke smoke test for ABI version, Engine initialize/state/shutdown, idempotency, stale-handle rejection and thread-local error retrieval.
- Packaged forge_abi.dll as a third Windows build artifact and added size/SHA-256 verification to the build manifest pipeline.
- Windows 2022 and Ubuntu 24.04 CI #710 passed CTest 16/16 and the managed/native ABI smoke; Windows manifest verification passed for all three artifacts. ZIP SHA-256: c0be5b1d5fd2edd045f0871b75e368bede2233a3411cb360f3221c5f707f6c4a.


### M2 — Module process-role enforcement

- Native ModuleManager descriptors now carry consumer/provider process-role metadata.
- Registration rejects process-boundary mismatches before initialization and keeps IPC dependencies outside the in-process dependency graph.
- Added tests for valid Editor-to-AssetWorker IPC and invalid cross-role in-process, same-role IPC and reusable-library IPC declarations.


### 2026-12-22 — M3 ECS-02 component lifetime metadata

- Extended registered component descriptors with type-erased copy-construction, noexcept move-construction and destruction operations.
- Registration now enforces the component lifetime guarantees required for failure-atomic structural migration: copy construction may fail before source mutation; final compaction can use noexcept moves and destruction.
- Added regression coverage invoking all three registered operations against explicitly aligned storage.
- Archetype/chunk allocation and entity migration are still pending; this increment is not yet CI-verified.


### 2026-12-22 — M3 ECS-02 fixed-capacity component chunks

- Added `ComponentChunk`, a bounded dense row store with one aligned type-erased column per registered component descriptor.
- Row insertion copy-constructs all columns before publishing the entity; partial construction is destroyed on failure. Row removal uses the registered noexcept move operations to compact the final row without a throwing mutation phase.
- Added tests for column lookup, capacity limits, entity-handle compaction, component-value preservation and invalid row rejection.
- Subsequent ECS-02 increments completed archetype signatures, multi-chunk growth and failure-atomic cross-archetype migration; the combined implementation was verified by CI #847.


## 2026-12-22 — ECS-02 archetype foundation

- Added canonical archetype signatures sorted by stable component type ID.
- Added automatic allocation of fixed-capacity chunks and stable chunk/row locations.
- Added erase relocation reporting so the upcoming storage index can update moved entities.
- Hardened chunk creation against duplicate component IDs and invalid alignments; rejected duplicate entity insertion.
- Added unit coverage for canonical signatures, chunk growth, invalid locations and duplicate insertion.


- Added entity-indexed archetype storage with canonical signature lookup, swap-remove location repair, and copy-first component migration. Added failure-injection tests to verify that a failed destination copy leaves source components intact.


- Integrated component registration and archetype storage into World. Added typed component reads, registry-validated structural updates, and component cleanup on entity destruction and World disposal.


- Added bounded World query snapshots with required, optional and excluded component filters, registered-ID validation, duplicate/overlap checks, and explicit term/result limits. Query snapshots return generation-checked Entity handles and include live entities without components when filters allow them.


- Added a World-owned structural command buffer with aligned, command-owned copies of new component values. Safe-point commits stage a deep storage snapshot and apply component migrations/entity destruction atomically; failed batches leave live state unchanged. Added bounded command limits and failure-injection tests.


### 2026-12-22 — M3 ECS-03 scheduler access hardening and ECS-04 World lifecycle baseline

- Added canonical per-entity component signature lookup, including empty signatures for componentless entities.
- Enforced declared write access when systems add or remove component types and when they destroy entities; all component types owned by a destroyed entity must be declared writable.
- Added regression coverage for componentless entities, first-component insertion, component removal and entity destruction access checks.
- Added explicit World states and validated Created/Configured/Running/Paused/Stopping/Disposed transitions. Setup-only registration, creation and immediate structural changes are rejected once the World starts; runtime structural work uses queued commands and Running-only commit barriers.
- System phase execution now requires a Running World.
- Windows 2022 and Ubuntu 24.04 CI #847 passed native build and CTest 18/18 on both platforms; managed ABI smoke and build-manifest/hash verification passed.


### 2026-12-22 — M3 ECS-04 deterministic frame runner

- Added `WorldFrameRunner` on top of Core `FixedStepScheduler`, with explicit PreUpdate, repeated FixedUpdate/PhysicsSync pairs, Update, Animation, PostUpdate and RenderPrep sequencing.
- Added bounded fixed-step catch-up, interpolation/dropped-time reporting, one-World binding and callback failure reporting while continuing healthy later phases.
- Integrated World pause/resume with fixed-step clock pause and a paused single-step path that returns the World to Paused.
- Added dedicated tests for phase order, fixed-step ordinals, interpolation, pause/resume, single-step, cross-World rejection and quarantined system failures.
- Windows 2022 and Ubuntu 24.04 CI #860 passed CTest 19/19 on both platforms; managed ABI smoke and build-manifest/hash verification passed.


### 2026-12-22 — M3 ECS-03 deferred entity creation and identity reservations

- Added bounded create commands with owned initial component values and UUID-indexed slot reservations.
- Reserved Entity handles remain non-alive, non-query-visible and excluded from entity counts until the atomic storage commit succeeds.
- Failed structural commits preserve reservations and the complete pending batch for retry; clearing commands, stopping the World or rolling back a failed system callback cancels reservations and advances generations before slot reuse.
- Enforced complete initial component values for every component in a new entity's target signature and declared write access for system-created component data.
- Added tests for duplicate UUID reservations, incomplete initial values, failed commit/retry, componentless creation, command clearing, slot-generation reuse, stop invalidation and system callback rollback.
- Hardened staged structural application so allocation/copy exceptions are returned as errors without exposing partial live state.
- Windows 2022 and Ubuntu 24.04 CI #879 passed CTest 19/19 on both platforms; managed ABI smoke and build-manifest/hash verification passed.


### 2026-12-22 — M3 ECS-04 cooperative cancellation and scheduler diagnostics

- Added shared atomic cancellation sources/tokens that can be signaled by a host while a system callback is running.
- Added callback-scoped cancellation polling through `SystemContext::is_cancelled()`, plus scheduler checks before and after each callback.
- Cancelled callbacks roll back only their own structural commands and remain enabled; ordinary callback failures still quarantine the failing system.
- Added bounded scheduler diagnostics for phases executed, callbacks invoked/failed/cancelled, systems quarantined, structural commands committed and last/total phase duration.
- Added frame-level cancellation reporting; a cancelled system does not prevent healthy later phases from running.
- Added tests for pre-callback cancellation, in-callback cancellation, rollback, reset/reuse, diagnostics counters and frame continuation.
- Windows 2022 and Ubuntu 24.04 CI #890 passed CTest 19/19 on both platforms; managed ABI smoke and build-manifest/hash verification passed.


### 2026-12-22 — M3 ECS-04 versioned World snapshot serialization

- Added optional paired component serializer/deserializer callbacks to stable component descriptors; incomplete callback pairs are rejected.
- Added pointer-free `WorldSnapshot` DTOs containing entity UUIDs, component type IDs, schema versions and explicit opaque payloads.
- Added the bounded `PFECS001` binary codec with fixed little-endian integer fields, entity/component/payload limits, duplicate detection, and malformed/truncated/trailing data rejection.
- Added aligned component deserialization with explicit construction/destruction ownership; raw object memory, padding and native pointers are never serialized by the ECS codec.
- Added atomic restore into an empty Running World. Unknown component types and schema mismatches are rejected, and failed restores clear all pending reservations without leaving partial entities.
- Snapshot and restore are rejected during system callbacks or while structural commands are pending.
- Added round-trip, corruption, duplicate-record, unsupported-serializer, schema mismatch, unknown-component rollback and safe-point tests.
- Windows 2022 and Ubuntu 24.04 CI #919 passed CTest 20/20 on both platforms; managed ABI smoke and build-manifest/hash verification passed.

## [Unreleased] — 2026-12-23

### M4 — first desktop editor shell and editable scene hierarchy
- Added an Avalonia desktop editor application with a welcome screen, project workspace, project/inspector/output panels and a scene viewport placeholder.
- Added creation of a new Forge project, including the versioned project manifest, starter folder structure and empty Main scene.
- Added open/save/close project workflows using platform file and folder pickers.
- Added explicit runtime-preview status so the UI does not claim that a game has launched before EngineHost runtime integration exists.
- Added scene hierarchy object creation, selection, rename and deletion with persistent scene save/load and stable entity identifiers.
- Added the versioned 2D transform component, inspector editing for position/rotation/scale and a viewport that visualizes transformed scene objects.
- Added viewport click selection/deselection, drag-to-move, staggered initial object placement and stricter transform/component validation.
- Added an Enabled inspector toggle with a distinct disabled-object viewport state.
- Added PNG/JPEG import into project Assets/Sprites and real sprite display in the 2D viewport through a versioned sprite component.
- Connected the native ABI to ECS World lifecycle, fixed-step updates, pause/resume/step and entity UUID operations; wired Run/Pause/Stop preview controls in the desktop editor.
- Registered native Transform2D and Sprite2D ECS components with stable IDs and versioned serializers. Run Preview now transfers scene positions, rotations, scales and validated sprite asset paths into the native World.
- Added scene document validation and staged new-project creation.
- Added a self-contained Windows x64 editor publish artifact to the CI workflow.
- Pinned Avalonia UI packages to 12.2.2 as an integration candidate; release archive hashes and transitive dependency review remain pending.

### Editor usability update
- Initial launch now shows only the centered project launcher; editor panels appear only after opening a project.
- Added persistent recent projects with open, remove-from-list and separately confirmed permanent deletion actions.
- Added Russian-first localization with English switching from both the welcome screen and editor Settings; the preference is stored outside project files.
- Added the supplied Project Forge icon to the application window and welcome screen.
- Improved dark-theme hover/pressed/disabled contrast, fixed viewport hit testing and made the inspector vertically scrollable.


### Native ECS runtime preview
- Added a separate runtime preview window that reads Transform2D and Sprite2D state back from the native ECS World through the ABI.
- The preview draws a lightweight 2D grid, project-local sprites, transforms and object placeholders; it updates from the fixed-step runtime loop and closes cleanly when the runtime stops.
- This is an Avalonia-backed presentation surface over native ECS state, not yet the final renderer backend.


### 2026-12-23 — Viewport navigation and editor shortcuts

- Added mouse-wheel zoom anchored to the cursor, middle-button camera panning and Fit All.
- Replaced the fixed decorative grid with a camera-aware world grid and origin axes.
- Hit testing now accounts for camera zoom and object rotation; object dragging converts screen-space deltas into world coordinates.
- Added Ctrl+S, Ctrl+O, Ctrl+N, F, Delete and Escape shortcuts.
- CI run #51193903250 passed Windows 2022 and Ubuntu 24.04; the Windows self-contained x64 editor package was published.


### 2026-12-23 — Runtime preview navigation and single-step controls

- Added single-step execution while the native ECS World is paused, with immediate state refresh in the preview.
- Added F5 / Shift+F5 / F6 runtime shortcuts and localized Pause/Resume labels.
- Added independent zoom, pan, camera-aware grid and Fit All controls to the runtime preview window.

### Renderer build integration

- Keep WGSL disabled with an explicit unsupported-target result in shaderc. Enable shader compilation on both CI platforms.

### Исправление запуска редактора Windows

- Обработчик выбора языка подключается после загрузки окна. Прежняя версия падала в OnLanguageSelectionChanged при чтении XAML.
- Распакуйте архив целиком и откройте Project Forge.exe. Editor содержит приложение и среду выполнения, Engine — библиотеку движка, Symbols — отладочные символы.
- При исключении журнал сохраняется в %LOCALAPPDATA%\ProjectForge\Logs\editor.log.
- Перед публикацией проверяется запуск из пути с кириллицей и пробелами и отклик главного окна.

### Правка сцены

- Ctrl+Z отменяет, Ctrl+Y и Ctrl+Shift+Z повторяют изменения. История хранит до 100 действий в текущей сцене и сбрасывается при смене проекта.
- Ctrl+D создаёт копию выделенного объекта с новым UUID и смещением. Файлы спрайтов используются совместно.
- Перетаскивание считается одним действием. Отмена импорта меняет только сцену, файл остаётся в Assets.

### Защита несохранённой сцены

- Звёздочка в заголовке обозначает изменения сцены. Возврат к сохранённому состоянию через историю убирает звёздочку.
- При закрытии окна, закрытии проекта и переходе к другому проекту доступны сохранение, отказ от сохранения и отмена. Ошибка записи оставляет проект открытым.

### Инструменты сцены

- Перетаскивание объекта меняет позицию, круглый маркер вращает, квадратный пропорционально меняет масштаб. Shift включает шаг 16 единиц, 15° или 10% исходного масштаба.
- Esc отменяет жест без потери повтора. Один завершённый жест создаёт одну запись истории.
- Выбор учитывает фактический размер маркера при любом увеличении.

### Нативная отрисовка спрайтов

- В C++ Renderer добавлена пакетная отправка до 4096 спрайтов с камерой, поворотом, цветом, прозрачностью и стабильным порядком слоёв внутри пакета. Требуется сборка bgfx с компилятором шейдеров.
- Скомпилированные шейдеры встраиваются в библиотеку. Новый тест проверяет отправку кадра и отказы при неверных входных данных. На Linux тест считывает пиксели окна X11 и проверяет фон, непрозрачный слой и смешение цветов. Подключение к редактору остаётся отдельной задачей.

### Диагностическая сборка Windows

- Отдельный пакет GPU Diagnostics собирается с bgfx. Режим диагностики показывает нативный фон и служебный текст. Обычный 2D-предпросмотр остаётся на Avalonia.
- В тестовой версии проверяются запуск предпросмотра, изменение размера окна и возврат в 2D. В Windows-сборку для пользователей тестовый код не включается.

- Исправлен сбой F5 в Windows. Обычный предпросмотр не создаёт дочернее окно GPU. Добавлен манифест совместимости Windows 10/11 для Avalonia NativeControlHost.

### Предпросмотр Windows и права доступа к проекту

- При запуске F5 движок открывает папки без запроса прав создания и удаления дочерних объектов. Windows проверяет права при выполнении файловых операций. Защита от подмены каталогов сохранена.
- Сообщение об отказе в доступе показывает путь проекта. При ошибке открытия корневой папки добавляется системный код.
- Оконный тест запускает предпросмотр из временного проекта с кириллицей и пробелами и запретом общего удаления дочерних файлов.

### ABI 1.3 и спрайты в диагностическом предпросмотре

- Forge_DrawSprites передаёт до 4096 объектов за вызов. Кэш текстур ограничен 256 МиБ. При ошибке доступен возврат к 2D.
- Тест окна загружает PNG и проверяет отправку объектов в Direct3D 11. Обычная сборка остаётся на Avalonia.

### Порядок объектов и активность

- Вверху списка находится передний план. Кнопки «Выше» и «Ниже» перемещают объект на один уровень. Меню «Правка» отправляет его сразу на передний или задний план.
- Неактивные объекты отмечены кружком в редакторе и исключены из игрового мира при F5. Изменения применяются при следующем запуске.

### Управление предпросмотром

- В окне игры доступны пауза и продолжение (F7), одиночный шаг во время паузы (F6) и остановка (Shift+F5).
- Закрытие окна крестиком останавливает таймер и освобождает сессию движка. F5 снова открывает игру.

### Проверка GPU за один клик

- В диагностической версии на стартовом экране кнопка «Проверить GPU» открывает три экземпляра логотипа Project Forge. Тест использует временную папку, не меняет недавние проекты и очищает файлы после остановки.

### Интерфейс Project Forge

- Общая тёмная тема с графитовыми карточками, тёмно-синей навигацией, оранжевыми акцентами и светлой бирюзовой надписью на стартовом экране.
- Карточки создания и открытия проектов расположены рядом. Добавлены быстрые переходы и пустое состояние списка недавних проектов.
- Иерархия прокручивается независимо, инспектор разделён на секции. Снимки тестового окна Windows доступны в артефактах CI.


### Поиск объектов сцены

- Поле поиска в иерархии фильтрует имена без учёта регистра, в том числе кириллицу; отображается число найденных и всех объектов.
- Поиск не меняет сцену, историю, видимость и порядок отрисовки. Если выбранный объект скрыт фильтром, инспектор очищается. Выбор объекта на сцене или создание нового объекта раскрывает его в списке.
- Добавлена проверка фильтрации, сброса выделения и раскрытия объекта в оконном smoke-тесте. Windows/Linux и нативный предпросмотр прошли четыре проверки CI PR №19.


### Повторное использование спрайтов

- Список «Спрайты» показывает PNG/JPEG из Assets/Sprites. Импорт обновляет список сразу; кнопка обновления учитывает файлы, добавленные вручную.
- «Применить спрайт» назначает существующий ресурс выбранному объекту или создаёт объект, если выбора нет. Снятие спрайта в инспекторе не удаляет исходный файл.
- Назначение и снятие поддерживают отмену/повтор; ссылки на файлы за пределами проекта не принимаются в списке ресурсов. Оконная проверка назначает, снимает и восстанавливает спрайт до запуска предпросмотра; все четыре проверки CI PR №20 прошли.


### Несколько сцен проекта

- В панели «Сцены» доступны создание и открытие отдельных файлов .forgeScene; Main остаётся начальной сценой проекта.
- Сохранение и F5 работают с открытой сценой. При переключении запрашивается решение по несохранённым изменениям, история и выделение сбрасываются. Файлы других сцен не перезаписываются.
- Проверяется путь и идентификатор сцены; создание не заменяет существующий файл. Версия формата остаётся 1. Оконный тест проверяет раздельное сохранение и F5 второй сцены. Все четыре проверки CI PR №21 пройдены.


### INPUT-01 — основа игрового ввода

- Добавлен независимый нативный модуль forge_input: цифровые actions, bounded FIFO,
  кадры held/pressed/released, альтернативные привязки и сброс при потере фокуса.
- При переполнении очередь безопасно сбрасывает состояние, диагностика учитывает
  потери; ОС и редакторская UI не подключены. Добавлен CTest input.digital_snapshot.
- Локальная проверка GCC 14.2 C++20 с -Wall -Wextra -Wpedantic -Werror и запуск contract test прошли; все четыре проверки CI PR №22 прошли.


### INPUT-02 — ABI 1.4 и контекст World

- Каждый ABI World владеет изолированным Input; четыре экспортированных вызова
  конфигурируют действия, ставят события фокуса/кнопок и читают flags.
- Снимок публикуется перед UpdateWorld/StepWorld, без повторного потребления на
  fixed substeps. Очередь, фокус, ошибки параметров, переполнение и stale handles
  проверяются в C++ ABI lifecycle test; .NET smoke проверяет вызов нового ABI.
- Адаптер игрового окна и управление sample game ещё не реализованы.
- Локально GCC 14.2: сборка нативного ABI и lifecycle test прошли; C11/C++20 layout-проверки с предупреждениями как ошибками прошли компиляцию. Все четыре CI PR №23 и .NET smoke прошли.

### INPUT-03 — управление в предпросмотре

- Выделите активный объект и нажмите F5. WASD и стрелки двигают его только в игровом мире. При потере фокуса клавиши сбрасываются. В диагностической сцене управляется центральный логотип.
- Скорость 180 единиц в секунду, диагональ нормализована. На паузе F6 выполняет один шаг. Управление не сохраняется в файле сцены.

### Игрок сцены

- В инспекторе можно назначить выделенный объект игроком и задать скорость от 1 до 10 000 единиц в секунду. Поддерживаются десятичная точка и запятая.
- UUID и скорость хранятся в настройках текущей сцены. Удаление игрока сбрасывает назначение, отмена восстанавливает его. Сброс возвращает управление выделенным объектом.


### INPUT-04 — настройки клавиш движения

- В инспекторе сцены можно задать четыре разные латинские буквы (↑ ← ↓ →), например IJKL, и сбросить их на WASD. Стрелки остаются доступными.
- Привязки сохраняются отдельно для каждой сцены, поддерживают undo/redo и действуют при следующем F5; диагностическое окно остаётся на WASD.
- События клавиатуры передают реальные USB HID usage вместо внутренних номеров слотов. Физические буквы работают независимо от раскладки.
- Оконная проверка расширена: отклонение повторов, undo/redo, сброс, сохранение, изоляция сцен, новые клавиши, старые клавиши и стрелки. Проверка полного CI ожидается; локально XML и diff прошли.
