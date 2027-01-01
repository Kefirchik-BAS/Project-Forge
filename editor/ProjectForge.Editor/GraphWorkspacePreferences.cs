using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Presentation-only graph settings. These settings never change graph execution or project files.</summary>
internal sealed record GraphWorkspacePreferences
{
    internal static readonly string[] Sides = ["left", "right", "top", "bottom"];
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ProjectForge", "graph-workspace.json");

    public bool ShowPaletteBar { get; init; } = true;
    public bool ShowCreationBar { get; init; }
    public bool ShowCanvasBar { get; init; }

    /// <summary>Apply only controls owned by the palette dialog, preserving all node appearance settings.</summary>
    internal GraphWorkspacePreferences WithPalette(bool palette, bool creation, bool canvas, int[] hidden,
        string[] favorites, Dictionary<string,string[]> layouts) => this with
    {
        ShowPaletteBar=palette, ShowCreationBar=creation, ShowCanvasBar=canvas,
        HiddenCategories=hidden, Favorites=favorites, PortLayouts=layouts
    };

    public Dictionary<Guid, NodeAppearance> NodeOverrides { get; init; } = new();
    public Dictionary<string, NodeAppearance> NodeStyles { get; init; } = new();

    internal sealed record NodeAppearance(double Width = 230, double Height = 142, string Shape = "rounded")
    {
        /// <summary>Bound visual dimensions and restrict shapes to supported card outlines.</summary>
        internal bool Valid => double.IsFinite(Width) && double.IsFinite(Height) &&
            Width is >= 210 and <= 800 && Height is >= 142 and <= 800 &&
            Shape is "rounded" or "rectangle";
    }

    /// <summary>Return a validated visual style for this node type.</summary>
    internal NodeAppearance Style(string type) =>
        NodeStyles.TryGetValue(type, out var style) && style is { Valid: true } ? style : new();

    /// <summary>Prefer an individual node's presentation over its type default.</summary>
    internal NodeAppearance Style(string type, Guid id) =>
        NodeOverrides.TryGetValue(id, out var style) && style is { Valid: true } ? style : Style(type);

    public int[] HiddenCategories { get; init; } = [];
    public string[] Favorites { get; init; } = [];
    public string[] ReadyFunctionFavorites { get; init; } = [];
    public string[] ReadyRuleFavorites { get; init; } = [];
    public Dictionary<string, string[]> PortLayouts { get; init; } = new();

    /// <summary>Read bounded, validated preferences and recover defaults if the file is damaged.</summary>
    internal static GraphWorkspacePreferences Load()
    {
        try
        {
            if (!File.Exists(SettingsPath) || new FileInfo(SettingsPath).Length > 65536) return new();
            var value = JsonSerializer.Deserialize<GraphWorkspacePreferences>(File.ReadAllText(SettingsPath));
            if (value is null || value.HiddenCategories is null || value.Favorites is null || value.PortLayouts is null || value.NodeStyles is null || value.NodeOverrides is null) return new();
            return value with
            {
                NodeOverrides = value.NodeOverrides.Where(p => p.Key != Guid.Empty && p.Value is { Valid: true }).ToDictionary(p => p.Key, p => p.Value),
                NodeStyles = value.NodeStyles.Where(p => SceneGraphDraft.Types.Contains(p.Key) && p.Value is { Valid: true })
                    .ToDictionary(p => p.Key, p => p.Value),
                HiddenCategories = value.HiddenCategories.Where(n => n is >= 1 and <= 8).Distinct().ToArray(),
                Favorites = value.Favorites.Where(SceneGraphDraft.Types.Contains).Distinct().ToArray(),
                ReadyFunctionFavorites = (value.ReadyFunctionFavorites??[]).Where(GraphFunctionRecipeCatalog.ValidStableKey).Distinct(StringComparer.Ordinal).Take(256).ToArray(),
                ReadyRuleFavorites = (value.ReadyRuleFavorites??[]).Where(GraphRuleRecipeCatalog.ValidStableId).Distinct(StringComparer.Ordinal).Take(256).ToArray(),
                PortLayouts = value.PortLayouts.Where(pair => SceneGraphDraft.Types.Contains(pair.Key) && ValidLayout(pair.Key, pair.Value))
                    .ToDictionary(pair => pair.Key, pair => pair.Value)
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { return new(); }
    }

    /// <summary>Save user preferences independently of the project and replace the old file atomically.</summary>
    internal void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        string temporary = SettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this));
            File.Move(temporary, SettingsPath, true);
        }
        finally { File.Delete(temporary); }
    }

    /// <summary>Validate port identities, uniqueness and allowed display sides.</summary>
    internal static bool ValidLayout(string type, string[]? layout)
    {
        if (layout is null || !SceneGraphDraft.Types.Contains(type)) return false;
        var ids = GraphNodeTypes.Ports(type).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        return layout.Length == ids.Count && layout.All(item =>
        {
            if (item is null) return false;
            var parts = item.Split(':');
            return parts.Length == 2 && ids.Remove(parts[0]) && Sides.Contains(parts[1]);
        }) && ids.Count == 0;
    }

    /// <summary>Return the display order and sides, using the original left-to-right layout by default.</summary>
    internal string[] Layout(string type) =>
        PortLayouts.TryGetValue(type, out var saved) && ValidLayout(type, saved) ? saved :
        GraphNodeTypes.Ports(type).Select(p => p.Id + ":" + (p.Direction == "input" ? "left" : "right")).ToArray();

    /// <summary>Calculate the visible connection point in card coordinates for a named port.</summary>
    internal Avalonia.Point Anchor(string type, string id, double width, double height)
    {
        var items = Layout(type).Select(item => item.Split(':')).ToArray();
        var item = items.FirstOrDefault(parts => parts[0] == id);
        if (item is null) return new Avalonia.Point(width, 93);
        var group = items.Where(parts => parts[1] == item[1]).ToArray();
        int index = Array.FindIndex(group, parts => parts[0] == id);
        double fraction = (index + 1.0) / (group.Length + 1);
        // Keep the familiar vertical positions for the default two-branch layout.
        double y = height == 142 && group.Length <= 2 ? 93 + 31 * index :
            78 + (height - 94) * (index + 1.0) / (group.Length + 1);
        return item[1] switch
        {
            "left" => new(0, y), "right" => new(width, y),
            "top" => new(width * fraction, 0), _ => new(width * fraction, height)
        };
    }
}
