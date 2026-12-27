using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Check the actual Avalonia overlay at full and reduced window sizes, including text fit and control separation.</summary>
    private static async Task CheckAdventureHudViewportAsync(RuntimePreviewWindow preview, HudDocument authored,
        string expectedObjective, string captureName, bool standalone, Action? refresh = null)
    {
        Guid objective = authored.Texts.Single(t => t.Binding is null && t.Text.StartsWith("Цель:", StringComparison.Ordinal)).Id;
        Guid controls = authored.Texts.Single(t => t.Binding is null && t.Text.StartsWith("WASD", StringComparison.Ordinal)).Id;
        foreach (var (width, height) in new[] { (960d, 640d), standalone ? (640d, 420d) : (740d, 540d) })
        {
            preview.Width = width; preview.Height = height;
            await Task.Delay(100);
            refresh?.Invoke();
            await Task.Delay(80);
            var overlay = preview.GetVisualDescendants().OfType<HudPreviewCanvas>().Single();
            var items = overlay.Children.Where(c => c.IsVisible && c.Tag is Guid).ToArray();
            int expected = authored.Texts.Length + authored.Images.Length + authored.Meters.Length + authored.Buttons.Length;
            if (items.Length != expected || overlay.Bounds.Width < 100 || overlay.Bounds.Height < 100)
                throw new Exception($"Adventure real HUD incomplete at {width}×{height}: {items.Length}/{expected}, {overlay.Bounds}");
            var objectiveLabel = (TextBlock)((Border)items.Single(c => c.Tag is Guid id && id == objective)).Child!;
            var controlsLabel = (TextBlock)((Border)items.Single(c => c.Tag is Guid id && id == controls)).Child!;
            if (objectiveLabel.Text != expectedObjective || controlsLabel.Text is not { } controlsText ||
                !controlsText.Contains("стрелки", StringComparison.Ordinal) || !controlsText.Contains("H — аптечка", StringComparison.Ordinal) ||
                !controlsText.Contains("Esc / F7", StringComparison.Ordinal) ||
                standalone && (objectiveLabel.FontSize < 11 || controlsLabel.FontSize < 10))
                throw new Exception($"Adventure actual objective / controls unreadable at {width}×{height}: {objectiveLabel.Text}; {objectiveLabel.FontSize:F1}/{controlsLabel.FontSize:F1}");
            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i]; Rect a = item.Bounds;
                if (a.Width <= 0 || a.Height <= 0 || a.X < -1 || a.Y < -1 ||
                    a.Right > overlay.Bounds.Width + 1 || a.Bottom > overlay.Bounds.Height + 1)
                    throw new Exception($"Adventure HUD element outside viewport: {item.Tag} {a}, {overlay.Bounds}");
                for (int j = i + 1; j < items.Length; j++)
                {
                    Rect b = items[j].Bounds;
                    if (Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X) > .5 &&
                        Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y) > .5)
                        throw new Exception($"Adventure HUD elements overlap: {items[i].Tag}, {items[j].Tag} at {width}×{height}");
                }
                // Buttons have fixed 3px padding; text and meters are authored as one unwrapped line.
                var label = item switch
                {
                    Border { Child: TextBlock text } => text,
                    Grid grid => grid.Children.OfType<TextBlock>().SingleOrDefault(),
                    _ => null
                };
                if (label is not null && !string.IsNullOrEmpty(label.Text))
                    CheckFit(label.Text, label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch, label.FontSize,
                        label.Foreground ?? Brushes.White, a.Width, a.Height, item.Tag);
                if (item is Button button && button.Content is string caption)
                    CheckFit(caption, button.FontFamily, button.FontStyle, button.FontWeight, button.FontStretch, button.FontSize,
                        button.Foreground ?? Brushes.White, a.Width - 6, a.Height - 6, item.Tag);
            }
            // The camera is authored with level bounds and extra upper margin: actual game sprites,
            // not just HUD rectangles, must stay clear of instructions and buttons at both sizes.
            var hudIds = items.Select(c => (Guid)c.Tag!).ToHashSet();
            var markers = preview.GetVisualDescendants().OfType<Border>()
                .Where(b => b.IsVisible && b.Tag is Guid id && !hudIds.Contains(id) && b.Child is Image { Source: not null }).ToArray();
            if (markers.Length < 2) throw new Exception("Adventure interaction icons were not rendered");
            foreach (var marker in markers)
            {
                Rect sprite = marker.Bounds;
                if (sprite.X < -1 || sprite.Y < -1 || sprite.Right > overlay.Bounds.Width + 1 || sprite.Bottom > overlay.Bounds.Height + 1)
                    throw new Exception($"Adventure interaction icon clipped: {marker.Tag} {sprite}, {overlay.Bounds}");
                foreach (var item in items)
                {
                    Rect hud = item.Bounds;
                    if (Math.Min(hud.Right, sprite.Right) - Math.Max(hud.X, sprite.X) > .5 &&
                        Math.Min(hud.Bottom, sprite.Bottom) - Math.Max(hud.Y, sprite.Y) > .5)
                        throw new Exception($"Adventure HUD overlays interaction icon: {marker.Tag}, {item.Tag} at {width}×{height}");
                }
            }
            CaptureTestWindow(preview, captureName + "-" + (int)width);
        }

        static void CheckFit(string text, FontFamily font, FontStyle style, FontWeight weight, FontStretch stretch,
            double size, IBrush foreground, double width, double height, object? tag)
        {
            var formatted = new FormattedText(text, CultureInfo.GetCultureInfo("ru-RU"), FlowDirection.LeftToRight,
                new Typeface(font, style, weight, stretch), size, foreground);
            if (formatted.WidthIncludingTrailingWhitespace > width + 1 || formatted.Height > height + 1)
                throw new Exception($"Adventure HUD caption clips: {tag} '{text}' {formatted.WidthIncludingTrailingWhitespace:F1}×{formatted.Height:F1} > {width:F1}×{height:F1}");
        }
    }

    /// <summary>Exercise the graph-owned collection mission in an editable copy and the exported Data project.</summary>
    private async Task VerifyAdventureCampaignAsync(DirectoryInfo root)
    {
        const string count = "Экспедиция.Кристаллы", crystal1 = "Экспедиция.Кристалл1", crystal2 = "Экспедиция.Кристалл2";
        string sample = Path.GetFullPath("samples/Adventure");
        var originals = Directory.EnumerateFiles(sample, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, File.ReadAllBytes);
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Экспедиция — миссия", sample);
        async Task RunCampaign(ForgeProjectManifest manifest)
        {
            string directory = Path.GetDirectoryName(manifest.ProjectFilePath)!;
            var levels = await _projectService.LoadSceneCatalogAsync(manifest);
            var lab = levels.Single(s => s.SceneId == manifest.DefaultScene);
            var warehouse = levels.Single(s => s.SceneId != manifest.DefaultScene);
            var graphs = await ProjectService.LoadSceneGraphsAsync(manifest, levels);
            var crystals = warehouse.Entities.Where(e => e.Name.StartsWith("Кристалл ", StringComparison.Ordinal))
                .OrderBy(e => e.Name, StringComparer.Ordinal).ToArray();
            if (crystals.Length != 2 || crystals.Any(e => SceneBox2D.Read(e) is not { IsTrigger: true, TriggerAction: 0 }))
                throw new Exception("Adventure persistent crystals must be passive graph triggers.");
            EngineRuntimeService Start(ForgeSceneManifest scene, GraphSessionState? state = null, PreviewCheckpoint? checkpoint = null)
            {
                var player = ScenePlayer.Read(scene);
                var world = EngineRuntimeService.StartScene(directory, scene.Entities,
                    scene.Entities.Single(e => e.Id == player.Id), player.Speed, SceneMovementKeys.Read(scene),
                    checkpoint, graphs[scene.SceneId].Compiled, hud: SceneHud.Read(scene), session: state);
                world.SetPaused(true); world.SetPreviewFocus(true);
                return world;
            }
            static void Move(EngineRuntimeService world, int key, int ticks, Func<bool>? stop = null)
            {
                world.SetMovementKey(key, true);
                for (int i = 0; i < ticks && !world.GameEnded && world.PendingScene is null && stop?.Invoke() != true; i++) world.Step();
                world.SetMovementKey(key, false);
            }
            bool Visible(EngineRuntimeService world, int index) => world.CaptureSnapshot().Single(e => e.Id == crystals[index].Id).Visible;
            void CheckCount(EngineRuntimeService world, ForgeSceneManifest scene, int expected)
            {
                var binding = SceneHud.Read(scene).Texts.Single(t => t.Binding?.SessionKey == count).Binding!;
                if (world.SessionState.Read(count) != expected || world.ReadHudValue(binding) != expected || world.InspectLogic()?.Error is not null)
                    throw new Exception("Adventure campaign count / HUD / logic fault");
                CheckGoal(world, scene, expected);
            }

            // Current instruction is scene-local presentation computed from durable session state, not the last status message.
            string[] labGoals = ["Цель: соберите 2 кристалла. Синий портал справа.",
                "Остался 1 кристалл. Флаг — сохранение, портал — справа.",
                "Оба кристалла у вас! Доставьте их к флагу справа."];
            string[] warehouseGoals = ["Цель: соберите 2 кристалла. Затем идите к маяку справа.",
                "Остался 1 кристалл. Соберите его, затем идите к маяку.",
                "Оба кристалла! Маяк справа или доставка в лабораторию."];
            string Goal(EngineRuntimeService world, ForgeSceneManifest level)
            {
                Guid id = SceneHud.Read(level).Texts.Single(t => t.Binding is null && t.Text.StartsWith("Цель:", StringComparison.Ordinal)).Id;
                return world.Hud.Texts.Single(t => t.Id == id).Text;
            }
            string Expected(ForgeSceneManifest level, int value) => (level.SceneId == lab.SceneId ? labGoals : warehouseGoals)[value];
            void CheckGoal(EngineRuntimeService world, ForgeSceneManifest level, int value)
            {
                if (Goal(world, level) != Expected(level, value))
                    throw new Exception($"Adventure objective stale after state {value} in {level.Name}: {Goal(world, level)}");
            }
            async Task CheckVisual(EngineRuntimeService world, ForgeSceneManifest level, string objective, string name)
            {
                var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Read(level));
                preview.Show();
                try
                {
                    await CheckAdventureHudViewportAsync(preview, SceneHud.Read(level), objective, name, standalone: false,
                        () => preview.Render(world.CaptureSnapshot()));
                }
                finally
                {
                    preview.Close();
                    world.SetPreviewFocus(true);
                }
            }

            // Enter the second scene normally, via its real world transition. A fresh quest starts empty.
            GraphSessionState carried;
            using (var first = Start(lab))
            {
                CheckCount(first, lab, 0);
                await CheckVisual(first, lab, labGoals[0], "adventure-objective-lab");
                Move(first, 3, 240);
                if (first.PendingScene != warehouse.SceneId) throw new Exception("Adventure campaign lab portal");
                carried = first.SessionState;
            }
            using (var room = Start(warehouse, carried))
            {
                CheckCount(room, warehouse, 0);
                if (!Visible(room, 0) || !Visible(room, 1)) throw new Exception("Fresh campaign crystal visibility");
                // Bypass both crystals via the upper aisle, then test the locked destination.
                Move(room, 3, 25); Move(room, 0, 30); Move(room, 3, 140); Move(room, 2, 30);
                CheckCount(room, warehouse, 0);
                if (room.GameEnded || room.LogicStatus != "Маяк закрыт: нужны оба кристалла.")
                    throw new Exception("Adventure campaign early beacon unlocked");
                Move(room, 1, 100, () => room.SessionState.Read(count) == 1);
                CheckCount(room, warehouse, 1);
                await CheckVisual(room, warehouse, warehouseGoals[1], "adventure-objective-one");
                if (!Visible(room, 0) || Visible(room, 1) || room.SessionState.Read(crystal1) != 0 || room.SessionState.Read(crystal2) != 1)
                    throw new Exception("Adventure campaign reverse-order crystal collection");
                // The second sample can be taken first, but still cannot open the beacon.
                Move(room, 3, 100);
                if (room.GameEnded || room.LogicStatus != "Маяк закрыт: нужны оба кристалла.")
                    throw new Exception("Adventure campaign one sample unlocked beacon");
                CheckGoal(room, warehouse, 1);
                Move(room, 0, 30); Move(room, 1, 240);
                if (room.PendingScene != lab.SceneId) throw new Exception("Adventure campaign return portal");
            }
            PreviewCheckpoint saved;
            string saveRoot = Path.Combine(root.FullName, "CampaignCheckpoint-" + Guid.NewGuid().ToString("N"));
            var store = new ProjectForge.Gameplay.CheckpointSaveStore(saveRoot, manifest.ProjectId);
            using (var returnLab = Start(lab, carried))
            {
                CheckCount(returnLab, lab, 1);
                if (returnLab.LogicStatus?.Contains("Один образец", StringComparison.Ordinal) != true)
                    throw new Exception("Adventure campaign contextual objective");
                Move(returnLab, 3, 120, () => returnLab.HasCheckpoint);
                CheckGoal(returnLab, lab, 1);
                saved = returnLab.CaptureCheckpoint() ?? throw new Exception("Adventure campaign checkpoint missing");
                if (saved.SharedState?.Read(count) != 1 || saved.SharedState.Read(crystal2) != 1)
                    throw new Exception("Adventure campaign checkpoint omitted collected flags");
                store.Save(GameCheckpointPersistence.Capture(manifest.ProjectId, lab.SceneId, saved));
                Move(returnLab, 3, 240);
                if (returnLab.PendingScene != warehouse.SceneId) throw new Exception("Adventure campaign re-entry portal");
            }

            GraphSessionState delivery;
            using (var reentered = Start(warehouse, carried))
            {
                CheckCount(reentered, warehouse, 1);
                if (!Visible(reentered, 0) || Visible(reentered, 1))
                    throw new Exception("Adventure campaign restored visibility");
                Move(reentered, 3, 155);
                CheckCount(reentered, warehouse, 2);
                await CheckVisual(reentered, warehouse, warehouseGoals[2], "adventure-objective-two");
                if (Visible(reentered, 0) || Visible(reentered, 1) || reentered.SessionState.Read(crystal1) != 1 ||
                    reentered.SessionState.Read(crystal2) != 1 || reentered.GameEnded)
                    throw new Exception("Adventure campaign duplicated or lost saved crystal");
                // Trigger the old sample repeatedly; the authored passive collider still reports entries but the quest is idempotent.
                Move(reentered, 1, 50); Move(reentered, 3, 50);
                CheckCount(reentered, warehouse, 2);
                delivery = reentered.SessionState.Clone();
                Move(reentered, 3, 120);
                if (!reentered.GameWon || reentered.GameLost || reentered.LogicStatus != "Маяк достигнут.")
                    throw new Exception("Adventure campaign graph beacon ending");
                if (Goal(reentered, warehouse) != "Победа! Оба кристалла доставлены к маяку.")
                    throw new Exception("Adventure beacon victory objective");
            }
            using (var returnWithSamples = Start(warehouse, delivery))
            {
                CheckCount(returnWithSamples, warehouse, 2);
                if (Visible(returnWithSamples, 0) || Visible(returnWithSamples, 1))
                    throw new Exception("Adventure campaign both collected visuals restored");
                Move(returnWithSamples, 0, 40);
                if (returnWithSamples.PendingScene != lab.SceneId) throw new Exception("Adventure campaign sample delivery portal");
            }
            using (var final = Start(lab, delivery))
            {
                CheckCount(final, lab, 2);
                Move(final, 3, 100);
                if (!final.GameWon || final.GameLost || final.SessionState.Read("Экспедиция.Этап") != 4 ||
                    final.LogicStatus != "Экспедиция завершена: оба образца доставлены в лабораторию!")
                    throw new Exception("Adventure campaign delivery ending");
                if (Goal(final, lab) != "Победа! Образцы доставлены в лабораторию.")
                    throw new Exception("Adventure delivery victory objective");
            }

            // Restoring the previous checkpoint restores both quantity and individual item flags, not later world state.
            var restored = GameCheckpointPersistence.Restore(manifest.ProjectId, levels, store.Load());
            GraphSessionState resumedState;
            using (var resumed = Start(restored.Scene, checkpoint: restored.Checkpoint))
            {
                CheckCount(resumed, lab, 1);
                if (resumed.SessionState.Read(crystal1) != 0 || resumed.SessionState.Read(crystal2) != 1 || resumed.GameEnded)
                    throw new Exception("Adventure campaign checkpoint rollback");
                Move(resumed, 3, 240);
                if (resumed.PendingScene != warehouse.SceneId) throw new Exception("Adventure campaign resumed portal");
                resumedState = resumed.SessionState;
            }
            // Native engine permits exactly one live world; transfer the session after disposing the previous one.
            using (var restoredRoom = Start(warehouse, resumedState))
            {
                CheckCount(restoredRoom, warehouse, 1);
                if (!Visible(restoredRoom, 0) || Visible(restoredRoom, 1))
                    throw new Exception("Adventure campaign restored individual sample state");
            }
            using (var fresh = Start(warehouse))
            {
                CheckCount(fresh, warehouse, 0);
                if (!Visible(fresh, 0) || !Visible(fresh, 1)) throw new Exception("Adventure campaign leaked across sessions");
            }
            // Optional health/inventory loop: no part of the crystal mission requires this route.
            const string medkits = "Экспедиция.Аптечки";
            var cache = lab.Entities.Single(e => e.Name == "Запас аптечек");
            void CheckMedkits(EngineRuntimeService world, ForgeSceneManifest level, int expected)
            {
                var binding = SceneHud.Read(level).Texts.Single(t => t.Binding?.SessionKey == medkits).Binding!;
                if (world.SessionState.Read(medkits) != expected || world.ReadHudValue(binding) != expected || world.InspectLogic()?.Error is not null)
                    throw new Exception("Adventure optional medkit inventory / HUD");
            }
            bool CacheVisible(EngineRuntimeService world) => world.CaptureSnapshot().Single(e => e.Id == cache.Id).Visible;
            void HealKey(EngineRuntimeService world)
            {
                if (!world.SetGraphKey("H", true)) throw new Exception("Adventure medkit hotkey");
                world.Step(); world.SetGraphKey("H", false); world.Step();
            }
            void HealButton(EngineRuntimeService world, ForgeSceneManifest level)
            {
                var button = SceneHud.Read(level).Buttons.Single(b => b.Text == "Лечиться [H]");
                if (!world.QueueHudClick(button.Id)) throw new Exception("Adventure medkit HUD click");
                world.Step();
            }
            GraphSessionState medkitState;
            PreviewCheckpoint stockedCheckpoint;
            using (var optionalLab = Start(lab))
            {
                CheckMedkits(optionalLab, lab, 0);
                if (!CacheVisible(optionalLab)) throw new Exception("Fresh Adventure medkit cache missing");
                Move(optionalLab, 0, 30);
                CheckMedkits(optionalLab, lab, 2);
                if (CacheVisible(optionalLab)) throw new Exception("Adventure medkit cache did not hide");
                HealKey(optionalLab); // Full health cannot consume a stored item.
                CheckMedkits(optionalLab, lab, 2);
                Move(optionalLab, 2, 30); Move(optionalLab, 0, 30); Move(optionalLab, 2, 30);
                CheckMedkits(optionalLab, lab, 2);
                Move(optionalLab, 3, 80, () => optionalLab.PlayerHealth == 60);
                if (optionalLab.PlayerHealth != 60) throw new Exception("Adventure original damage zone inaccessible");
                stockedCheckpoint = optionalLab.CaptureCheckpoint() ?? throw new Exception("Adventure stocked checkpoint missing");
                if (stockedCheckpoint.SharedState?.Read(medkits) != 2) throw new Exception("Adventure checkpoint omitted medkits");
                HealKey(optionalLab);
                if (optionalLab.PlayerHealth != 85) throw new Exception("Adventure hotkey did not heal");
                CheckMedkits(optionalLab, lab, 1);
                CheckGoal(optionalLab, lab, 0); // Health popups did not replace the mission instruction.
                Move(optionalLab, 3, 240);
                if (optionalLab.PendingScene != warehouse.SceneId) throw new Exception("Adventure optional stock blocked original portal");
                medkitState = optionalLab.SessionState;
            }
            using (var optionalWarehouse = Start(warehouse, medkitState))
            {
                CheckMedkits(optionalWarehouse, warehouse, 1);
                HealButton(optionalWarehouse, warehouse); // Shared stock, but new scene has full health.
                CheckMedkits(optionalWarehouse, warehouse, 1);
                CheckCount(optionalWarehouse, warehouse, 0);
                Move(optionalWarehouse, 0, 40);
                if (optionalWarehouse.PendingScene != lab.SceneId) throw new Exception("Adventure optional stock blocked return portal");
            }
            using (var optionalReturn = Start(lab, medkitState))
            {
                CheckMedkits(optionalReturn, lab, 1);
                if (CacheVisible(optionalReturn)) throw new Exception("Adventure stock reappeared on reentry");
                Move(optionalReturn, 3, 80, () => optionalReturn.PlayerHealth == 60);
                if (optionalReturn.PlayerHealth != 60) throw new Exception("Adventure reentry damage zone inaccessible");
                HealButton(optionalReturn, lab);
                if (optionalReturn.PlayerHealth != 85) throw new Exception("Adventure HUD medkit did not heal");
                CheckMedkits(optionalReturn, lab, 0);
                HealButton(optionalReturn, lab);
                if (optionalReturn.PlayerHealth != 85) throw new Exception("Adventure empty medkit inventory healed");
                CheckMedkits(optionalReturn, lab, 0);
                CheckGoal(optionalReturn, lab, 0);
            }
            using (var restoredStock = Start(lab, checkpoint: stockedCheckpoint))
            {
                CheckMedkits(restoredStock, lab, 2);
                if (CacheVisible(restoredStock) || restoredStock.PlayerHealth != 100)
                    throw new Exception("Adventure medkit checkpoint did not restore original stock / visibility / health");
            }
        }
        await RunCampaign(project);
        // Verify the exact same authored two-scene mission after normal export; no editor-only code is involved in gameplay.
        string runtime = Path.Combine(root.FullName, "CampaignRuntimeFixture");
        Directory.CreateDirectory(Path.Combine(runtime, "Engine"));
        Directory.CreateDirectory(Path.Combine(runtime, "Editor"));
        File.WriteAllText(Path.Combine(runtime, "Project Forge.exe"), "fixture");
        File.WriteAllText(Path.Combine(runtime, "Engine/forge_abi.dll"), "fixture");
        File.WriteAllText(Path.Combine(runtime, "Engine/runtime-files.txt"), "");
        var firstScene = await _projectService.LoadMainSceneAsync(project);
        string parent = Path.Combine(root.FullName, "CampaignExport");
        Directory.CreateDirectory(parent);
        string executable = await ProjectService.ExportGameAsync(runtime, parent, project, firstScene);
        string exportedPath = Path.Combine(Path.GetDirectoryName(executable)!, "Data", "Project.forgeproj");
        var exported = await _projectService.OpenAsync(exportedPath);
        await RunCampaign(exported);
        // Actual standalone game layout, not merely the renderer-neutral geometry or preview canvas.
        var exportedLab = await _projectService.LoadMainSceneAsync(exported);
        var game = RuntimePreviewWindow.OpenGame(exportedPath, Path.Combine(root.FullName, "AdventureHudStandaloneSaves"));
        try
        {
            game.Show();
            await CheckAdventureHudViewportAsync(game, SceneHud.Read(exportedLab),
                "Цель: соберите 2 кристалла. Синий портал справа.", "adventure-objective-game", standalone: true);
        }
        finally { game.Close(); }
        if (originals.Any(pair => !pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Adventure campaign modified bundled template");
    }
}
