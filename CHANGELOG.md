# Changelog

Все заметные изменения Project Forge фиксируются здесь. Формат ориентирован на Keep a Changelog; версия продукта будет объявлена после появления первого полноценного проверенного вертикального среза.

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

