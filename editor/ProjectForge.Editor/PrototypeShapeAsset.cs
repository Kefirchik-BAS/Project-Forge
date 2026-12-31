using SkiaSharp;

namespace ProjectForge.Editor;

internal enum PrototypeShape { Square, Circle, Diamond, Triangle, Hexagon, Ring, Arrow, Flag, Marker, Heart, Star, Shield, Key, Coin, Gem, Plus, Lock, Check, Cross,
    Tree, Bush, Rock, Crate, Barrel, Door, Fence, Bridge, Person, Robot, Creature, Cat, Car, Spaceship,
    PushButton, Lever, PressurePlate, Chest, Portal, Lamp, Battery, Gear, Clock, Terminal, Lift, Ladder,
    Panel, InventorySlot, ProgressTrack, ProgressFill, ToggleOn, ToggleOff, Pointer, SpeechBubble,
    TerrainGrass, TerrainDirt, TerrainSand, TerrainSnow, TerrainWater, TerrainStone, TerrainBrick, TerrainWood,
    TerrainMetal, TerrainCobble, TerrainAsphalt, TerrainChecker,
    CraftPotion, CraftHerb, CraftMushroom, CraftLog, CraftOre, CraftIngot, CraftCrystal, CraftFabric, CraftRope, CraftScroll, CraftBook, CraftBread, CraftApple, CraftWaterFlask, CraftLantern, CraftCompass,
    ControlPlay, ControlPause, ControlStop, ControlRestart, ControlHome, ControlBack, ControlForward, ControlSave, ControlFolder, ControlSlider,
    ControlSpeaker, ControlMute, ControlInfo, ControlWarning, ControlKeyboard, ControlMouse,
    StatusEnergy, StatusWater, StatusFire, StatusFrost, StatusRegenerate, StatusPoison, StatusEye, StatusStealth,
    StatusSpeed, StatusSlow, StatusBuff, StatusDebuff, StatusSleep, StatusAlert, StatusDuration, StatusFocus,
    PropWindow, PropStairs, PropColumn, PropArch, PropRoof, PropWell, PropPine, PropCactus, PropBench, PropChair, PropTable, PropBed, PropShelf, PropRug, PropCart, PropSignpost }
internal enum PrototypeSpriteCategory { Shapes, Navigation, Items, Interface, World, Characters, Interactive, Widgets, Terrain, Crafting, Controls, Status, Props }

/// <summary>Original tintable silhouettes and terrain tiles, immediately usable as ordinary Sprite2D images.</summary>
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
        PrototypeShape.Tree or PrototypeShape.Bush or PrototypeShape.Rock or PrototypeShape.Crate or PrototypeShape.Barrel or PrototypeShape.Door or PrototypeShape.Fence or PrototypeShape.Bridge=>PrototypeSpriteCategory.World,
        PrototypeShape.Person or PrototypeShape.Robot or PrototypeShape.Creature or PrototypeShape.Cat or PrototypeShape.Car or PrototypeShape.Spaceship=>PrototypeSpriteCategory.Characters,
        PrototypeShape.PushButton or PrototypeShape.Lever or PrototypeShape.PressurePlate or PrototypeShape.Chest or PrototypeShape.Portal or PrototypeShape.Lamp or
            PrototypeShape.Battery or PrototypeShape.Gear or PrototypeShape.Clock or PrototypeShape.Terminal or PrototypeShape.Lift or PrototypeShape.Ladder=>PrototypeSpriteCategory.Interactive,
        PrototypeShape.Panel or PrototypeShape.InventorySlot or PrototypeShape.ProgressTrack or PrototypeShape.ProgressFill or PrototypeShape.ToggleOn or PrototypeShape.ToggleOff or
            PrototypeShape.Pointer or PrototypeShape.SpeechBubble=>PrototypeSpriteCategory.Widgets,
        PrototypeShape.CraftPotion or PrototypeShape.CraftHerb or PrototypeShape.CraftMushroom or PrototypeShape.CraftLog or PrototypeShape.CraftOre or PrototypeShape.CraftIngot or PrototypeShape.CraftCrystal or PrototypeShape.CraftFabric or
            PrototypeShape.CraftRope or PrototypeShape.CraftScroll or PrototypeShape.CraftBook or PrototypeShape.CraftBread or PrototypeShape.CraftApple or PrototypeShape.CraftWaterFlask or PrototypeShape.CraftLantern or PrototypeShape.CraftCompass=>PrototypeSpriteCategory.Crafting,
        PrototypeShape.ControlPlay or PrototypeShape.ControlPause or PrototypeShape.ControlStop or PrototypeShape.ControlRestart or PrototypeShape.ControlHome or PrototypeShape.ControlBack or PrototypeShape.ControlForward or
            PrototypeShape.ControlSave or PrototypeShape.ControlFolder or PrototypeShape.ControlSlider or PrototypeShape.ControlSpeaker or PrototypeShape.ControlMute or PrototypeShape.ControlInfo or PrototypeShape.ControlWarning or
            PrototypeShape.ControlKeyboard or PrototypeShape.ControlMouse=>PrototypeSpriteCategory.Controls,
        PrototypeShape.StatusEnergy or PrototypeShape.StatusWater or PrototypeShape.StatusFire or PrototypeShape.StatusFrost or
            PrototypeShape.StatusRegenerate or PrototypeShape.StatusPoison or PrototypeShape.StatusEye or PrototypeShape.StatusStealth or
            PrototypeShape.StatusSpeed or PrototypeShape.StatusSlow or PrototypeShape.StatusBuff or PrototypeShape.StatusDebuff or
            PrototypeShape.StatusSleep or PrototypeShape.StatusAlert or PrototypeShape.StatusDuration or PrototypeShape.StatusFocus=>PrototypeSpriteCategory.Status,
        PrototypeShape.PropWindow or PrototypeShape.PropStairs or PrototypeShape.PropColumn or PrototypeShape.PropArch or PrototypeShape.PropRoof or PrototypeShape.PropWell or PrototypeShape.PropPine or PrototypeShape.PropCactus or
            PrototypeShape.PropBench or PrototypeShape.PropChair or PrototypeShape.PropTable or PrototypeShape.PropBed or PrototypeShape.PropShelf or PrototypeShape.PropRug or PrototypeShape.PropCart or PrototypeShape.PropSignpost=>PrototypeSpriteCategory.Props,
        _ when IsTerrain(shape)=>PrototypeSpriteCategory.Terrain,
        _=>throw new ArgumentOutOfRangeException(nameof(shape))
    };
    internal static bool IsTerrain(PrototypeShape shape)=>(int)shape>=(int)PrototypeShape.TerrainGrass&&(int)shape<=(int)PrototypeShape.TerrainChecker;
    internal static string CategoryKey(PrototypeSpriteCategory category)=>"PrototypeGalleryCategory"+category;
    internal static string NameKey(PrototypeShape shape)=>"PrototypeName"+shape;
    internal static string ActionKey(PrototypeShape shape)=>"PrototypeAdd"+shape;

    /// <summary>Render a transparent silhouette or an opaque colored terrain tile. Tint is for in-memory previews only.</summary>
    internal static SKData Encode(PrototypeShape shape,int tint=0xFFFFFF)
    {
        if(!Enum.IsDefined(shape))throw new ArgumentOutOfRangeException(nameof(shape));
        if(tint is <0 or >0xFFFFFF)throw new ArgumentOutOfRangeException(nameof(tint));
        if(IsTerrain(shape))return PrototypeTerrainAsset.Encode(shape,tint);
        var color=new SKColor((byte)(tint>>16),(byte)((tint>>8)&255),(byte)(tint&255));
        using var bitmap=new SKBitmap(Size,Size,SKColorType.Rgba8888,SKAlphaType.Premul);
        using var canvas=new SKCanvas(bitmap);
        using var paint=new SKPaint{Color=color,IsAntialias=true};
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
            case PrototypeShape.Tree:
                canvas.DrawRect(new SKRect(28,38,36,60),paint);
                canvas.DrawCircle(32,23,19,paint);canvas.DrawCircle(19,31,14,paint);canvas.DrawCircle(45,31,14,paint);break;
            case PrototypeShape.Bush:
                canvas.DrawCircle(17,37,12,paint);canvas.DrawCircle(30,26,17,paint);canvas.DrawCircle(47,37,12,paint);
                canvas.DrawRoundRect(new SKRect(6,36,58,51),10,10,paint);break;
            case PrototypeShape.Rock:
                Polygon(7,36,14,19,29,8,47,13,57,30,59,48,42,55,18,53);HolePolygon(13,37,27,17,32,17,18,38);break;
            case PrototypeShape.Crate:
                canvas.DrawRoundRect(new SKRect(6,6,58,58),3,3,paint);HoleRect(12,12,52,52);
                Stroke(16,16,48,48);Stroke(48,16,16,48);break;
            case PrototypeShape.Barrel:
                canvas.DrawRoundRect(new SKRect(12,5,52,59),12,12,paint);
                HoleRect(12,18,52,22);HoleRect(12,42,52,46);break;
            case PrototypeShape.Door:
                canvas.DrawRoundRect(new SKRect(10,4,54,60),3,3,paint);HoleRect(16,10,48,58);
                canvas.DrawRect(new SKRect(19,13,45,58),paint);HoleCircle(39,35,3);break;
            case PrototypeShape.Fence:
                canvas.DrawRect(new SKRect(5,25,59,31),paint);canvas.DrawRect(new SKRect(5,42,59,48),paint);
                for(int x=9;x<=47;x+=19)Polygon(x,58,x,15,x+5,7,x+10,15,x+10,58);break;
            case PrototypeShape.Bridge:
                canvas.DrawRect(new SKRect(5,12,59,18),paint);canvas.DrawRect(new SKRect(5,46,59,52),paint);
                for(int x=6;x<56;x+=10)canvas.DrawRect(new SKRect(x,20,x+8,44),paint);break;
            case PrototypeShape.Person:
                canvas.DrawCircle(32,13,9,paint);Stroke(12,34,32,24,52,34);Stroke(32,27,32,43);Stroke(32,42,19,57);Stroke(32,42,45,57);break;
            case PrototypeShape.Robot:
                canvas.DrawRoundRect(new SKRect(12,13,52,55),6,6,paint);canvas.DrawRect(new SKRect(29,5,35,14),paint);
                canvas.DrawCircle(32,6,4,paint);HoleRect(18,23,26,31);HoleRect(38,23,46,31);HoleRect(22,39,42,44);break;
            case PrototypeShape.Creature:
                canvas.DrawOval(new SKRect(6,15,58,54),paint);Polygon(10,20,10,6,24,17);Polygon(40,17,54,6,54,20);
                Stroke(18,46,12,57);Stroke(46,46,52,57);HoleCircle(23,31,5);HoleCircle(41,31,5);break;
            case PrototypeShape.Cat:
                canvas.DrawOval(new SKRect(10,18,54,58),paint);Polygon(11,28,12,6,28,21);Polygon(36,21,52,6,53,28);
                HoleCircle(23,34,4);HoleCircle(41,34,4);HolePolygon(28,43,36,43,32,48);break;
            case PrototypeShape.Car:
                canvas.DrawRoundRect(new SKRect(15,5,49,59),10,10,paint);
                for(int wheelY=15;wheelY<=41;wheelY+=26){canvas.DrawRoundRect(new SKRect(9,wheelY,16,wheelY+12),2,2,paint);canvas.DrawRoundRect(new SKRect(48,wheelY,55,wheelY+12),2,2,paint);}
                HoleRect(20,19,44,28);HoleRect(20,42,44,49);break;
            case PrototypeShape.Spaceship:
                Polygon(32,4,43,29,58,51,43,48,37,57,27,57,21,48,6,51,21,29);HoleCircle(32,27,6);break;
            case PrototypeShape.PushButton:
                canvas.DrawRoundRect(new SKRect(5,5,59,59),10,10,paint);HoleRoundRect(10,10,54,54,7);
                canvas.DrawCircle(32,32,17,paint);HoleCircle(32,32,8);canvas.DrawCircle(32,32,4,paint);break;
            case PrototypeShape.Lever:
                canvas.DrawRoundRect(new SKRect(7,44,57,58),5,5,paint);
                ThinStroke(9,30,46,43,15);canvas.DrawCircle(45,12,8,paint);HoleCircle(45,12,3);
                canvas.DrawCircle(30,46,9,paint);HoleCircle(30,46,4);break;
            case PrototypeShape.PressurePlate:
                Polygon(12,18,52,18,59,37,50,48,14,48,5,37);
                HolePolygon(16,24,48,24,51,34,13,34);
                canvas.DrawRoundRect(new SKRect(7,49,57,54),2,2,paint);break;
            case PrototypeShape.Chest:
                canvas.DrawRoundRect(new SKRect(5,10,59,55),8,8,paint);HoleRect(5,27,59,31);
                HoleRect(12,12,17,49);HoleRect(47,12,52,49);
                canvas.DrawRoundRect(new SKRect(26,23,38,38),3,3,paint);HoleCircle(32,30,3);break;
            case PrototypeShape.Portal:
                canvas.DrawOval(new SKRect(10,4,54,60),paint);HoleOval(18,11,46,53);HoleRect(7,30,12,34);HoleRect(52,30,57,34);
                Polygon(32,17,37,32,32,47,27,32);break;
            case PrototypeShape.Lamp:
                canvas.DrawCircle(32,24,15,paint);HoleCircle(32,24,8);
                canvas.DrawRoundRect(new SKRect(23,39,41,46),2,2,paint);canvas.DrawRoundRect(new SKRect(26,48,38,54),2,2,paint);
                ThinStroke(3,8,24,4,24);ThinStroke(3,56,24,60,24);ThinStroke(3,15,7,10,4);ThinStroke(3,49,7,54,4);break;
            case PrototypeShape.Battery:
                canvas.DrawRoundRect(new SKRect(7,17,53,47),5,5,paint);
                canvas.DrawRoundRect(new SKRect(53,25,59,39),2,2,paint);HoleRoundRect(12,22,48,42,2);
                for(int cell=16;cell<43;cell+=10)canvas.DrawRoundRect(new SKRect(cell,25,cell+7,39),1,1,paint);break;
            case PrototypeShape.Gear:
                var teeth=new float[64];
                for(int tooth=0;tooth<32;tooth++)
                {
                    double a=-Math.PI/2+tooth*Math.PI/16;double radius=tooth%4 is 0 or 1?27:21;
                    teeth[2*tooth]=(float)(32+radius*Math.Cos(a));teeth[2*tooth+1]=(float)(32+radius*Math.Sin(a));
                }
                Polygon(teeth);HoleCircle(32,32,11);break;
            case PrototypeShape.Clock:
                canvas.DrawCircle(32,32,27,paint);HoleCircle(32,32,21);
                ThinStroke(5,32,17,32,32,43,38);
                canvas.DrawCircle(32,32,4,paint);break;
            case PrototypeShape.Terminal:
                canvas.DrawRoundRect(new SKRect(6,7,58,45),5,5,paint);HoleRoundRect(12,13,52,36,3);
                ThinStroke(3,17,19,23,25,17,31);ThinStroke(3,27,31,37,31);
                canvas.DrawRoundRect(new SKRect(27,45,37,52),2,2,paint);canvas.DrawRoundRect(new SKRect(17,52,47,58),2,2,paint);break;
            case PrototypeShape.Lift:
                canvas.DrawRoundRect(new SKRect(5,5,59,59),3,3,paint);HoleRect(11,11,53,53);
                Polygon(22,25,32,14,42,25);Polygon(22,39,32,50,42,39);
                ThinStroke(3,22,32,42,32);break;
            case PrototypeShape.Ladder:
                canvas.DrawRoundRect(new SKRect(13,5,19,59),2,2,paint);canvas.DrawRoundRect(new SKRect(45,5,51,59),2,2,paint);
                for(int rung=11;rung<58;rung+=11)canvas.DrawRoundRect(new SKRect(17,rung,47,rung+5),1,1,paint);break;
            case PrototypeShape.Panel:
                canvas.DrawRoundRect(new SKRect(4,8,60,56),8,8,paint);HoleRoundRect(9,13,55,51,5);
                canvas.DrawRoundRect(new SKRect(14,17,50,23),2,2,paint);break;
            case PrototypeShape.InventorySlot:
                canvas.DrawRoundRect(new SKRect(5,5,59,59),7,7,paint);HoleRoundRect(11,11,53,53,4);
                canvas.DrawRect(new SKRect(43,43,53,53),paint);HoleRect(46,46,50,50);break;
            case PrototypeShape.ProgressTrack:
                canvas.DrawRoundRect(new SKRect(4,21,60,43),11,11,paint);HoleRoundRect(8,25,56,39,7);break;
            case PrototypeShape.ProgressFill:
                canvas.DrawRoundRect(new SKRect(8,25,56,39),7,7,paint);break;
            case PrototypeShape.ToggleOn:
                canvas.DrawRoundRect(new SKRect(5,17,59,47),15,15,paint);HoleRoundRect(9,21,55,43,11);
                canvas.DrawCircle(44,32,10,paint);ThinStroke(3,15,32,23,32);break;
            case PrototypeShape.ToggleOff:
                canvas.DrawRoundRect(new SKRect(5,17,59,47),15,15,paint);HoleRoundRect(9,21,55,43,11);
                canvas.DrawCircle(20,32,10,paint);HoleCircle(44,32,3);break;
            case PrototypeShape.Pointer:
                Polygon(12,5,53,37,34,38,42,55,32,59,24,41,12,51);break;
            case PrototypeShape.SpeechBubble:
                canvas.DrawRoundRect(new SKRect(5,9,59,45),11,11,paint);Polygon(12,38,12,57,33,43);
                HoleRoundRect(10,14,54,40,7);
                for(int dot=20;dot<=44;dot+=12)canvas.DrawCircle(dot,27,3,paint);break;
            case PrototypeShape.CraftPotion:
                canvas.DrawRoundRect(new SKRect(24,5,40,12),2,2,paint);canvas.DrawRect(new SKRect(27,12,37,24),paint);
                canvas.DrawOval(new SKRect(13,20,51,59),paint);HoleOval(19,26,45,53);
                canvas.DrawOval(new SKRect(21,37,43,51),paint);HoleCircle(27,41,2);break;
            case PrototypeShape.CraftHerb:
                ThinStroke(5,32,58,32,20);ThinStroke(4,32,39,14,24);ThinStroke(4,32,33,50,18);
                canvas.DrawOval(new SKRect(22,5,42,29),paint);
                Polygon(8,15,21,17,28,30,17,34,8,27);Polygon(56,9,43,12,36,25,48,29,56,22);break;
            case PrototypeShape.CraftMushroom:
                canvas.DrawRoundRect(new SKRect(24,33,40,57),6,6,paint);
                canvas.DrawOval(new SKRect(7,8,57,39),paint);HoleRect(7,32,57,34);
                HoleCircle(23,21,4);HoleCircle(40,18,3);HoleCircle(38,28,2);break;
            case PrototypeShape.CraftLog:
                Polygon(13,26,40,8,57,20,55,36,30,55,13,44);
                canvas.DrawOval(new SKRect(7,24,34,56),paint);HoleOval(11,28,30,52);
                canvas.DrawOval(new SKRect(15,32,26,48),paint);HoleOval(18,36,23,44);
                HolePolygon(33,28,48,16,50,19,35,31);HolePolygon(37,36,51,25,53,28,39,39);break;
            case PrototypeShape.CraftOre:
                Polygon(5,42,13,21,27,17,37,7,50,16,58,38,53,53,27,59);
                HolePolygon(13,39,21,26,30,31,24,43);HolePolygon(36,16,46,19,50,30,39,27);
                HolePolygon(39,44,47,38,52,45,45,51);break;
            case PrototypeShape.CraftIngot:
                Polygon(7,25,18,10,46,10,57,25,53,51,11,51);
                HolePolygon(13,25,20,16,44,16,51,25,47,29,17,29);
                HoleRect(12,35,52,38);break;
            case PrototypeShape.CraftCrystal:
                Polygon(6,43,16,19,24,34,32,5,43,27,52,17,59,46,44,58,17,58);
                HolePolygon(28,27,32,14,35,28,32,47);HolePolygon(16,31,20,39,17,49,12,43);
                HolePolygon(49,31,53,43,46,49,43,43);break;
            case PrototypeShape.CraftFabric:
                Polygon(5,12,45,8,58,20,58,47,19,55,7,43);
                HolePolygon(10,18,41,14,49,21,18,26);HolePolygon(17,30,53,24,53,28,17,34);
                HolePolygon(18,42,55,36,55,40,18,46);break;
            case PrototypeShape.CraftRope:
                canvas.DrawOval(new SKRect(6,5,58,51),paint);HoleOval(14,12,50,44);
                canvas.DrawOval(new SKRect(18,16,46,40),paint);HoleOval(24,20,40,35);
                ThinStroke(7,46,45,52,51,47,58,36,57);break;
            case PrototypeShape.CraftScroll:
                canvas.DrawRoundRect(new SKRect(8,7,54,18),5,5,paint);
                canvas.DrawRect(new SKRect(14,15,48,47),paint);
                canvas.DrawRoundRect(new SKRect(10,46,56,57),5,5,paint);
                HoleRect(20,25,42,28);HoleRect(20,32,42,35);HoleRect(20,39,33,42);break;
            case PrototypeShape.CraftBook:
                canvas.DrawRoundRect(new SKRect(9,5,55,59),4,4,paint);
                HoleRect(15,10,18,54);HoleRoundRect(23,13,49,31,2);
                HoleRect(25,40,47,43);HoleRect(25,47,42,50);break;
            case PrototypeShape.CraftBread:
                canvas.DrawRoundRect(new SKRect(5,17,59,53),17,17,paint);
                HolePolygon(16,20,22,20,14,43,9,43);HolePolygon(32,18,38,18,27,46,21,46);
                HolePolygon(48,20,54,22,42,45,36,45);break;
            case PrototypeShape.CraftApple:
                canvas.DrawOval(new SKRect(7,18,35,57),paint);canvas.DrawOval(new SKRect(29,18,57,57),paint);
                ThinStroke(5,32,20,34,7);Polygon(35,12,41,5,55,6,49,15,36,16);
                HoleOval(14,26,21,37);break;
            case PrototypeShape.CraftWaterFlask:
                canvas.DrawRoundRect(new SKRect(22,5,42,13),2,2,paint);canvas.DrawRect(new SKRect(25,13,39,20),paint);
                canvas.DrawRoundRect(new SKRect(12,19,52,59),13,13,paint);
                HoleRoundRect(17,25,47,52,9);canvas.DrawRect(new SKRect(20,39,44,46),paint);
                HoleRect(24,42,40,44);break;
            case PrototypeShape.CraftLantern:
                ThinStroke(4,18,14,18,8,24,4,40,4,46,8,46,14);
                canvas.DrawRoundRect(new SKRect(15,12,49,20),4,4,paint);
                Polygon(18,19,46,19,52,50,12,50);HolePolygon(23,24,41,24,46,44,18,44);
                canvas.DrawRoundRect(new SKRect(9,49,55,58),4,4,paint);
                Polygon(32,25,38,35,35,43,28,43,26,36);break;
            case PrototypeShape.CraftCompass:
                canvas.DrawCircle(32,34,25,paint);HoleCircle(32,34,20);
                canvas.DrawRoundRect(new SKRect(25,4,39,12),3,3,paint);
                Polygon(32,14,43,43,32,39,21,43);HolePolygon(32,22,32,35,25,39);
                canvas.DrawCircle(32,34,3,paint);break;
            // Original neutral action glyphs use the same transparent/tintable sprite pipeline.
            case PrototypeShape.ControlPlay:
                Polygon(17,7,56,32,17,57);break;
            case PrototypeShape.ControlPause:
                canvas.DrawRoundRect(new SKRect(13,7,27,57),3,3,paint);
                canvas.DrawRoundRect(new SKRect(37,7,51,57),3,3,paint);break;
            case PrototypeShape.ControlStop:
                canvas.DrawRoundRect(new SKRect(10,10,54,54),5,5,paint);break;
            case PrototypeShape.ControlRestart:
                using(var arc=new SKPaint{Color=color,IsAntialias=true,Style=SKPaintStyle.Stroke,StrokeWidth=8,StrokeCap=SKStrokeCap.Round})
                    canvas.DrawArc(new SKRect(9,9,55,55),-45,290,false,arc);
                Polygon(6,10,28,12,16,30);break;
            case PrototypeShape.ControlHome:
                Polygon(5,27,32,5,59,27,51,27,51,58,13,58,13,27);
                HoleRoundRect(27,39,39,58,2);break;
            case PrototypeShape.ControlBack:
                ThinStroke(9,34,11,13,32,34,53);ThinStroke(9,13,32,56,32);break;
            case PrototypeShape.ControlForward:
                ThinStroke(9,30,11,51,32,30,53);ThinStroke(9,8,32,51,32);break;
            case PrototypeShape.ControlSave:
                Polygon(7,6,45,6,57,18,57,58,7,58);
                HoleRoundRect(16,6,41,26,2);HoleRoundRect(17,36,47,51,3);
                canvas.DrawRect(new SKRect(31,8,37,22),paint);break;
            case PrototypeShape.ControlFolder:
                Polygon(5,15,23,15,30,23,58,23,58,54,5,54);
                HoleRect(10,29,53,33);break;
            case PrototypeShape.ControlSlider:
                ThinStroke(5,9,14,55,14);ThinStroke(5,9,32,55,32);ThinStroke(5,9,50,55,50);
                canvas.DrawCircle(23,14,8,paint);canvas.DrawCircle(43,32,8,paint);canvas.DrawCircle(29,50,8,paint);
                HoleCircle(23,14,3);HoleCircle(43,32,3);HoleCircle(29,50,3);break;
            case PrototypeShape.ControlSpeaker:
                Polygon(6,23,20,23,33,12,33,52,20,41,6,41);
                using(var waves=new SKPaint{Color=color,IsAntialias=true,Style=SKPaintStyle.Stroke,StrokeWidth=5,StrokeCap=SKStrokeCap.Round})
                {
                    canvas.DrawArc(new SKRect(19,15,51,49),-55,110,false,waves);
                    canvas.DrawArc(new SKRect(11,7,59,57),-55,110,false,waves);
                }
                break;
            case PrototypeShape.ControlMute:
                Polygon(6,23,20,23,33,12,33,52,20,41,6,41);
                ThinStroke(6,41,24,57,40);ThinStroke(6,57,24,41,40);break;
            case PrototypeShape.ControlInfo:
                canvas.DrawCircle(32,32,27,paint);HoleCircle(32,32,21);
                canvas.DrawCircle(32,20,4,paint);canvas.DrawRoundRect(new SKRect(28,28,36,47),3,3,paint);break;
            case PrototypeShape.ControlWarning:
                Polygon(32,5,60,55,4,55);
                HoleRoundRect(29,21,35,38,2);HoleCircle(32,46,3);break;
            case PrototypeShape.ControlKeyboard:
                canvas.DrawRoundRect(new SKRect(5,12,59,52),5,5,paint);
                for(int y=18;y<=34;y+=8)for(int x=11;x<=47;x+=9)HoleRoundRect(x,y,x+6,y+5,1);
                HoleRoundRect(17,42,47,47,1);break;
            case PrototypeShape.ControlMouse:
                canvas.DrawRoundRect(new SKRect(15,5,49,59),17,17,paint);
                HoleRect(30,8,34,28);HoleRect(17,27,47,30);break;
            // Status icons are legible at small HUD sizes, and their color is chosen by each game.
            case PrototypeShape.StatusEnergy:
                Polygon(35,4,10,37,29,37,24,60,55,26,36,26,42,4);break;
            case PrototypeShape.StatusWater:
                using(var drop=new SKPath())
                {
                    drop.MoveTo(32,5);drop.CubicTo(25,18,11,30,11,41);drop.CubicTo(11,54,20,60,32,60);
                    drop.CubicTo(44,60,53,54,53,41);drop.CubicTo(53,30,39,18,32,5);drop.Close();canvas.DrawPath(drop,paint);
                }
                HoleOval(18,36,26,50);break;
            case PrototypeShape.StatusFire:
                using(var flame=new SKPath())
                {
                    flame.MoveTo(34,5);flame.CubicTo(51,17,45,24,52,29);flame.CubicTo(65,49,47,59,32,59);
                    flame.CubicTo(11,59,4,45,13,28);flame.CubicTo(11,41,27,31,24,23);flame.CubicTo(22,16,30,12,34,5);
                    flame.Close();canvas.DrawPath(flame,paint);
                }
                HolePolygon(32,31,21,47,27,55,37,55,43,47);break;
            case PrototypeShape.StatusFrost:
                ThinStroke(5,32,5,32,59);ThinStroke(5,8,18,56,46);ThinStroke(5,8,46,56,18);
                ThinStroke(4,23,11,32,20,41,11);ThinStroke(4,23,53,32,44,41,53);
                ThinStroke(4,8,29,20,25,18,12);ThinStroke(4,56,35,44,39,46,52);
                ThinStroke(4,8,35,20,39,18,52);ThinStroke(4,56,29,44,25,46,12);break;
            case PrototypeShape.StatusRegenerate:
                using(var leaf=new SKPath())
                {
                    leaf.MoveTo(50,7);leaf.CubicTo(15,9,7,24,16,40);
                    leaf.CubicTo(29,55,53,48,50,7);leaf.Close();canvas.DrawPath(leaf,paint);
                }
                ThinStroke(5,9,56,32,32,46,14);HolePolygon(21,29,31,31,36,21,37,27,32,37);break;
            case PrototypeShape.StatusPoison:
                canvas.DrawRoundRect(new SKRect(10,8,54,45),18,18,paint);
                canvas.DrawRoundRect(new SKRect(19,35,45,56),5,5,paint);
                HoleCircle(22,27,7);HoleCircle(42,27,7);HolePolygon(32,33,27,42,37,42);
                HoleRect(26,47,29,56);HoleRect(35,47,38,56);break;
            case PrototypeShape.StatusEye:
            case PrototypeShape.StatusStealth:
                using(var eye=new SKPath())
                {
                    eye.MoveTo(4,32);eye.CubicTo(19,12,45,12,60,32);eye.CubicTo(45,52,19,52,4,32);eye.Close();canvas.DrawPath(eye,paint);
                }
                HoleCircle(32,32,13);canvas.DrawCircle(32,32,7,paint);
                if(shape==PrototypeShape.StatusStealth)
                {
                    HolePolygon(5,13,13,5,59,51,51,59);
                    ThinStroke(5,8,8,56,56);
                }
                break;
            case PrototypeShape.StatusSpeed:
                ThinStroke(6,7,20,36,20,45,12);ThinStroke(6,12,32,53,32);
                ThinStroke(6,7,44,36,44,45,52);Polygon(48,22,60,32,48,42);break;
            case PrototypeShape.StatusSlow:
                canvas.DrawRoundRect(new SKRect(7,11,36,38),12,12,paint);
                HoleRoundRect(13,17,30,32,6);
                canvas.DrawRoundRect(new SKRect(28,26,57,53),12,12,paint);
                HoleRoundRect(34,32,51,47,6);ThinStroke(6,22,28,42,38);break;
            case PrototypeShape.StatusBuff:
                Polygon(7,29,32,5,57,29,47,29,32,15,17,29);
                Polygon(7,50,32,26,57,50,47,50,32,36,17,50);break;
            case PrototypeShape.StatusDebuff:
                Polygon(7,14,17,14,32,28,47,14,57,14,32,38);
                Polygon(7,35,17,35,32,49,47,35,57,35,32,59);break;
            case PrototypeShape.StatusSleep:
                canvas.DrawCircle(28,33,25,paint);HoleCircle(39,23,23);
                ThinStroke(3,43,9,59,9,46,22,59,22);break;
            case PrototypeShape.StatusAlert:
                using(var bell=new SKPath())
                {
                    bell.MoveTo(10,48);bell.LineTo(16,39);bell.LineTo(16,25);bell.CubicTo(16,16,24,11,32,11);
                    bell.CubicTo(40,11,48,16,48,25);bell.LineTo(48,39);bell.LineTo(54,48);bell.Close();canvas.DrawPath(bell,paint);
                }
                canvas.DrawCircle(32,8,4,paint);canvas.DrawCircle(32,53,6,paint);HoleRect(23,45,41,48);break;
            case PrototypeShape.StatusDuration:
                canvas.DrawRoundRect(new SKRect(12,5,52,11),2,2,paint);
                canvas.DrawRoundRect(new SKRect(12,53,52,59),2,2,paint);
                Polygon(16,10,48,10,46,21,36,32,46,43,48,54,16,54,18,43,28,32,18,21);
                HolePolygon(22,14,42,14,38,21,32,27,26,21);HolePolygon(22,50,42,50,32,37);break;
            case PrototypeShape.StatusFocus:
                canvas.DrawCircle(32,32,24,paint);HoleCircle(32,32,19);
                canvas.DrawCircle(32,32,9,paint);HoleCircle(32,32,4);
                ThinStroke(5,32,5,32,17);ThinStroke(5,32,47,32,59);
                ThinStroke(5,5,32,17,32);ThinStroke(5,47,32,59,32);break;
            case PrototypeShape.PropWindow:
                canvas.DrawRoundRect(new SKRect(8,5,56,59),5,5,paint);
                HoleRoundRect(14,11,29,30,2);HoleRoundRect(35,11,50,30,2);
                HoleRoundRect(14,36,29,51,2);HoleRoundRect(35,36,50,51,2);
                canvas.DrawRoundRect(new SKRect(5,54,59,59),2,2,paint);break;
            case PrototypeShape.PropStairs:
                Polygon(5,58,5,45,19,45,19,33,33,33,33,21,47,21,47,7,59,7,59,58);
                HoleRect(20,46,53,49);HoleRect(34,34,53,37);HoleRect(48,22,53,25);break;
            case PrototypeShape.PropColumn:
                canvas.DrawRoundRect(new SKRect(12,5,52,13),2,2,paint);
                canvas.DrawRect(new SKRect(18,13,46,51),paint);
                canvas.DrawRoundRect(new SKRect(9,51,55,59),2,2,paint);
                HoleRoundRect(25,17,28,47,1);HoleRoundRect(35,17,38,47,1);break;
            case PrototypeShape.PropArch:
                canvas.DrawRoundRect(new SKRect(5,6,59,59),22,22,paint);
                HoleRoundRect(16,18,48,66,15);HoleRect(5,35,11,38);HoleRect(53,35,59,38);break;
            case PrototypeShape.PropRoof:
                Polygon(3,27,32,5,61,27,55,34,32,17,9,34);
                Polygon(12,35,32,20,52,35,52,56,12,56);
                HoleRect(12,42,52,45);HoleRect(12,51,52,54);break;
            case PrototypeShape.PropWell:
                canvas.DrawOval(new SKRect(5,28,59,59),paint);HoleOval(12,33,52,51);
                canvas.DrawRect(new SKRect(12,14,18,39),paint);canvas.DrawRect(new SKRect(46,14,52,39),paint);
                Polygon(5,17,32,5,59,17,55,22,32,12,9,22);
                ThinStroke(3,32,15,32,43);canvas.DrawRoundRect(new SKRect(27,42,37,48),2,2,paint);break;
            case PrototypeShape.PropPine:
                canvas.DrawRect(new SKRect(27,45,37,59),paint);
                Polygon(32,3,48,24,40,24,55,39,45,39,60,53,4,53,19,39,9,39,24,24,16,24);break;
            case PrototypeShape.PropCactus:
                canvas.DrawRoundRect(new SKRect(25,5,39,57),7,7,paint);
                ThinStroke(10,11,24,11,37,30,37);ThinStroke(10,53,17,53,30,34,30);
                HoleRect(31,13,34,21);HoleRect(31,28,34,36);HoleRect(31,43,34,49);break;
            case PrototypeShape.PropBench:
                canvas.DrawRoundRect(new SKRect(7,13,57,27),3,3,paint);
                canvas.DrawRoundRect(new SKRect(5,34,59,44),3,3,paint);
                canvas.DrawRect(new SKRect(12,25,18,57),paint);canvas.DrawRect(new SKRect(46,25,52,57),paint);
                HoleRect(10,19,54,21);break;
            case PrototypeShape.PropChair:
                canvas.DrawRoundRect(new SKRect(15,5,49,26),4,4,paint);
                HoleRect(21,11,43,20);
                canvas.DrawRoundRect(new SKRect(12,30,52,40),4,4,paint);
                canvas.DrawRect(new SKRect(16,39,22,58),paint);canvas.DrawRect(new SKRect(42,39,48,58),paint);
                ThinStroke(5,18,25,18,30);ThinStroke(5,46,25,46,30);break;
            case PrototypeShape.PropTable:
                canvas.DrawRoundRect(new SKRect(5,12,59,32),5,5,paint);
                HoleRoundRect(10,17,54,19,1);
                canvas.DrawRect(new SKRect(10,31,18,58),paint);canvas.DrawRect(new SKRect(46,31,54,58),paint);
                ThinStroke(4,17,40,47,40);break;
            case PrototypeShape.PropBed:
                canvas.DrawRoundRect(new SKRect(8,9,56,51),7,7,paint);
                HoleRoundRect(13,14,51,26,4);HoleRect(13,31,51,34);
                canvas.DrawRect(new SKRect(8,50,15,58),paint);canvas.DrawRect(new SKRect(49,50,56,58),paint);
                ThinStroke(4,17,18,30,18);ThinStroke(4,34,18,47,18);break;
            case PrototypeShape.PropShelf:
                canvas.DrawRoundRect(new SKRect(8,5,56,59),3,3,paint);
                HoleRect(13,10,51,25);HoleRect(13,30,51,45);HoleRect(13,50,51,54);
                canvas.DrawRect(new SKRect(16,13,22,25),paint);canvas.DrawRect(new SKRect(25,10,32,25),paint);
                Polygon(35,13,40,12,44,25,39,25);canvas.DrawRoundRect(new SKRect(19,35,32,45),2,2,paint);
                canvas.DrawRoundRect(new SKRect(36,33,47,45),2,2,paint);break;
            case PrototypeShape.PropRug:
                canvas.DrawRoundRect(new SKRect(7,9,57,55),4,4,paint);HoleRoundRect(12,14,52,50,2);
                Polygon(32,18,46,32,32,46,18,32);HolePolygon(32,24,40,32,32,40,24,32);
                for(int fringe=10;fringe<56;fringe+=8){canvas.DrawRect(new SKRect(fringe,5,fringe+3,10),paint);canvas.DrawRect(new SKRect(fringe,54,fringe+3,59),paint);}break;
            case PrototypeShape.PropCart:
                Polygon(7,11,52,11,47,37,15,37);HolePolygon(14,17,45,17,42,31,19,31);
                ThinStroke(5,49,15,58,6);ThinStroke(5,19,38,44,38);
                canvas.DrawCircle(20,49,10,paint);canvas.DrawCircle(43,49,10,paint);
                HoleCircle(20,49,4);HoleCircle(43,49,4);break;
            case PrototypeShape.PropSignpost:
                canvas.DrawRoundRect(new SKRect(28,5,36,59),2,2,paint);
                Polygon(7,10,47,10,58,19,47,28,7,28);HoleRect(12,17,43,20);
                Polygon(57,32,17,32,6,41,17,50,57,50);HoleRect(21,39,52,42);break;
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
        void HoleRoundRect(float left,float top,float right,float bottom,float radius)
        {
            using var clear=new SKPaint{BlendMode=SKBlendMode.Clear,IsAntialias=true};canvas.DrawRoundRect(new SKRect(left,top,right,bottom),radius,radius,clear);
        }
        void HoleOval(float left,float top,float right,float bottom)
        {
            using var clear=new SKPaint{BlendMode=SKBlendMode.Clear,IsAntialias=true};canvas.DrawOval(new SKRect(left,top,right,bottom),clear);
        }
        void HoleRect(float left,float top,float right,float bottom)
        {
            using var clear=new SKPaint{BlendMode=SKBlendMode.Clear,IsAntialias=true};canvas.DrawRect(new SKRect(left,top,right,bottom),clear);
        }
        void HolePolygon(params float[] points)
        {
            using var clear=new SKPaint{BlendMode=SKBlendMode.Clear,IsAntialias=true};DrawPolygon(clear,points);
        }
        void Stroke(params float[] points)=>ThinStroke(10,points);
        void ThinStroke(float width,params float[] points)
        {
            using var stroke=new SKPaint{Color=color,IsAntialias=true,Style=SKPaintStyle.Stroke,StrokeWidth=width,StrokeCap=SKStrokeCap.Round,StrokeJoin=SKStrokeJoin.Round};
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
