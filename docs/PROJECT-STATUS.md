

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
