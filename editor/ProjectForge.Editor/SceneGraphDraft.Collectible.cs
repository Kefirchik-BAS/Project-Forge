using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>
    /// Attach an ordinary editable trigger recipe as one isolated undoable change.
    /// The private flag and shared addition commit in the same graph transaction; visual commands follow only success.
    /// </summary>
    internal Guid AttachPersistentCollectible(ForgeSceneEntity entity, CollectibleScriptSettings options)
    {
        Guid trigger = entity.Id;
        if (!options.IsValid || !CollectibleScriptSettings.SupportsEntity(entity) ||
            !_triggers.Contains(trigger) || !_sceneEntities.Contains(trigger))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptCollectibleIneligible"));
        var existing = Document.Nodes.FirstOrDefault(n => n.NodeTypeId == GraphNodeTypes.TriggerEnter && ReadId(n, "entity_id") == trigger);
        if (existing is not null) return existing.Id; // Existing script is opened, never replaced.
        string flag = CollectibleScriptSettings.FlagKey(trigger);
        if (Document.Nodes.Any(n => n.NodeTypeId == GraphNodeTypes.SetVisible && ReadId(n, "entity_id") == trigger ||
                (GraphNodeTypes.IsSession(n.NodeTypeId) || GraphNodeTypes.IsSessionDirect(n.NodeTypeId)) && ReadValue(n, "key") == flag))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptCollectibleConflict"));

        // Construct the complete graph against a private snapshot; existing graph history and bytes are untouched on failure.
        var next = new SceneGraphDraft(Document, _triggers, _sceneTargets, _sceneEntities, _sceneButtons, _hudElements, _sceneAnimations,
            _animationClips, _dynamicBodies, _solidBodies, _angularBodies, _transformTargets, _sceneLights, _sceneEmitters,
            _sceneObjects3D, _dynamicBodies3D, _physicalBodies3D, _positionTargets3D, _animationMarkers, _hudTexts, _behaviourKinds);
        double y = Document.Nodes.Length == 0 ? 50 : Document.Nodes.Max(n => n.Position.Y) + 360;
        if (y > (options.Capacity.HasValue?99000:99400) || Document.Connections.Length + (options.Capacity.HasValue?16:12) > GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var startNode = next.Document.Nodes.SingleOrDefault(n => n.NodeTypeId == GraphNodeTypes.Start);
        Guid start = startNode?.Id ?? next.AddNode(GraphNodeTypes.Start, 40, y);
        Guid previous = next.Document.Connections.FirstOrDefault(e => e.FromNodeId == start && e.FromPortId == "out")?.ToNodeId
            ?? next.AddNode(GraphNodeTypes.End, 880, y);
        var restoreCheck = SessionNode(GraphNodeTypes.BranchSessionInt, flag, "eq", 1, 320, y);
        var restoreHide = Hide(600, y);
        next.Connect(start, "out", restoreCheck);
        next.Connect(restoreCheck, "true", restoreHide);
        next.Connect(restoreCheck, "false", previous);
        next.Connect(restoreHide, "out", previous); // Preserve the prior Start continuation exactly.

        y += 360;
        var entry = next.AddNode(GraphNodeTypes.TriggerEnter, 40, y);
        next.SetProperties(entry, "", trigger, 0);
        var guard = SessionNode(GraphNodeTypes.BranchSessionInt, flag, "eq", 0, 320, y);
        double shift=options.Capacity.HasValue?280:0;
        var mark = SessionNode(GraphNodeTypes.CommandSessionInt, flag, "set", 1, 600+shift, y);
        var add = SessionNode(GraphNodeTypes.CommandSessionInt, options.CounterKey, "add", options.Amount, 880+shift, y);
        var hide = Hide(1160+shift, y);
        string name = EditorLocalization.Get("ScriptCollectibleSnapshot"), local = name;
        for (int suffix = 2; next.Document.Variables.Any(v => string.Equals(v.Name, local, StringComparison.OrdinalIgnoreCase)); suffix++)
            local = name + " " + suffix;
        var counterSnapshot = next.AddVariable(local, 0);
        var read = next.AddNode(GraphNodeTypes.LoadSessionInt, 1440+shift, y);
        next.SetProperties(read, options.CounterKey, counterSnapshot, 0);
        var message = next.AddNode(GraphNodeTypes.MessageInt, 1720+shift, y);
        next.SetProperties(message, options.Prefix, counterSnapshot, 0);
        var done = next.AddNode(GraphNodeTypes.End, 2000+shift, y);
        var already = next.AddNode(GraphNodeTypes.End, 600, y + 180);
        next.Connect(entry, "out", guard);
        if(options.Capacity is int limit)
        {
            // Before setting the UUID flag or writing stock, require space for the entire pickup.
            var admission=SessionNode(GraphNodeTypes.BranchSessionInt,options.CounterKey,"le",limit-options.Amount,600,y);
            var full=next.AddNode(GraphNodeTypes.Message,880,y+320);next.SetProperties(full,options.FullMessage,null,0);
            var wait=next.AddNode(GraphNodeTypes.End,1160,y+320);
            next.Connect(guard,"true",admission);next.Connect(admission,"true",mark);
            next.Connect(admission,"false",full);next.Connect(full,"out",wait);
        }
        else next.Connect(guard,"true",mark);
        next.Connect(guard,"false",already);
        next.Connect(mark, "out", add); next.Connect(add, "out", hide); next.Connect(hide, "out", read);
        next.Connect(read, "out", message); next.Connect(message, "out", done);
        if (next.NotesEditable)
        {
            next.SetNodeNote(entry, EditorLocalization.Get("ScriptCollectibleEntryNote"));
            next.SetNodeNote(restoreCheck, EditorLocalization.Get("ScriptCollectibleRestoreNote"));
        }
        _ = next.Compile(); // Validate references, complete flows, event/variable/node budgets before publishing history.
        Change(next.Document);
        return entry;

        // Use existing bounded session graph nodes, not a new runtime or arbitrary code.
        Guid SessionNode(string type, string key, string operation, int value, double x, double py)
        {
            var id = next.AddNode(type, x, py);
            next.SetProperties(id, key, null, value, sessionOperation: operation);
            return id;
        }

        Guid Hide(double x, double py)
        {
            var id = next.AddNode(GraphNodeTypes.SetVisible, x, py);
            next.SetProperties(id, "", trigger, 0, visible: false);
            return id;
        }
    }
}
