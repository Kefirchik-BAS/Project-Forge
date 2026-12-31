namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Save the displayed name and exact startup scene in one revision-checked manifest update; never rename folders or save a scene.</summary>
    internal async Task<ForgeProjectManifest> UpdateGeneralSettingsAsync(ForgeProjectManifest original,string name,string sceneFile,Guid sceneId,ForgeGameWindowSettings? gameWindow)
    {
        gameWindow?.Validate();
        if(name!=original.Name)name=name.Trim();
        if(name!=original.Name)
        {
            try { ValidateNewProjectName(name); }
            catch(ArgumentException) { throw new ArgumentException(EditorLocalization.Get("StudioSettingsInvalidName")); }
        }
        if(sceneId==Guid.Empty)throw new InvalidDataException("Invalid startup scene.");
        await VerifyProjectRevisionAsync(original).ConfigureAwait(false);
        if(sceneId!=original.DefaultScene)
        {
            var selected=await LoadSceneAsync(original,sceneFile).ConfigureAwait(false);
            if(selected.SceneId!=sceneId)throw new ForgeWriteConflictException("SaveConflictScene");
            var catalog=await LoadSceneCatalogAsync(original).ConfigureAwait(false);
            if(!catalog.Any(scene=>scene.SceneId==sceneId&&Path.GetFileName(scene.SceneFilePath)==sceneFile))
                throw new ForgeWriteConflictException("SaveConflictScene");
        }
        if(name==original.Name&&sceneId==original.DefaultScene&&gameWindow==original.GameWindow)return original;
        return await SaveProjectRevisionAsync(original,original with {Name=name,DefaultScene=sceneId,GameWindow=gameWindow}).ConfigureAwait(false);
    }
}
