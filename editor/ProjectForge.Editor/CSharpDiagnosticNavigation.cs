using System.Globalization;
using System.Text.RegularExpressions;

namespace ProjectForge.Editor;

/// <summary>A bounded, compiler-reported position in an exact, previously checked source buffer.</summary>
internal sealed record CSharpDiagnosticLocation(string FileName, int Line, int Column, string Code, string Message, int Offset)
{
    public override string ToString() => $"{FileName}:{Line}:{Column} · {Code} · {Message}";
}

/// <summary>Extract navigable locations only from known source names and valid UTF-16 positions.
/// Raw diagnostics remain available, including messages without source locations.</summary>
internal static partial class CSharpDiagnosticNavigation
{
    internal const int MaxLocations = 128;

    [GeneratedRegex(@"^(?<file>[A-Za-z_][A-Za-z0-9_]{0,62}\.cs)\((?<line>[1-9][0-9]{0,6}),(?<column>[1-9][0-9]{0,6})\):\s+[^:\r\n]{1,32}\s+(?<code>CS[0-9]{4,5}):\s*(?<message>.*)$",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex LocationLine();

    // A mapped compiler position may describe another file or a nonphysical line. Conservatively
    // retain only the raw diagnostics if the submitted source contains a possible mapping directive.
    [GeneratedRegex(@"#\s*line\b", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex LineMapping();

    internal static bool HasLineMapping(IEnumerable<string> sources) => sources.Any(source => LineMapping().IsMatch(source));

    /// <summary>Return distinct in-bounds source locations, never arbitrary paths or mapped filenames.</summary>
    internal static CSharpDiagnosticLocation[] Read(string diagnostics, IReadOnlyDictionary<string, string> sources)
    {
        if (HasLineMapping(sources.Values)) return [];
        var result = new List<CSharpDiagnosticLocation>();
        var seen = new HashSet<(string, int, int, string, string)>();
        foreach (string line in diagnostics.Split('\n'))
        {
            if (result.Count >= MaxLocations) break;
            var match = LocationLine().Match(line.TrimEnd('\r'));
            if (!match.Success) continue;
            string file = match.Groups["file"].Value;
            if (!sources.TryGetValue(file, out var text) ||
                !int.TryParse(match.Groups["line"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int sourceLine) ||
                !int.TryParse(match.Groups["column"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int column) ||
                !TryGetOffset(text, sourceLine, column, out int offset)) continue;
            string code = match.Groups["code"].Value, message = match.Groups["message"].Value;
            if (!seen.Add((file, sourceLine, column, code, message))) continue;
            // Keep the selection row readable; full compiler text is still shown below.
            if (message.Length > 160) message = message[..160] + "…";
            result.Add(new(file, sourceLine, column, code, message, offset));
        }
        return result.ToArray();
    }

    /// <summary>Translate a one-based compiler line and UTF-16 column; allow end-of-line, not beyond it.</summary>
    internal static bool TryGetOffset(string text, int line, int column, out int offset)
    {
        offset = 0;
        if (line < 1 || column < 1) return false;
        int start = 0;
        static bool Newline(char c) => c is '\r' or '\n' or '\u0085' or '\u2028' or '\u2029';
        for (int current = 1; current < line; ++current)
        {
            while (start < text.Length && !Newline(text[start])) ++start;
            if (start == text.Length) return false;
            if (text[start++] == '\r' && start < text.Length && text[start] == '\n') ++start;
        }
        int end = start;
        while (end < text.Length && !Newline(text[end])) ++end;
        int local = column - 1;
        if (local > end - start) return false;
        offset = start + local;
        return true;
    }
}
