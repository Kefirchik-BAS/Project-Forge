using ProjectForge.Editor;

var history = new EditHistory<int>();
for (int i = 0; i < 105; i++) history.Record(i);
var current = 105;
for (int i = 104; i >= 5; i--)
{
    current = history.Move(current, false);
    if (current != i) throw new Exception("Undo order");
}
if (history.CanUndo || history.Move(current, false) != 5) throw new Exception("History limit");
if (history.Move(current, true) != 6) throw new Exception("Redo order");
history.Record(6);
if (history.CanRedo) throw new Exception("Stale redo");
history.Record(7);
history.Move(8, false);
history.Clear();
if (history.CanUndo || history.CanRedo) throw new Exception("Project isolation");

InspectorWorkspaceSmoke.Run();
InspectorNumberExpressionSmoke.Run();
WorkspaceLayoutProfilesSmoke.Run();
WorkspaceShortcutsSmoke.Run();
ProjectResourceCatalogSmoke.Run();
GridBrushSmoke.Run();
GridNavigationSmoke.Run();
TileRouteCursorSmoke.Run();
ParticleSmoke.Run();
PainterOrderSmoke.Run();
RuntimeEntityIndexSmoke.Run();

VisualLogicSmoke.Run();
GraphTimerSchedulingSmoke.Run();

HudLayoutSmoke.Run();
ResourceMetricsSmoke.Run();

await AudioAssetSmoke.RunAsync();
AudioPlaybackSmoke.Run();
SceneAudioSmoke.Run();
CheckpointSaveSmoke.Run();

BehaviourRuntimeSmoke.Run();

await UpdaterSmoke.RunAsync();
