using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace ProjectForge.Editor;

/// <summary>
/// Creates, opens and saves the on-disk Forge project and starter scene formats.
/// </summary>
public sealed partial class ProjectService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true
    };

    /// <summary>
    /// Creates a new project in a staging directory and publishes it only after both documents are written.
    /// </summary>
    public Task<ForgeProjectManifest> CreateAsync(string parentDirectory, string projectName) =>
        CreateCoreAsync(parentDirectory, projectName, BuiltInProjectKind.Empty);

    /// <summary>Create an independent built-in 3D laboratory, with no external assets or sample installation.</summary>
    internal Task<ForgeProjectManifest> Create3DLabAsync(string parentDirectory, string projectName) =>
        CreateCoreAsync(parentDirectory, projectName, BuiltInProjectKind.Geometry3D);

    /// <summary>Stage a self-contained physics laboratory; the authored project stays editable without Jolt.</summary>
    internal Task<ForgeProjectManifest> Create3DPhysicsLabAsync(string parentDirectory,string projectName) =>
        CreateCoreAsync(parentDirectory,projectName,BuiltInProjectKind.Physics3D);

    /// <summary>Create an independent 3D segment graph demonstration, editable without Jolt.</summary>
    internal Task<ForgeProjectManifest> Create3DRayLabAsync(string parentDirectory,string projectName) =>
        CreateCoreAsync(parentDirectory,projectName,BuiltInProjectKind.Ray3D);

    /// <summary>Stage a self-contained sphere overlap demonstration with editable graphs.</summary>
    internal Task<ForgeProjectManifest> Create3DSphereLabAsync(string parentDirectory,string projectName)=>
        CreateCoreAsync(parentDirectory,projectName,BuiltInProjectKind.Sphere3D);

    /// <summary>Stage a self-contained last-solver-step contact demonstration.</summary>
    internal Task<ForgeProjectManifest> Create3DContactLabAsync(string parentDirectory,string projectName)=>
        CreateCoreAsync(parentDirectory,projectName,BuiltInProjectKind.Contact3D);

    /// <summary>Stage a local laboratory comparing raw and persistent Jolt contacts and transition counts.</summary>
    internal Task<ForgeProjectManifest> Create3DPersistentContactLabAsync(string parentDirectory,string projectName)=>
        CreateCoreAsync(parentDirectory,projectName,BuiltInProjectKind.PersistentContact3D);

    /// <summary>Create an independent physical character course with no external assets.</summary>
    internal Task<ForgeProjectManifest> Create3DCharacterLabAsync(string parentDirectory,string projectName)=>
        CreateCoreAsync(parentDirectory,projectName,BuiltInProjectKind.Character3D);

    /// <summary>Create an independent no-physics 3D visual graph decoration template.</summary>
    internal Task<ForgeProjectManifest> Create3DGraphDecorAsync(string parentDirectory,string projectName)=>
        CreateCoreAsync(parentDirectory,projectName,BuiltInProjectKind.GraphDecor3D);

    /// <summary>Create an independent demonstration of mutual physical collision categories.</summary>
    internal Task<ForgeProjectManifest> Create3DCollisionFilterLabAsync(string parentDirectory,string projectName)=>
        CreateCoreAsync(parentDirectory,projectName,BuiltInProjectKind.CollisionFilter3D);

    /// <summary>Create an independent non-solid 3D trigger laboratory with native events and HUD.</summary>
    internal Task<ForgeProjectManifest> Create3DSensorLabAsync(string parentDirectory,string projectName)=>
        CreateCoreAsync(parentDirectory,projectName,BuiltInProjectKind.Sensor3D);

    private enum BuiltInProjectKind { Empty, Geometry3D, Physics3D, Ray3D, Sphere3D, Contact3D, Character3D, GraphDecor3D, PersistentContact3D, CollisionFilter3D, Sensor3D }

    /// <summary>Stage an independent built-in project before publishing its directory.</summary>
    private async Task<ForgeProjectManifest> CreateCoreAsync(string parentDirectory, string projectName, BuiltInProjectKind kind)
    {
        ValidateNewProjectName(projectName);

        var parent = Path.GetFullPath(parentDirectory);
        if (!Directory.Exists(parent))
        {
            throw new DirectoryNotFoundException($"The selected parent folder does not exist: {parent}");
        }

        var projectDirectory = Path.Combine(parent, projectName);
        if (Directory.Exists(projectDirectory) && Directory.EnumerateFileSystemEntries(projectDirectory).Any())
        {
            throw new IOException($"The project folder is not empty: {projectDirectory}");
        }

        var stagingDirectory = Path.Combine(parent, $".{projectName}.forge-create-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stagingDirectory);

        try
        {
            Directory.CreateDirectory(Path.Combine(stagingDirectory, "Assets"));
            Directory.CreateDirectory(Path.Combine(stagingDirectory, "Assets", "Sprites"));
            Directory.CreateDirectory(Path.Combine(stagingDirectory, "Assets", "Meshes"));
            Directory.CreateDirectory(Path.Combine(stagingDirectory, "Scenes"));
            Directory.CreateDirectory(Path.Combine(stagingDirectory, "Prefabs"));
            Directory.CreateDirectory(Path.Combine(stagingDirectory, "Scripts"));
            Directory.CreateDirectory(Path.Combine(stagingDirectory, "Settings"));

            var sceneId = Guid.NewGuid();
            var project = new ForgeProjectManifest
            {
                ProjectId = Guid.NewGuid(),
                Name = projectName,
                DefaultScene = sceneId,
                ProjectFilePath = Path.Combine(projectDirectory, "Project.forgeproj")
            };

            var scene = new ForgeSceneManifest
            {
                SceneId = sceneId,
                Name = "Main"
            };

            scene = kind switch
            {
                BuiltInProjectKind.Geometry3D => await Build3DLabAsync(stagingDirectory,scene),
                BuiltInProjectKind.Physics3D => await Build3DPhysicsLabAsync(stagingDirectory,project,scene),
                BuiltInProjectKind.Ray3D => await Build3DRayLabAsync(stagingDirectory,project,scene),
                BuiltInProjectKind.Sphere3D => await Build3DSphereLabAsync(stagingDirectory,project,scene),
                BuiltInProjectKind.Contact3D => await Build3DContactLabAsync(stagingDirectory,project,scene),
                BuiltInProjectKind.PersistentContact3D => await Build3DPersistentContactLabAsync(stagingDirectory,project,scene),
                BuiltInProjectKind.CollisionFilter3D => await Build3DCollisionFilterLabAsync(stagingDirectory,project,scene),
                BuiltInProjectKind.Sensor3D => await Build3DSensorLabAsync(stagingDirectory,project,scene),
                BuiltInProjectKind.Character3D => await Build3DCharacterLabAsync(stagingDirectory,project,scene),
                BuiltInProjectKind.GraphDecor3D => await Build3DGraphDecorAsync(stagingDirectory,project,scene),
                _ => scene
            };
            string manifestPath = Path.Combine(stagingDirectory, "Project.forgeproj");
            await WriteJsonAtomicallyAsync(manifestPath, project);
            string revision = await ReadFileRevisionAsync(stagingDirectory, manifestPath);
            await WriteJsonAtomicallyAsync(
                Path.Combine(stagingDirectory, "Scenes", "Main.forgeScene"),
                scene);

            if (Directory.Exists(projectDirectory))
            {
                Directory.Delete(projectDirectory);
            }

            Directory.Move(stagingDirectory, projectDirectory);
            return project with { SourceRevision = revision };
        }
        catch
        {
            if (Directory.Exists(stagingDirectory))
            {
                Directory.Delete(stagingDirectory, true);
            }

            throw;
        }
    }

    /// <summary>
    /// Loads and validates a project manifest from an existing .forgeproj file.
    /// </summary>
    public async Task<ForgeProjectManifest> OpenAsync(string projectFilePath)
    {
        var fullPath = Path.GetFullPath(projectFilePath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("The selected Forge project file does not exist.", fullPath);
        }

        var (project, revision) = await ReadJsonRevisionAsync<ForgeProjectManifest>(Path.GetDirectoryName(fullPath)!, fullPath);
        if (project is null)
        {
            throw new InvalidDataException("The project manifest is empty or invalid.");
        }

        var projectWithPath = project with { ProjectFilePath = fullPath, SourceRevision = revision };
        ValidateManifest(projectWithPath);
        return projectWithPath;
    }

    /// <summary>Loads the manifest's startup UUID without making the editor depend on the names of secondary scene files.</summary>
    public Task<ForgeSceneManifest> LoadMainSceneAsync(ForgeProjectManifest project)=>LoadMainSceneAsync(project,null);

    /// <summary>Optionally remember metadata from other strictly loaded scenes during a non-Main startup search.</summary>
    internal async Task<ForgeSceneManifest> LoadMainSceneAsync(ForgeProjectManifest project,StartupSceneCatalogReads? startupReads)
    {
        if (project.DefaultScene is not Guid entry || entry == Guid.Empty)
            throw new InvalidDataException("The project startup scene is missing.");
        var files = ListSceneFiles(project);
        if (files.Length is < 1 or > 256 || !files.Any(IsMain) ||
            files.Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Length)
            throw new InvalidDataException("A scene catalog requires Main and at most 256 uniquely named scenes.");
        // A legacy/default Main project opens as quickly as before. Full catalog validation
        // still checks duplicate IDs and all references before runtime, export, or editing the startup setting.
        var mainFile = files.First(IsMain);
        try
        {
            var main = await LoadSceneAsync(project, mainFile);
            if (main.SceneId == entry) return main;
            startupReads?.Remember(project,main);
        }
        catch (Exception error) when (IsInspectionInputError(error)) { }
        ForgeSceneManifest? result = null;
        foreach (var file in files.Where(file => !IsMain(file)))
        {
            ForgeSceneManifest scene;
            try { scene = await LoadSceneAsync(project, file); }
            // An unrelated damaged scene must not prevent opening a healthy startup scene for inspection.
            catch (Exception error) when (IsInspectionInputError(error)) { continue; }
            if (scene.SceneId != entry){startupReads?.Remember(project,scene);continue;}
            if (result is not null) throw new InvalidDataException("Duplicate startup scene identity.");
            result = scene;
        }
        return result ?? throw new InvalidDataException("The project startup scene is missing or invalid.");
    }

    /// <summary>
    /// Saves the current project manifest using a temporary file and atomic replacement.
    /// </summary>
    public Task SaveAsync(ForgeProjectManifest project)
    {
        ValidateManifest(project);
        if (string.IsNullOrWhiteSpace(project.ProjectFilePath))
        {
            throw new InvalidOperationException("The project has no file path and cannot be saved.");
        }

        return WriteJsonAtomicallyAsync(project.ProjectFilePath, project);
    }

    /// <summary>Saves the startup scene to its validated original file, rejecting any other scene identity or path.</summary>
    public async Task SaveMainSceneAsync(ForgeProjectManifest project, ForgeSceneManifest scene)
    {
        if (scene.SceneId != project.DefaultScene)
            throw new InvalidDataException("The scene is not the project's default scene.");
        var existing = await LoadMainSceneAsync(project);
        await SaveSceneAsync(project, string.IsNullOrEmpty(scene.SceneFilePath)
            ? scene with { SceneFilePath = existing.SceneFilePath } : scene);
    }

    /// <summary>Require one portable new project directory name for both empty and template creation.
    /// Existing project manifests can still be opened; scene and prefab validation remain independent.</summary>
    internal static void ValidateNewProjectName(string projectName)
    {
        ValidateProjectName(projectName);
        // Windows also treats a reserved device stem followed by an extension as a device.
        // Trim spaces before the extension and reject the documented superscript digit aliases.
        string device = projectName.Split('.')[0].TrimEnd().ToUpperInvariant();
        bool superscriptDevice = device.Length == 4 && (device.StartsWith("COM", StringComparison.Ordinal) ||
            device.StartsWith("LPT", StringComparison.Ordinal)) && device[3] is '¹' or '²' or '³';
        if (projectName != projectName.Trim() || projectName.EndsWith(".", StringComparison.Ordinal) ||
            projectName.Any(char.IsControl) || IsReservedWindowsName(device) ||
            device is "CONIN$" or "CONOUT$" || superscriptDevice)
            throw new ArgumentException("Enter a portable project folder name (1–80 characters), not a reserved Windows device name.", nameof(projectName));
    }

    /// <summary>
    /// Rejects names that cannot safely be used as a single directory name on supported desktop platforms.
    /// </summary>
    private static void ValidateProjectName(string projectName)
    {
        if (string.IsNullOrWhiteSpace(projectName) ||
            projectName.Length > 80 ||
            projectName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            projectName.IndexOfAny(['<', '>', ':', '"', '/', '\\', '|', '?', '*']) >= 0 ||
            projectName is "." or "..")
        {
            throw new ArgumentException("Enter a project name that is valid as a folder name (1–80 characters).", nameof(projectName));
        }
    }

    /// <summary>
    /// Checks the required identity and format fields before a manifest is used or saved.
    /// </summary>
    private static void ValidateManifest(ForgeProjectManifest project)
    {
        SceneMaterials.Validate(project.Materials);
        project.GameWindow?.Validate();
        ForgeSessionDefaults.Validate(project.SessionDefaults);
        ProjectItems.Validate(project.Items);
        if (project.Format != "forge-project" ||
            project.SchemaVersion != 1 ||
            project.ProjectId == Guid.Empty ||
            string.IsNullOrWhiteSpace(project.Name) ||
            string.IsNullOrWhiteSpace(project.EngineVersionRange) ||
            project.AssetRoots is null ||
            project.AssetRoots.Length == 0 ||
            project.Scripting is null ||
            project.Scripting.Language != "CSharp" ||
            project.BuildProfiles is null ||
            project.BuildProfiles.Length == 0 ||
            string.IsNullOrWhiteSpace(project.ProjectFilePath))
        {
            throw new InvalidDataException("The selected file is not a supported Forge project manifest.");
        }
    }

#if FORGE_EDITOR_TEST
    internal static bool PreviousJointSceneValidationForSmoke { get; set; }
    internal static bool MeasureJointSceneValidationForSmoke { get; set; }
    internal static (long Bytes,double Milliseconds) LastJointSceneValidationForSmoke { get; private set; }
#endif

    /// <summary>
    /// Validates entity identity, names, component collections and parent references before persistence.
    /// </summary>
    private static void ValidateSceneEntities(ForgeSceneEntity[] entities)
    {
#if FORGE_EDITOR_TEST
        long validationBytes=0,validationTick=0;
        if(MeasureJointSceneValidationForSmoke)
        {
            validationBytes=GC.GetAllocatedBytesForCurrentThread();
            validationTick=System.Diagnostics.Stopwatch.GetTimestamp();
        }
#endif
        if (entities is null)
        {
            throw new InvalidDataException("The scene entity collection is missing.");
        }

        var ids = new HashSet<Guid>();
        bool projectJointFacts=entities.Length>=128;
#if FORGE_EDITOR_TEST
        projectJointFacts &= !PreviousJointSceneValidationForSmoke;
#endif
        // Store only compact facts from this exact strict validation, never decoded mask strings.
        byte[]? bodyFlags=projectJointFacts?new byte[entities.Length]:null;
        List<(int Source,SceneDistanceJoint2D Joint)>? joints=null;
        for(int entityIndex=0;entityIndex<entities.Length;entityIndex++)
        {
            var entity=entities[entityIndex];
            if (entity is null ||
                entity.Id == Guid.Empty ||
                string.IsNullOrWhiteSpace(entity.Name) ||
                entity.Components is null ||
                !ids.Add(entity.Id))
            {
                throw new InvalidDataException("The scene contains an invalid or duplicate entity.");
            }

            var componentTypes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var component in entity.Components)
            {
                if (component is null ||
                    string.IsNullOrWhiteSpace(component.TypeId) ||
                    component.SchemaVersion < 1 ||
                    component.Data is null ||
                    !componentTypes.Add(component.TypeId))
                {
                    throw new InvalidDataException($"Entity '{entity.Name}' contains an invalid or duplicate component.");
                }
            }

            PrefabInstanceRules.Validate(entity.PrefabInstance);
            var body=SceneBox2D.Read(entity);
            var joint=SceneDistanceJoint2D.Read(entity);
            if(bodyFlags is not null)
            {
                bodyFlags[entityIndex]=SceneDistanceJoint2D.ValidatedBodyFlags(body);
                if(joint is { } reviewed)(joints??=[]).Add((entityIndex,reviewed));
            }
            var spriteComponents = entity.Components
                .Where(component => component.TypeId == "forge.sprite2d")
                .ToArray();
            if (spriteComponents.Length > 1 ||
                (spriteComponents.Length == 1 &&
                 !ForgeSceneSprite2D.IsValidAssetPath(ForgeSceneSprite2D.ReadAssetPath(entity))))
            {
                throw new InvalidDataException($"Entity '{entity.Name}' contains an invalid sprite reference.");
            }

            _ = SceneSpriteAnimation.Read(entity);
            _ = SceneDecorBehaviour.Read(entity);
            _ = SceneCSharpBehaviour.Read(entity);
            _ = SceneSpritePresentation.Read(entity);
            _ = SceneMaterials.Read(entity);
            _ = SceneSpriteRegion.Read(entity);
            var transform = ForgeSceneTransform2D.Read(entity);
            if (!double.IsFinite(transform.PositionX) ||
                !double.IsFinite(transform.PositionY) ||
                Math.Abs(transform.PositionX) > 10000 ||
                Math.Abs(transform.PositionY) > 10000 ||
                !double.IsFinite(transform.RotationDegrees) ||
                !double.IsFinite(transform.ScaleX) ||
                !double.IsFinite(transform.ScaleY) ||
                transform.ScaleX <= 0 ||
                transform.ScaleY <= 0 ||
                transform.ScaleX > 10 ||
                transform.ScaleY > 10)
            {
                throw new InvalidDataException($"Entity '{entity.Name}' contains an invalid 2D transform.");
            }
        }

        if(bodyFlags is null)SceneDistanceJoint2D.ValidateScene(entities);
        else SceneDistanceJoint2D.ValidateReviewedScene(entities,bodyFlags,joints);
        SceneParticleEmitter.ValidateScene(entities);
        SceneLighting2D.Validate(entities);
        SceneShadow2D.Validate(entities);
        SceneTriggerZone2D.ValidateScene(entities);
        SceneBreakable2D.ValidateScene(entities, null);
        SceneNpcHealth2D.ValidateScene(entities,null);
        _ = SceneHierarchy2D.Validate(entities);
#if FORGE_EDITOR_TEST
        if(MeasureJointSceneValidationForSmoke)
            LastJointSceneValidationForSmoke=(GC.GetAllocatedBytesForCurrentThread()-validationBytes,
                System.Diagnostics.Stopwatch.GetElapsedTime(validationTick).TotalMilliseconds);
#endif
    }

    /// <summary>
    /// Writes JSON to a sibling temporary file and replaces the destination only after the write succeeds.
    /// </summary>
    private static async Task WriteJsonAtomicallyAsync<T>(string destinationPath, T value)
    {
        var directory = Path.GetDirectoryName(destinationPath)
            ?? throw new InvalidOperationException("The destination path has no parent directory.");
        Directory.CreateDirectory(directory);

        var temporaryPath = destinationPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await JsonSerializer.SerializeAsync(stream, value, JsonOptions);
            File.Move(temporaryPath, destinationPath, true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }
}

/// <summary>
/// Represents the versioned project manifest persisted as a .forgeproj file.
/// </summary>
public sealed record ForgeProjectManifest
{
    /// <summary>Gets the stable project format identifier.</summary>
    public string Format { get; init; } = "forge-project";
    /// <summary>Gets the project manifest schema version.</summary>
    public int SchemaVersion { get; init; } = 1;
    /// <summary>Gets the persistent project identifier.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>Gets the display name of the project.</summary>
    public string Name { get; init; } = "New Project";
    /// <summary>Gets the compatible engine version range.</summary>
    public string EngineVersionRange { get; init; } = "^0.1.0";
    /// <summary>Gets the default scene identifier.</summary>
    public Guid? DefaultScene { get; init; }
    /// <summary>Gets the project-relative asset roots.</summary>
    public string[] AssetRoots { get; init; } = ["Assets"];
    /// <summary>Gets the scripting language and SDK settings.</summary>
    public ForgeScriptingSettings Scripting { get; init; } = new();
    /// <summary>Gets the configured build profiles.</summary>
    public string[] BuildProfiles { get; init; } = ["Windows-Desktop"];
    /// <summary>Optional authored desktop window defaults; older projects retain their original format and dimensions.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ForgeGameWindowSettings? GameWindow { get; init; }
    /// <summary>Optional public shared Int32 values, initialized once for each genuinely new game.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ForgeSessionDefault[]? SessionDefaults { get; init; }
    /// <summary>Optional named reusable item definitions; old projects and their graph/save keys stay compatible.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ForgeItemDefinition[]? Items { get; init; }
    /// <summary>Shared, editable 2D appearance materials, embedded in the project manifest.</summary>
    public ForgeMaterial[] Materials { get; init; } = [];
    /// <summary>Gets the absolute path of this manifest; this editor-only field is not serialized.</summary>
    [JsonIgnore]
    public string ProjectFilePath { get; init; } = "";
    /// <summary>SHA-256 of the loaded on-disk manifest; editor-only and never written to the project.</summary>
    [JsonIgnore]
    internal string? SourceRevision { get; init; }
}

/// <summary>Initial standalone desktop client size and player-independent display default.</summary>
public sealed record ForgeGameWindowSettings
{
    public int Width { get; init; } = 960;
    public int Height { get; init; } = 640;
    public bool FullScreen { get; init; }
    internal void Validate()
    {
        if(Width is <480 or >7680||Height is <320 or >4320)
            throw new InvalidDataException(EditorLocalization.Get("StudioSettingsWindowInvalid"));
    }
}

/// <summary>
/// Describes the project's managed scripting configuration.
/// </summary>
public sealed record ForgeScriptingSettings
{
    /// <summary>Gets the scripting language identifier.</summary>
    public string Language { get; init; } = "CSharp";
    /// <summary>Gets the managed SDK version line.</summary>
    public string SdkVersion { get; init; } = "10.0";
}

/// <summary>
/// Represents the minimal scene document created with a new project.
/// </summary>
public sealed record ForgeSceneManifest
{
    /// <summary>Gets the scene format identifier.</summary>
    public string Format { get; init; } = "forge-scene";
    /// <summary>Gets the scene schema version.</summary>
    public int SchemaVersion { get; init; } = 1;
    /// <summary>Gets the stable scene identifier.</summary>
    public Guid SceneId { get; init; }
    /// <summary>Gets the scene display name.</summary>
    public string Name { get; init; } = "Main";
    /// <summary>Gets scene-level settings.</summary>
    public Dictionary<string, object?> Settings { get; init; } = new();
    /// <summary>Gets the scene entities.</summary>
    public ForgeSceneEntity[] Entities { get; init; } = [];
    /// <summary>Gets the absolute scene path; this editor-only field is not serialized.</summary>
    [JsonIgnore]
    public string SceneFilePath { get; init; } = "";
    /// <summary>SHA-256 of the loaded scene source, before material projection; not serialized.</summary>
    [JsonIgnore]
    internal string? SourceRevision { get; init; }
}

/// <summary>
/// Represents one persistent object in a scene hierarchy.
/// </summary>
public sealed record ForgeSceneEntity
{
    /// <summary>Gets the persistent entity identifier.</summary>
    public Guid Id { get; init; }
    /// <summary>Gets the object name shown in the hierarchy.</summary>
    public string Name { get; init; } = "Object";
    /// <summary>Gets the optional parent entity identifier.</summary>
    public Guid? ParentId { get; init; }
    /// <summary>Gets whether the object is enabled in the scene.</summary>
    public bool Enabled { get; init; } = true;
    /// <summary>Gets the serialized component collection.</summary>
    public ForgeSceneComponent[] Components { get; init; } = [];
    /// <summary>Optional authoring link; game data is already materialized in Components.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ForgePrefabInstance? PrefabInstance { get; init; }

    /// <summary>
    /// Returns the object name for display in the hierarchy list.
    /// </summary>
    public override string ToString()
    {
        return Enabled ? Name : $"○ {Name}";
    }
}

/// <summary>
/// Represents a versioned component payload attached to a scene entity.
/// </summary>
public sealed record ForgeSceneComponent
{
    /// <summary>Gets the stable component type identifier.</summary>
    public string TypeId { get; init; } = "";
    /// <summary>Gets the component schema version.</summary>
    public int SchemaVersion { get; init; } = 1;
    /// <summary>Gets the component's JSON data fields.</summary>
    public Dictionary<string, object?> Data { get; init; } = new();
}
