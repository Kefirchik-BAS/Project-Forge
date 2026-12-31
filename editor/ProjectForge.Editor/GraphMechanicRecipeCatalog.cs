using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Paired event mechanics built exclusively from normal object rule actions.</summary>
internal static class GraphMechanicRecipeCatalog
{
    internal enum Settings { None, Opacity, Light, Velocity, Tint, Mirror, Scale, AngularSpeed }
    internal sealed record Mechanic(string Id,string First,string Second,Settings Values,int DefaultX=0,int DefaultY=0)
    {
        internal string Title=>EditorLocalization.Get("Mechanic"+Id);
        internal string Description=>EditorLocalization.Get("Mechanic"+Id+"Help");
        public override string ToString()=>Title;
    }
    internal static Mechanic[] All()=>
    [
        new("HoldVisible",GraphNodeTypes.KeyDown,GraphNodeTypes.KeyUp,Settings.None),
        new("HoldGhost",GraphNodeTypes.KeyDown,GraphNodeTypes.KeyUp,Settings.Opacity,40,100),
        new("HoldAnimation",GraphNodeTypes.KeyDown,GraphNodeTypes.KeyUp,Settings.None),
        new("HoldLight",GraphNodeTypes.KeyDown,GraphNodeTypes.KeyUp,Settings.Light,160,100),
        new("HoldTint",GraphNodeTypes.KeyDown,GraphNodeTypes.KeyUp,Settings.Tint,0xffc070,0xffffff),
        new("HoldDrive",GraphNodeTypes.KeyDown,GraphNodeTypes.KeyUp,Settings.Velocity,20,0),
        new("AreaVisible",GraphNodeTypes.TriggerEnter,GraphNodeTypes.TriggerExit,Settings.None),
        new("AreaLight",GraphNodeTypes.TriggerEnter,GraphNodeTypes.TriggerExit,Settings.Light,160,100),
        new("AreaTint",GraphNodeTypes.TriggerEnter,GraphNodeTypes.TriggerExit,Settings.Tint,0x80e0ff,0xffffff),
        new("AreaGhost",GraphNodeTypes.TriggerEnter,GraphNodeTypes.TriggerExit,Settings.Opacity,40,100),
        new("AreaAnimation",GraphNodeTypes.TriggerEnter,GraphNodeTypes.TriggerExit,Settings.None),
        new("MovementTint",GraphNodeTypes.MovementStart,GraphNodeTypes.MovementStop,Settings.Tint,0x80ff80,0xffffff),
        new("MovementAnimation",GraphNodeTypes.MovementStart,GraphNodeTypes.MovementStop,Settings.None),
        new("MovementVisible",GraphNodeTypes.MovementStart,GraphNodeTypes.MovementStop,Settings.None),
        new("MovementGhost",GraphNodeTypes.MovementStart,GraphNodeTypes.MovementStop,Settings.Opacity,100,50),
        new("ContactGhost",GraphNodeTypes.ContactEnter,GraphNodeTypes.ContactExit,Settings.Opacity,55,100),
        new("ContactVisible",GraphNodeTypes.ContactEnter,GraphNodeTypes.ContactExit,Settings.None),
        new("ContactAnimation",GraphNodeTypes.ContactEnter,GraphNodeTypes.ContactExit,Settings.None),
        new("ContactTint",GraphNodeTypes.ContactEnter,GraphNodeTypes.ContactExit,Settings.Tint,0xffc070,0xffffff),
        new("ContactLight",GraphNodeTypes.ContactEnter,GraphNodeTypes.ContactExit,Settings.Light,160,100),
        new("SensorVisible",GraphNodeTypes.SensorEnter,GraphNodeTypes.SensorExit,Settings.None),
        new("SensorTint",GraphNodeTypes.SensorEnter,GraphNodeTypes.SensorExit,Settings.Tint,0x80e0ff,0xffffff),
        new("SensorLight",GraphNodeTypes.SensorEnter,GraphNodeTypes.SensorExit,Settings.Light,160,100),
        new("SensorGhost",GraphNodeTypes.SensorEnter,GraphNodeTypes.SensorExit,Settings.Opacity,40,100),
        new("SensorAnimation",GraphNodeTypes.SensorEnter,GraphNodeTypes.SensorExit,Settings.None),
        new("MovementLight",GraphNodeTypes.MovementStart,GraphNodeTypes.MovementStop,Settings.Light,160,100),
        new("AreaDrive",GraphNodeTypes.TriggerEnter,GraphNodeTypes.TriggerExit,Settings.Velocity,20,0),
        new("MovementDrive",GraphNodeTypes.MovementStart,GraphNodeTypes.MovementStop,Settings.Velocity,20,0),
        new("ContactDrive",GraphNodeTypes.ContactEnter,GraphNodeTypes.ContactExit,Settings.Velocity,20,0),
        new("SensorDrive",GraphNodeTypes.SensorEnter,GraphNodeTypes.SensorExit,Settings.Velocity,20,0),
        new("HoldMirror",GraphNodeTypes.KeyDown,GraphNodeTypes.KeyUp,Settings.Mirror,1,0),
        new("HoldScale",GraphNodeTypes.KeyDown,GraphNodeTypes.KeyUp,Settings.Scale,125,100),
        new("HoldSpin",GraphNodeTypes.KeyDown,GraphNodeTypes.KeyUp,Settings.AngularSpeed,60,0),
        new("AreaMirror",GraphNodeTypes.TriggerEnter,GraphNodeTypes.TriggerExit,Settings.Mirror,1,0),
        new("AreaScale",GraphNodeTypes.TriggerEnter,GraphNodeTypes.TriggerExit,Settings.Scale,125,100),
        new("AreaSpin",GraphNodeTypes.TriggerEnter,GraphNodeTypes.TriggerExit,Settings.AngularSpeed,60,0),
        new("MovementMirror",GraphNodeTypes.MovementStart,GraphNodeTypes.MovementStop,Settings.Mirror,1,0),
        new("MovementScale",GraphNodeTypes.MovementStart,GraphNodeTypes.MovementStop,Settings.Scale,125,100),
        new("MovementSpin",GraphNodeTypes.MovementStart,GraphNodeTypes.MovementStop,Settings.AngularSpeed,60,0),
        new("ContactMirror",GraphNodeTypes.ContactEnter,GraphNodeTypes.ContactExit,Settings.Mirror,1,0),
        new("ContactScale",GraphNodeTypes.ContactEnter,GraphNodeTypes.ContactExit,Settings.Scale,125,100),
        new("ContactSpin",GraphNodeTypes.ContactEnter,GraphNodeTypes.ContactExit,Settings.AngularSpeed,60,0),
        new("SensorMirror",GraphNodeTypes.SensorEnter,GraphNodeTypes.SensorExit,Settings.Mirror,1,0),
        new("SensorScale",GraphNodeTypes.SensorEnter,GraphNodeTypes.SensorExit,Settings.Scale,125,100),
        new("SensorSpin",GraphNodeTypes.SensorEnter,GraphNodeTypes.SensorExit,Settings.AngularSpeed,60,0)
    ];
    internal static (SceneGraphDraft.RuleAction[] First,SceneGraphDraft.RuleAction[] Second) Actions(Mechanic mechanic,int x,int y)=>mechanic.Id switch
    {
        "HoldVisible" or "AreaVisible" or "MovementVisible" or "ContactVisible" or "SensorVisible"=>([new(GraphNodeTypes.SetVisible,Visible:true)],[new(GraphNodeTypes.SetVisible,Visible:false)]),
        "HoldGhost" or "AreaGhost" or "MovementGhost" or "ContactGhost" or "SensorGhost"=>([new(GraphNodeTypes.SetOpacity,x)],[new(GraphNodeTypes.SetOpacity,y)]),
        "HoldDrive" or "AreaDrive" or "MovementDrive" or "ContactDrive" or "SensorDrive"=>([new(GraphNodeTypes.SetVelocity2D,x,SecondaryAmount:y)],[new(GraphNodeTypes.SetVelocity2D,0,SecondaryAmount:0)]),
        "HoldLight" or "AreaLight" or "MovementLight" or "ContactLight" or "SensorLight"=>([new(GraphNodeTypes.SetLightRadius,x),new(GraphNodeTypes.SetLightIntensity,y)],[new(GraphNodeTypes.SetLightIntensity,0)]),
        "HoldTint" or "AreaTint" or "MovementTint" or "ContactTint" or "SensorTint"=>([new(GraphNodeTypes.SetTint,x)],[new(GraphNodeTypes.SetTint,y)]),
        "HoldAnimation" or "AreaAnimation" or "MovementAnimation" or "ContactAnimation" or "SensorAnimation"=>([new(GraphNodeTypes.ControlAnimation,Text:"resume")],[new(GraphNodeTypes.ControlAnimation,Text:"pause")]),
        "HoldMirror" or "AreaMirror" or "MovementMirror" or "ContactMirror" or "SensorMirror"=>([new(GraphNodeTypes.SetMirror,x)],[new(GraphNodeTypes.SetMirror,y)]),
        "HoldScale" or "AreaScale" or "MovementScale" or "ContactScale" or "SensorScale"=>([new(GraphNodeTypes.SetScale2D,x,SecondaryAmount:x)],[new(GraphNodeTypes.SetScale2D,y,SecondaryAmount:y)]),
        "HoldSpin" or "AreaSpin" or "MovementSpin" or "ContactSpin" or "SensorSpin"=>([new(GraphNodeTypes.SetAngularVelocity2D,x)],[new(GraphNodeTypes.SetAngularVelocity2D,y)]),
        _=>throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"))
    };
    /// <summary>Filter by the actual paired event type, not its localized caption.</summary>
    internal static bool Matches(Mechanic mechanic,GraphRuleRecipeCatalog.EventCategory category)=>
        category switch
        {
            GraphRuleRecipeCatalog.EventCategory.All=>true,
            GraphRuleRecipeCatalog.EventCategory.Keyboard=>SceneGraphDraft.IsKeyEvent(mechanic.First),
            GraphRuleRecipeCatalog.EventCategory.Area=>SceneGraphDraft.IsTrigger(mechanic.First),
            GraphRuleRecipeCatalog.EventCategory.Movement=>SceneGraphDraft.IsMovementEvent(mechanic.First),
            GraphRuleRecipeCatalog.EventCategory.Contact=>mechanic.First==GraphNodeTypes.ContactEnter,
            GraphRuleRecipeCatalog.EventCategory.Sensor=>GraphNodeTypes.IsSensorEvent(mechanic.First),
            _=>false
        };
    internal static string[] FreeKeys(SceneGraphDraft draft,Guid owner,Mechanic mechanic)=>SceneGraphDraft.IsKeyEvent(mechanic.First)
        ?draft.FreeInputKeys(owner,mechanic.First).Intersect(draft.FreeInputKeys(owner,mechanic.Second),StringComparer.Ordinal).ToArray():[];
    /// <summary>The same exact counterpart must be free for both subscriptions.</summary>
    internal static Guid[] FreePairs(SceneGraphDraft draft,Guid owner,Mechanic mechanic)
    {
        if(!SceneGraphDraft.IsContactEvent(mechanic.First))return [];
        var second=draft.ObjectPairTargets(owner,mechanic.Second).Select(p=>p.Other).ToHashSet();
        return draft.ObjectPairTargets(owner,mechanic.First).Where(p=>second.Contains(p.Other)).Select(p=>p.Other).ToArray();
    }
    /// <summary>Both events and all actions must be compatible with the exact selected object.</summary>
    internal static Mechanic[] Compatible(SceneGraphDraft draft,Guid owner)
    {
        var actions=draft.ObjectRuleVisualActions(owner).ToHashSet();
        return All().Where(m=>{
            var steps=Actions(m,m.DefaultX,m.DefaultY);
            return draft.ObjectEventAvailable(owner,m.First)&&draft.ObjectEventAvailable(owner,m.Second)&&
                (!SceneGraphDraft.IsKeyEvent(m.First)||FreeKeys(draft,owner,m).Length>0)&&
                (!SceneGraphDraft.IsContactEvent(m.First)||FreePairs(draft,owner,m).Length>0)&&steps.First.Concat(steps.Second).All(a=>actions.Contains(a.Type));
        }).ToArray();
    }
}

internal sealed partial class SceneGraphDraft
{
    internal sealed record PreparedMechanic(GraphDocument Source,GraphDocument Candidate,Guid Owner,Guid First,Guid Second);
    /// <summary>Build the whole mechanic in isolation using the exact same key for paired events.</summary>
    internal PreparedMechanic PrepareMechanic(Guid owner,string mechanicId,string key,int x,int y,Guid? pairOther=null)
    {
        var mechanic=GraphMechanicRecipeCatalog.Compatible(this,owner).SingleOrDefault(m=>m.Id==mechanicId)
            ??throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        if(IsKeyEvent(mechanic.First)&&!GraphMechanicRecipeCatalog.FreeKeys(this,owner,mechanic).Contains(key))
            throw new InvalidOperationException(EditorLocalization.Get("GraphKeyInvalid"));
        if(IsContactEvent(mechanic.First)?pairOther is not Guid other||!GraphMechanicRecipeCatalog.FreePairs(this,owner,mechanic).Contains(other):pairOther.HasValue)
            throw new InvalidOperationException(EditorLocalization.Get("RulePairChoose"));
        var next=CreateIsolatedDraft();var steps=GraphMechanicRecipeCatalog.Actions(mechanic,x,y);
        var first=next.CreateObjectRule(owner,mechanic.Title+" · "+EditorLocalization.Get("MechanicFirst"),mechanic.First,key,steps.First,[],null,"",0,pairOther:pairOther);
        var second=next.CreateObjectRule(owner,mechanic.Title+" · "+EditorLocalization.Get("MechanicSecond"),mechanic.Second,key,steps.Second,[],null,"",0,pairOther:pairOther);
        return new(Document,next.Document,owner,first,second);
    }
    /// <summary>Check that an unchanged source still owns both exact reviewed event paths.</summary>
    private void ValidatePreparedMechanic(PreparedMechanic prepared)
    {
        if(!ReferenceEquals(prepared.Source,Document)||prepared.Candidate.Events.Length!=Document.Events.Length+2||
            !ObjectRuleOwners(prepared.Candidate).TryGetValue(prepared.First,out var a)||a!=prepared.Owner||
            !ObjectRuleOwners(prepared.Candidate).TryGetValue(prepared.Second,out var b)||b!=prepared.Owner)
            throw new InvalidOperationException(EditorLocalization.Get("ObjUnavailable"));
        _=CompileDocument(prepared.Candidate);
    }

    /// <summary>Commit both reviewed event paths in one undo step; stale selections cannot replace a graph.</summary>
    internal Guid ApplyMechanic(PreparedMechanic prepared)
    {
        ValidatePreparedMechanic(prepared);Change(prepared.Candidate);return prepared.First;
    }

    /// <summary>Export the exact reviewed pair without publishing either event into the current scene.</summary>
    internal GraphDocument ExportPreparedMechanic(PreparedMechanic prepared,string name,
        IReadOnlyDictionary<GraphObjectScriptAnimationBindings.Key,string>? animationCaptions=null,IReadOnlyDictionary<Guid,string>? pairCaptions=null)
    {
        ValidatePreparedMechanic(prepared);
        return CreateIsolatedDraft(prepared.Candidate).ExportObjectScript(prepared.First,prepared.Owner,name,[prepared.Second],animationCaptions,pairCaptions);
    }
}
