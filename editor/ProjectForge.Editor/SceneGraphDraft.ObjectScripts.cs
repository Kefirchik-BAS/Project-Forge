using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Expose only events that the chosen target can own in this draft.</summary>
    internal bool ObjectEventAvailable(Guid id, string type) =>
        _sceneEntities.Contains(id) && (IsKeyEvent(type)
            ? GraphInputKeys.All.Any(key => !Document.Nodes.Any(n => n.NodeTypeId == type && ReadValue(n, "key") == key))
            : IsTrigger(type) && _triggers.Contains(id) &&
              !Document.Nodes.Any(n => n.NodeTypeId == type && ReadId(n, "entity_id") == id));

    /// <summary>Construct an editable event branch in isolation. Record only the fully compiled result.</summary>
    internal Guid CreateObjectBranch(Guid owner, string title, string trigger, string key,
        string action, int amount, bool visible, Guid? variable, string comparison, int threshold, Guid? function)
    {
        if (!ObjectEventAvailable(owner, trigger) || string.IsNullOrWhiteSpace(title) ||
            action is not (GraphNodeTypes.SetVisible or GraphNodeTypes.SetOpacity or GraphNodeTypes.SetTint or GraphNodeTypes.FollowCamera))
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var next = new SceneGraphDraft(Document, _triggers, _sceneTargets, _sceneEntities, _sceneButtons, _hudElements, _sceneAnimations, _animationClips, _dynamicBodies, _solidBodies, _angularBodies, _transformTargets, _sceneLights, _sceneEmitters, _sceneObjects3D, _dynamicBodies3D, _physicalBodies3D, _positionTargets3D, _animationMarkers, _hudTexts, _behaviourKinds);
        double y = Document.Nodes.Length == 0 ? 50 : Document.Nodes.Max(n => n.Position.Y) + 360;
        if (y > 99600) throw new InvalidOperationException(EditorLocalization.Get("GraphArrangeTooLarge"));
        double x = 40;
        Guid Append(string type, Guid? functionId = null)
        {
            var id = next.AddNode(type, x, y, functionId);
            x += 400;
            return id;
        }
        var entry = Append(trigger);
        next.SetProperties(entry, key, IsTrigger(trigger) ? owner : null, 0);
        next.SetNodeNote(entry, title.Trim());
        var previous = entry;
        var port = "out";
        if (variable is Guid test)
        {
            if (comparison is not (GraphNodeTypes.BranchIntGe or GraphNodeTypes.BranchIntEq or GraphNodeTypes.BranchIntLt))
                throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
            var branch = Append(comparison);
            next.SetProperties(branch, "", test, threshold);
            next.Connect(previous, port, branch);
            var skip = next.AddNode(GraphNodeTypes.End, x, y + 320);
            next.Connect(branch, "false", skip);
            previous = branch;
            port = "true";
        }
        var effect = Append(action);
        next.SetProperties(effect, "", owner, amount, visible: visible);
        next.Connect(previous, port, effect);
        if (function is Guid call)
        {
            var invoke = Append(GraphNodeTypes.CallFunction, call);
            next.Connect(effect, "out", invoke);
            previous = invoke;
        }
        else previous = effect;
        var end = Append(GraphNodeTypes.End);
        next.Connect(previous, "out", end);
        CompileDocument(next.Document);
        Change(next.Document);
        return entry;
    }
}
