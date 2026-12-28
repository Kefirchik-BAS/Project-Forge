namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Creates a separate editable project from a bundled example, without changing the source project.</summary>
    internal async Task<ForgeProjectManifest> CreateFromTemplateAsync(string parentDirectory, string projectName, string templateRoot, bool cameraExample = false, bool decorExample = false, bool contactExample = false, bool rayExample = false, bool areaExample = false, bool jointExample = false, bool motionExample = false, bool graphDecorExample = false, bool tileMapExample = false, bool particleExample = false, bool gardenExample = false, bool nightGardenExample = false, bool animationLab = false, bool routeLab = false, bool dialogueLab = false, DialogueLabCopy? dialogueCopy = null, bool interactionLab = false, bool sessionLab = false, bool questLab = false, bool userCSharpLab = false, bool vaultEscape = false, bool recoveryStation = false, bool timedRelay = false, bool expeditionPass = false, bool branchExpedition = false)
    {
        if (dialogueCopy is not null && (!dialogueLab || !dialogueCopy.IsValid))
            throw new ArgumentException(EditorLocalization.Get("DialogueCopyInvalid"), nameof(dialogueCopy));
        if ((cameraExample ? 1 : 0) + (decorExample ? 1 : 0) + (contactExample ? 1 : 0) + (rayExample ? 1 : 0) + (areaExample ? 1 : 0) + (jointExample ? 1 : 0) + (motionExample ? 1 : 0) + (graphDecorExample ? 1 : 0) + (tileMapExample ? 1 : 0) + (particleExample ? 1 : 0) + (gardenExample ? 1 : 0) + (nightGardenExample ? 1 : 0) + (animationLab ? 1 : 0) + (routeLab ? 1 : 0) + (dialogueLab ? 1 : 0) + (interactionLab ? 1 : 0) + (sessionLab ? 1 : 0) + (questLab ? 1 : 0) + (userCSharpLab ? 1 : 0) + (vaultEscape ? 1 : 0) + (recoveryStation ? 1 : 0) + (timedRelay ? 1 : 0) + (expeditionPass ? 1 : 0) + (branchExpedition ? 1 : 0) > 1) throw new ArgumentException("Choose only one example.");
        ValidateNewProjectName(projectName);
        var parent = Path.GetFullPath(parentDirectory);
        var root = Path.GetFullPath(templateRoot);
        if (!Directory.Exists(parent)) throw new DirectoryNotFoundException(parent);
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Template directory must not be a symbolic link.");
        var manifestPath = Path.Combine(root, "Project.forgeproj");
        if ((File.GetAttributes(manifestPath) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Template manifest must not be a symbolic link.");
        var source = await OpenAsync(manifestPath);
        var scenes = await LoadSceneCatalogAsync(source);
        ValidateSceneTransitions(scenes);
        var graphs = await LoadSceneGraphsAsync(source, scenes);
        var destination = Path.Combine(parent, projectName);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        // Never create a copy inside the installed example or overwrite it.
        if (destination.Equals(root, comparison) || destination.StartsWith(root + Path.DirectorySeparatorChar, comparison))
            throw new IOException("Choose a location outside the template.");
        if (File.Exists(destination) || Directory.Exists(destination))
            throw new IOException("The destination project already exists.");
        var stage = Path.Combine(parent, $".{projectName}.forge-template-{Guid.NewGuid():N}");
        var result = source with { Name = projectName, ProjectId = Guid.NewGuid(), ProjectFilePath = Path.Combine(destination, "Project.forgeproj") };
        try
        {
            foreach (var directory in new[] { "Assets", "Assets/Sprites", "Scenes", "Prefabs", "Scripts", "Settings" })
                Directory.CreateDirectory(Path.Combine(stage, directory));
            // Template copies carry a fresh project identity. Scene and entity identities stay stable
            // inside that new project, including all inter-scene references.
            foreach (var scene in scenes)
                await WriteJsonAtomicallyAsync(Path.Combine(stage, "Scenes", Path.GetFileName(scene.SceneFilePath)), scene);
            var sprites = Path.Combine(root, "Assets", "Sprites");
            if ((File.GetAttributes(Path.Combine(root, "Assets")) & FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(sprites) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Template asset folders must not be redirected.");
            long bytes = 0;
            int count = 0;
            foreach (var file in Directory.EnumerateFiles(sprites))
            {
                if (Path.GetExtension(file).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg")) continue;
                var info = new FileInfo(file);
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || ++count > 4096 ||
                    (bytes += info.Length) > 256L * 1024 * 1024)
                    throw new InvalidDataException("Template assets exceed allowed limits or are redirected.");
                File.Copy(file, Path.Combine(stage, "Assets", "Sprites", info.Name));
            }
            ProjectAudioAssets.CopyTemplate(root, stage);
            // Preserve only referenced local meshes, including disabled instances.
            ProjectMeshAssets.ValidateCatalog(root, scenes);
            foreach (string asset in scenes.SelectMany(ScenePrimitives3D.Read).Select(p => p.AssetPath)
                         .OfType<string>().Distinct(StringComparer.Ordinal))
            {
                var copy = ProjectMeshAssets.Import(stage, Path.Combine(root, asset));
                if (copy.Path != asset) throw new InvalidDataException("Template mesh name changed during copy.");
            }
            var prefabEntities = new List<ForgeSceneEntity>();
            foreach (var file in ListPrefabFiles(source))
            {
                var path = Path.Combine(root, "Prefabs", file);
                if (++count > 4096 || (bytes += new FileInfo(path).Length) > 256L * 1024 * 1024)
                    throw new InvalidDataException("Template resources exceed allowed limits.");
                prefabEntities.AddRange(await ReadPrefabEntitiesAsync(source, file)); // Validate before copying.
                File.Copy(path, Path.Combine(stage, "Prefabs", file));
            }
            foreach (var (sceneId, graph) in graphs)
            {
                string graphPath = Path.Combine(stage, SceneGraphRelative(sceneId));
                Directory.CreateDirectory(Path.GetDirectoryName(graphPath)!);
                await File.WriteAllBytesAsync(graphPath, graph.Bytes);
            }
            var readme = new FileInfo(Path.Combine(root, "README.md"));
            if (!cameraExample && !decorExample && !contactExample && !rayExample && !areaExample && !jointExample && !motionExample && !graphDecorExample && !tileMapExample && !particleExample && !gardenExample && !nightGardenExample && !animationLab && !dialogueLab && !interactionLab && !sessionLab && !questLab && !userCSharpLab && !vaultEscape && !recoveryStation && !timedRelay && !expeditionPass && !branchExpedition && readme.Exists && (readme.Attributes & FileAttributes.ReparsePoint) == 0 && readme.Length <= 1024 * 1024)
                File.Copy(readme.FullName, Path.Combine(stage, "README.md"));
            await WriteJsonAtomicallyAsync(Path.Combine(stage, "Project.forgeproj"), result);
            // Validate that all project-relative sprite references resolve in the copied tree.
            var copied = result with { ProjectFilePath = Path.Combine(stage, "Project.forgeproj") };
            if (cameraExample) await BuildCameraExampleAsync(copied);
            if (decorExample) await BuildDecorExampleAsync(copied);
            if (contactExample) await BuildContactExampleAsync(copied);
            if (rayExample) await BuildRayExampleAsync(copied);
            if (areaExample) await BuildAreaExampleAsync(copied);
            if (jointExample) await BuildJointExampleAsync(copied);
            if (motionExample) await BuildMotionExampleAsync(copied);
            if (graphDecorExample) await BuildGraphDecorExampleAsync(copied);
            if (tileMapExample || routeLab) await BuildTileMapExampleAsync(copied,routeLab);
            if (particleExample) await BuildParticleExampleAsync(copied);
            if (gardenExample) await BuildGardenExampleAsync(copied);
            if (nightGardenExample) await BuildNightGardenExampleAsync(copied);
            if (animationLab) await BuildAnimationLabAsync(copied);
            if (dialogueLab) await BuildDialogueLabAsync(copied, dialogueCopy);
            if (interactionLab) await BuildInteractionLabAsync(copied);
            if (sessionLab) await BuildSessionLabAsync(copied);
            if (questLab) await BuildQuestLabAsync(copied);
            if (userCSharpLab) await BuildUserCSharpLabAsync(copied);
            if (vaultEscape) await BuildVaultEscapeAsync(copied);
            if (recoveryStation) await BuildRecoveryStationAsync(copied);
            if (timedRelay) await BuildTimedRelayAsync(copied);
            if (expeditionPass) await BuildExpeditionPassAsync(copied);
            if (branchExpedition) await BuildBranchExpeditionAsync(copied);
            var copiedScenes = await LoadSceneCatalogAsync(copied);
            ValidateSceneTransitions(copiedScenes);
            ProjectMeshAssets.ValidateCatalog(stage, copiedScenes);
            _ = await LoadSceneGraphsAsync(copied, copiedScenes);
            foreach (var entity in copiedScenes.SelectMany(scene => scene.Entities).Concat(prefabEntities))
            {
                var references = SceneAnimationLibrary.AllFrames(entity).Append(ForgeSceneSprite2D.ReadAssetPath(entity));
                foreach (var asset in references.Where(path => path is not null))
                    if (ProjectSpritePath.Resolve(stage, asset!) is null) throw new InvalidDataException("A template sprite is missing.");
            }
            string revision = await ReadFileRevisionAsync(stage, Path.Combine(stage, "Project.forgeproj"));
            Directory.Move(stage, destination);
            return result with { SourceRevision = revision };
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
        }
    }
}
