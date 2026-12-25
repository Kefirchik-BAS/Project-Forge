# Project Forge — Project Status

**Версия статуса:** 2.1  
**Последнее обновление:** 25 декабря 2026  
**Основной репозиторий:** https://github.com/Kefirchik-BAS/Project-Forge  
**Текущая фаза:** M4 — Desktop Editor and Native ECS Runtime Preview  
**Основная ветка:** `main`

## 1. Краткое состояние

| Область | Статус | Что уже работает |
|---|---|---|
| Ресурсы 2D и аудио | ASSET-01/02 | Read-only проверка спрайтов по сценам, анимациям, HUD и prefab, с несохранённой сценой; фильтр и список источников. Дополнительно WAV и ссылки сохранённых аудиоузлов всех сцен: валидные, отсутствующие, недоступные, некорректные, без известных ссылок. Автоудаление отсутствует. |
| C# Game SDK | SDK-22: вращение тел; SDK-21: команды скорости и импульса, живые соединения, запросы области и отрезка, события сенсоров/контактов, typed queries | Отдельные GameSdk и ManagedRuntime: Entity, GameBehaviour, lifecycle и изоляция ошибок. Общий EngineRuntimeService поддерживает host-only привязку доверенных экземпляров к реальной ECS и чтение/запись Transform2D для объектов без коллайдеров и управления; запись физических поз запрещена. В инспекторе доступны вращение, колебание, орбита и движение по управлению игрока без кода, через доверенные C# GameBehaviour в F5/Game.exe. F10 показывает жизненный цикл экземпляров и последние ошибки только в редакторском F5. Стартовый шаблон содержит четыре готовых поведения и prefab. IWorld.TryGetEntity разрешает UUID в текущем поколении ECS; Sprite2D читается напрямую из native ECS. World.TryGetMovementInput читает held-действия действующей схемы движения, без сырых клавиш. PhysicsBody2D читает тип движения, скорости и массу live-native Box2D; триггеры и мир без solver не имеют снимка; прямая запись компонента запрещена. SDK-21: типизированные команды скорости и импульса свободного динамического тела работают через native solver. World.Query<T> и Query<T1,T2> возвращают stack-bound снимки идентичностей в порядке сцены (до 4096), с проверкой поколения, потока и lifetime; запросы read-only. Entity.TryGetSolidContacts читает реальные уникальные solver pairs, без сенсоров, с bounded buffer и проверкой lifetime. OnSolidContactBegin/End вызываются после реальных fixed ticks с проверкой поколения, без сенсоров и ложных выходов при недоступном снимке. Entity.TryGetSensorOverlaps читает уникальных несенсорных посетителей; OnSensorEnter/Exit наблюдают снимки сенсора с поколениями и изоляцией ошибок, без изменения legacy-триггеров. IWorld.TryRaycast2D читает ближайшее пересечение отрезка с текущей геометрией Box2D, учитывает маски и сенсоры, проверяет Ignore и поколение. Успешный промах отличён от недоступности. Внешняя загрузка, структурные операции, прочие компоненты и редактор скриптов ещё не реализованы. |
| In-Game UI | UI-07 | Независимый расчёт HUD, до 32 текстов, 16 кнопок, 16 шкал и 16 изображений; редактор привязок, размеров и цветов, сохранение, копирование, графовые события и видимость элементов, текстовые и графические числовые привязки к здоровью/предметам/Int32 графа и именам общих чисел сеанса, Game.exe. Обычный 2D использует временный Avalonia adapter; native GPU UI и локализация ресурсов впереди. |
| Экспорт игры | Пакет Windows | Файл → Экспорт игры для Windows. В многосценовом проекте выберите стартовую сцену отдельно от открытой (по умолчанию начальная сцена проекта), затем родительский каталог. Передавайте всю папку Game вместе с Data, Engine и Editor. Экспортируются все сцены (до 256) с общими спрайтами и кадрами. Активная сцена включается со всеми несохранёнными изменениями независимо от выбранной стартовой сцены. Архивные сцены не экспортируются. Для физических тел в любой сцене нужен пакет Box2D. |
| Игровой режим Windows | Collect | Распакуйте пакет collect-windows-x64 целиком и запустите Game.exe. A/D или стрелки — движение, Esc — пауза, F11 — полный экран. Внутри используется общая среда редактора без его окна. Загрузка стартовой сцены и переходы по игровым триггерам. |
| Project Intelligence | PI-01/02: первый локальный read-only срез | Сводка сцен, объектов, компонентов, HUD, узлов; диагностирует повреждённые сцены, порталы, привязки и ресурсы, включая активную сцену, ошибки шаблонов и графы без подтверждённой сцены-владельца. Отменяемая фоновая проверка; без Roslyn, исправлений, индексирования и AI Worker. |
| Visual Logic | VL-37, чтение реальной позы, VL-36, переменные параметров позы, VL-35, масштаб объекта, VL-34, относительное смещение и поворот по событиям, VL-33, позиция и поворот свободного объекта, VL-32, вращение и импульс, VL-31, условие реальной скорости тела, VL-30, задание скорости и остановка тела, VL-29, соединения 2D, VL-27, перекрытие области и эскиз геометрии, VL-26, пересечение и эскиз отрезка, визуальный выбор масок слоёв запроса, VL-25, события сенсоров, VL-24, контакты тел, VL-23, непрозрачность объекта, VL-22, импульс динамического тела, скорость игрока и чтение факта движения, отладчик общих чисел, общие числа сеанса, видимость HUD, кнопки HUD, HUD переменных, видимость, арифметика и клавиатура, переходы, таймеры + отладчик F5/Game.exe | Граф по UUID сцены в Scripts/Logic: чтение текущих игровых счётчиков в локальную Int32-переменную по снимку на начало события; старт/вход в триггер, Int32, ветвление, текст в HUD. Ограниченный IR, каталог валидируется перед запуском и экспортом, копирование сцен переназначает связи. Adventure содержит графы подсказок. Масштаб и подгонка всех узлов, поиск с учётом масштаба; однокнопочная раскладка узлов по колонкам зависимостей без изменения семантики, undo/redo; Категории и поиск типов палитры по локализованным именам и ID, поиск размещённых узлов и копирование обычных узлов без связей; управление клипом активного объекта (пауза/продолжение/перезапуск) и выбор именованного клипа своего объекта. Узел непрозрачности использует константу или Int32-переменную с ограничением 0–100, не изменяя параллакс и коллайдеры; таймер и арифметика позволяют делать переходы. Узел импульса тела 2D применяет две авторские оси к реальному Box2D на границе успешного события. Статические тела/триггеры не являются целью. Графический редактор поддерживает арифметические операции Int32, шесть сравнений, связи, параметры, переменные и undo/redo. Дополнительно выход из триггера и узлы изменения здоровья, победы и поражения; события физического нажатия/отпускания, переходы по UUID сцен, одноразовые и повторяемые таймеры работают по фиксированным тикам; отладчик F5 показывает маршрут и состояние переменных; узел видимости меняет только отрисовку, сохраняя физику и камеру; сообщение с Int32 и его очистка позволяют показывать авторские счётчики; событие клика по UUID кнопки HUD обрабатывается на фиксированном тике; перенос именованных Int32-значений между сценами, восстановление снимка контрольной точки и явная запись checkpoint в сохранение Game.exe. Дополнено VL-24: начало/конец реального контакта двух тел Box2D, проверка обоих UUID, события без игрока. |
| Условия, создание и разрыв соединений | VL-28/29 | Визуальный граф сравнивает фактическую длину живой связи с порогом и разрывает её после успешного события, без изменения сцены. Активные твёрдые тела, inspector/undo и remap при копировании. Отсутствие и недоступность различаются. Создание временной связи по центрам двух тел с настройками пружины и столкновения, remap обоих UUID; B/R в лаборатории. |
| Движение динамических тел | PHYS-2D Editor | Лаборатория движения с R/X/I, живыми векторами F8 и сравнением демпфирования. Начальные скорости X/Y в мировых единицах/с, вращение в градусах/с, линейное и угловое демпфирование 0–100. Схема 15, нулевые значения совместимы со схемой 8; F5/Game.exe передают реальные параметры Box2D. |
| Угловое управление | PHYS-2D / ABI 1.11 | Native установка скорости вращения и угловой импульс; SI, свободные dynamic-тела, без изменения линейного движения, ECS-поворот после fixed tick. C# SDK-22 и Visual Logic VL-32, лаборатория T/G/H. |
| Соединения тел Box2D | PHYS-2D / ABI 1.10 | Rigid distance и spring с локальными якорями, опциональным столкновением пары, чтением текущей длины, удалением и инвалидацией handle при уничтожении тела. 4096 на мир, живые сущности и OFF-экспорты; Редактор: одно соединение на объект, диалог выбора второго тела и параметров, сохранение, копирование и удаление, визуальная направляющая; F5/Game.exe создают joint после всех тел. SDK-19/20: C# читает живое соединение и длину, создаёт и разрывает временные/авторские связи в рантайме с непрозрачным world-local handle. Сохранённая сцена не меняется. |
| Геометрический запрос области Box2D | PHYS-2D / ABI 1.9 | Native overlap ориентированного прямоугольника, включая начальное перекрытие; узкая фаза, взаимные маски, опциональные сенсоры, исключение живой сущности, уникальный сортированный атомарный снимок до 4096 форм. SDK-18: IWorld.TryOverlapArea2D возвращает проверенные живые Entity в Span. VL-27: условие области с live-позой и углом сущности, полуразмерами, слоями/сенсорами, true/false, копированием и undo. Недоступность даёт диагностику. «Лаборатория области» демонстрирует повёрнутую область, HUD и яркость при перекрытии. |
| Запрос отрезка Box2D в графе | VL-26 | Условие двух текущих позиций, фильтр, опциональные сенсоры и true/false. Недоступный запрос не превращается в промах. Инспектор, undo/redo, переназначение UUID в копии, F5/Game.exe и общий отладчик. Шаблон «Лаборатория отрезка» демонстрирует геометрическое пересечение роботом видимой линии, HUD 0/1 и изменение яркости на отдельном физическом слое. |
| Шаблоны проектов | Стартовый экран | Выберите пустой проект, робота, экспедицию, «Камера и триггеры» или «Живой декор (C#)», «Живой декор (визуальный граф)»; в экспериментальной Box2D-сборке также «Лаборатория контактов», «Лаборатория отрезка», «Лаборатория области» и «Лаборатория маятника и пружины». В камерном примере две зоны меняют кадр и цель камеры на пути к маяку, горный слой и туман движутся с независимым параллаксом, туман появляется по графу таймера; а в примере декора четыре кристалла демонстрируют встроенные поведения; графовый шаблон даёт вращение, возвратно-поступательное движение и масштаб 180–240% из переменной по таймерам, чтение реальной координаты перед шагом, ветвление, три HUD-счётчика и сброс кнопкой/R. В лаборатории динамический робот прыгает и проходит через неблокирующую голубую зону: четыре счётчика HUD и яркость маяка/зоны обновляются независимыми событиями Box2D, граф и HUD редактируемы. Лаборатории отрезка и области визуально показывают пересечения динамического робота, HUD 0/1 и редактируемые геометрические условия. Лаборатория маятника и пружины демонстрирует две реальные связи Box2D и управление роботом; F8 показывает живые якоря и длины. Создаётся независимый проект, Examples остаются без изменений. |
| Игровые события | Редактор | Кнопка «Игровые события сцены…» в панели сцен: обзор триггеров, выбор и фокусировка объекта, предупреждения о цели/слоях, готовые пресеты с выбором направления портала. Undo удаляет созданный объект. |
| Архив сцен | Редактор | «Архив сцен…» обратимо переносит свободный вторичный файл в Scenes/Archive, граф остаётся под прежним UUID. Открытая, начальная и Main защищены; сохранённые/несохранённые порталы, узлы графа и шаблоны проверяются. Восстановление не заменяет файлы. Архив не участвует в F5, экспорте и аудите живых ресурсов. |
| Связи сцен | Редактор | «Связи сцен…» показывает прямые переходы порталов и графа, входящие и исходящие для открытого уровня, отключённые порталы и отсутствующие цели. Поиск и открытие источника; снимок текущих правок, не анализ достижимости. |
| Названия сцен | Редактор | В списке уровней отображаются имя, файл и звезда начальной сцены. Введите название и нажмите «Переименовать открытую»: Ctrl+Z/Y отменяют/повторяют, обычное сохранение обновляет имя без изменения файла, UUID, графа и порталов. |
| Начальная сцена проекта | Редактор | Выберите любой уровень в панели сцен и нажмите «Назначить начальной». Сохраняется только UUID в манифесте, исходный Main.forgeScene и файлы уровней/графов не переименовываются. При повторном открытии и экспорте используется этот уровень; F5 запускает открытую сцену. Диагностика сообщает об отсутствующем UUID. |
| Копирование сцены | Редактор | Выберите исходную сцену, введите новое имя, нажмите кнопку копирования справа от «+». Игрок, камера и родительские связи переназначаются, порталы сохраняют исходные цели, общие ресурсы не копируются. Неизвестные данные компонентов сохраняются без изменения. |
| Adventure | Игровой пример | Откройте Examples/Adventure/Project.forgeproj из обычного Windows-пакета, F5. Два уровня, здоровье, контрольная точка, портал, два кристалла и финиш; доступен экспорт. |
| Порталы | F5 / Game.exe | Создайте другую сцену и назначьте в ней игрока, затем на триггере выберите действие «Переход в другую сцену», целевую сцену и примените. Новый уровень стартует с собственными настройками и чистым состоянием. Повторный запуск после поражения начинается с текущего уровня или его контрольной точки. |
| Контрольные точки | F5 / Game.exe | Включите триггер и действие «Контрольная точка» в безопасной зоне. Сохраняются позиция входа и собранные предметы/аптечки. При поражении — повтор с точки, здоровье 100 и новый физический мир. SAVE-01: в Game.exe на паузе или после завершения доступно явное сохранение достигнутой точки и загрузка после повторного запуска; SAVE-02 — три независимых слота на проект, пустой/занятый статус и предупреждение о замене. SAVE-03 — авторское автосохранение по сценам в отдельный автослот, выключено по умолчанию. F5 остаётся без записей на диск. |
| Здоровье | F5 / Game.exe | Полоса здоровья и индикатор сбора обновляются из текущего игрового мира. Включите триггер, выберите «Урон при входе» или «Аптечка» и задайте 1–100 очков. Урон срабатывает на каждом входе, аптечка исчезает только после лечения. Здоровье начинается со 100; при нуле — поражение. В исходной сцене ничего не изменяется. |
| Игровые триггеры | F5 | Включите триггер и задайте действие. Финиш требует собрать все доступные по слоям предметы. Опасность завершает игру. Кнопка «Заново» сбрасывает прогресс. Пример Collect в пакете Box2D. |
| Камера 2D | [Настройка](Modules/Camera-2D.md) | Свободная зона, смещение, сглаживание, ограничение видимой области, пять форматов рамки и проверка кадра в F5 по F9. Помощник расчёта границ учитывает поворот коллайдеров и пути платформ. Граф управляет целью и масштабом, шаблон приближения связывает вход и выход из триггера. |
| Односторонняя опора | Box2D | Неподвижный горизонтальный прямоугольник. Проход снизу, приземление сверху. В режиме платформера при обычной гравитации вниз + пробел позволяет спрыгнуть. F8 — жёлтый контур. |
| Движущиеся платформы | Box2D | Включите режим платформы вместо триггера или динамического тела. Задайте смещение X/Y в мировых единицах и время до конечной точки (0,1–600 с, округление до тика 1/60 с). Путь повторяется туда и обратно с плавным разворотом. F8 показывает маршрут зелёным. Перенос персонажа зависит от трения. |
| Подписи F5 | Просмотр 2D | Для объектов без спрайта показано имя из сцены на исходном языке. При недоступном файле спрайта сохранено предупреждение. |
| Диагностика F8 | Просмотр 2D | Включите контуры, поставьте на паузу F7 и пройдите по кадрам F6. В сборке Box2D отображаются масса и скорость динамического игрока. В режиме платформера при ненулевой гравитации работают A/D, стрелки влево и вправо и пробел. В примере режим включён у робота. |
| Box2D в F5/F6 | Экспериментальная сборка Windows | В инспекторе включить «Динамическое тело (Box2D)» и применить. Обычные коллайдеры служат опорами. Гравитация 9,81 м/с² вниз, 50 единиц/м. Назначьте динамическое тело игроком для управления WASD и стрелками. Масса равна площади в м² × плотность. При нулевой гравитации доступно движение сверху. Статические триггеры проверяются по перемещению между обновлениями, вращение учитывается по конечному углу. В примере управляется робот с заблокированным вращением. Пробел даёт один импульс с неподвижной опоры в направлении против гравитации. При удержании прыжок не повторяется. Пресеты «Лёд», «Дерево» и «Резина» меняют черновик параметров, сохраните кнопкой применения. |
| Редактор масок | Готово | Кисть, многоугольник, заливка, прямоугольник и эллипс; маска объединения или пересечения всех кадров клипов. Выберите инструмент в списке. ЛКМ добавляет, ПКМ вырезает (в режиме многоугольника убирает вершину). |
| Физика 2D | Кинематический предпросмотр | Составные повёрнутые прямоугольники, непрерывная проверка движения, скольжение. Маска 16–128 клеток по стороне для всех кадров, пространственный индекс препятствий, ручное редактирование и генерация по прозрачности. Локальное смещение центра, 8 слоёв, двусторонняя фильтрация, триггеры с событиями входа/выхода в журнале F5. Отдельный opt-in native Box2D-адаптер поддерживает динамические и кинематические тела, массу, гравитацию, импульсы и составные формы. ABI 1.5 связывает тела с ECS; fixed step и F6 публикуют позицию/угол до PhysicsSync. ABI 1.6 читает уникальные контакты native backend, SDK доступен в F5; VL-24 сравнивает выбранные пары после каждого fixed tick и F6, ABI 1.7 и SDK-15 читают сенсорные снимки Box2D; SDK-16/VL-25 добавляют вход/выход без замены legacy-триггеров; полная native очередь событий впереди. |
| Слои | Редактор | Перемещение групп, меню правой кнопки, временное скрытие и закрепление. Сброс через «Слои» или при смене сцены. |
| Сцена | Буфер объектов | Копирование и вырезание между сценами одного проекта с новыми UUID. Отмена отдельно в каждой сцене. Настройки камеры и игрока не переносятся. Буфер очищается при смене проекта. |
| Отображение спрайта | RENDER-2D | Инспектор: непрозрачность, параллакс по двум осям и слой отрисовки −1000…1000 (больше — выше), отмена/сброс. Выбор и пипетка соблюдают слои, равные значения сохраняют порядок сцены. Опциональный компонент v1/v2 сохраняется, копируется и экспортируется как часть сцены; F5 и Game.exe, включая native GPU preview, используют общий расчёт. Мировой трансформ и физика не меняются. Редактор показывает альфу, положение объекта для редактирования остаётся исходным. |
| Спрайты | Заполнение и кисть по сетке | Два угла для прямоугольника или свободный мазок ЛКМ; до 256 отдельных спрайтов за действие, пропущенные между событиями указателя клетки соединяются автоматически. Контур, число клеток, масштаб в размер клетки, отсутствие повторов той же картинки, опциональные статические коллайдеры, групповое выделение и undo/redo. Переполнение отменяет весь мазок. Ластик выбранного ресурса удаляет не более одного простого спрайта в клетке, с защищёнными ссылками графа, игроком/камерой, иерархией и изменёнными коллайдерами; файлы не удаляет. Для отдельного фона доступен TileMap-01. |
| TileMap-01 | Разреженная фоновая карта 2D | Одна карта на сцену: 8–256 мировых единиц на клетку, до 16384 занятых клеток; чанки 16×16, включая отрицательные координаты, отсечение по камере. ЛКМ/ПКМ, страничная навигация, undo/redo мазка, единый undo/redo сцены, сохранение, аудит ресурсов, F5 и Game.exe. Тайлы не являются ECS-сущностями; несколько слоёв, атласы и коллизии ещё не реализованы. |
| Сцена | Рамка и сетка | Протянуть мышью от свободного места, Ctrl добавляет объекты, Esc отменяет. Стрелки работают в фокусе сцены. Шаг 4/8/16/32/64, привязка и видимость сохраняются в настройках редактора. При отдалении часть линий скрывается. |
| Группы | Правка | Ctrl+A учитывает фильтр, Ctrl+D сохраняет порядок слоёв и связи внутри группы. Выравнивание по первому слою и распределение между крайними центрами отменяются одним шагом. |
| Редактор | Панели | Изменение ширины иерархии и инспектора, высоты вывода. Сброс в настройках. |
| Диагностика GPU | Подтверждено пользователем 24 декабря 2026 | Диагностический запуск на RTX 3080 прошёл успешно. Проверка других устройств остаётся открытой. |
| Native Core / Platform / EngineHost | Реализованная основа | Core runtime, транзакции и recovery, Windows/Linux sandbox filesystem, durable journal, EngineHost и static ModuleManager |
| ECS | Реализованная основа | UUID-backed entities, archetypes/chunks, component registry, queries, command buffer, sequential scheduler, fixed-step runner, lifecycle и snapshots/serialization |
| Native ABI | Рабочий поднабор 1.10 | Shared DLL/.so; Digital input ABI added alongside Forge_DrawSprites, including Engine/World/Entity lifecycle, fixed-step update, pause/step, Transform2D/Sprite2D read/write, managed interop, renderer lifecycle/frame diagnostics and RGBA8 texture upload/release |
| Поиск в иерархии | Реализовано, CI PR №19 пройден | Фильтрация по имени, счётчик совпадений, сброс скрытого выделения; данные сцены не меняются. |
| Несколько сцен | Реализовано, CI PR №21 пройден | Создание, открытие, независимое сохранение и F5 активной сцены; Main остаётся начальной. |
| Правка сцены | Реализовано | 100 шагов отмены и повтора, дублирование выделенного объекта, восстановление выделения. История не сохраняется между сеансами. |
| Групповое выделение | SCENE-08 на проверке CI | Ctrl-выделение в viewport и иерархии, перенос выбранной группы с сохранением расстояний, общая привязка и bounds, групповое удаление, отмена/повтор с восстановлением UUID. |
| Порядок объектов | Реализовано | Передний план вверху списка, изменение порядка с отменой и сохранением, запуск только активных объектов в F5. |
| Диагностика GPU | Отдельная сборка | Кнопка стартового экрана запускает проверочную сцену с тремя логотипами через Direct3D 11. |
| Оформление | Обновлено | Общая тёмная тема, навигация стартового экрана, карточки проектов и инспектора. |
| Desktop Editor | Первый рабочий вертикальный срез | Avalonia app, welcome screen, project create/open/save, recent projects, scene hierarchy, selection, rename/delete, inspector и 2D viewport |
| Asset workflow | Реализовано, CI PR №20 пройден | PNG/JPEG import в Assets/Sprites, path validation, sprite component и отображение импортированных изображений; список спрайтов, назначение и снятие ссылки без удаления файла |
| Управление игрой | Реализовано | Кнопки в окне игры, F7, F6, Shift+F5, освобождение сессии при закрытии окна. |
| Runtime preview | Рабочий прототип | Run/Pause/Resume/Stop, native ECS World и отдельное окно, отображающее native Transform2D/Sprite2D snapshots |
| Инструменты сцены | Реализовано | Перемещение, вращение и пропорциональный масштаб с привязкой по Shift, отмена жеста по Esc. |
| 2D camera | CAMERA-01 реализовано, CI PR №30 пройден | Цель и масштаб сохраняются отдельно для сцены; F5 центрируется по текущему ECS transform, доступен свободный режим. Это preview camera, не универсальная Camera ECS component. |
| Viewport navigation | Реализовано | Zoom around cursor, middle-button pan, Fit All, camera-aware grid, transformed hit testing и screen-to-world dragging |
| Localization / UX | Реализовано в базовом объёме | Русский язык по умолчанию, English switch, project launcher, contrast fixes, inspector scrolling, keyboard shortcuts |
| Renderer backend | Native diagnostic vertical slice implemented | Backend-neutral Renderer facade, bgfx device/swap-chain/frame foundation, ABI 1.2 lifecycle calls and optional Windows NativeControlHost child-HWND diagnostic viewport; native device/swap-chain/frame/resize/teardown and texture lifecycle/recreation smoke passes on Windows D3D11 and Linux OpenGL 4.3; opaque RGBA8 GPU texture create/destroy API, bounded upload and process-unique handle IDs are implemented; C++ SpriteBatch, embedded shaders and Linux X11 pixel checks passed. Diagnostic editor now submits ECS sprites through ABI 1.3 |
| Input | Игровой ввод ABI 1.4 | PR №23 прошёл CI. В предпросмотре активный выделенный объект получает WASD и стрелки. Назначение игрока и скорость сохраняются в сцене. INPUT-04 слит после успешного CI PR №27: четыре независимые клавиши по сценам, постоянные стрелки, сброс, undo/redo и реальные HID usage; универсальная action map ещё впереди. |
| Шаблоны объектов | Реализовано, CI PR №28 пройден | Сохранение отдельного 2D-объекта в Prefabs/*.forgePrefab и вставка независимой копии в любую сцену с новым UUID и undo/redo; связанные экземпляры, иерархии и overrides ещё не реализованы. |
| Animation | ANIM-08: библиотека клипов и переход покой/движение | Последовательность PNG/JPEG кадров в инспекторе, FPS 1–60, цикл или остановка на последнем кадре, сохранение/undo, воспроизведение через native Sprite2D в F5. CI PR №33 пройден (ANIM-03): порядок кадров и режим движения. До 16 именованных клипов на объект, UUID/начальный клип, отдельный клип фактического движения игрока, выбор клипа и события движения в графе; пауза, продолжение, перезапуск. Предпросмотр выбранного клипа без F5 с паузой, шагом и сбросом; туда-обратно и обратное направление, включая одноразовое завершение на стартовом кадре; совместимость v1/v2. Полноценный Animation runtime, atlas/skeleton/blending ещё впереди. |
| Библиотека спрайтов | ASSET-05 | Пипетка → кисть: выбор отображаемого спрайта с видимого объекта, даже при скрывающем фильтре. Основной спрайт всей группы назначается одним undo/redo, трансформы и клипы сохраняются. Пакетный импорт до 128 PNG/JPEG (32 МБ на изображение, 512 МБ за выбор), проверка содержимого, уникальные имена без перезаписи, отчёт пропущенных, импорт не изменяет сцену. Предпросмотр под курсором, серия по Ctrl, отдельная отмена каждого объекта.  Поиск по имени, предпросмотр выбранного ресурса с размерами, обновление изменённых PNG/JPEG, создание отдельного объекта в точке щелчка с Shift-сеткой и undo/redo. |
| Sprite sheet | ANIM-02 реализовано, CI PR №32 пройден | Нарезка равномерной сетки в PNG-кадры и добавление в клип. Runtime UV atlas остаётся отдельной задачей. |
| Physics / Audio | Начат native Physics 2D | Отдельный Box2D-адаптер с закреплёнными исходниками, opt-in сборкой и контрактом. ABI 1.5 ECS sync, 1.6 snapshot контактов и 1.7 snapshot сенсоров и 1.8 запрос отрезка, 1.9 запрос области и 1.10 соединения расстояния реализованы; native события и развитие managed/editor продолжаются; AUD-01 добавляет валидатор и каталог WAV PCM16, AUD-02 добавляет отдельный экспериментальный native backend; AUD-03 добавляет предпрослушивание WAV в экспериментальном редакторе; AUD-04 добавляет воспроизведение/остановку WAV из графа, паузу и экспорт ссылок в Game.exe; AUD-05 добавляет повтор и изменение громкости без перезапуска; реальные устройства, пространственный звук и микшер впереди. |
| 2D-пример | DEMO-01 реализовано, CI PR №31 пройден | Готовый проект с анимированным роботом, маяками, шаблоном и камерой; открывается из Examples обычного Windows-пакета. |
| Packaging | Базовая сборка | Windows self-contained x64 package создаётся CI; Linux build проверяет native modules и editor |

**Важное разграничение:** Avalonia 2D остаётся основным и резервным Runtime Preview. На Windows отдельный GPU Diagnostics режим может использовать bgfx через child HWND, если Editor собран с `-EnableNativeRenderer`; он показывает только нативный диагностический overlay (backend и число ECS entities), а не игровые спрайты. Native device/swap-chain creation, frame submission, resize and teardown now pass in CI on Windows 2022 (D3D11) and Ubuntu 24.04 (OpenGL 4.3 under Xvfb/Mesa software rendering). Linux X11 pixel readback verified FF0000, 7F0080 and 151E28. Diagnostic startup on RTX 3080 was confirmed by the user; physical performance and further devices remain unverified.

## 2. Завершено в документационной фазе

- [x] TDD 1.2 подготовлен как общий архитектурный baseline.
- [x] Architecture, Native Core, Managed Runtime, Renderer, Physics, ECS specifications созданы.
- [x] Scene/Data Formats, Asset Pipeline, Visual Logic specifications созданы.
- [x] Plugin SDK, AI Agent Protocol, Project Intelligence specifications созданы.
- [x] UX, Testing, Security, Build specifications созданы.
- [x] Audio, Input, In-Game UI specifications добавлены.
- [x] Native ABI и IPC protocol specifications добавлены.
- [x] Coordinate system and units document добавлен.
- [x] JSON Schema для project, scene, prefab, graph, IPC envelope/error/common payloads/command arguments/command results и module registry добавлены.
- [x] Dependency inventory и supply-chain review policy добавлены.
- [x] Migration Test Matrix Draft 0.1 добавлена: определены 17 сценариев, fixture evidence и release gates; конкретные legacy migrations и executable tests не заявляются.
- [x] Semantic Validation Catalog defines 10 rule IDs; maintained schema/semantic/dependency validator is implemented at tools/validation/validate_schemas.py and runs in CI. Engine Host/runtime integration remains pending.
- [x] Owner Decisions Register создан.
- [x] Cross-document audit report создан и дополнен.
- [x] Главный README связан с TDD, аудитом и owner decisions.
- [x] Добавлен CHANGELOG с историей документационных изменений и фактическими проверками.

**Важно:** «создано» означает, что документ находится в репозитории. Это не означает, что все его положения прошли технический эксперимент или окончательное утверждение.

## 3. Текущая работа

**Текущий workstream:** превратить первый редакторский вертикальный срез в удобную рабочую среду и подготовить следующий крупный runtime-модуль без расширения тестовой инфраструктуры ради самой инфраструктуры.

В последнем этапе добавлена навигация 2D viewport: масштабирование колёсиком вокруг курсора, перемещение средней кнопкой мыши, Fit All, динамическая сетка с осями координат, корректный hit testing с учётом поворота/масштаба и перевод перемещения мыши обратно в мировые координаты. Добавлены горячие клавиши Ctrl+S, Ctrl+O, Ctrl+N, F, Delete и Escape.

**Следующий продуктовый приоритет:** развитие физики 2D, событий контактов и инструментов настройки. Пользователь подтвердил диагностический запуск GPU на RTX 3080; обычные сборки по-прежнему не включают bgfx, opt-in dependency остаётся под security review из-за unsigned CMake wrapper.

- [x] Определить различия Subsystem / Module / Assembly / Plugin.
- [x] Создать реестр модулей и матрицу контрактов.
- [x] Добавить отдельные Platform, Resource Management, Animation и Serialization specifications.
- [x] Добавить явные lifecycle/ownership/performance/error/test addenda для модулей.
- [x] Опубликовать machine-readable registry 22 модулей и JSON Schema.
- [x] Выполнить одноразовую статическую проверку: уникальность ID, разрешение внутренних dependencies, корректность execution modes, отсутствие cross-boundary in-process edges и cycles.
- [x] Проверить существование всех 21 уникального specification path из module registry.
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
- [x] Уточнить Managed Game SDK proposal: persistent EntityId vs runtime handle, typed query lifetime, component access semantics and animation service/controller separation.
- [x] Зафиксировать решение владельца: Entity/Behaviour — основной C# API; advanced ECS — профессиональный уровень поверх той же ECS.
- [x] Обновить Managed Game SDK до Draft 0.2: добавить утверждённое направление, advanced system API proposal, уточнения query lifetime, deferred structural changes и lifecycle callback order.
- [x] Назначить Editor-side Build Supervisor единственным issuer для ProcessGrantId; worker/AI/model не могут выпускать или расширять grants.
- [x] Уточнить Native ABI UUID representation, component input byte length, SaveScene path restrictions and world update/step semantics.
- [x] Согласовать process topology и IPC/security boundaries для Asset Worker, AI Worker/Tool Broker и runtime Plugin Host.
- [x] Создать логическую Module API Contract Matrix для всех 22 модулей с публичными поверхностями, операциями и ownership; exact signatures остаются открытыми.
- [x] Создать отдельную Scene Module Specification; Scene Data Formats больше не используются как единственный паспорт Scene module.
- [x] Добавить Build Worker → Asset Worker IPC dependency и расположить asset cook после запуска headless Engine Host/Resource Manager.
- [x] Уточнить Visual Logic Graph schema: функции, события, параметры и exposed parameters; определить offline `$ref` and format-assertion requirements.
- [x] Создать machine-readable schema fixture set: 163 structural/semantic cases, including 62 IPC command-result fixtures, 2 accepted-operation metadata fixtures and 9 additional semantic/dependency fixtures.
- [x] Статически и authoritative Draft 2020-12 проверить все 12 JSON Schema files: 12 unique `$id`, 102 resolvable offline `$ref` and all fixture schema paths.
- [x] Выполнить authoritative Draft 2020-12 validation: 12/12 schemas pass metaschema checks; 102/102 refs resolve; 97 positive fixtures accepted, 54 negative fixtures rejected and 12 semantic fixtures accepted at schema layer; all 163 schema-stage expectations match. Maintained semantic validation rejects all twelve semantic-negative fixtures; Windows CI run #165 passed.
- [x] Ужесточить Module Registry schema для canonical IDs/SemVer и описать safe repository-relative specification path checks.
- [x] Добавить module passport metadata в registry: stable ID, contract version, status, kind, execution boundary, explicit process_role, dependencies, external contracts and specification path.
- [x] Исправить over-escaped regular expressions в Module Registry JSON Schema; positive/negative smoke checks для canonical module IDs и SemVer patterns passed.
- [x] Развести Build Worker и Asset Worker по явным process_role, поскольку одинаковый `worker_process` не определял, что это разные процессы.
- [x] Обновить Module System, Registry and API Contract Matrix: `in_process` допустим только для reusable library или одинакового process_role; между разными process_role обязателен IPC.
- [x] Проверить и согласовать Build Worker → Platform.Host dependency и process execution contract в TDD, Architecture, Module Registry, Platform, Build и Security.
- [x] Согласовать основной C# SDK direction в Managed Game SDK, Managed Runtime, TDD, docs index, Changelog и Owner Decisions Register.
- [x] Синхронизировать точный Behaviour callback order между Managed Game SDK и Managed Runtime.
- [x] Зафиксировать устранение DOC-03 finding AUD-044: primary SDK direction, advanced ECS system lifecycle/access declarations and Behaviour teardown semantics aligned across documents.
- [x] Согласовать IPC Protocol schema inventory с фактически опубликованными common payload и command argument schemas; убрать устаревшее утверждение, что common message payload schemas ещё предстоит создать.
- [x] Согласовать Native ABI overview с точными сигнатурами Function Catalog: diagnostic UUID, update result, async scene operations, nullable entity UUID и component buffer sizing.
- [x] Повторно проверить все 12 schema files: 12 unique $id and 102 resolvable offline $ref; fixture manifest contains 163 unique IDs, all schema paths and schema_ref fragments resolve.
- [x] Сверить Module API Contract Matrix с машинно-читаемым registry: все 22 module IDs совпадают, отсутствуют пропуски/лишние строки.
- [x] Сверить Native ABI Function Catalog с ABI overview: все 24 экспортируемые функции перечислены в обоих документах.
- [x] Сверить IPC command namespace, policy matrix и schema mapping: все 31 command имеют policy row и argument schema mapping; 19 common payload definitions присутствуют.
- [x] Завершить финальный sweep согласованности терминов, API names, ошибок, versioning и lifecycle между документами; актуальные статусы синхронизированы, исторические snapshots сохранены (AUD-066/AUD-068/AUD-073/AUD-075).
- [x] Подключить постоянные module-registry и third-party dependency manifest validators, включая dependency-cycle checks, к Windows CI.
- [x] Запустить все 163 fixtures: 97 schema-pass, 54 schema-fail and 12 semantic-negative; 12/12 schemas, 102/102 refs, format assertions and all named semantic rejections pass in Windows CI run #165.
- [x] Заменить временный semantic smoke-check поддерживаемым validator: все 12 semantic-negative fixtures отклоняются ожидаемыми rule IDs; текущий module registry и third-party manifest проходят семантические проверки в CI.
- [x] Свести открытые вопросы в единый блокер-лист с приоритетами и владельцами (раздел 4.1).
- [x] Подготовить единый пакет TDD 1.2 для owner review: docs/TDD/TDD-1.2-Approval-Package.md.

## 4. Следующие workstreams

| ID | Работа | Приоритет | Условие начала |
|---|---|---:|---|
| DOC-03 | Полный cross-document audit и устранение противоречий | Completed | 21 unique module specification paths reviewed; 22/22 registry/matrix IDs match; Native ABI 35/35 declarations match; IPC policy/argument/result mappings match 31/31; 47 docs files have no duplicate headings; 39 relative links resolve; active validation and owner-decision statuses reconciled. Exact API signature freeze remains in DOC-05. |
| DOC-04 | Semantic validator and migration test coverage | P0 | Maintained offline schema/semantic/dependency validator and Windows CI integration are complete (run #165). Migration compatibility, upgrade/recovery and unknown-field-preservation execution tests remain release gates for the data-format milestones. |
| DOC-05 | Module passports and API contract matrix | P0 | Documentation baseline complete: 22/22 registry/matrix rows; all 21 unique specification paths exist; Native ABI 35/35 functions catalogued; IPC 31/31 argument + 31/31 result schemas mapped; Managed SDK/ECS surfaces and lifetime rules documented; OD-008 approved. Exact signatures remain Draft proposals and are frozen/tested per implementation milestone after owner authorization, before stable SDK release. |
| M1 | Build and validation infrastructure | CI verified / owner check pending | Windows CI run #165 passed native/managed smoke tests, 12 schemas, 102 offline refs, 163 fixtures, ten validator tests and both build-manifest/artifact integrity checks. A clean local Windows 11 build remains an owner-machine gate; release signing is deferred. |
| OWNER-01 | Решение по лицензии репозитория | P1 | До публичного релиза/внешнего вклада |
| OWNER-02 | Коммерческая модель | P1 | До публичного объявления продукта |
| SPIKE-01 | Native hostfxr lifecycle and ABI proof | P1 | После M1; до production Engine Host integration |
| SPIKE-02 | Avalonia viewport embedding proof | P1 | До milestone первого Editor viewport |
| SPIKE-03 | bgfx/shader toolchain clean build | P1 | До milestone Renderer integration |
| SPIKE-04 | Box2D/Jolt adapter scheduling proof | P1 | До physics backend integration milestones |
| M1-OWNER | Local Windows 11 clean build | P0 | Run the documented doctor/build commands on the owner's Windows 11 machine before declaring M1 fully closed. |
| M2 | Native Core and Platform foundation | P0 | In progress; first slice passed Windows CI run #210. |
| IMPL-01 | Build infrastructure and CI | P0 | Authorized; M1 CI verified and M2 implementation underway |


## 4.1. Consolidated blocker summary

| Priority | Blocker | Current state / release condition |
|---|---|---|
| P0 | DOC-04 semantic and migration validation | Maintained schema, semantic and dependency validators run in Windows CI. Ten semantic rule IDs are implemented and covered by 12 negative fixtures and ten unit tests. Executable migration compatibility, upgrade, failure-recovery and unknown-field-preservation tests remain required before the relevant stable release; the migration matrix defines 17 scenario classes without inventing legacy versions. |
| P0 | DOC-05 exact API contract freeze | Logical public surfaces are documented; exact per-module signatures, generated headers and contract tests are frozen/validated after implementation authorization and before stable packages. |
| P0 | DOC-06 owner approval | Closed: TDD 1.2 documentation approval (OD-009) and separate implementation authorization (OD-010) were both explicitly received on 21 December 2026. |
| P1 | Platform/technology proof points | hostfxr lifecycle, Avalonia viewport embedding, bgfx/shader toolchain, Box2D/Jolt scheduling and OS-level plugin/process sandbox enforcement are validated only after authorization and before dependent production milestones. |
| Owner | OD-001 source license | Owner decision required before first public release or external contribution. Until then, no license is inferred or added. |
| Owner | OD-002 product/revenue model | Owner decision required before public product/commercial announcement. Current local-first AI suggestion remains a proposal, not an approved business model. |


## 5. Технические вопросы, требующие прототипа

Это ещё не проверенные интеграционные вопросы. Они запланированы как ограниченные proof-of-concept задачи в соответствующих milestones; текущая реализация M1 не предполагает, что эти backend уже интегрированы:

- .NET hostfxr lifecycle, native/managed ownership, callback lifetime.
- Native viewport embedding inside Avalonia editor.
- bgfx initialization, shader compiler compatibility and packaging.
- Box2D and Jolt integration with Forge Job System.
- Platform sandbox requirements matrix is documented; actual OS enforcement and per-platform security tests remain unverified.
- Hot Reload and safe unloading of game assemblies.
- Desktop-to-web runtime portability.

Для каждого proof-of-concept будут отдельная цель, минимальный scope, тестовый сценарий, критерий успеха и решение продолжать/изменить архитектуру.

## 6. Продуктовые решения владельца

Открытые решения, не блокирующие внутреннюю реализацию M1, но обязательные до публичного релиза/коммерческого объявления:
- OD-001: лицензия исходного кода — требуется до первого публичного релиза или внешнего вклада.
- OD-002: коммерческая модель — требуется до публичного объявления продукта или коммерческих условий.

Принятые и отложенные решения:
- OD-008: Entity/Behaviour утверждён как основной C# Game SDK API, advanced ECS — профессиональный уровень. Технические сигнатуры остаются Draft до API freeze перед первым стабильным SDK.
- OD-003–OD-007 зафиксированы как текущие baseline/recommendations; пересмотр — в указанные в Owner Decisions Register продуктовые этапы.

## 7. Правила обновления этого файла

- Обновлять при завершении/начале каждого workstream.
- Не ставить Done без commit и проверяемого результата.
- Для тестов указывать Passed / Failed / Not Run, а не общую фразу «проверено».
- Отдельно указывать, если результат основан только на чтении документации.
- Не удалять старые записи из Work Log; исправления добавлять новой записью.
- Перед передачей работы пользователю указывать готовое, текущее, следующее и блокеры.

## 8. Work Log

### 2026-12-21 — DOC-03 (continued: final static registry checks)
- Обновлён общий schema inventory после добавления command-argument contracts: 10 Draft 2020-12 schema files, 10 unique `$id`, 100 resolvable local/relative `$ref`; 152 fixture IDs (147 structural, 5 semantic). The 62 IPC result and 2 accepted-response fixtures received additional lightweight structural smoke-checks in this iteration; authoritative validation of all fixtures remains pending.
- Добавлены `ipc-command-arguments.schema.json` и `ipc-command-results.schema.json`, каждый содержит 31 command-specific definition. Fixture manifest now contains 152 cases: 95 schema-pass, 52 schema-fail, 5 semantic-fail.
- Повторный lightweight subset/semantic smoke-check: все 83 structural expectations и 5 semantic rules совпали, 0 mismatches; authoritative Draft 2020-12 engine validation всё ещё pending.
- В `ipc-envelope.schema.json` добавлен canonical `message_type` pattern; добавлен negative fixture `ipc-envelope.invalid.message-type`. Итоговый набор: 52 cases (32 pass, 15 structural fail, 5 semantic fail); lightweight checks совпали со всеми 52 ожиданиями без mismatch.
- IPC Message Catalog дополнен command registration matrix для 31 command: owner, policy tier/capability, idempotency, timeout and confirmation default. Открытыми остаются command-specific arguments/results schemas, production quotas and platform security tests.
- Полный текущий `module-registry.json` (22 modules) прошёл lightweight schema-subset validation по `module-registry.schema.json`: 0 mismatches; это дополняет graph/process-role checks, но не заменяет официальный Draft 2020-12 validator.
- Добавлен `ipc-message-payloads.schema.json` с 19 общими `$defs` для handshake, request/response, events, operations and transfers; fixture manifest расширен до 51 cases (32 positive, 14 structural-negative, 5 semantic-negative).
- Lightweight subset smoke-check прогнал 83 structural fixtures (63 pass/20 fail) and 5 semantic fixtures all matched expected outcomes, 0 mismatches. This is not an official Draft 2020-12 engine; authoritative validator remains open.
- Обновлена schema inventory: 8 Draft 2020-12 schemas, 8 unique `$id`, 14 local/relative `$ref` targets.
- Fixture manifest расширен до 20 уникальных cases: добавлен positive case для `unsupported_message`; распределение теперь 8 schema-pass, 7 schema-fail, 5 semantic-fail. Выполнение Draft 2020-12 validator по-прежнему Not Run.
- Создан IPC Message Catalog Draft 0.1.0: canonical session/request/response/operation/transfer message taxonomy and initial command namespace. `sender_id` связан с `process_role:process_instance_uuid` и проверяется через trusted launch descriptor; schema and fixtures updated, `unsupported_message` added.
- Создан `docs/API/Native-ABI-Function-Catalog.md`: proposed exported signatures, fixed numeric ForgeResult values, structs, operation polling/cancellation, buffer ownership and per-function thread/concurrency baseline. Native Core and Native ABI post-shutdown allowlists синхронизированы; каталог остаётся Draft до ABI review.
- Headless Engine Host launch для build/test теперь явно привязан к verified runtime manifest и ProcessGrantId от Editor-side Build Supervisor; Build Worker не может подменить executable path или расширить grant.
- Согласованы Native Core и Native ABI: thread affinity (`AnyThread`/`EngineThread`/`SimulationThread`/`RenderThread`) отделена от concurrency guarantees (`ThreadSafe`/`SerializedByEngine`/`WorldLocked`).
- Project Intelligence получил явную in-process dependency на Core для Commands/Transactions; его паспорт дополнен ownership, analyzer isolation и stable error/recovery categories. Registry dependency matrix синхронизирована.
- Добавлен `forge.engine.host` как самостоятельный process-host module; Editor и Build Worker получили явные IPC dependencies на Engine Host, Editor — на Project Intelligence (in-process), AI Worker, Build Worker и Plugin Host (IPC). Engine Host также координирует Asset Worker по IPC.
- Module registry/API matrix теперь содержат 22 модуля и 21 уникальный module specification path; process-role semantic validation повторно выполнена после добавления Engine Host.
- Повторная одноразовая semantic validation после добавления process_role: 22 modules, 22 unique IDs, canonical ID/SemVer patterns pass, 0 missing dependencies, 0 invalid process-role/dependency-mode edges, 0 cycles; 21 unique module specification paths.
- Все 7 JSON Schema файлов корректно разбираются как JSON и декларируют Draft 2020-12; `$id` уникальны; 14 локальных/относительных `$ref` разрешаются; fixture manifest содержит 51 уникальный case: 32 schema-pass, 14 schema-fail, 5 semantic-fail. Полный JSON Schema engine execution остаётся Not Run.

### 2026-12-21 — DOC-03 (continued: module passport completion)
- UX Specification отделена от поведения Editor process: создана `docs/Modules/Editor-Specification.md` с lifecycle, ownership, logical API, commands/transactions, Build Supervisor, security, diagnostics, performance, tests and acceptance.
- Module registry `forge.editor` теперь указывает на Editor Module Specification; docs index and contract matrix обновлены.
- Добавлены явные стабильные error/recovery models для Animation, Plugin Host и Build Worker; UX already defines diagnostics presentation, Editor module defines editor-specific error categories.

### 2026-12-21 — DOC-03 (continued: schema/process-role audit)
- Найдена ошибка в `module-registry.schema.json`: patterns для module ID и SemVer содержали лишний уровень escaping. Исправлено; JS RegExp smoke checks подтвердили принятие `forge.core`, `0.1.0`, `1.2.3` и отклонение неканонических примеров. Это не заменяет JSON Schema engine validation.
- Статический анализ обнаружил, что `execution_boundary: worker_process` не различает Build Worker, Asset Worker, AI Worker и Plugin Host. Добавлен обязательный `process_role` в registry и schema; Build Worker и Asset Worker теперь явно разные процессы.
- Уточнены dependency-mode invariants в Module System, Registry Contract Matrix и Module API Contract Matrix. Повторный graph validation выполнен после обновления реестра; результаты записаны в audit report.

### 2026-12-21 — DOC-03
- Добавлена отдельная Scene Module Specification; registry path для forge.scene переключён с data-format document на module behavior contract, Data Formats сохранены как отдельная спецификация.
- Managed Game SDK Draft уточнён по persistent EntityId/runtime Entity, typed disposable query, component operation semantics and IAnimationService/Controller boundary.
- Добавлена Draft 0.1 Managed Game SDK Specification; выявлен owner-facing выбор основного C# API style, OD-008 создан с рекомендацией Entity/Behaviour facade + advanced ECS API.
- Создана `Module-API-Contract-Matrix.md`: 21 модуль, logical public surface, primary operations and ownership; exact signatures намеренно не объявлены frozen.
- Cross-check обнаружил дублирующую ссылку на module registry и ошибочную классификацию `module-registry.schema.json` как DataFormats schema; docs index исправлен.
- Повторно просмотрены module registry, contract matrix, Plugin SDK, AI Agent Protocol, Project Intelligence, Build, IPC и Native ABI: process boundaries и внешние контракты сопоставлены; на тот момент в проверенных участках несогласованности не обнаружены.
- Полная JSON Schema Draft 2020-12 validation не запускалась; задача остаётся открытой.
- Обнаружены повторно вставленные дублирующие секции в Serialization, Animation, Input и Visual Logic; повторные копии удалены, оригинальные контракты сохранены.
- В TDD добавлен раздел 29 с обязательными критериями завершения документации и отдельным approval gate перед реализацией.
- Build Worker получил Platform.Host IProcessService contract и явную зависимость на Platform.Host.
- Native ABI ForgeBuffer получил buffer_token; согласованы thread-local diagnostics and canonical ABI names; добавлены ForgeUuid, payload length, SaveScene path rules and world stepping semantics.
- Добавлены Asset Worker, AI Worker → Project Intelligence/Tool Broker и Engine Host ↔ Plugin Host IPC paths; Build Worker → Asset Worker dependency and asset-cook ordering согласованы.
- Visual Logic schema contract расширен GraphFunction/GraphEvent/GraphParameter/ExposedParameter; добавлены offline `$ref` resolution, format assertion and semantic validation requirements.
- Создан `tests/Contract/SchemaFixtures/fixtures.json`: 19 тест-кейсов (7 positive, 7 structural-negative, 5 semantic-negative); выполнение validator ещё не запускалось.
- Module Registry schema patterns tightened for canonical dot-separated IDs and SemVer; safe relative specification paths defined as semantic validation.
- Добавлен AI Tool Catalog с permission tier, side effects and execution boundaries; build.run/test.run выделены в Execute и требуют host authorization.
- ProcessGrantId lifecycle, grant issuer (Editor-side Build Supervisor), expiry/revocation and descendant containment описаны в Platform/Build/Security.
- Статическая проверка подтвердила: все 8 schema JSON parse, все `$id` уникальны, все `$ref` разрешаются через локальные schema files; fixture set содержит 19 корректно разобранных cases и все schema paths существуют. Полная Draft 2020-12 validation не запускалась.
- Историческая проверка до добавления Engine Host: 21 module ID. Актуальная проверка после добавления Engine Host: 22 modules, 22 unique IDs, 21 unique specification paths, 0 unresolved dependencies, 0 invalid dependency modes and 0 cycles.
- Выполнен repository-wide duplicate heading/long-paragraph scan по 30 основным документам: повторных заголовков и длинных дублирующихся параграфов не обнаружено. Ранее отмеченная незавершённость полного scan закрыта.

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
- Исторический snapshot DOC-02: 46 файлов, 8 JSON, 21 module ID и 20 specification paths на тот момент. Он не описывает текущий состав репозитория.


### 2026-12-21 — DOC-03 (current registry reconciliation)
- Повторно прочитан актуальный machine-readable registry непосредственно из GitHub: 22 entries, 22 unique module IDs, 21 unique specification paths (shared Platform specification is intentional).
- Повторный graph check: 0 duplicate IDs, 0 unresolved dependencies, 0 invalid process-role/dependency-mode edges, 0 cycles.
- Matrix table содержит 22 module rows. Старые записи о 21 module ID сохранены только как исторические snapshots до добавления Engine Host.
- Проверка выполнена как одноразовый анализ актуального JSON; постоянный validator/CI и full Draft 2020-12 execution остаются pending.

### 2026-12-21 — DOC-03 (IPC schema inventory reconciliation)
- IPC protocol section 12 now lists the 19 common payload definitions, 31 command argument definitions and 9 shared primitive definitions (40 total definitions in the argument schema).
- Explicitly distinguished common response-envelope validation from command-specific result validation; result schemas remain an open protocol-freeze blocker.
- Updated audit as AUD-045. Full Draft 2020-12 validator and all-fixture execution remain pending.

### 2026-12-21 — DOC-03 (Native ABI signature reconciliation)
- Aligned Native ABI Specification overview with Function Catalog ABI 1.0 for diagnostic UUID output, ForgeUpdateResult, asynchronous scene operation IDs, nullable entity UUID input and explicit component buffer sizes.
- Function Catalog remains the proposed exact-signature inventory; no header/code generated and no ABI tests claimed. Audit finding AUD-046 recorded.

### 2026-12-21 — DOC-04 (schema reference and fixture integrity recheck)
- Read all 9 JSON Schema files from the repository and confirmed valid JSON parsing, 9 unique $id values and 66 resolvable local/relative $ref targets.
- Re-read fixture manifest: 88 unique fixture IDs; 63 schema-pass, 20 schema-fail and 5 semantic-fail expectations; every fixture schema path and schema_ref fragment resolves.
- This confirms file/reference/manifest integrity only. No authoritative JSON Schema Draft 2020-12 validator was executed, and fixture pass/fail behavior is not certified by a schema engine.

### 2026-12-21 — DOC-03 (API inventory cross-check)
- Compared machine-readable registry and Module API Contract Matrix: 22/22 module IDs match, with no missing or extra rows.
- Compared Native ABI Function Catalog with Native ABI overview: all 24 exported function names are represented in both documents.
- Compared IPC command namespace, policy matrix and argument schema mapping: all 31 commands have a policy row and a mapped argument definition; all 19 common payload definitions are present.
- This is a static inventory consistency check, not compilation or runtime contract testing.


### 2026-12-21 — DOC-05 (specification path coverage and IPC result schemas)
- Re-read the current recursive repository tree and module registry: 22 module entries, 21 unique specification paths, zero missing specification files. Platform Contracts and Platform Host intentionally share one Platform specification.
- Added `ipc-command-results.schema.json` with 31 command-specific final-result definitions and mapped every baseline IPC command in the catalog.
- Defined how asynchronous operations retain the originating command ID for terminal-result validation; accepted responses remain distinct from final results.
- Audit AUD-049 recorded. This is static documentation/schema inventory work only; authoritative JSON Schema validation, new result fixtures, IPC runtime checks and protocol freeze remain pending.


### 2026-12-21 — DOC-07 (platform sandbox requirements)
- Added Platform Sandbox Matrix with Windows 11 first-target requirements, Linux/macOS future evaluation, effective security profile, failure behavior and release gates.
- Linked the matrix from Security and Plugin SDK specifications.
- Audit AUD-051 recorded. This is a design/requirements deliverable only; no sandbox implementation or OS-level verification is claimed.


### 2026-12-21 — DOC-10 (ECS scheduler contract alignment)
- Aligned Managed Game SDK and ECS system concurrency: no concurrent invocation of one system instance in the first baseline; partitioned execution deferred.
- Defined ordered ECS phases and callback-scoped SystemContext/query/component-view lifetime; clarified PhysicsSync ownership boundary.
- Audit AUD-054 recorded. No scheduler implementation or runtime concurrency test is claimed.


### 2026-12-21 — DOC-11 (ECS/Physics fixed-step order)
- Defined the exact fixed-tick sequence across ECS and Physics, including pre-step sync, backend step and post-step publication before ECS PhysicsSync callbacks.
- Added a matching ECS acceptance assertion. Audit AUD-055 recorded; runtime conformance tests remain pending.


### 2026-12-21 — DOC-12 (testing specification fixture inventory)
- Updated Testing Specification to the current 152-case manifest: 95 positive structural, 52 negative structural and 5 semantic-negative fixtures.
- Documented 10 Draft 2020-12 schema files, 101 resolvable local/relative references and the 19 message payload definitions plus accepted-operation helper.
- Clarified that lightweight checks matched expected fixture outcomes but do not replace authoritative Draft 2020-12 validation. No implementation tests are claimed.


### 2026-12-21 — DOC-13 (module error and security contract coverage)
- Reviewed the 21 unique module specification documents referenced by the registry for responsibility, API/ownership, lifecycle, errors/recovery, performance and acceptance coverage.
- Added explicit ECS, Renderer and Audio error/recovery models; added explicit security boundaries for Visual Logic, Project Intelligence, Build Worker, Serialization and AI Agent Protocol.
- Audit AUD-056 recorded. This is documentation coverage only; implementation, measurable budgets and runtime enforcement remain unverified.


### 2026-12-21 — DOC-14 (Managed Game SDK lifetime contracts)
- Added concrete Draft type shapes for stack-only EntityQuery snapshots/enumerators, SystemPhase, SystemContext and EntityCommandBuffer.
- Clarified that queries yield Entity handles rather than native component pointers and that system context/command buffers cannot escape callbacks.
- Audit AUD-057 recorded. C# compilation, API analyzer and runtime contract tests remain pending.


### 2026-12-21 — DOC-15 (structural command visibility)
- Defined end-of-phase command-buffer commit visibility, atomic batch failure behavior and reserved Entity handle activation/invalidation.
- Clarified SystemContext frame/fixed-step metadata and phase-appropriate delta time. Audit AUD-058 recorded; runtime semantics remain unimplemented.


### 2026-12-21 — DOC-16 (TDD synchronization for SDK lifetime contracts)
- Updated TDD ECS section with stack-only query/context rules, end-of-phase atomic command-buffer visibility and reserved entity handle commit semantics.
- Added TDD history entries 1.2.37–1.2.38. Implementation remains blocked by documentation approval gate.


### 2026-12-21 — DOC-17 (OD-008 status reconciliation)
- Updated Owner Decisions Register to distinguish the approved Entity/Behaviour product direction from Draft technical contracts now documented for query lifetime, SystemContext, scheduling and command barriers.
- Exact public signatures, error/result conventions and compiler/API analyzer validation remain open. Audit AUD-059 recorded.


### 2026-12-21 — DOC-18 (final schema and IPC mapping recheck)
- Rechecked all 10 JSON Schema files: 10 unique IDs, 101 resolvable local/relative references; all 152 fixture IDs and schema pointers resolve.
- Rechecked module registry: 22 unique module IDs, 21 unique specification paths, zero missing specification files.
- Rechecked IPC command mapping: 31/31 argument schemas and 31/31 result schemas mapped (62 catalog rows), zero mismatches. Audits AUD-060 and AUD-061 recorded. Full Draft 2020-12 validation and runtime tests remain pending.


### 2026-12-21 — DOC-19 (module API matrix synchronization)
- Synchronized ECS and Scripting logical API rows with SystemPhase, SystemContext, stack-only query snapshots and EntityCommandBuffer/phase-barrier behavior.
- Audit AUD-062 recorded. Public implementation signatures remain Draft.


### 2026-12-21 — DOC-20 (approval gate sequencing)
- Removed the circular requirement that code-based contract tests and clean integration builds must pass before any code may begin.
- Clarified pre-approval documentation requirements versus post-approval implementation validation and per-module API freeze.
- DOC-05 logical API documentation baseline is complete; DOC-04 schema-stage validation is complete; maintained semantic/migration tooling remains open. DOC-06 owner approval remains open. Audit AUD-063 recorded.


### 2026-12-21 — DOC-21 (authoritative JSON Schema validation)
- Validated all 10 Draft 2020-12 schemas with jsonschema 4.26.0; all 101 references resolve.
- Executed all 152 fixture schema-stage expectations: 95 positive accepted, 52 negative rejected, 5 semantic-negative fixtures accepted at schema layer; zero mismatches.
- Actual module registry validates. Semantic-rule execution, migration tests and runtime behavior remain unverified. Audit AUD-064 recorded.


### 2026-12-21 — DOC-22 (semantic fixture invariant smoke-check)
- Independently checked all five semantic-negative fixture invariants: uint64 overflow, dangling graph entry, duplicate module ID, missing dependency and dependency cycle; all five invalid cases were detected.
- Checked actual module registry: 22 unique IDs, zero missing dependencies, zero in-process cycles.
- This was a temporary audit script, not a maintained semantic validator or migration test suite. Audit AUD-065 recorded.

### 2026-12-21 — DOC-23 (validation status reconciliation)
- Corrected active Testing Specification and documentation-index statements that still described authoritative schema validation as pending.
- Remaining DOC-04 work is maintained semantic-validation tooling/CI plus migration compatibility, upgrade and recovery tests. Historical audit records were preserved. Audit AUD-066 recorded.

### 2026-12-21 — DOC-24 (migration test matrix)
- Added a Draft 0.1 matrix with 17 migration scenario classes and fixture/release acceptance requirements.
- No legacy version chain or migration implementation is claimed; executable migration tests remain pending. Audit AUD-067 recorded.

### 2026-12-21 — DOC-25 (IPC validation status reconciliation)
- Corrected active IPC catalog/protocol and ADR-0012 status statements that still described completed schema-stage validation as pending.
- Reconciled Engine Host passport review and OD-008 status; OD-001/OD-002 remain deferred owner decisions. Audit AUD-068 recorded.

### 2026-12-21 — DOC-26 (semantic validation contract)
- Added Semantic Validation Catalog Draft 0.1 with nine rule IDs, five existing semantic fixture mappings and explicit missing-coverage/test requirements.
- This is documentation only; maintained validator and CI execution remain pending. Audit AUD-069 recorded.

### 2026-12-21 — DOC-27 (documentation history and section structure)
- Removed duplicate TDD history version labels and restored descending chronology; corrected Testing Specification section numbering.
- No technical behavior or approval state changed. Audit AUD-070 recorded.

### 2026-12-21 — DOC-28 (validation contract index synchronization)
- Added TDD 1.2.42 history entry and verified supporting-document references and section/history numbering.
- Audit AUD-071 recorded; semantic validator, migration execution and CI remain pending.

### 2026-12-21 — DOC-29 (repository documentation link integrity)
- Scanned all 47 docs Markdown files plus root README and CHANGELOG; all relative Markdown file links resolve in the current repository tree.
- Result: 50 documents scanned, 50 relative links checked, zero broken relative links. External URLs and anchors were not network-verified. Audit AUD-072 recorded.

### 2026-12-21 — DOC-30 (module API freeze sequencing)
- Clarified pre-approval logical API documentation versus post-authorization exact signature freeze and implementation contract tests.
- Audit AUD-073 recorded; implementation remains blocked by explicit owner approval.

### 2026-12-21 — DOC-31 (duplicate heading scan)
- Scanned all 48 docs Markdown files; no duplicate exact headings found within any file.
- Audit AUD-074 recorded.

### 2026-12-21 — DOC-32 (cross-document consistency pass closure)
- Closed DOC-03 after final inventory checks: 22/22 registry/matrix IDs, 24/24 Native ABI functions and 31/31 IPC command policy/argument/result mappings match.
- Scanned 47 docs Markdown files: no duplicate headings; checked 39 relative links across 49 repository documents: zero broken links. Active schema/owner/API-freeze statements reconciled; historical snapshots preserved.
- Audit AUD-075 recorded. Current workstream moves to DOC-06 approval-package preparation; no implementation started.

### 2026-12-21 — DOC-33 (TDD 1.2 owner review package)
- Published docs/TDD/TDD-1.2-Approval-Package.md with architecture summary, validation evidence, deferred implementation/release gates, owner decisions and separate documentation/implementation approval steps.
- DOC-03 is complete; DOC-06 is ready for owner review. No implementation code has been started.

### 2026-12-21 — DOC-34 (owner package evidence refresh)
- Updated the owner review package with final repository scan counts: 50 documents, 50 relative links, zero broken links; 48 docs Markdown files, zero duplicate headings.
- Audit AUD-077 recorded.


## 4. Owner approval record

- **21 декабря 2026:** владелец согласовал TDD 1.2 и supporting specifications как документационную основу Project Forge (OD-009).
- **21 декабря 2026:** владелец отдельно разрешил начать реализацию с M1 (OD-010).
- **Текущий результат:** M1 build/validation infrastructure прошла Windows CI run #165. M2 первый native Core/Platform slice реализован в отдельной ветке и прошёл Windows CI run #210 (3/3 CTest targets).
- **Ограничение:** это начальные сервисы ядра, а не готовый игровой движок. ECS, renderer, Engine Host, Editor и gameplay не реализованы. Локальная чистая сборка на Windows 11 владельца остаётся отдельным gate.
- **Следующий шаг:** продолжать M2 по вертикальным срезам, расширяя Core services и Platform contracts; запросить Windows 11 проверку у владельца, когда она станет необходима для закрытия M1.


## 5. M1 implementation record

- **Branch:** `implementation/m1-build-infrastructure`.
- **Added:** root CMake project and Visual Studio 2022 x64 presets; .NET 10 SDK selection; native and managed dependency-free build probes; PowerShell prerequisite/build/manifest verification scripts; Windows GitHub Actions workflow; hash-locked Python validator toolchain; offline JSON Schema/semantic/dependency validator; third-party and build-manifest schemas; 163 fixtures; 12 semantic-negative fixtures across 10 rules; 10 validator unit tests; generated-output ignore rules and symlink/junction-safe cleanup.
- **Verified:** Windows CI run #165 passed 12 schemas, 102 offline refs, 163 fixture outcomes, 10 unit tests, native CTest 1/1, managed build/self-test and both PowerShell/Python build-manifest/artifact hash verification. Artifact ZIP was uploaded successfully.
- **Not yet verified:** no local Windows 11 clean build was run from this environment; engine runtime and real third-party engine dependencies are not implemented.
- **Not included:** Engine Core, ECS, Editor, Engine Host, third-party dependency binaries or a fabricated dependency lock.
- **Work log:** [M1 Build Infrastructure Implementation](Build/M1-Build-Infrastructure-Implementation.md).


### 2026-12-21 — M1 (validator hardening)
- Replaced recursive dependency-cycle traversal for both module and third-party manifests with deterministic iterative depth-first traversal, avoiding Python recursion-limit failures on deep dependency chains.
- Added regression coverage for a 3,001-node dependency chain, distinct cycle reporting/deduplication, and non-HTTPS/path-traversal dependency records.
- Windows CI run #137 is the verification gate for this change; its final result is recorded in the M1 implementation log after completion.

### 2026-12-21 — M1 (verified artifact manifest)
- Windows CI run #165 passed on source commit `d16305b1d94bb61fff3e61f5958af251ee07dc23`: 12 schemas, 102 offline references, 163 fixtures, 10 validator tests, native CTest 1/1 and managed build/self-test.
- Build manifest schema, source commit, two artifact paths, sizes and SHA-256 values were checked by both the local PowerShell verifier and the Python CI validator.
- Artifact upload succeeded; ZIP SHA-256 `3574f38d74c1c74fb61797521264bae6a441f3dff0ed81512bcec310bfd1e7f9`.
- Local Windows 11 clean-build validation remains an owner-machine gate; no runtime engine functionality is claimed.


### 2026-12-21 — M2 (first Core/Platform vertical slice)
- Added Platform.Contracts monotonic clock interface and Platform.Host system clock implementation.
- Added Native Core typed Error/Result, canonical UUID parsing/formatting, bounded thread-safe logger and lifecycle manager with reverse-order rollback.
- Added dependency-free CTest unit suites for Core and Platform; total CTest targets now 3/3 pass on Windows CI run #242.
- Existing schema/semantic validation (12 schemas, 102 refs, 163 fixtures), ten validator tests, managed smoke build and build-manifest/hash verification continue to pass.
- No ECS, renderer, Engine Host, Editor, gameplay or third-party runtime dependencies are claimed as implemented.

- M2 latest verified source commit: `aeaee07a1d81beb69e051aca1224c056ab9c90d0`; CI artifact ZIP SHA-256: `d14538c66160f116e226a2cc5ed8df8604d75be5977481c33fa9e1fb02c7aafe`.

- EventBus added to Core: typed/versioned subscriptions, RAII tokens, serialized synchronous delivery, noncritical/critical exception isolation, reentrancy guard and bounded FIFO deferred queue. Windows CI run #242 passed its regression suite.


### 2026-12-22 — M2 ArenaAllocator increment
- Implemented fixed-capacity thread-safe ArenaAllocator with bounded aligned allocations, typed exhaustion/validation failures, per-tag accounting, reset and explicit no-individual-free behavior.
- Windows CI run #325 passed: native build, CTest 3/3, all 12 schemas/102 offline refs/163 fixtures, 11 validator unit tests, managed smoke test and build-manifest/artifact hash verification.
- Artifact SHA-256: `d6160621ac52a5f13a29a90950888496da89c4f30acb0fe4a34eaa95686947dd`.
- Pool/frame allocator variants, transaction journal, C ABI, local Windows 11 and non-Windows builds remain pending.


### 2026-12-22 — M2 status synchronization
- Current implementation inventory now includes fixed-capacity ArenaAllocator; Windows CI run #325 passed its tests with the existing Core/Platform suites.
- Remaining memory work is PoolAllocator and a frame-lifetime allocator; the transaction journal and additional Platform services remain later M2 increments.


### 2026-12-22 — M2 PoolAllocator increment
- Implemented fixed-size PoolAllocator with preallocated slot metadata, bounded aligned backing storage, ownership validation, exact slot reuse and per-tag accounting.
- Windows CI run #351 passed: native build, CTest 3/3, all 12 schemas/102 offline refs/163 fixtures, 11 validator unit tests, managed smoke test and build-manifest/artifact hash verification.
- Artifact SHA-256: `a0b9c7df9a8aa9420a6710bf3afed3316b07614ed76b35482b6ed90f2b78b908`.
- Frame-lifetime allocator, transaction journal, C ABI, local Windows 11 and non-Windows builds remain pending.


### 2026-12-22 — M2 FrameAllocator implementation (verification pending)
- Added frame-scoped allocation lifecycle over ArenaAllocator: explicit begin/end, next-frame reset, monotonic frame index and typed invalid-state errors.
- Added unit coverage for frame transitions, allocation validity, alignment and arena reuse.
- Windows CI run #372 was pending when this status was updated; implementation is not marked CI-verified until that run passes.


### 2026-12-22 — M2 verification status correction
- Corrected the allocator evidence reference: run #351, not #325, is the passing CI run for PoolAllocator.
- FrameAllocator implementation is present on the M2 branch; current Windows CI run #379 remains the verification gate.


### 2026-12-22 — M2 FrameAllocator and ABI header verification
- Windows CI run #390 passed CTest 5/5, including FrameAllocator lifecycle/reuse, C11 ABI header compatibility and C++ x64 ABI layout assertions.
- The C ABI is still a header/layout contract only; exported function implementations and managed runtime interop are not claimed.
- Artifact SHA-256: `910e1b0f7d503c58f04849236555e35cbaf9fad190c6c156779c7b15df2a6c81`.


### 2026-12-22 — M2 first Native ABI function
- Implemented and tested Forge_GetApiVersion, the first process-independent C ABI query. Its caller-sized output contract and extension-byte preservation are covered by runtime tests.
- Added compile-time checks for every Core ErrorCode to ForgeResult mapping.
- Windows CI run #411 passed CTest 6/6, including ABI version query, C11 header and x64 layout tests; the complete validation/managed/artifact pipeline passed.
- Artifact SHA-256: `2d44ed2e2ec198e7997bee91514d1e0bee8f5889c5c02bf6788384f4b0c3f799`.


### 2026-12-22 — M2 FixedStepScheduler and thread-local ABI diagnostics
- Implemented and tested FixedStepScheduler: bounded fixed-step accumulation, hitch clamp, catch-up limit, dropped backlog accounting, interpolation alpha, pause, single-step and time scale.
- Implemented Forge_GetLastError and Forge_GetDiagnosticId with thread-local error context, required-buffer-size semantics and UUIDv7 diagnostic correlation IDs.
- Windows CI run #431 passed CTest 6/6, including the expanded Core scheduler suite and C11/C++ ABI diagnostics tests; schema/semantic validation, managed smoke and artifact verification passed.
- Artifact SHA-256: `94eede60c6aaf3748664304232351ccc62df00c0b446a52760de582593414c69`.


### Native Core command/transaction slice — verified in Windows CI #475

- Added versioned command contracts, bounded serialized command and rollback payloads, and an append/flush/read journal interface.
- TransactionManager validates a full batch before mutation, serializes execution, persists each state transition, and rolls prepared commands back in reverse order after command or journal failures.
- Added tests for successful commit, reverse rollback, flush failure after mutation, rollback failure, payload persistence, size/command limits and re-entrant rejection.
- File-backed durable journal, checksums, torn-tail handling and startup recovery execution remain unimplemented.


### Transaction commit durability refinement — verified in Windows CI #475

- If the final commit marker append succeeds but its flush fails, the transaction is now marked indeterminate instead of being rolled back against a possibly durable commit record.
- The manager blocks subsequent transactions until journal recovery resolves the outcome; a regression test covers this boundary.

- Windows CI run #475 passed CTest 7/7, including the final commit-flush ambiguity regression. Artifact SHA-256: `bb6fc25a4d1126b6a704cbe5c8da5389c1d2070a7d7ebb3a78efb2b99a7e7611`.


### FJNL v1 binary journal codec — verified in Windows CI #489

- Portable little-endian framed records with CRC-32, fixed UUID fields and bounded payloads.
- Complete-record checksum/structure validation and safe truncated-tail reporting.
- CTest 8/8 passed, including codec round-trip, stream order, torn-tail, checksum and size-limit cases.
- Artifact SHA-256: `e2c43277e2ac3460a643fff96c8ccdb7fc58140d784055e919faba2895f8adca`.


### Transaction recovery planner — verified in Windows CI #507

- Added side-effect-free journal state analysis with command identity/schema validation, per-transaction sequence continuity and terminal-state checks.
- Recovery dispositions: Committed, RolledBack, RequiresRollback and RequiresInspection.
- Orphan rollback records without durable prepare data are preserved as incomplete identities and force manual inspection.
- CTest 9/9 passed. Artifact SHA-256: `642e43bcc3bb99f339d94f764e159f7d6141a80893e72dd84458044774017126`.


### Platform path and filesystem contracts — verified in Windows CI #523

- Added validated normalized ProjectPath values with traversal, absolute/device path, invalid UTF-8, reserved-name and length rejection.
- Added Core-independent PlatformResult/PlatformError and root-scoped IFileSystem contract for bounded reads, atomic writes, durable append, exists, directory creation, file removal and bounded enumeration.
- Contract tests use an in-memory probe only; production Host filesystem and handle-level symlink/reparse protection are not yet implemented.
- CTest 11/11 passed. Artifact SHA-256: `87739b417dfea7e4cf304f714ff95ac8715a3f526d49a14a7a5a5c8c8413b3d5`.


### Windows Host sandboxed filesystem — verified in CI #554

- Root-scoped Windows adapter uses retained directory handles and relative native opens; rejects reparse traversal and hard-link aliases.
- Ancestor handles are pinned without delete sharing during operations; atomic replacement uses a canonical extended-length path derived from the pinned parent; durable append flushes file contents.
- CTest 12/12 passed, including symlink and hard-link boundary checks. Artifact SHA-256: `cd74393c120bc009b9e82aa37a0d8bb3374bff59f6d8afb3892fe01038e660e0`.
- POSIX adapter, async facade, file watcher and file-backed transaction journal remain future work.

### 2026-12-22 — M2 journal and filesystem contract hardening

- FJNL v1 sequence numbers are now validated per transaction, consistent with TransactionManager. Independent transactions can share one append-only journal and each begin at sequence one.
- Sequence gaps are retained but force `RequiresInspection`; incomplete histories are not eligible for automatic rollback. Duplicate/decreasing per-transaction sequences and nonzero reserved bytes are rejected.
- Platform filesystem write contracts now expose and enforce size bounds for both atomic replacement and durable append; Windows Host and contract tests use matching signatures.
- Windows CI run #582 passed CTest 12/12, schema/semantic validation (12 schemas, 102 offline refs, 163 fixtures, 11 validator tests), managed .NET 10 smoke test, manifest size/hash verification and artifact upload. Artifact SHA-256: `df3dedaa29f409e1a489245a6b419ce7cef6d7bf2383420412764a451ea6ca63`.
- Remaining work: durable file-backed transaction journal adapter and startup recovery execution; POSIX filesystem Host; local Windows 11 owner-machine build.

### 2026-12-22 — File-backed transaction journal adapter

- Added `Platform.Host::FileTransactionJournal` over the root-scoped `IFileSystem`; Core continues to depend only on the journal contract and codec.
- The adapter stages encoded FJNL v1 records and persists them on `flush` using durable append, with a default 64 MiB cap. Existing journals are decoded and validated through the recovery planner; torn tails and invalid histories fail closed.
- Uncertain append failures poison the adapter instance. Duplicate/decreasing per-transaction sequences and writes after terminal records are rejected. The adapter serializes one instance; exclusive path ownership across instances/processes remains a caller responsibility.
- Windows CI run #596 passed CTest 13/13, including TransactionManager integration, multiple transactions, reopen/replay, torn-tail rejection, partial-write poisoning, sequence and size-bound tests. Schema/semantic validation (12 schemas, 102 refs, 163 fixtures, 11 validator tests), managed .NET 10 smoke and artifact hash verification also passed.
- Artifact SHA-256: `17b04fd8aa62ad13acc5ff3fb9111753c4842b446c746d1d3cb8dc086fa3c70e`.
- Remaining work: recovery command factories and execution/startup orchestration; POSIX filesystem Host; local Windows 11 owner-machine build.

### 2026-12-22 — Journal recovery write gate

- FileTransactionJournal now allows read-only inspection of existing unresolved transaction histories but blocks new writes when the recovery planner reports `RequiresRollback` or `RequiresInspection`. A `TransactionRollbackFailed` marker also blocks further writes.
- This fail-closed gate prevents new transactions from being layered over unresolved state before recovery execution/startup orchestration exists.
- Windows CI run #604 passed CTest 13/13 and the full schema/semantic/managed-build/manifest/artifact pipeline. Artifact SHA-256: `16775537762c72cd58a40a1179e5a2856452b6e1fcfa37666bc77948ed767f0a`.

### 2026-12-22 — Transaction journal sequencing gate

- FileTransactionJournal now permits only one active transaction at a time through an adapter instance; separate transaction histories cannot interleave.
- A sequence gap is preserved for diagnosis and immediately blocks further writes, leaving the journal readable for recovery planning and classified as `RequiresInspection`.
- Windows CI run #612 passed CTest 13/13 and the full schema/semantic/managed-build/manifest/artifact pipeline. Artifact SHA-256: `cfe8932196d37f7dc482fef61352e201555c02feabb528bc43769a46e5960bdc`.

### 2026-12-22 — Recovery planner command ordering

- Recovery planning validates command application order and reverse-order rollback records; out-of-order histories are rejected and a valid multi-command rollback is covered.
- Windows CI run #619 passed CTest 13/13 and the full schema/semantic/managed-build/manifest/artifact pipeline. Artifact SHA-256: `f5a1985f3931e2c12c82de1c46e991b32027f2d22c98965fa18e4446983d3ac9`.

### 2026-12-22 — Core recovery executor

- Added a versioned recovery-command factory registry and a journal-driven recovery executor.
- Recovery preflights all transactions before side effects, rolls back eligible commands in reverse order, resumes already-started rollback phases and skips durable rollback results.
- Missing factories or failed rollback operations are durably classified as inspection-required.
- FileTransactionJournal now allows only recovery rollback records for reopened unresolved transactions; new transaction starts and normal command execution stay blocked until recovery completes.
- Windows CI run #633 passed CTest 14/14 and the complete schema, managed-build, manifest and artifact pipeline. Artifact SHA-256: `cc8d8c9099d207b593bd1acaff545ce84626ee9c144e26a81a80e7e3b51378f3`.

### 2026-12-22 — Recovery preflight hardening

- Recovery now preflights every required factory and restores command rollback context before performing any external side effect.
- Missing factories or restore failures leave the journal untouched and recoverable for a later retry after the required module/backup becomes available.
- Actual rollback failures are durably marked and transition the transaction to inspection-required.
- Recovery record sequence capacity is checked before writes, preventing sequence overflow during terminal-record emission.
- Windows CI run #642 passed CTest 14/14 and the complete schema, managed-build, manifest and artifact pipeline. Artifact SHA-256: `f926c7306cf201bcc3e28e062d0bedfd27320cbf783f3826f6b3fc7f6d48da53`.

### 2026-12-22 — Whole-journal recovery preflight verification

- Recovery tests now prove that missing factories or restore failures in any transaction prevent all rollback side effects across the journal.
- File-backed integration proves recovery can be retried on the same opened journal after registering the missing factory.
- Windows CI run #645 passed CTest 14/14 and the complete validation/build/manifest pipeline. Artifact SHA-256: `9275f55895220c663c3ea004d8cd315476f8b3dfd856579fd98725cca316eca3`.

### 2026-12-22 — Engine Host startup bootstrap

- Added the first native `forge_engine_host` bootstrap library.
- EngineHost opens the durable project journal and completes safe recovery before exposing its TransactionManager.
- Startup fails closed when journal validation or recovery fails; the caller-owned filesystem capability and recovery registry must outlive the host.
- Added tests for fresh startup, recovery-before-ready, missing-factory startup failure and transaction execution after recovery.
- Windows CI run #653 passed CTest 15/15 and the complete validation/build/manifest pipeline. Artifact SHA-256: `afee99463d9ebb583206bcbba4a65e07d6ef6bf7acdb661f43ece3b719a61d7f`.
- Full process lifecycle, module activation, IPC, process supervision and runtime modules remain unimplemented.

### 2026-12-22 — EngineHost startup exception boundary

- EngineHost now maps exceptions from recovery validation/execution to typed startup errors.
- Documented that the filesystem capability and recovery registry are caller-owned dependencies that must outlive EngineHost.
- Windows CI run #656 passed CTest 15/15 and the complete validation/build/manifest pipeline. Artifact SHA-256: `15e053f719f6942cbe60aebda8fead08769ce540ade05d77d1f0bab090db4822`.

### 2026-12-22 — Engine Host module lifecycle manager

- Added static module registration, semantic-version dependency validation and deterministic topological startup.
- Added reverse-order shutdown and rollback when module initialization fails.
- EngineHost now performs journal recovery before activating supplied modules and does not return ready until all module startup succeeds.
- Windows CI run #669 passed CTest 16/16 and the full schema, managed-build, manifest and artifact pipeline. Artifact SHA-256: `d5baa0ce378fbc529f3745574ae1c73278e77e816264c485c9b04d98179e3ece`.
- Dynamic module loading, JSON registry ingestion, IPC endpoints, process supervision and full process lifecycle remain pending.

### 2026-12-22 — ABI layout test include correction

- Corrected the ABI layout test's include to reference the ABI module's public header path.
- Windows CI run #686 passed CTest 16/16 and the full schema, managed-build, manifest and artifact pipeline. Artifact SHA-256: `01cc8ad05d3cfcf8bbb9b99d4349d240e2eb47ad2258c4f2c51addf1f2d6c380`.

### 2026-12-22 — Linux Platform.Host filesystem

- Implemented Linux descriptor-relative sandbox filesystem operations with a retained root descriptor, openat/O_NOFOLLOW traversal, hard-link rejection, atomic replacement, durable append and bounded enumeration.
- Added Linux integration tests for file operations, symlink escape rejection, hard-link aliases and size/entry limits.
- Added Ubuntu 24.04 to the primary CI workflow and pinned the Linux CPython 3.13 rpds-py wheel hash after verifying the exact wheel digest.
- Windows 2022 and Ubuntu 24.04 CI run #701 both passed CTest 16/16 and the full schema/semantic/managed smoke pipeline. Windows artifact SHA-256: f10cfcb045498dd10374ae3739ff246b68f11565acbe49dbaa2a575d50b3e729.
- macOS/BSD adapters, async facade and file watcher remain pending.

### 2026-12-23 — First desktop Editor shell

- Added the first Avalonia desktop application entry point and a working editor window layout with project, inspector, viewport placeholder, output and status panels.
- Added project creation with a versioned `.forgeproj` manifest, standard project folders and an initial `.forgeScene` scene document.
- Added project opening and saving through native platform file/folder pickers. Project writes use a sibling temporary file followed by replacement to avoid exposing partially written JSON.
- Added explicit status/output messages for operations that are not implemented yet; the Run Preview action does not claim to start a runtime that is not connected.
- Avalonia 12.2.2 is pinned as an integration candidate. Its official source, release provenance and MIT license were checked; NuGet archive hashes, transitive dependency review and package signature inspection remain release gates.
- Next: connect the viewport to the scene document and implement the first editable scene object, then wire the existing ECS/EngineHost through a minimal runtime session.

### 2026-12-23 — Editable scene hierarchy

- Connected the editor hierarchy panel to the project's `Main.forgeScene` document.
- Added create, select, rename and delete operations for scene objects; deleting a parent detaches its direct children rather than leaving invalid references.
- Added scene loading and saving with stable entity IDs, parent references, enabled state and versioned component payloads.
- Added scene validation for duplicate/empty IDs, missing parents and invalid component collections.
- New project creation now stages the full directory and publishes it only after the project manifest and starter scene have been written.
- The next vertical slice is basic transform components and a visible 2D scene representation, followed by connecting the runtime preview to EngineHost.

- The Windows CI workflow now publishes a self-contained x64 editor package as a downloadable build artifact, so the first editor prototype can be tried without installing the .NET runtime separately.

### 2026-12-23 — Basic 2D scene viewport and transforms

- Added the versioned `forge.transform2d` scene component for position, rotation and scale.
- Added inspector editing with invariant numeric parsing and bounded values; invalid/non-finite values and non-positive or excessive scales are rejected.
- The viewport now draws scene objects as selectable 2D markers around a centered origin, reflecting position, rotation, scale and selection state.
- Transform values are stored in the scene component payload and persist through the existing scene save/load path.
- Next: replace placeholder markers with real sprite/texture rendering and connect viewport input for mouse selection and move/rotate/scale gizmos.

- Added viewport mouse selection and click-empty-space deselection. New objects receive staggered default positions so they do not all overlap at the scene origin.
- Scene loading now rejects duplicate component type IDs and non-finite/out-of-range transform values before rendering.

- Added viewport drag-to-move for selected scene objects; the inspector updates live and the final position is saved through the existing scene document workflow.
- Added an Enabled toggle to the object inspector and a distinct visual state for disabled objects in the viewport.

### 2026-12-23 — Sprite import and viewport rendering

- Added project-local sprite import for PNG/JPEG images into `Assets/Sprites`.
- Imported images are attached to the selected scene object as a versioned `forge.sprite2d` component; when nothing is selected, the editor creates an object for the sprite.
- The viewport now renders imported images instead of placeholder rectangles and preserves image aspect ratio while applying the object's 2D scale and rotation.
- Added safe relative asset-path validation, file-size and decoded-dimension limits, missing-image placeholders and a bounded per-window bitmap cache.
- Next: connect the viewport to the engine resource system and add asset-browser thumbnails/drag-and-drop.

### 2026-12-23 — Native ECS runtime preview bridge

- Implemented native ABI World creation/destruction, bounded fixed-step updates, pause/resume/step and entity create/destroy/UUID lookup.
- ABI World handles and entity handles are scoped and stale/cross-World entity handles are rejected.
- The managed interop smoke probe now exercises Engine → World → Entity UUID round-trip → fixed-step update → pause/step/resume → destruction.
- The editor Run Preview action now starts EngineHost, creates an ECS World, mirrors the scene's stable entity UUIDs, and drives fixed-step updates from an Avalonia timer. Pause/resume and Stop are wired to native lifecycle calls.
- Runtime preview intentionally reports that rendering and Transform/Sprite component transfer are not connected yet; the editor viewport remains the visible scene view.
- The editor project copies the native ABI library into build/publish output when available; the source launch script builds only the native ABI target when missing.

### 2026-12-23 — Native scene component transfer

- Added safe-point, non-structural ECS component value replacement so runtime systems can update existing component data without changing archetype signatures.
- Registered stable native forge.transform2d and forge.sprite2d component types in every runtime World, each with explicit versioned serializers.
- Native entity creation now includes Transform2D; the ABI can read/write Transform2D and attach/read validated project-relative PNG/JPEG Sprite2D references.
- Run Preview now transfers scene UUIDs, position, rotation, scale and sprite asset paths into the native ECS World. The renderer is still not connected.
- Managed/native smoke coverage verifies Transform2D round-trip, Sprite2D path round-trip and path traversal rejection.

### 2026-12-23 — Editor usability refinements
- Reworked the first-run screen to hide all editor chrome and panels until a project is opened.
- Added a persistent recent-project list and separate non-destructive removal and confirmed on-disk deletion actions.
- Added Russian as the default UI language, English as an option, and persistent language selection on the welcome screen and in editor Settings.
- Integrated the supplied Project Forge icon into the application window and welcome screen.
- Improved hover, pressed, disabled and selected control contrast; fixed intermittent viewport selection using reverse render-order hit testing and explicit inspector synchronization.
- Wrapped the inspector in a vertical ScrollViewer and collapsed editor-only grid columns/rows on the welcome screen.


### 2026-12-23 — Native ECS runtime preview
- Added native ABI readback for Transform2D and optional Sprite2D state and retained stable scene UUID-to-entity handles in the managed runtime bridge.
- Run Preview now opens a separate 2D runtime window and draws the current native ECS World state, including validated project-local PNG/JPEG assets, transforms and placeholders for entities without sprites.
- Runtime preview textures are bounded and cached for the window lifetime, and the cache is disposed when the preview closes.
- The preview is currently rendered by Avalonia from native ECS snapshots; the future engine renderer backend remains a separate milestone.


### 2026-12-23 — 2D viewport camera controls

- Added mouse-wheel zoom anchored under the cursor, middle-button panning, and a Fit All command.
- Scene hit testing now accounts for camera zoom and object rotation; dragging converts screen-space movement back into world coordinates.
- Added Russian/English localization for the Fit All command and zoom feedback.

- Replaced the fixed viewport grid with a camera-aware world grid; origin axes, pan and zoom now remain aligned with scene coordinates.
- Added editor shortcuts: Ctrl+S, Ctrl+O, Ctrl+N, F (fit scene), Delete (remove selected object) and Escape (clear selection).


### 2026-12-23 — Runtime preview controls

- Added a single-step button for the native fixed-step World. It is enabled only while the runtime is paused and refreshes the separate preview immediately.
- Added F5 (run), Shift+F5 (stop) and F6 (single-step) shortcuts.
- Fixed Pause/Resume button labels so they remain localized after language changes.
- Added zoom-around-cursor, middle-button panning, camera-aware grid and Fit All to the separate runtime preview window.
