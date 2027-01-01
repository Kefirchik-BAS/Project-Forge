using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using System.Text.Json;
using SkiaSharp;
using ProjectForge.GameSdk;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise real tile map palette search/navigation, exact pixels and source revision changes.</summary>
    private async Task VerifyTilePaletteThumbnailReuseAsync(DirectoryInfo root)
    {
        const string toggle="FORGE_DISABLE_TILE_PALETTE_THUMBNAIL_REUSE";
        string? savedToggle=Environment.GetEnvironmentVariable(toggle);
        bool measure=Environment.GetEnvironmentVariable("FORGE_MEASURE_TILE_PALETTE_THUMBNAILS")=="1";
        string directory=Path.Combine(root.FullName,"tile-palette-reuse");
        Directory.CreateDirectory(Path.Combine(directory,"Assets","Sprites"));
        byte[] Atlas(int size,SKColor color)
        {
            using var bitmap=new SKBitmap(size,size);
            using(var canvas=new SKCanvas(bitmap))
            {
                canvas.Clear(color);
                using var paint=new SKPaint{Color=SKColors.Coral};
                for(int y=0;y<size;y+=16)canvas.DrawRect(0,y,size,4,paint);
                paint.Color=SKColors.Blue;
                for(int x=0;x<size;x+=24)canvas.DrawRect(x,0,3,size,paint);
            }
            using var png=bitmap.Encode(SKEncodedImageFormat.Png,100);return png.ToArray();
        }
        try
        {
            foreach(var (count,size) in new[]{(16,64),(48,1024)})
            {
                string[] paths=Enumerable.Range(0,count).Select(i=>$"Assets/Sprites/tile-{i:D3}.png").ToArray();
                string first=Path.Combine(directory,paths[0]);
                byte[] original=Atlas(size,SKColors.Turquoise),changed=Atlas(size,SKColors.Gold);
                int length=Math.Max(original.Length,changed.Length);
                Array.Resize(ref original,length);Array.Resize(ref changed,length);
                foreach(string path in paths)File.WriteAllBytes(Path.Combine(directory,path),original);
                DateTime stamp=File.GetLastWriteTimeUtc(first);
                string[]? expected=null;
                for(int pass=0;pass<5;pass++)
                {
                    bool old=pass is 0 or 3,revisionPass=pass==4;
                    Environment.SetEnvironmentVariable(toggle,old?"1":null);
                    var map=new TileMapEditorWindow(SceneTileMap.Empty,directory,paths,paths[0]);
                    var mapTask=map.ShowDialog<SceneTileMap?>(this);
                    TileAssetPaletteWindow? palette=null;
                    try
                    {
                        await Task.Delay(80);
                        map.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="TileMapPalette")
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Task.Delay(80);
                        palette=map.OwnedWindows.OfType<TileAssetPaletteWindow>().Single();
                        var search=palette.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="TilePaletteSearch");
                        var tiles=palette.GetVisualDescendants().OfType<WrapPanel>().Single(c=>c.Name=="TilePaletteTiles");
                        Button[] Rows()=>tiles.Children.OfType<Button>().ToArray();
                        Avalonia.Media.Imaging.Bitmap? Thumbnail(Button row)=>row.GetVisualDescendants().OfType<Image>()
                            .Select(image=>image.Source).OfType<Avalonia.Media.Imaging.Bitmap>().SingleOrDefault();
                        string PixelHash(Avalonia.Media.Imaging.Bitmap bitmap)
                        {
                            using var stream=new MemoryStream();bitmap.Save(stream,new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                            using var decoded=SKBitmap.Decode(stream.ToArray())??throw new Exception("Tile palette raster missing");
                            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(decoded.Bytes));
                        }
                        string State()
                        {
                            var rows=Rows();
                            if(rows.Length!=Math.Min(count,TileAssetPaletteWindow.PageSize)||tiles.Bounds.Width<=0||tiles.Bounds.Height<=0)
                                throw new Exception("Tile palette page layout");
                            using var raster=new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(
                                (int)Math.Ceiling(tiles.Bounds.Width),(int)Math.Ceiling(tiles.Bounds.Height)));
                            raster.Render(tiles);
                            return PixelHash(raster)+":"+string.Join("|",rows.Select(row=>
                                row.Tag+":"+row.IsEnabled+":"+(Thumbnail(row) is { } thumb?PixelHash(thumb):"missing")));
                        }
                        async Task Query(string text)
                        {
                            int before=palette.SearchRefreshesForTests;
                            search.Text=text;
                            await Task.Delay(40);Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                            if(palette.SearchRefreshesForTests!=before+1)
                                throw new Exception("Expected exactly one actual tile palette search callback");
                        }
                        int visible=Math.Min(count,TileAssetPaletteWindow.PageSize);
                        if(palette.PageOwnersForTests!=visible||!Rows().Select(r=>r.Tag as string).SequenceEqual(paths.Take(visible)))
                            throw new Exception("Initial tile palette ownership or order");
                        var owners=Rows().Select(Thumbnail).ToArray();
                        if(owners.Any(owner=>owner is null))throw new Exception("Initial palette decode missing");
                        if(revisionPass)
                        {
                            var oldPixels=PixelHash(owners[0]!);
                            File.WriteAllBytes(first,changed);File.SetLastWriteTimeUtc(first,stamp);
                            if(new FileInfo(first).Length!=length||File.GetLastWriteTimeUtc(first)!=stamp)
                                throw new Exception("Tile palette exact same length/time fixture");
                            int before=palette.ThumbnailDecodeAttemptsForTests;
                            await Query("t");
                            var revised=Thumbnail(Rows()[0]);
                            if(revised is null||ReferenceEquals(revised,owners[0])||PixelHash(revised)==oldPixels||
                                palette.ThumbnailDecodeAttemptsForTests!=before+1)
                                throw new Exception("Tile palette did not detect changed bytes");
                            File.Delete(first);await Query("ti");
                            if(Rows()[0].IsEnabled||Thumbnail(Rows()[0]) is not null||palette.PageOwnersForTests!=visible-1)
                                throw new Exception("Removed tile thumbnail retained");
                            File.WriteAllBytes(first,[1,2,3]);await Query("til");
                            if(Rows()[0].IsEnabled||palette.PageOwnersForTests!=visible-1)
                                throw new Exception("Corrupt tile thumbnail retained");
                            File.WriteAllBytes(first,original);await Query("tile");
                            if(Thumbnail(Rows()[0]) is not { } arrived||PixelHash(arrived)!=oldPixels||
                                !Rows()[0].IsEnabled||palette.PageOwnersForTests!=visible)
                                throw new Exception("Arrived tile thumbnail not decoded");
                            if(count>visible)
                            {
                                palette.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="TilePaletteNext")
                                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                                await Task.Delay(40);
                                if(!Rows().Select(r=>r.Tag as string).SequenceEqual(paths.Skip(visible))||palette.PageOwnersForTests!=count-visible)
                                    throw new Exception("Tile palette next page ownership");
                                palette.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="TilePalettePrevious")
                                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                                await Task.Delay(40);
                                if(!Rows().Select(r=>r.Tag as string).SequenceEqual(paths.Take(visible))||
                                    ReferenceEquals(arrived,Thumbnail(Rows()[0]))||palette.PageOwnersForTests!=visible)
                                    throw new Exception("Tile palette cross-page retention");
                            }
                        }
                        else
                        {
                            int decodeStart=palette.ThumbnailDecodeAttemptsForTests;
                            long bytes=palette.SearchBytesForTests,ticks=palette.SearchTicksForTests;
                            var states=new List<string>();
                            foreach(string query in new[]{"t","ti","til","tile"})
                            {
                                await Query(query);
                                var current=Rows().Select(Thumbnail).ToArray();
                                if(current.Length!=visible||current.Any(t=>t is null)||palette.PageOwnersForTests!=visible||
                                    !Rows().Select(r=>r.Tag as string).SequenceEqual(paths.Take(visible)))
                                    throw new Exception("Tile palette altered order/ownership");
                                for(int j=0;j<current.Length;j++)
                                    if(old?ReferenceEquals(owners[j],current[j]):!ReferenceEquals(owners[j],current[j]))
                                        throw new Exception("Tile palette thumbnail ownership mismatch");
                                owners=current;states.Add(State());
                            }
                            int decodes=palette.ThumbnailDecodeAttemptsForTests-decodeStart;
                            if(decodes!=(old?visible*4:0))throw new Exception($"Tile palette actual decoder attempts: {decodes}");
                            if(expected is null)expected=states.ToArray();
                            else if(!states.SequenceEqual(expected))throw new Exception("Tile palette pixels/order differ");
                            if(measure)Console.WriteLine($"TILE_PALETTE_THUMBNAILS {count}/{size} {(old?"A":"B")} decodes={decodes} bytes={(palette.SearchBytesForTests-bytes)/4} ms={(palette.SearchTicksForTests-ticks)*1000.0/System.Diagnostics.Stopwatch.Frequency/4:F3}");
                        }
                        Rows()[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Task.Delay(40);
                        if(palette.PageOwnersForTests!=0||map.GetVisualDescendants().OfType<ComboBox>()
                            .Single(c=>c.Name=="TileMapAsset").SelectedItem?.ToString()!=Path.GetFileName(paths[0]))
                            throw new Exception("Tile palette selection or close leaked page owners");
                    }
                    finally
                    {
                        if(palette?.IsVisible==true)palette.Close();
                        map.Close();await mapTask;
                    }
                }
            }
        }
        finally{Environment.SetEnvironmentVariable(toggle,savedToggle);}
    }

    /// <summary>Предыдущий точный обход прямоугольника чанков; эталон порядка и границ для независимых проверок.</summary>
    private static Dictionary<(int X, int Y), TileCell[]> TileVisibilityReference(SceneTileMap map) =>
        map.Cells.GroupBy(cell => (SceneTileMap.ChunkOf(cell.X), SceneTileMap.ChunkOf(cell.Y)))
            .ToDictionary(group => group.Key, group => group.ToArray());

    private static IEnumerable<TileCell> LegacyTileVisibility(SceneTileMap map,
        Dictionary<(int X, int Y), TileCell[]> chunks, Rect world, bool? foreground)
    {
        if (map.Cells.Count == 0 || !double.IsFinite(world.X) || !double.IsFinite(world.Y) ||
            !double.IsFinite(world.Width) || !double.IsFinite(world.Height) || world.Width <= 0 || world.Height <= 0 ||
            map.WorldBounds is not Rect extent || !world.Intersects(extent)) yield break;
        double left = Math.Max(world.X, extent.X), top = Math.Max(world.Y, extent.Y);
        double right = Math.Min(world.Right, extent.Right), bottom = Math.Min(world.Bottom, extent.Bottom);
        int x0 = (int)Math.Ceiling(left / map.CellSize - 0.5), x1 = (int)Math.Floor(right / map.CellSize + 0.5);
        int y0 = (int)Math.Ceiling(top / map.CellSize - 0.5), y1 = (int)Math.Floor(bottom / map.CellSize + 0.5);
        for (int cy = SceneTileMap.ChunkOf(y0); cy <= SceneTileMap.ChunkOf(y1); cy++)
        for (int cx = SceneTileMap.ChunkOf(x0); cx <= SceneTileMap.ChunkOf(x1); cx++)
        {
            if (!chunks.TryGetValue((cx, cy), out var chunk)) continue;
            foreach (var cell in chunk)
                if (cell.X >= x0 && cell.X <= x1 && cell.Y >= y0 && cell.Y <= y1 &&
                    (!foreground.HasValue || foreground.Value == (cell.Layer >= SceneTileMap.ForegroundStart))) yield return cell;
        }
    }

    /// <summary>Квадрат из side² занятых чанков: широко разнесённых либо плотных, четыре независимых слоя.</summary>
    private static SceneTileMap VisibilityFixture(int side, bool sparse)
    {
        int Coordinate(int index)
        {
            int chunk = sparse ? -79 + index * 157 / (side - 1) : index - side / 2;
            return Math.Clamp(chunk * SceneTileMap.ChunkSize, -1249, 1249);
        }
        var cells = new List<TileCell>();
        for (int y = 0; y < side; y++)
        for (int x = 0; x < side; x++)
        for (int layer = 0; layer < SceneTileMap.LayerCount; layer++)
            cells.Add(new(Coordinate(x), Coordinate(y), $"Assets/Sprites/tile-{layer}.png", Layer: layer));
        return new SceneTileMap(8, cells);
    }

    /// <summary>Точный порядок разрежённого/плотного обхода, отрицательные чанки, касания, слои и реальные пиксели.</summary>
    private static void VerifyAdaptiveTileVisibility()
    {
        const string asset = "Assets/Sprites/atlas.png";
        var red = new TileSourceRect(0, 0, 2, 2);
        var blue = new TileSourceRect(2, 0, 2, 2);
        // Chunk (-2,-1) precedes (-1,-1) even when a later Y is present in the
        // earlier chunk: the renderer's historical order is chunk-major, not global cell-major.
        var signed = new SceneTileMap(8, [
            new(-1249, -1249, asset, Region: red),
            new(1249, 1249, asset, Layer: 2, Region: blue),
            new(-17, -16, asset, Region: red),
            new(-17, -16, asset, Layer: 1, Region: blue),
            new(-17, -15, asset, Layer: 2, Region: red),
            new(-16, -16, asset, Region: red),
            new(-16, -16, asset, Layer: 2, Region: blue),
            new(-16, -15, asset, Layer: 3, Region: red),
            new(0, 0, asset, Region: red)]);
        var whole = new Rect(-10000, -10000, 20000, 20000);
        var edge = new Rect(-132, -132, 1, 1);
        if (!signed.Visible(edge, false).Select(c => (c.X, c.Layer)).SequenceEqual([(-17, 0), (-17, 1), (-16, 0)]))
            throw new Exception("Пропущено касание отрицательной границы чанка.");
        var random = new Random(7319);
        foreach (var map in new[] { signed, VisibilityFixture(8, true), VisibilityFixture(16, true), VisibilityFixture(32, false), SceneTileMap.Empty })
        {
            var reference = TileVisibilityReference(map);
            var views = new List<Rect> { whole, edge, new(-140, -132, 8, 8), new(-4, -4, 8, 8),
                new(-100000, -100000, 32, 32), new(0, 0, 0, 10), new(10000, 10000, 20, 20),
                new(-10000, -10000, 1, 1), new(9995, 9995, 1, 1) };
            for (int i = 0; i < 80; i++)
            {
                double width = i % 2 == 0 ? random.Next(1, 900) : random.Next(1000, 22000);
                double height = i % 2 == 0 ? random.Next(1, 900) : random.Next(1000, 22000);
                views.Add(new Rect(random.Next(-11000, 11001), random.Next(-11000, 11001), width, height));
            }
            foreach (var view in views)
            foreach (bool? foreground in new bool?[] { null, false, true })
                if (!map.Visible(view, foreground).SequenceEqual(LegacyTileVisibility(map, reference, view, foreground)))
                    throw new Exception("Адаптивный обход TileMap изменил порядок, видимые ячейки или слой.");
        }

        // Real Avalonia/Skia raster for a wide, sparse query and then pan/zoom.
        // Two atlas crops distinguish both the signed neighbour and layer painter order.
        using var atlas = new SKBitmap(4, 2);
        for (int y = 0; y < 2; y++)
        for (int x = 0; x < 4; x++) atlas.SetPixel(x, y, x < 2 ? SKColors.Red : SKColors.Blue);
        using var encoded = atlas.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = new MemoryStream(encoded.ToArray());
        using var image = new Avalonia.Media.Imaging.Bitmap(stream);
        const int widthPixels = 512, heightPixels = 256;
        SKBitmap Raster(TileMapCanvas canvas)
        {
            canvas.Measure(new Size(widthPixels, heightPixels)); canvas.Arrange(new Rect(0, 0, widthPixels, heightPixels));
            using var raster = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(widthPixels, heightPixels));
            raster.Render(canvas);
            using var png = new MemoryStream(); raster.Save(png, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            return SKBitmap.Decode(png.ToArray());
        }
        var background = new TileMapCanvas(signed, new Point(-132, -128), 1, _ => image);
        var foregroundCanvas = new TileMapCanvas(signed, new Point(-132, -128), 1, _ => image, true);
        using (var pixels = Raster(background))
        using (var top = Raster(foregroundCanvas))
        {
            if (pixels.GetPixel(252, 128) != SKColors.Blue || pixels.GetPixel(260, 128) != SKColors.Red ||
                top.GetPixel(252, 128).Alpha != 0 || top.GetPixel(260, 128) != SKColors.Blue)
                throw new Exception("Пиксели atlas/слои на отрицательной границе разрежённой TileMap.");
        }
        background.SetView(new Point(0, 0), 2);
        foregroundCanvas.SetView(new Point(0, 0), 2);
        using (var pixels = Raster(background))
        using (var top = Raster(foregroundCanvas))
            if (pixels.GetPixel(256, 128) != SKColors.Red || top.GetPixel(256, 128).Alpha != 0)
                throw new Exception("Панорама/масштаб TileMap изменили выборку atlas.");
        Console.WriteLine("Адаптивный TileMap: точная последовательность, отрицательные края, слои, панорама/масштаб и пиксели atlas PASS");
    }

    /// <summary>Опциональный CPU-замер реального SceneTileMap.Visible против прежнего алгоритма, без рендера и GPU.</summary>
    private static void BenchmarkAdaptiveTileVisibility()
    {
        const int frames = 200, trials = 5;
        void Measure(string name, SceneTileMap map, bool wide)
        {
            var reference = TileVisibilityReference(map);
            var queries = Enumerable.Range(0, frames).Select(i =>
            {
                Rect view = wide ? new Rect(-10000 + (i % 21 - 10) * 40, -10000 + (i % 17 - 8) * 40, 20000, 20000)
                    : new Rect(-800 + i % 20 * 48, -600 + i % 16 * 45, 480, 360);
                bool? foreground = i % 3 == 0 ? null : i % 3 == 1;
                return (View: view, Foreground: foreground);
            }).ToArray();
            foreach (var q in queries)
                if (!map.Visible(q.View, q.Foreground).SequenceEqual(LegacyTileVisibility(map, reference, q.View, q.Foreground)))
                    throw new Exception("Несовпадение точной последовательности видимых ячеек.");
            ulong Checksum(Func<Rect, bool?, IEnumerable<TileCell>> visible)
            {
                ulong value = 17;
                foreach (var q in queries)
                {
                    value = unchecked(value * 31 + 1);
                    foreach (var cell in visible(q.View, q.Foreground))
                    {
                        value = unchecked(value * 31 + (uint)cell.X);
                        value = unchecked(value * 31 + (uint)cell.Y);
                        value = unchecked(value * 31 + (uint)cell.Layer);
                    }
                }
                return value;
            }
            Func<Rect, bool?, IEnumerable<TileCell>> old = (view, foreground) => LegacyTileVisibility(map, reference, view, foreground);
            Func<Rect, bool?, IEnumerable<TileCell>> current = map.Visible;
            ulong expected = Checksum(old);
            // The narrow cases are deliberately inexpensive; repeat their exact
            // 200-view sequence to avoid reporting timer noise as a regression.
            int repetitions = wide ? 1 : 20;
            int samples = frames * repetitions;
            (double ms, long bytes) Timed(Func<Rect, bool?, IEnumerable<TileCell>> visible)
            {
                for (int warm = 0; warm < 2; warm++) if (Checksum(visible) != expected) throw new Exception("Checksum прогрева.");
                long before = GC.GetAllocatedBytesForCurrentThread();
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                for (int pass = 0; pass < repetitions; pass++)
                    if (Checksum(visible) != expected) throw new Exception("Checksum замера.");
                return (System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds / samples,
                    (GC.GetAllocatedBytesForCurrentThread() - before) / samples);
            }
            var oldResults = new (double ms, long bytes)[trials];
            var newResults = new (double ms, long bytes)[trials];
            for (int trial = 0; trial < trials; trial++)
                if (trial % 2 == 0) { oldResults[trial] = Timed(old); newResults[trial] = Timed(current); }
                else { newResults[trial] = Timed(current); oldResults[trial] = Timed(old); }
            Array.Sort(oldResults, (a, b) => a.ms.CompareTo(b.ms));
            Array.Sort(newResults, (a, b) => a.ms.CompareTo(b.ms));
            var first = oldResults[trials / 2]; var second = newResults[trials / 2];
            Console.WriteLine(FormattableString.Invariant(
                $"{name}: {reference.Count} chunks, {frames} distinct views x {repetitions} repeats x {trials} trials | {first.ms:F6} -> {second.ms:F6} ms/view ({first.ms / second.ms:F2}x) | {first.bytes} -> {second.bytes} bytes/view | checksum {expected:X16}"));
        }
        Measure("Sparse/wide 64", VisibilityFixture(8, true), true);
        Measure("Sparse/wide 256", VisibilityFixture(16, true), true);
        Measure("Sparse/narrow 256", VisibilityFixture(16, true), false);
        Measure("Dense/narrow 1024", VisibilityFixture(32, false), false);
    }

    /// <summary>Explicitly marked terrain connects across pages and layers are independent; the dialog uses real pointer strokes.</summary>
    private async Task VerifyAutoTerrainAsync(DirectoryInfo root)
    {
        const string asset="Assets/Sprites/terrain.png";
        const string other="Assets/Sprites/other.png";
        var first=TileAutoTerrain.First(new PixelSize(64,64));
        static void RejectTerrain(Action action)
        {
            try{action();}catch(InvalidDataException){return;}
            throw new Exception("Invalid terrain accepted");
        }
        RejectTerrain(()=>TileAutoTerrain.First(new PixelSize(63,64)));
        RejectTerrain(()=>new SceneTileMap(32,[new(0,0,asset,Region:new TileSourceRect(16,0,16,16),AutoTerrain:true)]));
        var draft=new TileMapDraft(new SceneTileMap(32,[new(0,0,asset,Region:first),new(11,0,asset,false,1,first)]));
        void Paint((int X,int Y) cell,string path=asset,int layer=0)=>draft.Apply([cell],path,32,layer:layer,region:first,autoTerrain:true);
        int Mask(TileCell? cell)=>cell is {AutoTerrain:true,Region:{} r}?r.X/r.Width+4*(r.Y/r.Height):-1;
        Paint((11,0));Paint((12,0));Paint((12,1));Paint((12,-1));Paint((13,0),other);
        if(Mask(draft.ValueAt((11,0)))!=2||Mask(draft.ValueAt((12,0)))!=13||
            Mask(draft.ValueAt((12,1)))!=1||Mask(draft.ValueAt((12,-1)))!=4||Mask(draft.ValueAt((13,0)))!=0||
            draft.ValueAt((0,0))?.AutoTerrain!=false||draft.ValueAt((11,0),1)?.Region!=first)
            throw new Exception("Cardinal terrain masks or isolation");
        var before=draft.Finish(32);
        if(draft.Apply([(12,0)],asset,32,region:first,autoTerrain:true))throw new Exception("Unchanged terrain stroke created history");
        RejectTerrain(()=>draft.Apply([(12,0)],asset,32,region:first,orientation:new(1,false,false),autoTerrain:true));
        if(!draft.Finish(32).Cells.SequenceEqual(before.Cells))throw new Exception("Invalid terrain stroke changed draft");
        draft.Apply([(12,0)],null,32);
        if(Mask(draft.ValueAt((11,0)))!=0||Mask(draft.ValueAt((12,1)))!=0)throw new Exception("Terrain erase neighbors");
        draft.Undo(false);if(!draft.Finish(32).Cells.SequenceEqual(before.Cells))throw new Exception("Terrain atomic undo");
        draft.Undo(true);if(draft.ValueAt((12,0)) is not null)throw new Exception("Terrain redo");
        draft.Undo(false);
        var stamp=draft.Copy((11,0),(12,0),32,0);draft.Stamp(stamp,(-2,0),32,2,false);
        if(Mask(draft.ValueAt((-2,0),2))!=2||Mask(draft.ValueAt((-1,0),2))!=8)throw new Exception("Terrain stamp retiles");
        draft.Apply([(11,0)],asset,32,region:first);
        if(Mask(draft.ValueAt((11,0)))!=-1||Mask(draft.ValueAt((12,0)))!=5)throw new Exception("Ordinary brush detaches terrain");
        var map=draft.Finish(32);
        var scene=new ForgeSceneManifest { SceneId=Guid.NewGuid(),Name="Terrain" };
        var encoded=map.Write(scene);var data=(JsonElement)encoded.Settings![SceneTileMap.Key]!;
        if(data.GetProperty("Version").GetInt32()!=7||!SceneTileMap.Read(encoded with{}).Cells.SequenceEqual(map.Cells))
            throw new Exception("Terrain v7 roundtrip");
        RejectTerrain(()=>SceneTileMap.Read(scene with { Settings=new(){[SceneTileMap.Key]=JsonSerializer.SerializeToElement(
            new {Version=6,CellSize=32,Cells=map.Cells,CollisionLayer=1,CollisionMask=255})} }));
        if(TileAutoTerrain.Fits(map.Cells.First(c=>c.AutoTerrain),new PixelSize(128,64)))
            throw new Exception("Replacement atlas dimensions accepted");
        var directory=Directory.CreateDirectory(Path.Combine(root.FullName,"AutoTerrain")).FullName;
        Directory.CreateDirectory(Path.Combine(directory,"Assets","Sprites"));
        using(var image=new SKBitmap(64,64))
        {
            for(int y=0;y<64;y++)for(int x=0;x<64;x++)image.SetPixel(x,y,new SKColor((byte)(x/16*60),(byte)(y/16*60),120));
            using var png=image.Encode(SKEncodedImageFormat.Png,100);File.WriteAllBytes(Path.Combine(directory,asset),png.ToArray());
        }
        var dialog=new TileMapEditorWindow(SceneTileMap.Empty,directory,[asset]);
        var opened=dialog.ShowDialog<SceneTileMap?>(this);
        try
        {
            await Task.Delay(150);
            T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            Find<ComboBox>("TileMapPaintMode").SelectedIndex=(int)TileMapPaintMode.AutoTerrain;
            if(Find<Button>("TileBrushSave").IsEnabled||Find<Button>("TileMapRotate").IsEnabled)
                throw new Exception("Ordinary brush controls enabled in terrain mode");
            var surface=Find<Control>("TileMapSurface");var pointer=new Pointer(74,PointerType.Mouse,true);
            void Click(int x,int y,bool erase=false)
            {
                var point=surface.TranslatePoint(new Point((x+12+.5)*TileMapEditorWindow.PixelCell,(y+9+.5)*TileMapEditorWindow.PixelCell),dialog)??throw new Exception("Terrain layout");
                surface.RaiseEvent(new PointerPressedEventArgs(surface,pointer,dialog,point,1,new PointerPointProperties(erase?RawInputModifiers.RightMouseButton:RawInputModifiers.LeftMouseButton,erase?PointerUpdateKind.RightButtonPressed:PointerUpdateKind.LeftButtonPressed),KeyModifiers.None,1));
                surface.RaiseEvent(new PointerReleasedEventArgs(surface,pointer,dialog,point,2,new PointerPointProperties(RawInputModifiers.None,erase?PointerUpdateKind.RightButtonReleased:PointerUpdateKind.LeftButtonReleased),KeyModifiers.None,erase?MouseButton.Right:MouseButton.Left));
            }
            Click(0,0);Click(1,0);Click(1,1);Click(1,1,true);
            Find<Button>("TileMapUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CaptureTestWindow(dialog,"tile-map-auto-terrain");
            Find<Button>("TileMapSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||await opened is not {} saved||saved.Cells.Count!=3||
                Mask(saved.Cells.Single(c=>c.X==0&&c.Y==0))!=2||Mask(saved.Cells.Single(c=>c.X==1&&c.Y==0))!=12||
                Mask(saved.Cells.Single(c=>c.X==1&&c.Y==1))!=1)throw new Exception("Terrain dialog paint/erase/undo");
        }
        finally{if(dialog.IsVisible)dialog.Close(null);await opened;}
    }

    /// <summary>All sixteen example atlas arms meet at the edges; the visible action creates a unique selected project asset.</summary>
    private async Task VerifyTerrainExampleAsync(DirectoryInfo root)
    {
        string directory=Directory.CreateDirectory(Path.Combine(root.FullName,"TerrainExample")).FullName;
        Directory.CreateDirectory(Path.Combine(directory,"Assets","Sprites"));
        using(var bytes=TileTerrainExample.Encode())
        using(var image=SKBitmap.Decode(bytes))
        {
            if(image.Width!=192||image.Height!=192)throw new Exception("Example terrain dimensions");
            for(int mask=0;mask<16;mask++)
            {
                int x=mask%4*48,y=mask/4*48;
                foreach(var (dx,dy,flag) in new[]{(24,0,1),(47,24,2),(24,47,4),(0,24,8)})
                    if((image.GetPixel(x+dx,y+dy).Alpha!=0)!=((mask&flag)!=0))
                        throw new Exception("Example terrain edge mask mismatch");
                if(image.GetPixel(x+24,y+24).Alpha!=255)throw new Exception("Example terrain missing center");
            }
        }
        var original=TileTerrainExample.Create(directory);
        var originalBytes=File.ReadAllBytes(Path.Combine(directory,original));
        var dialog=new TileMapEditorWindow(SceneTileMap.Empty,directory,[original]);
        var opened=dialog.ShowDialog<SceneTileMap?>(this);
        try
        {
            await Task.Delay(150);
            T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            var button=Find<Button>("TileTerrainExample");
            if(button.IsVisible)throw new Exception("Terrain sample action shown in ordinary brush mode");
            Find<ComboBox>("TileMapPaintMode").SelectedIndex=(int)TileMapPaintMode.AutoTerrain;
            if(!button.IsVisible)throw new Exception("Terrain sample action hidden");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(dialog.LastImportedAsset is not {} added||added==original||ProjectSpritePath.Resolve(directory,added) is null||
                !File.ReadAllBytes(Path.Combine(directory,original)).SequenceEqual(originalBytes)||
                Find<Button>("TileMapUndo").IsEnabled||Find<ComboBox>("TileMapAsset").Items.Count!=2||
                Find<ComboBox>("TileMapAsset").SelectedItem?.ToString()!=Path.GetFileName(added))
                throw new Exception("Example terrain import did not safely create/select unique asset");
            var surface=Find<Control>("TileMapSurface");var pointer=new Pointer(75,PointerType.Mouse,true);
            var point=surface.TranslatePoint(new Point(12.5*TileMapEditorWindow.PixelCell,9.5*TileMapEditorWindow.PixelCell),dialog)??throw new Exception("Terrain sample layout");
            surface.RaiseEvent(new PointerPressedEventArgs(surface,pointer,dialog,point,1,new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.None,1));
            surface.RaiseEvent(new PointerReleasedEventArgs(surface,pointer,dialog,point,2,new PointerPointProperties(RawInputModifiers.None,PointerUpdateKind.LeftButtonReleased),KeyModifiers.None,MouseButton.Left));
            Find<Button>("TileMapSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||await opened is not {} saved||saved.Cells.Count!=1||
                !saved.Cells[0].AutoTerrain||saved.Cells[0].AssetPath!=added||
                saved.InvalidRegionAssets(directory).Any())throw new Exception("Generated sample terrain not painted/exportable");
        }
        finally{if(dialog.IsVisible)dialog.Close(null);await opened;}
    }

    /// <summary>Use the actual ready-surface chooser, keep cancellation read-only, paint two exact crops from one atlas.</summary>
    private async Task VerifyReadyTerrainBrushAsync(DirectoryInfo root)
    {
        string directory=Directory.CreateDirectory(Path.Combine(root.FullName,"ReadyTerrainBrush")).FullName;
        string folder=Directory.CreateDirectory(Path.Combine(directory,"Assets","Sprites")).FullName;
        var dialog=new TileMapEditorWindow(SceneTileMap.Empty,directory,[]);
        var opened=dialog.ShowDialog<SceneTileMap?>(this);
        try
        {
            async Task Until(Func<bool> done,string error)
            {for(int i=0;i<250&&!done();i++)await Task.Delay(20);if(!done())throw new Exception(error);}
            T Find<T>(Window w,string name) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            await Until(()=>dialog.GetVisualDescendants().OfType<Button>().Any(b=>b.Name=="TileReadyTerrain"&&b.IsVisible),"Ready terrain button unavailable.");
            var ready=Find<Button>(dialog,"TileReadyTerrain");
            async Task<PrototypeSpriteGalleryWindow> Open()
            {
                ready.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>dialog.OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().Any(w=>w.IsVisible),"Ready terrain did not open.");
                return dialog.OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().Single(w=>w.IsVisible);
            }
            var gallery=await Open();
            await Until(()=>Find<ListBox>(gallery,"PrototypeGalleryList").Items.Count==12,"Ready terrain picker should have exactly twelve tiles.");
            Find<Button>(gallery,"PrototypeGalleryCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>!gallery.IsVisible,"Ready terrain did not cancel.");
            if(Directory.GetFiles(folder).Length!=0||dialog.LastImportedAsset is not null||Find<Button>(dialog,"TileMapUndo").IsEnabled)
                throw new Exception("Cancelling ready terrain changed files or map history.");
            async Task Choose(string name)
            {
                var picker=await Open();
                Find<TextBox>(picker,"PrototypeGallerySearch").Text=name;
                await Until(()=>Find<ListBox>(picker,"PrototypeGalleryList").Items.Count==1&&Find<Button>(picker,"PrototypeGalleryImport").IsEnabled,"Ready terrain search unavailable.");
                Find<Button>(picker,"PrototypeGalleryImport").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>!picker.IsVisible&&dialog.LastImportedAsset is not null&&
                    Find<TextBlock>(dialog,"TileMapStatus").Text==EditorLocalization.Format("TileReadyTerrainSelected",EditorLocalization.Get("PrototypeName"+name)),
                    "Ready terrain not selected.");
            }
            var layer=Find<ComboBox>(dialog,"TileMapVisualLayer");
            layer.SelectedIndex=2;
            await Choose("TerrainWater");
            string atlas=dialog.LastImportedAsset!;
            using var png=PrototypeTerrainAsset.EncodeAtlas();
            if(Directory.GetFiles(folder).Length!=1||!File.ReadAllBytes(Path.Combine(directory,atlas)).SequenceEqual(png.ToArray())||
                Find<Button>(dialog,"TileMapUndo").IsEnabled||!Find<Button>(dialog,"TileMapNextRegion").IsEnabled||layer.SelectedIndex!=2)
                throw new Exception("Ready terrain did not select the original neutral atlas without changing the map.");
            var surface=Find<Control>(dialog,"TileMapSurface");var pointer=new Pointer(76,PointerType.Mouse,true);
            await Until(()=>surface.Bounds.Width>20,"Ready terrain map layout unavailable.");
            void Paint(int x)
            {
                var point=surface.TranslatePoint(new Point((12.5+x)*TileMapEditorWindow.PixelCell,9.5*TileMapEditorWindow.PixelCell),dialog)??throw new Exception("Ready terrain brush layout");
                surface.RaiseEvent(new PointerPressedEventArgs(surface,pointer,dialog,point,1,new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.None,1));
                surface.RaiseEvent(new PointerReleasedEventArgs(surface,pointer,dialog,point,2,new PointerPointProperties(RawInputModifiers.None,PointerUpdateKind.LeftButtonReleased),KeyModifiers.None,MouseButton.Left));
            }
            Paint(0);
            await Choose("TerrainBrick");
            if(dialog.LastImportedAsset!=atlas||Directory.GetFiles(folder).Length!=1)throw new Exception("Identical terrain atlas was duplicated.");
            Paint(1);
            // The same chooser in AutoTerrain mode creates a material-specific sixteen-variant atlas.
            Find<ComboBox>(dialog,"TileMapPaintMode").SelectedIndex=(int)TileMapPaintMode.AutoTerrain;
            await Choose("TerrainGrass");
            string connected=dialog.LastImportedAsset!;
            using var connectedPng=PrototypeTerrainAsset.EncodeConnected(PrototypeShape.TerrainGrass);
            using var connectedImage=SKBitmap.Decode(connectedPng);
            if(connected==atlas||Directory.GetFiles(folder).Length!=2||
                !File.ReadAllBytes(Path.Combine(directory,connected)).SequenceEqual(connectedPng.ToArray())||
                connectedImage.Width!=256||connectedImage.Height!=256)
                throw new Exception("Connected surface atlas did not use independent original artwork.");
            using(var previewBytes=PrototypeTerrainAsset.EncodeConnectedPreview(PrototypeShape.TerrainGrass))
            using(var previewImage=SKBitmap.Decode(previewBytes))
                for(int y=0;y<64;y++)for(int x=0;x<64;x++)
                    if(previewImage.GetPixel(x,y)!=connectedImage.GetPixel(192+x,192+y))
                        throw new Exception("Connected gallery preview does not match the actual intersection.");
            // Every arm meeting a neighbor must have precisely the same alpha profile.
            for(int mask=0;mask<16;mask++)
            {
                int x=mask%4*64,y=mask/4*64;
                for(int offset=0;offset<64;offset++)
                {
                    bool span=offset>=10&&offset<54;
                    foreach(var (dx,dy,flag) in new[]{(offset,0,1),(63,offset,2),(offset,63,4),(0,offset,8)})
                        if((connectedImage.GetPixel(x+dx,y+dy).Alpha==255)!=(span&&(mask&flag)!=0))
                            throw new Exception("Connected surface cardinal border mismatch.");
                }
            }
            Paint(2);Paint(3);
            await Choose("TerrainGrass");
            if(dialog.LastImportedAsset!=connected||Directory.GetFiles(folder).Length!=2)
                throw new Exception("Identical connected surface atlas was duplicated.");
            var studioDivider=Find<Control>(dialog,"StudioTileDivider");
            var studioInspector=Find<ScrollViewer>(dialog,"StudioTileInspectorScroll");
            Find<Button>(dialog,"StudioTileFocus").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(studioDivider.IsVisible||studioInspector.IsVisible)throw new Exception("Tile Studio focus");
            Find<Button>(dialog,"StudioTileFocus").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(80);
            if(!studioDivider.IsVisible||!studioInspector.IsVisible||!Find<Button>(dialog,"TileMapSave").Classes.Contains("primary")||
                !Find<Button>(dialog,"TileMapUndo").IsEnabled)
                throw new Exception("Tile Studio layout restoration changed the draft");
            CaptureTestWindow(dialog,"studio-tile-map");
            Find<Button>(dialog,"TileMapSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||await opened is not {} saved||saved.Cells.Count!=4||
                saved.Cells.Any(c=>c.Layer!=2)||saved.InvalidRegionAssets(directory).Any())
                throw new Exception("Ready terrain brushes did not save four valid cells.");
            var water=saved.Cells.Single(c=>c.X==0);var brick=saved.Cells.Single(c=>c.X==1);
            var east=saved.Cells.Single(c=>c.X==2);var west=saved.Cells.Single(c=>c.X==3);
            if(water.AutoTerrain||water.AssetPath!=atlas||water.Region!=PrototypeTerrainAsset.Region(PrototypeShape.TerrainWater)||
                brick.AutoTerrain||brick.AssetPath!=atlas||brick.Region!=PrototypeTerrainAsset.Region(PrototypeShape.TerrainBrick)||
                !east.AutoTerrain||east.AssetPath!=connected||east.Region!=new TileSourceRect(128,0,64,64)||
                !west.AutoTerrain||west.AssetPath!=connected||west.Region!=new TileSourceRect(0,128,64,64))
                throw new Exception("Ready terrain brushes did not paint independent exact crops and connected variants.");
            // A user-modified file must not be overwritten or mistaken for the original atlas.
            string full=Path.Combine(directory,atlas);File.WriteAllBytes(full,new byte[]{1,2,3});
            string replacement=PrototypeTerrainAsset.FindOrCreateAtlas(directory,[atlas]);
            if(replacement==atlas||!File.ReadAllBytes(full).SequenceEqual(new byte[]{1,2,3})||!File.ReadAllBytes(Path.Combine(directory,replacement)).SequenceEqual(png.ToArray()))
                throw new Exception("Modified atlas was overwritten or reused.");
        }
        finally{if(dialog.IsVisible)dialog.Close(null);await opened;}
    }

    /// <summary>Route mode is read-only, sees solid tiles in every layer and respects the displayed page boundary.</summary>
    private async Task VerifyTileRoutePreviewAsync(DirectoryInfo root)
    {
        await VerifyTileStampLibraryAsync(root);
        await VerifyTileRegionMoveAsync(root);
        string directory=Directory.CreateDirectory(Path.Combine(root.FullName,"TileRoutePreview")).FullName;
        const string tile="Assets/Sprites/route-wall.png";
        var cells=Enumerable.Range(-9,18).Where(y=>y!=1).Select(y=>new TileCell(0,y,tile,true,2)).ToArray();
        var map=new SceneTileMap(32,cells);
        var dialog=new TileMapEditorWindow(map,directory,[]);
        var opened=dialog.ShowDialog<SceneTileMap?>(this);
        try
        {
            await Task.Delay(150);
            T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            var surface=Find<Control>("TileMapSurface");
            var mode=Find<ComboBox>("TileMapPaintMode");
            var status=Find<TextBlock>("TileMapStatus");
            var pointer=new Pointer(71,PointerType.Mouse,true);
            void ClickCell(int x,int y,bool reset=false)
            {
                var point=surface.TranslatePoint(new Point((x+12+.5)*TileMapEditorWindow.PixelCell,(y+9+.5)*TileMapEditorWindow.PixelCell),dialog)??throw new Exception("Route layout");
                var held=reset?RawInputModifiers.RightMouseButton:RawInputModifiers.LeftMouseButton;
                var down=reset?PointerUpdateKind.RightButtonPressed:PointerUpdateKind.LeftButtonPressed;
                var up=reset?PointerUpdateKind.RightButtonReleased:PointerUpdateKind.LeftButtonReleased;
                surface.RaiseEvent(new PointerPressedEventArgs(surface,pointer,dialog,point,1,new PointerPointProperties(held,down),KeyModifiers.None,1));
                surface.RaiseEvent(new PointerReleasedEventArgs(surface,pointer,dialog,point,2,new PointerPointProperties(RawInputModifiers.None,up),KeyModifiers.None,reset?MouseButton.Right:MouseButton.Left));
            }
            Find<CheckBox>("TileMapOtherLayers").IsChecked=false;
            mode.SelectedIndex=(int)TileMapPaintMode.Route;
            ClickCell(-1,0);if(!(status.Text??"").Contains(EditorLocalization.Get("TileRouteChooseGoal")))throw new Exception("Route start selection");
            ClickCell(1,0);if(!(status.Text??"").Contains(EditorLocalization.Format("TileRouteFound",4)))throw new Exception("Route did not detour through gap in hidden layer");
            CaptureTestWindow(dialog,"tile-map-route-preview");
            ClickCell(-1,0);ClickCell(0,0);if(!(status.Text??"").Contains(EditorLocalization.Get("TileRouteBlockedGoal")))throw new Exception("Route ignored solid goal");
            ClickCell(0,0);if(!(status.Text??"").Contains(EditorLocalization.Get("TileRouteBlockedStart")))throw new Exception("Route ignored solid start");
            ClickCell(0,0,true);if(!(status.Text??"").Contains(EditorLocalization.Get("TileRouteHint")))throw new Exception("Route reset");
            // Changing page or editing mode clears the transient route, and route clicks never enter history.
            ClickCell(-1,0);ClickCell(1,0);
            mode.SelectedIndex=(int)TileMapPaintMode.Brush;mode.SelectedIndex=(int)TileMapPaintMode.Route;
            if(!(status.Text??"").Contains(EditorLocalization.Get("TileRouteHint"))||Find<Button>("TileMapUndo").IsEnabled)
                throw new Exception("Route changed tile history or retained route across modes");
            Find<Button>("TileMapSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||await opened is not {} saved||!saved.Cells.SequenceEqual(map.Cells))
                throw new Exception("Route preview changed saved map");
        }
        finally{if(dialog.IsVisible)dialog.Close(null);await opened;}
        var sealedMap=new SceneTileMap(32,cells.Append(new TileCell(0,1,tile,true,2)));
        var second=new TileMapEditorWindow(sealedMap,directory,[]);
        var secondOpened=second.ShowDialog<SceneTileMap?>(this);
        try
        {
            await Task.Delay(100);
            var mode=second.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="TileMapPaintMode");mode.SelectedIndex=(int)TileMapPaintMode.Route;
            var surface=second.GetVisualDescendants().OfType<Control>().Single(c=>c.Name=="TileMapSurface");
            var pointer=new Pointer(72,PointerType.Mouse,true);
            foreach(int x in new[]{-1,1})
            {
                var point=surface.TranslatePoint(new Point((x+12+.5)*TileMapEditorWindow.PixelCell,9.5*TileMapEditorWindow.PixelCell),second)!.Value;
                surface.RaiseEvent(new PointerPressedEventArgs(surface,pointer,second,point,1,new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.None,1));
            }
            if(!(second.GetVisualDescendants().OfType<TextBlock>().Single(c=>c.Name=="TileMapStatus").Text??"").Contains(EditorLocalization.Get("TileRouteUnreachable")))
                throw new Exception("Tile route escaped sealed page");
        }
        finally{second.Close(null);await secondOpened;}
    }

    /// <summary>Exercise signed chunks, atomic editing and real modal paint/erase/save before Adventure preview/export.</summary>
    private async Task VerifyTileMapAuthoringAsync(ForgeProjectManifest project)
    {
        const string tile = "Assets/Sprites/tile-only.png", alternate = "Assets/Sprites/beacon.png", foreground = "Assets/Sprites/foreground-only.png", atlasPath="Assets/Sprites/tile-atlas.png",brushOnly="Assets/Sprites/brush-only.png";
        var scene = _currentScene ?? throw new Exception("TileMap test scene missing");
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        File.Copy(Path.Combine(directory,"Assets/Sprites/crystal.png"), Path.Combine(directory,tile));
        File.Copy(Path.Combine(directory,alternate),Path.Combine(directory,foreground));
        File.Copy(Path.Combine(directory,alternate),Path.Combine(directory,brushOnly));
        // A tiny original four-colour atlas makes region extraction verifiable without external assets.
        var atlasColors=new[]{SKColors.Red,SKColors.Lime,SKColors.Blue,SKColors.Gold};
        using(var atlasBitmap=new SKBitmap(8,4,SKColorType.Rgba8888,SKAlphaType.Premul))
        {
            using var atlasCanvas=new SKCanvas(atlasBitmap);
            using var paint=new SKPaint{IsAntialias=false};
            for(int i=0;i<4;i++){paint.Color=atlasColors[i];atlasCanvas.DrawRect(i%2*4,i/2*2,4,2,paint);}
            atlasCanvas.Flush();
            using var png=atlasBitmap.Encode(SKEncodedImageFormat.Png,100);
            using var file=File.Create(Path.Combine(directory,atlasPath));png.SaveTo(file);
        }
        byte[] sourceAtlas=File.ReadAllBytes(Path.Combine(directory,atlasPath));
        RefreshSpriteAssets();

        static void Reject(Action action)
        {
            try { action(); throw new Exception("Invalid tile map accepted"); }
            catch (InvalidDataException) { }
        }
        VerifyTileBrushStore(directory,atlasPath);
        VerifyAdaptiveTileVisibility();
        var sparse = new SceneTileMap(32,[new(-17,-16,tile),new(-16,-16,alternate),new(0,0,tile),new(23,24,tile)]);
        if (SceneTileMap.ChunkOf(-17)!=-2||SceneTileMap.ChunkOf(-16)!=-1||SceneTileMap.ChunkOf(-1)!=-1||
            SceneTileMap.ChunkOf(0)!=0||SceneTileMap.ChunkOf(16)!=1||
            sparse.Visible(new Rect(-550,-530,20,30)).Single().X!=-17||
            sparse.Visible(new Rect(-100000,-100000,100,100)).Any()||
            sparse.Visible(new Rect(-1000,-1000,2000,2000)).Count()!=4)
            throw new Exception("Signed chunk or culling geometry");
        var overviewDraft=new TileMapDraft(new SceneTileMap(32,[new(-17,-16,tile,true),
            new(-17,-16,alternate,Layer:2),new(23,24,tile)]));
        var overview=overviewDraft.Overview();
        var negative=overview.Single(chunk=>chunk.X==-2&&chunk.Y==-1);
        if(overview.Length!=2||negative.Count(-1)!=2||negative.Count(2)!=1||negative.Solid(-1)!=1||
            negative.Solid(2)!=0||TileMapOverviewPlan.Rows(overview,2).Single().Chunk!=negative||
            negative.ViewOrigin!=(-36,-17)||overviewDraft.Revision!=0||overviewDraft.CanUndo)
            throw new Exception("Tile overview signed chunks, layer counts or history changed.");
        overviewDraft.Apply(new[]{(24,24)},tile,32,false,2);
        if(TileMapOverviewPlan.Rows(overviewDraft.Overview(),2).Length!=2)
            throw new Exception("Tile overview did not include unsaved edits.");
        overviewDraft.Undo(false);
        if(TileMapOverviewPlan.Rows(overviewDraft.Overview(),2).Length!=1)
            throw new Exception("Tile overview did not reflect Undo.");
        // Layer transfer: signed visible scope, conflicts, exact copy/move and one-step history.
        var transferMap=new SceneTileMap(32,[new(-17,-16,tile,true,Layer:0),
            new(-17,-16,alternate,Layer:2),new(-16,-16,alternate,Layer:0),
            new(30,30,tile,Layer:0),new(-15,-16,tile,Layer:2)]);
        var transferDraft=new TileMapDraft(transferMap);
        var transferRequest=new TileLayerRequest(0,2,false,false,false,-18,-17,32,transferDraft.Revision);
        var blockedTransfer=transferDraft.ReviewLayer(transferRequest);
        if(blockedTransfer.CanApply||blockedTransfer.Conflicts.Length!=1||blockedTransfer.SourceCount!=2||
            transferDraft.CanUndo||transferDraft.Revision!=0)
            throw new Exception("Tile layer conflict review mutated draft");
        var copyTransfer=transferDraft.ReviewLayer(transferRequest with{Overwrite=true});
        if(!copyTransfer.CanApply||!transferDraft.TransferLayer(copyTransfer)||
            transferDraft.ValueAt((-17,-16),2)!=new TileCell(-17,-16,tile,true,Layer:2)||
            transferDraft.ValueAt((-17,-16),0) is null||transferDraft.ValueAt((30,30),2) is not null||
            transferDraft.ValueAt((-15,-16),2) is null)
            throw new Exception("Tile layer copy changed source, outside region or destination holes");
        Reject(()=>transferDraft.TransferLayer(copyTransfer));
        transferDraft.Undo(false);
        if(!transferDraft.Finish(32).Cells.SequenceEqual(transferMap.Cells)||transferDraft.CanUndo)
            throw new Exception("Tile layer transfer Undo");
        var moveTransfer=transferDraft.ReviewLayer(transferRequest with{Move=true,WholeMap=true,Overwrite=true,Revision=transferDraft.Revision});
        if(!moveTransfer.CanApply||moveTransfer.Removed!=3||!transferDraft.TransferLayer(moveTransfer)||
            transferDraft.Finish(32).Cells.Any(c=>c.Layer==0)||transferDraft.ValueAt((30,30),2) is null)
            throw new Exception("Tile layer whole-map move");
        transferDraft.Undo(false);
        if(!transferDraft.Finish(32).Cells.SequenceEqual(transferMap.Cells))throw new Exception("Tile layer move exact Undo");
        var swapCrop=new TileSourceRect(1,1,2,2);
        var replacementMap=new SceneTileMap(32,[new(-17,-16,atlasPath,true,0,swapCrop,new TileOrientation(1,true,false)),
            new(-17,-16,atlasPath,false,2,swapCrop),new(30,30,atlasPath),new(-16,-16,alternate)]);
        var replacementDraft=new TileMapDraft(replacementMap);
        var usage=replacementDraft.AssetUsage(-1,false,-18,-17).Single(a=>a.Path==atlasPath);
        if(usage.Count!=2||usage.Solid!=1||usage.Regions!=2||replacementDraft.CanUndo)
            throw new Exception("Tile texture usage scope or history");
        var replacementTarget=new TileStampAssetRevision(alternate,"test",new PixelSize(2,2));
        var replacementRequest=new TileReplaceRequest(atlasPath,replacementTarget,0,false,-18,-17,32,0);
        var incompatible=replacementDraft.ReviewReplacement(replacementRequest);
        if(incompatible.CanApply||incompatible.Invalid!=1||replacementDraft.CanUndo)
            throw new Exception("Incompatible atlas accepted");
        var compatible=replacementDraft.ReviewReplacement(replacementRequest with{Target=replacementTarget with{Size=new PixelSize(8,4)}});
        if(!compatible.CanApply||!replacementDraft.ReplaceAsset(compatible)||
            replacementDraft.ValueAt((-17,-16),0)!=(replacementMap.Cells.Single(c=>c.Layer==0&&c.X==-17) with{AssetPath=alternate})||
            replacementDraft.ValueAt((-17,-16),2)?.AssetPath!=atlasPath||replacementDraft.ValueAt((30,30))?.AssetPath!=atlasPath)
            throw new Exception("Texture replacement lost crop/orientation, changed other layer or left page");
        Reject(()=>replacementDraft.ReplaceAsset(compatible));
        replacementDraft.Undo(false);
        if(!replacementDraft.Finish(32).Cells.SequenceEqual(replacementMap.Cells)||replacementDraft.CanUndo)
            throw new Exception("Texture replacement exact Undo");
        foreach(int percent in TileMapEditorWindow.ZoomLevels)
        {
            double px=TileMapEditorWindow.PixelCell*percent/100.0;
            if(TileMapEditorWindow.CellAt(new Point(0,0),(-18,-17),px)!=(-18,-17)||
                TileMapEditorWindow.CellAt(new Point(px*3+.1,px*4+.1),(-18,-17),px)!=(-15,-13)||
                TileMapEditorWindow.CellAt(new Point(TileMapEditorWindow.Columns*px,0),(-18,-17),px) is not null||
                TileMapEditorWindow.CellAt(new Point(-.1,0),(-18,-17),px) is not null)
                throw new Exception("Zoom changed the addressed signed tile or boundary");
        }
        var collisionEditMap=new SceneTileMap(32,[new(-17,-16,tile,true,Layer:0),
            new(-17,-16,tile,true,Layer:2),new(-16,-16,alternate,false),new(30,30,tile,true)]);
        var collisionEditDraft=new TileMapDraft(collisionEditMap);
        var collisionRequest=new TileCollisionRequest(0,false,tile,1,-18,-17,32,0);
        var cleared=collisionEditDraft.ReviewCollisionEdit(collisionRequest);
        if(!cleared.CanApply||cleared.Matched!=1||cleared.Changed!=1||cleared.SolidTiles!=2||cleared.SolidCells!=2||
            !collisionEditDraft.EditCollision(cleared)||!collisionEditDraft.Finish(32).IsSolidCell(-17,-16)||
            collisionEditDraft.ValueAt((-17,-16),0)?.Solid!=false||collisionEditDraft.ValueAt((30,30),0)?.Solid!=true)
            throw new Exception("Collision edit scope or layer union");
        Reject(()=>collisionEditDraft.EditCollision(cleared));
        collisionEditDraft.Undo(false);
        if(!collisionEditDraft.Finish(32).Cells.SequenceEqual(collisionEditMap.Cells)||collisionEditDraft.CanUndo)
            throw new Exception("Collision flags exact Undo");
        var setCollision=collisionEditDraft.ReviewCollisionEdit(collisionRequest with
            {Asset=null,Mode=0,Layer=-1,Whole=true,Revision=collisionEditDraft.Revision});
        if(!setCollision.CanApply||setCollision.Changed!=1||setCollision.SolidCells!=3||setCollision.Rectangles!=2||
            !collisionEditDraft.EditCollision(setCollision)||collisionEditDraft.ValueAt((-16,-16))?.Solid!=true)
            throw new Exception("Collision rectangle preview or whole scene edit");
        var orientationMap=new SceneTileMap(32,[new(-17,-16,atlasPath,true,Layer:0,Region:new TileSourceRect(0,0,4,2),Orientation:new(3,true,false)),
            new(-17,-16,atlasPath,false,Layer:2),new(-16,-16,alternate,Orientation:new(2,false,true)),new(30,30,atlasPath),
            new(-10,-10,atlasPath,Region:new TileSourceRect(0,0,16,16),AutoTerrain:true)]);
        var bulkOrientationDraft=new TileMapDraft(orientationMap);
        var snapshot=bulkOrientationDraft.FindSnapshot();
        if(TileMapFindPlan.Find(snapshot,-1,0,atlasPath,"-17, -16").Length!=2||
            !TileMapFindPlan.Find(snapshot,2,2,atlasPath,"").SequenceEqual(snapshot.Where(c=>c.Layer==2))||
            TileMapFindPlan.Find(snapshot,-1,3,null,"").Single().X!=-10||
            TileMapFindPlan.Find(snapshot,-1,4,atlasPath,"").Length!=2||bulkOrientationDraft.Revision!=0||bulkOrientationDraft.CanUndo)
            throw new Exception("Tile finder signed coordinate, layer, asset, terrain or read-only scope.");
        var orientationRequest=new TileOrientationRequest(0,false,atlasPath,TileOrientationOperation.Clockwise,default,-18,-17,32,0);
        var turn=bulkOrientationDraft.ReviewOrientation(orientationRequest);
        if(!turn.CanApply||turn.Matched!=2||turn.Skipped!=1||turn.Changes.Length!=1||
            turn.Changes[0].After!=(turn.Changes[0].Before with{Orientation=new(0,true,false)})||
            !bulkOrientationDraft.EditOrientation(turn)||bulkOrientationDraft.ValueAt((-17,-16),2)?.Orientation!=default(TileOrientation)||
            bulkOrientationDraft.ValueAt((30,30))?.Orientation!=default(TileOrientation)||
            !bulkOrientationDraft.Finish(32).IsSolidCell(-17,-16))
            throw new Exception("Tile orientation scope, crop, reflection, collision or automatic terrain.");
        Reject(()=>bulkOrientationDraft.EditOrientation(turn));
        bulkOrientationDraft.Undo(false);
        if(!bulkOrientationDraft.Finish(32).Cells.SequenceEqual(orientationMap.Cells)||bulkOrientationDraft.CanUndo)
            throw new Exception("Tile orientation exact Undo");
        var brushOrientation=new TileOrientation(2,false,true);
        var wholeOrientation=bulkOrientationDraft.ReviewOrientation(orientationRequest with{Layer=-1,Whole=true,
            Operation=TileOrientationOperation.Brush,Brush=brushOrientation,Revision=bulkOrientationDraft.Revision});
        if(wholeOrientation.Changes.Length!=3||wholeOrientation.Skipped!=1||!bulkOrientationDraft.EditOrientation(wholeOrientation)||
            bulkOrientationDraft.ValueAt((-17,-16),2)?.Orientation!=brushOrientation||bulkOrientationDraft.ValueAt((30,30))?.Orientation!=brushOrientation||
            bulkOrientationDraft.ValueAt((-10,-10))?.Orientation!=default(TileOrientation))
            throw new Exception("Whole map orientation or automatic terrain protection.");
        Reject(()=>new SceneTileMap(32,[new(0,0,tile),new(0,0,alternate)]));
        Reject(()=>new SceneTileMap(32,[new(313,0,tile)]));
        Reject(()=>new SceneTileMap(2,[]));
        Reject(()=>new SceneTileMap(32,[new(0,0,"Assets/Sprites/../bad.png")]));
        Reject(()=>SceneTileMap.Read(scene with { Settings = new() {
            [SceneTileMap.Key]=JsonSerializer.SerializeToElement(new { Version=99, CellSize=32, Cells=Array.Empty<TileCell>() }) } }));
        var crop=new TileSourceRect(4,0,4,2);
        var otherCrop=new TileSourceRect(0,0,4,2);
        var atlasMap=new SceneTileMap(32,[new(0,0,atlasPath,Region:crop),new(1,0,atlasPath,Region:otherCrop)]);
        var regionRaw=(JsonElement)atlasMap.Write(scene).Settings![SceneTileMap.Key]!;
        if(!atlasMap.HasRegions||atlasMap.Assets.Single()!=atlasPath||regionRaw.GetProperty("Version").GetInt32()!=5||
            !SceneTileMap.Read(scene with {Settings=new(){[SceneTileMap.Key]=regionRaw.Clone()}}).Cells.SequenceEqual(atlasMap.Cells))
            throw new Exception("Atlas region v5 identity and round trip");
        Reject(()=>SceneTileMap.Read(scene with {Settings=new(){[SceneTileMap.Key]=JsonSerializer.SerializeToElement(
            new {Version=4,CellSize=32,Cells=atlasMap.Cells,CollisionLayer=1,CollisionMask=255})}}));
        Reject(()=>new SceneTileMap(32,[new(0,0,atlasPath,Region:new TileSourceRect(int.MaxValue,0,10,1))]));
        Reject(()=>SceneTileMap.ValidateAssets(directory,new SceneTileMap(32,[new(0,0,atlasPath,Region:new TileSourceRect(7,0,2,2))]).Write(scene)));
        SceneTileMap.ValidateAssets(directory,atlasMap.Write(scene));
        var uv=ForgeSpriteRegionDraw.Create(default,crop,new PixelSize(8,4));
        var single=ForgeSpriteRegionDraw.Create(default,new TileSourceRect(2,1,1,1),new PixelSize(8,4));
        if(System.Runtime.InteropServices.Marshal.SizeOf<ForgeSpriteRegionDraw>()!=56||
            System.Runtime.InteropServices.Marshal.OffsetOf<ForgeSpriteRegionDraw>("U0").ToInt32()!=40||
            uv.U0!=4.5f/8||uv.U1!=7.5f/8||uv.V0!=.5f/4||uv.V1!=1.5f/4||
            single.U0!=single.U1||single.V0!=single.V1)
            throw new Exception("Atlas UV ABI layout or texel centres");
        // Verify actual Avalonia raster output, not merely the region arithmetic.
        using(var image=new Avalonia.Media.Imaging.Bitmap(Path.Combine(directory,atlasPath)))
        {
            var canvas=new TileMapCanvas(atlasMap,new Point(16,0),1,_=>image);
            canvas.Measure(new Size(64,32));canvas.Arrange(new Rect(0,0,64,32));
            using var raster=new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(64,32));
            raster.Render(canvas);
            using var png=new MemoryStream();raster.Save(png,new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            using var pixels=SKBitmap.Decode(png.ToArray());
            if(pixels.GetPixel(16,16)!=SKColors.Lime||pixels.GetPixel(48,16)!=SKColors.Red)
                throw new Exception("Atlas Avalonia source-region raster pixels");
            canvas.SetView(new Point(48,0),1);
            using var movedRaster=new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(64,32));
            movedRaster.Render(canvas);
            using var movedPng=new MemoryStream();movedRaster.Save(movedPng,new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            using var movedPixels=SKBitmap.Decode(movedPng.ToArray());
            if(movedPixels.GetPixel(16,16)!=SKColors.Red||movedPixels.GetPixel(48,16).Alpha!=0)
                throw new Exception("Retained tile view camera update raster pixels");
        }
        if(!crop.TryGetGrid(new PixelSize(8,4),out var grid)||grid!=(2,2,1,0)||
            crop.Step(new PixelSize(8,4),1)!=new TileSourceRect(0,2,4,2)||
            otherCrop.Step(new PixelSize(8,4),-1)!=new TileSourceRect(4,2,4,2)||
            new TileSourceRect(1,0,4,2).TryGetGrid(new PixelSize(8,4),out _))
            throw new Exception("Atlas aligned grid and cyclic brush");
        var orientation=new TileOrientation(1,true,false);
        var orientedMap=new SceneTileMap(32,[new(0,0,atlasPath,Orientation:orientation),new(1,0,atlasPath)]);
        var orientedRaw=(JsonElement)orientedMap.Write(scene).Settings![SceneTileMap.Key]!;
        if(!orientedMap.HasMirrored||!orientedMap.HasOrientations||orientedMap.HasRegions||
            orientedRaw.GetProperty("Version").GetInt32()!=6||
            !SceneTileMap.Read(scene with {Settings=new(){[SceneTileMap.Key]=orientedRaw.Clone()}}).Cells.SequenceEqual(orientedMap.Cells)||
            orientation.RegionFlags!=1||orientation.Degrees!=90)
            throw new Exception("Tile orientation v6 and native flags");
        Reject(()=>SceneTileMap.Read(scene with {Settings=new(){[SceneTileMap.Key]=JsonSerializer.SerializeToElement(
            new {Version=5,CellSize=32,Cells=orientedMap.Cells,CollisionLayer=1,CollisionMask=255})}}));
        Reject(()=>new SceneTileMap(32,[new(0,0,atlasPath,Orientation:new TileOrientation(4,false,false))]));
        // Full image, mirrored around local X then clockwise rotation, exactly four quadrant colours.
        using(var image=new Avalonia.Media.Imaging.Bitmap(Path.Combine(directory,atlasPath)))
        {
            var canvas=new TileMapCanvas(orientedMap,new Point(16,0),1,_=>image);
            canvas.Measure(new Size(64,32));canvas.Arrange(new Rect(0,0,64,32));
            using var raster=new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(64,32));
            raster.Render(canvas);
            using var png=new MemoryStream();raster.Save(png,new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            using var pixels=SKBitmap.Decode(png.ToArray());
            if(pixels.GetPixel(8,8)!=SKColors.Gold||pixels.GetPixel(24,8)!=SKColors.Lime||
                pixels.GetPixel(8,24)!=SKColors.Blue||pixels.GetPixel(24,24)!=SKColors.Red||
                pixels.GetPixel(40,8)!=SKColors.Red)
                throw new Exception("Tile mirrored clockwise raster pixels");
        }
        var orientationDraft=new TileMapDraft(orientedMap);
        var orientationFlood=new TileMapPaintStroke(TileMapPaintMode.Flood,(-12,-9),orientationDraft,0);
        orientationFlood.Extend((0,0));
        if(!orientationFlood.Cells.SequenceEqual([(0,0)])) throw new Exception("Flood crossed differently oriented cells");
        orientationDraft.Apply([(0,0)],atlasPath,32,orientation:default);orientationDraft.Undo(false);
        if(orientationDraft.ValueAt((0,0))?.Orientation!=orientation) throw new Exception("Tile orientation history");
        var regionDraft=new TileMapDraft(atlasMap);
        var regionFlood=new TileMapPaintStroke(TileMapPaintMode.Flood,(-12,-9),regionDraft,0);
        regionFlood.Extend((0,0));
        if(!regionFlood.Cells.SequenceEqual([(0,0)])) throw new Exception("Atlas flood crossed different crop");
        regionDraft.Apply([(0,0)],atlasPath,32,region:otherCrop);regionDraft.Undo(false);
        if(regionDraft.ValueAt((0,0))?.Region!=crop) throw new Exception("Atlas region history");
        regionDraft.Undo(true);
        if(regionDraft.ValueAt((0,0))?.Region!=otherCrop) throw new Exception("Atlas region redo");
        var draft = new TileMapDraft(sparse);
        Reject(()=>draft.Apply([(0,0),(400,0)],alternate,32));
        if(draft.At((0,0))!=tile||draft.Count!=4||draft.CanUndo) throw new Exception("Rejected stroke changed draft");
        draft.Apply([(0,0),(1,0)],alternate,32);
        draft.Apply([(0,0)],null,32);
        draft.Undo(false);draft.Undo(false);
        if(draft.At((0,0))!=tile||draft.At((1,0))!=null||draft.Count!=4) throw new Exception("Tile undo");
        draft.Undo(true);draft.Undo(true);
        if(draft.At((0,0))!=null||draft.At((1,0))!=alternate) throw new Exception("Tile redo");
        // A shape is recomputed from its first point, not the sampled drag path; flood never crosses the page or layer.
        var shapeDraft=new TileMapDraft(new SceneTileMap(32,Enumerable.Range(-9,18)
            .Select(y=>new TileCell(0,y,tile,true,1)).Append(new TileCell(-1,0,alternate,true,0))));
        var line=new TileMapPaintStroke(TileMapPaintMode.Line,(-12,-9),shapeDraft,1);
        line.Extend((-3,0));line.Extend((-3,4));line.Extend((1,0));
        if(!line.Cells.SequenceEqual(Enumerable.Range(-3,5).Select(x=>(x,0)))) throw new Exception("Tile line recomputed");
        var outline=new TileMapPaintStroke(TileMapPaintMode.Outline,(-12,-9),shapeDraft,1);
        outline.Extend((2,2));outline.Extend((0,0));
        if(outline.Cells.Count!=8||outline.Cells.Contains((1,1))) throw new Exception("Tile outline");
        var rectangle=new TileMapPaintStroke(TileMapPaintMode.Rectangle,(-12,-9),shapeDraft,3);
        rectangle.Extend((11,8));rectangle.Extend((-12,-9));
        if(rectangle.Cells.Count!=432||rectangle.Cells.Distinct().Count()!=432) throw new Exception("Tile rectangle page");
        shapeDraft.Apply(rectangle.Cells,alternate,32,layer:3);
        if(shapeDraft.Count!=451||shapeDraft.At((-1,0),0)!=alternate||shapeDraft.At((0,0),1)!=tile) throw new Exception("Rectangle layering");
        shapeDraft.Undo(false);
        var flood=new TileMapPaintStroke(TileMapPaintMode.Flood,(-12,-9),shapeDraft,1);
        flood.Extend((-1,0));flood.Extend((5,0));
        if(flood.Cells.Count!=216||flood.Cells.Any(c=>c.X>=0)||!flood.Cells.Contains((-1,0)))
            throw new Exception("Bounded flood crossed wall or switched layer");
        shapeDraft.Apply(flood.Cells,alternate,32,true,1);
        if(shapeDraft.Count!=235||shapeDraft.Finish(32).CollisionRects.Count<1) throw new Exception("Flood solidity");
        shapeDraft.Undo(false);
        if(shapeDraft.Count!=19) throw new Exception("Atomic fill history");
        var full = new TileMapDraft(new SceneTileMap(8,Enumerable.Range(0,SceneTileMap.MaxCells)
            .Select(i=>new TileCell(i%128,i/128,tile))));
        Reject(()=>full.Apply([(0,0),(128,0)],alternate,8));
        if(full.At((0,0))!=tile||full.Count!=SceneTileMap.MaxCells) throw new Exception("Tile capacity was not atomic");

        // An immutable heterogeneous stamp can be repeated or pasted to a different layer; empty cells are explicit.
        var stampSource=new SceneTileMap(32,[new(-3,-2,atlasPath,true,1,crop,orientation),new(-1,-1,alternate,false,1),
            new(-2,-2,tile,true,2),new(5,5,tile,false,3),new(6,5,tile,true,3),new(5,6,tile,false,0)]);
        var stamps=new TileMapDraft(stampSource);
        var pattern=stamps.Copy((-1,-1),(-3,-2),32,1);
        if(pattern.Width!=3||pattern.Height!=2||pattern.Tiles.Count!=2||pattern.Tiles[0]!=new TileCell(0,0,atlasPath,true,0,crop,orientation)||
            pattern.Tiles[1]!=new TileCell(2,1,alternate)||stamps.CanUndo||!pattern.FitsPage((9,7),(-12,-9))||
            pattern.FitsPage((10,7),(-12,-9))) throw new Exception("Stamp rectangle, bounds, layer isolation or attributes");
        // Whole-pattern transforms preserve texture metadata and compose world mirrors after authored rotation.
        var stampTurns=pattern.Transform(TileStampTransform.Clockwise,32);
        var stampExpected=pattern.Tiles[0] with{X=1,Y=0,Orientation=orientation with{QuarterTurns=(orientation.QuarterTurns+1)%4}};
        if(stampTurns.Width!=2||stampTurns.Height!=3||!stampTurns.Tiles.Contains(stampExpected)||
            !stampTurns.Tiles.Contains(pattern.Tiles[1] with{X=0,Y=2,Orientation=new TileOrientation(1,false,false)})||
            !stampTurns.Transform(TileStampTransform.Counterclockwise,32).SamePattern(pattern)||
            !stampTurns.Transform(TileStampTransform.Clockwise,32).Transform(TileStampTransform.Clockwise,32)
                .Transform(TileStampTransform.Clockwise,32).SamePattern(pattern))
            throw new Exception("Stamp quarter-turn coordinates or exact orientation roundtrip.");
        var stampMirror=pattern.Transform(TileStampTransform.MirrorX,32);
        if(!stampMirror.Tiles.Contains(pattern.Tiles[0] with{X=2,Orientation=orientation with
                {QuarterTurns=(4-orientation.QuarterTurns)%4,FlipX=!orientation.FlipX}})||
            !stampMirror.Transform(TileStampTransform.MirrorX,32).SamePattern(pattern)||
            !pattern.Transform(TileStampTransform.MirrorY,32).Transform(TileStampTransform.MirrorY,32).SamePattern(pattern)||
            !pattern.Transform(TileStampTransform.HalfTurn,32).Transform(TileStampTransform.HalfTurn,32).SamePattern(pattern))
            throw new Exception("Stamp world-axis mirrors or half-turn.");
        var stampWide=new TileMapStamp(24,2,[new TileCell(0,0,tile)]);
        Reject(()=>stampWide.Transform(TileStampTransform.Clockwise,32));
        var compositeTurnSource=new TileMapStamp(3,2,[new TileCell(0,0,atlasPath,true,0,crop,orientation),
            new TileCell(0,0,alternate,false,3),new TileCell(2,1,tile,false,2,new TileSourceRect(0,0,16,16),AutoTerrain:true)],true);
        var compositeTurn=compositeTurnSource.Transform(TileStampTransform.Clockwise,32);
        if(!compositeTurn.AllLayers||compositeTurn.Tiles.Count!=3||compositeTurn.Tiles.Count(c=>c.X==1&&c.Y==0)!=2||
            compositeTurn.Tiles.Single(c=>c.AutoTerrain)!=(compositeTurnSource.Tiles[2] with{X=0,Y=2}))
            throw new Exception("Stamp composite layer identity or auto terrain orientation.");
        var compositeTurnDraft=new TileMapDraft(new SceneTileMap(32,[new TileCell(10,10,tile,false,1)]));
        if(!compositeTurnDraft.Stamp(compositeTurn,(10,10),32,0,true)||
            compositeTurnDraft.ValueAt((10,10),1) is not null||compositeTurnDraft.ValueAt((11,10),0)?.Solid!=true||
            compositeTurnDraft.ValueAt((11,10),3)?.AssetPath!=alternate||compositeTurnDraft.ValueAt((10,12),2)?.AutoTerrain!=true)
            throw new Exception("Rotated composite stamp placement or hole policy.");
        compositeTurnDraft.Undo(false);
        if(compositeTurnDraft.Count!=1||compositeTurnDraft.ValueAt((10,10),1)?.AssetPath!=tile||compositeTurnDraft.CanUndo||
            stamps.CanUndo||!stamps.Finish(32).Cells.SequenceEqual(stampSource.Cells))
            throw new Exception("Stamp transform or placement changed the source/Undo.");
        // Repeat four disjoint copies using signed spacing; review replacement and erased holes before one commit.
        var stampArrayInitial=new SceneTileMap(32,[new TileCell(20,20,tile,false,3),new TileCell(21,20,alternate,false,3),
            new TileCell(21,20,tile,false,2)]);
        var stampArrayDraft=new TileMapDraft(stampArrayInitial);
        var stampArrayRequest=new TileStampArrayRequest(3,32,20,20,2,2,-4,3,true,false,stampArrayDraft.Revision);
        var stampArrayBlocked=stampArrayDraft.ReviewStampArray(pattern,stampArrayRequest);
        if(stampArrayBlocked.CanApply||stampArrayBlocked.Error!="TileStampArrayConflict"||stampArrayBlocked.Replaced!=1||
            stampArrayBlocked.Erased!=1||stampArrayBlocked.Anchors.Length!=4||stampArrayDraft.CanUndo)
            throw new Exception("Stamp array overwrite/erase preflight.");
        Reject(()=>stampArrayDraft.ReviewStampArray(pattern,stampArrayRequest with{StepX=2}));
        Reject(()=>stampArrayDraft.ReviewStampArray(pattern,stampArrayRequest with{X=int.MaxValue}));
        Reject(()=>stampArrayDraft.ApplyStampArray(pattern,stampArrayBlocked));
        var stampArrayApproved=stampArrayDraft.ReviewStampArray(pattern,stampArrayRequest with{Overwrite=true});
        if(!stampArrayApproved.CanApply||stampArrayApproved.ResultCells!=9||stampArrayApproved.Changes.Length!=9||
            !stampArrayApproved.Anchors.SequenceEqual(new[]{(20,20),(16,20),(20,23),(16,23)})||
            !stampArrayDraft.ApplyStampArray(pattern,stampArrayApproved)||stampArrayDraft.ValueAt((21,20),3) is not null||
            stampArrayDraft.ValueAt((21,20),2)?.AssetPath!=tile||stampArrayDraft.ValueAt((18,24),3)?.AssetPath!=alternate)
            throw new Exception("Stamp array exact copies, signed anchors, holes or independent layers.");
        Reject(()=>stampArrayDraft.ApplyStampArray(pattern,stampArrayApproved));
        stampArrayDraft.Undo(false);
        if(stampArrayDraft.CanUndo||!stampArrayDraft.Finish(32).Cells.SequenceEqual(stampArrayInitial.Cells))
            throw new Exception("Stamp array exact single undo.");
        var stampArrayTerrain=new TileMapStamp(1,1,[new TileCell(0,0,tile,Region:new TileSourceRect(0,0,16,16),AutoTerrain:true)]);
        var stampArrayTerrainInitial=new SceneTileMap(32,[new TileCell(-1,0,tile,Region:new TileSourceRect(0,0,16,16),AutoTerrain:true)]);
        var stampArrayTerrainDraft=new TileMapDraft(stampArrayTerrainInitial);
        var stampArrayTerrainReview=stampArrayTerrainDraft.ReviewStampArray(stampArrayTerrain,new(0,32,0,0,2,1,1,1,false,false,0));
        if(!stampArrayTerrainReview.CanApply||stampArrayTerrainReview.NeighborUpdates!=1||stampArrayTerrainReview.Changes.Length!=3||
            !stampArrayTerrainDraft.ApplyStampArray(stampArrayTerrain,stampArrayTerrainReview)||
            stampArrayTerrainDraft.ValueAt((-1,0))?.Region==stampArrayTerrainInitial.Cells[0].Region)
            throw new Exception("Stamp array did not review/resolve neighboring terrain in the same commit.");
        stampArrayTerrainDraft.Undo(false);
        if(!stampArrayTerrainDraft.Finish(32).Cells.SequenceEqual(stampArrayTerrainInitial.Cells)||stampArrayTerrainDraft.CanUndo)
            throw new Exception("Stamp array neighbor undo.");
        Reject(()=>stamps.Copy((0,0),(1,1),32,1));
        Reject(()=>stamps.Copy((-30,0),(0,0),32,1));
        Reject(()=>stamps.Stamp(pattern,(311,0),32,3,false));
        Reject(()=>stamps.Stamp(pattern,(int.MaxValue,0),32,3,true));
        Reject(()=>stamps.Stamp(pattern with{Tiles=[pattern.Tiles[0],pattern.Tiles[0]]},(5,5),32,3,false));
        if(stamps.CanUndo||!stamps.Finish(32).Cells.SequenceEqual(stampSource.Cells)) throw new Exception("Rejected stamp changed history");
        stamps.Stamp(pattern,(5,5),32,3,false);
        if(stamps.ValueAt((5,5),3)!=new TileCell(5,5,atlasPath,true,3,crop,orientation)||
            stamps.ValueAt((7,6),3)!=new TileCell(7,6,alternate,false,3)||stamps.ValueAt((6,5),3)?.AssetPath!=tile||
            stamps.ValueAt((5,6),0)?.AssetPath!=tile) throw new Exception("Transparent stamp overwrote holes or layers");
        stamps.Stamp(pattern,(5,5),32,3,true);
        if(stamps.ValueAt((6,5),3) is not null||stamps.ValueAt((5,6),0)?.AssetPath!=tile) throw new Exception("Exact stamp did not erase hole or erased another layer");
        stamps.Undo(false);if(stamps.ValueAt((6,5),3) is null) throw new Exception("Hole undo");
        stamps.Undo(false);if(!stamps.Finish(32).Cells.SequenceEqual(stampSource.Cells)) throw new Exception("Atomic stamp undo");
        stamps.Undo(true);stamps.Undo(true);
        var afterStamp=stamps.Finish(32);
        if(afterStamp.Cells.Count!=6||afterStamp.CollisionRects.Count!=2||stamps.Stamp(pattern,(5,5),32,3,true))
            throw new Exception("Stamp redo, collision shape or no-op");
        var roundTrip=SceneTileMap.Read(afterStamp.Write(scene));
        if(!roundTrip.Cells.SequenceEqual(afterStamp.Cells)) throw new Exception("Stamp scene serialization");
        SceneTileMap.ValidateAssets(directory,afterStamp.Write(scene));
        var collisionFull=new TileMapDraft(new SceneTileMap(8,Enumerable.Range(0,SceneTileMap.MaxCollisionRects)
            .Select(i=>new TileCell(i*2%64,i/32*2,tile,true))));
        Reject(()=>collisionFull.Stamp(pattern,(100,100),8,0,false));
        if(collisionFull.Count!=SceneTileMap.MaxCollisionRects||collisionFull.CanUndo)
            throw new Exception("Stamp collision limit atomicity");
        stamps.Apply([(-3,-2)],null,32,layer:1);
        stamps.Stamp(pattern,(-8,-7),32,0,false);
        if(stamps.ValueAt((-8,-7))!=new TileCell(-8,-7,atlasPath,true,0,crop,orientation))
            throw new Exception("Copied stamp changed with source");
        Reject(()=>full.Stamp(pattern,(128,0),8,0,false));
        if(full.Count!=SceneTileMap.MaxCells||full.CanUndo) throw new Exception("Stamp capacity atomicity");

        VerifySolidTileMap(directory,tile,alternate,scene);
        var layered=new SceneTileMap(32,[new(0,0,tile,true,0),new(0,0,alternate,true,1),
            new(0,0,foreground,false,2),new(0,0,tile,false,3)],2,1);
        var view=new Rect(-32,-32,64,64);
        if(!layered.HasBackground||!layered.HasForeground||layered.CollisionRects.Count!=1||
            !layered.Visible(view,false).Select(c=>c.Layer).SequenceEqual([0,1])||
            !layered.Visible(view,true).Select(c=>c.Layer).SequenceEqual([2,3]))
            throw new Exception("Layer ordering or shared solid footprint");
        var raw=(JsonElement)layered.Write(scene).Settings![SceneTileMap.Key]!;
        // A transform-only revision shares the immutable tile payload and should reuse its map.
        var cached=scene with {Settings=new(){[SceneTileMap.Key]=raw}};
        var cachedMap=SceneTileMap.Read(cached);
        var entityOnly=cached with {Entities=[]};
        if(!ReferenceEquals(cachedMap,SceneTileMap.Read(entityOnly))) throw new Exception("Tile map entity-only revision cache");
        var independent=cached with {Settings=new(cached.Settings!)};
        if(ReferenceEquals(cachedMap,SceneTileMap.Read(independent))) throw new Exception("Tile map settings identity");
        using var replacementDoc=JsonDocument.Parse(raw.GetRawText());
        cached.Settings![SceneTileMap.Key]=replacementDoc.RootElement.Clone();
        var refreshed=SceneTileMap.Read(entityOnly);
        if(ReferenceEquals(refreshed,cachedMap)||!refreshed.Cells.SequenceEqual(cachedMap.Cells))
            throw new Exception("Tile map raw replacement cache");
        cached.Settings[SceneTileMap.Key]="invalid"; Reject(()=>SceneTileMap.Read(entityOnly));
        cached.Settings.Remove(SceneTileMap.Key);
        if(!ReferenceEquals(SceneTileMap.Read(cached),SceneTileMap.Empty)||!cachedMap.Cells.SequenceEqual(layered.Cells))
            throw new Exception("Tile map removed setting or immutable prior map");
        if(raw.GetProperty("Version").GetInt32()!=4||
            !SceneTileMap.Read(scene with { Settings=new() { [SceneTileMap.Key]=raw.Clone() } }).Cells.SequenceEqual(layered.Cells))
            throw new Exception("Layered map roundtrip");
        Reject(()=>new SceneTileMap(32,[new(0,0,tile,false,2),new(0,0,alternate,false,2)]));
        Reject(()=>new SceneTileMap(32,[new(0,0,tile,false,4)]));
        Reject(()=>SceneTileMap.Read(scene with { Settings=new() { [SceneTileMap.Key]=JsonSerializer.SerializeToElement(
            new {Version=3,CellSize=32,Cells=layered.Cells,CollisionLayer=2,CollisionMask=1}) } }));
        var layerDraft=new TileMapDraft(layered);
        layerDraft.Apply([(0,0)],null,32,layer:2);
        if(layerDraft.At((0,0),2)!=null||layerDraft.At((0,0))!=tile||layerDraft.Finish(32).CollisionRects.Count!=1)
            throw new Exception("Layer-local erase");
        layerDraft.Undo(false);layerDraft.Undo(true);layerDraft.Undo(false);
        if(!layerDraft.Finish(32,2,1).Cells.SequenceEqual(layered.Cells)) throw new Exception("Layer-local history");
        // Exercise real pointer event handlers in both Avalonia Windows and Headless, with a coalesced drag.
        var choices=new[]{tile,alternate,foreground,atlasPath}.Concat(Enumerable.Range(0,26).Select(i=>$"Assets/Sprites/extra-{i:D2}.png"));
        var dialog = new TileMapEditorWindow(SceneTileMap.Empty,directory,choices,tile);
        var opened = dialog.ShowDialog<SceneTileMap?>(this);
        try
        {
            await Task.Delay(150);
            var surface = dialog.GetVisualDescendants().OfType<Control>().Single(c=>c.Name=="TileMapSurface");
            Button ButtonNamed(string name)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Name==name);
            Point Position(int x,int y)=>surface.TranslatePoint(new Point((x+0.5)*TileMapEditorWindow.PixelCell,
                (y+0.5)*TileMapEditorWindow.PixelCell),dialog) ?? throw new Exception("Tile surface layout");
            var pointer = new Pointer(42,PointerType.Mouse,true);
            void Stroke(int x,int y,int endX,int endY,bool erase)
            {
                var down = erase?PointerUpdateKind.RightButtonPressed:PointerUpdateKind.LeftButtonPressed;
                var up = erase?PointerUpdateKind.RightButtonReleased:PointerUpdateKind.LeftButtonReleased;
                var held = erase?RawInputModifiers.RightMouseButton:RawInputModifiers.LeftMouseButton;
                surface.RaiseEvent(new PointerPressedEventArgs(surface,pointer,dialog,Position(x,y),1,
                    new PointerPointProperties(held,down),KeyModifiers.None,1));
                surface.RaiseEvent(new PointerReleasedEventArgs(surface,pointer,dialog,Position(endX,endY),2,
                    new PointerPointProperties(RawInputModifiers.None,up),KeyModifiers.None,erase?MouseButton.Right:MouseButton.Left));
            }
            // Open the real visual palette from the map, navigate pages, then choose a valid thumbnail by filename.
            ButtonNamed("TileMapPalette").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            var palette=dialog.OwnedWindows.OfType<TileAssetPaletteWindow>().Single();
            Button PaletteButton(string n)=>palette.GetVisualDescendants().OfType<Button>().Single(b=>b.Name==n);
            if(!PaletteButton("TilePalettePrevious").IsEnabled) throw new Exception("Palette initial page");
            PaletteButton("TilePalettePrevious").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!PaletteButton("TilePaletteNext").IsEnabled) throw new Exception("Palette next page");
            PaletteButton("TilePaletteNext").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var search=palette.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="TilePaletteSearch");
            search.Text="tile-atlas";
            await Task.Delay(100);
            var choice=palette.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="TilePaletteAsset");
            if(choice.Tag as string!=atlasPath||!choice.IsEnabled||!choice.GetVisualDescendants().OfType<Image>().Any(i=>i.Source is not null))
                throw new Exception("Palette thumbnail and search");
            CaptureTestWindow(palette,"tile-map-palette");
            choice.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            var assetChoice=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="TileMapAsset");
            if(assetChoice.SelectedItem?.ToString()!="tile-atlas.png") throw new Exception("Palette selection not applied");
            ButtonNamed("TileMapAtlas").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            var atlasDialog=dialog.OwnedWindows.OfType<TileAtlasWindow>().Single();
            var columns=atlasDialog.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="TileAtlasColumns");
            var create=atlasDialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="TileAtlasCreate");
            columns.Text="3";
            await Task.Delay(50);
            if(create.IsEnabled||Directory.EnumerateFiles(Path.Combine(directory,"Assets/Sprites"),"tile-atlas-*.png").Any())
                throw new Exception("Invalid atlas grid created resources");
            columns.Text="2";
            await Task.Delay(80);
            if(!create.IsEnabled) throw new Exception("Valid atlas grid disabled");
            CaptureTestWindow(atlasDialog,"tile-map-atlas");
            // Select a real source region without creating any derived image.
            async Task PickRegion(TileAtlasWindow window)
            {
                var preview=window.GetVisualDescendants().OfType<Control>().Single(c=>c.Name=="TileAtlasPreview");
                double w=Math.Min(preview.Bounds.Width,preview.Bounds.Height*2),h=w/2;
                var point=preview.TranslatePoint(new Point((preview.Bounds.Width-w)/2+w*.75,(preview.Bounds.Height-h)/2+h*.25),window)
                    ?? throw new Exception("Atlas preview geometry");
                preview.RaiseEvent(new PointerPressedEventArgs(preview,pointer,window,point,3,
                    new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.None,1));
                CaptureTestWindow(window,"tile-map-atlas-region");
                window.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="TileAtlasSelectRegion")
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(100);
                if(!ButtonNamed("TileMapWholeSprite").IsEnabled||assetChoice.SelectedItem?.ToString()!="tile-atlas.png")
                    throw new Exception("Direct atlas region not selected");
            }
            await PickRegion(atlasDialog);
            if(Directory.EnumerateFiles(Path.Combine(directory,"Assets/Sprites"),"tile-atlas-*.png").Any()||dialog.LastImportedAsset is not null)
                throw new Exception("Direct atlas region created derived resources");
            var brushStatus=dialog.GetVisualDescendants().OfType<TextBlock>().Single(c=>c.Name=="TileMapStatus");
            if(!ButtonNamed("TileMapNextRegion").IsEnabled||!ButtonNamed("TileMapPreviousRegion").IsEnabled)
                throw new Exception("Atlas cycling unavailable");
            ButtonNamed("TileMapNextRegion").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(brushStatus.Text?.Contains(EditorLocalization.Format("TileRegionInfo",0,2,4,2))!=true)
                throw new Exception("Next atlas brush row wrap");
            ButtonNamed("TileMapPreviousRegion").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(brushStatus.Text?.Contains(EditorLocalization.Format("TileRegionInfo",4,0,4,2))!=true)
                throw new Exception("Previous atlas brush");
            ButtonNamed("TileMapWholeSprite").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(ButtonNamed("TileMapWholeSprite").IsEnabled||ButtonNamed("TileMapNextRegion").IsEnabled)
                throw new Exception("Whole atlas brush reset");
            ButtonNamed("TileMapAtlas").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            atlasDialog=dialog.OwnedWindows.OfType<TileAtlasWindow>().Single();
            var remembered=atlasDialog.GetVisualDescendants().OfType<TextBlock>().Single(c=>c.Name=="TileAtlasStatus");
            if(remembered.Text?.Contains(EditorLocalization.Format("TileAtlasSelected",2,1))!=true)
                throw new Exception("Atlas remembered source selection");
            create=atlasDialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="TileAtlasCreate");
            create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(150);
            var pieces=Directory.EnumerateFiles(Path.Combine(directory,"Assets/Sprites"),"tile-atlas-*.png").Order().ToArray();
            if(pieces.Length!=4||dialog.LastImportedAsset is null||!sourceAtlas.SequenceEqual(File.ReadAllBytes(Path.Combine(directory,atlasPath))))
                throw new Exception("Atlas import source isolation");
            for(int i=0;i<pieces.Length;i++)
            {
                using var part=SKBitmap.Decode(pieces[i]);
                if(part is null||part.Width!=4||part.Height!=2||part.GetPixel(1,1)!=atlasColors[i])
                    throw new Exception("Atlas crop dimensions or pixels");
            }
            if(assetChoice.SelectedItem?.ToString()!=Path.GetFileName(pieces[0])) throw new Exception("Imported tile not selected");
            assetChoice.SelectedItem=assetChoice.Items.Cast<object>().Single(i=>i.ToString()=="tile-only.png");
            var solid=dialog.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="TileMapSolid");
            solid.IsChecked=true;
            dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="TileMapCollisionLayer").SelectedIndex=1;
            foreach(var toggle in dialog.GetVisualDescendants().OfType<CheckBox>().Where(c=>c.Name?.StartsWith("TileMapMask")==true))
                toggle.IsChecked=toggle.Name=="TileMapMask1";
            Stroke(10,4,12,4,false);
            Stroke(11,4,11,4,true);
            ButtonNamed("TileMapUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ButtonNamed("TileMapRedo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="TileMapVisualLayer").SelectedIndex=2;
            solid.IsChecked=false;
            var asset=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="TileMapAsset");
            asset.SelectedItem=asset.Items.Cast<object>().Single(i=>i.ToString()=="foreground-only.png");
            Stroke(10,4,10,4,false);
            var ghosts=dialog.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="TileMapOtherLayers");
            ghosts.IsChecked=false;ghosts.IsChecked=true;
            var mode=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="TileMapPaintMode");
            var layerControl=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="TileMapVisualLayer");
            var status=dialog.GetVisualDescendants().OfType<TextBlock>().Single(c=>c.Name=="TileMapStatus");
            void Count(int count)
            {
                if(status.Text?.StartsWith(EditorLocalization.Format("TileMapCount",count,SceneTileMap.MaxCells))!=true)
                    throw new Exception($"Tile shape expected {count}: {status.Text}");
            }
            layerControl.SelectedIndex=0;
            surface.RaiseEvent(new PointerPressedEventArgs(surface,pointer,dialog,Position(10,4),3,
                new PointerPointProperties(RawInputModifiers.MiddleMouseButton,PointerUpdateKind.MiddleButtonPressed),KeyModifiers.None,1));
            if(asset.SelectedItem?.ToString()!="tile-only.png"||solid.IsChecked!=true) throw new Exception("Tile eyedropper");
            layerControl.SelectedIndex=1;solid.IsChecked=false;
            mode.SelectedIndex=(int)TileMapPaintMode.Rectangle;
            Stroke(3,2,1,1,false);Count(9);
            mode.SelectedIndex=(int)TileMapPaintMode.Outline;
            Stroke(1,1,3,2,true);Count(3);
            ButtonNamed("TileMapUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Count(9);
            ButtonNamed("TileMapUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Count(3);
            mode.SelectedIndex=(int)TileMapPaintMode.Line;
            Stroke(1,1,4,1,false);Count(7);
            ButtonNamed("TileMapUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Count(3);
            layerControl.SelectedIndex=3;mode.SelectedIndex=(int)TileMapPaintMode.Flood;
            Stroke(3,2,3,2,false);Count(435);
            ButtonNamed("TileMapUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Count(3);
            ButtonNamed("TileMapRedo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Count(435);
            ButtonNamed("TileMapUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Count(3);
            layerControl.SelectedIndex=3;mode.SelectedIndex=(int)TileMapPaintMode.Brush;
            asset.SelectedItem=asset.Items.Cast<object>().Single(i=>i.ToString()=="tile-atlas.png");
            ButtonNamed("TileMapAtlas").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            await PickRegion(dialog.OwnedWindows.OfType<TileAtlasWindow>().Single());
            ButtonNamed("TileMapRotate").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var flipX=dialog.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="TileMapFlipX");
            var flipY=dialog.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="TileMapFlipY");
            flipX.IsChecked=true;flipY.IsChecked=true;
            Stroke(12,5,12,5,false);Count(4);
            var presetName=dialog.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="TileBrushName");
            var presetList=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="TileBrushPresets");
            presetName.Text="Угол атласа";
            ButtonNamed("TileBrushSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var stored=TileBrushStore.Read(directory).Brushes.Single();
            if(stored!=new TileBrushPreset("Угол атласа",atlasPath,false,3,crop,new TileOrientation(1,true,true))||
                (presetList.SelectedItem as TileBrushPreset)!=stored)
                throw new Exception("Saved brush snapshot");
            var savedBytes=File.ReadAllBytes(Path.Combine(directory,TileBrushStore.RelativePath));
            presetName.Text="угол АТЛАСА";
            ButtonNamed("TileBrushSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!savedBytes.SequenceEqual(File.ReadAllBytes(Path.Combine(directory,TileBrushStore.RelativePath))))
                throw new Exception("Duplicate brush overwritten");
            layerControl.SelectedIndex=0;
            asset.SelectedItem=asset.Items.Cast<object>().Single(i=>i.ToString()=="tile-only.png");
            flipX.IsChecked=false;flipY.IsChecked=false;
            ButtonNamed("TileBrushApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(layerControl.SelectedIndex!=3||asset.SelectedItem?.ToString()!="tile-atlas.png"||!ButtonNamed("TileMapWholeSprite").IsEnabled||
                flipX.IsChecked!=true||flipY.IsChecked!=true||ButtonNamed("TileMapRotate").Content?.ToString()!="↻ 90°")
                throw new Exception("Apply brush did not restore attributes");
            CaptureTestWindow(dialog,"tile-map-brush-preset");
            ButtonNamed("TileMapWholeSprite").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ButtonNamed("TileMapRotate").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            flipX.IsChecked=false;flipY.IsChecked=false;
            surface.RaiseEvent(new PointerPressedEventArgs(surface,pointer,dialog,Position(12,5),4,
                new PointerPointProperties(RawInputModifiers.MiddleMouseButton,PointerUpdateKind.MiddleButtonPressed),KeyModifiers.None,1));
            if(!ButtonNamed("TileMapWholeSprite").IsEnabled||ButtonNamed("TileMapRotate").Content?.ToString()!="↻ 90°"||
                flipX.IsChecked!=true||flipY.IsChecked!=true) throw new Exception("Region and orientation eyedropper");
            Stroke(13,5,13,5,false);Count(5);
            ButtonNamed("TileMapUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Count(4);
            // Copy two solid tiles with a hole, change destination layer, place twice, reject page overflow.
            layerControl.SelectedIndex=0;
            mode.SelectedIndex=(int)TileMapPaintMode.Copy;
            Stroke(12,4,10,4,false);Count(4);
            if(mode.SelectedIndex!=(int)TileMapPaintMode.Stamp||status.Text?.Contains(EditorLocalization.Format("TileStampSize",3,1,2))!=true)
                throw new Exception("Copy gesture did not enter stamp mode");
            layerControl.SelectedIndex=1;
            var stampHoles=dialog.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="TileStampHoles");
            if(!stampHoles.IsEnabled||stampHoles.IsChecked==true) throw new Exception("Stamp default hole behavior");
            Stroke(22,4,22,4,false);
            if(status.Text!=EditorLocalization.Get("TileStampOutsidePage")) throw new Exception("Stamp page overflow");
            Stroke(5,6,5,6,false);Count(6);
            CaptureTestWindow(dialog,"tile-map-stamp");
            Stroke(8,6,8,6,false);Count(8);
            ButtonNamed("TileMapUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Count(6);
            ButtonNamed("TileMapRedo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Count(8);
            ButtonNamed("TileMapUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Count(6);
            // Fill the omitted destination with an ordinary tile and use exact mode to erase only that hole.
            mode.SelectedIndex=(int)TileMapPaintMode.Brush;
            Stroke(6,6,6,6,false);Count(7);
            mode.SelectedIndex=(int)TileMapPaintMode.Stamp;
            stampHoles.IsChecked=true;
            Stroke(5,6,5,6,false);Count(6);
            ButtonNamed("TileMapUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Count(7);
            ButtonNamed("TileMapUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Count(6);
            ButtonNamed("TileMapUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Count(4);
            mode.SelectedIndex=(int)TileMapPaintMode.Brush;
            layerControl.SelectedIndex=3;
            await Task.Delay(80);
            CaptureTestWindow(dialog,"tile-map-editor");
            ButtonNamed("TileMapSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||await opened is not {} result)
                throw new Exception("Tile dialog did not save");
            if(result.Cells.Count!=4||result.Cells.Single(c=>c.Layer==3)!=new TileCell(0,-4,atlasPath,false,3,crop,new TileOrientation(1,true,true))||result.Cells.Where(c=>c.Layer==0).Any(c=>c.AssetPath!=tile||c.Y!=-5||!c.Solid)||
                !result.Cells.Where(c=>c.Layer==0).Select(c=>c.X).SequenceEqual([-2,0])||
                result.Cells.Single(c=>c.Layer==2)!=new TileCell(-2,-5,foreground,false,2)||result.CollisionRects.Count!=2||
                result.CollisionLayer!=2||result.CollisionMask!=1)
                throw new Exception("Tile painting, interpolation, eraser or history");
            PublishTileMap(scene,result);
            if(!HasChanges||!SceneCanvas.Children.OfType<TileMapCanvas>().Select(c=>c.Foreground).SequenceEqual([false,true])||
                !_currentScene!.Entities.SequenceEqual(scene.Entities))
                throw new Exception("Tiles were not rendered independently of ECS");
            TileForegroundToggle.IsChecked=false;
            TileForegroundToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(SceneCanvas.Children.OfType<TileMapCanvas>().Any(c=>c.Foreground)||
                !SceneTileMap.Read(_currentScene).Cells.SequenceEqual(result.Cells))
                throw new Exception("Foreground toggle modified scene");
            TileForegroundToggle.IsChecked=true;
            TileForegroundToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!SceneCanvas.Children.OfType<TileMapCanvas>().Any(c=>c.Foreground)) throw new Exception("Foreground toggle restore");
            MoveHistory(false);
            if(SceneTileMap.Read(_currentScene).Cells.Count!=0) throw new Exception("Scene tile undo");
            MoveHistory(true);
            if(!SceneTileMap.Read(_currentScene).Cells.SequenceEqual(result.Cells)||SceneTileMap.Read(_currentScene).CollisionLayer!=2||
                SceneTileMap.Read(_currentScene).CollisionMask!=1) throw new Exception("Scene tile redo");
        }
        finally { if(dialog.IsVisible) dialog.Close(null); }
        var saved=await _projectService.LoadSceneAsync(project,Path.GetFileName(scene.SceneFilePath));
        if(SceneTileMap.Read(saved).Cells.Count!=0) throw new Exception("Tile draft modified the file");
        var brushSnapshot=TileBrushStore.Read(directory);
        var extra=new TileBrushPreset("Только кисть",brushOnly,true,1);
        var missingBrush=new TileBrushPreset("Устаревший источник","Assets/Sprites/missing-brush.png",false,2);
        TileBrushStore.Save(directory,brushSnapshot,brushSnapshot.Brushes.Append(extra).Append(missingBrush));
        // A separate scene's dialog can apply/remove a saved brush without modifying any scene or asset.
        var second=new TileMapEditorWindow(SceneTileMap.Empty,directory,[tile,foreground],tile);
        var secondResult=second.ShowDialog<SceneTileMap?>(this);
        try
        {
            await Task.Delay(100);
            Button Find(string name)=>second.GetVisualDescendants().OfType<Button>().Single(b=>b.Name==name);
            var list=second.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="TileBrushPresets");
            var layer=second.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="TileMapVisualLayer");
            var solid=second.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="TileMapSolid");
            var sprite=second.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="TileMapAsset");
            list.SelectedItem=list.Items.OfType<TileBrushPreset>().Single(b=>b.Name==extra.Name);
            Find("TileBrushApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(layer.SelectedIndex!=1||solid.IsChecked!=true||sprite.SelectedItem?.ToString()!="brush-only.png")
                throw new Exception("Project-wide brush not restored in a separate map");
            list.SelectedItem=list.Items.OfType<TileBrushPreset>().Single(b=>b.Name==missingBrush.Name);
            Find("TileBrushApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(layer.SelectedIndex!=1||sprite.SelectedItem?.ToString()!="brush-only.png")
                throw new Exception("Invalid preset mutated current brush");
            // Removal is explicit, produces no scene edits, preserves the other entries and source files.
            Find("TileBrushRemove").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(TileBrushStore.Read(directory).Brushes.Count!=2||!File.Exists(Path.Combine(directory,brushOnly)))
                throw new Exception("Preset removal affected unrelated assets");
            if(Find("TileMapUndo").IsEnabled||Find("TileMapRedo").IsEnabled)
                throw new Exception("Brush selection entered map history");
        }
        finally {if(second.IsVisible) second.Close(null);}
        if(await secondResult is not null) throw new Exception("Cancelled separate map saved");
        // Diagnostics include missing presets, but runtime export never copies editor-only sources.
        var validSnapshot=TileBrushStore.Read(directory);
        var withMissing=TileBrushStore.Save(directory,validSnapshot,validSnapshot.Brushes.Append(missingBrush));
        if(!(await _projectService.InspectProjectAsync(project,_currentScene)).Issues.Any(i=>i.Code=="PI_TILE_BRUSH_SOURCE"&&i.Location.Contains(missingBrush.Name)))
            throw new Exception("Missing brush source not diagnosed");
        TileBrushStore.Save(directory,withMissing,validSnapshot.Brushes);
        var rows=await _projectService.InspectSpriteAssetsAsync(project,_currentScene);
        if(!new[]{tile,foreground,atlasPath}.All(path=>rows.Any(r=>r.AssetPath==path&&r.Status==AssetAuditStatus.Used&&r.References.Any(x=>x.Contains("TileMap2D")))))
            throw new Exception("Tile-only resource missing in asset audit");
        if(!rows.Any(r=>r.AssetPath==brushOnly&&r.Status==AssetAuditStatus.Used&&r.References.Any(x=>x.Contains(TileBrushStore.RelativePath))))
            throw new Exception("Brush-only source missing from asset audit");
        var missing= new SceneTileMap(32,[new(0,0,"Assets/Sprites/nonexistent-tile.png")]).Write(_currentScene!);
        Reject(()=>SceneTileMap.ValidateAssets(directory,missing));
        if(!(await _projectService.InspectProjectAsync(project,missing)).Issues.Any(i=>i.Code=="PI_SPRITE_MISSING"&&i.Location.Contains("TileMap2D")))
            throw new Exception("Missing tile not diagnosed");
        var invalidRegion=new SceneTileMap(32,[new(0,0,atlasPath,Region:new TileSourceRect(7,0,2,2))]).Write(_currentScene!);
        if(!(await _projectService.InspectProjectAsync(project,invalidRegion)).Issues.Any(i=>i.Code=="PI_TILE_REGION"&&i.Location.Contains(atlasPath)))
            throw new Exception("Invalid atlas region not diagnosed");
        Console.WriteLine("Sparse tile map: signed chunks, brush, atomic history, validation, visual layers, shapes, palette, atlas regions, orientation, saved brushes, area stamps, ABI layout and resource audit PASS");
    }

    /// <summary>Exercise bounded serialization, stale snapshots, invalid file preservation and symlink rejection.</summary>
    private static void VerifyTileBrushStore(string directory,string atlasPath)
    {
        var isolated=Directory.CreateTempSubdirectory("ForgeBrushStore");
        try
        {
            var empty=TileBrushStore.Read(isolated.FullName);
            if(empty.Brushes.Count!=0||empty.Digest is not null||Directory.Exists(Path.Combine(isolated.FullName,"Settings")))
                throw new Exception("Reading empty brush catalog created data");
            var brush=new TileBrushPreset("Кисть",atlasPath,true,2,new TileSourceRect(4,0,4,2),new TileOrientation(3,false,true));
            var first=TileBrushStore.Save(isolated.FullName,empty,[brush]);
            if(TileBrushStore.Read(isolated.FullName).Brushes.Single()!=brush||first.Digest is null)
                throw new Exception("Brush store metadata roundtrip");
            static void Reject(Action action)
            {
                try{action();throw new Exception("Invalid brush catalog accepted");}
                catch(InvalidDataException){}
            }
            Reject(()=>TileBrushStore.Save(isolated.FullName,empty,[]));
            Reject(()=>TileBrushStore.Save(isolated.FullName,first,[brush,brush with {Name="кисть"}]));
            Reject(()=>TileBrushStore.Save(isolated.FullName,first,[brush with {AssetPath="../bad.png"}]));
            Reject(()=>TileBrushStore.Save(isolated.FullName,first,[brush with {Orientation=new TileOrientation(4,false,false)}]));
            Reject(()=>TileBrushStore.Save(isolated.FullName,first,Enumerable.Range(0,33).Select(i=>brush with {Name=i.ToString()})));
            if(TileBrushStore.Read(isolated.FullName).Digest!=first.Digest) throw new Exception("Rejected edit changed brush store");
            if(!TileBrushStore.SourceAvailable(directory,brush)||TileBrushStore.SourceAvailable(directory,brush with {Region=new TileSourceRect(7,0,2,2)}))
                throw new Exception("Brush source availability bounds");
            var path=Path.Combine(isolated.FullName,TileBrushStore.RelativePath);
            File.WriteAllText(path,"""{"Version":99,"Brushes":[]}""");
            byte[] corrupt=File.ReadAllBytes(path);
            Reject(()=>TileBrushStore.Read(isolated.FullName));
            Reject(()=>TileBrushStore.Save(isolated.FullName,first,[]));
            if(!corrupt.SequenceEqual(File.ReadAllBytes(path))) throw new Exception("Malformed catalog overwritten");
            if(!OperatingSystem.IsWindows())
            {
                File.Delete(path);File.CreateSymbolicLink(path,Path.Combine(directory,atlasPath));
                Reject(()=>TileBrushStore.Read(isolated.FullName));
                Reject(()=>TileBrushStore.Save(isolated.FullName,empty,[brush]));
            }
        }
        finally{isolated.Delete(true);}
    }

    /// <summary>Exercise the actual managed-to-bgfx region batch, one texture with two independent regions.</summary>
    private async Task VerifyGpuTileRegionsAsync(string directory)
    {
        const string asset="Assets/Sprites/gpu-tile-regions.png";
        string path=Path.Combine(directory,asset);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using(var pixels=new SKBitmap(2,1))
        {
            pixels.SetPixel(0,0,SKColors.Red);pixels.SetPixel(1,0,SKColors.Lime);
            using var png=pixels.Encode(SKEncodedImageFormat.Png,100);
            using var file=File.Create(path);png.SaveTo(file);
        }
        var map=new SceneTileMap(32,[new(-1,0,asset,Region:new TileSourceRect(0,0,1,1),Orientation:new TileOrientation(1,true,false)),
            new(1,0,asset,Region:new TileSourceRect(1,0,1,1),Orientation:new TileOrientation(2,false,true))]);
        using var world=EngineRuntimeService.StartScene(directory,[],null,100,"WASD",tileMap:map);
        var preview=new RuntimePreviewWindow(directory,world,SceneCamera.Default);
        try
        {
            preview.Show();
            await Task.Delay(150);
            preview.ToggleNativePreview();
            await Task.Delay(800);
            preview.Render(world.CaptureSnapshot());
            if(!preview.IsNativeRendererVisible||!world.RendererActive||preview.SubmittedSprites!=2||preview.UploadedImageCount!=1)
                throw new Exception("GPU region batch or shared atlas upload");
            preview.ToggleNativePreview();
            await Task.Delay(100);
            if(preview.IsNativeRendererVisible||!preview.GetVisualDescendants().OfType<TileMapCanvas>().Any())
                throw new Exception("GPU region fallback to Avalonia");
        }
        finally {preview.Close();File.Delete(path);}
    }

    /// <summary>Exercise solid-cell merging, legacy format, native/fallback movement and collision filtering.</summary>
    private static void VerifySolidTileMap(string directory,string tile,string alternate,ForgeSceneManifest scene)
    {
        var map=new SceneTileMap(32,[new(0,-1,tile,true),new(0,0,tile,true),new(0,1,alternate,true),
            new(1,1,tile,true),new(1,-1,tile,false),new(2,0,tile,false)]);
        if(map.CollisionRects.Count!=2||map.CollisionRects.Sum(r=>r.Width*r.Height)!=4*32*32||
            map.CollisionRects.Any(r=>r.Contains(new Point(32,0))))
            throw new Exception("Merged collision map filled a hole or lost a solid tile");
        var old=new SceneTileMap(32,[new(0,0,tile)]).Write(scene);
        if(((JsonElement)old.Settings![SceneTileMap.Key]!).GetProperty("Version").GetInt32()!=1)
            throw new Exception("Legacy decorative tile version");
        var solid=map.Write(scene);
        var raw=(JsonElement)solid.Settings![SceneTileMap.Key]!;
        if(raw.GetProperty("Version").GetInt32()!=2||
            !SceneTileMap.Read(scene with { Settings=new() { [SceneTileMap.Key]=raw.Clone() } }).Cells.SequenceEqual(map.Cells))
            throw new Exception("Solid tile map round trip");
        var filtered=new SceneTileMap(map.CellSize,map.Cells,2,1);
        var filteredRaw=(JsonElement)filtered.Write(scene).Settings![SceneTileMap.Key]!;
        var roundTrip=SceneTileMap.Read(scene with { Settings=new() { [SceneTileMap.Key]=filteredRaw.Clone() } });
        if(filteredRaw.GetProperty("Version").GetInt32()!=3||roundTrip.CollisionLayer!=2||roundTrip.CollisionMask!=1||
            !roundTrip.Cells.SequenceEqual(map.Cells)) throw new Exception("Tile collision filters v3 round trip");
        var bodies=SceneTileCollision.Build(filtered,[]);
        if(bodies.Any(b=>SceneBox2D.Read(b) is not {Layer:2,CollidesWith:1})) throw new Exception("Tile proxy filter");

        if(bodies.Length!=2||!bodies.Select(b=>b.Id).SequenceEqual(SceneTileCollision.Build(filtered,[]).Select(b=>b.Id))||
            SceneTileCollision.Build(filtered,[bodies[0]]).Any(b=>b.Id==bodies[0].Id))
            throw new Exception("Runtime tile body identity");
        var draft=new TileMapDraft(new SceneTileMap(32,[new(0,0,tile,true)]));
        draft.Apply([(0,0)],alternate,32,false);draft.Undo(false);
        if(draft.ValueAt((0,0)) is not { Solid:true } cell||cell.AssetPath!=tile)
            throw new Exception("Tile material and solid flag history");
        var scattered=Enumerable.Range(0,SceneTileMap.MaxCollisionRects).Select(i=>new TileCell((i%32)*2,(i/32)*2,tile,true));
        var capped=new TileMapDraft(new SceneTileMap(8,scattered));
        try { capped.Apply([(0,0),(64,64)],alternate,8,true); throw new Exception("Too many collision rectangles"); }
        catch(InvalidDataException) { }
        if(capped.Count!=SceneTileMap.MaxCollisionRects||capped.At((0,0))!=tile||capped.CanUndo)
            throw new Exception("Rejected collider stroke changed cells");

        var robot=ForgeSceneTransform2D.Write(new ForgeSceneEntity {Id=Guid.NewGuid(),Name="Tile test robot",Enabled=true},
            new ForgeTransform2D(-80,0,0,1,1));
        void Simulate(bool native,int mask,int playerLayer=1)
        {
            var player=SceneBox2D.Write(robot,new SceneBox2D(16,16,Layer:playerLayer,CollidesWith:mask,Dynamic:native,Gravity:0,FixedRotation:true));
            using var world=EngineRuntimeService.StartScene(directory,[player],player,120,"WASD",tileMap:filtered);
            world.SetPaused(true);world.SetPreviewFocus(true);world.SetMovementKey(3,true);
            for(int i=0;i<100;i++) world.Step();
            var snapshots=world.CaptureSnapshot();
            var position=snapshots.Single(e=>e.Id==player.Id).Transform.PositionX;
            if(snapshots.Count!=3||snapshots.Count(e=>!e.Visible)!=2||
                ((mask&2)==0||playerLayer!=1 ? position<70 : position < -29 || position> -21))
                throw new Exception($"Tile collision movement/native={native}, mask={mask}: {position}");
            if(native)
            {
                var probe=new NativeBehaviourProbe();
                world.AttachTrustedBehaviour(player.Id,probe);
                var lifetime=probe.WorldAccess;
                if(!lifetime.TryGetEntity(new(player.Id),out var playerHandle)) throw new Exception("Tile collision SDK player");
                var query=new ProjectForge.GameSdk.Raycast2DQuery(-80,0,80,0,Layer:1,Mask:2,Ignore:playerHandle);
                if(!lifetime.TryRaycast2D(query,out var hit)||!hit.HasHit||
                    !bodies.Any(b=>b.Id==hit.Entity.Id.Value))
                    throw new Exception("Native tile ray hit not exposed");
            }
        }
        Simulate(false,255); Simulate(false,1); Simulate(false,255,3);
        if(Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D")=="1") Simulate(true,255);
        Console.WriteLine("Solid tile map: merged rectangles, deterministic identities, kinematic/native collision and masks PASS");
    }
    /// <summary>Read authored tile navigation through a live C# behaviour with explicit bounds, independent of collision masks.</summary>
    private Task VerifyTileNavigationSdkAsync(DirectoryInfo root)
    {
        string directory=Directory.CreateDirectory(Path.Combine(root.FullName,"TileNavigationSdk")).FullName;
        const string tile="Assets/Sprites/navigation-wall.png";
        var cells=Enumerable.Range(-2,5).Where(y=>y!=-1).Select(y=>new TileCell(0,y,tile,true,2)).ToArray();
        var map=new SceneTileMap(32,cells,collisionLayer:2,collisionMask:0);
        var robot=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Navigation probe",Enabled=true},
            new ForgeTransform2D(-32,0,0,1,1));
        var query=new TileNavigationQuery2D(new(-2,-2),5,5,new(-1,0),new(1,0));
        TileNavigationCell[] expected=[new(-1,0),new(-1,-1),new(0,-1),new(1,-1),new(1,0)];
        var sentinel=new TileNavigationCell(999,999);
        var buffer=Enumerable.Repeat(sentinel,6).ToArray();
        using(var world=EngineRuntimeService.StartScene(directory,[robot],null,1,"WASD",tileMap:map))
        {
            var probe=new NativeBehaviourProbe();world.AttachTrustedBehaviour(robot.Id,probe);
            var view=probe.WorldAccess;
            if(view.TryFindTilePath2D(query,buffer.AsSpan(0,4),out var info)||info.RequiredCount!=5||
                info.Status!=TileNavigationStatus.Found||buffer.Any(c=>c!=sentinel))throw new Exception("Live tile route buffer contract");
            if(!view.TryFindTilePath2D(query,buffer,out info)||info.CellSize!=32||!buffer.AsSpan(0,5).SequenceEqual(expected)||buffer[5]!=sentinel)
                throw new Exception("Live tile route through layer 2 gap");
            if(!TileRouteCursor2D.TryCreate(buffer.AsSpan(0,info.RequiredCount),info,out var cursor)||cursor is null)
                throw new Exception("Live route cursor creation");
            for(int i=0;i<30&&!cursor.IsComplete;i++)
            {
                var current=probe.Entity.Get<Transform2D>();
                if(!cursor.TryPlanStep(current,11,out var next,out _)||!probe.Entity.TrySet(next)||
                    map.IsSolidCell((int)Math.Floor(next.X/map.CellSize+.5),(int)Math.Floor(next.Y/map.CellSize+.5)))
                    throw new Exception("Live cursor moved into blocked tile or failed to write free transform");
            }
            var reached=probe.Entity.Get<Transform2D>();
            if(!cursor.IsComplete||reached.X!=32||reached.Y!=0)throw new Exception("Live cursor never reached goal");

            if(!view.TryFindTilePath2D(query with{Goal=new(0,0)},Span<TileNavigationCell>.Empty,out info)||info.Status!=TileNavigationStatus.BlockedGoal||
                !view.TryFindTilePath2D(query with{Goal=new(3,0)},Span<TileNavigationCell>.Empty,out info)||info.Status!=TileNavigationStatus.OutsideBounds)
                throw new Exception("Live tile miss status");
            if(!world.TileMap.Cells.SequenceEqual(map.Cells))throw new Exception("Tile navigation modified authored map");
            world.Dispose();
            if(view.TryFindTilePath2D(query,buffer,out info)||info!=default)throw new Exception("Disposed live tile navigation");
        }
        var sealedMap=new SceneTileMap(32,cells.Append(new TileCell(0,-1,tile,true,2)));
        using(var world=EngineRuntimeService.StartScene(directory,[robot],null,1,"WASD",tileMap:sealedMap))
        {
            var probe=new NativeBehaviourProbe();world.AttachTrustedBehaviour(robot.Id,probe);
            if(!probe.WorldAccess.TryFindTilePath2D(query,Span<TileNavigationCell>.Empty,out var info)||info.Status!=TileNavigationStatus.Unreachable)
                throw new Exception("Sealed map tile route succeeded");
        }
        return Task.CompletedTask;
    }

    /// <summary>Author a tile-following decoration, round-trip it through persistence and run actual fixed ticks.</summary>
    private async Task VerifyTileRouteDecorationAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Tile route decoration");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string tile="Assets/Sprites/decoration-wall.png";
        Directory.CreateDirectory(Path.Combine(directory,"Assets","Sprites"));
        using(var image=new SKBitmap(4,4)){image.Erase(SKColors.Gray);using var png=image.Encode(SKEncodedImageFormat.Png,100);using var file=File.Create(Path.Combine(directory,tile));png.SaveTo(file);}
        var map=new SceneTileMap(32,Enumerable.Range(-2,5).Where(y=>y!=-1).Select(y=>new TileCell(0,y,tile,true,2)));
        ForgeSceneEntity Create(string name)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},
            new ForgeTransform2D(-32,0,15,1,1));
        var oneWay=Create("One way");var repeat=Create("Round trip");var blocked=Create("Blocked goal");var sealedRoute=Create("No padding");
        var settings=new SceneDecorBehaviour("tile_route",120,0,1,0,2,false);
        repeat=(settings with{RoundTrip=true}).Write(repeat);
        blocked=(settings with{TargetCellX=0}).Write(blocked);
        sealedRoute=(settings with{Padding=0}).Write(sealedRoute);
        var collider=settings.Write(SceneBox2D.Write(Create("Collider"),new SceneBox2D(10,10)));
        scene=map.Write(scene with{Entities=[oneWay,repeat,blocked,sealedRoute,collider]});
        await _projectService.SaveSceneAsync(project,scene);
        await ShowProjectAsync(project);
        RefreshHierarchy(oneWay.Id);
        DecorMode.SelectedIndex=6;
        DecorMovementSpeed.Text="120";DecorTileRouteX.Text="1";DecorTileRouteY.Text="0";DecorTileRoutePadding.Text="17";
        OnDecorBehaviourClick(ApplyDecor,new RoutedEventArgs());
        if(SceneDecorBehaviour.Read(_currentScene!.Entities.Single(e=>e.Id==oneWay.Id)).HasValue)throw new Exception("Invalid tile route padding accepted");
        DecorTileRoutePadding.Text="2";DecorTileRouteRoundTrip.IsChecked=false;
        OnDecorBehaviourClick(ApplyDecor,new RoutedEventArgs());
        var authored=_currentScene!.Entities.Single(e=>e.Id==oneWay.Id);
        if(SceneDecorBehaviour.Read(authored)!=settings||!DecorTileRouteFields.IsVisible||!DecorMovementSpeed.IsVisible||DecorRadius.IsVisible||
            DecorStatus.Text!=EditorLocalization.Get("DecorTileRouteReady")||authored.Components.Single(c=>c.TypeId==SceneDecorBehaviour.TypeId).SchemaVersion!=5)
            throw new Exception("Tile route authoring");
        MoveHistory(false);
        if(SceneDecorBehaviour.Read(_currentScene!.Entities.Single(e=>e.Id==oneWay.Id)).HasValue)throw new Exception("Tile route undo");
        MoveHistory(true);
        await _projectService.SaveSceneAsync(project,_currentScene!);
        var loaded=await _projectService.LoadMainSceneAsync(project);
        if(SceneDecorBehaviour.Read(loaded.Entities.Single(e=>e.Id==oneWay.Id))!=settings)throw new Exception("Tile route persistence");
        var prefab=await _projectService.CreatePrefabAsync(project,"Route decoration",authored);
        var instance=await _projectService.InstantiatePrefabAsync(project,prefab);
        if(SceneDecorBehaviour.Read(instance)!=settings||instance.Id==oneWay.Id)throw new Exception("Tile route prefab");
        RefreshHierarchy(blocked.Id);
        if(DecorStatus.Text!=EditorLocalization.Get("DecorTileRouteNoPath"))throw new Exception("Blocked route authoring status");
        RefreshHierarchy(collider.Id);
        if(ApplyDecor.IsEnabled||DecorTileRouteFields.IsEnabled)throw new Exception("Collider route guard");

        using(var world=EngineRuntimeService.StartScene(directory,loaded.Entities,null,1,"WASD",tileMap:map))
        {
            world.SetPaused(true);
            if(world.BehaviourCount!=4)throw new Exception("Tile route lifecycle");
            bool reached=false,returned=false;
            var previous=new ForgeTransform2D(-32,0,15,1,1);
            for(int tick=0;tick<155;tick++)
            {
                world.Step();
                var poses=world.CaptureSnapshot().ToDictionary(e=>e.Id,e=>e.Transform);
                var a=poses[oneWay.Id];var b=poses[repeat.Id];
                foreach(var pose in new[]{a,b})
                    if(map.IsSolidCell((int)Math.Floor(pose.PositionX/32+.5),(int)Math.Floor(pose.PositionY/32+.5))||
                        Math.Abs(pose.RotationDegrees-15)>.001||pose.ScaleX!=1||pose.ScaleY!=1)throw new Exception("Route entered a blocked cell or changed rotation/scale");
                double distance=Math.Sqrt(Math.Pow(a.PositionX-previous.PositionX,2)+Math.Pow(a.PositionY-previous.PositionY,2));
                if(distance>2.001)throw new Exception("Route exceeded fixed-tick movement limit");
                previous=a;
                if(Math.Abs(b.PositionX-32)<.001&&Math.Abs(b.PositionY)<.001)reached=true;
                if(reached&&Math.Abs(b.PositionX+32)<.001&&Math.Abs(b.PositionY)<.001)returned=true;
                foreach(var id in new[]{blocked.Id,sealedRoute.Id})
                    if(poses[id].PositionX!=-32||poses[id].PositionY!=0)throw new Exception("Unavailable route moved");
            }
            if(Math.Abs(previous.PositionX-32)>.001||Math.Abs(previous.PositionY)>.001||!returned||
                !world.TileMap.Cells.SequenceEqual(map.Cells)||world.DrainBehaviourDiagnostics().Length!=0)
                throw new Exception("One-way/round-trip completion");
        }
    }

    /// <summary>F10 exposes actual confirmed route progress and distinct completed misses without stepping the world.</summary>
    private async Task VerifyTileRouteDiagnosticsAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Tile route diagnostics");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string tile="Assets/Sprites/diagnostic-wall.png";
        Directory.CreateDirectory(Path.Combine(directory,"Assets","Sprites"));
        using(var image=new SKBitmap(4,4)){image.Erase(SKColors.Gray);using var png=image.Encode(SKEncodedImageFormat.Png,100);using var file=File.Create(Path.Combine(directory,tile));png.SaveTo(file);}
        var map=new SceneTileMap(32,[new TileCell(0,1,tile,true,2)]);
        ForgeSceneEntity Create(string name,SceneDecorBehaviour behaviour)=>behaviour.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},new ForgeTransform2D(0,0,0,1,1)));
        var oneWay=Create("One way",new("tile_route",120,0,1,0,0,false));
        var repeat=Create("Return",new("tile_route",120,0,1,0,0,true));
        var blocked=Create("Blocked",new("tile_route",120,0,0,1,0,false));
        scene=map.Write(scene with{Entities=[oneWay,repeat,blocked]});
        await _projectService.SaveSceneAsync(project,scene);
        byte[] source=File.ReadAllBytes(scene.SceneFilePath);
        using var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,1,"WASD",tileMap:map);
        var preview=new RuntimePreviewWindow(directory,world,SceneCamera.Default);
        try
        {
            world.SetPaused(true);preview.SetPlaybackState(true);preview.Render(world.CaptureSnapshot());
            if(preview.ScriptInspection is not null)throw new Exception("Route inspector opened by default");
            world.Step();preview.Render(world.CaptureSnapshot());
            preview.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F10});
            string report=preview.ScriptInspection??throw new Exception("Route script inspector unavailable");
            if(!report.Contains(EditorLocalization.Get("ScriptRouteMoving"))||!report.Contains(EditorLocalization.Get("ScriptRouteBlockedGoal"))||
                !report.Contains(EditorLocalization.Format("ScriptRouteProgress",1,2,EditorLocalization.Get("ScriptRouteOutbound")))||
                !report.Contains(EditorLocalization.Format("ScriptRouteNext",1,0)))throw new Exception("Route inspector progress/miss");
            var snapshot=world.InspectBehaviours().Single(b=>b.Entity.Value==oneWay.Id).Route;
            if(snapshot is not {Reached:1,Count:2,NextCell:{X:1,Y:0}})throw new Exception("Route snapshot cursor");
            for(int i=1;i<17;i++)world.Step();
            preview.Render(world.CaptureSnapshot());
            report=preview.ScriptInspection??"";
            if(!report.Contains(EditorLocalization.Get("ScriptRouteArrived"))||
                !report.Contains(EditorLocalization.Format("ScriptRouteProgress",2,2,EditorLocalization.Get("ScriptRouteOutbound")))||
                !report.Contains(EditorLocalization.Format("ScriptRouteProgress",0,2,EditorLocalization.Get("ScriptRouteReturning"))))
                throw new Exception("Route inspector manual step/return");
            preview.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F10});
            if(preview.ScriptInspection is not null)throw new Exception("Route inspector hide");
            world.Step();preview.Render(world.CaptureSnapshot());
            preview.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F10});
            report=preview.ScriptInspection??"";
            if(!report.Contains(EditorLocalization.Format("ScriptRouteProgress",1,2,EditorLocalization.Get("ScriptRouteReturning")))||
                !report.Contains(EditorLocalization.Format("ScriptRouteNext",0,0))||
                !source.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Route inspector reopen/immutability");
        }
        finally{preview.Close();}
        world.Dispose();
        var game=RuntimePreviewWindow.OpenGame(project.ProjectFilePath,Path.Combine(root.FullName,"Tile route saves"));
        try
        {
            game.Render([]);
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F10});
            if(game.ScriptInspection is not null)throw new Exception("Standalone exposed route diagnostics");
        }
        finally{game.Close();}
    }

    /// <summary>Author a route condition, exercise the editor inspector and scene-copy identity remapping, and read moving endpoints in a real world.</summary>
    private async Task VerifyTileNavigationGraphAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Tile navigation graph");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string tile="Assets/Sprites/navigation-wall.png";
        Directory.CreateDirectory(Path.Combine(directory,"Assets","Sprites"));
        using(var image=new SKBitmap(4,4)){image.Erase(SKColors.DarkGray);using var png=image.Encode(SKEncodedImageFormat.Png,100);using var file=File.Create(Path.Combine(directory,tile));png.SaveTo(file);}
        ForgeSceneEntity Create(string name,double x,double y,bool enabled=true)=>ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=enabled},new ForgeTransform2D(x,y,0,1,1));
        var from=Create("Route start",-32,0);var to=Create("Route goal",32,0);var disabled=Create("Disabled",64,0,false);
        var map=new SceneTileMap(32,Enumerable.Range(-2,5).Where(y=>y!=-1).Select(y=>new TileCell(0,y,tile,true,2)));
        scene=map.Write(scene with{Entities=[from,to,disabled]});
        await _projectService.SaveSceneAsync(project,scene);
        if(!SceneTileNavigation.TryAround(map,-16,-16,16,16,0,out var bounds)||bounds.Start!=new TileNavigationCell(0,0)||
            bounds.Goal!=new TileNavigationCell(1,1)||bounds.Width!=2||bounds.Height!=2||
            SceneTileNavigation.TryAround(map,-10000,0,10000,0,0,out _)||
            SceneTileNavigation.TryAround(map,double.NaN,0,0,0,2,out _))throw new Exception("Route world-to-grid bounds");
        var draft=SceneGraphDraft.Create("Route",[],sceneEntities:ProjectService.GraphEntities(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var yes=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        var route=draft.AddNode(GraphNodeTypes.BranchTileRoute2D,276,250);
        var length=draft.AddNode(GraphNodeTypes.ReadTileRouteLength2D,160,130);
        var lengthVariable=SceneGraphDraft.ReadId(draft.Document.Nodes.Single(n=>n.Id==length),"variable_id")??throw new Exception("Route length variable");
        var no=draft.AddNode(GraphNodeTypes.Message,500,300);
        var timer=draft.AddNode(GraphNodeTypes.Timer,40,250);
        draft.SetProperties(route,"",from.Id,1,otherEntity:to.Id);
        draft.SetProperties(length,"",from.Id,1,otherEntity:to.Id,secondaryOperandVariable:lengthVariable);
        draft.SetProperties(yes,"Reachable",null,0);draft.SetProperties(no,"Blocked",null,0);
        draft.SetProperties(timer,"",null,1,repeat:true);
        draft.Disconnect(start,"out");draft.Connect(start,"out",length);draft.Connect(timer,"out",length);draft.Connect(length,"out",route);
        draft.Connect(route,"true",yes);draft.Connect(route,"false",no);draft.Connect(no,"out",end);
        var saved=draft.Document;
        try{draft.SetProperties(route,"",from.Id,17,otherEntity:to.Id);throw new Exception("Invalid padding accepted");}
        catch(InvalidOperationException e)when(e.Message==EditorLocalization.Get("GraphTileRouteInvalid")){}
        try{draft.SetProperties(route,"",from.Id,1,otherEntity:disabled.Id);throw new Exception("Disabled route endpoint accepted");}
        catch(InvalidOperationException e)when(e.Message==EditorLocalization.Get("GraphTileRouteInvalid")){}
        if(!ReferenceEquals(saved,draft.Document)||GraphEditorWindow.PaletteCategory(GraphNodeTypes.BranchTileRoute2D)!=4)
            throw new Exception("Route draft rejection or palette");
        var asset=await ProjectService.SaveSceneGraphAsync(project,scene,saved,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        var dialog=new GraphEditorWindow(project,scene,source);var opened=dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            var search=dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText");
            search.Text=route.ToString("D");await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            var first=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="RayFromInput");
            var second=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="RayToInput");
            TextBox Padding()=>dialog.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="TileRoutePaddingInput");
            if(first.Items.Count!=2||second.Items.Count!=1||Padding().Text!="1"||
                !first.SelectedItem!.ToString()!.Contains("Route start")||!second.SelectedItem!.ToString()!.Contains("Route goal"))
                throw new Exception("Tile route inspector");
            Padding().Text="2";Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Padding().Text!="2")throw new Exception("Route padding apply");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Padding().Text!="1")throw new Exception("Route padding undo");
            CaptureTestWindow(dialog,"tile-navigation-graph");
            search.Text=length.ToString("D");await Task.Delay(80);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            var variable=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="TileRouteVariableInput");
            if(variable.SelectedItem is null||Padding().Text!="1")throw new Exception("Route length destination UI");
            Padding().Text="2";Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Padding().Text!="2")throw new Exception("Route length padding apply");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Padding().Text!="1")throw new Exception("Route length undo");
        }
        finally{if(dialog.IsVisible)dialog.Close(false);await opened;}
        if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=source?.Digest)throw new Exception("Route dialog changed source");
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Route copy");
        var copied=await ProjectService.LoadSceneGraphAsync(project,copy);
        var copiedRoute=copied?.Document.Nodes.Single(n=>n.Id==route)??throw new Exception("Copied route absent");
        if(SceneGraphDraft.ReadId(copiedRoute,"entity_id")!=copy.Entities.Single(e=>e.Name==from.Name).Id||
            SceneGraphDraft.ReadId(copiedRoute,"other_entity_id")!=copy.Entities.Single(e=>e.Name==to.Name).Id||
            SceneGraphDraft.ReadId(copiedRoute,"entity_id")==from.Id)throw new Exception("Route copy endpoints");
        var copiedLength=copied?.Document.Nodes.Single(n=>n.Id==length)??throw new Exception("Copied route length absent");
        if(SceneGraphDraft.ReadId(copiedLength,"entity_id")!=copy.Entities.Single(e=>e.Name==from.Name).Id||
            SceneGraphDraft.ReadId(copiedLength,"other_entity_id")!=copy.Entities.Single(e=>e.Name==to.Name).Id||
            SceneGraphDraft.ReadId(copiedLength,"variable_id")!=lengthVariable)throw new Exception("Route length copy references");
        int? ReadLength(EngineRuntimeService world)=>world.InspectLogic()?.Variables.Single(v=>v.Id==lengthVariable).Value;
        using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,1,"WASD",graph:asset.Compiled,tileMap:map))
        {
            if(world.LogicStatus!="Reachable"||ReadLength(world)!=4)throw new Exception("Graph did not find detour or length: "+world.LogicStatus);
            world.SetPaused(true);
            var target=new NativeBehaviourProbe();world.AttachTrustedBehaviour(to.Id,target);
            var pose=target.Entity.Get<Transform2D>();
            target.Entity.Set(pose with{X=0});world.Step();
            if(world.LogicStatus!="Blocked"||ReadLength(world)!=-1)throw new Exception("Graph did not read blocked live goal: "+world.LogicStatus);
            target.Entity.Set(pose with{X=-32});world.Step();
            if(world.LogicStatus!="Reachable"||ReadLength(world)!=0)throw new Exception("Same-cell route length");
            target.Entity.Set(pose);world.Step();
            if(world.LogicStatus!="Reachable"||ReadLength(world)!=4)throw new Exception("Graph did not restore live goal");
            target.Entity.Set(pose with{X=5000});world.Step();
            if(world.InspectLogic()?.Error?.Contains("GRAPH_NAVIGATION")!=true||ReadLength(world)!=4)throw new Exception("Oversized route not diagnosed");
        }
        draft.SetProperties(route,"",from.Id,0,otherEntity:to.Id);
        draft.SetProperties(length,"",from.Id,0,otherEntity:to.Id,secondaryOperandVariable:lengthVariable);
        using(var narrow=EngineRuntimeService.StartScene(directory,scene.Entities,null,1,"WASD",graph:draft.Compile(),tileMap:map))
            if(narrow.LogicStatus!="Blocked"||ReadLength(narrow)!=-1)throw new Exception("Zero padding should not reach detour");
    }

    /// <summary>Selected authored routes draw one noninteractive guide, reuse the query across camera changes and never alter scene files.</summary>
    private async Task VerifyTileRouteGuideAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Tile route viewport guide");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string tile="Assets/Sprites/guide-wall.png";
        Directory.CreateDirectory(Path.Combine(directory,"Assets","Sprites"));
        using(var image=new SKBitmap(4,4)){image.Erase(SKColors.Gray);using var png=image.Encode(SKEncodedImageFormat.Png,100);using var file=File.Create(Path.Combine(directory,tile));png.SaveTo(file);}
        var map=new SceneTileMap(32,Enumerable.Range(-2,5).Where(y=>y!=-1).Select(y=>new TileCell(0,y,tile,true,2)));
        var courier=new SceneDecorBehaviour("tile_route",120,0,1,0,1,false).Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Guide courier",Enabled=true},new ForgeTransform2D(-35,0,0,1,1)));
        var other=new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Other",Enabled=true};
        scene=map.Write(scene with{Entities=[courier,other]});
        await _projectService.SaveSceneAsync(project,scene);
        await ShowProjectAsync(project);
        for(int i=0;i<80&&SceneCanvas.Bounds.Width<=0;i++)await Task.Delay(25);
        if(SceneCanvas.Bounds.Width<=0)throw new Exception("Route guide viewport was not laid out");
        DecorTileRouteGuide.IsChecked=true;RefreshHierarchy(courier.Id);RenderScene();
        TileRouteGuideCanvas Guide()=>SceneCanvas.Children.OfType<TileRouteGuideCanvas>().Single();
        var guide=Guide();var data=guide.Data;
        if(guide.IsHitTestVisible||data.Status!=TileNavigationStatus.Found||data.Steps!=4||data.Segments.Count!=4||
            data.Start!=new Point(-35,0)||data.Goal!=new Point(32,0)||
            data.Segments[0]!=new TileRouteGuideSegment(new Point(-35,0),new Point(-32,0)))
            throw new Exception("Viewport route guide path or compressed runs");
        var source=File.ReadAllBytes(scene.SceneFilePath);var before=_currentScene;
        double oldZoom=_cameraZoom;var oldOffset=_cameraOffset;
        _cameraZoom=1.5;_cameraOffset=new Point(20,30);RenderScene();
        if(!ReferenceEquals(Guide().Data,data)||!ReferenceEquals(before,_currentScene))
            throw new Exception("Camera change rebuilt route or changed scene");
        DecorTileRouteGuide.IsChecked=false;OnDecorTileRouteGuideClick(DecorTileRouteGuide,new RoutedEventArgs());
        if(SceneCanvas.Children.OfType<TileRouteGuideCanvas>().Any())throw new Exception("Route viewport toggle");
        DecorTileRouteGuide.IsChecked=true;OnDecorTileRouteGuideClick(DecorTileRouteGuide,new RoutedEventArgs());
        if(!ReferenceEquals(Guide().Data,data))throw new Exception("Route guide toggle rebuilt query");
        RefreshHierarchy(other.Id);RenderScene();
        if(SceneCanvas.Children.OfType<TileRouteGuideCanvas>().Any())throw new Exception("Route guide appeared for another entity");
        RefreshHierarchy(courier.Id);
        DecorTileRouteX.Text="0";DecorTileRouteY.Text="0";
        OnDecorBehaviourClick(ApplyDecor,new RoutedEventArgs());RenderScene();
        if(Guide().Data.Status!=TileNavigationStatus.BlockedGoal||Guide().Data.Segments.Count!=0||
            Guide().Data.Goal!=new Point(0,0)||ReferenceEquals(Guide().Data,data))
            throw new Exception("Blocked route guide drew a false route or retained cache");
        MoveHistory(false);RenderScene();
        if(Guide().Data.Status!=TileNavigationStatus.Found||Guide().Data.Steps!=4||
            !source.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||!SceneTileMap.Read(_currentScene).Cells.SequenceEqual(map.Cells))
            throw new Exception("Guide undo/source immutability");
        _cameraZoom=oldZoom;_cameraOffset=oldOffset;RenderScene();
    }

    /// <summary>Pick the route goal with actual pointer controls, preserve the full query on paging and commit only through Apply.</summary>
    /// <summary>Catalog route presets reuse visual goal selection; cancellation and an unreachable cell never edit the scene.</summary>
    private async Task VerifyMechanicTileRoutesAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Mechanic tile routes");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string tile="Assets/Sprites/mechanic-wall.png";
        Directory.CreateDirectory(Path.Combine(directory,"Assets","Sprites"));
        using(var image=new SKBitmap(4,4)){image.Erase(SKColors.Gray);using var png=image.Encode(SKEncodedImageFormat.Png,100);using var file=File.Create(Path.Combine(directory,tile));png.SaveTo(file);}
        var map=new SceneTileMap(32,[new TileCell(0,0,tile,true,2)]);
        var npc=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Courier",Enabled=true},
            new ForgeTransform2D(-32,0,0,1,1));
        scene=map.Write(new ScenePlayer(null,ScenePlayer.DefaultSpeed).Write(scene with{Entities=[npc]}));
        await _projectService.SaveSceneAsync(project,scene);
        await ShowProjectAsync(project);RefreshHierarchy(npc.Id);ResetHistory();RefreshHierarchy(npc.Id);
        var original=_currentScene!;
        static async Task Until(Func<bool> ready,string error)
        {
            for(int i=0;i<150;i++){if(ready())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        T Control<T>(Window w,string name) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task Configure(string id,TileNavigationCell? goal,bool replace=false,double speed=90,int padding=8)
        {
            var task=ShowMechanicsAsync();
            await Until(()=>OwnedWindows.OfType<MechanicsWindow>().Any(w=>w.IsVisible),"Route preset catalog missing");
            var window=OwnedWindows.OfType<MechanicsWindow>().Single(w=>w.IsVisible);
            TileRoutePickerWindow? picker=null;
            try
            {
                var preset=MechanicPreset.All.Single(p=>p.Id==id);
                Control<ComboBox>(window,"MechanicCategories").SelectedIndex=0;
                Control<ListBox>(window,"MechanicList").SelectedItem=preset;
                await Task.Delay(50);
                var approve=Control<CheckBox>(window,"MechanicReplacementConfirm");
                if(approve.IsVisible!=replace)throw new Exception("Route replacement visibility");
                if(replace)approve.IsChecked=true;
                Control<TextBox>(window,"MechanicValue").Text=speed.ToString(System.Globalization.CultureInfo.InvariantCulture);
                Control<TextBox>(window,"MechanicExtra").Text=padding.ToString(System.Globalization.CultureInfo.InvariantCulture);
                await Task.Delay(50);
                var apply=Control<Button>(window,"MechanicApply");
                if(!apply.IsEnabled||!Equals(apply.Content,EditorLocalization.Get("PresetConfigureRoute")))
                    throw new Exception("Route preset invalid fields");
                CaptureTestWindow(window,"mechanics-tile-route");
                apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>OwnedWindows.OfType<TileRoutePickerWindow>().Any(w=>w.IsVisible),"Nested route picker missing");
                picker=OwnedWindows.OfType<TileRoutePickerWindow>().Single(w=>w.IsVisible);
                if(goal is{} target)
                {
                    var surface=Control<Control>(picker,"RoutePickSurface");var page=picker.PageOrigin;
                    var point=surface.TranslatePoint(new Point((target.X-page.X+.5)*TileRoutePickerWindow.PixelCell,
                        (target.Y-page.Y+.5)*TileRoutePickerWindow.PixelCell),picker)??throw new Exception("Route selector layout");
                    surface.RaiseEvent(new PointerPressedEventArgs(surface,new Pointer(71,PointerType.Mouse,true),picker,point,1,
                        new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.None,1));
                    if(picker.Goal!=target)throw new Exception("Route selector pointer did not select target");
                    Control<Button>(picker,"RoutePickChoose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                else Control<Button>(picker,"RoutePickCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(await Task.WhenAny(task,Task.Delay(5000))!=task)throw new Exception("Route preset timeout");
            }
            finally
            {
                if(picker?.IsVisible==true)picker.Close(null);
                if(window.IsVisible)window.Close();
                await task;
            }
        }
        await Configure("TileRoute",null);
        await Configure("TileRoute",new(0,0));
        await Configure("TileRoute",new(-1,0));
        if(!ReferenceEquals(original,_currentScene)||_history.CanUndo)throw new Exception("Invalid/cancelled route changed scene");
        await Configure("TileRoute",new(1,0),speed:125,padding:2);
        var expected=new SceneDecorBehaviour("tile_route",125,0,1,0,2,false);
        if(SceneDecorBehaviour.Read(_currentScene!.Entities.Single())!=expected||
            !SceneTileMap.Read(_currentScene).Cells.SequenceEqual(map.Cells))throw new Exception("Route not applied exactly");
        var authored=_currentScene;
        await Configure("TileRoute",new(1,0),speed:125,padding:2);
        if(!ReferenceEquals(authored,_currentScene))throw new Exception("Same route created history");
        var preset=MechanicPreset.All.Single(p=>p.Id=="TileRoute");
        if(preset.Initial(_currentScene,_currentScene.Entities.Single())!=(125d,2d,true))throw new Exception("Route numeric settings lost");
        await Configure("TilePatrol",new(1,0),replace:true,speed:125,padding:2);
        if(SceneDecorBehaviour.Read(_currentScene!.Entities.Single())!=(expected with{RoundTrip=true}))throw new Exception("Patrol not applied");
        MoveHistory(false);
        if(!ReferenceEquals(authored,_currentScene))throw new Exception("Patrol undo not atomic");
        MoveHistory(false);
        if(!ReferenceEquals(original,_currentScene)||_history.CanUndo)throw new Exception("Route undo not atomic");
        var blocked=SceneBox2D.Write(npc,new SceneBox2D(16,16));
        if(preset.Unavailable(scene,blocked,false,false)!="PresetConflict"||
            preset.Unavailable(scene,npc with{Enabled=false},false,false)!="PresetRouteDisabled")throw new Exception("Route protections lost");
    }

    private async Task VerifyTileRoutePickerAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Tile route visual picker");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string tile="Assets/Sprites/picker-wall.png";
        Directory.CreateDirectory(Path.Combine(directory,"Assets","Sprites"));
        using(var image=new SKBitmap(4,4)){image.Erase(SKColors.Gray);using var png=image.Encode(SKEncodedImageFormat.Png,100);using var file=File.Create(Path.Combine(directory,tile));png.SaveTo(file);}
        var map=new SceneTileMap(32,Enumerable.Range(-2,5).Where(y=>y!=-1).Select(y=>new TileCell(0,y,tile,true,2)));
        var courier=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Picker courier",Enabled=true},
            new ForgeTransform2D(-32,0,0,1,1));
        scene=map.Write(scene with{Entities=[courier]});
        await _projectService.SaveSceneAsync(project,scene);
        await ShowProjectAsync(project);RefreshHierarchy(courier.Id);
        DecorMode.SelectedIndex=6;
        DecorMovementSpeed.Text="120";DecorTileRouteX.Text="-1";DecorTileRouteY.Text="0";DecorTileRoutePadding.Text="1";
        var before=_currentScene;
        byte[] source=File.ReadAllBytes(scene.SceneFilePath);
        async Task Until(Func<bool> ready,string error)
        {
            for(int i=0;i<80;i++){if(ready())return;await Task.Delay(25);}
            throw new Exception(error);
        }
        async Task<TileRoutePickerWindow> Open()
        {
            DecorTileRoutePick.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>OwnedWindows.OfType<TileRoutePickerWindow>().Any(w=>w.IsVisible),"Route picker did not open");
            var window=OwnedWindows.OfType<TileRoutePickerWindow>().Single(w=>w.IsVisible);
            await Until(()=>window.GetVisualDescendants().OfType<Control>().Any(c=>c.Name=="RoutePickSurface"&&c.Bounds.Width>0),
                "Route picker surface was not laid out");
            return window;
        }
        void Click(TileRoutePickerWindow window,string name)=>
            window.GetVisualDescendants().OfType<Button>().Single(b=>b.Name==name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Pick(TileRoutePickerWindow window,TileNavigationCell cell,bool left=true)
        {
            var surface=window.GetVisualDescendants().OfType<Control>().Single(c=>c.Name=="RoutePickSurface");
            var page=window.PageOrigin;
            var point=surface.TranslatePoint(new Point((cell.X-page.X+.5)*TileRoutePickerWindow.PixelCell,
                (cell.Y-page.Y+.5)*TileRoutePickerWindow.PixelCell),window)??throw new Exception("Picker surface layout");
            var pointer=new Pointer(71,PointerType.Mouse,true);
            surface.RaiseEvent(new PointerPressedEventArgs(surface,pointer,window,point,1,
                new PointerPointProperties(left?RawInputModifiers.LeftMouseButton:RawInputModifiers.RightMouseButton,
                    left?PointerUpdateKind.LeftButtonPressed:PointerUpdateKind.RightButtonPressed),KeyModifiers.None,1));
        }
        var picker=await Open();
        try
        {
            if(picker.Goal!=new TileNavigationCell(-1,0)||picker.RouteInfo is not {Status:TileNavigationStatus.Found,RequiredCount:1})
                throw new Exception("Visual picker initial route");
            Pick(picker,new(1,0));
            if(picker.Goal!=new TileNavigationCell(1,0)||picker.RouteInfo is not {Status:TileNavigationStatus.Found,RequiredCount:5})
                throw new Exception("Visual picker full route");
            var initialPage=picker.PageOrigin;var route=picker.RouteInfo;
            Click(picker,"RoutePickRight");
            if(picker.PageOrigin==initialPage||picker.RouteInfo!=route||picker.Goal!=new TileNavigationCell(1,0))
                throw new Exception("Visual picker paging changed route");
            Click(picker,"RoutePickStart");
            Pick(picker,new(0,0),left:false);
            if(picker.Goal!=new TileNavigationCell(1,0))throw new Exception("Non-left picker input changed goal");
            Pick(picker,new(0,0));
            if(picker.RouteInfo.Status!=TileNavigationStatus.BlockedGoal)throw new Exception("Visual picker blocked goal missing");
            Click(picker,"RoutePickCancel");
            await Until(()=>!picker.IsVisible,"Route picker cancel did not close");
        }
        finally{if(picker.IsVisible)picker.Close(null);}
        if(!ReferenceEquals(before,_currentScene)||DecorTileRouteX.Text!="-1"||DecorTileRouteY.Text!="0")
            throw new Exception("Visual picker cancel mutated inspector or scene");
        picker=await Open();
        try
        {
            Pick(picker,new(1,0));
            Click(picker,"RoutePickChoose");
            await Until(()=>DecorTileRouteX.Text=="1"&&DecorTileRouteY.Text=="0","Route picker result not returned to inspector");
        }
        finally{if(picker.IsVisible)picker.Close(null);}
        if(!ReferenceEquals(before,_currentScene)||!source.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||
            !SceneTileMap.Read(_currentScene).Cells.SequenceEqual(map.Cells))
            throw new Exception("Visual picker directly changed authored map or scene");
        OnDecorBehaviourClick(ApplyDecor,new RoutedEventArgs());
        if(SceneDecorBehaviour.Read(_currentScene!.Entities.Single(e=>e.Id==courier.Id))!=new SceneDecorBehaviour("tile_route",120,0,1,0,1,false))
            throw new Exception("Visual picker Apply did not preserve draft configuration");
        MoveHistory(false);
        if(SceneDecorBehaviour.Read(_currentScene!.Entities.Single(e=>e.Id==courier.Id)).HasValue)
            throw new Exception("Visual picker required more than one Undo");
    }

    /// <summary>The route lab is independently editable, uses a real repeating route and cleanly stops if its gate is closed.</summary>
    private async Task VerifyTileRouteLabAsync(DirectoryInfo root)
    {
        string source=Path.GetFullPath("samples/2D-Demo");
        var original=File.ReadAllBytes(Path.Combine(source,"Scenes/Main.forgeScene"));
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Лаборатория маршрутов",source,routeLab:true);
        var scene=await _projectService.LoadMainSceneAsync(project);
        var map=SceneTileMap.Read(scene);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        var player=ScenePlayer.Read(scene);
        var robot=scene.Entities.Single(e=>e.Id==player.Id);
        var courier=scene.Entities.Single(e=>SceneDecorBehaviour.Read(e) is {Mode:"tile_route"});
        var route=SceneDecorBehaviour.Read(courier)!.Value;
        var target=scene.Entities.Single(e=>e.Name==EditorLocalization.Get("RouteLabDestination"));
        var targetPose=ForgeSceneTransform2D.Read(target);
        if(scene.Name!=EditorLocalization.Get("RouteLabName")||scene.Entities.Length!=4||map.CellSize!=48||
            route!=new SceneDecorBehaviour("tile_route",240,0,6,2,2,true)||targetPose.PositionX!=288||targetPose.PositionY!=96||
            SceneBox2D.Read(courier) is not null||SceneBox2D.Read(target) is not null||courier.Id==robot.Id||
            !original.SequenceEqual(File.ReadAllBytes(Path.Combine(source,"Scenes/Main.forgeScene")))||
            !File.ReadAllText(Path.Combine(directory,"README.md")).Contains(EditorLocalization.Get("RouteLabInstructions"))||
            !Directory.EnumerateFiles(Path.Combine(directory,"Prefabs"),"RouteCourier*").Any())
            throw new Exception("Route lab project/asset/source isolation");
        var graph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Route lab graph missing");
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия маршрутов");
        var copiedCourier=copy.Entities.Single(e=>SceneDecorBehaviour.Read(e) is {Mode:"tile_route"});
        if(copiedCourier.Id==courier.Id||SceneDecorBehaviour.Read(copiedCourier)!=route||!SceneTileMap.Read(copy).Cells.SequenceEqual(map.Cells))
            throw new Exception("Route lab scene copy");
        using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,robot,player.Speed,"WASD",graph:graph.Compiled,hud:SceneHud.Read(scene),tileMap:map))
        {
            world.SetPaused(true);
            bool arrived=false,returned=false;
            for(int tick=0;tick<315;tick++)
            {
                world.Step();
                var poses=world.CaptureSnapshot().ToDictionary(e=>e.Id,e=>e.Transform);
                var pose=poses[courier.Id];var playerPose=poses[robot.Id];
                if(map.IsSolidCell((int)Math.Floor(pose.PositionX/48+.5),(int)Math.Floor(pose.PositionY/48+.5))||
                    playerPose.PositionX!=-288||playerPose.PositionY!=0||world.CollectedCount!=0)
                    throw new Exception("Route lab moved player, entered blocked cell or triggered exit");
                if(Math.Abs(pose.PositionX-288)<.001&&Math.Abs(pose.PositionY-96)<.001)arrived=true;
                if(arrived&&Math.Abs(pose.PositionX+288)<.001&&Math.Abs(pose.PositionY-96)<.001)returned=true;
            }
            if(!returned||world.DrainBehaviourDiagnostics().Length!=0)throw new Exception("Route lab round trip");
        }
        var closedMap=new SceneTileMap(48,map.Cells.Select(c=>c.X==0&&c.Y==2&&c.Layer==0?c with{Solid=true}:c));
        using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,robot,player.Speed,"WASD",tileMap:closedMap))
        {
            world.SetPaused(true);for(int i=0;i<30;i++)world.Step();
            var pose=world.CaptureSnapshot().Single(e=>e.Id==courier.Id).Transform;
            var diagnostic=world.InspectBehaviours().Single(b=>b.Entity.Value==courier.Id).Route;
            if(pose.PositionX!=-288||pose.PositionY!=96||diagnostic is not {State:ProjectForge.ManagedRuntime.TileRouteTravelState.NoRoute,PathStatus:TileNavigationStatus.Unreachable})
                throw new Exception("Closed lab gate did not stop route");
        }
    }

    /// <summary>Open the bundled tile maze, show F8 colliders and navigate an actual route to the exit.</summary>
    private async Task VerifyTileMazeExampleAsync(DirectoryInfo root)
    {
        string source=Path.GetFullPath("samples/2D-Demo");
        byte[] sourceBytes=File.ReadAllBytes(Path.Combine(source,"Scenes/Main.forgeScene"));
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Тайловый лабиринт",source,tileMapExample:true);
        var scene=await _projectService.LoadMainSceneAsync(project);
        var player=ScenePlayer.Read(scene);
        var robot=scene.Entities.Single(e=>e.Id==player.Id);
        var map=SceneTileMap.Read(scene);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        if(scene.Entities.Length!=2||map.Cells.Count!=193||map.Cells.Count(c=>c.Layer>=1)!=6||map.CollisionRects.Count is <3 or >12||map.Assets.SingleOrDefault()!="Assets/Sprites/TileMaze-Atlas.png"||!map.HasRegions||
            map.Cells.Select(c=>c.Region).Distinct().Count()!=6||map.Cells.Any(c=>c.Region is null)||
            scene.Entities.Count(e=>SceneBox2D.Read(e) is {TriggerAction:3})!=1||
            !sourceBytes.SequenceEqual(File.ReadAllBytes(Path.Combine(source,"Scenes/Main.forgeScene")))||
            Directory.EnumerateFiles(Path.Combine(source,"Assets/Sprites"),"TileMaze-*.png").Any()||
            Directory.EnumerateFiles(Path.Combine(directory,"Assets/Sprites"),"TileMaze-*.png").Count()!=1)
            throw new Exception("Tile maze template or source isolation");
        var atlas=map.Assets.Single();
        SceneTileMap.ValidateAssets(directory,scene);
        using(var image=SKBitmap.Decode(Path.Combine(directory,atlas)))
        {
            if(image.Width!=144||image.Height!=96||image.GetPixel(24,24)!=new SKColor(31,43,54)||
                image.GetPixel(72,24)!=new SKColor(37,49,60)||
                image.GetPixel(120,24)!=new SKColor(35,64,78)||
                image.GetPixel(24,72).Alpha!=0||image.GetPixel(4,53).Alpha!=255||
                image.GetPixel(72,72).Alpha!=0||image.GetPixel(72,49).Alpha!=255||
                image.GetPixel(120,72).Alpha!=0||image.GetPixel(101,52).Alpha!=255)
                throw new Exception("Maze atlas source pixels or transparent decorations");
        }
        // Sample an authored wall region in the actual dialog, restore its non-square 3×2 grid.
        var dialog=new TileMapEditorWindow(map,directory,[atlas],atlas);
        var opened=dialog.ShowDialog<SceneTileMap?>(this);
        try
        {
            await Task.Delay(100);
            var surface=dialog.GetVisualDescendants().OfType<Control>().Single(c=>c.Name=="TileMapSurface");
            var point=surface.TranslatePoint(new Point(4.5*TileMapEditorWindow.PixelCell,4.5*TileMapEditorWindow.PixelCell),dialog)
                ?? throw new Exception("Maze tile surface layout");
            var pointer=new Pointer(49,PointerType.Mouse,true);
            surface.RaiseEvent(new PointerPressedEventArgs(surface,pointer,dialog,point,1,
                new PointerPointProperties(RawInputModifiers.MiddleMouseButton,PointerUpdateKind.MiddleButtonPressed),KeyModifiers.None,1));
            Button ButtonNamed(string name)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Name==name);
            ButtonNamed("TileMapAtlas").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            var atlasDialog=dialog.OwnedWindows.OfType<TileAtlasWindow>().Single();
            var cols=atlasDialog.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="TileAtlasColumns");
            var rows=atlasDialog.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="TileAtlasRows");
            var status=atlasDialog.GetVisualDescendants().OfType<TextBlock>().Single(c=>c.Name=="TileAtlasStatus");
            if(cols.Text!="3"||rows.Text!="2"||status.Text?.Contains(EditorLocalization.Format("TileAtlasSelected",3,1))!=true)
                throw new Exception("Maze eyedropper non-square atlas selection");
            CaptureTestWindow(atlasDialog,"tile-map-maze-atlas");
            atlasDialog.Close(null);
            await Task.Delay(50);
            ButtonNamed("TileMapNextRegion").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CaptureTestWindow(dialog,"tile-map-maze-brush");
        }
        finally {if(dialog.IsVisible) dialog.Close(null);}
        if(await opened is not null) throw new Exception("Cancelled maze brush altered map");
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия лабиринта");
        if(copy.SceneId==scene.SceneId||!SceneTileMap.Read(copy).Cells.SequenceEqual(map.Cells))
            throw new Exception("Tile maze copied scene");
        var graph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Maze navigation graph");
        var lengthId=graph.Document.Variables.Single(v=>v.Name==EditorLocalization.Get("TileMazeRouteLength")).Id;
        var reachableId=graph.Document.Variables.Single(v=>v.Name==EditorLocalization.Get("TileMazeReachable")).Id;
        var copiedGraph=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("Maze graph copy");
        var copiedLength=copiedGraph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.ReadTileRouteLength2D);
        if(SceneGraphDraft.ReadId(copiedLength,"entity_id")!=ScenePlayer.Read(copy).Id||SceneGraphDraft.ReadId(copiedLength,"variable_id")!=lengthId)
            throw new Exception("Maze navigation remapping");
        using var world=EngineRuntimeService.StartScene(directory,scene.Entities,robot,player.Speed,
            SceneMovementKeys.Read(scene),graph:graph.Compiled,hud:SceneHud.Read(scene),tileMap:map);
        int Counter(Guid id)=>world.InspectLogic()!.Variables.Single(v=>v.Id==id).Value;
        if(Counter(lengthId)!=16||Counter(reachableId)!=1||SceneHud.Read(scene)?.Texts.Count(t=>t.Binding?.Source==ProjectForge.GameUI.HudValueSource.GraphInt)!=2)
            throw new Exception("Maze initial navigation HUD");
        world.SetPaused(true);
        var preview=new RuntimePreviewWindow(directory,world,SceneCamera.Read(scene));
        preview.Show();
        try
        {
            await Task.Delay(130);
            preview.SetPlaybackState(true);
            preview.Render(world.CaptureSnapshot());
            await Task.Delay(150);
            if(!preview.GetVisualDescendants().OfType<TileMapCanvas>().Where(c=>c.Bounds.Width>0&&c.Bounds.Height>0).Select(c=>c.Foreground).SequenceEqual([false,true]))
                throw new Exception("Tile maze canvas was not arranged");
            CaptureTestWindow(preview,"tile-map-maze");
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent=KeyDownEvent,Key=Key.F8 });
            if(!preview.PhysicsVisible||preview.VisibleParts!=map.CollisionRects.Count+2||
                !preview.GetVisualDescendants().OfType<TileMapCanvas>().Any())
                throw new Exception("F8 generated maze geometry");
            await Task.Delay(150);
            CaptureTestWindow(preview,"tile-map-maze-collisions");
            world.SetPreviewFocus(true);
            void Walk(int key,int ticks)
            {
                world.SetMovementKey(key,true);
                for(int i=0;i<ticks;i++) world.Step();
                world.SetMovementKey(key,false);
            }
            Walk(3,100);
            var blocked=world.CaptureSnapshot().Single(e=>e.Id==robot.Id).Transform;
            if(Counter(lengthId)>=16||Counter(lengthId)<0||Counter(reachableId)!=1)throw new Exception("Maze live navigation HUD");
            if(blocked.PositionX < -40||blocked.PositionX > -34||world.GameWon)
                throw new Exception("Maze central wall did not block");
            Walk(2,32);Walk(3,106);Walk(0,32);
            if(!world.GameWon) throw new Exception("Maze route through openings did not reach exit");
            preview.Render(world.CaptureSnapshot());
            if(!SceneTileMap.Read(await _projectService.LoadMainSceneAsync(project)).Cells.SequenceEqual(map.Cells))
                throw new Exception("Simulation changed authored maze");
        }
        finally { preview.Close(); }
        Console.WriteLine("Tile maze template: single atlas, editable layers, restored 3×2 selection, duplicate, route and F8 generated bodies PASS");
    }

}
