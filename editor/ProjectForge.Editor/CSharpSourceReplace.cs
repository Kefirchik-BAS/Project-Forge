using System.Text;

namespace ProjectForge.Editor;

internal sealed record CSharpSourceReplacement(string Query, string Replacement, bool MatchCase, int Count, string Preview);

/// <summary>Produce a bounded literal replacement of the current draft. No disk or compiler access.</summary>
internal static class CSharpSourceReplace
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>Match non-overlapping occurrences in source order using ordinal character comparison.</summary>
    internal static CSharpSourceReplacement? Prepare(string source, string query, string replacement, bool matchCase)
    {
        const int limit = CSharpSourceCheck.MaxSourceBytes;
        if (query.Length is < 1 or > 256 || replacement.Length > 256 || source.Length > limit) return null;
        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        try
        {
            if (StrictUtf8.GetByteCount(source) > limit) return null;
            int last = 0, count = 0;
            long length = source.Length;
            while (true)
            {
                int next = source.IndexOf(query, last, comparison);
                if (next < 0) break;
                ++count; last = next + query.Length;
                length += replacement.Length - query.Length;
                if (length > limit) return null;
            }
            if (count == 0) return new(query, replacement, matchCase, 0, source);
            var builder = new StringBuilder((int)length);
            last = 0;
            while (true)
            {
                int next = source.IndexOf(query, last, comparison);
                if (next < 0) break;
                builder.Append(source, last, next - last).Append(replacement);
                last = next + query.Length;
            }
            builder.Append(source, last, source.Length - last);
            string preview = builder.ToString();
            return StrictUtf8.GetByteCount(preview) <= limit ? new(query, replacement, matchCase, count, preview) : null;
        }
        catch (EncoderFallbackException) { return null; }
    }
}
