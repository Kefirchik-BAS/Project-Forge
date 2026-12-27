using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Dictionary<string, ulong> _gpuTextures = new(StringComparer.OrdinalIgnoreCase);
    private readonly ForgeSpriteDraw[] _commands = new ForgeSpriteDraw[4096];
    private readonly ForgeSpriteRegionDraw[] _regionCommands=new ForgeSpriteRegionDraw[4096];
    private long _textureBytes;
    internal int SubmittedSprites { get; private set; }
    internal int UploadedImageCount => _gpuTextures.Keys.Count(path=>path.Length>0);
    internal bool UploadedImage => UploadedImageCount>0;
#if FORGE_EDITOR_TEST
    /// <summary>Checks diagnostic submissions without exposing mutable command storage.</summary>
    internal bool HasSubmittedTint(uint rgba, uint? flags = null)
    {
        for (int i = 0; i < SubmittedSprites; i++)
            if (_commands[i].Rgba == rgba && (!flags.HasValue || _commands[i].Flags == flags)) return true;
        return false;
    }
#endif

    /// <summary>Converts a decoded asset once to straight-alpha RGBA and caches its device handle.</summary>
    private unsafe ulong TextureFor(string path, Bitmap? bitmap)
    {
        if (_gpuTextures.TryGetValue(path, out var existing)) return existing;
        var size = bitmap?.PixelSize ?? new PixelSize(1, 1);
        var bytes = checked(size.Width * size.Height * 4);
        if (_textureBytes + bytes > 256L * 1024 * 1024)
            throw new InvalidOperationException("GPU preview texture budget exceeded (256 MiB).");
        byte[] pixels = [255, 255, 255, 255];
        if (bitmap is not null)
        {
            pixels = new byte[bytes];
            if (bitmap.Format != PixelFormat.Bgra8888 && bitmap.Format != PixelFormat.Rgba8888)
                throw new NotSupportedException($"Unsupported pixel format: {bitmap.Format}");
            fixed (byte* data = pixels)
                bitmap.CopyPixels(new PixelRect(0, 0, size.Width, size.Height), (IntPtr)data, bytes, size.Width * 4);
            var bgra = bitmap.Format == PixelFormat.Bgra8888;
            var premultiplied = bitmap.AlphaFormat == AlphaFormat.Premul;
            for (int i = 0; i < bytes; i += 4)
            {
                if (bgra) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
                int alpha = pixels[i + 3];
                if (!premultiplied || alpha == 0 || alpha == 255) continue;
                for (int channel = i; channel < i + 3; channel++)
                    pixels[channel] = (byte)Math.Min(255, (pixels[channel] * 255 + alpha / 2) / alpha);
            }
        }
        var texture = _runtimeService.UploadSprite((uint)size.Width, (uint)size.Height, pixels);
        _gpuTextures.Add(path, texture);
        _textureBytes += bytes;
        return texture;
    }

    private GpuMeshDemo? _gpuMeshDemo;
    private float _meshAngle;
    internal int SubmittedMeshIndices { get; private set; }
    internal int NativeMeshFrames { get; private set; }

    /// <summary>Enables the temporary 3D diagnostic scene before the native surface is created.</summary>
    internal void Enable3DDiagnostic() => _gpuMeshDemo = new GpuMeshDemo();

    /// <summary>Submits only authored demo geometry, with no dependency on sprite resources.</summary>
    private void RenderMeshDiagnostic(double seconds)
    {
        if (_gpuMeshDemo is not { } mesh) return;
        if (double.IsFinite(seconds)) _meshAngle = (_meshAngle+(float)(Math.Clamp(seconds,0,.1)*.9))%MathF.Tau;
        mesh.Update(_meshAngle);
        _runtimeService.RenderNativeMeshFrame(mesh.Camera,mesh.Vertices,mesh.Indices);
        SubmittedMeshIndices = mesh.Indices.Length;
        SubmittedSprites = 0;
        NativeMeshFrames++;
    }

    /// <summary>Uploads missing assets before opening the frame, preserving ECS snapshot order.</summary>
    private void RenderSprites(double seconds)
    {
        try
        {
            if (_gpuMeshDemo is not null) { RenderMeshDiagnostic(seconds); return; }
            int count = 0, drawables = 0;
            var center = CameraCenter;
            var map = _runtimeService.TileMap;
            // One classification pass, with exactly the same visibility predicate and feature flags as submission.
            bool mirrored = map.HasMirrored, additive = false, regions = map.HasRegions;
            for (int i = 0; i < _lastSnapshot.Count; i++)
            {
                var item = _lastSnapshot[i];
                if (!_runtimeService.ShouldDrawRuntimeSprite(item)) continue;
                if (++drawables > _commands.Length)
                    throw new InvalidOperationException("GPU preview limit exceeded (4096 sprites).");
                mirrored |= item.Presentation?.IsMirrored == true;
                additive |= item.Presentation?.IsAdditive == true;
                regions |= item.Region.HasValue;
            }
            regions |= mirrored || additive;
            var view=_viewportGrid.Bounds;
            var visible=new Rect(center.X-view.Width/(2*CameraZoom),center.Y-view.Height/(2*CameraZoom),view.Width/CameraZoom,view.Height/CameraZoom);
            if (visible.Width <= 0 || visible.Height <= 0) return;
            var lightPixels = LightPixels(visible);
            void Append(ForgeSpriteDraw sprite,TileSourceRect? region=null,PixelSize pixels=default)
            {
                _commands[count]=sprite;
                if(regions) _regionCommands[count]=ForgeSpriteRegionDraw.Create(sprite,region,pixels);
                count++;
            }
            void AppendTiles(bool foreground)
            {
                foreach(var cell in map.Visible(visible,foreground))
                {
                    if (count>=_commands.Length) throw new InvalidOperationException("GPU preview tile map capacity exceeded.");
                    var tileImage=GetBitmap(cell.AssetPath);
                    if(cell.Region is {} crop&&(tileImage is null||!crop.Fits(tileImage.PixelSize))) tileImage=null;
                    Append(new ForgeSpriteDraw
                    {
                        Texture=TextureFor(tileImage is null ? "" : cell.AssetPath,tileImage),
                        X=cell.X*map.CellSize,Y=cell.Y*map.CellSize,Width=map.CellSize,Height=map.CellSize,
                        Degrees=cell.Orientation.Degrees,Layer=foreground?1000:-1000,Flags=cell.Orientation.RegionFlags,Rgba=tileImage is not null ? 0xFFFFFFFFu : 0xC85656FFu
                    },tileImage is null?null:cell.Region,tileImage?.PixelSize??default);
                }
            }
            AppendTiles(false);
            foreach (var item in _runtimeService.DrawOrder(_lastSnapshot))
            {
                if (!_runtimeService.ShouldDrawRuntimeSprite(item)) continue;
                if (count>=_commands.Length) throw new InvalidOperationException("GPU preview sprite/tile capacity exceeded.");
                var t = item.Transform;
                var appearance = item.Presentation ?? SceneSpritePresentation.Default;
                var position = appearance.Position(t, center);
                var image = item.SpriteAssetPath is null ? null : GetBitmap(item.SpriteAssetPath);
                var pixels=SceneSpriteRegion.Pixels(image,item.Region);
                if(!pixels.HasValue) image=null;
                var size = SpritePreviewGeometry.BaseSize(pixels);
                Append(new ForgeSpriteDraw
                {
                    Texture = TextureFor(image is null ? "" : item.SpriteAssetPath!, image),
                    X = (float)position.X, Y = (float)position.Y,
                    Width = (float)(size.Width * t.ScaleX), Height = (float)(size.Height * t.ScaleY),
                    Degrees = (float)t.RotationDegrees, Layer = appearance.RenderLayer, Flags = image is null ? (item.HasMaterial && appearance.IsAdditive ? 4u : 0u) : (uint)appearance.MirrorFlags | (appearance.IsAdditive ? 4u : 0u),
                    Rgba = image is not null || item.HasMaterial ? appearance.Rgba : (item.SpriteAssetPath is null ? 0x28617E00u : 0xC8565600u) | appearance.AlphaByte
                },image is null?null:item.Region,image?.PixelSize??default);
            }
            foreach (var particle in NativeParticlesForView(visible, count + map.Visible(visible, true).Count() + (lightPixels is null ? 0 : 1)))
                Append(new ForgeSpriteDraw
                {
                    Texture = NativeParticleTexture(particle.Shape), X = (float)particle.X, Y = (float)particle.Y,
                    Width = particle.Size, Height = particle.Size, Degrees = 0, Layer = 1000, Flags = 0,
                    Rgba = particle.Rgba
                });
            AppendTiles(true);
            var lightTexture = NativeLightTexture(lightPixels);
            if (lightTexture != 0)
            {
                if (count >= _commands.Length) throw new InvalidOperationException("GPU preview has no room for the scene light mask.");
                Append(new ForgeSpriteDraw
                {
                    Texture = lightTexture, X = (float)center.X, Y = (float)center.Y,
                    Width = (float)visible.Width, Height = (float)visible.Height, Degrees = 0,
                    Layer = 1000, Flags = 0, Rgba = 0xFFFFFFFFu
                });
            }
            var meshCamera=_sceneMesh?.Camera(view.Width,view.Height,authored:_sceneCamera)??default;
            if(regions) _runtimeService.RenderNativeRegionFrame((float)center.X,(float)center.Y,(float)CameraZoom,_regionCommands,count,mirrored,additive,_sceneMesh,meshCamera);
            else _runtimeService.RenderNativeFrame((float)center.X, (float)center.Y, (float)CameraZoom, _commands, count,_sceneMesh,meshCamera);
            SubmittedSprites = count;
            SubmittedMeshIndices=_sceneMesh?.Indices.Length??0;
            if(SubmittedMeshIndices>0)NativeMeshFrames++;
        }
        catch (Exception error)
        {
            SubmittedSprites = 0;
            SubmittedMeshIndices = 0;
            ShowNativeRendererUnavailable(error.Message);
        }
    }
}
