using System.Text;

namespace ProjectForge.Editor;

/// <summary>One bounded local line transformation; the caller applies it as one ordinary text edit.</summary>
internal sealed record CSharpLineEdit(int Start, int Length, string Replacement, int SelectionStart, int SelectionEnd);

internal static class CSharpSourceLineEdit
{
    internal enum Action { ToggleComment, Indent, Outdent }
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>Expand to affected physical lines, preserve original separators, and leave the next unselected line alone.</summary>
    internal static CSharpLineEdit? Prepare(string source, int selectionStart, int selectionEnd, Action action)
    {
        if (selectionStart < 0 || selectionEnd < 0 || selectionStart > source.Length || selectionEnd > source.Length || !Enum.IsDefined(action)) return null;
        int low = Math.Min(selectionStart, selectionEnd), high = Math.Max(selectionStart, selectionEnd);
        bool selected = low != high;
        int start = low;
        if (start > 0 && start < source.Length && source[start] == '\n' && source[start - 1] == '\r') start--;
        while (start > 0 && source[start - 1] is not ('\r' or '\n')) start--;
        int end = selected ? high - 1 : high;
        if (end > 0 && end < source.Length && source[end] == '\n' && source[end - 1] == '\r') end--;
        while (end < source.Length && source[end] is not ('\r' or '\n')) end++;
        if (end < start) return null;
        var lines = new List<(string Body, string Separator)>();
        int offset = start;
        while (offset <= end)
        {
            int next = offset;
            while (next < end && source[next] is not ('\r' or '\n')) next++;
            int after = next;
            if (after < end) after += source[next] == '\r' && next + 1 < end && source[next + 1] == '\n' ? 2 : 1;
            lines.Add((source[offset..next], source[next..after]));
            if (next == end) break;
            offset = after;
        }
        static int Prefix(string line) { int i = 0; while (i < line.Length && line[i] is ' ' or '\t') i++; return i; }
        bool anyContent = lines.Any(x => Prefix(x.Body) < x.Body.Length);
        bool remove = action == Action.ToggleComment && anyContent && lines.All(x => Prefix(x.Body) == x.Body.Length || x.Body.AsSpan(Prefix(x.Body)).StartsWith("//"));
        var output = new StringBuilder(); int caret = low;
        foreach (var (body, separator) in lines)
        {
            int index = 0, delete = 0; string insert = "";
            switch (action)
            {
                case Action.ToggleComment:
                    index = Prefix(body);
                    if (index == body.Length) break;
                    if (remove) delete = index + 2 < body.Length && body[index + 2] == ' ' ? 3 : 2;
                    else insert = "// ";
                    break;
                case Action.Indent: insert = "    "; break;
                case Action.Outdent:
                    if (body.StartsWith('\t')) delete = 1;
                    else while (delete < 4 && delete < body.Length && body[delete] == ' ') delete++;
                    break;
            }
            output.Append(body.AsSpan(0, index)); output.Append(insert); output.Append(body.AsSpan(index + delete)); output.Append(separator);
            if (!selected)
            {
                int local = Math.Clamp(low - start, 0, body.Length);
                caret = start + (local < index ? local : Math.Max(index, local - delete) + insert.Length);
            }
        }
        string replacement = output.ToString();
        if (source.AsSpan(start, end - start).SequenceEqual(replacement)) return null;
        try
        {
            // Validate final size and UTF-8 before any control mutation.
            if (StrictUtf8.GetByteCount(source.AsSpan(0, start)) + StrictUtf8.GetByteCount(replacement) + StrictUtf8.GetByteCount(source.AsSpan(end)) > CSharpSourceCheck.MaxSourceBytes) return null;
        }
        catch (EncoderFallbackException) { return null; }
        return new(start, end - start, replacement, selected ? start : caret, selected ? start + replacement.Length : caret);
    }
}
