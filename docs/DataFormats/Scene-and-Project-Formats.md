# Scene and Project Data Format Specification

**Статус:** Draft 1.0  
**Форматы:** .forgeproj, .forgeScene, .forgePrefab.

## 1. Общие правила

- UTF-8 JSON для редактируемых manifest/scene/prefab данных.
- Каждая сущность данных имеет schema version.
- UUID — постоянная идентичность; путь не является идентичностью.
- Порядок полей не имеет семантического значения.
- Числа сериализуются без локализованных разделителей.
- Даты/время — ISO 8601 UTC, если временная метка действительно нужна.
- Неизвестные поля сохраняются при round-trip.
- Невалидный файл не перезаписывает исходный файл автоматически.

## 2. Project manifest (.forgeproj)

Обязательные поля:
- format: "forge-project";
- schema_version;
- project_id;
- name;
- engine_version_range;
- default_scene;
- asset_roots;
- scripting;
- build_profiles;
- settings.

Необязательные:
- description;
- author;
- tags;
- editor_workspace (optional);
- custom metadata.

Machine-specific absolute paths запрещены в portable project manifest. Локальные настройки хранятся отдельно в .forge/local/.

## 3. Scene (.forgeScene)

Обязательные поля:
- format: "forge-scene";
- schema_version;
- scene_id;
- name;
- settings (scene-local settings);
- entities.

Entity:
- id (UUID);
- name;
- parent_id (nullable);
- enabled;
- components.

Component:
- type_id;
- schema_version;
- data.

Resource reference:
- asset_id (UUID);
- optional subresource_id;
- optional fallback metadata.

### Авторинг примитивов 3D (Scene3D-01)

Необязательная настройка `settings["forge.primitives3d"]`: объект `{"version":1,"items":[...]}`. Поля элемента: UUID `id`, `name`, `enabled`, `kind` (cube/plane/sphere/cylinder), тройки чисел `position`, `rotation` (градусы), `scale` и целый `rgb`. Максимум 128 элементов. UUID уникальны внутри этого набора и получают новые значения при дублировании сцены. Семантический валидатор дополнительно отвергает пустые/пробельные имена, управляющие символы, нечисловые/неограниченные значения и дубли UUID. Отсутствие настройки эквивалентно пустому списку. Не является компонентом 2D сущности и пока не участвует в игровом рантайме.

Необязательная настройка `settings["forge.camera3d"]`: объект `{"version":1,"eye":[4,3,7],"target":[0,0,0],"fov":55,"near":0.1,"far":100}`. Отсутствие означает авто-вписывание. Координаты ±1000, FOV 15–100°, near 0.01–100, far ≤10000 и >near+0.01. Семантический валидатор исключает совпадающую позицию/цель и почти вертикальное направление взгляда; дублирование сцены сохраняет настройки камеры.

Версия 2 камеры добавляет обязательный `follow_id` — непустой UUID существующего объекта именно в 3D-коллекции текущей сцены. При отсутствии привязки запись остаётся v1. При копировании сцены ссылка переназначается; удаление цели снимает привязку. Версия 3 добавляет обязательное `horizontal_follow: true`: камера смещается только по XZ, сохраняя исходные высоты позиции и цели при прыжках. Обычное следование остаётся v2, неподвижная камера — v1.


Встроенные `sphere` (224 треугольника) и `cylinder` (64) не используют файлы. Геометрия имеет единичные размеры и меняется общим XYZ-масштабом; действует общий бюджет 8192 треугольников. При добавлении физики сфера получает сферический коллайдер, цилиндр — настоящий цилиндрический коллайдер с ABI 1.22. Коллайдер остаётся самостоятельным: неравномерный визуальный масштаб не превращает сферический коллайдер в эллипсоид.

Для импортированных OBJ набор `forge.primitives3d` версии 2 сохраняет поле `asset` у каждого элемента: `kind: "obj"` требует прямой путь `Assets/Meshes/имя.obj`; у kind cube/plane значение null. v1 остаётся форматом процедурных примитивов. Модель не встраивается в JSON, и экспорт копирует только проверенные ссылочные OBJ; отсутствие файла указывается в диагностиках.

Коллекция v3 добавляет обязательную для каждого элемента тройку `angular_velocity` (градусы/с по каждой оси, −360…360), сохраняет правила v2 для `asset`. При ненулевой скорости любого объекта запись использует v3; при нулевых скоростях снова v1/v2. Старые v1/v2 читаются с нулевой скоростью. Значения являются авторскими начальными настройками кинематического вращения, а не физикой.

Коллекция v4 добавляет к полям v3 обязательное число `control_speed` в диапазоне 0…20 (ед./с, ноль отключает движение). Если скорость хотя бы одного объекта положительна, запись использует v4. При всех нулевых скоростях остаётся минимально необходимая v1/v2/v3. Старые версии читаются с нулевой скоростью управления.

Коллекция v5 добавляет к каждому элементу v4 обязательное поле `body`: null или объект с полями `motion` (static/dynamic), `shape` (box/sphere/cylinder/capsule), `half_extent` (XYZ) и `radius` (0.025…10 м), `velocity` (XYZ, ±100 м/с; static = нулевой вектор), `density` (0.1…10000 кг/м³), `friction`, `restitution` (0…1), `gravity_factor` (0…4). Все поля обязательны даже с неиспользуемым соответствующим размером. Для cylinder учитываются только radius и half_extent[1]; требуются Jolt и ABI 1.22. Для capsule эти же поля задают радиус и расстояние до центра полусферы (высота = 2 × (Y + radius)); требуется ABI 1.23 с Jolt. При ненулевом body поля angular_velocity и control_speed равны нулю; физический мир владеет позой. Размеры коллайдера независимы от визуального масштаба. Авторинг пишет v5 только если настроено хотя бы одно тело; v1–v4 остаются совместимыми.



## 4. Prefab (.forgePrefab)

Prefab имеет prefab_id, schema_version, root entity graph и overrides. Instance хранит prefab_id и override set. Обновление prefab не должно молча уничтожать локальные overrides. Conflict показывается в editor.

## 5. Ссылки

Ссылки на сущности одной сцены могут использовать UUID. Межсценовые ссылки должны иметь явный asset/scene reference. Циклические hard references запрещены, если для конкретного типа не определено разрешение цикла.

## 6. Сохранение

1. Validate in-memory snapshot.
2. Serialize to temporary file.
3. Flush/close.
4. Atomic replace where filesystem supports it.
5. Update project journal.
6. Mark document clean only after successful replacement.

Если atomic replace недоступен, применяется backup + replace strategy.

## 7. Миграции

- Каждая миграция имеет fromVersion/toVersion и deterministic transformation.
- Перед миграцией создаётся backup.
- Миграция сначала выполняется на копии и валидируется.
- Downgrade не обещается; старый редактор должен показать несовместимость, а не переписывать файл.
- Migration log хранит изменённые assets и версии.

## 8. Минимальный пример project manifest

```json
{
  "format": "forge-project",
  "schema_version": 1,
  "project_id": "00000000-0000-4000-8000-000000000001",
  "name": "Sample Game",
  "engine_version_range": ">=0.1.0 <0.2.0",
  "default_scene": "00000000-0000-4000-8000-000000000010",
  "asset_roots": ["Assets"],
  "scripting": {
    "language": "CSharp",
    "sdk_version": "0.1"
  },
  "build_profiles": ["Development", "Release"]
}
```

Это illustrative schema sample. Machine-readable JSON Schema находятся в каталоге `schemas/`; serializer обязан проходить schema validation tests.

## 9. Machine-readable schemas

- `schemas/forgeproj.schema.json`
- `schemas/forgeScene.schema.json`
- `schemas/forgePrefab.schema.json`
- `schemas/forgeGraph.schema.json`

Схемы используют JSON Schema Draft 2020-12. Форматные ключи сериализуются в snake_case. Неизвестные пользовательские поля разрешены только в специально предусмотренных metadata/data objects; обязательные structural objects валидируются строго.

## 10. Acceptance tests

- create/save/load project round-trip;
- scene entity UUIDs preserved;
- unknown fields preserved;
- invalid schema rejected without overwrite;
- migration backup restored on failure;
- prefab overrides survive upstream prefab change;
- portable project contains no accidental absolute local paths.

### Реализованный компонент соединения расстояния 2D

`forge.physics2d.distance_joint`, schema_version=1, одно соединение на объект-владелец. data: `target` (UUID второго объекта в той же сцене), `anchor_x`, `anchor_y`, `target_anchor_x`, `target_anchor_y` (double, локальные от начала тела, ±50000 мировых единиц, не зависят от sprite scale), `length` (1–50000 world units), `spring` (bool), `hertz` (0–30, для spring 0.1–30), `damping` (0–1), `collide_connected` (bool). Обе сущности имеют не-триггерные коллайдеры, хотя бы одно dynamic; ID разные, ≤4096 на сцену. Отключение тела приостанавливает связь при запуске. Создание всех тел до joints; несовместимый или неизвестный target отклоняется. Удаление тела или изменение коллайдера удаляет несовместимые ссылки в той же истории undo; копирование группы переназначает только внутренние ссылки (внешние удаляются), дублирование сцены переназначает все ссылки. Одиночный prefab не поддерживает scene-local joint. Требуется Box2D ABI 1.10 или новее.

### 3D-тела: расширение motion v6

`forge.primitives3d` v6 сохраняет прежние элементы v5, но каждый ненулевой `body` дополнительно содержит `angular_velocity` (три компоненты, −25…25 рад/с), `linear_damping`, `angular_damping` (0…10, 1/с). У статического тела эти значения строго [0,0,0], 0,05, 0,05. Старый v5 использует те же defaults без новых полей; v6 пишется только при отклонении от defaults в любом теле. Независимые декоративные `angular_velocity`/ `control_speed` примитива запрещены для тела во всех версиях. Старые форматы и ссылки OBJ сохраняются. Активное расширение требует Jolt ABI 1.18 при запуске.

### Lighting3D-01

Необязательная настройка `settings["forge.lighting3d"]`: объект `{"version":1,"ambient":0.35,"intensity":0.65,"azimuth":35,"elevation":55}`. Интенсивности 0–1, азимут ±180°, высота ±90°; неизвестные/лишние поля, нечисловые и недопустимые значения отвергаются. Отсутствие настройки сохраняет прежний контраст; копирование сцены и экспорт сохраняют профиль без дополнительных ресурсов.

Коллекция 3D v7 используется, если хотя бы одно тело имеет `rotation_locks` (целая маска 0…7, биты X/Y/Z = 1/2/4). У каждого ненулевого `body` v7 есть все поля v6 плюс маска; статическое тело требует маску 0, начальная угловая скорость по заблокированным осям равна нулю. v1–v6 читаются без блокировок и сохраняют прежний формат при отсутствии маски. Требуется Jolt ABI 1.24 для запуска включённого тела с блокировкой.

Коллекция 3D v8 добавляет каждому объекту nullable `character`: `{"walk_speed":4,"jump_speed":5}`. Для ненулевого компонента требуется динамическая капсула, блокировка мировых X/Z (маска 5 или 7), начальный поворот X/Z=0, гравитация >0, нулевые декоративные скорости. Ходьба .1–12 м/с, прыжок 0–15 м/с (0 выключает). Остальные объекты v8 используют body v7 и character=null. При отсутствии контроллера сохраняется прежняя минимальная версия v1–v7. Запуск включённого контроллера требует Jolt ABI 1.25, редактор и сохранение доступны без него.

Версия 9 `forge.primitives3d` расширяет ненулевой объект `character` полями `acceleration` и `braking` (0–100 м/с²). Ноль означает прежнее мгновенное изменение горизонтальной скорости; v8 читается с нулевыми значениями. При ненулевых параметрах изменение скорости ограничено на каждом фиксированном тике, Y и геометрия опоры не меняются. Потеря фокуса останавливает ввод сразу.
