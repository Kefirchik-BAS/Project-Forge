namespace ProjectForge.VisualLogic;

/// <summary>Stable, platform-neutral physical keyboard identifiers accepted by graph event nodes.</summary>
public static class GraphInputKeys
{
    private static readonly string[] Names = Enumerable.Range('A', 26).Select(code => ((char)code).ToString())
        .Concat(Enumerable.Range('0', 10).Select(code => ((char)code).ToString()))
        .Concat(new[] { "Space", "Enter", "Up", "Left", "Down", "Right" }).ToArray();
    private static readonly HashSet<string> Supported = new(Names, StringComparer.Ordinal);

    /// <summary>Exposes a read-only palette for the editor; runtime bindings use exact stable identifiers.</summary>
    public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(Names);

    /// <summary>Checks only the explicitly supported keys, excluding shortcuts such as Escape/F-keys/modifiers.</summary>
    public static bool IsSupported(string? key) => key is not null && Supported.Contains(key);
}
