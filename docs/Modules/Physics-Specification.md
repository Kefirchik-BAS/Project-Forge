# Physics Specification

**Статус:** Draft 1.0  
**Основа:** TDD 1.2, ADR-0005.

## 1. Область

Forge Physics предоставляет два отдельных backend: Box2D для 2D и Jolt для 3D. Оба backend скрыты адаптерами. 2D и 3D не объединяются в искусственную универсальную физическую модель.

## 2. Backend policy

- Box2D 3.2.0 — текущий кандидат baseline по upstream release list. Точный source hash и build options фиксируются в dependency lock после совместной сборки.
- Jolt Physics 5.7.0 — текущий кандидат baseline по upstream release list. Точный source hash и build options фиксируются после совместной сборки; поддержка Forge ограничивается собственной platform matrix.
- Версии и commit SHA записываются в dependency manifest.
- Любые локальные patches хранятся в third_party/patches и документируются.

## 3. Physics World

Каждая сцена может иметь:
- 2D Physics World;
- 3D Physics World;
- оба мира;
- отсутствие физического мира.

Миры имеют независимые settings, gravity, timestep и collision layers.

## 4. 2D API

Основные операции:
- Create/Destroy Body;
- Create/Destroy Shape;
- Set/Get Transform and Velocity;
- Apply Force/Impulse;
- Create/Destroy Joint;
- RayCast;
- ShapeCast;
- Overlap Query;
- Contact Event subscription;
- Debug Draw.

Box2D 3.x использует C API; адаптер должен использовать официальный API напрямую и не зависеть от сторонних неподдерживаемых C# bindings.

## 5. 3D API

Основные операции:
- Create/Destroy Body;
- Shape creation;
- Motion type;
- Force/Impulse;
- Constraints;
- Character Controller;
- RayCast/ShapeCast;
- Collision/Contact events;
- Debug Draw.

Ragdoll, vehicle dynamics и advanced constraints доступны через capability-specific interfaces.

## 6. Coordinate and unit conventions

- Forge использует единицы измерения проекта.
- Default convention: meters, kilograms, seconds.
- 2D uses XY plane.
- 3D uses right-handed coordinate convention only after renderer/importer convention is finalized in the coordinate-system ADR.
- Importers explicitly convert source asset coordinate conventions.
- Physics scale conversions are centralized and tested.

## 7. Simulation

- Fixed timestep, initial default 1/60 s.
- Maximum catch-up steps configurable.
- Interpolation is render-only and does not modify authoritative physics state.
- For each fixed tick, ECS `FixedUpdate` systems run first; Physics then synchronizes ECS body commands into the backend, executes exactly one backend fixed step, and publishes post-step transforms/contact events before ECS `PhysicsSync` systems run.
- `PhysicsSync` is a post-step ECS phase; it does not execute the physics solver. The order is identical for Editor Preview and standalone runtime.
- Backend callbacks enqueue events; they do not mutate ECS structure during solver execution.

## 8. Collision filtering

Collision layers and masks are project-defined stable IDs. Editor provides readable names. Backend-specific bit layouts are private. Filtering configuration is validated for missing layer IDs.

## 9. Contact events

Contact events include:
- world ID;
- entity UUID/handle;
- collider ID;
- event type (begin/persist/end where backend supports);
- contact point/normal/impulse when available;
- simulation tick.

Events are delivered after backend step through the ECS event phase.

## 10. Determinism and networking

Physics determinism across CPU architectures is not promised in the first release. Fixed timestep is not equivalent to deterministic lockstep. Networking/rollback requires separate design and tests.

## 11. Error handling

- invalid shape parameters → validation error;
- missing body/collider → diagnostic;
- unsupported backend capability → explicit UnsupportedCapability;
- backend allocation failure → controlled error;
- callback exceptions are prohibited across C boundary and converted to diagnostics.

## 12. Acceptance

- 2D bodies collide and generate events;
- 3D bodies collide and generate events;
- ray/shape queries return stable entity references;
- fixed-step pause/single-step works;
- editor collider preview matches runtime transform;
- serialize/load restores supported physics configuration;
- stress test measures body count, frame time and memory on named hardware.


## 13. Physics world lifecycle

PhysicsWorld states: Created → Configured → Running → Paused → Stepping → Stopping → Disposed. World configuration (units, gravity, backend, solver settings) is immutable during a step. Runtime changes are queued for a safe boundary. Destroy waits for/joins backend tasks and invalidates body/shape handles. Backend initialization failure rolls back partially created resources.

## 14. Performance constraints

- Fixed-step simulation is decoupled from render frequency.
- Broadphase, contact generation, solver and query costs are measured independently.
- Collision filters and query masks avoid unnecessary pair processing.
- Physics jobs use bounded scheduling and never block the Editor UI thread.
- Track body/shape/contact counts, step duration, query duration, task wait and memory.
- 2D and 3D budgets are measured separately; no unverified universal object-count promise is made.

Acceptance extension: stress tests include high object counts, contact bursts, repeated create/destroy and backend shutdown during pending work.
## 15. Scope and security boundary

In scope: 2D/3D simulation worlds, bodies, colliders, shapes, joints, collision filtering, queries, contact events and deterministic stepping contracts.

Out of scope: scene document persistence, rendering, asset import, audio, input-device ownership and network transport.

Security:
- Collider dimensions, mass, velocities, iteration counts and query limits are validated and bounded.
- Invalid or extreme user-provided physics values are rejected or clamped only where the API explicitly defines clamping.
- Physics backends do not access project files or launch processes.
- Backend faults are diagnosed and isolated; corrupted simulation state is not published as valid.


### Editor preview collision filter (implemented subset)

The managed F5 kinematic preview uses a static compound collider snapshot. The
scene component `forge.collider2d.box` v1 has width, height and an optional
32×32 occupancy mask. Version 2 additionally requires finite local
`offset_x`, `offset_y` (−10000…10000), integer `layer` (1…8) and
`collides_with` (0…255, bit 0 corresponds to layer 1). Default center is (0,0),
layer 1 and mask 255; default settings continue to serialize in v1.
Local offset scales and rotates with the entity. A pair blocks movement only
when each shape's mask includes the other layer. A zero filter blocks no
movement. Disabled entities are omitted. The same geometry drives editor
overlay and F5 continuous collision checks. This is not a native dynamics
solver, a trigger event system, or a full Box2D integration.


### Preview trigger zones (implemented subset)

Collider v4 adds the required boolean `is_trigger` and the four v2 settings.
It permits no occupancy mask or any supported 16/32/64/128 resolution; solid
colliders continue using v1–v3. Trigger pairs obey reciprocal layer filtering
but are excluded from movement blocking even if the controlled object is a
trigger. The editor draws trigger outlines in orange.

Only contacts involving the controlled F5 object are sampled, on executed
fixed steps (including initial stationary overlap), and along each resulting
wall-slide segment. One enter/exit transition is tracked per other entity UUID
rather than per rectangle; positive-area overlaps count, and a complete swept
pass with outside endpoints emits enter then exit. Contact sampling does not
report internal holes crossed between two overlapping endpoints of a single
segment, or guarantee temporal order across different entities. The bounded
queue retains up to 256 transitions between drains and counts dropped entries;
the editor drains it into its localized output panel. This is diagnostic
preview event delivery, not a fully general physics or gameplay scripting API.

## Первый экспериментальный native 2D-адаптер

`engine/native/physics2d` содержит независимый `World` с фиксированным шагом 60 Гц и четырьмя substeps, static/kinematic/dynamic телами, составными прямоугольниками (локальные центры и повороты), массой по плотности, трением, упругостью, демпфированием, масштабом гравитации, блокировкой вращения, 8 слоями и сенсорами без коллизии. Единицы — метры, секунды, кг, радианы, Y вверх. ID не переиспользуются; миры и их ресурсы независимы. API вызывается только владельцем мира; адаптер сериализует доступ к глобальному пулу Box2D. ABI 1.5 подключает независимый мир и тела по EntityHandle, синхронизирует позы в ECS между FixedUpdate и PhysicsSync. Преобразование world units / SI задаётся при включении мира. ABI 1.6 предоставляет bounded read-only снимок тел по контактам Box2D после шага: уникальные ID, исключение сенсоров и подавленных manifolds, допускаются speculative contacts; не overlap/raycast. C# Entity.TryGetSolidContacts разрешает результаты в текущем поколении ECS. VL-24 сравнивает снимки авторских пар после каждого fixed tick и F6 для событий начала/конца контакта. ABI 1.7 предоставляет снимок посетителей сенсора Box2D (не геометрический overlap/raycast): объединение уникальных несенсорных тел всех sensor-shapes, фильтрация уничтоженных форм, общий лимит 4096. В opt-in мире F5 совместимые legacy-зоны получают native sensor body без физического блокирования; существующие игровые триггеры работают без изменений. SDK-15 читает снимок через Entity.TryGetSensorOverlaps. SDK-16 и VL-25 сравнивают снимки в fixed tick/F6 для событий входа/выхода; это не очередь всех промежуточных событий. ABI 1.8 / SDK-17: конечный отрезок по актуальной геометрии Box2D, в том числе на паузе и до первого шага; ближайшее пересечение с взаимной фильтрацией, необязательным сенсором/исключаемым телом, исключением начального overlap. Лимит 4096 raw candidates, стабильный порядок равных fraction, атомарный результат; IWorld.TryRaycast2D разрешает Entity в текущем поколении. ABI 1.9: read-only геометрический overlap ориентированного прямоугольника в текущем Box2D World, включая начальное перекрытие, с взаимными масками, опциональными сенсорами и исключаемым телом. Native narrow phase, не AABB; 4096 raw reported shapes, дедупликация и сортировка, атомарный буфер. SDK-18 предоставляет IWorld.TryOverlapArea2D с атомарным Span<Entity> и проверками lifetime. VL-27 использует live ориентированную область из текущей позы сущности в графе; true/false, ошибки изолируются. ABI 1.10: rigid distance / spring соединение двух тел через локальные якоря. Native World проверяет конечные значения, принадлежность, наличие dynamic-тела и лимит 4096; совместное столкновение опционально. Rest/current length читаются из solver без шага; ID не переиспользуются, освобождение тела инвалидирует все связанные ID до native удаления. ABI преобразует локальные координаты и длины world units ↔ SI, проверяет EntityHandle, поддерживает явное удаление и OFF-экспорты. Редактор и F5/Game.exe используют authored distance_joint (одно на владельца, два colliders, одно dynamic), сохраняют локальные якоря, показывают направляющую выбранной связи, создают joints после всех тел. Копирование и удаление обеспечивают корректные scene-local ссылки; UI доступен RU/EN. Полная очередь событий, managed SDK joints, другие типы соединений и параллельный scheduler остаются отдельными этапами.

Отдельная проверка: `cmake -S . -B out/physics -DFORGE_ENABLE_BOX2D=ON -DBUILD_TESTING=ON`, затем сборка цели `forge_physics2d_tests` и `ctest --test-dir out/physics -C RelWithDebInfo -R forge_physics2d_world --output-on-failure`. Закреплённая версия и ограничения обзора: `third_party/box2d-review.md`. Обычная сборка не скачивает Box2D.


### Static collision masks across sprite animation clips

The mask editor can sample the union of occupied normalized cells across every distinct authored frame, or the intersection of cells occupied in every frame. This gives a conservative full silhouette or a stable common core; it does not change shapes during animation. It uses the chosen 16–128-cell resolution and alpha threshold, loads each validated project-local image independently, disposes it and caps total scanning at 64 Mi pixels. Missing/invalid assets or an oversized batch leave the prior mask unchanged. Both operations are one undoable draft edit before committing the static collider.

### Начальные параметры движения динамического тела

Инспектор динамического коллайдера сохраняет начальные скорости X/Y в мировых единицах в секунду (Y вниз), начальное вращение в градусах/с и два коэффициента демпфирования 0–100. Допустимые скорости ±10000; при блокировке вращения начальная угловая скорость равна нулю. Компонент схемы 15 хранит все пять полей при ненулевых настройках, прежняя схема 8 по-прежнему означает нулевые начальные скорости и демпфирование. При создании тела F5/Game.exe преобразуют скорости в SI (50 ед/м, градусы в радианы); движение контролируемого игрока может заменить начальную скорость при обработке управления. Пресеты материалов не изменяют движение.


**ABI 1.11 — угловые команды.** Native World устанавливает угловую скорость и прикладывает угловой импульс без записи позиции/линейной скорости. Только dynamic, свободное вращение, положительная инерция, SI ±10000, включая результирующую скорость импульса. Выходной угол синхронизируется на следующем fixed tick. C#/Visual Logic — последующий этап.


## PHYS-3D-01 — ограниченный CPU-контракт

Пин Jolt 5.7.0, MIT, `FORGE_ENABLE_JOLT` по умолчанию OFF. Независимый `forge_physics3d` не экспортирует Jolt-типы: `World` владеет PhysicsSystem, слоями static/dynamic, синхронными jobs и scratch allocator (с резервом и штатным heap fallback, не с фатальным фиксированным лимитом). Регистрация Jolt один раз на процесс; идентификаторы тел ненулевые и не переиспользуются даже между мирами.

Начальный контракт: статический/динамический бокс или сфера, XYZ position и нормализованный XYZW quaternion, скорость, плотность, трение, упругость, gravity factor и импульс. Лимит 256 тел, проверяемые конечные значения, 1/60 с ровно один шаг, счётчик успешных тиков; ошибки solver останавливают публикацию поз. Динамические тела реально взаимодействуют с полом/стеной. Контракт тестирует падение обоих типов формы, независимость, скорость/импульс, quaternion, статические тела, лимит и stale/foreign ID.

В рамках PHYS-3D-01 ещё не подключались ECS/ABI, авторские компоненты, упаковка в Game.exe или контактных событий, constraints, character controller. Эти функции не считаются реализованными, пока отдельные вертикальные срезы не соединят их с runtime и редактором. В соответствующей будущей сборке распространяется MIT license.

## PHYS-3D-02 — 60 Гц World и ABI 1.17

При Jolt ON вызов Forge_EnablePhysics3D включает независимый solver только для 3D World с fixed delta 1/60 s. Тело привязывается к существующей Transform3D-сущности; размер коллайдера задаётся в метрах независимо от визуального масштаба. Native fixed step сначала решает контакты, затем публикует позицию и эквивалентные Euler X/Y/Z углы в ECS до PhysicsSync. Прямая запись Transform3D отклоняется до отвязки. Остановка, удаление сущности и мира освобождают тела; пауза и одиночный шаг используют существующий World clock.

Текущий контракт: максимум 256 тел, исходные координаты ±100 м, размеры 0.025–10 м (полуразмер/радиус), линейная скорость ±100 м/с; плотность 0.1–10000 кг/м³, трение/упругость [0,1], gravity factor [0,4], гравитация ±100 м/с². Выход позы за ECS-границы останавливает синхронизацию до пересоздания мира, не обрезая координаты и не публикуя неполный набор поз; отвязка и удаление остаются доступны. Ориентация из состояния — нормализованный XYZW quaternion, в ECS — эквивалентные Euler degrees; при gimbal lock X=0. В OFF все 6 функций возвращают UNSUPPORTED. Графы, C# SDK, 3D-авторинг, Character Controller и ограничения ещё не подключены.

## PHYS-3D-03 — авторинг и игра

В окне «3D-сцена» выбираются без тела / статический или динамический бокс / статическая или динамическая сфера; полуразмеры и радиус независимы от визуального масштаба, редактируются начальная линейная скорость, плотность, трение, упругость и множитель гравитации. При выборе тела требуется нулевая ручная скорость WASD и скорость авторского вращения (контроллеры позже). Статическое тело требует нулевую начальную скорость. Выключенные объекты не входят в физический мир.

Сцена пишет версию 5 только при наличии хотя бы одной настройки тела, v1–v4 продолжают читаться и сохраняться без миграции. Редактор атомарно подготавливает native World с телами, фиксированный шаг F5/игры обновляет live Transform3D. В ABI <1.17 или OFF активные тела не подменяются декоративной анимацией: сцена отклоняется с локализованным сообщением. Экспорт проверяет, что пакет содержит Jolt (jolt.txt), сохраняет лицензию; release-пакет Windows строит ядро с BOX2D+JOLT.

## PHYS-3D-04 — визуальная лаборатория и диагностика

Стартовый шаблон «Лаборатория 3D-физики» содержит независимые ресурсы, шесть статических и шесть динамических тел (три бокса и три сферы), рампу, два материала с разной упругостью, камеру и HUD. Геометрия шара создаётся локально. Авторинг доступен без solver; F5 и экспорт требуют Jolt.

Контуры коллайдеров не зависят от визуального масштаба меша: бокс использует 12 рёбер с заданными полуразмерами, сфера — три окружности по 24 сегмента. Поза соответствует Transform3D. В редакторе переключатель показывает авторский контур, F8 программного просмотра — live-позу после PhysicsSync и фактическую скорость из ABI 1.17. Цвета: голубой — статика, золотой — динамика, пурпурный — скорость. Стрелка пропорциональна движению за 0,25 с и ограничена 3 м; численная скорость не ограничена. Отключённые тела не выводятся, отсутствующие native-состояния отмечаются, чтение не изменяет World.

## PHYS-3D-05 — вращение и затухание

У динамических боксов и сфер есть начальная угловая скорость в мировых осях (рад/с, компоненты −25…25) и отдельные коэффициенты линейного/углового затухания (0…10, 1/с). Это физические параметры Jolt, а не декоративное вращение Transform3D. Старые тела имеют 0 рад/с и 0,05 для обоих затуханий. Статические тела допускают только эти motion-defaults. Дополнительное ABI-описание (24 байта) передаётся атомарно вместе с прежним 60-байтовым описанием; команды угловой скорости и импульса (кг·м²/с, компоненты −10000…10000) отклоняют немодифицируемые, чужие и удалённые тела. ECS берёт поворот из реальной solver-позы. F8 выводит численные линейные и угловые скорости.

Сцена пишет v6 только если хотя бы одно тело использует расширенные настройки; все ненулевые тела получают точные три дополнительных поля. При сбросе на defaults снова пишется v5. ABI 1.17 читает и запускает прежние тела через старый вызов; сцена с активным расширением на ABI <1.18 отклоняется без замены прежнего мира; экспорт установленной сборкой также отклоняется до создания staging. OFF возвращает FORGE_UNSUPPORTED.

## PHYS-3D-06 — запрос конечного отрезка

Read-only запрос ближайшего пересечения с фактической геометрией Jolt в текущем 3D World. Концы в метрах (компоненты ±1000), длина не менее 0,0001 м; маска 1 — статика, 2 — динамика, 3 — оба. Допускается исключить одно существующее тело того же мира. Результат выбирается по доле пути [0,1], при равенстве — меньшему стабильному BodyId. Точка и мировая нормаль вычисляются solver, а не визуальным mesh. При начале внутри solid возвращается fraction=0 и нулевая нормаль; промах — успешная операция с entity=0, fraction=1, point=end, normal=0. Ошибка не меняет caller-owned output, запрос не продвигает часы и не модифицирует тела. ABI 1.19 добавляет структуры 40/48 байт, OFF сохраняет экспорт. Управляемый мост возвращает scene-local UUID, проверяет lifetime/размер/числа, при старом ABI возвращает false, не импортируя новый символ.


## PHYS-3D-07 — визуальная проверка отрезка

В программном F5 с физическими 3D-телами F8 открывает проверку отрезка, по умолчанию выключенную. Две точки в метрах (XYZ через пробел, точка или запятая в дробях), маска тел; ближайшее пересечение читается из текущего Jolt World при отрисовке без продвижения такта. Зелёная часть до контакта, серая за ним, белая точка и нормаль; золотой отрезок означает промах. Линии отсекаются по камере. Имя объекта, доля пути, координаты и нормаль доступны текстом. Ошибка ввода, старый ABI, закрытие F8, смена сцены или native GPU скрывают прежний результат. Инспектор является временным инструментом редактора, не меняет сцену и не появляется в отдельной игре.

## PHYS-3D-08 — сферический пространственный запрос (native / ABI 1.20)

`World::query_sphere_overlap` проверяет пересечение сферы с текущими твёрдыми box/sphere в Jolt через narrow phase. Центр в метрах (компоненты ±1000), радиус 0,025–100 м; маска 1 — статика, 2 — динамика, 3 — обе, необязательный BodyId исключения должен принадлежать этому миру. Возвращаются отсортированные уникальные BodyId (до 256); пустой список — успешный промах. Используется стандартный допуск Jolt, без расширения области на расстояние до соседних тел. Спящие тела не исключаются. Это геометрический запрос, а не событие solver-контакта. Он не создаёт тело, не изменяет состояние и не продвигает часы; неверный ввод, чужой/устаревший ID или ошибка backend не заменяют результат. ABI 1.20: структура 32 байта и сортированные уникальные live Entity handles, максимум 256, count-only/атомарный буфер; OFF сохраняет экспорт. SDK-25: управляемый immutable снимок в Span scene-local UUID со строгой валидацией lifetime/буфера и совместимостью с ABI <1.20. Визуальные узлы VL-44 и F8-инспектор PHYS-3D-09 используют тот же запрос.

## PHYS-3D-09 — визуальная проверка сферической области

В F5 включите программный просмотр и F8, затем «Проверка сферы». Введите три координаты центра в метрах (±1000, разделитель пробел) и радиус 0,025–100 м с точкой или запятой; выберите все, статические либо динамические тела. Запрос читает живую геометрию Jolt ABI 1.20 на текущем шаге, также при паузе. Показаны число пересечённых тел и до пяти имён; три большие окружности обозначают сферу, а контуры возвращённых коллайдеров выделяются зелёным. Пустая область и недоступный запрос различаются; некорректный ввод удаляет старый результат. Инструмент не изменяет сцену, граф, игровой мир или исходные файлы, не включается в экспортированную игру и очищается при смене сцены, выключении F8 или переходе к native GPU-виду.

## PHYS-3D-10 — контакты последнего решённого шага (native / ABI 1.21)

`World::last_step_contacts` читает кэш фактически завершённого Jolt solve через `WereBodiesInContact` для принадлежащих миру живых тел. До первого шага список пуст; BodyId сортируются, сам объект, удалённые и статические-статические пары исключаются. Это solver snapshot: не геометрическое перекрытие, не устойчивый контакт спящих пар и не событие входа/выхода. Нативный ABI проверяет владельца, тело и живые ECS-сущности, возвращает отсортированные handles атомарно через bounded buffer. Запрос не меняет тики, позы и состояние сна. Управляемый SDK и визуальные инструменты — следующий этап.

## PHYS-3D-11 — инспектор контактов в F8

В программном 3D-просмотре редактора при F8 включается опциональный read-only инспектор контактов последнего шага. Список содержит только включённые объекты с физическим телом, отображает имя и короткий UUID; выбор сохраняется при симуляции. Запрос к Jolt ABI 1.21 отображает число и до пяти имён, оранжевым выделяется исходный коллайдер, зелёным — только фактически возвращённые counterparts. Пустой и недоступный снимок различаются. Спящие пары могут отсутствовать, о чём предупреждает подсказка. Диагностика работает и при паузе, не будит тела, не продвигает симуляцию, сбрасывается при смене сцены и отсутствует в отдельной игре.

### PHYS-3D-12 — цилиндрический коллайдер

ABI 1.22 поддерживает статические и динамические цилиндры Jolt по локальной оси Y. Радиус XZ и половина высоты Y независимы от визуального масштаба, 0,025–10 м; остальные компоненты half_extent не участвуют. Ограниченный выпуклый зазор, фактическое столкновение, луч и сферическая область; не box-аппроксимация. ABI OFF сохраняет явный UNSUPPORTED. Инспектор 3D предлагает режимы статического и динамического цилиндра, F8 показывает два кольца и четыре образующие, старый ABI явно отклоняет запуск сцены с цилиндром.

ABI 1.23 добавляет настоящую капсулу Jolt (статическую и динамическую). Локальный полуразмер Y — расстояние от центра тела до центра сферического окончания; полная высота 2 × (Y + радиус). Остальные размеры не влияют на форму, визуальный масштаб независим. Контакты, сегмент и сферическое перекрытие используют округлённую форму; F8 рисует два кольца, образующие и дуги полусфер. Старый ABI и сборки без Jolt отклоняют запуск явно.

ABI 1.24: маска блокировки мировых осей вращения 1/2/4 (X/Y/Z), независимо от поступательного движения. Применяется при атомарном создании динамического тела: Jolt ограничивает реальную динамику, не только визуальное представление. Начальная угловая скорость заблокированных осей обязана быть нулевой; при дальнейшем задании скорости или импульса заблокированные компоненты подавляются решателем. Вертикальная капсула с X/Z-блокировками сохраняет вертикальную ось при столкновениях и может вращаться по Y. Это не готовый контроллер персонажа, заземление и управление движением далее.

**PHYS-3D-16, ABI 1.25:** опора под живым коллайдером определяется реальным Jolt shape cast вдоль −Y (.005–2 м), с исключением исходного тела, фильтром static/dynamic и порогом Y нормали .05–1. Позволяет видеть край платформы вне центрального луча, отбрасывать стену и слишком крутой склон. Выход — ближайшая квалифицированная поверхность, UUID, доля пути, истинная точка и единичная нормаль; начальный контакт допустим. Снимок read-only, не будит и не перемещает тела. C# SDK-27; используется контроллером CHAR-3D-01.

**CHAR-3D-01:** отдельный авторский контроллер на динамической вертикальной капсуле с блокировкой X/Z; v8, регулируемые скорости. Общие физические WASD/стрелки, нормализация диагонали, XZ задаются только перед реальным фиксированным шагом, Y сохраняется; пробел по фронту нажатия и фактическая опора (shape cast .12 м, normal Y >= .65), без прыжка в воздухе. Потеря фокуса очищает движение и запрос прыжка; пауза/нулевой шаг не расходует запрос. Это начальный velocity-based контроллер, движение в воздухе допускается; автоматический подъём ступеней, движущиеся платформы с переносом скорости, отдельная камера от первого лица и продвинутая модель ускорения позже.

**CHAR-3D-04:** опциональное относительное направление движения на горизонтальной плоскости (v11). Базис определяется проекцией заданного направления камеры на XZ и правым вектором Y-up. Перенос/сглаживание камеры не меняют базис; скорость по диагонали нормализована, Y, прыжок и фактический solver остаются прежними. Без заданной камеры и в старом режиме используются мировые оси. F5 и отдельная игра получают одну и ту же авторскую камеру при создании/смене мира; не используется свободный вид редактора.

**PHYS-3D-17, ABI 1.26 / SDK-28:** постоянные симметричные множества solver pairs (Active/Began/Ended) на основе OnContactAdded/OnContactPersisted Jolt и последнего успешного fixed tick. Подтверждённая спящая пара сохраняется, пока оба тела неактивны; выход — при решении без пары, не при удалении спящего manifold. Удаление тела немедленно очищает все множества, повторный backend slot не наследует контакты. Фиксированные битовые строки ограничены 256 телами, не выделяют память в callback; используется JobSystemSingleThreaded. Будущий многопоточный solver потребует отдельного потокобезопасного сборщика. Это не геометрический overlap и не непрерывный журнал событий; старый снимок 1.21 сохраняет прежнюю семантику.

**PHYS-3D-18:** редакторский F8-диагност выбирает сырой контакт последнего решённого шага (ABI 1.21) или Active/Began/Ended (ABI 1.26). Недоступность не является пустым снимком. Оранжевый — выбранное тело, зелёный — живой партнёр, фиолетовый — разделившийся партнёр. Проба опоры и тайминги прыжка независимы. При смене сцены сбрасывается режим и идентичности; в Game.exe диагност не добавляется.

**PHYS-3D-19 (native foundation):** восемь независимых категорий (индекс 0–7) и двусторонняя маска (0–255). Пара решается только при взаимном принятии категорий; static/static по-прежнему не сталкиваются. В Jolt ObjectLayer кодируются тип движения, индекс и маска; broadphase сохраняет только static/dynamic. Слои по умолчанию 0/255 сохраняют прежнее поведение всех сцен и ABI. Маска 0 выключает физические контакты тела, но не удаляет геометрию: луч и сферическое перекрытие сохраняют старый фильтр static/dynamic. Проверка опоры исключает несовместимую пару даже при геометрическом пересечении. Публичный ABI, SDK и инспектор будут расширены отдельным этапом.


**PHYS-3D-20 (ABI 1.27):** новый атомарный `Forge_AttachPhysicsBody3DFiltered` принимает существующие body/motion и rotation mask, а также отдельный 16-байтовый фильтр. Нулевые/малые указатели, резерв, категория вне 0–7 и маска вне 0–255 отвергаются без создания тела. Jolt OFF — FORGE_UNSUPPORTED. Старые entrypoints используют 0/255. Настройки сцены и инспектор следующим этапом.


**PHYS-3D-21 (авторинг):** инспектор статического и динамического тела показывает категорию (1–8) и восемь независимых разрешений, включая команды Все/Ни одной как одно действие истории. Взаимное принятие обязательно; геометрические пространственные запросы от маски контактов не зависят. Поле не показано без тела; удаление тела сбрасывает скрытые настройки, отмена восстанавливает их. Коллекция v12 добавляет строго обязательные фильтры ко всем ненулевым телам и сохраняет старые настройки персонажа. Старые сцены и ABI продолжают использовать defaults; нестандартный активный фильтр на старом ABI отвергается до замены мира. Jolt OFF недоступен. F5 и Game.exe используют общий путь атомарной загрузки.


**PHYS-3D-22:** read-only F8 показывает категорию (1–8), выбранные биты, число взаимно разрешённых и маской исключённых активных физических пар, отдельно static/static. Это расчёт допустимости по конфигурации, не геометрия, не реальный контакт; существующий контактный снимок остаётся независимым. Локальный AI-советник получает числовые 0-based `collision_layer`/`collision_mask` выбранного тела без UUID или файлов. Шаблон «3D · Категории столкновений» сравнивает три одинаково падающих шара: взаимный допуск, отказ маски шара, отказ маски верхней платформы. Нижний ловитель принимает два исключённых сверху тела, а отдельные события графа считают реальное наступление каждого ожидаемого и запрещённого контакта. Изменение маски в инспекторе меняет результат решателя при следующем запуске. Все ресурсы процедурные; редактирование доступно без Jolt, запуск и экспорт требуют Jolt ABI 1.27.

### PHYS-3D-23 — Native статические trigger-объёмы

Необязательный `BodyDescription.sensor` по умолчанию false; только Static. Jolt `mIsSensor` публикует реальные пары без импульса, отталкивания или опоры. Категории и двусторонняя маска общие; статические пары не возникают. `World::sensor_contacts` отдельно возвращает симметричные упорядоченные Active/Began/Ended для живого тела; сон сохраняет подтверждённую пару, структурное удаление очищает её. Сырые и постоянные solid-контакты, segment/sphere queries и ground support исключают trigger-объёмы. Запрос опоры от самого сенсора недопустим. События дискретны по завершённым физическим тикам (не обещают регистрации произвольного быстрого пролёта). ABI и редактор не изменены; отдельный ABI, SDK и авторинг следующим шагом.

**PHYS-3D-24 (ABI 1.28):** атомарный `Forge_AttachPhysicsSensor3D` принимает существующие body/filter descriptors, Static only, и выделяет один body slot. `Forge_GetPhysicsBody3DSensorContacts` возвращает отдельные симметричные упорядоченные Active/Began/Ended по прежнему контракту буфера. Обычные attach и контакты не меняются, Jolt OFF явно недоступен. Авторинг и SDK на следующем этапе.

**PHYS-3D-25:** статическое тело в инспекторе может стать триггером (фиолетовый контур), изменение отменяемо; переход на dynamic/none или создание персонажа снимает флаг. v13 хранит boolean `sensor`, v1–v12 остаются solid. F5 и Game.exe требуют ABI 1.28 для включённого триггера. В F8 три отдельные вкладки (внутри/вход/выход), не смешиваемые с обычным физическим контактом, и сообщение об отсутствии опоры. Локальный AI получает флаг только выбранного тела.

### DEMO-3D-07 — лаборатория 3D-триггеров

Шаблон стартового экрана с Jolt ABI 1.28. Оба шара физически падают сквозь зону категории 8 на твёрдый пол. Зелёный категории 3 создаёт Enter/Exit, золотой категории 2 отфильтрован; передняя рейка меняет цвет, скрытие поверхности зоны не отключает её тело. HUD сообщает активность, входы, выходы, входы золотого и касания пола. J/кнопка подбрасывают зелёный через реальную solid пару с полом. F8 — отдельные снимки; копирование и экспорт сохраняют фильтры и переназначают UUID графа.

### PHYS-3D-26 — Native шарнир расстояния и пружина 3D

`World::create_distance_joint` создаёт настоящее Jolt DistanceConstraint между двумя разными живыми solid-коллайдерами своего мира, минимум один dynamic. Локальные якоря относительно центра масс тела, каждое значение конечное ±100 м; длина 0,025–200 м. Жёсткий режим: 0 Hz и damping 0; пружина: 0,1–30 Hz и коэффициент демпфирования 0–1. Совместные столкновения сохраняют прежнюю двустороннюю фильтрацию без отдельного joint override. Текущий снимок возвращает world anchors и фактическую длину после поворота/перемещения, а не только параметры создания. Бюджет 512 ограничений на мир; общие nonzero process-unique ID не переиспользуются. Удаление тела освобождает все связанные ограничения до удаления backend body, создание/снятие будит dynamic тела. Чужие/устаревшие/недопустимые ссылки и превышение бюджета отвергаются без создания. Native-only этап; C ABI, ECS, SDK, редактор и сохранение сцены на последующих этапах.

**PHYS-3D-27 (ABI 1.29):** `Forge_CreatePhysicsDistanceJoint3D`, `Forge_DestroyPhysicsJoint3D`, `Forge_GetPhysicsDistanceJoint3D` привязывают настоящие ограничения к существующим EntityHandle, мир и состояние решателя проверяются до обращения к Jolt. Снимок 64 байта содержит два живых entity, мировые якоря, текущую/заданную длину и настройки пружины. Ошибки и OFF не пишут выходные буферы; detach/destroy удаляют ограничения до solver body; 2D и 3D ID не пересекаются. Авторинг и C# SDK далее.


### PHYS-3D-28 — Авторские шарниры расстояния / пружины 3D

Один исходящий `joint` на объекте связывает два разных локальных UUID с solid-телами (не триггеры), хотя бы одно dynamic; численные границы совпадают с ABI 1.29. Диалог позволяет выбрать совместимое тело, задать unscaled COM-якоря XYZ, длину (или измерить между якорями в мировой позе), rigid либо пружину с Hz/damping. Контур зелёный для жёсткой связи и розовый для пружины. Прежние collision masks не меняются. Сохранение v14 строго валидирует весь набор ссылок; прежние версии не повышаются без joint. При удалении тела или несовместимой правке удаляются затронутые связи одним Undo; выключение тела временно исключает связь из запуска, но сохраняет её. Копирование всей сцены переназначает UUID; одиночные копии не наследуют исходящие связи. Общий F5/standalone staging создаёт все тела до связей; при ошибке уничтожает только новый мир, сохраняя прежний. Автоматически созданные constraints хранятся отдельно от runtime-only C# tokens, освобождаются вместе с миром и входят в общий бюджет 512. Отдельная диагностика живой длины F8 следующим этапом.


### PHYS-3D-29 — Диагностика шарниров 3D в F8

В программном предпросмотре F5/F8 отдельная панель «Шарниры 3D» выбирает сохранённую связь по UUID владельца. Снимок читает только выбранное ограничение Jolt без шага симуляции: фактическая и заданная длина, знаковое отклонение, Hz/damping; линия и две точки строятся из возвращённых мировых якорей, а не из вычисленных авторских поз. При отключённом теле статус явно сообщает неактивность и не рисует фиктивную линию. Выбор сохраняется между тиками, при замене сцены сбрасывается, скрытие F8 или native child очищает результат. В редакторе 3D остаются авторские контуры, при F5 — только реальные выбранные якоря; из standalone панель удаляется.

### DEMO-3D-08 — лаборатория маятника и пружины

Стартовый шаблон содержит независимые статические опоры, два динамических шара, жёсткое ограничение 2 м и пружину с длиной покоя 2 м, частотой 2 Гц, коэффициентом демпфирования 0,35. Граф по J или кнопке HUD задаёт одинаковую скорость (3, −6, 0) м/с и увеличивает счётчик толчков. HUD читает скорость в десятых м/с; декоративные полосы обозначают исходное положение, не живые связи. F8 позволяет выбрать каждый шарнир и прочесть длину и отклонение из Jolt. Сохранение, копирование сцены и экспорт используют обычные авторские компоненты v14 и граф. Без Jolt ABI 1.29 шаблон редактируется, но физический запуск отклоняется.
