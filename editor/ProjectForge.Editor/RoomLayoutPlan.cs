using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Doorway is a physical gap between independent static wall objects, not a script or hidden collider.</summary>
internal enum RoomOpening { None, Top, Right, Bottom, Left }
internal enum RoomLayoutPresetKind { Room, Hall, Corridor, Junction, Grid }
internal sealed record RoomLayoutPreset(double Width,double Height,double Thickness,RoomOpeningSpec[] Openings,int Columns=1,int Rows=1,double InnerDoorWidth=64);
internal sealed record RoomOpeningSpec(RoomOpening Side,double Width,double Offset);
internal sealed record RoomLayoutRequest(double X,double Y,double Width,double Height,double Thickness,RoomOpening Opening,double DoorWidth,double DoorOffset,PrototypeShape Material,
    RoomOpeningSpec[]? AdditionalOpenings=null,PrototypeShape? FloorMaterial=null,int Columns=1,int Rows=1,double InnerDoorWidth=64)
{
    internal double InteriorWidth=>Columns*Width+(Columns-1)*Thickness;
    internal double InteriorHeight=>Rows*Height+(Rows-1)*Thickness;
}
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

/// <summary>Compute a bounded orthogonal room layout with exact openings, shared partitions and disjoint wall interiors.</summary>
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
        RoomLayoutPresetKind.Grid=>new(240,160,20,[new(RoomOpening.Top,64,-130),new(RoomOpening.Bottom,64,130)],2,2,64),
        _=>throw new ArgumentOutOfRangeException(nameof(kind))
    };
    internal static RoomLayoutReview Review(RoomLayoutRequest request,int existingObjects)
    {
        RoomLayoutReview Fail(string key)=>new(request,[],[],key);
        double x=request.X,y=request.Y,cellW=request.Width,cellH=request.Height,t=request.Thickness;
        int columns=request.Columns,rows=request.Rows;
        double w=request.InteriorWidth,h=request.InteriorHeight;
        if(!new[]{x,y,w,h,t,cellW,cellH,request.DoorWidth,request.DoorOffset,request.InnerDoorWidth}.All(double.IsFinite)||!Enum.IsDefined(request.Opening)||
            cellW is <32 or >4096||cellH is <32 or >4096||columns is <1 or >4||rows is <1 or >4||t is <4 or >128||!Materials().Contains(request.Material)||
            request.FloorMaterial is {} floorAsset&&!FloorMaterials().Contains(floorAsset))
            return Fail("RoomLayoutDimensionsInvalid");
        if((columns>1||rows>1)&&(request.InnerDoorWidth<8||columns>1&&request.InnerDoorWidth>cellH-8||rows>1&&request.InnerDoorWidth>cellW-8))
            return Fail("RoomLayoutInnerOpeningInvalid");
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
            bool horizontal=door.Side is RoomOpening.Top or RoomOpening.Bottom;
            int count=horizontal?columns:rows;
            double cell=horizontal?cellW:cellH;
            // Each outer opening must lead into one clear room, never into a partition.
            if(count>1&&!Enumerable.Range(0,count).Any(i=>
            {
                double start=-length/2+i*(cell+t);
                return door.Offset-door.Width/2>=start+4&&door.Offset+door.Width/2<=start+cell-4;
            }))return Fail("RoomLayoutOuterPartitionConflict");
        }
        var walls=new List<RoomWall>();
        var numbers=new Dictionary<string,int>(StringComparer.Ordinal);
        void Segment(string side,bool horizontal,double center,double a,double b)
        {
            if(b<=a)return;
            int count=(int)Math.Ceiling((b-a)/SegmentTarget);
            for(int i=0;i<count;i++)
            {
                double p=i==0?a:a+(b-a)*i/count,q=i==count-1?b:a+(b-a)*(i+1)/count;
                var rect=horizontal?new Rect(p,center-t/2,q-p,t):new Rect(center-t/2,p,t,q-p);
                int number=numbers.GetValueOrDefault(side)+1;numbers[side]=number;
                walls.Add(new(side,number,rect));
            }
        }
        void AddSide(string side,RoomOpening which,bool horizontal,double fixedCenter,double start,double end,double offset)
        {
            if(openings.FirstOrDefault(door=>door.Side==which) is {} opening)
            {
                double midpoint=offset+opening.Offset;
                Segment(side,horizontal,fixedCenter,start,midpoint-opening.Width/2);
                Segment(side,horizontal,fixedCenter,midpoint+opening.Width/2,end);
            }
            else Segment(side,horizontal,fixedCenter,start,end);
        }
        // Top and bottom own the corners; left and right only cover the interior height.
        AddSide("RoomLayoutTop",RoomOpening.Top,true,y-(h+t)/2,x-w/2-t,x+w/2+t,x);
        AddSide("RoomLayoutRight",RoomOpening.Right,false,x+(w+t)/2,y-h/2,y+h/2,y);
        AddSide("RoomLayoutBottom",RoomOpening.Bottom,true,y+(h+t)/2,x-w/2-t,x+w/2+t,x);
        AddSide("RoomLayoutLeft",RoomOpening.Left,false,x-(w+t)/2,y-h/2,y+h/2,y);
        // Vertical partitions own the intersections. A centred doorway connects each pair of neighbouring rooms.
        double leftInterior=x-w/2,topInterior=y-h/2,halfDoor=request.InnerDoorWidth/2;
        var verticalCenters=Enumerable.Range(1,columns-1).Select(i=>leftInterior+i*cellW+(i-.5)*t).ToArray();
        foreach(double center in verticalCenters)
        {
            double start=topInterior;
            for(int j=0;j<rows;j++)
            {
                double middle=topInterior+j*(cellH+t)+cellH/2;
                Segment("RoomLayoutPartitionVertical",false,center,start,middle-halfDoor);
                start=middle+halfDoor;
            }
            Segment("RoomLayoutPartitionVertical",false,center,start,topInterior+h);
        }
        for(int j=1;j<rows;j++)
        {
            double center=topInterior+j*cellH+(j-.5)*t;
            for(int i=0;i<columns;i++)
            {
                // Use the very same wall edges as the vertical rectangles, not a second accumulated grid coordinate.
                double start=i==0?leftInterior:verticalCenters[i-1]-t/2+t;
                double end=i==columns-1?leftInterior+w:verticalCenters[i]-t/2;
                double middle=start+(end-start)/2;
                Segment("RoomLayoutPartitionHorizontal",true,center,start,middle-halfDoor);
                Segment("RoomLayoutPartitionHorizontal",true,center,middle+halfDoor,end);
            }
        }
        var floors=new List<RoomFloor>();
        if(request.FloorMaterial.HasValue)
        {
            // Cover only the interior. Balanced partitions avoid tiny remainder cells and preserve exact outside bounds.
            int floorColumns=(int)Math.Ceiling(w/SegmentTarget),floorRows=(int)Math.Ceiling(h/SegmentTarget);
            double left=x-w/2,right=x+w/2,top=y-h/2,bottom=y+h/2;
            for(int j=0;j<floorRows;j++)
                for(int i=0;i<floorColumns;i++)
                {
                    double p=i==0?left:left+w*i/floorColumns,q=i==floorColumns-1?right:left+w*(i+1)/floorColumns;
                    double a=j==0?top:top+h*j/floorRows,b=j==floorRows-1?bottom:top+h*(j+1)/floorRows;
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
