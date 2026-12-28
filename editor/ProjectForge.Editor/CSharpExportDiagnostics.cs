using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>A bounded, localized export blocker. Never carries raw exception or compiler messages.</summary>
internal sealed class CSharpExportPreparationException(GameExportIssue[] issues, bool openCode) : Exception("C# export preparation failed.")
{
    internal GameExportIssue[] Issues { get; } = issues;
    internal bool OpenCode { get; } = openCode;
}

/// <summary>One compiler-proven physical location tied to the exact complete saved compiler-text snapshot.
/// No source text, raw compiler message or arbitrary path is carried in the navigation token.</summary>
internal sealed record CSharpExportDiagnosticTarget(string FileName, int Line, int Column, int Offset, string SourceDigest);

/// <summary>Report only known saved source positions and compiler codes, not user literals or external paths.</summary>
internal static class CSharpExportDiagnostics
{
    internal const int MaxLocations = 32;

    internal static bool InputError(Exception error) => error is IOException or InvalidDataException or UnauthorizedAccessException or
        JsonException or ProjectForge.VisualLogic.GraphDiagnosticException or ArgumentException or InvalidOperationException or NotSupportedException or OverflowException or FormatException;

    /// <summary>Known failed stages have fixed explanations and safe project-relative locations.</summary>
    internal static CSharpExportPreparationException Fail(string code, string explanation, bool openCode, string location = "Scripts/") =>
        new([new(code, location, explanation, true)], openCode);

    /// <summary>Map compiler status and safe physical locations from the same immutable snapshot.</summary>
    internal static CSharpExportPreparationException ForCheck(CSharpCheckResult result, IReadOnlyList<CSharpSourceSnapshot> sources)
    {
        if (result.Status != CSharpCheckStatus.CompilerError)
        {
            var (code, explanation) = result.Status switch
            {
                CSharpCheckStatus.SdkMissing => ("EXPORT_CSHARP_SDK", "CodeCheckSdkMissing"),
                CSharpCheckStatus.NoSources => ("EXPORT_CSHARP_NO_SOURCES", "CodeCheckNoSources"),
                CSharpCheckStatus.InvalidSources => ("EXPORT_CSHARP_INVALID_SOURCES", "CodeCheckInvalid"),
                CSharpCheckStatus.Cancelled => ("EXPORT_CSHARP_CANCELLED", "CodeCheckCancelled"),
                CSharpCheckStatus.TimedOut => ("EXPORT_CSHARP_TIMEOUT", "CodeCheckTimeout"),
                _ => ("EXPORT_CSHARP_UNAVAILABLE", "CodeCheckUnavailable")
            };
            return Fail(code, explanation, true);
        }
        var issues = new List<GameExportIssue> { new("EXPORT_CSHARP_COMPILE", "Scripts/", "BoundExportCompilerErrors", true) };
        if (CSharpSourceCheck.ValidSources(sources))
        {
            var snapshot = sources.ToDictionary(source => source.Name, source => source.Text, StringComparer.Ordinal);
            if (CSharpDiagnosticNavigation.HasLineMapping(snapshot.Values))
                issues.Add(new("EXPORT_CSHARP_MAPPED", "Scripts/", "BoundExportMappedDiagnostics", true));
            else
            {
                // Raw messages can contain arbitrary source text and paths. Use the existing exact
                // physical-position parser, discard its messages and cap distinct rows.
                var locations = CSharpDiagnosticNavigation.Read(result.Diagnostics, snapshot)
                    .DistinctBy(location => (location.FileName, location.Line, location.Column, location.Code))
                    .Take(MaxLocations).ToArray();
                string digest = ProjectService.CSharpSourceDigest(sources);
                foreach (var location in locations)
                    issues.Add(new(location.Code, FormattableString.Invariant($"Scripts/{location.FileName}({location.Line},{location.Column})"),
                        "BoundExportCompilerLocation", true, new(location.FileName, location.Line, location.Column, location.Offset, digest)));
                if (locations.Length == 0)
                    issues.Add(new("EXPORT_CSHARP_NO_LOCATION", "Scripts/", "BoundExportNoSafeLocation", true));
            }
        }
        return new(issues.ToArray(), true);
    }
}
