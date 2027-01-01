"""Classify NUL-separated paths from the pull request merge base."""
import sys


def scopes(paths):
    """Match all affected areas, including both sides of mixed changes."""
    graph = any(p.startswith(("engine/managed/ProjectForge.VisualLogic/", "editor/ProjectForge.Editor/Graph",
                              "editor/ProjectForge.Editor/SceneGraph", "tests/EditorHistory/Graph",
                              "tests/EditorHistory/VisualLogic")) for p in paths)
    return {
        "managed": any(p.startswith(("editor/", "engine/managed/", "tests/EditorHistory/", "tools/BuildProbe/",
                                     "Directory.", ".github/ci/")) or p in ("global.json", "NuGet.config", ".github/workflows/ci-windows.yml") for p in paths),
        "graph": graph,
        # Only changed, explicit authoring surfaces request real window captures; unrelated edits do not.
        # Real authoring and export readiness share one existing Windows editor build.
        "studio_authoring": any(p in ("editor/ProjectForge.Editor/MainWindow.GameObjectWizard.cs",
                                      "editor/ProjectForge.Editor/MainWindow.FirstLevelChecklist.cs",
                                      "editor/ProjectForge.Editor/MainWindow.PrototypeShapes.cs",
                                      "editor/ProjectForge.Editor/GameExport.cs",
                                      "editor/ProjectForge.Editor/GameExport.Validation.cs",
                                      "editor/ProjectForge.Editor/GameExportReadinessWindow.cs",
                                      "editor/ProjectForge.Editor/ProjectService.Graphs.cs",
                                      "tests/EditorHistory/PrototypeShapeSmoke.cs",
                                      "tests/EditorHistory/GameExportReadinessSmoke.cs",
                                      "editor/ProjectForge.Editor/SpriteLibraryImporter.cs",
                                      "editor/ProjectForge.Editor/SpriteImageValidation.cs",
                                      "editor/ProjectForge.Editor/GuidedMechanicScript.cs",
                                      "editor/ProjectForge.Editor/MainWindow.GuidedMechanicScript.cs",
                                      "editor/ProjectForge.Editor/MechanicsWindow.cs",
                                      "editor/ProjectForge.Editor/MainWindow.Mechanics.cs",
                                      "editor/ProjectForge.Editor/TriggerScriptPickerWindow.cs",
                                      "tests/EditorHistory/CollectibleScriptSmoke.cs",
                                      "editor/ProjectForge.Editor/MainWindow.PrototypeGoals.cs",
                                      "editor/ProjectForge.Editor/HudGameDataSources.cs",
                                      "editor/ProjectForge.Editor/HudGameDataWindow.cs",
                                      "editor/ProjectForge.Editor/HudEditorWindow.GameData.cs",
                                      "tests/EditorHistory/HudReuseSmoke.cs",
                                      "editor/ProjectForge.Editor/MainWindow.LevelPlayerReuse.cs",
                                      "tests/EditorHistory/GameZoneAuthoringSmoke.cs",
                                      "editor/ProjectForge.Editor/ProjectService.SessionDefaults.cs",
                                      "editor/ProjectForge.Editor/SessionDefaultsWindow.cs",
                                      "tests/EditorHistory/AdventureExportSmoke.cs") for p in paths),
        "studio_session_defaults": any(p in ("editor/ProjectForge.Editor/ProjectService.SessionDefaults.cs",
                                              "editor/ProjectForge.Editor/SessionDefaultsWindow.cs",
                                              "tests/EditorHistory/AdventureExportSmoke.cs") for p in paths),
        # Platformer goal changes require the real solver in the same authoring job, not a second Windows build.
        "studio_platform_authoring": "editor/ProjectForge.Editor/MainWindow.PrototypeGoals.cs" in paths,
        "studio_group": any(p in ("editor/ProjectForge.Editor/MainWindow.GroupDashboard.cs",
                                   "tests/EditorHistory/InspectorHeaderSmoke.cs") for p in paths),
        "studio_graph": any(p == "tests/EditorHistory/StudioGraphRuleStripSmoke.cs" for p in paths),
        "studio_graph_values": any(p in ("editor/ProjectForge.Editor/RuntimePreviewWindow.LogicNodeValues.cs",
                                          "editor/ProjectForge.Editor/EngineRuntimeService.LogicNodeValues.cs",
                                          "editor/ProjectForge.Editor/GraphEditorWindow.RecordedEvent.cs",
                                          "editor/ProjectForge.Editor/GraphNodeValuePresentation.cs") for p in paths),
        "studio_hud": any(p in ("editor/ProjectForge.Editor/HudEditorWindow.ReadyButtons.cs",
                                 "editor/ProjectForge.Editor/ReadyHudControlsCatalog.cs",
                                 "editor/ProjectForge.Editor/ReadyHudControlFavorites.cs",
                                 "tests/EditorHistory/HudGroupLayoutSmoke.cs") for p in paths),
        "studio_joint": any(p in ("editor/ProjectForge.Editor/ReadyJointProfiles.cs",
                                   "editor/ProjectForge.Editor/ReadyJointShelfWindow.cs",
                                   "editor/ProjectForge.Editor/DistanceJointWindow.cs") for p in paths),
        "studio_mask": any(p in ("editor/ProjectForge.Editor/ReadyMaskPresets.cs",
                                  "editor/ProjectForge.Editor/ReadyMaskShelfWindow.cs",
                                  "tests/EditorHistory/ReadyMaskShelfSmoke.cs",
                                  "editor/ProjectForge.Editor/MainWindow.Colliders.cs") for p in paths),
        "studio_material": any(p in ("editor/ProjectForge.Editor/ReadyMaterialCatalog.cs",
                                      "editor/ProjectForge.Editor/ReadyMaterialShelfWindow.cs",
                                      "editor/ProjectForge.Editor/MaterialLibraryWindow.ReadyShelf.cs",
                                      "tests/EditorHistory/ReadyMaterialShelfSmoke.cs") for p in paths),
        "studio_sprite": any(p in ("editor/ProjectForge.Editor/SpritePresentationPresets.cs",
                                      "editor/ProjectForge.Editor/SpritePresentationShelfWindow.cs",
                                      "editor/ProjectForge.Editor/MainWindow.SpritePresentationShelf.cs",
                                      "tests/EditorHistory/SpritePresentationShelfSmoke.cs") for p in paths),
        "studio_camera": any(p in ("editor/ProjectForge.Editor/CameraTrackingPresets.cs",
                                      "editor/ProjectForge.Editor/CameraTrackingShelfWindow.cs",
                                      "editor/ProjectForge.Editor/MainWindow.CameraShelf.cs",
                                      "tests/EditorHistory/CameraShelfSmoke.cs") for p in paths),
        "studio_presets": any(p in ("editor/ProjectForge.Editor/BodyMotionPresetWindow.cs",
                                      "editor/ProjectForge.Editor/BodyMotionPresets.cs",
                                      "editor/ProjectForge.Editor/PointLightPresetWindow.cs",
                                      "editor/ProjectForge.Editor/PointLightPresets.cs",
                                      "editor/ProjectForge.Editor/ParticleEmitterWindow.cs",
                                      "editor/ProjectForge.Editor/ParticleEmitterPresets.cs",
                                      "tests/EditorHistory/ParticleEditorSmoke.cs") for p in paths),
        "core": any(p.startswith(("engine/native/abi/", "engine/native/core/", "engine/native/ecs/",
                                  "tests/Unit/Core/")) or p == "CMakeLists.txt" for p in paths),
        "schemas": any(p.startswith(("schemas/", "docs/DataFormats/schemas/", "tools/validation/", "tests/Contract/")) or p == "requirements-ci.txt" for p in paths),
    }


if __name__ == "__main__":
    changed = sys.stdin.buffer.read().decode("utf-8", "surrogateescape").split("\0")
    for area, enabled in scopes(changed).items():
        print(f"{area}={str(enabled).lower()}")
