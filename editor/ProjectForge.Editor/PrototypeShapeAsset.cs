using SkiaSharp;

namespace ProjectForge.Editor;

internal enum PrototypeShape { Square, Circle, Diamond, Triangle, Hexagon, Ring, Arrow, Flag, Marker, Heart, Star, Shield, Key, Coin, Gem, Plus, Lock, Check, Cross }
internal enum PrototypeSpriteCategory { Shapes, Navigation, Items, Interface }

/// <summary>Original neutral prototype silhouettes, immediately usable as ordinary tintable Sprite2D images.</summary>
internal static class PrototypeShapeAsset
{
    internal const int Size=64;
    internal static PrototypeShape[] QuickShapes()=>[PrototypeShape.Square,PrototypeShape.Circle,PrototypeShape.Diamond];
    /// <summary>Stable categories for the searchable built-in asset gallery.</summary>
    internal static PrototypeSpriteCategory Category(PrototypeShape shape)=>shape switch
    {
        PrototypeShape.Square or PrototypeShape.Circle or PrototypeShape.Diamond or PrototypeShape.Triangle or PrototypeShape.Hexagon or PrototypeShape.Ring=>PrototypeSpriteCategory.Shapes,
        PrototypeShape.Arrow or PrototypeShape.Flag or PrototypeShape.Marker=>PrototypeSpriteCategory.Navigation,
        PrototypeShape.Heart or PrototypeShape.Star or PrototypeShape.Shield or PrototypeShape.Key or PrototypeShape.Coin or PrototypeShape.Gem=>PrototypeSpriteCategory.Items,
        PrototypeShape.Plus or PrototypeShape.Lock or PrototypeShape.Check or PrototypeShape.Cross=>PrototypeSpriteCategory.Interface,
        _=>throw new ArgumentOutOfRangeException(nameof(shape))
    };
    internal static string CategoryKey(PrototypeSpriteCategory category)=>"PrototypeGalleryCategory"+category;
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
                Polygon(center,edge,far,center,center,far,edge,center);break;
            case PrototypeShape.Triangle:
                Polygon(32,5,59,57,5,57);break;
            case PrototypeShape.Hexagon:
                Polygon(18,6,46,6,60,32,46,58,18,58,4,32);break;
            case PrototypeShape.Ring:
                canvas.DrawCircle(center,center,28,paint);HoleCircle(32,32,18);break;
            case PrototypeShape.Arrow:
                Polygon(32,4,59,31,43,31,43,60,21,60,21,31,5,31);break;
            case PrototypeShape.Flag:
                canvas.DrawRoundRect(new SKRect(10,6,17,60),2,2,paint);
                Polygon(17,7,56,7,46,19,56,31,17,31);break;
            case PrototypeShape.Marker:
                using(var path=new SKPath())
                {
                    path.MoveTo(32,60);path.CubicTo(24,49,10,37,10,25);path.CubicTo(10,0,54,0,54,25);
                    path.CubicTo(54,37,40,49,32,60);path.Close();canvas.DrawPath(path,paint);
                }
                HoleCircle(32,24,10);break;
            case PrototypeShape.Heart:
                using(var path=new SKPath())
                {
                    path.MoveTo(32,58);path.CubicTo(24,50,5,37,5,22);path.CubicTo(5,6,23,2,32,17);
                    path.CubicTo(41,2,59,6,59,22);path.CubicTo(59,37,40,50,32,58);path.Close();canvas.DrawPath(path,paint);
                }
                break;
            case PrototypeShape.Star:
                var vertices=new float[20];
                for(int i=0;i<10;i++)
                {
                    double angle=-Math.PI/2+i*Math.PI/5;double radius=i%2==0?28:12;
                    vertices[2*i]=(float)(32+radius*Math.Cos(angle));vertices[2*i+1]=(float)(32+radius*Math.Sin(angle));
                }
                Polygon(vertices);break;
            case PrototypeShape.Shield:
                Polygon(8,12,32,4,56,12,53,39,45,50,32,60,19,50,11,39);break;
            case PrototypeShape.Key:
                canvas.DrawCircle(20,21,15,paint);HoleCircle(20,21,6);
                Polygon(26,24,60,24,60,34,52,34,52,42,44,42,44,34,26,34);break;
            case PrototypeShape.Coin:
                canvas.DrawCircle(32,32,28,paint);HoleCircle(32,32,21);
                canvas.DrawRoundRect(new SKRect(28,18,36,46),2,2,paint);break;
            case PrototypeShape.Gem:
                Polygon(16,7,48,7,60,22,32,58,4,22);
                HolePolygon(20,15,25,15,17,23,12,23);HolePolygon(30,15,34,15,41,23,23,23);break;
            case PrototypeShape.Plus:
                Polygon(23,5,41,5,41,23,59,23,59,41,41,41,41,59,23,59,23,41,5,41,5,23,23,23);break;
            case PrototypeShape.Lock:
                canvas.DrawRoundRect(new SKRect(13,5,51,43),18,18,paint);
                HoleCircle(32,23,10);canvas.DrawRoundRect(new SKRect(8,25,56,59),6,6,paint);
                HoleCircle(32,40,5);HoleRect(29,40,35,51);break;
            case PrototypeShape.Check:
                Stroke(13,32,26,45,52,17);break;
            case PrototypeShape.Cross:
                Stroke(15,15,49,49);Stroke(49,15,15,49);break;
        }
        // Shared path and knockout helpers leave genuinely transparent pixels, including holes.
        void Polygon(params float[] points)=>DrawPolygon(paint,points);
        void DrawPolygon(SKPaint brush,float[] points)
        {
            using var path=new SKPath();path.MoveTo(points[0],points[1]);
            for(int i=2;i<points.Length;i+=2)path.LineTo(points[i],points[i+1]);
            path.Close();canvas.DrawPath(path,brush);
        }
        void HoleCircle(float x,float y,float radius)
        {
            using var clear=new SKPaint{BlendMode=SKBlendMode.Clear,IsAntialias=true};canvas.DrawCircle(x,y,radius,clear);
        }
        void HoleRect(float left,float top,float right,float bottom)
        {
            using var clear=new SKPaint{BlendMode=SKBlendMode.Clear,IsAntialias=true};canvas.DrawRect(new SKRect(left,top,right,bottom),clear);
        }
        void HolePolygon(params float[] points)
        {
            using var clear=new SKPaint{BlendMode=SKBlendMode.Clear,IsAntialias=true};DrawPolygon(clear,points);
        }
        void Stroke(params float[] points)
        {
            using var stroke=new SKPaint{Color=SKColors.White,IsAntialias=true,Style=SKPaintStyle.Stroke,StrokeWidth=10,StrokeCap=SKStrokeCap.Round,StrokeJoin=SKStrokeJoin.Round};
            using var path=new SKPath();path.MoveTo(points[0],points[1]);
            for(int i=2;i<points.Length;i+=2)path.LineTo(points[i],points[i+1]);
            canvas.DrawPath(path,stroke);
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
