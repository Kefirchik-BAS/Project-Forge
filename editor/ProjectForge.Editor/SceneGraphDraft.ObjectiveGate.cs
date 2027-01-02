using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>
    /// Attach only to a passive trigger. Failure observes the counter and displays required/current values;
    /// success is a bounded terminal graph command. Existing event entries are opened, not replaced.
    /// </summary>
    internal Guid AttachObjectiveGate(ForgeSceneEntity entity, ObjectiveGateSettings options)
    {
        Guid trigger = entity.Id;
        if (!ObjectiveGateSettings.SupportsEntity(entity) || !_triggers.Contains(trigger) || !_sceneEntities.Contains(trigger))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptObjectiveIneligible"));
        if (!options.IsValid) throw new InvalidOperationException(EditorLocalization.Get("ScriptObjectiveInvalid"));
        if (!options.TargetsValid(_sceneTargets)) throw new InvalidOperationException(EditorLocalization.Get("GraphSceneInvalid"));
        var existing = Document.Nodes.FirstOrDefault(n => n.NodeTypeId == GraphNodeTypes.TriggerEnter && ReadId(n, "entity_id") == trigger);
        if (existing is not null) return existing.Id;

        // Work in a private graph snapshot; the original connections, start events and history remain unchanged until complete validation.
        var next = new SceneGraphDraft(Document, _triggers, _sceneTargets, _sceneEntities, _sceneButtons, _hudElements, _sceneAnimations,
            _animationClips, _dynamicBodies, _solidBodies, _angularBodies, _transformTargets, _sceneLights, _sceneEmitters,
            _sceneObjects3D, _dynamicBodies3D, _physicalBodies3D, _positionTargets3D, _animationMarkers, _hudTexts, _behaviourKinds);
        double y = Document.Nodes.Length == 0 ? 50 : Document.Nodes.Max(n => n.Position.Y) + 360;
        if (y > 99700 || Document.Connections.Length + 7 > GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var entry = next.AddNode(GraphNodeTypes.TriggerEnter, 40, y);
        next.SetProperties(entry, "", trigger, 0);
        var condition = next.AddNode(GraphNodeTypes.BranchSessionInt, 320, y);
        next.SetProperties(condition, options.CounterKey, null, options.Threshold, sessionOperation: "ge");

        var success = next.AddNode(GraphNodeTypes.Message, 600, y);
        next.SetProperties(success, EditorLocalization.Get("ScriptObjectiveReached"), null, 0);
        var terminal = next.AddNode(options.Action == ObjectiveGateAction.Win ? GraphNodeTypes.Win : GraphNodeTypes.ChangeScene, 880, y);
        if (options.Action == ObjectiveGateAction.ChangeScene)
            next.SetProperties(terminal, "", options.Destination, 0);
        var done = next.AddNode(GraphNodeTypes.End, 1160, y);
        next.Connect(entry, "out", condition); next.Connect(condition, "true", success);
        next.Connect(success, "out", terminal); next.Connect(terminal, "out", done);

        string name = EditorLocalization.Get("ScriptObjectiveSnapshot"), local = name;
        for (int suffix = 2; next.Document.Variables.Any(v => string.Equals(v.Name, local, StringComparison.OrdinalIgnoreCase)); suffix++)
            local = name + " " + suffix;
        var current = next.AddVariable(local, 0);
        var read = next.AddNode(GraphNodeTypes.LoadSessionInt, 600, y + 280);
        next.SetProperties(read, options.CounterKey, current, 0);
        var message = next.AddNode(GraphNodeTypes.MessageInt, 880, y + 280);
        next.SetProperties(message, options.FailurePrefix, current, 0);
        var waiting = next.AddNode(GraphNodeTypes.End, 1160, y + 280);
        next.Connect(condition, "false", read); next.Connect(read, "out", message); next.Connect(message, "out", waiting);
        if (next.NotesEditable)
        {
            next.SetNodeNote(entry, EditorLocalization.Get("ScriptObjectiveEntryNote"));
            next.SetNodeNote(condition, EditorLocalization.Get("ScriptObjectiveConditionNote"));
        }
        _ = next.Compile(); // Validate the entire candidate; a malformed unrelated graph or stale target does not get overwritten.
        Change(next.Document);
        return entry;
    }
}
