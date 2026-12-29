# Scene Module Specification

**Статус:** Draft 1.0  
**Основа:** TDD 1.2, ECS Specification, Resource Management Specification, Scene and Project Formats.

## 1. Назначение

Scene module owns authored scene documents, entity hierarchy, prefab instances and the transition between serialized scene data and live ECS worlds. It is the bridge between project-level scene assets and runtime world instances.

## 2. Scope

**In scope**
- SceneDocument identity, metadata and schema version.
- Entity hierarchy, parent/child references and stable EntityId values.
- Scene load/save, validation, instantiate/unload and active-scene transitions.
- Prefab instances, nested prefab references and property overrides.
- Scene-level settings and references to Resource Manager assets.
- Editor preview transactions and runtime scene lifecycle.

**Out of scope**
- ECS component storage and system scheduling (ECS owns these).
- Asset decoding/import/conversion (Asset Pipeline owns these).
- Runtime asset handle/cache ownership (Resource Manager owns these).
- Rendering, physics backend implementation and UI widget rendering.
- Direct filesystem access outside Platform/Serialization services.

## 3. Data model

- SceneDocument: stable scene UUID, name, schema version, settings and ordered entity records.
- EntityRecord: stable EntityId, name, optional parent EntityId, enabled state, component payload references/data and metadata.
- PrefabInstance: source prefab AssetId, local instance identity, parent binding and override set.
- EntityReference: stable EntityId plus scene/world scope; references are validated on load and after migration.
- SceneInstance: runtime binding between a SceneDocument and an ECS World; it does not duplicate ECS component storage.

The machine-readable serialized shape is defined by Scene and Project Formats schemas. This module specification defines runtime behavior and ownership, not a second file format.

## 4. Public API surface

Logical public service: ISceneService.

Proposed operations:
- CreateDocument(name, settings) → SceneDocument.
- Validate(document) → SceneValidationResult.
- LoadAsync(sceneAssetId, world, options, cancellationToken) → SceneLoadResult.
- SaveAsync(document, projectRelativePath, cancellationToken) → SceneSaveResult.
- InstantiatePrefab(prefabAssetId, world, parent, overrides) → PrefabInstanceResult.
- Unload(sceneInstance, unloadPolicy) → SceneUnloadResult.
- ResolveEntity(sceneInstance, entityId) → EntityResolutionResult.

Exact signatures, async result types and error enums are frozen in the Managed Game SDK/API references before implementation.

## 5. Ownership and dependencies

- Scene module owns authored SceneDocument state, hierarchy records, prefab instance bindings and scene-level references.
- ECS owns live entity/component storage and generation-checked runtime handles.
- Resource Manager owns AssetId resolution, runtime asset handles and cache lifetime.
- Serialization owns schema validation, encoding, migrations and atomic file persistence.
- Platform owns filesystem/path capabilities; Scene module never concatenates arbitrary OS paths.
- Editor owns UI selection/undo presentation; Scene commands execute through the command/transaction system.

Dependency direction is one-way: Scene consumes ECS, Resources and Serialization contracts. ECS and Resource Manager do not depend on Scene.

## 6. Lifecycle

Scene document lifecycle:
Draft → Validating → Valid → Saving/Loading → Persisted.

Runtime instance lifecycle:
Unloaded → ResolvingReferences → Instantiating → Active → Quiescing → Unloaded/Disposed.

- Instantiation is transactional: partial entity creation is rolled back on failure.
- Unload stops scene-bound behaviours and subscriptions before invalidating references.
- A failed save does not replace the last valid scene file.
- A failed load does not publish a partially instantiated scene as active.
- Multiple open editor documents may exist, but each runtime World has an explicit active-scene policy.

### Material references in prefab templates

Both v1 and v2 templates accept the validated project-local `forge.material2d` component.
Insertion and linked refresh resolve the current material's tint, opacity and blend independently
of authored pose, layer, parallax and mirror settings. Missing material IDs block template insertion.
In a linked visual-group signature the cached color/opacity/blend are normalized when a material
reference exists; a change to the material UUID or non-material visual fields is still a local override.
Revision backups retain exact authored bytes; the library itself is not changed by prefab operations.

### Organizational hierarchy 2D

The editor tree has scene-local presentation-only folds, independent of layer order, visibility, locks and undo history. Search temporarily ignores folds; navigating to a selected descendant reveals its ancestors. Folding a selected descendant transfers its selection to the collapsing parent. The flat list ignores folds and scene changes clear them.

Explicit branch transformation resolves a single selected parent and every descendant in stored order, independent of filters or activity. It applies the existing validated uniform scale/rotation/translation plan around the parent's world origin to each world pose, protecting any locked member, stale selection and invalid result. The atomic edit leaves relationships, scene order and unrelated components unchanged; it does not introduce runtime inheritance.


The editor offers a tree view of existing parent UUID relationships while
preserving flat draw order and world-space transforms. Reparent selected roots
only: selected descendants of those roots keep their internal links. The
destination must exist outside the moved subtrees and not be editor-locked;
null means the scene root. Validate parent chains iteratively, reject missing
parents, self-parenting, cycles and depth exceeding 128. Whole-tree validation
also runs during scene load/save; valid previous records require no migration.
Reparent preserves all components and entity order, and uses one undo transaction.
This slice deliberately does not inherit parent transforms in runtime. The editor can select the complete branch as a group, clearing an excluding search filter but preserving visibility and locks. Existing copy/duplicate operations allocate fresh UUIDs and remap internal links; same-scene valid external parents are retained. The selection itself never changes scene data or edit history.

## 7. Prefab rules

- Prefab identity is a stable AssetId; file path is not identity.
- Overrides target stable EntityId + component type ID + property path.
- Missing targets or incompatible component schema versions produce diagnostics; they are not silently discarded.
- Nested prefab references are cycle-checked and have depth limits.
- Applying overrides is transactional and preserves the source prefab asset.
- Unpacking a prefab is an explicit command with undo/recovery support.

### Independent branch prefab v2

The same project-local prefab catalog supports an independent branch snapshot of 2–256 entities. The root is detached from any parent outside the selected branch; every other parent points inside the branch. Preserve original stored layer order with `root_index` and ordered `children` (all non-root records, including indirect descendants). Validate a single rooted, acyclic, bounded tree, supported components, scene-wide constraints and internal distance joints. Reject linked instances and external joint targets rather than discarding them. Source-save and insertion each allocate fresh UUIDs and remap internal parents/joints; source-save does not modify the scene, insertion validates all assets and the entire combined scene before a single undoable append. Snapshots are materialized world poses, not runtime transform inheritance.

V1 remains byte-compatible as the single-object format, including its linked-instance, replacement and backup workflows. Reject v2 at single-object and linked-instance entry points rather than silently truncating the branch. V2 also supports explicit whole-branch source replacement and exact backup restoration. Compare source and selected branch with canonical per-slot UUIDs (including internal parent/joint references) to skip equivalent content. On a real replacement, preserve prefab/root UUID and regenerate descendant asset UUIDs; the preview lists the entire before/after snapshot in layer order. Validate exact confirmed source and backup bytes, matching format version, identity and name; preserve the previous revision atomically in a new backup. Existing scene copies are independent and never refreshed. Project sprite audit, source inspection, template-project cloning and scene-archive portal checks enumerate every prefab entity, including inactive descendants. No nested linked source lifecycle or automatic updates are introduced by this slice.

### SCENE-07 — first editor template slice

The desktop editor supports a deliberately limited version-one .forgePrefab:
a standalone object with supported Transform2D and Sprite2D components,
stored under the real project-local Prefabs directory. ANIM-01 additionally supports the validated 2D animation component. Saving writes an immutable
snapshot without replacing an existing file or editing the scene. Inserting a
template creates an independent scene-local UUID and is a single undoable scene
edit. The source template and its sprite asset are not deleted by undo.
The editor rejects nonempty overrides/dependencies, parent/child objects,
unsupported components and redirected files; missing sprite files block insertion.
Old projects acquire the directory on first template creation. This is a copy
workflow, not a linked prefab runtime instance.

### SCENE-08 — linked standalone 2D snapshots

A scene entity may additionally carry an optional `prefab_instance` record:
schema version 1, non-empty `prefab_id`, and exactly five SHA-256 baseline
signatures (visual, physics, decoration, particles, lighting). It is editor
metadata, separate from runtime components. Ordinary insertion still creates an
unlinked copy. Linked insertion resolves the source ID uniquely in the direct
project prefab catalog; a renamed file with the same ID remains valid.
Missing, duplicate, malformed or oversized sources fail closed. Existing
prefab roots cannot themselves have a linked instance.

Explicit refresh compares each current group to the last observed source
signature. Inherited groups receive additions, changes and removals from the
current source; changed local groups remain intact. The visual group couples
sprite, atlas region, animation, presentation and local material. Lighting
couples light and shadow. Physics, decoration and particles each form a separate
group. Name, transform, enabled state, hierarchy, UUID and unrelated components
are always instance-local. Source signatures compare sorted component types
and recursively sorted JSON object keys; array order and exact JSON number
representation are retained. The baseline advances even if an override is
preserved; an override equal to the latest source is inherited again.
Refresh checks sprite resources, full scene constraints, current selection and
editor locks before one undoable edit. Detach removes only the link and is
undoable. Saving an object as a new independent prefab removes any link from
the source root. There is no implicit refresh at load, preview or export:
the materialized components are sufficient when the template is absent.
Property-level override editing, linked hierarchies and variants remain future
work; a group-level override intentionally preserves the coupled group.

### Selective reset of local groups

Explicit reset lists only groups whose current signature differs from their
last source baseline. In the confirmation, choose the local groups to replace
with current source components and see added, removed and changed component
types. No group is checked by default. On confirmation, resolve the exact
source revision again; replace only chosen group data and baseline signatures,
even if the group already matches the current source. Other inherited or local
groups and their baselines remain untouched until another explicit operation.
Keep identity, transform, state, hierarchy and unrelated components. Validate
resources and the full scene, apply with one undo, never write the source.

### Batch refresh of linked prefab instances

The editor can refresh selected links or all unlocked links in the active scene.
Independent and locked objects are excluded and counted in the preview. Resolve
all requested UUIDs in one bounded catalog scan per phase, preserving a byte
revision signature for each source. Plan each target with the same three-way rule,
validate the whole candidate and asset references, then show per-instance counts.
Confirmation re-resolves the exact revisions and verifies the unchanged scene,
selection and lock scope; a missing, ambiguous or changed source aborts the whole
operation. Apply all changed snapshots with one scene undo, keeping the previous
selection and unrelated objects. A no-op creates no undo transaction.

### Explicit prefab source replacement

An independent standalone, unlocked 2D object may replace the explicitly
selected existing prefab source. The confirmation shows root values and changed
component type IDs. The source asset name, prefab UUID and root UUID are kept;
linked instances cannot be used directly for this operation. The entire candidate
and resource references are validated. The exact previous bytes are checked
again after confirmation and after staging, then a same-folder atomic replacement
keeps those bytes in a uniquely named `<filename>.<guid>.bak`. The catalog ignores
backup and temporary files. Missing, ambiguous or changed sources fail closed.
No scene data, automatic refresh, or scene undo entry is created. Identical
replacement requires no write. The editor can list generated backup siblings for the current source filename
(by UTC modification time and size) and preview a selected revision. Require
matching source UUID, root UUID and asset name; re-read both exact revisions
again before commit. Restoring writes the exact selected backup bytes, keeps
that backup and saves the previous source bytes in a fresh unique backup. No
scene mutation or scene undo; identical bytes require no new backup. A manual
rename of the source does not rename its existing backup siblings; keep the
current source separately before manually restoring an old-name backup with
the editor closed.

## 8. Error and recovery model

Stable error categories include InvalidScene, SchemaMismatch, MissingAsset, MissingEntityReference, PrefabCycle, InvalidOverride, PermissionDenied, IoFailure, Cancelled and TransactionFailure.

Diagnostics include scene UUID, entity UUID where applicable, asset UUID, operation/correlation ID and field/property path. Recovery restores the previous active scene or persisted file; it never exposes partial state as successful.

## 9. Threading and performance

- Document validation and reference resolution may run asynchronously against immutable snapshots.
- ECS instantiation and destruction occur at defined world structural-change boundaries.
- No Editor UI thread blocks waiting for full scene load/save.
- Track document entity count, hierarchy depth, reference count, prefab nesting, validation/load/save time and peak temporary memory.
- Limits for hierarchy depth, prefab nesting and entity count are configurable but bounded.

## 10. Security and permissions

- All project paths are normalized and authorized by Platform/Serialization services.
- Scene data is untrusted input: schema, sizes, nesting, references and component payloads are validated before allocation/instantiation.
- Loading a scene never executes arbitrary code or shell commands.
- Script references are resolved through the Managed Runtime manifest and project permissions.
- External asset references require explicit project capability; path traversal and device/UNC paths are rejected.

## 11. Testing and acceptance

- Positive/negative scene and prefab schema fixtures.
- Parent/child hierarchy validity, cycles and missing parent references.
- Missing asset/entity references and migration of old schema versions.
- Prefab nested cycles, depth limits and override conflicts.
- Atomic save failure and recovery.
- Transaction rollback after mid-instantiation failure.
- Editor preview and standalone runtime produce equivalent scene state.
- Performance tests for small, typical and stress scenes.

## 12. Compatibility

Scene schema_version is independent from Engine and Module contract versions. Migrations are deterministic, versioned and run on a copy. Unknown optional fields are preserved where possible; unknown required semantics block load with an actionable diagnostic.

### Массив копий настроенных 2D объектов

В меню «Правка», контекстном меню сцены и палитре команд выберите
«Массив копий…». Строки и столбцы включают исходную группу (1,1);
отрицательный шаг размещает копии в обратном направлении. Список показывает
точное имя, ячейку и мировые X/Y каждого нового объекта. Подтверждение
создаёт все копии одной отменяемой операцией, сохраняет слой исходных
объектов и относительные положения, повороты и масштабы. У каждой ячейки
независимые UUID и переназначенные локальные связи родителя и физического
шарнира. Исходная сцена на диске не изменяется до обычного сохранения.

Ограничения: полные корневые ветви, максимум 256 новых объектов за операцию
и 2048 объектов на сцену; координаты в пределах ±10000. Действуют
штатные бюджеты источников света, теней, эмиттеров и шарниров.
Не копируются
связанные prefab, скрипты, игровые действия триггера, неизвестные компоненты,
объекты с привязками текущего сохранённого графа/настроек сцены или внешними
физическими связями. Не поддерживается скрытая/закреплённая выборка.
Графы других сцен и пользовательский код не клонируются и не перенаправляются.
Обычные локальные изображения и материалы остаются общими ресурсами.
Проверки повторяются при подтверждении, включая точную ревизию сохранённого
графа; внешние изменения после чтения не гарантированно атомарны.

### Карта уровней и связи

Кнопка «Карта уровней и связи…» в разделе сцен открывает существующий
отчёт переходов, теперь вместе со списком всех уровней, даже без связей.
Поиск по имени, файлу и UUID; ★ — стартовая сцена, ● — открытая.
В центральной карте выбранного уровня показаны входящие и исходящие
группы объявленных переходов, отдельно количество включённых,
отключённых и ошибочных ссылок. Нажатие карточки меняет только фокус
карты, а не сцену. В таблице сохранены полный список, фильтры по выбранному
уровню и поиск по точным идентификаторам; можно открыть уровень либо
источник перехода. Если граф не прочитан или сканирование ограничено,
пустая связь означает только отсутствие известных переходов, а не
изолированность. Карта не выполняет графы и не обещает runtime
достижимость. Переход использует обычный выбор сохранить/отбросить/отмена;
UUID файла повторно проверяется до замены активного черновика.

### Карта управления текущей сцены

«Карта управления…» в разделе сцен или палитре команд сводит в одном
окне настроенные физические клавиши движения (четыре буквы и постоянные
стрелки), события нажатия и отпускания в сохранённом визуальном графе,
объявленные события кнопок HUD и точные UUID кнопок/узлов. Активный
черновик движения и подписей HUD учитывается без записи на диск.
Если клавиша совпадает с движением, это предупреждение о возможной
намеренной комбинации, а не утверждение конфликта. Отдельно видны
неподдерживаемые клавиши, повтор типа события/цели, отсутствующие
кнопки или регистрации, и кнопки без известного сохранённого события.
При неполном чтении не утверждается отсутствие обработчика. Это
отчёт об авторских декларациях, не анализ достижения/видимости во
время игры, не полный список команд пользовательского C#.
Точный выбранный узел можно открыть в обычном редакторе графа только
из чистой сцены с повторной проверкой исходных ревизий и digest;
для несохранённого черновика действие отключено. Никаких действий
переназначения или автоматического сохранения нет.

### Копирование формы существующих коллайдеров

Выберите группу из 2–256 объектов и в инспекторе, меню «Правка»,
контекстном меню или палитре команд выберите «Копировать форму
коллайдера…». Выберите точный объект-источник. Диалог показывает его
маску или прямоугольник, локальные размеры и смещения, затем старую
и новую геометрию каждого выбранного объекта. Копируются только
ширина, высота, два локальных смещения и маска; положение, поворот,
масштаб, режим тела, материалы физики, фильтры, движение платформ,
шарниры и все остальные компоненты остаются прежними.
Не создаются новые коллайдеры, не меняются триггеры и связанные prefab;
скрытая или закреплённая цель, отсутствие коллайдера и маска для
односторонней платформы блокируют всю операцию. Изменённый выбор
или черновик также отклоняются. Если формы уже одинаковы, действие
недоступно. Нет работы с файлами изображений; одна отмена/повтор
группового изменения и обычное сохранение сцены.

### История 2D-сцены

В меню «Правка → История сцены…» или палитре команд показаны доступные
снимки обычного стека отмены и повтора: до 100 шагов плюс текущий.
Относительный номер, текущий снимок, ★ последний сохранённый снимок,
число объектов и разница с предыдущим доступным снимком. Считаются
реально добавленные/удалённые UUID и изменения авторских полей
существующих объектов; перестановка общих объектов, настройки и
название сцены показаны отдельно. Не восстанавливаются неизвестные
названия операций или время действий. Первый доступный снимок не
получает вымышленную разницу; сохранённый снимок может быть уже вытеснен
или исключён новой веткой. Выбрать другой снимок и «Перейти»
эквивалентно нескольким обычным Undo/Redo, с одним обновлением
иерархии и восстановлением выделения. Нет новой правки, автоматической
записи или изменения дисковой ревизии. Новая правка после перехода
отбрасывает прежний redo как обычно. Проверяется точный проект, сцена,
выделение, сохранённый снимок и ревизия истории; устаревшие действия
отклоняются, закрытие окна ничего не меняет.
