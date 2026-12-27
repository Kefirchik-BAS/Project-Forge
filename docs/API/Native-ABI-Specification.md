# Native ABI Specification

**Статус:** Draft 1.2  
**Область:** граница Native C++ ↔ Managed .NET и внутренний bridge Engine Host.

## 1. Цели и ограничения

C ABI — единственная прямая граница Native/Managed. Публичный ABI не раскрывает C++ classes, STL, templates, exceptions, allocator internals или backend handles.

ABI предназначен для контролируемого вызова Native Engine Host из Managed bootstrap/runtime. Это не игровой пользовательский API: разработчики игр используют C# SDK.

## 2. ABI versioning

- ABI version: MAJOR.MINOR. Current implemented additive surface: 1.27.
- Engine Host публикует ABI version при старте.
- Managed bootstrap запрашивает ApiInfo до любого другого вызова.
- Несовпадающий MAJOR — отказ загрузки.
- Новый MINOR допускает добавление функций и полей только при соблюдении struct_size/feature negotiation.
- Удаление функции, изменение layout или семантики — новый MAJOR.
- Каждая функция документирует thread affinity.

## 3. Primitive types

Разрешены:
- uint8_t, uint16_t, uint32_t, uint64_t;
- int32_t, int64_t;
- float, double;
- fixed-layout POD structs;
- opaque handles represented by uint64_t;
- pointer + explicit byte length for call-scoped buffers.

Не используются size_t, long, wchar_t, C++ bool, STL containers, C++ enums with unspecified underlying type, compiler-dependent bitfields.

C ABI booleans use uint8_t with values 0 or 1.

## 4. Core structs

Концептуальный заголовок:

    typedef uint32_t ForgeResult;
    typedef uint64_t ForgeEngineHandle;
    typedef uint64_t ForgeWorldHandle;
    typedef uint64_t ForgeEntityHandle;
    typedef uint64_t ForgeOperationId;
    typedef uint64_t ForgeTextureHandle;

    typedef struct ForgeUuid {
        uint8_t bytes[16];
    } ForgeUuid;

    typedef struct ForgeApiVersion {
        uint32_t struct_size;
        uint32_t abi_major;
        uint32_t abi_minor;
        uint32_t engine_major;
        uint32_t engine_minor;
        uint32_t engine_patch;
    } ForgeApiVersion;

    typedef struct ForgeHostConfig {
        uint32_t struct_size;
        uint32_t flags;
        const char* project_root_utf8;
        uint32_t project_root_length;
        const char* diagnostics_path_utf8;
        uint32_t diagnostics_path_length;
    } ForgeHostConfig;

    typedef struct ForgeTexture2DDesc {
        uint32_t struct_size;
        uint32_t width;
        uint32_t height;
        uint32_t format; /* 1 = RGBA8 */
        uint32_t flags;  /* must be 0 */
    } ForgeTexture2DDesc;

    typedef struct ForgeBuffer {
        uint32_t struct_size;
        const uint8_t* data;
        uint64_t size;
        uint64_t buffer_token;
    } ForgeBuffer;

UUID uses 16 bytes in RFC 9562/network byte order; JSON representations use canonical hyphenated UUID strings. `ForgeHostConfig` input pointers are borrowed for the duration of `Forge_Initialize`; the host copies any values it needs afterward. This fragment fixes type and ownership semantics; the final header must pass ABI layout tests on all target compilers. `ForgeBuffer` зарезервирован для функций, возвращающих Forge-owned bytes; `buffer_token` равен 0 для caller-owned storage. Для Forge-owned storage указатель `data` действителен только до `Forge_ReleaseBuffer(engine, buffer_token)` или `Forge_Shutdown(engine)`.

## 5. Result codes

Стабильные категории:
- FORGE_OK;
- FORGE_INVALID_ARGUMENT;
- FORGE_INVALID_STATE;
- FORGE_UNSUPPORTED_VERSION;
- FORGE_INVALID_HANDLE;
- FORGE_NOT_FOUND;
- FORGE_BUFFER_TOO_SMALL;
- FORGE_PERMISSION_DENIED;
- FORGE_TIMEOUT;
- FORGE_CANCELLED;
- FORGE_OUT_OF_MEMORY;
- FORGE_IO_ERROR;
- FORGE_BACKEND_ERROR;
- FORGE_RESOURCE_EXHAUSTED;
- FORGE_CONFLICT;
- FORGE_INTERNAL_ERROR;
- FORGE_UNSUPPORTED.

Числовые значения назначаются один раз в source-controlled C header `engine/native/abi/include/forge/abi/forge_abi.h` и никогда не переиспользуются; новые коды добавляются только в конец списка. Текст ошибки не является машинным контрактом.

## 6. Initial function groups

### Version and diagnostics
- Forge_GetApiVersion(out_version)
- Forge_GetLastError(buffer, capacity, out_required_bytes)
- Forge_GetDiagnosticId(ForgeUuid* out_diagnostic_id)

`Forge_GetLastError` and `Forge_GetDiagnosticId` read the calling thread's last-error context for its current/most recent Forge ABI session. The context is thread-local, is not owned by an Engine handle, and remains queryable after shutdown; it is replaced by the next ABI failure on that thread. Successful calls do not clear it. `Forge_GetLastError` requires `out_required_bytes`, reports the required capacity including the trailing NUL, returns BUFFER_TOO_SMALL for a null/zero-capacity size query, and does not replace the stored error for expected size queries. `Forge_GetDiagnosticId` returns NOT_FOUND when no prior ABI error exists on the calling thread; identifiers use RFC 9562 UUIDv7 layout and are correlation identifiers, not security tokens. `Forge_GetApiVersion` is process-independent. These three read-only functions and repeated `Forge_Shutdown` for the same session are the only ABI calls permitted after Engine shutdown.

### Engine lifecycle
- Forge_Initialize(config, out_engine)
- Forge_Shutdown(engine)
- Forge_GetEngineState(engine, out_state)

### World lifecycle
- Forge_CreateWorld(engine, config, out_world)
- Forge_DestroyWorld(engine, world)
- Forge_UpdateWorld(engine, world, double frame_delta_seconds, ForgeUpdateResult* out_result) — accumulates elapsed time, performs bounded fixed simulation steps and reports executed steps/backlog clamping/interpolation alpha.
- Forge_StepWorld(engine, world) — advances exactly one fixed simulation step for controlled stepping and deterministic tests.

### Transform and sprite components
- Forge_SetEntityTransform2D / Forge_GetEntityTransform2D
- Forge_SetEntitySprite2D / Forge_GetEntitySprite2D
- Forge_SetWorldPaused

Transform values are finite position, rotation and scale data. Sprite references are normalized project-relative PNG/JPEG paths under Assets/Sprites. Pausing a World preserves its simulation state.

### Graphics resources
- Forge_CreateTexture2D(engine, descriptor, RGBA8 pixels, byte_count, out_texture)
- Forge_DestroyTexture2D(engine, texture)

Texture handles are opaque, Engine-scoped uint64 identifiers. The first supported format is tightly packed RGBA8; uploads are capped at 256 MiB and 16384 pixels per dimension, require the graphics API owner thread and must occur between frames. The caller retains ownership of the input pixel buffer; the renderer copies it before returning. Releasing an unknown or stale handle returns NOT_FOUND. Engine renderer teardown releases any remaining texture resources.

### Scene
- Forge_LoadScene(engine, world, const ForgeUuid* scene_asset_id, flags, ForgeOperationId* out_operation_id) — asynchronous; returns an operation ID.
- Forge_SaveScene(engine, world, destination_utf8, destination_length, ForgeOperationId* out_operation_id) — asynchronous; destination is a normalized project-relative virtual path.

`scene_asset_id` is a stable asset UUID. `destination_utf8` is a normalized project-relative virtual path; absolute paths, device paths, UNC paths and traversal outside authorized project roots are rejected by Platform.Host.

### Entity and component data
- Forge_CreateEntity(engine, world, const ForgeUuid* entity_uuid_or_null, out_entity) — null requests host-generated persistent UUID; duplicate supplied UUID returns CONFLICT.
- Forge_DestroyEntity(engine, world, entity)
- Forge_GetEntityUuid(engine, world, entity, ForgeUuid* out_uuid)
- Forge_GetComponentData(engine, world, entity, component_type_id, uint8_t* output_data, uint64_t capacity_bytes, uint64_t* out_required_bytes)
- Forge_SetComponentData(engine, world, entity, component_type_id, const uint8_t* input_data, uint64_t input_size_bytes)

Component data crosses ABI as versioned serialized payload, not a pointer to native component memory. High-frequency runtime operations use dedicated typed functions only after profiling.

### Renderer surface and runtime loop
- Forge_CreateRenderer(engine, ForgeRenderSurface* surface) — binds a caller-owned native window surface when bgfx is enabled.
- Forge_DestroyRenderer(engine) — releases the graphics device while retaining the Engine session.
- Forge_ResizeRenderer(engine, width, height)
- Forge_GetRendererBackend(engine, buffer, capacity, required_bytes)
- Forge_BeginFrame(engine)
- Forge_RenderFrame(engine, world)
- Forge_EndFrame(engine)

### Resource and shutdown
- Forge_ReleaseBuffer(engine, buffer_token)
- Forge_GetOperationInfo(engine, operation_id, out_info)
- Forge_CancelOperation(engine, ForgeOperationId operation_id)
- Forge_GetDiagnosticReport(engine, diagnostic_id, out_utf8_json_buffer)

The [Native ABI Function Catalog](Native-ABI-Function-Catalog.md) is the authoritative proposed signature inventory for ABI 1.1, including exact C declarations, numeric result codes, struct layouts, thread affinity and operation/buffer lifetime. This overview must remain semantically aligned with that catalog; neither document is frozen until cross-document review, contract tests and TDD approval.

## 7. Buffer ownership

- Input buffers are borrowed for the duration of the call and are never retained unless the API explicitly states otherwise.
- Output buffers are caller-owned when caller provides storage.
- If Forge allocates output, it returns a ForgeBuffer with a non-zero opaque buffer_token and requires Forge_ReleaseBuffer(engine, buffer_token).
- Forge_Shutdown releases and invalidates any remaining Forge-owned buffer tokens; callers must not use their data pointers afterward.
- A pointer returned by a function must never be freed by the caller using CRT/free/delete.
- ForgeBuffer.data is borrowed read-only memory; its lifetime is bounded by the associated token and Engine session.
- Buffer size is always explicit; UTF-8 is used for text.
- BUFFER_TOO_SMALL returns required size without partial mutation.

## 8. Handles

Opaque handles are values, not pointers. Internally they include type and generation validation. The caller must not inspect or construct their bit layout. A handle becomes invalid after destroy/shutdown and stale use returns FORGE_INVALID_HANDLE.

## 9. Thread affinity

Each function is annotated with one thread-affinity value:
- AnyThread;
- EngineThread;
- SimulationThread;
- RenderThread.

Concurrency safety is documented separately as ThreadSafe, SerializedByEngine or WorldLocked; affinity does not imply thread safety. Calls from the wrong thread return FORGE_INVALID_STATE in debug and diagnostic builds. No function silently blocks the UI thread on GPU or simulation work.

## 10. Exceptions and callbacks

- C++ exceptions are caught before ABI return.
- Managed exceptions are caught before returning through reverse P/Invoke.
- Native callbacks into Managed code use registration tokens and explicit unregister.
- Callback execution thread is documented.
- Callback reentrancy is disabled unless explicitly stated.
- Callback lifetime is terminated before CLR shutdown.

## 11. Acceptance tests

- ABI header compiles as C and C++;
- struct sizes/offsets match generated assertions;
- P/Invoke source-generated interop smoke test passes;
- invalid/stale handles return stable errors;
- undersized output buffer returns required size safely;
- no exception crosses ABI;
- repeated initialize/shutdown is deterministic;
- incompatible major ABI is rejected;
- thread-affinity violations produce diagnostics.

## 11. Implemented ABI surface

The public header and standalone forge_abi bridge are implemented as a draft ABI 1.1 slice. The following functions currently have exported definitions and runtime tests: Forge_GetApiVersion, Forge_GetLastError, Forge_GetDiagnosticId, Forge_Initialize, Forge_Shutdown and Forge_GetEngineState. Forge_Initialize creates one active Engine session per process, opens the root-scoped Platform.Host filesystem and completes EngineHost journal recovery before returning a ready handle. Forge_Shutdown is idempotent and stops EngineHost modules before releasing the session.

World, scene, entity, component, operation and Forge-owned diagnostic-buffer functions have differing implementation coverage; frame functions now have exported definitions. Optional renderer initialization, resize and backend query are implemented behind the opt-in bgfx build flag. In builds without bgfx, renderer calls return FORGE_UNSUPPORTED. The standalone forge_abi bridge is built as both a static test library and a shared native library (DLL on Windows, SO on Linux). The .NET 10 BuildProbe uses source-generated Cdecl P/Invoke to verify version query, Engine initialization, READY state, idempotent shutdown, stale-handle rejection and thread-local diagnostics. The complete managed game/runtime wrapper remains pending. Windows and Linux C/C++ ABI layout tests pass; macOS/BSD host support remains pending.

### Forge_DrawSprites (ABI 1.3)

Вызывается между Forge_BeginFrame и Forge_EndFrame в потоке владельца. Камера задаётся центром и положительным масштабом. Массив ForgeSpriteDraw (40 байт на элемент, flags = 0) заимствуется на время вызова. Максимум 4096 элементов. Порядок внутри слоя стабилен, поворот в градусах по часовой стрелке, цвет 0xRRGGBBAA с непреумноженной альфой. Без bgfx возвращается FORGE_UNSUPPORTED.


### Forge_DrawSpriteRegions (ABI 1.12)

Отдельная команда 56 байт: прежняя ForgeSpriteDraw 40 байт и четыре float UV (u0, v0, u1, v1), конечные и неубывающие в [0,1]; совпадающие границы позволяют растянуть один texel. Координаты геометрии, цвет, alpha, порядок слоёв и камера не меняются; в одном batch могут быть разные регионы одной текстуры. Старая функция сохраняет UV 0,0–1,1 и прежний ABI. Лимит 4096, активный кадр и поток владельца; без renderer — UNSUPPORTED. ABI 1.13 добавляет к команде региона sprite.flags: bit 0 (FLIP_X), bit 1 (FLIP_Y), отражение по осям текстуры до поворота геометрии. ABI 1.14 добавляет bit 2 (ADDITIVE): RGB источника × alpha плюс RGB назначения; отдельное смешивание alpha, порядок слоёв сохраняется. Остальные биты и любые ненулевые flags старого Forge_DrawSprites запрещены; размер и UV неизменны.

### Transform3D и создание 3D-сущностей (ABI 1.16)

Новый 80-байтовый `ForgeTransform3D`: uint32 size/reserved (reserved=0), девять double XYZ позиции, Эйлер X/Y/Z в градусах и XYZ масштаба. Y-up; локальный масштаб, вращения X затем Y затем Z, затем перенос. Конечные координаты ±100, углы ±360, масштаб [0.05,20], совпадают с настройками авторинга. `Forge_CreateEntity3D` создаёт сущность с единственным Transform3D (нулевой указатель позы = identity; UUID опционален). Можно смешивать 2D и 3D сущности в одном World; прежняя `Forge_CreateEntity` сохраняет Transform2D в обоих видах World. `Forge_SetEntityTransform3D` заменяет только существующий компонент; `Forge_GetEntityTransform3D` читает его в caller-owned struct. Мьютекс World; для создания/удаления нужен Running, изменение позы возможно на safe point Running/Paused; проверка handle/UUID/layout, отсутствующий тип = NOT_FOUND. При ошибке создания output handle 0; чтение не изменяет буфер при отказе. 3D-only entity не принимает Sprite2D/Transform2D/физику 2D. Встроенный ECS type ID 0x4652470000000003 schema v1; снимок содержит 72 байта явных little-endian double, не POD-память. Старые ABI поля/экспорты не меняются. Пока без 3D-солвера, hierarchy или автоматической загрузки авторских сцен в ECS.

### Forge_DrawMeshes3D (ABI 1.15)

Новая функция не меняет прежние команды. ForgeCamera3D — 56 байт / align 4: размер, flags=0, eye/target/up XYZ, вертикальный FOV, near и far. ForgeMeshVertex3D — 16 байт / align 4: XYZ float, RGBA uint32 (alpha=255). UInt16 индексы одной непрозрачной пачки, максимум 65535 вершин / 196608 индексов, кратных 3; обе длины 0 допустимы. Владелец потока, активный кадр, валидные указатели, копирование и полная проверка перед отправкой, без хранения указателей. Камера right-handed Y-up, локальный −Z вперёд, пределы координат ±10⁶, FOV 1–179°, near ≥0.001, far > near и ≤10⁷. Одна непустая 3D-пачка на кадр и независимый 2D-слой. Нет backend — UNSUPPORTED, неправильное состояние — INVALID_STATE, неверные аргументы — INVALID_ARGUMENT, ошибка backend/повторная 3D-пачка — BACKEND_ERROR.



### Цифровой ввод (ABI 1.4)

Четыре новых вызова: Forge_ConfigureDigitalInput, Forge_QueueInputFocus,
Forge_QueueInputButton, Forge_GetDigitalAction. Контекст принадлежит World,
закрывается вместе с ним и сериализуется с симуляцией. Снимок публикуется
перед каждым UpdateWorld/StepWorld без повторного потребления на каждом
fixed substep. Формат и коды перечислены в Native ABI Function Catalog.
Адаптер окна и публичный C# SDK пока не подключены; API не опрашивает ОС.

### Экспериментальная физика 2D (ABI 1.5)

Новые экспорты доступны во всех сборках, но backend активируется только при `FORGE_ENABLE_BOX2D=ON`; без него возвращается FORGE_UNSUPPORTED. World владеет решателем, тело принадлежит конкретной сущности этого мира. Гравитация, размеры тел, скорости и импульсы задаются в SI, положение ECS преобразуется через units_per_metre, угол в градусах. Встроенный solver stage исполняется между FixedUpdate и PhysicsSync, включая одиночный шаг. Пока тело прикреплено, прямой SetEntityTransform2D отклоняется для сохранения единственного источника состояния. См. каталог функций; экспериментальный F5 и SDK читают состояние тела, native события и полноценная сериализация физических компонентов ECS остаются будущими этапами.

### Контакты Physics 2D (ABI 1.6)

Forge_GetPhysicsContacts2D — read-only снимок уникальных EntityHandle по фактическим solver contacts последнего завершённого fixed step (в том числе F6). Не AABB и не геометрический overlap: Box2D использует speculative contact points, которые могут быть разделены. Сенсоры и manifold, подавленные pre-solve, исключены. Удаление тела немедленно удаляет его из последующих запросов. Лимит 4096 raw pairs и ёмкости буфера; при превышении лимита RESOURCE_EXHAUSTED, при коротком буфере BUFFER_TOO_SMALL и требуемый размер без частичной записи. OFF сохраняет экспорт и возвращает UNSUPPORTED. Старые сигнатуры и layout 1.5 не изменены; события enter/exit — отдельный этап.


### Сенсоры Physics 2D (ABI 1.7)

`Forge_GetPhysicsSensorOverlaps2D(engine, world, sensor, buffer, capacity, required_count)` дополняет ABI 1.6 без изменения прежних сигнатур. Читает объединение посетителей всех sensor-shapes тела из поддерживаемого Box2D снимка последнего завершённого шага (включая F6). Исключает другие сенсоры и уничтоженные формы; учитывает маски и фильтры, дедуплицирует тела, сортирует EntityHandle. Это не произвольный геометрический overlap/raycast и не очередь событий. Лимит 4096 raw overlaps суммарно по формам; правила размера, ошибок и атомарного заполнения буфера совпадают с Forge_GetPhysicsContacts2D. Тело без sensor-shapes возвращает INVALID_ARGUMENT; при сборке OFF сохраняется экспорт с UNSUPPORTED.

### Запрос отрезка Physics 2D (ABI 1.8)

`Forge_RaycastPhysics2D(engine, world, const ForgePhysics2DRay* query, ForgePhysics2DRayHit* out_hit)` — read-only запрос ближайшего пересечения конечного отрезка с текущей геометрией native solver. Не шаг, не контактный snapshot, не событие. Можно запрашивать до первого шага и на паузе. Вход: 56 байт (size/layer/mask/flags, ignore_entity, start_x/start_y/end_x/end_y); выход: 48 байт (size/hit, entity, position_x/position_y, normal_x/normal_y/fraction, reserved). Координаты double в world units; нормаль float, наружная, fraction в (0, 1]. Выход hit=0 означает успешный промах, остальные поля кроме struct_size нулевые. Слои 0–7, маска 0–255, взаимное соответствие категории/маски луча и формы. Только флаг INCLUDE_SENSORS допускает сенсоры. Ignore=0 ничего не исключает, иначе handle живой сущности данного мира (даже без тела). Формы, начально содержащие origin, и fraction=0 исключены. При равных fraction порядок BodyId, затем ShapeId; native SI bound ±100000 m на координату, минимальная длина 0.0001 m и максимум 4096 raw reported candidates. Ошибка размера, ручки, аргументов, отсутствие solver или исчерпание бюджета не изменяют выход; успешный запрос пишет только известный prefix. При сборке OFF сохраняется экспорт с UNSUPPORTED. Старые ABI-layout и экспорты не меняются.


### Геометрический запрос области Physics 2D (ABI 1.9)

`Forge_OverlapPhysicsArea2D(engine, world, const ForgePhysics2DArea* query, buffer, capacity, required_count)` читает актуальное перекрытие ориентированного прямоугольника с формами Box2D через narrow phase, включая начальное перекрытие и касание в пределах допуска backend; не broad-phase AABB, не контактный снимок и не событие. Можно читать до первого шага и на паузе. Вход 64 байта: size/layer/mask/flags (uint32), ignore_entity (uint64), center_x/center_y/half_extent_x/half_extent_y/angle (double). Центр и полуразмеры в world units, угол в радианах; после пересчёта центр ±100000 m, полуразмеры 0.01–1000 m, угол ±100 rad. Взаимные слои 0–7 и маски 0–255; флаг INCLUDE_SENSORS включает сенсорные формы; ignore=0 или живой EntityHandle этого мира. Уникальные живые EntityHandle отсортированы по возрастанию; до 4096 сообщённых форм (до дедупликации) и элементов буфера. При недостаточной ёмкости устанавливается только required_count и возвращается BUFFER_TOO_SMALL, при пустом результате count=0; ошибки, включая короткий struct_size и RESOURCE_EXHAUSTED, не меняют выходы. NULL buffer разрешён только при capacity=0. OFF сохраняет экспорт с UNSUPPORTED. Старые ABI-layout и экспорты неизменны; Managed SDK-18 читает через IWorld.TryOverlapArea2D; VL-27 использует тот же ABI в условии области.


### Соединения расстояния Physics 2D (ABI 1.10)

Три аддитивных экспорта: `Forge_CreatePhysicsDistanceJoint2D(engine, world, description, out_joint)`, `Forge_GetPhysicsDistanceJoint2D(engine, world, joint, out_state)`, `Forge_DestroyPhysicsJoint2D(engine, world, joint)`. JointHandle uint64, ноль недопустим, ID не переиспользуются; валиден только в создавшем World. Две разные живые сущности с native-телами, хотя бы одно dynamic; удаление тела или сущности инвалидирует все инцидентные соединения, уничтожение мира освобождает их. Создание/удаление выполняются под блокировкой World в безопасной точке, чтение не делает шаг. Описание 72 байта: size/flags, две EntityHandle, четыре double координаты локальных якорей от начала тела и double rest_length в world units, float hertz/damping. Якоря не масштабируются ABI автоматически, после пересчёта ±1000 m; длина 0.02–1000 m, hertz 0–30 (пружина 0.1–30), damping 0–1. Флаги SPRING=1, COLLIDE_CONNECTED=2; моторы, limits и разрыв пока отсутствуют. Snapshot 40 байт: size/flags, две EntityHandle, rest_length/current_length double world units. Capacity 4096 соединений/World, RESOURCE_EXHAUSTED при заполнении. При ошибках размер/ручка/аргумент/solver выход не изменяется. OFF сохраняет экспорты с UNSUPPORTED; прежние структуры и сигнатуры неизменны.


### Угловое управление Physics 2D (ABI 1.11)

`Forge_SetPhysicsAngularVelocity2D(engine, world, entity, float radians_per_second)` и `Forge_ApplyPhysicsAngularImpulse2D(engine, world, entity, float impulse)` управляют только живым dynamic-телом текущего World с незаблокированным вращением и положительным моментом инерции. Единицы rad/s и kg·m²/s, диапазон входа ±10000; импульс отклоняется также при превышении результирующей скорости ±10000 rad/s. Ноль останавливает вращение в первой функции. Состояние Box2D меняется сразу, ECS-поворот — после fixed tick или F6; линейное движение не меняется. Недопустимые тела/значения не модифицируются, off-сборка сохраняет exports с UNSUPPORTED. Старые ABI структуры и функции не изменены.

### Native Physics3D (ABI 1.17)

Additive optional Jolt extensions: Forge_EnablePhysics3D, Forge_AttachPhysicsBody3D, Forge_DetachPhysicsBody3D, Forge_GetPhysicsBody3DState, Forge_SetPhysicsBody3DVelocity, Forge_ApplyPhysicsBody3DImpulse. The 60 Hz 3D World owns the solver and all entity bindings. Explicit pre-scaled box/sphere geometry is in metres; the attached Transform3D is solver-authoritative until detach. Fixed-step and paused single-step publish equivalent Euler poses and preserve render scales. Caller-owned versioned structures are 16/60/60 bytes (config/description/state), align 4; the state contains XYZW quaternion and velocity vectors. No mutation of output on rejection. OFF retains all six exports and returns FORGE_UNSUPPORTED. See Physics-Specification for supported ranges and limitations.

### Native Physics3D motion extension (ABI 1.18)

Forge_AttachPhysicsBody3DWithMotion accepts the unchanged 60-byte 1.17 description and a separate 24-byte, align-4 ForgePhysics3DMotionDesc (size, angular velocity XYZ in rad/s, linear and angular damping in inverse seconds). Creation validates both before publication. Forge_SetPhysicsBody3DAngularVelocity and Forge_ApplyPhysicsBody3DAngularImpulse affect dynamic bodies only, in world axes; see Physics-Specification for bounds. Older entrypoints retain their exact behaviour. With Jolt OFF all three return FORGE_UNSUPPORTED.

### Native Physics3D segment query (ABI 1.19)

Forge_QueryPhysics3DSegment accepts ForgePhysics3DSegmentQuery (40 bytes; size, mask, ignored entity or zero, start and end XYZ) and caller-owned ForgePhysics3DSegmentHit (48 bytes; size, hit flag, entity, fraction, point XYZ, normal XYZ, reserved zero). Static/dynamic mask bits 1/2. Result is deterministic for equal fractions; no hit is success. Invalid inputs and unavailable backend leave the output unchanged, OFF returns FORGE_UNSUPPORTED. The query operates on the live solver, not renderer geometry; see Physics-Specification for bounds.

### Native Physics3D sphere overlap query (ABI 1.20)

`ForgePhysics3DSphereQuery` is 32 bytes (size/mask, optional ignored entity at offset 8, centre XYZ and radius at offset 16). `Forge_OverlapPhysicsSphere3D` uses current Jolt narrow-phase solids, including passive/sleeping bodies. Centre components ±1000 metres, radius 0.025–100 metres, mask 1 static / 2 dynamic / 3 both. Ignore is zero or an attached live entity in the same World. Sorted unique live entity handles (max 256) are written only after the entire result validates. A null buffer is allowed with capacity zero; a miss returns OK with required_count zero. If capacity is insufficient, BUFFER_TOO_SMALL writes only required_count; other failures leave result buffer and count unchanged (including undersized query struct). Invalid entity ownership, absent body and solver unavailable are distinguished. The read-only query neither advances the world nor creates or mutates a body. This is a geometric overlap, not a contact event; Jolt's default collision tolerance applies. Optional OFF build retains the symbol and returns UNSUPPORTED without output writes.

### Native Physics3D last-step contacts (ABI 1.21)

`Forge_GetPhysicsBody3DLastStepContacts(engine, world, entity, buffer, capacity, required_count)` reports sorted unique live counterpart Entity handles from Jolt's last successfully completed solve, for one attached 3D body. No tick or wake is performed. Before the first step, an empty list is successful. Inactive/sleeping pairs may be absent; the solver cache may include speculative contacts. This is neither a geometric overlap nor persistent collision enter/exit state. Destroyed/detached bodies are not published, even prior to the next tick. Capacity is bounded by 256 handles; a null buffer with zero capacity can discover the count, undersize writes only `required_count`, other error paths leave both outputs unchanged. Foreign/stale handles, a missing body, invalid world and failed solver return errors. Builds without Jolt retain the symbol and return `FORGE_UNSUPPORTED`.

### Native Physics3D cylinder (ABI 1.22)

Shape code 3 adds a local Y-axis circular cylinder for both existing attach entrypoints. Only radius and half_y define its pre-scaled dimensions (0.025–10 m each); render scale and unused half_x/half_z do not affect the solver. Existing layouts and entrypoints are unchanged. Jolt uses the convex cylinder for contacts, segment hits and sphere overlap. Disabled builds return FORGE_UNSUPPORTED; clients must require ABI minor 22 before sending code 3.

### Native Physics3D capsule (ABI 1.23)

Shape code 4 defines a local Y-axis capsule for both attach entrypoints. Radius and half_y (distance from origin to cap centre) each range 0.025–10 m; total height is 2 × (half_y + radius). Visual scale and half_x/half_z do not affect native geometry. The existing descriptors and symbols are unchanged. Jolt uses the real capsule for contacts, segment intersections and sphere overlaps; OFF returns UNSUPPORTED. Clients require ABI minor 23 before sending shape 4.

### Native Physics3D rotation locks (ABI 1.24)

`Forge_AttachPhysicsBody3DConstrained(engine, world, entity, description, motion, rotation_locks)` uses the existing body and motion descriptors without layout changes. Mask bits 1/2/4 lock world angular X/Y/Z; all translations remain free; zero behaves like the 1.18 entrypoint. Unknown bits, nonzero mask on a static body and nonzero initial angular speed along a locked axis are invalid. Jolt constrains angular velocity and torque during actual solve; existing angular velocity/impulse commands may have their locked components suppressed. This constrains world angular motion, not arbitrary Euler angles. The initial orientation is preserved, so an initially upright capsule with X/Z locked may yaw but not tip. Optional OFF returns UNSUPPORTED.

### Native Physics3D downward support query (ABI 1.25)

`Forge_QueryPhysics3DGround` casts the live source collider along world −Y without stepping or mutating the world. `ForgePhysics3DGroundQuery` (24 bytes) contains struct size, static/dynamic mask (1/2/3), world-owned source entity, distance in metres [.005, 2], and upward unit-normal Y threshold [.05, 1]. `ForgePhysics3DGroundHit` (48 bytes) contains size, hit flag, counterpart entity, fraction [0,1], world contact point on counterpart, upward unit normal and reserved zero. Self excluded; initial contact may give fraction 0. Nearest qualifying support is selected from actual Jolt narrow-phase results, stable tie by body ID. On a completed miss: hit/entity zero, fraction 1, point and normal zero. Invalid, foreign, detached or unavailable handles, malformed sizes and queries return errors without writing output; Jolt-disabled returns UNSUPPORTED. No ABI 1.24 layout changes.

### Native Physics3D persistent pair snapshots (ABI 1.26)

`Forge_GetPhysicsBody3DContacts(engine, world, entity, contact_set, buffer, capacity, required_count)` is additive. Set values `FORGE_CONTACT3D_ACTIVE` (0), `FORGE_CONTACT3D_BEGAN` (1) and `FORGE_CONTACT3D_ENDED` (2) expose sorted unique live counterpart handles. The Jolt listener records pairs observed during a successful fixed solve; previously confirmed pairs are retained while both participants are inactive (static bodies are inactive). An awake solve without a pair publishes separation. These are symmetric persistent solver pairs, not exact geometric overlap; speculative contacts are possible. Began/Ended describe only the latest completed fixed tick, do not consume state and are empty before the first tick. Structural detach/destruction immediately removes both partners from every set without emitting stale handles. The ABI 1.21 last-step cache query retains its old meaning. Capacity <=256; null with zero capacity supported, shortage updates only required_count, other failures preserve outputs. Invalid set/world/body, or failure of the solver, returns an error. Jolt OFF preserves the symbol and returns UNSUPPORTED.


### Native Physics3D collision filters (ABI 1.27)

`Forge_AttachPhysicsBody3DFiltered` extends the atomic constrained attach with a separate align-4, 16-byte `ForgePhysics3DFilterDesc` (struct_size, collision_layer, collision_mask, reserved; four uint32 values). Layer indices 0–7 and masks 0–255 are validated before attachment, reserved must be zero, and both motion and filter pointers are required. Invalid descriptors leave the entity unattached. Rotation locks and all existing body/motion validation remain unchanged. Older attach entrypoints continue using category 0 and mask 255; default scenes are unaffected. A zero mask prevents physical contact, not geometric inspection. Ground-support queries respect mutual categories; segment/sphere inspection retains static/dynamic masks. Jolt-disabled builds return FORGE_UNSUPPORTED without reading any supplied descriptor. No existing structure or symbol changes.

### Native Physics3D static sensors (ABI 1.28)

`Forge_AttachPhysicsSensor3D` requires an existing 3D entity, enabled Jolt solver, static `ForgePhysics3DBodyDesc` and `ForgePhysics3DFilterDesc`; no additional motion or rotation-lock descriptors. The same shape, density, reserved, bounds, alignment, category and mask validation applies. Trigger acquisition is atomic and consumes one body slot; legacy attaches stay solid. `Forge_GetPhysicsBody3DSensorContacts` uses the existing 0/1/2 Active/Began/Ended values and sorted, non-consuming counterpart snapshot. Both the sensor and dynamic participant may query; other bodies return zero pairs. Destruction/detach invalidates pairs immediately, sleep does not invent exits. Insufficient capacity only writes required_count; other errors leave outputs intact. No sensor participates in ordinary solid contacts, segment/sphere inspection or ground support. Queries operate on completed discrete ticks, not continuous high-speed traversal. Jolt OFF exports return FORGE_UNSUPPORTED without reading descriptors or touching caller outputs. No existing ABI layout changes.

### Native Physics3D distance joints (ABI 1.29)

`ForgePhysics3DJointHandle` is a nonzero, opaque uint64 value, world-owned and invalidated by explicit removal, either endpoint detach/destruction, or world shutdown. 2D and 3D native physics IDs reserve disjoint halves of the opaque ID space; stale IDs never alias new allocations. `ForgePhysics3DDistanceJointDesc` is 64 bytes, alignment 8: size/reserved at 0/4, two EntityHandles at 8/16, first/second local COM anchors at 24/36, rest_length/hertz/damping_ratio at 48/52/56 and reserved2 at 60. Both reserved fields must be zero; endpoints are distinct live attached solids, at least one dynamic. Anchors finite ±100 m, length .025–200 m, rigid 0 Hz and damping 0, spring .1–30 Hz and damping 0–1. Collision category/mask semantics remain unchanged.

`Forge_CreatePhysicsDistanceJoint3D` uses the world's synchronized solver, rejects missing bodies (NOT_FOUND), foreign entities (INVALID_HANDLE), invalid descriptors (INVALID_ARGUMENT), small input (BUFFER_TOO_SMALL), and capacity (RESOURCE_EXHAUSTED, 512 joints). Handle is written only on success. `Forge_GetPhysicsDistanceJoint3D` writes a 64-byte state (alignment 8), size/reserved and entity handles at the same offsets, world anchors at 24/36, rest/current length and frequency/damping at 48/52/56/60. No read consumes or advances a tick, no write on any failure. A larger state buffer receives only the known prefix. `Forge_DestroyPhysicsJoint3D` does not destroy bodies. Faulted solver rejects joint commands/snapshots; detachment frees dependent constraints internally. All three are exported with Jolt OFF and return UNSUPPORTED without dereferencing any input or modifying any output.

### Native 2D presentation snapshot (ABI 1.30)

The optional read-only `Forge_GetSnapshot2D` entry point batches at most 128
existing Transform2D and optional Sprite2D values under a single World lock.
It does not advance simulation or access resources on disk. A fixed caller-owned
568-byte record contains the exact pose plus the bounded UTF-8 path; no pointer
or native storage escapes. See [the function catalog](Native-ABI-Function-Catalog.md#batched-2d-presentation-read-abi-130)
for layout, capacity, error and ordering guarantees. Existing separate getters
stay supported; older runtime packages use the legacy read path.
