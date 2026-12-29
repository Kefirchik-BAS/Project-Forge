using SkiaSharp;

namespace ProjectForge.Editor;

internal enum PrototypeShape { Square, Circle, Diamond }

/// <summary>Original neutral prototype silhouettes, immediately usable as ordinary tintable Sprite2D images.</summary>
internal static class PrototypeShapeAsset
{
    internal const int Size=64;
    internal static string NameKey(PrototypeShape shape)=>"PrototypeName"+shape;
    internal static string ActionKey(PrototypeShape shape)=>"PrototypeAdd"+shape;

    /// <summary>Render a transparent PNG with a white, opaque interior and a small transparent gutter.</summary>
    internal static SKData Encode(PrototypeShape shape)
    {
        if(!Enum.IsDefined(shape))throw new ArgumentOutOfRangeException(nameof(shape));
        using var bitmap=new SKBitmap(Size,Size,SKColorType.Rgba8888,SKAlphaType.Premul);
        using var canvas=new SKCanvas(bitmap);
        using var paint=new SKPaint{Color=SKColors.White,IsAntialias=true};
        canvas.Clear(SKColors.Transparent);
        const float center=Size/2f,edge=4,far=Size-edge;
        switch(shape)
        {
            case PrototypeShape.Square:
                canvas.DrawRect(new SKRect(edge,edge,far,far),paint);break;
            case PrototypeShape.Circle:
                canvas.DrawCircle(center,center,center-edge,paint);break;
            case PrototypeShape.Diamond:
                using(var path=new SKPath())
                {
                    path.MoveTo(center,edge);path.LineTo(far,center);path.LineTo(center,far);path.LineTo(edge,center);
                    path.Close();canvas.DrawPath(path,paint);
                }
                break;
        }
        canvas.Flush();
        return bitmap.Encode(SKEncodedImageFormat.Png,100)??throw new InvalidDataException("Prototype image encoding failed.");
    }

    /// <summary>Use the shared project-local generated-image publisher; never replace existing resource bytes.</summary>
    internal static string Create(string directory,PrototypeShape shape)
    {
        using var png=Encode(shape);
        return GeneratedSpriteFile.Create(directory,"Prototype-"+shape,png);
    }
}
