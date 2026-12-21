# UX Specification

**Статус:** Draft 1.0

## 1. Цель

Редактор должен позволять человеку без опыта программирования создать и запустить простую игру, не заставляя его изучать устройство движка. Профессиональные функции остаются доступными, но не перегружают новичка.

## 2. UX principles

- Progressive disclosure: сложность появляется по мере необходимости.
- Consistency: одинаковые операции выглядят и работают одинаково.
- Reversibility: Undo/Redo и preview до рискованных изменений.
- Explainability: подсказки описывают действие и его последствия.
- Visible state: всегда понятно, какой проект/сцена запущены и сохранены ли изменения.
- Non-blocking: долгие задачи выполняются в фоне с прогрессом и отменой.
- Accessibility: keyboard navigation, scalable UI, contrast and readable diagnostics.

## 3. Modes

- Beginner;
- General;
- 2D;
- 2.5D;
- 3D;
- Animation;
- Programming;
- Visual Logic;
- AI Studio;
- Technical Artist;
- Debugging.

Mode меняет workspace и уровень детализации, но не меняет содержимое проекта и доступность функций.

## 4. Beginner first-run flow

1. Welcome screen.
2. Create new project / open project.
3. Choose template or blank project.
4. Guided tour: scene, object, asset, inspector, run.
5. Create or import first visual asset.
6. Run preview.
7. Save project.

Тур можно пропустить и запустить повторно.

## 5. Main layout

- top toolbar: project state, save, undo/redo, run/stop, build;
- left: hierarchy/project/assets depending on workspace;
- center: scene/game viewport;
- right: inspector;
- bottom: console, diagnostics, output, profiler;
- command palette accessible by shortcut and search.

Panels are dockable, resizable, hideable and workspace presets are resettable.

## 6. Diagnostics UX

Каждая проблема должна сообщать:
- что произошло;
- где находится проблема;
- почему это важно;
- рекомендуемое действие;
- возможность открыть affected resource.

Errors and warnings are filterable. Stack traces are collapsed by default.

## 7. AI interaction

- User sees the planned changes before application when side effects exist.
- AI task has progress and cancellation.
- Result lists changed files/assets and validation status.
- Undo/rollback is visible.
- User can switch local/cloud provider.
- Cloud data transfer is disclosed before sending project context.

## 8. Confirmation policy

No confirmation for harmless navigation and read-only analysis. Confirmation for project modifications not explicitly pre-authorized. Separate confirmation for deletion, dependencies, external file access and system-level actions.

## 9. Accessibility and localization

- UI scaling;
- keyboard access to core workflows;
- non-color-only status indicators;
- screen-reader labels for controls;
- Russian and English UI planned; localization architecture must not embed strings in logic;
- user can change language without changing project data.

## 10. Acceptance

- new user can create and run sample 2D project using guided workflow;
- all core functions accessible by keyboard;
- no data loss when switching workspace;
- progress tasks cancellable;
- errors link to source resource;
- UI scale and language setting persist.

## 11. Interaction performance and verification

- Editor interactions that do not require Engine Host response should complete locally without IPC.
- Long-running operations show phase, progress, cancellation availability and final diagnostics.
- The UI must remain responsive during import, analysis, build and AI tasks.
- Accessibility checks cover keyboard-only navigation, focus visibility, scaling and screen-reader labels for primary workflows.
- UX tests include first project creation, scene editing, asset import, error recovery, undo/redo and build/export.
- Performance is measured for startup, workspace restore, project search, inspector refresh and large-scene selection; exact budgets are fixed by reference hardware tests.
