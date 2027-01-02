using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>
    /// Add a reusable local, read-only status function called by the existing Start and a bounded fixed-tick timer.
    /// The function uses ordinary session comparisons and HUD caption commands; it never completes or changes the mission.
    /// </summary>
    internal Guid InsertMissionHudRecipe(ForgeSceneManifest scene, MissionHudRecipeSettings options)
    {
        if (!options.IsValid) throw new InvalidOperationException(EditorLocalization.Get("GraphMissionInvalid"));
        if (!options.TargetAvailable(scene, Document) || !_hudTexts.Contains(options.TextId))
            throw new InvalidOperationException(EditorLocalization.Get("GraphMissionTargetUnavailable"));

        // Start must be preserved exactly; a malformed existing graph is not silently repaired or overwritten.
        // Construct a complete candidate privately, then publish one history entry only after compilation.
        var next = new SceneGraphDraft(Document, _triggers, _sceneTargets, _sceneEntities, _sceneButtons, _hudElements, _sceneAnimations,
            _animationClips, _dynamicBodies, _solidBodies, _angularBodies, _transformTargets, _sceneLights, _sceneEmitters,
            _sceneObjects3D, _dynamicBodies3D, _physicalBodies3D, _positionTargets3D, _animationMarkers, _hudTexts, _behaviourKinds);
        double y = Document.Nodes.Length == 0 ? 50 : Document.Nodes.Max(n => n.Position.Y) + 360;
        if (y > 99000 || Document.Connections.Length + 12 > GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        string label = EditorLocalization.Get("GraphMissionFunction"), name = label;
        for (int suffix = 2; next.LocalFunctions().Any(function => string.Equals(function.Name, name, StringComparison.OrdinalIgnoreCase)); suffix++)
            name = label + " " + suffix;

        Guid functionEntry = next.AddFunction(name, 40, y + 320, 1440);
        Guid function = next.LocalFunctions().Single(f => f.EntryNodeId == functionEntry).Id;
        Guid result = next.Document.Connections.Single(edge => edge.FromNodeId == functionEntry && edge.FromPortId == "out").ToNodeId;
        var ready = Condition(options.CounterKey, "ge", options.Threshold, 320, y + 320);
        var started = Condition(options.ProgressCounterKey??options.CounterKey, "ge", options.ProgressThreshold, 600, y + 580);
        var readyText = Caption(options.ReadyText, 880, y + 320);
        var progressText = Caption(options.ProgressText, 880, y + 580);
        var initialText = Caption(options.InitialText, 880, y + 840);
        next.Connect(functionEntry, "out", ready);
        next.Connect(ready, "true", readyText); next.Connect(ready, "false", started);
        next.Connect(started, "true", progressText); next.Connect(started, "false", initialText);
        next.Connect(readyText, "out", result); next.Connect(progressText, "out", result); next.Connect(initialText, "out", result);

        // A Start call restores presentation immediately from the carried/saved session. Preserve the old handler
        // and its entire continuation; a periodic read also observes any writes in that handler or elsewhere.
        var existingStart = next.Document.Nodes.SingleOrDefault(node => node.NodeTypeId == GraphNodeTypes.Start);
        Guid start = existingStart?.Id ?? next.AddNode(GraphNodeTypes.Start, 40, y);
        Guid continuation = existingStart is null ? next.AddNode(GraphNodeTypes.End, 880, y) :
            next.Document.Connections.SingleOrDefault(edge => edge.FromNodeId == start && edge.FromPortId == "out")?.ToNodeId
            ?? throw new InvalidOperationException(EditorLocalization.Get("GraphMissionStartIncomplete"));
        var startCall = next.AddNode(GraphNodeTypes.CallFunction, 320, y, function);
        next.Connect(start, "out", startCall); next.Connect(startCall, "out", continuation);

        var timer = next.AddNode(GraphNodeTypes.Timer, 40, y + 140);
        next.SetProperties(timer, "", null, MissionHudRecipeSettings.RefreshTicks, repeat: true);
        var timerCall = next.AddNode(GraphNodeTypes.CallFunction, 320, y + 140, function);
        var end = next.AddNode(GraphNodeTypes.End, 600, y + 140);
        next.Connect(timer, "out", timerCall); next.Connect(timerCall, "out", end);
        if (next.NotesEditable)
        {
            next.SetNodeNote(functionEntry, EditorLocalization.Get("GraphMissionFunctionNote"));
            next.SetNodeNote(timer, EditorLocalization.Get("GraphMissionTimerNote"));
        }
        _ = next.Compile(); // Validate exact HUD target, every existing event, all function scopes and node budgets.
        Change(next.Document);
        return functionEntry;

        Guid Condition(string key, string operation, int value, double x, double py)
        {
            Guid id = next.AddNode(GraphNodeTypes.BranchSessionInt, x, py);
            next.SetProperties(id, key, null, value, sessionOperation: operation);
            return id;
        }

        Guid Caption(string text, double x, double py)
        {
            Guid id = next.AddNode(GraphNodeTypes.SetHudText, x, py);
            next.SetProperties(id, text, options.TextId, 0);
            return id;
        }
    }
}
