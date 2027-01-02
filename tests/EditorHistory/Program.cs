using ProjectForge.Editor;

// Fast PR path. The default invocation still exercises the entire suite.
if (args is ["--graph-only"] or ["--graph-state"])
{
    VisualLogicSmoke.Run();
    GraphTimerSchedulingSmoke.Run();
    if(args is ["--graph-state"])CheckpointSaveSmoke.Run();
    return;
}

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
for(int i=0;i<105;i++)history.Record(i);
var review=history.Capture(105);
if(review.CurrentIndex!=100||!review.States.SequenceEqual(Enumerable.Range(5,101))||
    !history.TryMoveTo(105,review.Revision,0,out int earliest)||earliest!=5||history.CanUndo||!history.CanRedo)
    throw new Exception("History review retained order or multi-step undo");
if(history.TryMoveTo(earliest,review.Revision,100,out _))throw new Exception("Stale history review moved");
review=history.Capture(earliest);
if(review.CurrentIndex!=0||!review.States.SequenceEqual(Enumerable.Range(5,101))||
    !history.TryMoveTo(earliest,review.Revision,50,out int middle)||middle!=55)
    throw new Exception("History review forward order");
history.Record(middle);
if(history.CanRedo)throw new Exception("History review branch");
history.Clear();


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
