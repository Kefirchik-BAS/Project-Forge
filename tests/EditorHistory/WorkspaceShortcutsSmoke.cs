using ProjectForge.Editor;

/// <summary>Verify conflicts, reserved commands, atomic persistence and recovery from invalid local files.</summary>
internal static class WorkspaceShortcutsSmoke
{
    internal static void Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "forge-shortcuts-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(root, "bindings.json");
        var defaults = new WorkspaceShortcutBindings();
        var changed = defaults with { FocusScene = "F2", FitScene = "", FocusSelection = "Ctrl+Shift+F", PreviousSelection = "F3", NextSelection = "" };

        try
        {
            var prefs = new WorkspaceShortcuts(path);
            if (prefs.Bindings != defaults || !defaults.IsValid() || !prefs.TryApply(changed) ||
                prefs.TryApply(changed with { Palette = "F2" }) ||
                prefs.TryApply(changed with { NextSelection = "F3" }) || prefs.Bindings != changed ||
                !prefs.TryApply(changed with { FocusSelection = "" }) ||
                prefs.TryApply(changed with { Palette = "F5" }) ||
                prefs.TryApply(changed with { Palette = "Ctrl+Shift+S" }) ||
                prefs.TryApply(changed with { Palette = null! }) ||
                !prefs.TryApply(changed) || !prefs.TrySave())
                throw new Exception("Workspace shortcut validation");
            prefs = new(path);
            var tools = changed with { ResourceDock = "F4", LocateResource = "", Hud = "Ctrl+Space", Logic = "Ctrl+Shift+G" };
            if (!prefs.TryApply(tools) || prefs.TryApply(tools with { Script = tools.Logic }) ||
                prefs.TryApply(tools with { Mechanics = "F4" }) || !prefs.TrySave() ||
                new WorkspaceShortcuts(path).Bindings != tools || !prefs.TryApply(changed))
                throw new Exception("Resource and tool bindings must round trip and reject cross-group collisions");
            if (prefs.Bindings != changed || !prefs.TryApply(defaults) || !prefs.TrySave() ||
                new WorkspaceShortcuts(path).Bindings != defaults || Directory.EnumerateFiles(root).Count() != 1)
                throw new Exception("Workspace shortcut atomic restart/reset");
            File.WriteAllText(path, """{"Version":1,"Bindings":{"Palette":"Ctrl+Shift+P","FocusScene":"F2","FitScene":"","FocusSelection":"Ctrl+Shift+F"}}""");
            if (new WorkspaceShortcuts(path).Bindings != changed with { PreviousSelection = "Alt+Left", NextSelection = "Alt+Right" })
                throw new Exception("Legacy four-shortcut profile migration");
            File.WriteAllText(path, """{"Version":1,"Bindings":{"Palette":"F11","FocusScene":"F11","FitScene":"F","FocusSelection":"Shift+F"}}""");
            if (new WorkspaceShortcuts(path).Bindings != defaults)
                throw new Exception("Workspace shortcut conflict fallback");
            File.WriteAllText(path, "{broken");
            if (new WorkspaceShortcuts(path).Bindings != defaults)
                throw new Exception("Workspace shortcut corrupt fallback");
            File.WriteAllText(path, new string('x', 4097));
            if (new WorkspaceShortcuts(path).Bindings != defaults)
                throw new Exception("Workspace shortcut size fallback");
            var failed = new WorkspaceShortcuts(Path.Combine(path, "impossible.json"));
            if (!failed.TryApply(changed) || failed.TrySave() || failed.Bindings != changed)
                throw new Exception("Workspace shortcut session fallback");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
