using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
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
            }

            // Enter the second scene normally, via its real world transition. A fresh quest starts empty.
            GraphSessionState carried;
            using (var first = Start(lab))
            {
                CheckCount(first, lab, 0);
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
                if (!Visible(room, 0) || Visible(room, 1) || room.SessionState.Read(crystal1) != 0 || room.SessionState.Read(crystal2) != 1)
                    throw new Exception("Adventure campaign reverse-order crystal collection");
                // The second sample can be taken first, but still cannot open the beacon.
                Move(room, 3, 100);
                if (room.GameEnded || room.LogicStatus != "Маяк закрыт: нужны оба кристалла.")
                    throw new Exception("Adventure campaign one sample unlocked beacon");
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
        await RunCampaign(await _projectService.OpenAsync(Path.Combine(Path.GetDirectoryName(executable)!, "Data", "Project.forgeproj")));
        if (originals.Any(pair => !pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Adventure campaign modified bundled template");
    }
}
