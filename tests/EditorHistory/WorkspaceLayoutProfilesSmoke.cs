using ProjectForge.Editor;

/// <summary>Exercise profile creation, explicit updates, deletion and restart without the real user's settings.</summary>
internal static class WorkspaceLayoutProfilesSmoke
{
    internal static void Run()
    {
        var wide = new PanelSizes(350, 380, 310, ResourceTab: true, ResourceHeight: 335);
        var compact = wide.DockLimits(960, 500);
        if (compact.Tree + compact.Inspector != 588 || compact.Bottom != 244 ||
            (wide with { SwapSides = true }).DockLimits(960, 500) != compact ||
            (wide with { Hierarchy = false }).DockLimits(960, 500).Inspector != 380 ||
            (wide with { Inspector = false }).DockLimits(960, 500).Tree != 350 ||
            wide.DockLimits(1920, 900) != (350d, 380d, 335d) ||
            wide.DockLimits(0, 0) != (350d, 380d, 335d) ||
            wide.DockLimits(700, 320) != (220d, 255d, 195d) ||
            (wide with { ResourceTab = false }).DockLimits(960, 320).Bottom != 85 ||
            wide.Left != 350 || wide.Right != 380 || wide.ResourceHeight != 335)
            throw new Exception("Adaptive workspace limits must preserve profile sizes and logical docking");
        var root = Path.Combine(Path.GetTempPath(), "forge-workspace-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(root, "profiles.json");
        var first = new PanelSizes(280, 300, 220, 32, true, false, false, true, true);
        var second = new PanelSizes(290, 330, 100, 8, false, true, true, false, false, true, true, true, 265);
        if ((first with { ResourceHeight = double.NaN }).Normalized().ResourceHeight != 228 ||
            (second with { ResourceHeight = 900 }).Normalized().ResourceHeight != 335)
            throw new Exception("Resource splitter validation");
        try
        {
            // Legacy layouts did not contain dock placement fields: retain their original arrangement.
            Directory.CreateDirectory(root);
            File.WriteAllText(path, """
                {"Version":1,"Profiles":[{"Name":"Legacy","Layout":{"Left":280,"Right":300,"Bottom":220,"Step":32,"Snap":true,"Visible":false,"Hierarchy":false,"Inspector":true,"Output":true}}]}
                """);
            var legacy = new WorkspaceLayoutProfiles(path);
            if (legacy.Items.Single().Layout != first || !legacy.TryRemove("Legacy") || !legacy.TrySave())
                throw new Exception("Workspace legacy docking compatibility");
            var profiles = new WorkspaceLayoutProfiles(path);
            if (!profiles.TryAdd(" Сцена ", first) || profiles.TryAdd("сцена", second) ||
                profiles.TryAdd(" ", first) || profiles.TryAdd("bad\nname", first) ||
                !profiles.TryAdd("Тестирование", second) || !profiles.TrySave())
                throw new Exception("Workspace create/validation");
            profiles = new(path);
            if (profiles.Items.Count != 2 || profiles.Items[0] != new WorkspaceLayoutProfile("Сцена", first) ||
                profiles.Items[1].Layout != second) throw new Exception("Workspace persisted snapshots");
            var changed = first with { Left = 900, Right = double.NaN, Bottom = 0, Step = -1 };
            if (!profiles.TryUpdate("СЦЕНА", changed) || profiles.Items[0].Layout != changed.Normalized() ||
                profiles.Items[1].Layout != second || !profiles.TryRemove("Тестирование") ||
                profiles.TryRemove("Тестирование") || !profiles.TrySave()) throw new Exception("Workspace replace/delete");
            profiles = new(path);
            if (profiles.Items.Count != 1 || profiles.Items[0].Layout != changed.Normalized() ||
                Directory.EnumerateFiles(root).Count() != 1) throw new Exception("Workspace atomic replacement");
            for (int i = 1; i < WorkspaceLayoutProfiles.Limit; i++)
                if (!profiles.TryAdd("Layout " + i, second)) throw new Exception("Workspace bounded insert");
            if (profiles.TryAdd("Overflow", first) || !profiles.TrySave()) throw new Exception("Workspace limit");
            File.WriteAllText(path, "{broken");
            if (new WorkspaceLayoutProfiles(path).Items.Count != 0) throw new Exception("Workspace corrupt fallback");
            File.WriteAllText(path, new string('x', 32 * 1024 + 1));
            if (new WorkspaceLayoutProfiles(path).Items.Count != 0) throw new Exception("Workspace size check");
            var failed = new WorkspaceLayoutProfiles(Path.Combine(path, "impossible.json"));
            if (!failed.TryAdd("Local", first) || failed.TrySave() || failed.Items.Single().Layout != first)
                throw new Exception("Workspace session fallback");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
