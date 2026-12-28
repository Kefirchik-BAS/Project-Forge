using System.Text;

namespace ProjectForge.Editor;

/// <summary>Common manifest contract for the self-contained Windows runtime used by updates and exported games.</summary>
internal static class StandaloneRuntimeManifest
{
    internal const int MaxBytes = 2 * 1024 * 1024;
    internal const int MaxEntries = 4096;

    // Launcher.cpp starts this apphost; the editor assembly, configuration and the three .NET host
    // libraries are the same mandatory managed baseline already used by the package updater.
    internal static IReadOnlyList<string> RequiredCoreFiles { get; } = Array.AsReadOnly(new[]
    {
        "ProjectForge.Editor.exe", "ProjectForge.Editor.dll", "ProjectForge.Editor.runtimeconfig.json",
        "ProjectForge.Editor.deps.json", "coreclr.dll", "hostfxr.dll", "hostpolicy.dll"
    });

    /// <summary>Read strict UTF-8 once and reject incomplete baseline, ambiguous names and unsafe Windows-relative paths.
    /// The caller checks actual declared files; this is not a full dependency resolver or authenticity proof.</summary>
    internal static string[] Read(Stream stream)
    {
        long length = stream.Length;
        if (length is <= 0 or > MaxBytes) throw new InvalidDataException("Invalid runtime manifest size.");
        var bytes = new byte[checked((int)length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Runtime manifest changed while being read.");
        string contents;
        try { contents = new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException error) { throw new InvalidDataException("Runtime manifest is not valid UTF-8.", error); }
        if (contents.StartsWith('\uFEFF')) contents = contents[1..];
        using var reader = new StringReader(contents);
        var entries = new List<string>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (reader.ReadLine() is { } line)
        {
            string entry = line.Replace('\\', '/');
            if (entries.Count >= MaxEntries || !names.Add(entry) ||
                entry.Split('/').Any(part => part is "" or "." or ".." || part.TrimEnd(' ', '.') != part ||
                    part.Any(c => c < 32 || "<>:\"|?*".Contains(c))))
                throw new InvalidDataException("Invalid, duplicate or oversized runtime manifest entry.");
            entries.Add(entry);
        }
        if (!RequiredCoreFiles.All(names.Contains))
            throw new InvalidDataException("Runtime manifest omits a required standalone core file.");
        return entries.ToArray();
    }
}
