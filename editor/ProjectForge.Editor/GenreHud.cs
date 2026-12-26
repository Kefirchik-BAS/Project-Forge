using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Editable genre layouts using ordinary HUD components and runtime bindings.</summary>
internal static class GenreHud
{
    internal static readonly string[] Names = ["Shooter", "Rpg", "Platform", "Race", "Survival", "Adventure", "Tester"];

    /// <summary>Create independent identities for each insertion. No gameplay commands are registered.</summary>
    internal static HudDocument Create(string genre)
    {
        List<HudText> texts = [];
        List<HudMeter> meters = [];
        List<HudButton> buttons = [];
        const HudAnchor tl = HudAnchor.TopLeft, tr = HudAnchor.TopRight, bl = HudAnchor.BottomLeft, br = HudAnchor.BottomRight;
        string T(string key) => EditorLocalization.Get("Genre" + key);
        HudBinding Bind(HudValueSource source, string? key = null) => new() { Source = source, SessionKey = key };
        void Label(string key, HudAnchor anchor, double x, double y, string color, HudBinding? binding = null, int font = 18) =>
            texts.Add(new HudText { Id = Guid.NewGuid(), Text = T(key) + (binding is null ? "" : " "), Anchor = anchor,
                OffsetX = x, OffsetY = y, Width = 220, Height = 32, FontSize = font, Color = color, Binding = binding });
        void Bar(string key, HudAnchor anchor, double y, string color, HudBinding binding, int max = 100) =>
            meters.Add(new HudMeter { Id = Guid.NewGuid(), Text = T(key), Anchor = anchor, OffsetX = 22, OffsetY = y,
                Width = 240, Height = 26, FontSize = 15, Minimum = 0, Maximum = max, Color = "#FFFFFF",
                Background = "#202737", Fill = color, Binding = binding });
        void ActionKey(string key, HudAnchor anchor, double x, string color) =>
            buttons.Add(new HudButton { Id = Guid.NewGuid(), Text = T(key), Anchor = anchor, OffsetX = x, OffsetY = 22,
                Width = 134, Height = 40, FontSize = 16, Color = "#FFFFFF", Background = color });
        var health = Bind(HudValueSource.Health);
        var collected = Bind(HudValueSource.Collected);
        switch (genre)
        {
            case "Tester":
                Label("Fps", tl, 16, 16, "#87F2CF", Bind(HudValueSource.Fps), 16);
                Label("FrameTime", tl, 16, 48, "#FFFFFF", Bind(HudValueSource.FrameTime), 16);
                Label("WorstFrameTime", tl, 16, 80, "#FFD36B", Bind(HudValueSource.WorstFrameTime), 16);
                Label("UpdateTime", tl, 16, 112, "#FFFFFF", Bind(HudValueSource.UpdateTime), 16);
                Label("ViewTime", tl, 16, 144, "#FFFFFF", Bind(HudValueSource.ViewTime), 16);
                Label("NvidiaGpu", bl, 16, 208, "#87D9FF", Bind(HudValueSource.NvidiaGpu), 16);
                Label("NvidiaVram", bl, 16, 176, "#FFFFFF", Bind(HudValueSource.NvidiaVramUsedMiB), 16);
                Label("SystemCpu", bl, 16, 144, "#87D9FF", Bind(HudValueSource.SystemCpu), 16);
                Label("SystemMemoryPercent", bl, 16, 112, "#FFFFFF", Bind(HudValueSource.SystemMemoryPercent), 16);
                Label("SystemMemoryUsed", bl, 16, 80, "#FFFFFF", Bind(HudValueSource.SystemMemoryUsedMiB), 16);
                Label("Cpu", bl, 16, 48, "#87D9FF", Bind(HudValueSource.Cpu), 16);
                Label("Memory", bl, 16, 16, "#FFFFFF", Bind(HudValueSource.Memory), 16);
                break;
            case "Shooter":
                Bar("Health", bl, 22, "#B63345", health);
                Label("Ammo", br, 22, 22, "#FFD37D", Bind(HudValueSource.SessionInt, "Ammo"), 22);
                texts.Add(new HudText { Id = Guid.NewGuid(), Text = "+", Anchor = HudAnchor.Center, OffsetX = 0,
                    OffsetY = 0, Width = 32, Height = 32, FontSize = 24, Color = "#FFFFFF" });
                break;
            case "Rpg":
                Bar("Health", tl, 22, "#A93456", health);
                Bar("Mana", tl, 54, "#325BBB", Bind(HudValueSource.SessionInt, "Mana"));
                Label("Level", tl, 22, 86, "#FFDA92", Bind(HudValueSource.SessionInt, "Level"));
                ActionKey("Bag", br, 22, "#62448A"); ActionKey("Skills", br, 166, "#384A78");
                break;
            case "Platform":
                Label("Coins", tl, 20, 18, "#FFE06C", collected, 22);
                Label("Goal", tr, 20, 18, "#ACEDFF", Bind(HudValueSource.Goal));
                Bar("Health", bl, 22, "#158357", health);
                break;
            case "Race":
                Label("Lap", tl, 22, 18, "#B4F864", Bind(HudValueSource.SessionInt, "Lap"), 22);
                Label("Time", tr, 22, 18, "#FFFFFF", Bind(HudValueSource.SessionInt, "Seconds"));
                Bar("Boost", br, 22, "#1971A3", Bind(HudValueSource.PlayerSpeedPercent), 200);
                break;
            case "Survival":
                Bar("Health", bl, 22, "#AC3842", health);
                Bar("Food", bl, 54, "#A06422", Bind(HudValueSource.SessionInt, "Food"));
                Bar("Water", bl, 86, "#16788F", Bind(HudValueSource.SessionInt, "Water"));
                ActionKey("Craft", br, 22, "#446443"); ActionKey("Bag", br, 166, "#584E39");
                break;
            case "Adventure":
                Label("Found", tr, 22, 20, "#A1E3C6", collected);
                Label("Goal", tr, 22, 54, "#FFFFFF", Bind(HudValueSource.Goal));
                ActionKey("Map", bl, 22, "#266F69"); ActionKey("Journal", bl, 166, "#74512F");
                break;
            default: throw new ArgumentOutOfRangeException(nameof(genre));
        }
        var result = HudDocument.Empty with { Texts = texts.ToArray(), Buttons = buttons.ToArray(), Meters = meters.ToArray() };
        HudLayout.Validate(result);
        return result;
    }

    /// <summary>Keep existing IDs, images and graph links. Reject the entire addition on overflow.</summary>
    internal static HudDocument Append(HudDocument original, HudDocument extra)
    {
        var result = original with { Texts = [..original.Texts, ..extra.Texts],
            Buttons = [..original.Buttons, ..extra.Buttons], Meters = [..original.Meters, ..extra.Meters] };
        HudLayout.Validate(result);
        return result;
    }
}
