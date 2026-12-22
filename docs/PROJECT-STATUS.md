

### 2026-12-23 — First desktop Editor shell

- Added the first Avalonia desktop application entry point and a working editor window layout with project, inspector, viewport placeholder, output and status panels.
- Added project creation with a versioned `.forgeproj` manifest, standard project folders and an initial `.forgeScene` scene document.
- Added project opening and saving through native platform file/folder pickers. Project writes use a sibling temporary file followed by replacement to avoid exposing partially written JSON.
- Added explicit status/output messages for operations that are not implemented yet; the Run Preview action does not claim to start a runtime that is not connected.
- Avalonia 12.2.2 is pinned as an integration candidate. Its official source, release provenance and MIT license were checked; NuGet archive hashes, transitive dependency review and package signature inspection remain release gates.
- Next: connect the viewport to the scene document and implement the first editable scene object, then wire the existing ECS/EngineHost through a minimal runtime session.
