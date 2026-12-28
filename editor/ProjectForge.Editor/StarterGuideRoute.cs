namespace ProjectForge.Editor;

/// <summary>A localized guide description can carry one exact authored parameter, e.g. the dialogue interaction key.</summary>
internal sealed record StarterGuideText(string Key, string? Argument = null)
{
    internal string Text => Argument is null ? EditorLocalization.Get(Key) : EditorLocalization.Format(Key, Argument);
    internal bool Matches(string term) => Text.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        EditorLocalization.DialogContains(Key, term);
}

/// <summary>Curated first-project routes correspond to actual launcher identities, not names of reopened scenes.</summary>
internal sealed record StarterGuideRoute(string OptionId, string TitleKey, string? TargetRoleKey, string? Asset,
    double X, double Y, Guid? RequiredId = null, bool Proximity = false, string? InteractionKey = null)
{
    internal bool IsQuest => OptionId == "TemplateQuestLabOption";

    /// <summary>Accept only supported exact starter choices; optional dialogue settings come from the validated creation dialog.</summary>
    internal static StarterGuideRoute? Create(string? optionId, DialogueLabCopy? dialogue = null) => optionId switch
    {
        "TemplateQuestLabOption" => new(optionId, "TemplateQuestLab", "QuestLabCrystal", "Assets/Sprites/crystal.png", -205, 0),
        "TemplateDemoOption" => new(optionId, "TemplateDemo", "HelpStarterBeacon", "Assets/Sprites/beacon.png", 190, -95,
            Guid.Parse("29658894-0f89-5a96-ba27-cedad9b5b47b")),
        "TemplateDialogueLabOption" => new(optionId, "TemplateDialogueLab", "DialogueLabCrystal", "Assets/Sprites/crystal.png", -145, -35,
            Proximity: dialogue?.Proximity == true, InteractionKey: dialogue?.InteractionKey),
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

    /// <summary>Preserve the QuestLab tutorial and provide truthful instructions for all other generated routes.</summary>
    internal StarterGuideText? Description(string topic)
    {
        if (IsQuest) return null;
        string kind = OptionId switch
        {
            "TemplateDemoOption" => "Demo",
            "TemplateDialogueLabOption" => "Dialogue",
            "TemplateTimedRelayOption" => "Relay",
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
            "GettingStartedExport" => new("HelpStarterExport"),
            _ => null
        };
    }
}
