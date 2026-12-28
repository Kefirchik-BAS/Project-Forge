using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
namespace ProjectForge.Editor;
/// <summary>Represents one recently opened project shortcut.</summary>
internal sealed record RecentProjectEntry(string Name, string ProjectFilePath, DateTime LastOpenedUtc, Guid? ProjectId = null)
{
    /// <summary>Returns the project name and its parent folder.</summary>
    public override string ToString() => $"{Name} — {Path.GetDirectoryName(ProjectFilePath)}";
}
/// <summary>Persists a bounded list of recent projects in the user profile.</summary>
internal sealed class RecentProjectsService
{
    private const int Limit = 12;
    private readonly string _path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ProjectForge", "recent-projects.json");
    /// <summary>Loads recent entries and removes missing project files.</summary>
    public IReadOnlyList<RecentProjectEntry> Load() { try { if (!File.Exists(_path)) return Array.Empty<RecentProjectEntry>(); var all = JsonSerializer.Deserialize<List<RecentProjectEntry>>(File.ReadAllText(_path)) ?? []; var valid = all.Where(item => item is not null && File.Exists(item.ProjectFilePath)).OrderByDescending(item => item.LastOpenedUtc).Take(Limit).ToArray(); if (valid.Length != all.Count) Save(valid); return valid; } catch { return Array.Empty<RecentProjectEntry>(); } }
    /// <summary>Adds a project and moves it to the top of the list.</summary>
    public void Add(string name, string path, Guid projectId) { var full = Path.GetFullPath(path); var items = Load().Where(item => !string.Equals(item.ProjectFilePath, full, StringComparison.OrdinalIgnoreCase)).ToList(); items.Insert(0, new RecentProjectEntry(name, full, DateTime.UtcNow, projectId)); Save(items.Take(Limit)); }
    /// <summary>Removes a shortcut without deleting the actual project.</summary>
    public void Remove(string path) { var full = Path.GetFullPath(path); Save(Load().Where(item => !string.Equals(item.ProjectFilePath, full, StringComparison.OrdinalIgnoreCase))); }
    /// <summary>Writes the recent list atomically.</summary>
    private void Save(IEnumerable<RecentProjectEntry> items) { Directory.CreateDirectory(Path.GetDirectoryName(_path)!); var temporary = _path + ".tmp"; File.WriteAllText(temporary, JsonSerializer.Serialize(items)); File.Move(temporary, _path, true); }
}