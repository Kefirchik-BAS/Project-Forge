using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Three explicit naming operations; no regular expressions or arbitrary templates.</summary>
internal enum GroupRenameMode { Affixes, Replace, Number }
internal sealed record GroupRenameRequest(GroupRenameMode Mode, string First, string Second, string Start, string Padding);
internal sealed record GroupRenameRow(Guid Id, string Before, string After, string? Error)
{
    internal bool Changed => !string.Equals(Before, After, StringComparison.Ordinal);
}
internal sealed record GroupRenameReview(GroupRenameRow[] Rows, string? Error)
{
    internal bool CanApply => Error is null && Rows.Any(row => row.Changed) && Rows.All(row => row.Error is null);
}

/// <summary>Pure deterministic naming plan over the exact selected objects and complete active scene.</summary>
internal static class GroupRenamePlan
{
    internal const int MaximumNameLength = 128;

    /// <summary>Ordinary editor object names are nonblank, trimmed, bounded and contain no control characters.</summary>
    internal static bool ValidName(string name) =>
        name.Length is > 0 and <= MaximumNameLength && !string.IsNullOrWhiteSpace(name) &&
        name == name.Trim() && !name.Any(char.IsControl);

    /// <summary>Compute one name without allocating a potentially oversized literal replacement.</summary>
    private static string? Rename(string old, GroupRenameRequest request, int number, int padding)
    {
        switch (request.Mode)
        {
            case GroupRenameMode.Affixes:
                if (request.First.Length == 0 && request.Second.Length == 0) return old;
                if ((long)request.First.Length + old.Length + request.Second.Length > MaximumNameLength) return null;
                return (request.First + old + request.Second).Trim();
            case GroupRenameMode.Replace:
                int count = 0;
                for (int position = 0; ; )
                {
                    int found = old.IndexOf(request.First, position, StringComparison.Ordinal);
                    if (found < 0) break;
                    count++; position = found + request.First.Length;
                }
                if ((long)old.Length + (long)count * (request.Second.Length - request.First.Length) > MaximumNameLength)
                    return null;
                // Do not normalize an object's existing name when there was no match.
                return count == 0 ? old : old.Replace(request.First, request.Second, StringComparison.Ordinal).Trim();
            case GroupRenameMode.Number:
                string suffix = number.ToString("D" + padding.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
                return request.First.Length + suffix.Length > MaximumNameLength ? null : (request.First + suffix).Trim();
            default: return null;
        }
    }

    /// <summary>Preview in serialized scene/layer order; reject unsafe output, invalid sequence and newly introduced name collisions.</summary>
    internal static GroupRenameReview Review(ForgeSceneManifest scene, IReadOnlySet<Guid> selected, GroupRenameRequest request)
    {
        if (selected.Count < 2 || scene.Entities.Count(entity => selected.Contains(entity.Id)) != selected.Count)
            return new([], "GroupRenameStale");
        if (request.First.Length > MaximumNameLength || request.Second.Length > MaximumNameLength ||
            request.First.Any(char.IsControl) || request.Second.Any(char.IsControl) ||
            !Enum.IsDefined(request.Mode))
            return new([], "GroupRenameInvalidInput");
        if (request.Mode == GroupRenameMode.Replace && request.First.Length == 0)
            return new([], "GroupRenameFindRequired");
        int start = 1, padding = 1;
        if (request.Mode == GroupRenameMode.Number &&
            (string.IsNullOrWhiteSpace(request.First) ||
             !int.TryParse(request.Start, NumberStyles.None, CultureInfo.InvariantCulture, out start) ||
             !int.TryParse(request.Padding, NumberStyles.None, CultureInfo.InvariantCulture, out padding) ||
             start < 1 || (long)start + selected.Count - 1 > 999999 || padding is < 1 or > 6))
            return new([], "GroupRenameNumberInvalid");
        var rows = new List<GroupRenameRow>(selected.Count);
        foreach (var entity in scene.Entities.Where(entity => selected.Contains(entity.Id)))
        {
            string? renamed = Rename(entity.Name, request, start + rows.Count, padding);
            bool valid = renamed is not null && (renamed == entity.Name || ValidName(renamed));
            rows.Add(new(entity.Id, entity.Name, renamed ?? "", valid ? null : "GroupRenameInvalidName"));
        }
        // Only a changed result can create a collision. Unrelated or unchanged legacy duplicates do not block a valid edit.
        var finalNames = scene.Entities.Where(entity => !selected.Contains(entity.Id)).Select(entity => entity.Name)
            .Concat(rows.Where(row => row.Error is null).Select(row => row.After))
            .GroupBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.Error is null && row.Changed && finalNames[row.After] > 1)
                rows[i] = row with { Error = "GroupRenameCollision" };
        }
        return new(rows.ToArray(), rows.Any(row => row.Error is not null) ? "GroupRenameBlocked" :
            !rows.Any(row => row.Changed) ? "GroupRenameNoChange" : null);
    }

    /// <summary>Apply only a complete valid review; all non-name data and layer order remain identical.</summary>
    internal static ForgeSceneManifest Apply(ForgeSceneManifest scene, GroupRenameReview review)
    {
        if (!review.CanApply) return scene;
        var changes = review.Rows.Where(row => row.Changed).ToDictionary(row => row.Id);
        if (scene.Entities.Count(entity => changes.TryGetValue(entity.Id, out var row) && row.Before == entity.Name) != changes.Count)
            return scene;
        return scene with { Entities = scene.Entities.Select(entity => changes.TryGetValue(entity.Id, out var row)
            ? entity with { Name = row.After } : entity).ToArray() };
    }
}
