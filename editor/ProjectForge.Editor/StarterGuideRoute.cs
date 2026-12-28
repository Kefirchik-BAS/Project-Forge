using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>A localized guide description can carry one exact authored parameter, e.g. the dialogue interaction key.</summary>
internal sealed record StarterGuideText(string Key, string? Argument = null)
{
    internal string Text => Argument is null ? EditorLocalization.Get(Key) : EditorLocalization.Format(Key, Argument);
    internal bool Matches(string term) => Text.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        EditorLocalization.DialogContains(Key, term);
}

/// <summary>A created route's exact authored scene reference, kept as a historical onboarding snapshot.</summary>
internal sealed record StarterGuideBranchScene(int Choice, Guid Id, string File, string Name);

/// <summary>Curated first-project routes correspond to actual launcher identities, not names of reopened scenes.</summary>
internal sealed record StarterGuideRoute(string OptionId, string TitleKey, string? TargetRoleKey, string? Asset,
    double X, double Y, Guid? RequiredId = null, bool Proximity = false, string? InteractionKey = null)
{
    internal bool IsQuest => OptionId == "TemplateQuestLabOption";
    internal bool IsBranchExpedition => OptionId == "TemplateBranchExpeditionOption";

    /// <summary>Accept only supported exact starter choices; optional dialogue settings come from the validated creation dialog.</summary>
    internal static StarterGuideRoute? Create(string? optionId, DialogueLabCopy? dialogue = null) => optionId switch
    {
        "TemplateQuestLabOption" => new(optionId, "TemplateQuestLab", "QuestLabCrystal", "Assets/Sprites/crystal.png", -205, 0),
        "TemplateDemoOption" => new(optionId, "TemplateDemo", "HelpStarterBeacon", "Assets/Sprites/beacon.png", 190, -95,
            Guid.Parse("29658894-0f89-5a96-ba27-cedad9b5b47b")),
        "TemplateDialogueLabOption" => new(optionId, "TemplateDialogueLab", "DialogueLabCrystal", "Assets/Sprites/crystal.png", -145, -35,
            Proximity: dialogue?.Proximity == true, InteractionKey: dialogue?.InteractionKey),
        "TemplateBranchExpeditionOption" => new(optionId, "TemplateBranchExpedition", "ExpeditionGuide", "Assets/Sprites/robot-02.png", -175, 0),
        "TemplateExpeditionPassOption" => new(optionId, "TemplateExpeditionPass", "ExpeditionGuide", "Assets/Sprites/robot-02.png", -175, 0),
        "TemplateTimedRelayOption" => new(optionId, "TemplateTimedRelay", "RelayLamp", "Assets/Sprites/beacon.png", 250, -25),
        "TemplateEmptyOption" => new(optionId, "TemplateEmpty", null, null, 0, 0),
        _ => null
    };

    /// <summary>Resolve once, only right after creation. Ambiguous or changed starter geometry is not guessed.</summary>
    internal Guid? ResolveTarget(ForgeSceneManifest scene)
    {
        if (Asset is null) return null;
        var matches = scene.Entities.Where(entity =>
            (!RequiredId.HasValue || entity.Id == RequiredId) && ForgeSceneSprite2D.ReadAssetPath(entity) == Asset &&
            ForgeSceneTransform2D.Read(entity) is var pose && pose.PositionX == X && pose.PositionY == Y).ToArray();
        return matches.Length == 1 ? matches[0].Id : null;
    }

    /// <summary>Resolve the generated choice portal from exact authored links, not translated scene labels.</summary>
    internal StarterGuideBranchScene[]? ResolveBranchScenes(ForgeSceneManifest camp, GraphDocument graph, SceneCatalogRow[] rows)
    {
        if (!IsBranchExpedition) return null;
        var portals = camp.Entities.Where(entity => ForgeSceneSprite2D.ReadAssetPath(entity) == "Assets/Sprites/beacon.png" &&
            ForgeSceneTransform2D.Read(entity) is { PositionX: 240, PositionY: 0 } &&
            SceneBox2D.Read(entity) is { IsTrigger: true }).ToArray();
        if (portals.Length != 1) return null;
        var entries = graph.Nodes.Where(node => node.NodeTypeId == GraphNodeTypes.TriggerEnter &&
            SceneGraphDraft.ReadId(node, "entity_id") == portals[0].Id &&
            graph.Events.Any(e => e.EntryNodeId == node.Id)).ToArray();
        if (entries.Length != 1) return null;
        GraphNode? Next(GraphNode? node, string port)
        {
            if (node is null) return null;
            var links = graph.Connections.Where(edge => edge.FromNodeId == node.Id && edge.FromPortId == port).ToArray();
            return links.Length == 1 ? graph.Nodes.SingleOrDefault(n => n.Id == links[0].ToNodeId) : null;
        }
        bool Choice(GraphNode? node, string value) => node is { NodeTypeId: GraphNodeTypes.BranchSessionInt } &&
            SceneGraphDraft.ReadValue(node, "key") == "Route.Choice" && SceneGraphDraft.ReadValue(node, "operation") == "eq" &&
            SceneGraphDraft.ReadValue(node, "value") == value;
        StarterGuideBranchScene? Target(GraphNode? node, int choice)
        {
            if (node is not { NodeTypeId: GraphNodeTypes.ChangeScene } ||
                SceneGraphDraft.ReadId(node, "scene_id") is not Guid id || id == camp.SceneId) return null;
            var matches = rows.Where(row => row.Id == id && !string.IsNullOrWhiteSpace(row.Name)).ToArray();
            return matches.Length == 1 ? new(choice, id, matches[0].File, matches[0].Name!) : null;
        }
        var firstCondition = Next(entries[0], "out");
        var secondCondition = Next(firstCondition, "false");
        if (!Choice(firstCondition, "1") || !Choice(secondCondition, "2")) return null;
        var first = Target(Next(firstCondition, "true"), 1);
        var second = Target(Next(secondCondition, "true"), 2);
        return first is not null && second is not null && first.Id != second.Id ? [first, second] : null;
    }

    /// <summary>Preserve the QuestLab tutorial and provide truthful instructions for all other generated routes.</summary>
    internal StarterGuideText? Description(string topic)
    {
        if (IsQuest) return null;
        string kind = OptionId switch
        {
            "TemplateDemoOption" => "Demo",
            "TemplateDialogueLabOption" => "Dialogue",
            "TemplateTimedRelayOption" => "Relay",
            "TemplateBranchExpeditionOption" => "Branch",
            "TemplateExpeditionPassOption" => "Pass",
            _ => "Empty"
        };
        return topic switch
        {
            "GettingStartedCreate" => new("HelpStarterCreated", EditorLocalization.Get(TitleKey)),
            "GettingStartedEdit" => Asset is null ? new("HelpStarterEmptyEdit") :
                new("HelpStarterEdit", EditorLocalization.Get(TargetRoleKey!)),
            "GettingStartedPlay" when kind == "Dialogue" && Proximity && InteractionKey is not null =>
                new("HelpStarterDialogueInteractionPlay", InteractionKey),
            "GettingStartedPlay" when kind == "Dialogue" && Proximity => new("HelpStarterDialogueProximityPlay"),
            "GettingStartedPlay" => new("HelpStarter" + kind + "Play"),
            "GettingStartedLogic" => new("HelpStarter" + kind + "Logic"),
            "GettingStartedExport" when kind is "Branch" or "Pass" => new("HelpStarter" + kind + "Export"),
            "GettingStartedExport" => new("HelpStarterExport"),
            _ => null
        };
    }
}
