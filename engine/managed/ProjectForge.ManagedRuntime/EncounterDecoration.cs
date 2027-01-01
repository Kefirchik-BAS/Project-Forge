using ProjectForge.GameSdk;

namespace ProjectForge.ManagedRuntime;

/// <summary>Non-physical NPC demonstration-independent movement: patrol, approach, return, pause.
/// Uses only live UUID transforms. It does not navigate around walls or perform combat.</summary>
public sealed class EncounterDecoration:GameBehaviour
{
    private readonly EntityId _target;
    private readonly double _patrolSpeed,_patrolDistance,_approachSpeed,_radius,_stopDistance;
    private readonly string _activationKey,_stateKey;
    private double _originX,_originY;
    private bool _initialized,_outbound=true;
    private int _mode,_lastPublished=-1;

    /// <summary>Create a bounded movement state machine. Distances are world units and speeds units/second.
    /// Optional activation key: zero or unavailable means paused; missing key means always enabled.
    /// Optional state key reports 0 patrol, 1 approach, 2 return, 3 paused.</summary>
    public EncounterDecoration(EntityId target,double patrolSpeed,double patrolDistance,double approachSpeed,double radius,double stopDistance,
        string activationKey="",string stateKey="")
    {
        if(target.Value==Guid.Empty||!Range(patrolSpeed,1,1000)||!Range(patrolDistance,1,500)||
            !Range(approachSpeed,1,1000)||!Range(radius,1,500)||!Range(stopDistance,0,500)||stopDistance>=radius||
            !Key(activationKey)||!Key(stateKey)||activationKey.Length!=0&&activationKey==stateKey)
            throw new ArgumentOutOfRangeException(nameof(target),"Invalid patrol/approach settings or shared keys.");
        _target=target;_patrolSpeed=patrolSpeed;_patrolDistance=patrolDistance;_approachSpeed=approachSpeed;
        _radius=radius;_stopDistance=stopDistance;_activationKey=activationKey;_stateKey=stateKey;
    }

    private static bool Range(double value,double min,double max)=>double.IsFinite(value)&&value>=min&&value<=max;
    private static bool Key(string? key)=>key is not null&&(key.Length==0||key.Length<=48&&
        key.All(c=>char.IsLetterOrDigit(c)||c is '_' or '-' or '.')&&!key.StartsWith("ForgePickup.",StringComparison.OrdinalIgnoreCase));
    private static bool ValidPose(Transform2D pose)=>Range(pose.X,-10000,10000)&&Range(pose.Y,-10000,10000);
    private bool Enabled()=>_activationKey.Length==0||World.TryReadSessionInt(_activationKey,out int value)&&value!=0;
    private static double Distance(double x,double y,double tx,double ty)=>Math.Sqrt((tx-x)*(tx-x)+(ty-y)*(ty-y));

    /// <summary>Capture the authored world origin once; shared state never replaces a saved transform.</summary>
    protected override void OnStart()
    {
        if(!Entity.TryGet<Transform2D>(out var pose)||!ValidPose(pose))return;
        _originX=pose.X;_originY=pose.Y;_initialized=true;
        Publish(Enabled()?0:3);
    }

    /// <summary>Advance one bounded simulation step. Returning NPCs must reach their start before
    /// considering another approach. Rotation and scale are never edited.</summary>
    protected override void OnFixedUpdate(float seconds)
    {
        if(!_initialized||!float.IsFinite(seconds)||seconds<=0||!Entity.TryGet<Transform2D>(out var pose)||!ValidPose(pose))return;
        if(!Enabled()){Publish(3);return;}
        double dt=Math.Min((double)seconds,.25);
        bool inRange=false;Transform2D destination=default;
        double leash=_patrolDistance+_radius;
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
        if(next==1)
        {
            double separation=Distance(pose.X,pose.Y,destination.X,destination.Y);
            if(separation>_stopDistance)
                moved=MoveTowards(pose,destination.X,destination.Y,Math.Min(_approachSpeed*dt,separation-_stopDistance));
        }
        else if(next==2)
        {
            moved=MoveTowards(pose,_originX,_originY,_approachSpeed*dt);
            if(moved.X==_originX&&moved.Y==_originY){next=0;_outbound=true;}
        }
        else
        {
            double farX=Math.Min(10000,_originX+_patrolDistance);
            double endpoint=_outbound?farX:_originX;
            double remaining=_patrolSpeed*dt,first=Distance(pose.X,pose.Y,endpoint,_originY);
            moved=MoveTowards(pose,endpoint,_originY,remaining);
            // Reflect at exact endpoints. A bounded loop handles unusually high speeds / short patrols.
            if(moved.X==endpoint&&moved.Y==_originY)
            {
                remaining=Math.Max(0,remaining-first);_outbound=!_outbound;
                double length=farX-_originX;
                if(length>0&&remaining>0)
                {
                    remaining%=2*length;
                    if(remaining>=length){moved=moved with{X=_outbound?farX:_originX,Y=_originY};remaining-=length;_outbound=!_outbound;}
                    moved=MoveTowards(moved,_outbound?farX:_originX,_originY,remaining);
                }
            }
        }
        if(moved!=pose&&!Entity.TrySet(moved))return;
        _mode=next;Publish(_mode);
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
