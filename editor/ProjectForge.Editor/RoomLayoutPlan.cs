using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Doorway is a physical gap between independent static wall objects, not a script or hidden collider.</summary>
internal enum RoomOpening { None, Top, Right, Bottom, Left }
internal enum RoomLayoutPresetKind { Room, Hall, Corridor, Junction }
internal sealed record RoomLayoutPreset(double Width,double Height,double Thickness,RoomOpeningSpec[] Openings);
internal sealed record RoomOpeningSpec(RoomOpening Side,double Width,double Offset);
internal sealed record RoomLayoutRequest(double X,double Y,double Width,double Height,double Thickness,RoomOpening Opening,double DoorWidth,double DoorOffset,PrototypeShape Material,
    RoomOpeningSpec[]? AdditionalOpenings=null,PrototypeShape? FloorMaterial=null);
internal sealed record RoomWall(string Side,int Segment,Rect Bounds)
{
    internal ForgeTransform2D Pose=>new(Bounds.Center.X,Bounds.Center.Y,0,Bounds.Width/RoomLayoutPlan.LocalWallSize,Bounds.Height/RoomLayoutPlan.LocalWallSize);
}
internal sealed record RoomFloor(int Segment,Rect Bounds)
{
    internal ForgeTransform2D Pose=>new(Bounds.Center.X,Bounds.Center.Y,0,Bounds.Width/RoomLayoutPlan.LocalWallSize,Bounds.Height/RoomLayoutPlan.LocalWallSize);
}
internal sealed record RoomLayoutReview(RoomLayoutRequest Request,RoomWall[] Walls,RoomFloor[] Floors,string? Error)
{
    internal bool CanApply=>Error is null&&Walls.Length>0;
}

/// <summary>Compute a bounded, exact orthogonal room perimeter with optional adjustable doorway and no overlapping wall interiors.</summary>
internal static class RoomLayoutPlan
{
    internal const int MaximumSceneObjects=2048;
    internal const double LocalWallSize=64;
    internal static PrototypeShape[] Materials()=>[PrototypeShape.TerrainBrick,PrototypeShape.TerrainStone,PrototypeShape.TerrainWood,PrototypeShape.TerrainMetal];
    internal static PrototypeShape[] FloorMaterials()=>[PrototypeShape.TerrainWood,PrototypeShape.TerrainStone,PrototypeShape.TerrainBrick,PrototypeShape.TerrainMetal,
        PrototypeShape.TerrainGrass,PrototypeShape.TerrainDirt,PrototypeShape.TerrainSand,PrototypeShape.TerrainChecker];
    private const double MaxSegment=LocalWallSize*10;
    // Leave sub-microunit slack so a fractional world origin cannot round a segment above the authored scale limit.
    private const double SegmentTarget=MaxSegment-0.000001;
    /// <summary>Ready geometric plans; applying a preset never changes the centre or selected materials.</summary>
    internal static RoomLayoutPreset Preset(RoomLayoutPresetKind kind)=>kind switch
    {
        RoomLayoutPresetKind.Room=>new(320,240,24,[new(RoomOpening.Bottom,64,0)]),
        RoomLayoutPresetKind.Hall=>new(640,480,32,[new(RoomOpening.Top,96,0),new(RoomOpening.Bottom,96,0)]),
        RoomLayoutPresetKind.Corridor=>new(480,96,20,[new(RoomOpening.Left,64,0),new(RoomOpening.Right,64,0)]),
        RoomLayoutPresetKind.Junction=>new(192,192,24,[new(RoomOpening.Top,64,0),new(RoomOpening.Right,64,0),new(RoomOpening.Bottom,64,0),new(RoomOpening.Left,64,0)]),
        _=>throw new ArgumentOutOfRangeException(nameof(kind))
    };
    internal static RoomLayoutReview Review(RoomLayoutRequest request,int existingObjects)
    {
        RoomLayoutReview Fail(string key)=>new(request,[],[],key);
        double x=request.X,y=request.Y,w=request.Width,h=request.Height,t=request.Thickness;
        if(!new[]{x,y,w,h,t,request.DoorWidth,request.DoorOffset}.All(double.IsFinite)||!Enum.IsDefined(request.Opening)||
            w is <32 or >4096||h is <32 or >4096||t is <4 or >128||!Materials().Contains(request.Material)||
            request.FloorMaterial is {} floorAsset&&!FloorMaterials().Contains(floorAsset))
            return Fail("RoomLayoutDimensionsInvalid");
        if(Math.Abs(x)+w/2+t>10000||Math.Abs(y)+h/2+t>10000)
            return Fail("RoomLayoutBounds");
        var openings=new List<RoomOpeningSpec>();
        if(request.Opening!=RoomOpening.None)openings.Add(new(request.Opening,request.DoorWidth,request.DoorOffset));
        if(request.AdditionalOpenings is {Length:>4})return Fail("RoomLayoutOpeningInvalid");
        openings.AddRange(request.AdditionalOpenings??[]);
        if(openings.Count>4||openings.Select(door=>door.Side).Distinct().Count()!=openings.Count)
            return Fail("RoomLayoutOpeningInvalid");
        foreach(var door in openings)
        {
            double length=door.Side is RoomOpening.Top or RoomOpening.Bottom?w:h;
            if(door.Side==RoomOpening.None||!Enum.IsDefined(door.Side)||!double.IsFinite(door.Width)||!double.IsFinite(door.Offset)||
                door.Width<8||Math.Abs(door.Offset)+door.Width/2>length/2-4)return Fail("RoomLayoutOpeningInvalid");
        }
        var walls=new List<RoomWall>();
        void AddSide(string side,RoomOpening which,bool horizontal,double fixedCenter,double start,double end,double offset)
        {
            int number=0;
            void Segment(double a,double b)
            {
                if(b<=a)return;
                int count=(int)Math.Ceiling((b-a)/SegmentTarget);
                for(int i=0;i<count;i++)
                {
                    double p=i==0?a:a+(b-a)*i/count,q=i==count-1?b:a+(b-a)*(i+1)/count;
                    var rect=horizontal?new Rect(p,fixedCenter-t/2,q-p,t):new Rect(fixedCenter-t/2,p,t,q-p);
                    walls.Add(new(side,++number,rect));
                }
            }
            if(openings.FirstOrDefault(door=>door.Side==which) is {} opening)
            {
                double midpoint=offset+opening.Offset;
                Segment(start,midpoint-opening.Width/2);
                Segment(midpoint+opening.Width/2,end);
            }
            else Segment(start,end);
        }
        // Top and bottom own the corners; left and right only cover the interior height.
        AddSide("RoomLayoutTop",RoomOpening.Top,true,y-(h+t)/2,x-w/2-t,x+w/2+t,x);
        AddSide("RoomLayoutRight",RoomOpening.Right,false,x+(w+t)/2,y-h/2,y+h/2,y);
        AddSide("RoomLayoutBottom",RoomOpening.Bottom,true,y+(h+t)/2,x-w/2-t,x+w/2+t,x);
        AddSide("RoomLayoutLeft",RoomOpening.Left,false,x-(w+t)/2,y-h/2,y+h/2,y);
        var floors=new List<RoomFloor>();
        if(request.FloorMaterial.HasValue)
        {
            // Cover only the interior. Balanced partitions avoid tiny remainder cells and preserve exact outside bounds.
            int columns=(int)Math.Ceiling(w/SegmentTarget),rows=(int)Math.Ceiling(h/SegmentTarget);
            double left=x-w/2,right=x+w/2,top=y-h/2,bottom=y+h/2;
            for(int j=0;j<rows;j++)
                for(int i=0;i<columns;i++)
                {
                    double p=i==0?left:left+w*i/columns,q=i==columns-1?right:left+w*(i+1)/columns;
                    double a=j==0?top:top+h*j/rows,b=j==rows-1?bottom:top+h*(j+1)/rows;
                    floors.Add(new(floors.Count+1,new Rect(p,a,q-p,b-a)));
                }
        }
        if(existingObjects<0||existingObjects>MaximumSceneObjects-walls.Count-floors.Count)
            return Fail("RoomLayoutLimit");
        if(walls.Any(wall=>!InspectorTransformRules.IsValid(wall.Pose))||floors.Any(floor=>!InspectorTransformRules.IsValid(floor.Pose)))
            return Fail("RoomLayoutBounds");
        return new(request,walls.ToArray(),floors.ToArray(),null);
    }
}
