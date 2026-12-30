using SkiaSharp;

namespace ProjectForge.Editor;

/// <summary>Original, offline 2D animation artwork. Every preview frame and ordinary atlas use the same drawing routine.</summary>
internal static class ReadyAnimationCatalog
{
    internal sealed record Entry(string Id,int Fps,bool Loop);
    internal const int Size=64,Frames=8,Columns=4,Rows=2;
    internal static readonly IReadOnlyList<Entry> Entries=Array.AsReadOnly(new Entry[]
    {
        new("CoinSpin",12,true),new("GemSpin",12,true),new("Flame",14,true),new("OrbPulse",10,true),
        new("Portal",12,true),new("Beacon",8,true),new("HeartPulse",10,true),new("LeafDrift",9,false),
        new("Smoke",12,false),new("WaterRipple",12,false),new("Sparkle",14,false),new("StarBurst",16,false)
    });
    internal static string NameKey(Entry entry)=>"ReadyAnimation"+entry.Id;

    /// <summary>Stable palette, transparent background and bounded vector geometry. No external files.</summary>
    private static void Draw(SKCanvas canvas,Entry entry,int index)
    {
        if(!Entries.Contains(entry)||index is <0 or >=Frames)throw new ArgumentOutOfRangeException();
        double t=index/(double)Frames,p=index/(double)(Frames-1),angle=2*Math.PI*t;
        float sin=(float)Math.Sin(angle),cos=(float)Math.Cos(angle);
        using var paint=new SKPaint{IsAntialias=true,StrokeCap=SKStrokeCap.Round,StrokeJoin=SKStrokeJoin.Round};
        SKColor Color(uint rgb,byte alpha=255)=>new((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,alpha);
        void Circle(float x,float y,float r,uint rgb,byte alpha=255)
        {
            paint.Style=SKPaintStyle.Fill;paint.Color=Color(rgb,alpha);canvas.DrawCircle(x,y,r,paint);
        }
        void Oval(float x,float y,float rx,float ry,uint rgb,byte alpha=255)
        {
            paint.Style=SKPaintStyle.Fill;paint.Color=Color(rgb,alpha);canvas.DrawOval(new SKRect(x-rx,y-ry,x+rx,y+ry),paint);
        }
        void Ring(float x,float y,float r,float width,uint rgb,byte alpha=255)
        {
            paint.Style=SKPaintStyle.Stroke;paint.StrokeWidth=width;paint.Color=Color(rgb,alpha);canvas.DrawCircle(x,y,r,paint);
        }
        void Line(float x,float y,float x2,float y2,float width,uint rgb,byte alpha=255)
        {
            paint.Style=SKPaintStyle.Stroke;paint.StrokeWidth=width;paint.Color=Color(rgb,alpha);canvas.DrawLine(x,y,x2,y2,paint);
        }
        void Polygon(uint rgb,byte alpha,params (float X,float Y)[] points)
        {
            using var path=new SKPath();path.MoveTo(points[0].X,points[0].Y);
            foreach(var pt in points.Skip(1))path.LineTo(pt.X,pt.Y);
            path.Close();paint.Style=SKPaintStyle.Fill;paint.Color=Color(rgb,alpha);canvas.DrawPath(path,paint);
        }
        void Star(float x,float y,float r,uint rgb,byte alpha=255)
        {
            Polygon(rgb,alpha,(x,y-r),(x+r*.23f,y-r*.23f),(x+r,y),(x+r*.23f,y+r*.23f),
                (x,y+r),(x-r*.23f,y+r*.23f),(x-r,y),(x-r*.23f,y-r*.23f));
        }
        byte Fade(double value)=>(byte)Math.Clamp(Math.Round(value*255),0,255);
        switch(entry.Id)
        {
            case "CoinSpin":
            {
                float rx=4+19*Math.Abs(cos),side=sin*2;
                Oval(32+side,32,rx+2,24,0x96602D);Oval(32,31,rx,23,0xECAF48);
                Oval(32-1.5f*sin,30,Math.Max(2,rx-4),19,0xFBD978);
                Oval(32,31,Math.Max(1,rx-7),16,0xDA9336);
                if(rx>8)Star(32+sin*2,30,Math.Min(10,rx-5),0xFFF0AC);
                Line(32-rx*.63f,18,32-rx*.63f,25,2,0xFFF2B3);break;
            }
            case "GemSpin":
            {
                float rx=5+18*Math.Abs(cos),dx=sin*4;
                Polygon(0x235C91,255,(32-rx,22),(32-rx*.55f,13),(32+rx*.55f,13),(32+rx,22),(32,53));
                Polygon(0x82DAFF,255,(32-rx,22),(32+dx,25),(32-rx*.55f,13),(32+rx*.55f,13),(32+rx,22));
                Polygon(0x3D9ED9,255,(32-rx,22),(32+dx,25),(32,53));
                Polygon(0xAFEBFF,255,(32+dx,25),(32+rx,22),(32,53));
                Star(32-rx*.4f,18,4,0xFFFFFF);break;
            }
            case "Flame":
            {
                float x=32+sin*3,y=8+cos*3;
                Circle(32,36,26,0xF78035,22);Circle(32,36,21,0xF78035,26);
                Polygon(0xC93F35,255,(x,y),(42,23),(44+cos*3,32),(51,25),(49,47),(42,55),(24,55),(15,45),(17,26),(25,33));
                Polygon(0xFF943B,255,(x,y+9),(39,29),(43,38),(46,33),(44,48),(36,52),(25,50),(20,41),(26,30));
                Polygon(0xFFF2A5,255,(31+sin,29),(38,42),(36,49),(28,50),(24,44));
                Circle(45+sin*4,11+index%3*3,1.8f,0xFFD66F,180);break;
            }
            case "OrbPulse":
            {
                float r=13+3*sin;
                Circle(32,32,r+13,0x45C8F8,20);Circle(32,32,r+7,0x45C8F8,45);
                Circle(32,32,r,0x3B91D9);Circle(30,29,r*.72f,0x9DE4FF);Circle(27,25,r*.27f,0xEAFAFF);
                Ring(32,32,r+5,1.5f,0xBCEEFF,180);break;
            }
            case "Portal":
            {
                Circle(32,32,27,0x9165FB,35);Circle(32,32,20,0x2F2758,210);
                Ring(32,32,23,5,0x8460D0);Ring(32,32,18,2,0xB3A1FF);
                for(int i=0;i<6;i++)
                {
                    double a=angle+i*Math.PI/3;float x=32+22*(float)Math.Cos(a),y=32+22*(float)Math.Sin(a);
                    Circle(x,y,3,0xD4BAFF);Star(x,y,5,0xC4A8FF,140);
                }
                Star(32+2*sin,32,5+2*cos,0xC0F5FF,180);break;
            }
            case "Beacon":
            {
                float r=12+6*(1+sin);Circle(32,27,r+10,0xED6C4A,30);
                Ring(32,27,r,2,0xFF886B,Fade(.55+.35*sin));Oval(32,42,19,7,0x374151);
                Oval(32,35,16,8,0x596777);Oval(32,24,11,14,0xD9544C);
                Oval(29,20,5,7,0xFFD9A2);Circle(32,24,7,0xFF8C5D,Fade(.5+.4*sin));break;
            }
            case "HeartPulse":
            {
                float r=10+2*sin;
                canvas.Save();canvas.Translate(32,32);canvas.Scale(r/10,r/10);
                Circle(-8,-5,11,0xCA556F);Circle(8,-5,11,0xCA556F);
                Polygon(0xCA556F,255,(-17,0),(17,0),(0,21));Circle(-8,-7,8,0xF87F9B);Circle(8,-7,8,0xF87F9B);
                Polygon(0xF87F9B,255,(-15,-1),(15,-1),(0,17));Circle(-10,-10,3,0xFFE0E7);canvas.Restore();break;
            }
            case "LeafDrift":
            {
                float x=14+(float)p*36,y=13+(float)p*37;byte alpha=Fade(Math.Min(1,Math.Min(p*5,(1-p)*5))*.95);
                canvas.Save();canvas.Translate(x,y);canvas.RotateDegrees((float)(-45+p*145));
                Oval(0,0,13,6,0x6CB779,alpha);Oval(-2,-1,9,3,0xB4D98B,alpha);
                Line(-11,0,12,0,1.4f,0x416A50,alpha);canvas.Restore();break;
            }
            case "Smoke":
            {
                for(int i=0;i<5;i++)
                {
                    float x=32+(float)(Math.Sin(i*2.7+p*3)*(4+p*12)),y=46-(float)p*28+i%2*4;
                    float r=5+10*(float)p+i%3;byte alpha=Fade((1-p)*(.22+.045*i));
                    Circle(x,y,r,0x9CAAB5,alpha);Circle(x-2,y-2,r*.65f,0xD2DAE0,alpha);
                }
                break;
            }
            case "WaterRipple":
            {
                for(int i=0;i<3;i++)
                {
                    double q=p-i*.23;if(q<0||q>=1)continue;
                    float r=3+25*(float)q;byte alpha=Fade((1-q)*.86);
                    Ring(32,32,r,2.4f,0x80D7EF,alpha);Ring(32,32,r+2,1.0f,0xC9F4FF,Fade((1-q)*.55));
                }
                break;
            }
            case "Sparkle":
            {
                for(int i=0;i<5;i++)
                {
                    double q=p-i*.08;if(q<0||q>=.86)continue;
                    double a=i*2.399;float x=32+(float)Math.Cos(a)*(5+18*(float)q),y=32+(float)Math.Sin(a)*(5+18*(float)q);
                    Star(x,y,2+7*(float)Math.Sin(Math.PI*q/.86),i%2==0?0xFFE4A0u:0xFFFFFFu,Fade(1-q/.86));
                }
                break;
            }
            case "StarBurst":
            {
                float r=4+23*(float)p;byte alpha=Fade(1-p);
                Ring(32,32,r,2.5f,0xFFD58C,alpha);
                for(int i=0;i<8;i++)
                {
                    double a=i*Math.PI/4;float dx=(float)Math.Cos(a),dy=(float)Math.Sin(a);
                    Line(32+dx*r*.65f,32+dy*r*.65f,32+dx*r,32+dy*r,2.6f,0xFFF0B7,alpha);
                }
                Star(32,32,Math.Max(1,12*(1-(float)p)),0xFFF4D1,alpha);break;
            }
            default:throw new ArgumentOutOfRangeException(nameof(entry));
        }
    }

    /// <summary>Render the exact 64×64 raster once through the common vector routine.</summary>
    private static SKBitmap RenderFrame(Entry entry,int index)
    {
        var bitmap=new SKBitmap(Size,Size,SKColorType.Rgba8888,SKAlphaType.Premul);
        try
        {
            using var canvas=new SKCanvas(bitmap);canvas.Clear(SKColors.Transparent);Draw(canvas,entry,index);canvas.Flush();
            return bitmap;
        }
        catch{bitmap.Dispose();throw;}
    }

    /// <summary>Encode the exact visible frame at 64×64 pixels.</summary>
    internal static SKData EncodeFrame(Entry entry,int index)
    {
        using var bitmap=RenderFrame(entry,index);
        return bitmap.Encode(SKEncodedImageFormat.Png,100)??throw new InvalidDataException("Animation PNG encoding failed.");
    }

    /// <summary>One ordinary 256×128 atlas, row-major eight-frame sequence. Copy each exact raster at an integer offset.</summary>
    internal static SKData EncodeAtlas(Entry entry)
    {
        using var bitmap=new SKBitmap(Size*Columns,Size*Rows,SKColorType.Rgba8888,SKAlphaType.Premul);
        using var canvas=new SKCanvas(bitmap);canvas.Clear(SKColors.Transparent);
        using var paint=new SKPaint{BlendMode=SKBlendMode.Src,IsAntialias=false};
        for(int frame=0;frame<Frames;frame++)
        {
            using var raster=RenderFrame(entry,frame);
            canvas.DrawBitmap(raster,frame%Columns*Size,frame/Columns*Size,paint);
        }
        canvas.Flush();return bitmap.Encode(SKEncodedImageFormat.Png,100)??throw new InvalidDataException("Animation atlas encoding failed.");
    }

}
