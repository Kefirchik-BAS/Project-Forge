namespace ProjectForge.Editor;

/// <summary>Launcher-only categories; the existing template options still own creation and availability.</summary>
internal enum ProjectTemplateCategory { Start, Gameplay, Presentation, Physics, Experimental3D, Other }

/// <summary>Describes a template by stable option identity, never by its mutable list position.</summary>
internal sealed record ProjectTemplateEntry(string Id, string Title, ProjectTemplateCategory Category,
    string DescriptionKey, bool Available)
{
    internal string Description => EditorLocalization.Get(DescriptionKey);

    /// <summary>Preserve the current build's availability distinction between missing assets and optional Box2D.</summary>
    internal string Availability => EditorLocalization.Get(Available ? "TemplateCatalogAvailable" :
        Category == ProjectTemplateCategory.Physics ? "TemplateCatalogPhysicsUnavailable" : "TemplateUnavailable");

    /// <summary>Search current title and bilingual descriptions/categories without changing the interface language.</summary>
    internal bool Matches(string? query)
    {
        foreach (var term in (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            if (!Title.Contains(term, StringComparison.OrdinalIgnoreCase) &&
                !Id.Contains(term, StringComparison.OrdinalIgnoreCase) &&
                !EditorLocalization.DialogContains(DescriptionKey, term) &&
                !EditorLocalization.DialogContains(ProjectTemplateCatalog.CategoryKey(Category), term))
                return false;
        return true;
    }
}

internal static class ProjectTemplateCatalog
{
    // Metadata uses exact option names. Appending/reordering templates never changes the chosen project.
    private static readonly Dictionary<string, (ProjectTemplateCategory Category, string Description)> Metadata =
        new(StringComparer.Ordinal)
        {
            ["TemplateEmptyOption"] = (ProjectTemplateCategory.Start, "TemplateCatalogEmpty"),
            ["TemplateDemoOption"] = (ProjectTemplateCategory.Start, "TemplateCatalogDemo"),
            ["TemplateAdventureOption"] = (ProjectTemplateCategory.Start, "TemplateCatalogAdventure"),
            ["TemplateCameraOption"] = (ProjectTemplateCategory.Gameplay, "TemplateCatalogCamera"),
            ["TemplateDecorOption"] = (ProjectTemplateCategory.Gameplay, "TemplateCatalogDecor"),
            ["TemplateContactOption"] = (ProjectTemplateCategory.Physics, "TemplateCatalogContact"),
            ["TemplateRayOption"] = (ProjectTemplateCategory.Physics, "TemplateCatalogRay"),
            ["TemplateAreaOption"] = (ProjectTemplateCategory.Physics, "TemplateCatalogArea"),
            ["TemplateJointOption"] = (ProjectTemplateCategory.Physics, "TemplateCatalogJoint"),
            ["TemplateMotionOption"] = (ProjectTemplateCategory.Physics, "TemplateCatalogMotion"),
            ["TemplateGraphDecorOption"] = (ProjectTemplateCategory.Gameplay, "TemplateCatalogGraphDecor"),
            ["TemplateTileMapOption"] = (ProjectTemplateCategory.Gameplay, "TemplateCatalogTileMap"),
            ["TemplateParticleOption"] = (ProjectTemplateCategory.Presentation, "TemplateCatalogParticles"),
            ["TemplateGardenOption"] = (ProjectTemplateCategory.Presentation, "TemplateCatalogGarden"),
            ["TemplateNightGardenOption"] = (ProjectTemplateCategory.Presentation, "TemplateCatalogNightGarden"),
            ["Template3DLabOption"] = (ProjectTemplateCategory.Experimental3D, "TemplateCatalog3DLab"),
            ["Template3DPhysicsLabOption"] = (ProjectTemplateCategory.Experimental3D, "TemplateCatalog3DPhysics"),
            ["Template3DRayLabOption"] = (ProjectTemplateCategory.Experimental3D, "TemplateCatalog3DRay"),
            ["Template3DSphereLabOption"] = (ProjectTemplateCategory.Experimental3D, "TemplateCatalog3DSphere"),
            ["Template3DContactLabOption"] = (ProjectTemplateCategory.Experimental3D, "TemplateCatalog3DContact"),
            ["Template3DCharacterLabOption"] = (ProjectTemplateCategory.Experimental3D, "TemplateCatalog3DCharacter"),
            ["Template3DGraphDecorOption"] = (ProjectTemplateCategory.Experimental3D, "TemplateCatalog3DGraph"),
            ["Template3DPersistentContactLabOption"] = (ProjectTemplateCategory.Experimental3D, "TemplateCatalog3DPersistent"),
            ["Template3DCollisionFilterLabOption"] = (ProjectTemplateCategory.Experimental3D, "TemplateCatalog3DFilter"),
            ["Template3DSensorLabOption"] = (ProjectTemplateCategory.Experimental3D, "TemplateCatalog3DSensor"),
            ["TemplateAnimationLabOption"] = (ProjectTemplateCategory.Presentation, "TemplateCatalogAnimation"),
            ["TemplateRouteLabOption"] = (ProjectTemplateCategory.Gameplay, "TemplateCatalogRoutes"),
            ["TemplateDialogueLabOption"] = (ProjectTemplateCategory.Gameplay, "TemplateCatalogDialogue"),
            ["TemplateInteractionLabOption"] = (ProjectTemplateCategory.Gameplay, "TemplateCatalogInteraction"),
            ["TemplateSessionLabOption"] = (ProjectTemplateCategory.Gameplay, "TemplateCatalogSession"),
            ["TemplateQuestLabOption"] = (ProjectTemplateCategory.Gameplay, "TemplateCatalogQuest"),
            ["TemplateUserCSharpLabOption"] = (ProjectTemplateCategory.Gameplay, "TemplateCatalogUserCSharp"),
            ["TemplateVaultEscapeOption"] = (ProjectTemplateCategory.Gameplay, "TemplateCatalogVaultEscape"),
            ["TemplateRecoveryStationOption"] = (ProjectTemplateCategory.Gameplay, "TemplateCatalogRecoveryStation"),
            ["TemplateTimedRelayOption"] = (ProjectTemplateCategory.Gameplay, "TemplateCatalogTimedRelay"),
            ["TemplateExpeditionPassOption"] = (ProjectTemplateCategory.Gameplay, "TemplateCatalogExpeditionPass"),
            ["TemplateBranchExpeditionOption"] = (ProjectTemplateCategory.Gameplay, "TemplateCatalogBranchExpedition")
        };

    // Curated by actual starter scope, independent of option order or translated text.
    private static readonly (string Id, string GuideKey)[] FirstProject =
    [
        ("TemplateQuestLabOption", "TemplateFirstQuest"),
        ("TemplateDemoOption", "TemplateFirstDemo"),
        ("TemplateDialogueLabOption", "TemplateFirstDialogue"),
        ("TemplateTimedRelayOption", "TemplateFirstRelay"),
        ("TemplateEmptyOption", "TemplateFirstEmpty")
    ];

    /// <summary>Only available, curated starters; never recommend an unavailable or experimental template.</summary>
    internal static ProjectTemplateEntry[] Recommended(IEnumerable<ProjectTemplateEntry> items) =>
        FirstProject.SelectMany(starter => items.Where(item => item.Id == starter.Id && item.Available)).ToArray();

    /// <summary>Concrete next steps for known first-project choices, independent of translated titles.</summary>
    internal static string? FirstProjectGuide(string id) => id switch
    {
        // More advanced samples have their own quick start without crowding the introductory shortlist.
        "TemplateBranchExpeditionOption" => "TemplateFirstBranchExpedition",
        "TemplateExpeditionPassOption" => "TemplateFirstExpeditionPass",
        _ => FirstProject.FirstOrDefault(starter => starter.Id == id).GuideKey
    };

    /// <summary>Unknown newly added options remain accessible with a neutral description rather than disappearing.</summary>
    internal static ProjectTemplateEntry Describe(string id, string title, bool available)
    {
        var item = Metadata.GetValueOrDefault(id, (ProjectTemplateCategory.Other, "TemplateCatalogOtherDescription"));
        return new(id, title, item.Item1, item.Item2, available);
    }

    /// <summary>Localize category names, including the fallback group for future templates.</summary>
    internal static string CategoryKey(ProjectTemplateCategory category) => category switch
    {
        ProjectTemplateCategory.Start => "TemplateCatalogStart",
        ProjectTemplateCategory.Gameplay => "TemplateCatalogGameplay",
        ProjectTemplateCategory.Presentation => "TemplateCatalogPresentation",
        ProjectTemplateCategory.Physics => "TemplateCatalogPhysics",
        ProjectTemplateCategory.Experimental3D => "TemplateCatalogExperimental3D",
        _ => "TemplateCatalogOther"
    };

    /// <summary>Combine category, availability and bilingual search; stable sorting keeps the starters first.</summary>
    internal static ProjectTemplateEntry[] Filter(IEnumerable<ProjectTemplateEntry> items, ProjectTemplateCategory? category,
        bool availableOnly, string? query) => items.Where(item => (!category.HasValue || item.Category == category) &&
            (!availableOnly || item.Available) && item.Matches(query)).OrderBy(item => item.Category).ToArray();
}
