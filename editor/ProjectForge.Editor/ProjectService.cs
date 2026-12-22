using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace ProjectForge.Editor;

/// <summary>
/// Creates, opens and saves the on-disk Forge project format.
/// </summary>
public sealed class ProjectService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true
    };

    /// <summary>
    /// Creates a new project directory, manifest and starter scene without overwriting existing files.
    /// </summary>
    public async Task<ForgeProjectManifest> CreateAsync(string parentDirectory, string projectName)
    {
        ValidateProjectName(projectName);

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

        Directory.CreateDirectory(projectDirectory);
        Directory.CreateDirectory(Path.Combine(projectDirectory, "Assets"));
        Directory.CreateDirectory(Path.Combine(projectDirectory, "Scenes"));
        Directory.CreateDirectory(Path.Combine(projectDirectory, "Scripts"));
        Directory.CreateDirectory(Path.Combine(projectDirectory, "Settings"));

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

        await WriteJsonAtomicallyAsync(project.ProjectFilePath, project);
        await WriteJsonAtomicallyAsync(
            Path.Combine(projectDirectory, "Scenes", "Main.forgeScene"),
            scene);

        return project;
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

        await using var stream = File.OpenRead(fullPath);
        var project = await JsonSerializer.DeserializeAsync<ForgeProjectManifest>(stream, JsonOptions);
        if (project is null)
        {
            throw new InvalidDataException("The project manifest is empty or invalid.");
        }

        ValidateManifest(project);
        return project with { ProjectFilePath = fullPath };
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
        if (project.Format != "forge-project" ||
            project.SchemaVersion != 1 ||
            project.ProjectId == Guid.Empty ||
            string.IsNullOrWhiteSpace(project.Name) ||
            string.IsNullOrWhiteSpace(project.EngineVersionRange) ||
            project.AssetRoots.Length == 0 ||
            project.Scripting.Language != "CSharp")
        {
            throw new InvalidDataException("The selected file is not a supported Forge project manifest.");
        }
    }

    /// <summary>
    /// Writes JSON to a sibling temporary file and replaces the destination only after the write succeeds.
    /// </summary>
    private static async Task WriteJsonAtomicallyAsync<T>(string destinationPath, T value)
    {
        var directory = Path.GetDirectoryName(destinationPath)
            ?? throw new InvalidOperationException("The destination path has no parent directory.");
        Directory.CreateDirectory(directory);

        var temporaryPath = destinationPath + ".tmp";
        var json = JsonSerializer.Serialize(value, JsonOptions);
        await File.WriteAllTextAsync(temporaryPath, json);
        File.Move(temporaryPath, destinationPath, true);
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
    /// <summary>Gets the absolute path of this manifest; this editor-only field is not serialized.</summary>
    [JsonIgnore]
    public string ProjectFilePath { get; init; } = "";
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
    public object Settings { get; init; } = new { };
    /// <summary>Gets the initial scene entity collection.</summary>
    public object[] Entities { get; init; } = [];
}
