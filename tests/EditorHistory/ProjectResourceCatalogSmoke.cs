using ProjectForge.Editor;

/// <summary>Exercise the bounded metadata browser against real files, filters and rejected paths.</summary>
internal static class ProjectResourceCatalogSmoke
{
    internal static void Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "forge-resource-" + Guid.NewGuid().ToString("N"));
        var outside = root + "-outside";
        var graphId = Guid.NewGuid();
        try
        {
            void Write(string relative, string data = "metadata")
            {
                var physical = Path.Combine(root, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(physical)!);
                File.WriteAllText(physical, data);
            }
            Write("Assets/Sprites/Герой.PNG");
            Write("Assets/Sprites/other.JPG");
            Write("Assets/Sprites/ignored.exe");
            Write("Assets/Sprites/nested/hidden.png");
            Write("Assets/Audio/Герой.wav");
            Write("Prefabs/Герой.forgePrefab");
            Write("Scenes/Main.forgeScene");
            Write("Scripts/" + "Logic/" + graphId.ToString("N") + ".forgeGraph");
            Write("Scripts/Logic/invalid.forgeGraph");
            Write("Scripts/Player.cs");
            Write("Scripts/Bad name.cs");
            var snapshot = ProjectResourceCatalog.Scan(root);
            if (snapshot.Incomplete || snapshot.Entries.Length != 7 ||
                snapshot.Entries.Count(e => e.Kind == ProjectResourceKind.Sprite) != 2 ||
                snapshot.Entries.Single(e => e.Kind == ProjectResourceKind.Graph).Identity != graphId ||
                snapshot.Entries.Any(e => e.Bytes != 8))
                throw new Exception("Resource metadata inventory");
            if (ProjectResourceCatalog.Filter(snapshot.Entries, null, "ГЕРОЙ").Length != 3 ||
                ProjectResourceCatalog.Filter(snapshot.Entries, ProjectResourceKind.Sprite, "assets ГЕРОЙ").Length != 1 ||
                ProjectResourceCatalog.Filter(snapshot.Entries, ProjectResourceKind.Audio, "hero").Length != 0 ||
                ProjectResourceCatalog.Filter(snapshot.Entries, null, "  ").Length != 7)
                throw new Exception("Resource filtering");
            // The browser must retain exactly the same ordered entries (including repeated terms
            // and Unicode whitespace), not normalize resource identities or create replacement records.
            var entries = snapshot.Entries.Reverse().Concat(snapshot.Entries).ToArray();
            foreach (ProjectResourceKind? kind in new ProjectResourceKind?[] { null, ProjectResourceKind.Sprite, ProjectResourceKind.Audio })
                foreach (string? query in new string?[] { null, "", "  \t", "ГЕРОЙ ГЕРОЙ", "assets\u2003ГЕРОЙ", "Герой\u00a0.wav", "not-found" })
                {
                    var words = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    var expected = entries.Where(e => (!kind.HasValue || e.Kind == kind) && words.All(word =>
                        e.Name.Contains(word, StringComparison.OrdinalIgnoreCase) ||
                        e.RelativePath.Contains(word, StringComparison.OrdinalIgnoreCase))).ToArray();
                    var actual = ProjectResourceCatalog.Filter(entries, kind, query);
                    if (actual.Length != expected.Length || actual.Where((e, index) => !ReferenceEquals(e, expected[index])).Any())
                        throw new Exception("Resource filtering changed order or entry identity");
                }
            var asset = snapshot.Entries.First(e => e.Kind == ProjectResourceKind.Sprite);
            var bookmarks = Path.Combine(root, "stars.json");
            var stars = new ResourceFavorites(bookmarks);
            if (!stars.TryToggle(asset) || !stars.TrySave() || !new ResourceFavorites(bookmarks).Contains(asset) ||
                stars.Contains(asset with { RelativePath = asset.RelativePath.ToLowerInvariant() }) ||
                !stars.TryToggle(asset) || !stars.TrySave() || new ResourceFavorites(bookmarks).Contains(asset))
                throw new Exception("Local resource favorites must preserve exact relative identity");
            for (int i = 0; i < ResourceFavorites.Limit; i++)
                if (!stars.TryToggle(asset with { RelativePath = $"Assets/Sprites/{i}.png" }))
                    throw new Exception("Favorite slot rejected");
            if (stars.TryToggle(asset)) throw new Exception("Favorite capacity exceeded");
            File.WriteAllText(bookmarks, "[broken");
            if (new ResourceFavorites(bookmarks).Contains(asset)) throw new Exception("Malformed favorites");
            if (!ProjectResourceCatalog.IsAvailable(root, asset) ||
                ProjectResourceCatalog.IsAvailable(root, asset with { RelativePath = "Assets/Sprites/../Audio/Герой.wav" }) ||
                ProjectResourceCatalog.IsAvailable(root, asset with { RelativePath = "Assets/Sprites/nested/hidden.png" }))
                throw new Exception("Resource path validation");
            File.Delete(Path.Combine(root, asset.RelativePath));
            if (ProjectResourceCatalog.IsAvailable(root, asset) || ProjectResourceCatalog.Scan(root).Entries.Length != 6)
                throw new Exception("Resource stale selection");
            Directory.CreateDirectory(outside);
            File.WriteAllText(Path.Combine(outside, "outside.png"), "secret");
            // Windows runners may not grant symbolic-link creation; the check remains active on Linux.
            if (!OperatingSystem.IsWindows())
            {
                var link = Path.Combine(root, "Assets/Sprites/redirect.png");
                File.CreateSymbolicLink(link, Path.Combine(outside, "outside.png"));
                var linked = ProjectResourceCatalog.Scan(root);
                if (!linked.Incomplete || linked.Entries.Any(e => e.RelativePath.EndsWith("redirect.png")) ||
                    ProjectResourceCatalog.IsAvailable(root, asset with { RelativePath = "Assets/Sprites/redirect.png" }))
                    throw new Exception("Resource linked file was exposed");
                File.Delete(link);
                Directory.Delete(Path.Combine(root, "Assets/Audio"), true);
                Directory.CreateSymbolicLink(Path.Combine(root, "Assets/Audio"), outside);
                linked = ProjectResourceCatalog.Scan(root);
                if (!linked.Incomplete || linked.Entries.Any(e => e.Kind == ProjectResourceKind.Audio))
                    throw new Exception("Resource redirected folder was scanned");
                Directory.Delete(Path.Combine(root, "Assets/Audio"));
            }
            var sprites = Path.Combine(root, "Assets/Sprites");
            for (int i = 0; i <= ProjectResourceCatalog.MaxEntriesPerFolder; i++)
                File.WriteAllText(Path.Combine(sprites, $"item{i:D4}.png"), "");
            snapshot = ProjectResourceCatalog.Scan(root);
            if (!snapshot.Incomplete || snapshot.Entries.Count(e => e.Kind == ProjectResourceKind.Sprite) > ProjectResourceCatalog.MaxEntriesPerFolder)
                throw new Exception("Resource enumeration limit");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            if (Directory.Exists(outside)) Directory.Delete(outside, true);
        }
    }
}
