using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace ProjectForge.Editor;

/// <summary>Extracts a uniform sprite-sheet grid into standalone project PNG assets, without editing the source.</summary>
internal static class SpriteSheetImporter
{
    internal const int MaxSide = 4096;

    /// <summary>Validates a bounded, evenly divisible grid before allocating any output bitmaps.</summary>
    internal static bool IsValidGrid(PixelSize size, int columns, int rows, int availableFrames) =>
        columns > 0 && rows > 0 && columns <= SceneSpriteAnimation.MaxFrames &&
        rows <= SceneSpriteAnimation.MaxFrames && (long)columns * rows <= availableFrames &&
        (long)columns * rows >= 2 && size.Width is > 0 and <= MaxSide &&
        size.Height is > 0 and <= MaxSide && size.Width % columns == 0 && size.Height % rows == 0;

    /// <summary>Produces row-major frames with unique names in Assets/Sprites; rolls back partial output on failure.</summary>
    internal static string[] Extract(string root, string sourceAsset, int columns, int rows, int availableFrames)
    {
        if (!SceneSpriteAnimation.IsFramePath(sourceAsset))
            throw new InvalidDataException("Unsafe source sprite path.");
        var sourcePath = ProjectSpritePath.Resolve(root, sourceAsset)
            ?? throw new InvalidDataException("The source sprite is missing or redirected.");
        if (new FileInfo(sourcePath).Length is <= 0 or > 32L * 1024 * 1024)
            throw new InvalidDataException("Sprite sheet file exceeds the 32 MiB limit.");
        using var source = new Bitmap(sourcePath);
        if (!IsValidGrid(source.PixelSize, columns, rows, availableFrames))
            throw new ArgumentException("Invalid grid dimensions or frame count.");
        var format = source.Format;
        if (format != PixelFormat.Bgra8888 && format != PixelFormat.Rgba8888)
            throw new NotSupportedException("Unsupported 32-bit sprite sheet pixel format.");

        var folder = Path.GetDirectoryName(sourcePath)!;
        var token = Guid.NewGuid().ToString("N");
        var stem = new string(Path.GetFileNameWithoutExtension(sourcePath)
            .Where(c => char.IsLetterOrDigit(c) || c is '-' or '_').Take(32).ToArray());
        if (stem.Length == 0) stem = "sheet";
        var stage = Path.Combine(folder, ".forge-grid-" + token);
        var names = Enumerable.Range(1, columns * rows)
            .Select(i => $"{stem}-{token[..8]}-{i:D3}.png").ToArray();
        var published = new List<string>();
        var cell = new PixelSize(source.PixelSize.Width / columns, source.PixelSize.Height / rows);
        Directory.CreateDirectory(stage);
        try
        {
            for (int i = 0; i < names.Length; i++)
            {
                var rect = new PixelRect(i % columns * cell.Width, i / columns * cell.Height, cell.Width, cell.Height);
                WriteFrame(source, rect, cell, Path.Combine(stage, names[i]));
            }
            // Revalidate the source and its directory before publishing; existing assets are never replaced.
            if (ProjectSpritePath.Resolve(root, sourceAsset) != sourcePath)
                throw new IOException("The source sprite path changed during extraction.");
            foreach (var name in names)
            {
                var path = Path.Combine(folder, name);
                File.Move(Path.Combine(stage, name), path, false);
                published.Add(path);
            }
            return names.Select(name => "Assets/Sprites/" + name).ToArray();
        }
        catch
        {
            foreach (var path in published)
                File.Delete(path);
            throw;
        }
        finally
        {
            Directory.Delete(stage, true);
        }
    }

    /// <summary>Copies the exact rectangular pixel region with the source channel order and alpha convention.</summary>
    private static void WriteFrame(Bitmap source, PixelRect rect, PixelSize cell, string path)
    {
        using var output = new WriteableBitmap(cell, new Vector(96, 96), source.Format, source.AlphaFormat);
        using (var buffer = output.Lock())
        {
            if (buffer.Format != source.Format || output.AlphaFormat != source.AlphaFormat)
                throw new NotSupportedException("The bitmap backend cannot preserve this sprite pixel format.");
            source.CopyPixels(rect, buffer.Address, checked(buffer.RowBytes * cell.Height), buffer.RowBytes);
        }
        output.Save(path, new PngBitmapEncoderOptions());
    }
}
