using System.Text.RegularExpressions;

namespace ProjectForge.Editor;

/// <summary>Conservative source-location hint only; never compiles, loads an assembly, or evaluates C#.</summary>
internal static class CSharpBindingSourceNavigation
{
    /// <summary>
    /// Resolve common unambiguous top-level class headers in a bounded saved source snapshot. Any competing
    /// occurrence, preprocessor directive, escaped identifier, unsupported header or partial declaration
    /// falls back to the source list; a filename resembling a class is never evidence.
    /// </summary>
    internal static CSharpSourceSnapshot? Resolve(string className, IReadOnlyList<CSharpSourceSnapshot> sources)
    {
        if (!SceneCSharpBehaviour.IsValidName(className) || !CSharpSourceCheck.ValidSources(sources)) return null;
        string[] parts = className.Split('.');
        if (parts.Any(part => !Regex.IsMatch(part, @"\A[A-Za-z_][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant))) return null;
        string simple = parts[^1];
        // A Unicode escape requires four (u) or eight (U) hexadecimal digits. A path such
        // as C:\Users in a string literal is not an escape that can hide an identifier.
        // Valid-looking escapes and directives remain conservative fallbacks, wherever present.
        if (sources.Any(source =>
            Regex.IsMatch(source.Text, @"\\(?:u[0-9A-Fa-f]{4}|U[0-9A-Fa-f]{8})", RegexOptions.CultureInvariant) ||
            Regex.IsMatch(source.Text, @"(?m)^\s*#", RegexOptions.CultureInvariant))) return null;
        var possible = sources.Where(source => source.Text.Contains(simple, StringComparison.Ordinal)).ToArray();
        if (possible.Length != 1) return null;
        // An anchored supported prefix rules out declaration-like text in comments, literals, methods
        // and nested types. Files with richer syntax are deliberately left in the source-list workflow.
        string prefix = @"\A\s*(?:using\s+[A-Za-z_][A-Za-z0-9_.]*\s*;\s*)*";
        if (parts.Length > 1)
            prefix += @"namespace\s+" + Regex.Escape(string.Join(".", parts[..^1])) + @"\s*(?:;|\{)\s*";
        string pattern = prefix + @"(?:(?:public|internal|sealed|abstract|new)\s+)*class\s+" +
            Regex.Escape(simple) + @"\s*(?=[:{])";
        return Regex.IsMatch(possible[0].Text, pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))
            ? possible[0] : null;
    }
}
