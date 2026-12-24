namespace ProjectForge.Editor;

/// <summary>Resolves existing sprite files only through non-redirected project-local path segments.</summary>
internal static class ProjectSpritePath
{
    /// <summary>Rejects unsafe path syntax, symlinks/junctions and missing files before decoding.</summary>
    internal static string? Resolve(string projectDirectory, string assetPath)
    {
        if (!ForgeSceneSprite2D.IsValidAssetPath(assetPath) || assetPath.Contains('\\') ||
            assetPath.Contains('\0')) return null;
        try
        {
            var full = Path.GetFullPath(projectDirectory);
            if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) return null;
            foreach (var segment in assetPath.Split('/'))
            {
                if (segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    segment.EndsWith(".", StringComparison.Ordinal) || segment.EndsWith(" ", StringComparison.Ordinal))
                    return null;
                full = Path.Combine(full, segment);
                if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0) return null;
            }
            return File.Exists(full) ? full : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
