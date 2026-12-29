# Animation Specification

**Версия:** Draft 1.0  
**Статус:** Module contract draft

## 1. Назначение и границы

Animation отвечает за воспроизведение, смешивание и управление анимационными данными в runtime. Импорт исходных animation assets выполняет Asset Pipeline; хранение и lifetime runtime assets выполняет Resource Manager.

## 2. Supported animation models

Первый функциональный набор:
- sprite/frame animation;
- skeletal animation clips;
- animation state machines;
- blend trees and blend spaces;
- layered animation;
- animation events;
- root motion as an optional capability;
- 2D and 3D skeleton representations.

IK, motion matching, advanced retargeting and procedural animation остаются отдельными расширениями/последующими milestones, пока не пройдены отдельные acceptance tests.

## 3. Runtime data model

Основные сущности:
- AnimationClip: duration, tracks, sample rate/time base, events, bounds;
- Skeleton: stable bone IDs, parent hierarchy, bind pose;
- AnimatorController: states, transitions, parameters and layers;
- BlendTree: typed inputs and child motion references;
- AnimationInstance: runtime state, playback time, weights and parameters;
- AnimationEvent: stable event ID, payload schema and dispatch policy.

Bone references используют stable IDs, а не только имена или индексы массива. Импортёр обязан валидировать parent graph и track targets.

## 4. Time and evaluation

- Simulation-driven animation uses fixed timestep by default.
- Visual interpolation may use render delta without mutating authoritative simulation state.
- Playback supports speed, pause, loop, normalized time and cross-fade.
- Large delta steps are bounded and event dispatch is deterministic within the documented update policy.
- Animation evaluation may run in parallel only for independent instances with immutable input snapshots.
- Structural ECS changes are deferred to a safe point.

## 5. Events and gameplay integration

- Events are queued during evaluation and dispatched at a defined safe point.
- Event callbacks cannot mutate the animator's internal collections during iteration.
- Event payloads are schema-versioned and validated.
- Gameplay event handlers use Commands/Events, not direct writes into animation internals.
- Event overflow is bounded and diagnosed.

## 6. Layers and blending

- Blend modes and layer masks are explicit.
- Blend weights are clamped/validated.
- Missing tracks or skeleton mismatches produce diagnostics and documented fallback behavior.
- 2D sprite animation and 3D skeletal animation share lifecycle/diagnostic contracts, not necessarily the same storage implementation.

## 7. C# and Visual Logic integration

Public SDK exposes typed animator handles, parameter access, state queries and safe event subscriptions. Visual Logic nodes call the same public commands/API as C#; there is no separate hidden animation behavior.

## 8. Persistence and import

- Editable source metadata is versioned.
- Runtime-ready animation data may use optimized binary representation.
- Import records source hash, importer version, coordinate/unit conversion and skeleton mapping.
- Migration preserves stable bone/track IDs where possible.
- Retargeting mappings are explicit assets, not implicit name guessing.

## 9. Performance and diagnostics

Track active animator count, evaluated bones/tracks, blend cost, event queue size, skipped/invalid tracks and memory use. Animation evaluation must not allocate unbounded temporary objects per frame.

## 10. Testing and acceptance

- clip timing, looping and speed;
- deterministic fixed-step playback;
- state transition conditions;
- cross-fade and layer masks;
- blend tree boundary inputs;
- skeleton hierarchy validation;
- event ordering and overflow;
- safe ECS integration;
- serialization and import migration;
- performance at reference animator/bone counts.

Acceptance: animation state is reproducible under fixed-step tests, events are delivered at safe points, and invalid skeleton/track references fail with useful diagnostics.


## 11. Dependencies and ownership

Animation depends on Core time/jobs/diagnostics, ECS entity/component contracts and Resource Management handles. It does not depend on Renderer backend internals or Editor UI. Animation owns controller instance state, playback clocks and evaluated pose buffers; Skeleton/Clip source assets are owned by Resource Management. Renderer consumes immutable pose snapshots or sprite frame selections. Physics consumes root-motion output only through an explicit integration contract.
## 12. Security boundary

- Animation clips, skeletons, curves, event tracks and blend graphs are untrusted serialized data and are validated before runtime use.
- Bone counts, hierarchy depth, keyframe counts, event counts and graph complexity are bounded.
- Animation events are typed notifications; they do not contain executable scripts or arbitrary commands.
- Runtime pose buffers and controller handles have explicit ownership and lifetime.


### ANIM-01 — editor preview slice

The version-one forge.sprite_animation2d component stores an ordered
frames array (1–256 direct project Assets/Sprites PNG/JPEG references,
native UTF-8 limit 512 bytes), an integer fps (1–60) and a boolean loop.
The inspector edits frame order by append/removal, playback rate and loop
with undo/redo. The editor displays frame zero; the preview host owns a
disposable cursor per enabled entity with an integer phase at 60 fixed
steps per second. It changes native Sprite2D only when the selected frame
changes. Pausing, single stepping and restarting follow the World clock.
Both renderers read the same native ECS snapshot. Preview decoded bitmaps are bounded to 256 MiB; unavailable or over-budget assets use the existing missing-sprite fallback. This is a preview-level
slice, not the final EngineHost Animation service; independent clips,
atlases, states, blending, events and skeletons remain planned.

### ANIM-03 — порядок кадров и режим движения

Версия 2 компонента forge.sprite_animation2d добавляет обязательный boolean motion_only к полям версии 1. Сцены и шаблоны версии 1 сохраняют непрерывное воспроизведение. Включённый режим сохраняется как версия 2; выключенный — как версия 1. Режим предназначен для управляемого объекта в F5: кадр 0 в покое, проигрывание по фактически исполненным шагам только при движении, сброс при остановке, потере фокуса и достижении границы предпросмотра. Остальные объекты с этим режимом остаются на кадре 0. Пауза не меняет кадр без шага. Перестановка кадров, скорость, цикл и режим изменяются с undo/redo. Это не полноценный граф состояний Animation и не физический контроллер.

## 13. Error handling

Stable diagnostic categories:
- `animation.invalid_asset` — malformed clip, skeleton, blend tree or state machine;
- `animation.invalid_handle` — stale or incompatible animator/controller handle;
- `animation.missing_reference` — missing clip, skeleton, track or parameter;
- `animation.incompatible_skeleton` — track/bone mapping cannot be evaluated safely;
- `animation.invalid_parameter` — non-finite or out-of-range parameter/weight;
- `animation.event_overflow` — bounded event queue capacity exceeded;
- `animation.evaluation_failed` — backend-independent evaluation failure;
- `animation.resource_unavailable` — source asset is not ready or was invalidated.

Invalid source data is rejected during import/validation where possible. Runtime failures produce a diagnostic ID and use the documented fallback (hold last valid pose, bind pose, or skip the invalid track); they never expose partially written pose buffers. Retrying is permitted only after the referenced asset/controller state has changed or recovered. Event overflow drops only events according to the explicit overflow policy and always increments diagnostics; it never silently executes arbitrary callbacks.


### ANIM-04: direction and ping-pong

Version 3 of forge.sprite_animation2d has all version-2 fields plus required boolean `ping_pong` and `reverse`. Versions 1 and 2 have identical previous semantics. The editor emits v3 only if either new option is true; disabling both restores v1/v2 based on motion_only. Reverse starts at the last authored frame, including the editor preview and motion-only rest. Ping-pong traverses 0..N-1..1 on loop, or 0..N-1..0 then holds on a one-shot; reverse mirrors the indices. Endpoints are not duplicated on looping turns; a one-frame clip is constant. Each update advances only the executed native fixed ticks with integer phase. Settings are undoable and survive frame edits, sheet import, prefab and scene persistence; no frame files are changed.

ANIM-05: separate editor clip preview uses applied authored options and a local monotonic clock. Play/pause, one fixed tick and reset do not open the game or change the scene. The preview simulates the moving condition for motion-only clips, uses a scoped 64 MiB image cache, identifies missing frames, and disposes resources on close.

ANIM-06: typed visual-graph actions pause, resume and restart are applied to the live cursor after a successful event. Pause freezes phase even if motion stops; resume re-enters normal motion-only semantics, restart clears pause and restores the directional initial frame. Commands do not edit the scene or native transform and are world-local; a new session initializes the authored clip again.


### ANIM-07: named sprite clip library

The existing component gains schema v4 with exactly `default_clip_id` and `clips`. Each clip has a UUID unique within its entity, unique case-insensitive trimmed name (1–48 chars), 1–256 direct PNG/JPEG frame references, FPS 1–60 and four explicit Boolean playback flags. Limit 16 clips and 1024 total frame references per entity. Legacy v1–3 are readable with the same playback and a reserved implicit clip UUID; ordinary edits preserve their format. Renaming, duplicating or choosing the default promotes to v4. Inspector changes affect the selected clip only; duplicate gets a new identity, undo/redo uses snapshots, default is marked ★. Removing the last removes the component; removing a default chooses the first remaining clip, and invalidated graph references are reported, not silently redirected. Initial editor/runtime frame follows the authored default. Resource validation, templates, prefab and game export include every clip. Runtime selects another clip by entity-local UUID, begins at its directional initial frame, clears clip pause; selecting the already active clip is idempotent. Runtime state stays transient. Blending, skeletons and general graph-based state machines are not implemented.


### ANIM-08: opt-in idle/moving pair

Schema v5 adds exactly one required UUID field `moving_clip_id` to v4; it must point to a different authored clip in the same entity. Clearing the binding emits v4, preserving IDs; removing the bound clip or promoting it to default clears the binding. The inspector marks the movement clip ▶ and toggles it with undo/redo. This opt-in pair applies only to the configured player. The actual completed native fixed-step movement (not the input key) triggers switching at motion edges. On a new clip it shows the initial directional pose for that tick, then advances normally, including on F6. A held key blocked by a boundary remains idle. Fixed-tick slicing preserves edges when an update catches up. Explicit graph clip changes persist until the next movement edge; a same-clip selection does not reset phase. No source file or shared playback state is mutated.

### Individual frame holds (v7)

Library v7 uses the v6 region-aware payload and adds required integer `holds` to every named clip, exactly one value 1–60 per authored frame. One interval is 1/FPS seconds. Default 1 is implicit in versions 1–6; the writer only needs v7 when any clip has a nonunit hold. Reverse and ping-pong reuse each authored hold on each visit; no endpoint is repeated in a loop and a one-shot holds its final pose. The 60 Hz integer phase uses a bounded prefix table (up to 512 boundaries) only for custom timing. Seeking uses exact start boundaries, and all preview/runtime paths share the same cursor. Move, duplicate, append, remove, scene undo and persistence preserve frame identity, rectangle and duration together.

### Completion links (v8)

Library v8 adds required nullable `next_clip_id` per clip to the v7 field set. A non-null UUID must reference a different clip in the same library. Links remain dormant for looping clips; removing a target clears all inbound links atomically. Nonlooping completion occurs only when the full fixed-phase duration elapses. The next clip begins at its initial frame on that tick; catch-up is split into fixed slices when completion links are present. Movement-edge selection retains its priority; graph commands run in their existing tick order. Chains and cycles of finite one-shot clips advance at most once per entity per tick. No blending or condition-based state machine is implied.

The Visual Logic completion event observes the same full-duration edge, not the pose or renderer. A graph may override the automatic link after switching; one event per entity-local clip and completion, before timers, including catch-up and fixed-step preview. See Visual Logic Specification.

### Authored frame markers (v9)

Library v9 adds `markers` to every v8 clip, array matching the authored frame count, each null or exactly `{id,name}`. A marker has a nonempty UUID unique across the entity-local animation library and a trimmed 1–48 character name; names may repeat on separate frames. Reordering carries marker, region and hold together. Rename keeps UUID, removal clears the marker, duplicating one frame leaves the new frame unmarked, duplicating a clip issues independent UUIDs. The editor displays named markers in thumbnails and inspector; v9 is emitted only if any marker exists. The marker event dispatch uses real fixed ticks, not preview rendering. The first marked frame is visited on the first advancing tick, including after a motion or completion link switches clips. Paused and inactive motion-only cursors do not emit visits. Each boundary crossing visits the newly entered source frame, including reverse and ping-pong traversals and one-frame loop wraps; holds generate no extra visits. If first and entered markers differ, both can be visited in that order on one tick. See Visual Logic Specification.

### Animation lab template

The welcome screen offers a private copy of the bundled 2D-Demo (“2D · Animation lab”) with a robot, idle loop, 6 FPS one-shot pulse (holds 2/3/1) and a peak marker on the second authored frame. P or the HUD button starts a guarded pass. Peak occurs at fixed tick 20, completion at tick 60, then the cursor returns to idle. The graph exposes phase and two event counters in HUD; repeated input while playing does not reset the clip. No C# scripts or physics dependency.

### Transition board

The inspector opens a bounded directed board of all 1–16 entity-local clips, ordered as authored. Each source row shows initial/movement roles, total pass duration, frame/marker counts, and its completion target. Solid arrows denote one-shot links; dashed arrows denote dormant links of looping clips. The warning identifies members of intentional active completion cycles, not paths leading to them. Choosing a source or destination only changes view selection. The private draft edits completion links and default/movement roles, with local undo/redo; applying changed routing commits one scene history entry without modifying any frames, assets, markers or graph files. Locked entities are read-only. Scene identity and lock are rechecked before apply. Visual Logic transitions remain editable in the graph independently.


### Чтение состояния в визуальной логике
Узел «Прочитать состояние анимации» читает фактический курсор активного клипа: исходный кадр и позицию последовательности (с 1), число кадров и длину последовательности, прогресс (целый процент времени с учётом задержек), флаги паузы и завершения (0/1). Зацикленный клип сбрасывает прогресс при переходе через конец; только полный финальный интервал одноразового клипа даёт 100%. Чтение не изменяет курсор, не зависит от рендера и происходит до применения команд одного события. После автоматического перехода следующий запрос видит новый клип. Недоступность выдаёт диагностику GRAPH_ANIMATION.

### Живая диагностика F5
Кнопка «Анимации» в предпросмотре появляется при наличии активных курсоров. Панель показывает объект (имя и короткий UUID), реальное имя активного клипа, текущий кадр/число кадров, позицию/длину последовательности, процент и статус. Она использует тот же снимок, что и узел чтения состояния. Список ограничен первыми 32 курсорами в порядке сцены, остальные учитываются в счётчике. При воспроизведении обновляется не чаще четырёх раз в секунду, на ручном шаге сразу; закрытая панель не собирает снимки и не влияет на игру. В standalone панель отсутствует.

Лаборатория дополнена T (пауза/пуск активного импульса) и R (снимок кадра и процента в двух отдельных HUD-счётчиках); обе команды имеют HUD-кнопки. Условие активного клипа защищает цикл ожидания, чтение реального флага паузы управляет ветвлением, а снимок по запросу не заменяет следы меток/завершения периодическим событием.

## Импорт готового набора из другой сцены

У обычного спрайта без собственных анимаций выберите в инспекторе анимаций
(или палитре команд) «Импорт набора анимаций…». Диалог показывает другие
доступные сохранённые сцены проекта и анимированные объекты с точными UUID.
После явной проверки показаны все клипы, их начальный/двигательный выбор,
переходы по завершению, порядок кадров, atlas-region, выдержки, метки и
проверенные изображения. Импорт всей библиотеки выполняется одним Undo.
Исходные сцены, картинки, скрипты, графы и другие компоненты не меняются.
У каждого нового клипа и каждой метки независимый UUID; внутренние
переходы начального, двигательного и следующего клипа переназначаются.
Внешние графовые привязки и код автоматически не копируются.
Уже анимированный или связанный prefab, скрытая/закреплённая цель
не поддерживаются: никакие существующие клипы не перезаписываются.
Читается только сохранённая сцена (не текущий черновик), с ограничением
16 МиБ, до 256 анимированных объектов; проверяется до 32 уникальных
изображений и суммарно до 64 МиБ, включая исходный спрайт цели.
При подтверждении повторяются проверка точной byte-revision сцены,
изображений и текущей цели; изменения ведут к отказу без правок.

## Переход от аудита спрайтов к сцене и кадру

В штатном аудите спрайтов выберите ресурс, даже отсутствующий. Под
обычным списком известных ссылок показаны точные использования в сценах:
основной спрайт или конкретный клип/кадр/atlas-region. Поиск по сцене,
объекту, клипу, имени файла и UUID ограничивает список до 512 строк;
оригинальный отчёт также сохраняет известные ссылки на prefab, TileMap,
HUD и штампы, без попытки открыть их как объекты сцены. Активный черновик
учитывается вместе с сохранёнными сценами. После явного открытия
перепроверяются UUID сцены, объекта, клипа, индекс кадра, путь и область.
При переходе на другой уровень действует обычное подтверждение
сохранения/отмены; устаревшие ссылки не переключают сцену и не теряют
черновик. Открытие меняет только выбор и раздел инспектора, не ресурсы.

## Копирование полного набора в выбранную группу

В существующем диалоге «Копировать анимацию…» добавлен отдельный
режим «Весь набор». Обычный перенос одного клипа не изменён.
Выберите точный источник из группы (до 64 объектов), включите новый
режим и проверьте весь набор. В отчёте видны начальный и двигательный
клипы, переходы по завершению, число кадров/меток и проверенные
изображения. Для каждой цели требуется обычный спрайт без собственного
набора; отсутствие или недоступность спрайта/области, скрытая,
закреплённая или связанная prefab цель блокирует всё. Проверяются точные
кадры и базовые изображения каждой цели (до 32 уникальных путей и
64 МиБ), повторно сверяются их байты и текущая сцена перед применением.
Каждый получатель получает собственные UUID клипов/меток и независимые
переназначенные default/moving/finish-переходы, без копирования
внешних графов/кода, замены существующего набора или записи ресурсов.
Одна отмена/повтор, затем обычное сохранение сцены.
