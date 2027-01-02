using ProjectForge.GameSdk;

namespace ProjectForge.ManagedRuntime;

/// <summary>Non-physical NPC demonstration-independent movement: patrol, approach, return, pause.
/// Uses live UUID transforms and optionally routes around solid TileMap cells and conservative static collider bounds. It is not a physical body.</summary>
public sealed class EncounterDecoration:GameBehaviour
{
    private readonly EntityId _target;
    private readonly double _patrolSpeed,_patrolDistance,_approachSpeed,_radius,_stopDistance;
    private readonly string _activationKey,_stateKey;
    private readonly EncounterPatrolPoint[]? _route;
    private readonly bool _routePingPong;
    private readonly double _patrolRadius;
    private (double X,double Y)[] _cycle=[];
    private double _cycleLength;
    private int _routeIndex;
    private double _originX,_originY;
    private bool _initialized,_outbound=true,_resumePrepared;
    private int _mode,_lastPublished=-1;
    private readonly int _navigationCellSize;
    private TileRouteCursor2D? _navigation;
    private TileNavigationCell? _navigationGoal;
    private int _navigationMode=-1;
    private double _navigationCooldown;
    private const int NavigationPadding=8;

    /// <summary>Create a bounded movement state machine. Distances are world units and speeds units/second.
    /// Optional activation key: zero or unavailable means paused; missing key means always enabled.
    /// Optional state key reports 0 patrol, 1 approach, 2 return, 3 paused.</summary>
    public EncounterDecoration(EntityId target,double patrolSpeed,double patrolDistance,double approachSpeed,double radius,double stopDistance,
        string activationKey="",string stateKey="",EncounterPatrolPoint[]? route=null,bool routePingPong=false,int navigationCellSize=0)
    {
        if(target.Value==Guid.Empty||!Range(patrolSpeed,1,1000)||!Range(patrolDistance,1,500)||
            !Range(approachSpeed,1,1000)||!Range(radius,1,500)||!Range(stopDistance,0,500)||stopDistance>=radius||
            !Key(activationKey)||!Key(stateKey)||activationKey.Length!=0&&activationKey==stateKey||
            (route is null?routePingPong:!EncounterPatrolPoint.IsValidRoute(route))||navigationCellSize!=0&&(navigationCellSize is <8 or >256))
            throw new ArgumentOutOfRangeException(nameof(target),"Invalid patrol/approach settings or shared keys.");
        _target=target;_patrolSpeed=patrolSpeed;_patrolDistance=patrolDistance;_approachSpeed=approachSpeed;
        _radius=radius;_stopDistance=stopDistance;_activationKey=activationKey;_stateKey=stateKey;
        _route=route?.ToArray();_routePingPong=routePingPong;_navigationCellSize=navigationCellSize;
        _patrolRadius=_route is null?patrolDistance:_route.Max(p=>Math.Sqrt(p.X*p.X+p.Y*p.Y));
    }

    private static bool Range(double value,double min,double max)=>double.IsFinite(value)&&value>=min&&value<=max;
    private static bool Key(string? key)=>key is not null&&(key.Length==0||key.Length<=48&&
        key.All(c=>char.IsLetterOrDigit(c)||c is '_' or '-' or '.')&&!key.StartsWith("ForgePickup.",StringComparison.OrdinalIgnoreCase));
    private static bool ValidPose(Transform2D pose)=>Range(pose.X,-10000,10000)&&Range(pose.Y,-10000,10000);
    private bool Enabled()=>_activationKey.Length==0||World.TryReadSessionInt(_activationKey,out int value)&&value!=0;
    private static double Distance(double x,double y,double tx,double ty)=>Math.Sqrt((tx-x)*(tx-x)+(ty-y)*(ty-y));

    /// <summary>Exact continuation state; native paths are intentionally replanned on the next step.</summary>
    public readonly record struct ResumeState(double OriginX,double OriginY,int Mode,bool Outbound,int RouteIndex);

    /// <summary>Read the live patrol/approach state without mutating the simulation.</summary>
    public bool TryCaptureResume(double x,double y,out ResumeState state)
    {
        state=new(_originX,_originY,_mode,_outbound,_routeIndex);
        if(_initialized||_resumePrepared)return true;
        // A checkpoint can occur before the first fixed tick. Describe the pending first-start
        // origin without causing OnStart or changing the running behaviour.
        if(!Range(x,-10000,10000)||!Range(y,-10000,10000))return false;
        int first=_route?.Any(p=>Math.Clamp(x+p.X,-10000,10000)!=x||Math.Clamp(y+p.Y,-10000,10000)!=y)==true?1:0;
        state=new(x,y,0,true,first);return true;
    }

    /// <summary>Prepare a restored state before attachment; reject a waypoint incompatible with the authored route.</summary>
    public bool TryPrepareResume(ResumeState state)
    {
        if(_initialized||_resumePrepared||!Range(state.OriginX,-10000,10000)||!Range(state.OriginY,-10000,10000)||
            state.Mode is <0 or >2||state.RouteIndex<0)return false;
        _originX=state.OriginX;_originY=state.OriginY;
        if(_route is not null)BuildCycle(_route);
        if(state.RouteIndex>=Math.Max(1,_cycle.Length))return false;
        _mode=state.Mode;_outbound=state.Outbound;_routeIndex=state.RouteIndex;_resumePrepared=true;
        return true;
    }

    /// <summary>Capture the authored world origin once, or resume the exact saved patrol origin.</summary>
    protected override void OnStart()
    {
        if(!Entity.TryGet<Transform2D>(out var pose)||!ValidPose(pose))return;
        if(!_resumePrepared)
        {
            _originX=pose.X;_originY=pose.Y;
            if(_route is not null)BuildCycle(_route);
        }
        _initialized=true;
        Publish(Enabled()?_mode:3);
    }

    /// <summary>Advance one bounded simulation step. Returning NPCs must reach their start before
    /// considering another approach. Rotation and scale are never edited.</summary>
    protected override void OnFixedUpdate(float seconds)
    {
        if(!_initialized||!float.IsFinite(seconds)||seconds<=0||!Entity.TryGet<Transform2D>(out var pose)||!ValidPose(pose))return;
        if(!Enabled()){ClearNavigation();Publish(3);return;}
        double dt=Math.Min((double)seconds,.25);
        bool inRange=false;Transform2D destination=default;
        double leash=_patrolRadius+_radius;
        if(_target!=Entity.Id&&World.TryGetEntity(_target,out var target)&&target.TryGet(out destination)&&ValidPose(destination))
        {
            // Both the target and current NPC must remain within the fixed origin leash.
            // Acquisition/retention also require the actual live separation to be within radius.
            inRange=Distance(pose.X,pose.Y,destination.X,destination.Y)<=_radius&&
                Distance(_originX,_originY,destination.X,destination.Y)<=leash&&
                Distance(_originX,_originY,pose.X,pose.Y)<=leash;
        }
        int next=_mode;
        if(next==1&&!inRange)next=2;
        else if(next==0&&inRange)next=1;

        Transform2D moved=pose;
        bool outbound=_outbound;int routeIndex=_routeIndex;
        if(_navigationCellSize>0)
        {
            _navigationCooldown=Math.Max(0,_navigationCooldown-dt);
            // Patrol indices advance only on confirmed arrival. A failed search never falls back to a straight line.
            double goalX,goalY,speed,stop=0;
            if(next==1){goalX=destination.X;goalY=destination.Y;speed=_approachSpeed;stop=_stopDistance;}
            else if(next==2){goalX=_originX;goalY=_originY;speed=_approachSpeed;}
            else
            {
                var point=_route is not null&&_cycle.Length>0?_cycle[routeIndex]:
                    (outbound?Math.Min(10000,_originX+_patrolDistance):_originX,_originY);
                (goalX,goalY)=point;speed=_patrolSpeed;
            }
            moved=Navigate(pose,goalX,goalY,speed*dt,stop,next,out bool arrived);
            if(arrived&&next==2){next=0;outbound=true;routeIndex=_cycle.Length>1?1:0;ClearNavigation();}
            else if(arrived&&next==0)
            {
                if(_route is not null&&_cycle.Length>1)routeIndex=(routeIndex+1)%_cycle.Length;
                else if(_route is null)outbound=!outbound;
                ClearNavigation();
            }
        }
        else if(next==1)
        {
            double separation=Distance(pose.X,pose.Y,destination.X,destination.Y);
            if(separation>_stopDistance)
                moved=MoveTowards(pose,destination.X,destination.Y,Math.Min(_approachSpeed*dt,separation-_stopDistance));
        }
        else if(next==2)
        {
            moved=MoveTowards(pose,_originX,_originY,_approachSpeed*dt);
            if(moved.X==_originX&&moved.Y==_originY){next=0;outbound=true;routeIndex=_cycle.Length>1?1:0;}
        }
        else if(_route is not null)
        {
            moved=FollowRoute(pose,_patrolSpeed*dt,ref routeIndex);
        }
        else
        {
            double farX=Math.Min(10000,_originX+_patrolDistance);
            double endpoint=outbound?farX:_originX;
            double remaining=_patrolSpeed*dt,first=Distance(pose.X,pose.Y,endpoint,_originY);
            moved=MoveTowards(pose,endpoint,_originY,remaining);
            // Reflect at exact endpoints. A bounded loop handles unusually high speeds / short patrols.
            if(moved.X==endpoint&&moved.Y==_originY)
            {
                remaining=Math.Max(0,remaining-first);outbound=!outbound;
                double length=farX-_originX;
                if(length>0&&remaining>0)
                {
                    remaining%=2*length;
                    if(remaining>=length){moved=moved with{X=outbound?farX:_originX,Y=_originY};remaining-=length;outbound=!outbound;}
                    moved=MoveTowards(moved,outbound?farX:_originX,_originY,remaining);
                }
            }
        }
        if(moved!=pose&&!Entity.TrySet(moved))return;
        _outbound=outbound;_routeIndex=routeIndex;_mode=next;Publish(_mode);
    }

    /// <summary>Forget a stale route at a state transition; observed transforms remain authoritative.</summary>
    private void ClearNavigation()
    {_navigation=null;_navigationGoal=null;_navigationMode=-1;}

    /// <summary>Route through cardinal TileMap cells with bounded replanning. An invalid or blocked goal
    /// leaves the NPC stationary. Only after reaching the final free cell may it approach the exact goal inside that cell.</summary>
    private Transform2D Navigate(Transform2D pose,double x,double y,double budget,double stop,int mode,out bool arrived)
    {
        arrived=false;
        double separation=Distance(pose.X,pose.Y,x,y);
        if(separation<=stop+1e-6){arrived=true;return pose;}
        TileNavigationCell Cell(double px,double py)=>new((int)Math.Floor(px/_navigationCellSize+.5),(int)Math.Floor(py/_navigationCellSize+.5));
        var start=Cell(pose.X,pose.Y);var goal=Cell(x,y);
        bool changed=_navigationGoal!=goal;
        if(_navigationMode!=mode){ClearNavigation();_navigationMode=mode;}
        if(_navigationCooldown<=0&&(changed||_navigation is null))
        {
            _navigationCooldown=.35;_navigation=null;_navigationGoal=goal;
            int left=Math.Min(start.X,goal.X)-NavigationPadding,top=Math.Min(start.Y,goal.Y)-NavigationPadding;
            var query=new TileNavigationQuery2D(new(left,top),Math.Max(start.X,goal.X)-left+NavigationPadding+1,
                Math.Max(start.Y,goal.Y)-top+NavigationPadding+1,start,goal);
            if(query.IsValid)
            {
                bool empty=World.TryFindStaticPath2D(query,Span<TileNavigationCell>.Empty,out var info);
                if(!empty&&info.Status==TileNavigationStatus.Found&&info.CellSize==_navigationCellSize&&info.RequiredCount is >=1 and <=TileNavigationQuery2D.MaxCells)
                {
                    var path=new TileNavigationCell[info.RequiredCount];
                    if(World.TryFindStaticPath2D(query,path,out info)&&info.CellSize==_navigationCellSize)
                        TileRouteCursor2D.TryCreate(path,info,out _navigation);
                }
            }
        }
        if(_navigation is null)return pose;
        if(!_navigation.TryPlanStep(pose,budget,out var proposed,out bool complete))
        {_navigation=null;return pose;}
        if(!complete)return proposed;
        // A fast moving target cannot trigger unbounded queries. Continue the old safe cardinal
        // route until reconsideration, but never move directly toward a stale goal's new cell.
        if(_navigationGoal!=goal)return pose;
        var moved=MoveTowards(pose,x,y,Math.Min(budget,separation-stop));
        arrived=Distance(moved.X,moved.Y,x,y)<=stop+1e-6;
        return moved;
    }

    /// <summary>Materialize the bounded world route once. Clipping can collapse consecutive
    /// waypoints; remove those zero-length segments without changing authored data.</summary>
    private void BuildCycle(EncounterPatrolPoint[] route)
    {
        var points=new List<(double X,double Y)>{(_originX,_originY)};
        void Add(EncounterPatrolPoint p)
        {
            var next=(Math.Clamp(_originX+p.X,-10000,10000),Math.Clamp(_originY+p.Y,-10000,10000));
            if(points[^1]!=next)points.Add(next);
        }
        foreach(var point in route)Add(point);
        if(_routePingPong)for(int i=route.Length-2;i>=0;i--)Add(route[i]);
        if(points.Count>1&&points[^1]==points[0])points.RemoveAt(points.Count-1);
        _cycle=points.ToArray();_routeIndex=_cycle.Length>1?1:0;
        _cycleLength=0;
        for(int i=0;i<_cycle.Length;i++)
        {
            var a=_cycle[i];var b=_cycle[(i+1)%_cycle.Length];
            _cycleLength+=Distance(a.X,a.Y,b.X,b.Y);
        }
    }

    /// <summary>Consume a bounded distance along the route, carrying unused distance across corners.
    /// Whole cycles are skipped arithmetically only after reaching a waypoint; work is bounded by the authored route size.</summary>
    private Transform2D FollowRoute(Transform2D pose,double remaining,ref int index)
    {
        if(_cycle.Length<2||_cycleLength<=0)return MoveTowards(pose,_originX,_originY,remaining);
        var moved=pose;
        for(int i=0;i<=_cycle.Length&&remaining>0;i++)
        {
            var point=_cycle[index];
            double distance=Distance(moved.X,moved.Y,point.X,point.Y);
            moved=MoveTowards(moved,point.X,point.Y,remaining);
            if(moved.X!=point.X||moved.Y!=point.Y)break;
            remaining=Math.Max(0,remaining-distance);
            index=(index+1)%_cycle.Length;
            if(remaining>=_cycleLength)remaining%=_cycleLength;
        }
        return moved;
    }

    /// <summary>Move no farther than the requested distance, returning the destination exactly when reachable.</summary>
    private static Transform2D MoveTowards(Transform2D pose,double x,double y,double max)
    {
        double distance=Distance(pose.X,pose.Y,x,y);
        if(distance<=max)return pose with{X=x,Y=y};
        if(max<=0||distance<=0)return pose;
        double t=max/distance;
        return pose with{X=Math.Clamp(pose.X+(x-pose.X)*t,-10000,10000),Y=Math.Clamp(pose.Y+(y-pose.Y)*t,-10000,10000)};
    }

    /// <summary>Publish only on state transitions, not every frame. A full shared-key store is not mutated.</summary>
    private void Publish(int value)
    {
        if(value==_lastPublished)return;
        _lastPublished=value;
        if(_stateKey.Length!=0)World.TryWriteSessionInt(_stateKey,value);
    }
}
