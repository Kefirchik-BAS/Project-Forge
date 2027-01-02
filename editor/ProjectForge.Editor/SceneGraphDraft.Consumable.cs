using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>
    /// Insert one editable healing recipe. All selected inputs share one flow and never replace authored handlers.
    /// The current player's health is sampled for each input; spending and graph commands commit only after successful dispatch.
    /// </summary>
    internal Guid InsertConsumableRecipe(ForgeSceneManifest scene, ConsumableRecipeSettings options)
    {
        if (!options.IsValid) throw new InvalidOperationException(EditorLocalization.Get("GraphConsumableInvalid"));
        if (!ConsumableRecipeSettings.HasPlayer(scene) || ScenePlayer.Read(scene).Id is not Guid player || !_sceneEntities.Contains(player))
            throw new InvalidOperationException(EditorLocalization.Get("GraphConsumableNeedsPlayer"));
        if (!options.SourcesAvailable(scene, Document) || options.Button is Guid buttonId && !_sceneButtons.Contains(buttonId))
            throw new InvalidOperationException(EditorLocalization.Get("GraphConsumableInputUnavailable"));

        // Construct a complete candidate in a private snapshot; existing entries, scene and authored bytes stay unchanged.
        var next = new SceneGraphDraft(Document, _triggers, _sceneTargets, _sceneEntities, _sceneButtons, _hudElements, _sceneAnimations,
            _animationClips, _dynamicBodies, _solidBodies, _angularBodies, _transformTargets, _sceneLights, _sceneEmitters,
            _sceneObjects3D, _dynamicBodies3D, _physicalBodies3D, _positionTargets3D, _animationMarkers, _hudTexts, _behaviourKinds);
        double y = Document.Nodes.Length == 0 ? 50 : Document.Nodes.Max(n => n.Position.Y) + 360;
        if (y > 99400 || Document.Connections.Length + 17 > GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var health = Local("GraphConsumableHealthSnapshot");
        var amount = Local("GraphConsumableInventorySnapshot");
        var readHealth = next.AddNode(GraphNodeTypes.ReadGameInt, 320, y);
        next.SetProperties(readHealth, "health", health, 0);
        Guid? focus = null;
        if (options.Key is { } key)
        {
            var entry = next.AddNode(GraphNodeTypes.KeyDown, 40, y);
            next.SetProperties(entry, key, null, 0); next.Connect(entry, "out", readHealth);
            focus = entry;
        }
        if (options.Button is Guid button)
        {
            var entry = next.AddNode(GraphNodeTypes.UiClick, 40, y + (focus.HasValue ? 220 : 0));
            next.SetProperties(entry, "", button, 0); next.Connect(entry, "out", readHealth);
            focus ??= entry;
        }
        var living = next.AddNode(GraphNodeTypes.BranchIntGt, 600, y);
        next.SetProperties(living, "", health, 0);
        var injured = next.AddNode(GraphNodeTypes.BranchIntLt, 880, y);
        next.SetProperties(injured, "", health, 100);
        var enough = next.AddNode(GraphNodeTypes.BranchSessionInt, 1160, y);
        next.SetProperties(enough, options.CounterKey, null, options.Cost, sessionOperation: "ge");
        next.Connect(readHealth, "out", living); next.Connect(living, "true", injured); next.Connect(injured, "true", enough);
        Failure(living, "GraphConsumableNotLiving", 880, y + 280);
        Failure(injured, "GraphConsumableFullHealth", 1160, y + 560);

        var missingRead = next.AddNode(GraphNodeTypes.LoadSessionInt, 1440, y + 280);
        next.SetProperties(missingRead, options.CounterKey, amount, 0);
        var missing = next.AddNode(GraphNodeTypes.MessageInt, 1720, y + 280);
        next.SetProperties(missing, options.MissingPrefix, amount, 0);
        var waiting = next.AddNode(GraphNodeTypes.End, 2000, y + 280);
        next.Connect(enough, "false", missingRead); next.Connect(missingRead, "out", missing); next.Connect(missing, "out", waiting);

        var spend = next.AddNode(GraphNodeTypes.CommandSessionInt, 1440, y);
        next.SetProperties(spend, options.CounterKey, null, options.Cost, sessionOperation: "subtract");
        var heal = next.AddNode(GraphNodeTypes.ChangeHealth, 1720, y);
        next.SetProperties(heal, "", null, options.Healing);
        var remaining = next.AddNode(GraphNodeTypes.LoadSessionInt, 2000, y);
        next.SetProperties(remaining, options.CounterKey, amount, 0);
        var used = next.AddNode(GraphNodeTypes.MessageInt, 2280, y);
        next.SetProperties(used, options.UsedPrefix, amount, 0);
        var done = next.AddNode(GraphNodeTypes.End, 2560, y);
        next.Connect(enough, "true", spend); next.Connect(spend, "out", heal); next.Connect(heal, "out", remaining);
        next.Connect(remaining, "out", used); next.Connect(used, "out", done);
        if (next.NotesEditable)
        {
            next.SetNodeNote(readHealth, EditorLocalization.Get("GraphConsumableHealthNote"));
            next.SetNodeNote(enough, EditorLocalization.Get("GraphConsumableCostNote"));
        }
        Guid entryFocus = focus ?? throw new InvalidOperationException(EditorLocalization.Get("GraphConsumableInputUnavailable"));
        _ = next.Compile(); // Validate the entire graph, including both exact input identities and bounded event/variable budgets.
        Change(next.Document);
        return entryFocus;

        Guid Local(string label)
        {
            string name = EditorLocalization.Get(label), unique = name;
            for (int suffix = 2; next.Document.Variables.Any(v => string.Equals(v.Name, unique, StringComparison.OrdinalIgnoreCase)); suffix++)
                unique = name + " " + suffix;
            return next.AddVariable(unique, 0);
        }

        void Failure(Guid check, string label, double x, double py)
        {
            var message = next.AddNode(GraphNodeTypes.Message, x, py);
            next.SetProperties(message, EditorLocalization.Get(label), null, 0);
            var end = next.AddNode(GraphNodeTypes.End, x + 280, py);
            next.Connect(check, "false", message); next.Connect(message, "out", end);
        }
    }
}
