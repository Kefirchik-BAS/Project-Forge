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
- schemaVersion;
- projectId;
- name;
- engineVersionRange;
- defaultScene;
- assetRoots;
- scripting;
- buildProfiles;
- settings.

Необязательные:
- description;
- author;
- tags;
- editorWorkspace;
- custom metadata.

Machine-specific absolute paths запрещены в portable project manifest. Локальные настройки хранятся отдельно в .forge/local/.

## 3. Scene (.forgeScene)

Обязательные поля:
- format: "forge-scene";
- schemaVersion;
- sceneId;
- name;
- settings;
- entities.

Entity:
- id (UUID);
- name;
- parentId (nullable);
- enabled;
- components.

Component:
- typeId;
- schemaVersion;
- data.

Resource reference:
- assetId (UUID);
- optional subresourceId;
- optional fallback metadata.

## 4. Prefab (.forgePrefab)

Prefab имеет prefabId, schemaVersion, root entity graph и overrides. Instance хранит prefabId и override set. Обновление prefab не должно молча уничтожать локальные overrides. Conflict показывается в editor.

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
  "schemaVersion": 1,
  "projectId": "00000000-0000-4000-8000-000000000001",
  "name": "Sample Game",
  "engineVersionRange": ">=0.1.0 <0.2.0",
  "defaultScene": "00000000-0000-4000-8000-000000000010",
  "assetRoots": ["Assets"],
  "scripting": {
    "language": "CSharp",
    "sdkVersion": "0.1"
  },
  "buildProfiles": ["Development", "Release"]
}
```

Это illustrative schema sample; окончательные JSON Schema должны быть опубликованы как отдельные machine-readable файлы до реализации serializer.

## 9. Acceptance tests

- create/save/load project round-trip;
- scene entity UUIDs preserved;
- unknown fields preserved;
- invalid schema rejected without overwrite;
- migration backup restored on failure;
- prefab overrides survive upstream prefab change;
- portable project contains no accidental absolute local paths.
