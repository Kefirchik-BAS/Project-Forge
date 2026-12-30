using SkiaSharp;

namespace ProjectForge.Editor;

/// <summary>Original, offline 2D animation artwork. Every preview frame and ordinary atlas use the same drawing routine.</summary>
internal static class ReadyAnimationCatalog
{
    internal enum Category { Rewards,Environment,Mechanisms,Effects,Status,Interaction }
    internal sealed record Entry(string Id,int Fps,bool Loop);
    internal const int Size=64,Frames=8,Columns=4,Rows=2;
    internal static readonly IReadOnlyList<Entry> Entries=Array.AsReadOnly(new Entry[]
    {
        new("CoinSpin",12,true),new("GemSpin",12,true),new("Flame",14,true),new("OrbPulse",10,true),
        new("Portal",12,true),new("Beacon",8,true),new("HeartPulse",10,true),new("LeafDrift",9,false),
        new("Smoke",12,false),new("WaterRipple",12,false),new("Sparkle",14,false),new("StarBurst",16,false),
        new("KeyShine",12,true),new("ChestBounce",10,true),new("CrystalRise",10,true),
        new("RainFall",14,true),new("SnowDrift",9,true),new("DustPuff",14,false),
        new("GearTurn",12,true),new("FanSpin",16,true),new("DoorSlide",12,false),
        new("ShieldPulse",10,true),new("HealPulse",12,false),new("ImpactRing",16,false),
        new("EnergyCharge",12,true),new("PoisonBubbles",10,true),new("FrostGlint",10,true),new("StunOrbit",12,true),
        new("SpeedTrail",14,true),new("SleepDrift",8,true),new("SelectionRing",12,true),new("InteractPrompt",10,true),
        new("ObjectiveArrow",10,true),new("SwitchToggle",12,false),new("LoadingDots",12,true),new("ConfirmMark",14,false)
    });
    internal static string NameKey(Entry entry)=>"ReadyAnimation"+entry.Id;
    internal static string CategoryKey(Category category)=>"ReadyAnimationCategory"+category;
    /// <summary>Stable task-oriented categories for quicker discovery in the ready clip picker.</summary>
    internal static Category CategoryOf(Entry entry)=>entry.Id switch
    {
        "CoinSpin" or "GemSpin" or "HeartPulse" or "KeyShine" or "ChestBounce" or "CrystalRise"=>Category.Rewards,
        "Flame" or "LeafDrift" or "Smoke" or "WaterRipple" or "RainFall" or "SnowDrift" or "DustPuff"=>Category.Environment,
        "Portal" or "Beacon" or "GearTurn" or "FanSpin" or "DoorSlide"=>Category.Mechanisms,
        "OrbPulse" or "Sparkle" or "StarBurst" or "ShieldPulse" or "HealPulse" or "ImpactRing"=>Category.Effects,
        "EnergyCharge" or "PoisonBubbles" or "FrostGlint" or "StunOrbit" or "SpeedTrail" or "SleepDrift"=>Category.Status,
        "SelectionRing" or "InteractPrompt" or "ObjectiveArrow" or "SwitchToggle" or "LoadingDots" or "ConfirmMark"=>Category.Interaction,
        _=>throw new ArgumentOutOfRangeException(nameof(entry))
    };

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
            case "KeyShine":
            {
                float y=32+3*sin;
                Ring(22,y-6,9,5,0x855627);Ring(22,y-7,8,4,0xEFB34C);
                Line(28,y-1,49,y+20,7,0x98652C);Line(28,y-2,49,y+19,4.5f,0xF5CB6D);
                Line(40,y+10,47,y+3,4,0xF5CB6D);Line(45,y+15,51,y+9,4,0xF5CB6D);
                Star(22+7*cos,y-10,3+2*(1+sin),0xFFF4BC);break;
            }
            case "ChestBounce":
            {
                float y=4*sin;
                Oval(32,53,21,4,0x18283E,110);canvas.Save();canvas.Translate(0,y);
                Polygon(0x754F40,255,(10,29),(15,19),(49,19),(54,29),(54,48),(10,48));
                Polygon(0xBB8050,255,(12,29),(16,21),(48,21),(52,29),(52,36),(12,36));
                Polygon(0x9B6848,255,(12,36),(52,36),(52,47),(12,47));
                Line(16,30,48,30,2,0xE8B56B);Line(18,23,18,47,3,0xC69B64);Line(46,23,46,47,3,0xC69B64);
                Oval(32,36,5,6,0xF0C46E);Circle(32,36,1.8f,0x755239);canvas.Restore();break;
            }
            case "CrystalRise":
            {
                float y=32+4*sin;
                Oval(32,55,17,3.8f,0x232E45,100);
                Circle(32,y,21,0x61C5D8,28);
                Polygon(0x286D95,255,(32,y-23),(46,y-7),(41,y+14),(32,y+22),(20,y+9),(18,y-7));
                Polygon(0xA1E6EC,255,(32,y-23),(32,y+22),(18,y-7));
                Polygon(0x56B8CD,255,(32,y-23),(46,y-7),(32,y+22));
                Polygon(0xDAFBF3,200,(32,y-23),(28,y-3),(20,y-7));
                Star(42,y-12,3+1.5f*cos,0xE8FFFF);break;
            }
            case "RainFall":
            {
                for(int i=0;i<8;i++)
                {
                    float x=8+i*7,y=7+46*(float)((t+i*.337)%1);
                    byte alpha=Fade(Math.Min(1,Math.Min(y/8,(57-y)/8)));
                    Line(x,y,x-3,y+8,1.7f,0x81CFE8,alpha);
                    if(y>44)Oval(x-3,54,4+(y-44)*.35f,1.5f,0xB7F0F6,Fade((57-y)/13));
                }
                break;
            }
            case "SnowDrift":
            {
                for(int i=0;i<5;i++)
                {
                    double q=(t+i*.23)%1;
                    float x=12+i*9+4*(float)Math.Sin(q*2*Math.PI+i),y=8+46*(float)q,r=3+i%2;
                    byte a=Fade(Math.Min(1,Math.Min(q*8,(1-q)*8)));
                    for(int arm=0;arm<3;arm++)
                    {
                        double theta=angle+arm*Math.PI/3;float dx=r*(float)Math.Cos(theta),dy=r*(float)Math.Sin(theta);
                        Line(x-dx,y-dy,x+dx,y+dy,1.2f,0xD5F3FF,a);
                    }
                }
                break;
            }
            case "DustPuff":
            {
                for(int i=0;i<8;i++)
                {
                    double a=i*2.399;float x=32+(float)Math.Cos(a)*(5+18*(float)p),y=42+(float)Math.Sin(a)*(3+12*(float)p);
                    float r=3+6*(float)p;byte alpha=Fade((1-p)*(.45+.04*(i%3)));
                    Circle(x,y,r,0xB59B80,alpha);Circle(x-1,y-1,r*.7f,0xD7C2A0,alpha);
                }
                break;
            }
            case "GearTurn":
            {
                Circle(32,32,22,0x364554);Circle(32,32,19,0x748A9F);
                for(int i=0;i<7;i++)
                {
                    double a=angle+i*2*Math.PI/7;float x=(float)Math.Cos(a),y=(float)Math.Sin(a);
                    Line(32+x*18,32+y*18,32+x*25,32+y*25,7,0x70889E);
                    Circle(32+x*12,32+y*12,3,0xB0BEC8);
                }
                Circle(32,32,8,0x394751);Ring(32,32,10,2,0xCAD5DD);break;
            }
            case "FanSpin":
            {
                Ring(32,32,26,3,0x364B5C);Ring(32,32,23,1.5f,0x6C8599);
                canvas.Save();canvas.Translate(32,32);canvas.RotateDegrees(index*45);
                for(int i=0;i<3;i++)
                {
                    canvas.RotateDegrees(120);
                    Polygon(0x72A8B5,255,(0,-5),(-8,-20),(5,-24),(13,-15),(6,-3));
                    Line(1,-6,5,-18,1.8f,0xB5D9D9);
                }
                canvas.Restore();Circle(32,32,7,0x394D59);Circle(30,30,3,0xBDCDD0);break;
            }
            case "DoorSlide":
            {
                Ring(32,32,26,2,0x526576,60);
                Polygon(0x364652,255,(8,8),(56,8),(56,56),(8,56));
                Polygon(0x26343F,255,(13,13),(51,13),(51,51),(13,51));
                float slide=16*(float)p;
                Polygon(0x74909D,255,(13,13),(31-slide,13),(31-slide,51),(13,51));
                Polygon(0x78949F,255,(33+slide,13),(51,13),(51,51),(33+slide,51));
                Line(8,8,56,8,3,0xA0B1B7);Line(8,56,56,56,3,0x657987);
                Circle(15,10,2.4f,0x72D9A2);Circle(49,10,2.4f,p>.8?0x72D9A2u:0xF2B561u);break;
            }
            case "ShieldPulse":
            {
                float radius=21+3*sin;Circle(32,32,radius+4,0x60C7F5,25);
                Polygon(0x3B86BD,110,(32,8),(52,17),(48,43),(32,56),(16,43),(12,17));
                Line(32,8,52,17,2,0xB4E9FF);Line(52,17,48,43,2,0x8CD5F9);
                Line(48,43,32,56,2,0xB4E9FF);Line(32,56,16,43,2,0x8CD5F9);
                Line(16,43,12,17,2,0xB4E9FF);Line(12,17,32,8,2,0x8CD5F9);
                Ring(32,32,radius,1.3f,0xA3E8F7,Fade(.52+.3*sin));break;
            }
            case "HealPulse":
            {
                byte alpha=Fade(1-p);float y=34-8*(float)p;
                Ring(32,32,8+21*(float)p,2,0x8AE9AA,alpha);
                Line(32,y-9,32,y+9,6,0xA2EFB5,alpha);Line(23,y,41,y,6,0xA2EFB5,alpha);
                for(int i=0;i<4;i++){double a=i*Math.PI/2+.5;Star(32+18*(float)Math.Cos(a),32+18*(float)Math.Sin(a),3+2*sin,0xD8F7C8,alpha);}
                break;
            }
            case "ImpactRing":
            {
                float r=5+23*(float)p;byte alpha=Fade(1-p);
                Ring(32,32,r,2.8f,0xDCEBF2,alpha);
                for(int i=0;i<7;i++)
                {
                    double a=i*2*Math.PI/7+.3;float dx=(float)Math.Cos(a),dy=(float)Math.Sin(a);
                    Line(32+dx*r*.65f,32+dy*r*.65f,32+dx*r,32+dy*r,2,0xF4C78D,alpha);
                }
                Circle(32,32,Math.Max(1,8*(1-(float)p)),0xFFF2CD,alpha);break;
            }

            case "EnergyCharge":
            {
                float glow=17+4*sin;
                Circle(32,32,glow+10,0xF5C353,25);Ring(32,32,glow+5,2,0xFFE6A0,Fade(.55+.35*sin));
                Polygon(0xBD8B39,255,(35,7),(15,36),(29,36),(24,57),(49,26),(35,26));
                Polygon(0xFFF0A3,255,(34,11),(20,34),(33,34),(29,51),(44,28),(31,28));
                for(int i=0;i<3;i++){double a=angle+i*2*Math.PI/3;Star(32+24*(float)Math.Cos(a),32+24*(float)Math.Sin(a),3,0xFFF5CE,210);}
                break;
            }
            case "PoisonBubbles":
            {
                Circle(32,36,19,0x2F654B,150);Oval(32,45,22,10,0x5EAC70,180);
                for(int i=0;i<6;i++)
                {
                    double q=(t+i*.18)%1;float x=15+i*7+2*(float)Math.Sin(q*6+i),y=47-36*(float)q,r=3+i%3;
                    byte a=Fade(Math.Min(1,Math.Min(q*8,(1-q)*8)));
                    Circle(x,y,r,0x85D27D,a);Ring(x,y,r,1.3f,0xD5F6A2,a);Circle(x-1,y-1,1.4f,0xF3FFD5,a);
                }
                break;
            }
            case "FrostGlint":
            {
                Circle(32,32,25,0x7DCDEA,28);Ring(32,32,22+2*sin,1.5f,0xBCEAFF,Fade(.5+.4*cos));
                for(int i=0;i<6;i++)
                {
                    double a=i*Math.PI/3+angle/6;float dx=(float)Math.Cos(a),dy=(float)Math.Sin(a);
                    Line(32,32,32+dx*23,32+dy*23,2.4f,0xB5E5FF);
                    Line(32+dx*15,32+dy*15,32+dx*20-dy*5,32+dy*20+dx*5,1.8f,0xE2F8FF);
                    Line(32+dx*15,32+dy*15,32+dx*20+dy*5,32+dy*20-dx*5,1.8f,0xE2F8FF);
                }
                Circle(32,32,3.8f,0xFFFFFF);break;
            }
            case "StunOrbit":
            {
                Oval(32,38,27,8,0xC9965C,45);
                for(int i=0;i<4;i++)
                {
                    double a=angle+i*Math.PI/2;
                    float x=32+23*(float)Math.Cos(a),y=30+11*(float)Math.Sin(a);
                    Star(x,y,5+2*(float)Math.Sin(a),0xFFE3A0,Fade(.76+.23*Math.Sin(a)));
                }
                Ring(32,46,6,1.4f,0xFFD58D,Fade(.5+.35*sin));break;
            }
            case "SpeedTrail":
            {
                for(int i=0;i<5;i++)
                {
                    double q=(t+i*.2)%1;float x=7+32*(float)q,y=13+i*8;
                    Line(x,y,x+13,y,2.2f,0x77D9E7,Fade(Math.Sin(Math.PI*q)));
                }
                for(int i=0;i<2;i++)
                {
                    float x=32+i*13+2*sin;Line(x-7,20,x+5,32,4,0xA8EAF0);Line(x+5,32,x-7,44,4,0xA8EAF0);
                }
                break;
            }
            case "SleepDrift":
            {
                Polygon(0xB8B8EC,235,(25,22),(19,24),(14,30),(12,37),(14,44),(19,50),(26,53),
                    (34,52),(40,47),(42,41),(35,44),(29,43),(24,39),(22,33),(23,27));
                for(int i=0;i<3;i++)
                {
                    double q=(t+i/3.0)%1;float x=36+i*5+4*(float)q,y=40-28*(float)q,r=3+i*.8f;
                    byte a=Fade(Math.Min(1,Math.Min(q*7,(1-q)*7)));
                    Line(x-r,y-r,x+r,y-r,1.8f,0xDAD6FF,a);Line(x+r,y-r,x-r,y+r,1.8f,0xDAD6FF,a);Line(x-r,y+r,x+r,y+r,1.8f,0xDAD6FF,a);
                }
                break;
            }
            case "SelectionRing":
            {
                float radius=21+2*sin;Ring(32,32,radius,2.4f,0x79D6E4,Fade(.65+.25*sin));
                for(int i=0;i<4;i++)
                {
                    double a=angle+i*Math.PI/2;float dx=(float)Math.Cos(a),dy=(float)Math.Sin(a);
                    Line(32+dx*radius,32+dy*radius,32+dx*(radius+5),32+dy*(radius+5),2.5f,0xD0FAF8);
                }
                break;
            }
            case "InteractPrompt":
            {
                float y=30+3*sin;Circle(32,y,19,0xD3A76A,190);Circle(32,y,15,0x2F3748);
                Ring(32,y,16,1.7f,0xF7D49A);Line(26,y-3,32,y+3,2.8f,0xFFF1CA);Line(32,y+3,38,y-3,2.8f,0xFFF1CA);
                Polygon(0xF7D49A,255,(27,y+21),(37,y+21),(32,y+27));break;
            }
            case "ObjectiveArrow":
            {
                float y=25+5*sin;
                Ring(32,y+12,21,1.5f,0xE4C77D,Fade(.32+.20*sin));
                Polygon(0xBD8848,255,(32,y-17),(51,y+6),(39,y+6),(39,y+23),(25,y+23),(25,y+6),(13,y+6));
                Polygon(0xF5DC8B,255,(32,y-12),(45,y+3),(36,y+3),(36,y+19),(28,y+19),(28,y+3),(19,y+3));break;
            }
            case "SwitchToggle":
            {
                Line(15,32,49,32,25,0x3D5363);Line(15,32,49,32,20,0x62798C);
                Line(15,32,15+34*(float)p,32,18,0x6CB78B);
                Circle(15+34*(float)p,32,11,0xB9D2D1);Circle(13+34*(float)p,30,7,0xEAF5F2);
                if(index>=5)Star(50,14,3+1.5f*sin,0xDAF6D6);
                break;
            }
            case "LoadingDots":
            {
                for(int i=0;i<8;i++)
                {
                    double a=i*Math.PI/4;float x=32+21*(float)Math.Cos(a),y=32+21*(float)Math.Sin(a);
                    double q=((i-index+8)%8)/7.0;Circle(x,y,3+2*(float)(1-q),0x9CCFEA,Fade(1-.8*q));
                }
                break;
            }
            case "ConfirmMark":
            {
                Circle(32,32,23,0x40775C,210);Ring(32,32,23,2,0x9CE7B0);
                float first=(float)Math.Min(1,p*2),second=(float)Math.Max(0,p*2-1);
                Line(19,31,19+10*first,31+10*first,4.5f,0xD7FAD8);
                if(second>0)Line(29,41,29+16*second,41-18*second,4.5f,0xD7FAD8);
                if(index>=6)Star(48,15,4,0xFFF4BC,Fade((p-.7)/.3));break;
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
