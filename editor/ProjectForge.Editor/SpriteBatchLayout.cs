using System.Security.Cryptography;
using Avalonia;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

internal enum SpriteBatchMode { Grid, Row, Column, Ring, Arc }

/// <summary>Exact ordered basket and authored formation settings in world units.</summary>
internal sealed record SpriteBatchRequest(ProjectResourceEntry[] Entries, int Columns, int Gap, double CenterX, double CenterY, bool Collider=false,SpriteBatchMode Mode=SpriteBatchMode.Grid,double Radius=0,double StartDegrees=-90,double ArcDegrees=180,int Repeat=1)
{
    internal int ObjectCount=>Entries.Length*Repeat;
    internal bool Same(SpriteBatchRequest other) => Columns == other.Columns && Gap == other.Gap &&
        CenterX == other.CenterX && CenterY == other.CenterY && Collider==other.Collider && Mode==other.Mode&&
        Radius==other.Radius&&StartDegrees==other.StartDegrees&&ArcDegrees==other.ArcDegrees&&Repeat==other.Repeat&&Entries.SequenceEqual(other.Entries);
}

internal sealed record SpriteBatchAsset(ProjectResourceEntry Entry, string Digest, PixelSize Size);
internal sealed record SpriteBatchRow(SpriteBatchAsset Asset, string Name, ForgeTransform2D Transform, Size Marker);
internal sealed record SpriteBatchReview(SpriteBatchRequest Request, SpriteBatchRow[] Rows,double? EffectiveRadius=null);

/// <summary>UI-owned, bounded thumbnails from the same validated snapshots as the exact placement plan.</summary>
internal sealed class SpriteBatchVisualReview(SpriteBatchReview plan,Bitmap[] thumbnails):IDisposable
{
    internal SpriteBatchReview Plan{get;}=plan;
    internal Bitmap[] Thumbnails{get;}=thumbnails;
    private bool _disposed;
    /// <summary>Reuse the unique source thumbnail for every repeated occurrence.</summary>
    internal Bitmap? ThumbnailFor(SpriteBatchRow row)
    {
        int index=Array.IndexOf(Plan.Request.Entries,row.Asset.Entry);
        return index>=0&&index<Thumbnails.Length?Thumbnails[index]:null;
    }
    public void Dispose()
    {
        if(_disposed)return;_disposed=true;
        foreach(var bitmap in Thumbnails)bitmap.Dispose();
    }

    /// <summary>Decode at most 128 pixels along the long side; never keep full-sized source bitmaps in the dialog.</summary>
    internal static Bitmap DecodeThumbnail(byte[] bytes,PixelSize size)
    {
        const int limit=128;
        using var stream=new MemoryStream(bytes,writable:false);
        var bitmap=Math.Max(size.Width,size.Height)<=limit?new Bitmap(stream):
            size.Width>=size.Height?Bitmap.DecodeToWidth(stream,limit):Bitmap.DecodeToHeight(stream,limit);
        if(bitmap.PixelSize.Width<=0||bitmap.PixelSize.Height<=0||Math.Max(bitmap.PixelSize.Width,bitmap.PixelSize.Height)>limit)
        {bitmap.Dispose();throw new InvalidDataException(EditorLocalization.Get("BatchSpritePreviewInvalid"));}
        return bitmap;
    }
}

/// <summary>Plan a deterministic nonoverlapping gallery of independent sprite objects, without creating anything.</summary>
internal static class SpriteBatchLayout
{
    internal const int Limit = 32;
    internal const int MaximumSceneObjects=2048;
    internal const long ByteLimit = 64L * 1024 * 1024;

    /// <summary>Check active formation settings before decoding assets; the arrangement must fit world bounds.</summary>
    internal static bool Valid(SpriteBatchRequest request) =>
        request.Entries.Length is >= 1 and <= Limit && request.Repeat is >=1 and <=Limit&&request.ObjectCount<=Limit&&request.Entries.All(e => e.Kind == ProjectResourceKind.Sprite) &&
        request.Entries.Select(e => e.RelativePath).Distinct(StringComparer.Ordinal).Count() == request.Entries.Length &&
        Enum.IsDefined(request.Mode)&&request.Columns is >= 1 and <= 16 && request.Gap is >= 0 and <= 256 &&
        double.IsFinite(request.Radius)&&request.Radius is >=0 and <=10000&&double.IsFinite(request.StartDegrees)&&request.StartDegrees is >=-360 and <=360&&
        double.IsFinite(request.ArcDegrees)&&request.ArcDegrees is >=15 and <=330&&
        double.IsFinite(request.CenterX) && double.IsFinite(request.CenterY) &&
        Math.Abs(request.CenterX) <= 10000 && Math.Abs(request.CenterY) <= 10000;

    /// <summary>Use a localized readable name for an exact original generated sprite, never infer its shape from the filename alone.</summary>
    internal static string NameStem(SpriteBatchAsset asset)
    {
        string path=asset.Entry.RelativePath;
        string stem=Path.GetFileNameWithoutExtension(path).Trim();
        if(asset.Size==new PixelSize(PrototypeShapeAsset.Size,PrototypeShapeAsset.Size)&&
            path.StartsWith("Assets/Sprites/Prototype-",StringComparison.Ordinal)&&path.EndsWith(".png",StringComparison.Ordinal))
        {
            int split=stem.LastIndexOf('-');
            if(split>10&&stem.Length-split==13&&stem[(split+1)..].All(char.IsAsciiHexDigit))
            {
                string kind=stem[10..split];
                if(Enum.TryParse<PrototypeShape>(kind,out var shape)&&Enum.GetName(shape)==kind)
                {
                    using var png=PrototypeShapeAsset.Encode(shape);
                    if(Convert.ToHexString(SHA256.HashData(png.ToArray()))==asset.Digest)
                        return EditorLocalization.Get(PrototypeShapeAsset.NameKey(shape));
                }
            }
        }
        return string.IsNullOrWhiteSpace(stem)?EditorLocalization.Get("BatchSpriteDefaultName"):stem;
    }

    /// <summary>Review actual marker sizes and choose unique, bounded names in stable basket order.</summary>
    internal static SpriteBatchReview Build(ForgeSceneManifest scene, SpriteBatchRequest request, SpriteBatchAsset[] assets)
    {
        if (!Valid(request) || !request.Entries.SequenceEqual(assets.Select(asset => asset.Entry)))
            throw new InvalidDataException(EditorLocalization.Get("BatchSpriteInvalid"));
        if(scene.Entities.Length>MaximumSceneObjects-request.ObjectCount)
            throw new InvalidDataException(EditorLocalization.Get("BatchSpriteSceneLimit"));
        // Only unique assets are inspected; the authored basket order repeats using those same validated references.
        var nameStems=assets.ToDictionary(asset=>asset.Entry,NameStem);
        assets=Enumerable.Range(0,request.Repeat).SelectMany(_=>assets).ToArray();
        var sizes = assets.Select(asset => SpritePreviewGeometry.BaseSize(asset.Size)).ToArray();
        if(request.Collider&&sizes.Any(size=>size.Width<0.1||size.Height<0.1))
            throw new InvalidDataException(EditorLocalization.Get("BatchSpriteColliderInvalid"));
        int columns = Math.Min(assets.Length, request.Columns), rows = (assets.Length + columns - 1) / columns;
        double pitchX = sizes.Max(size => size.Width) + request.Gap, pitchY = sizes.Max(size => size.Height) + request.Gap;
        double? radius=null;
        if(request.Mode is SpriteBatchMode.Ring or SpriteBatchMode.Arc)
        {
            if(assets.Length==1)radius=0;
            else if(request.Radius>0)radius=request.Radius;
            else
            {
                double step=request.Mode==SpriteBatchMode.Ring?360d/assets.Length:Math.Min(request.ArcDegrees/(assets.Length-1),360-request.ArcDegrees);
                // Conservative diagonal clearance guarantees the requested Cartesian gap for every neighbouring rectangle.
                double distance=Math.Sqrt(pitchX*pitchX+pitchY*pitchY);
                radius=Math.Ceiling(distance/(2*Math.Sin(step*Math.PI/360))*100)/100;
            }
        }
        var used = scene.Entities.Select(entity => entity.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new SpriteBatchRow[assets.Length];
        for (int i = 0; i < assets.Length; i++)
        {
            double x=request.CenterX,y=request.CenterY;
            switch(request.Mode)
            {
                case SpriteBatchMode.Grid:
                    x+=(i%columns-(columns-1)/2d)*pitchX;y+=(i/columns-(rows-1)/2d)*pitchY;break;
                case SpriteBatchMode.Row:x+=(i-(assets.Length-1)/2d)*pitchX;break;
                case SpriteBatchMode.Column:y+=(i-(assets.Length-1)/2d)*pitchY;break;
                case SpriteBatchMode.Ring:
                case SpriteBatchMode.Arc:
                    if(assets.Length>1)
                    {
                        double step=request.Mode==SpriteBatchMode.Ring?360d/assets.Length:request.ArcDegrees/(assets.Length-1);
                        double angle=(request.StartDegrees+i*step)*Math.PI/180;
                        x+=radius!.Value*Math.Cos(angle);y+=radius.Value*Math.Sin(angle);
                    }
                    break;
            }
            if (Math.Abs(x) + sizes[i].Width / 2 > 10000 || Math.Abs(y) + sizes[i].Height / 2 > 10000)
                throw new InvalidDataException(EditorLocalization.Get("BatchSpriteBounds"));
            string stem = nameStems[assets[i].Entry];
            if (stem.Length > GroupRenamePlan.MaximumNameLength - 12)
            {
                stem = stem[..(GroupRenamePlan.MaximumNameLength - 12)];
                if (char.IsHighSurrogate(stem[^1])) stem = stem[..^1];
                stem = stem.Trim();
            }
            string name = stem;
            for (int suffix = 2; !used.Add(name); suffix++) name = $"{stem} ({suffix})";
            result[i] = new(assets[i], name, new ForgeTransform2D(x, y, 0, 1, 1), sizes[i]);
        }
        if(radius.HasValue)
            for(int i=0;i<result.Length;i++)for(int j=i+1;j<result.Length;j++)
            {
                var a=result[i];var b=result[j];
                if(Math.Abs(a.Transform.PositionX-b.Transform.PositionX)+1e-8<(a.Marker.Width+b.Marker.Width)/2+request.Gap&&
                    Math.Abs(a.Transform.PositionY-b.Transform.PositionY)+1e-8<(a.Marker.Height+b.Marker.Height)/2+request.Gap)
                    throw new InvalidDataException(EditorLocalization.Get("BatchSpriteRadiusOverlap"));
            }
        return new(request,result,radius);
    }

    /// <summary>Create fresh roots from the exact plan, optionally with a rectangular collider matching sprite bounds.</summary>
    internal static ForgeSceneEntity[] Create(SpriteBatchReview review) => review.Rows.Select(row =>
    {
        var entity=ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=row.Name},
            row.Transform),row.Asset.Entry.RelativePath);
        return review.Request.Collider?SceneBox2D.Write(entity,new SceneBox2D(row.Marker.Width,row.Marker.Height)):entity;
    }).ToArray();
}
