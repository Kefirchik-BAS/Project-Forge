using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Local, editable event/action recipes. They are data, not a second runtime or a graph mutation.</summary>
internal static class GraphRuleRecipeCatalog
{
    internal enum ParameterUse { None, Number, Toggle }
    [Flags] internal enum AnimationUse { None=0, Event=1, Clip=2 }
    internal sealed record Recipe(string Id,string Event,int Ticks,bool Repeat,
        IReadOnlyList<SceneGraphDraft.RuleAction> Actions,ParameterUse Parameter=ParameterUse.None,AnimationUse Animation=AnimationUse.None,bool Watch=false)
    {
        internal string Title=>EditorLocalization.Get("RuleRecipe"+Id);
        internal string Description=>EditorLocalization.Get("RuleRecipe"+Id+"Help");
        public override string ToString()=>Title;
    }
    internal sealed record Filled(Recipe Recipe,IReadOnlyList<SceneGraphDraft.RuleAction> Actions,
        IReadOnlyList<SceneGraphDraft.RuleAction> Otherwise,SceneGraphDraft.RuleCondition? Condition=null,
        Guid? WatchVariable=null,int WatchDirection=0,Guid? AnimationEvent=null,SceneGraphDraft.PreparedParameterRule? Prepared=null,Guid? PairOther=null);

    // A recipe can appear in several useful categories, e.g. a light reaction to a parameter.
    internal enum Category { All, Appearance, Motion, Physics, Animation, Effects, Parameters }
    internal enum EventCategory { All, Keyboard, Area, Timer, Movement, Animation, Parameter, Contact, Sensor }
    internal enum BindingCategory { All, None, Parameter, Animation, OtherObject, Key }
    private static readonly Lazy<HashSet<string>> StableIds=new(()=>All().Select(r=>r.Id).ToHashSet(StringComparer.Ordinal));
    internal static bool ValidStableId(string? id)=>id is not null&&StableIds.Value.Contains(id);
    internal static string BindingCategoryLabel(BindingCategory category)=>EditorLocalization.Get("RuleRecipeBinding"+category);

    /// <summary>Classify actual authored slots, not the mere presence of an animation action or component.</summary>
    internal static bool Matches(Recipe recipe,BindingCategory category)=>category switch
    {
        BindingCategory.All=>true,
        BindingCategory.None=>recipe.Parameter==ParameterUse.None&&recipe.Animation==AnimationUse.None&&
            !SceneGraphDraft.IsContactEvent(recipe.Event)&&!SceneGraphDraft.IsKeyEvent(recipe.Event),
        BindingCategory.Parameter=>recipe.Parameter!=ParameterUse.None,
        BindingCategory.Animation=>recipe.Animation!=AnimationUse.None,
        BindingCategory.OtherObject=>SceneGraphDraft.IsContactEvent(recipe.Event),
        BindingCategory.Key=>SceneGraphDraft.IsKeyEvent(recipe.Event),
        _=>false
    };
    internal static string CategoryLabel(Category category)=>EditorLocalization.Get("RuleRecipeCategory"+category);
    internal static string EventCategoryLabel(EventCategory category)=>EditorLocalization.Get("RuleRecipeEventCategory"+category);
    /// <summary>Classify categories from the actual typed actions and selected event, never translated titles.</summary>
    internal static bool Matches(Recipe recipe,Category category)=>category switch
    {
        Category.All=>true,
        Category.Appearance=>recipe.Actions.Any(a=>a.Type is GraphNodeTypes.SetVisible or GraphNodeTypes.SetOpacity or GraphNodeTypes.SetTint or GraphNodeTypes.SetMirror),
        Category.Motion=>recipe.Actions.Any(a=>GraphNodeTypes.IsTransformCommand(a.Type)||a.Type==GraphNodeTypes.FollowCamera),
        Category.Physics=>recipe.Actions.Any(a=>GraphNodeTypes.IsPhysics2DCommand(a.Type)),
        Category.Animation=>recipe.Animation!=AnimationUse.None||recipe.Actions.Any(a=>a.Type is GraphNodeTypes.ControlAnimation or GraphNodeTypes.SelectAnimation),
        Category.Effects=>recipe.Actions.Any(a=>a.Type is GraphNodeTypes.ParticleBurst or GraphNodeTypes.PlayMaterialAudio or GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint),
        Category.Parameters=>recipe.Parameter!=ParameterUse.None,
        _=>false
    };
    internal static bool Matches(Recipe recipe,EventCategory category)=>category switch
    {
        EventCategory.All=>true,
        EventCategory.Keyboard=>SceneGraphDraft.IsKeyEvent(recipe.Event),
        EventCategory.Area=>SceneGraphDraft.IsTrigger(recipe.Event),
        EventCategory.Timer=>recipe.Event==GraphNodeTypes.Timer&&!IsWatch(recipe),
        EventCategory.Movement=>SceneGraphDraft.IsMovementEvent(recipe.Event),
        EventCategory.Animation=>recipe.Event is GraphNodeTypes.AnimationCompleted or GraphNodeTypes.AnimationMarker,
        EventCategory.Parameter=>IsWatch(recipe),
        EventCategory.Contact=>recipe.Event is GraphNodeTypes.ContactEnter or GraphNodeTypes.ContactExit,
        EventCategory.Sensor=>GraphNodeTypes.IsSensorEvent(recipe.Event),
        _=>false
    };

    /// <summary>Return a fresh catalogue; numbers are only initial, editable settings.</summary>
    internal static IReadOnlyList<Recipe> All()=>
    [
        new("DelayedHide",GraphNodeTypes.Timer,180,false,[new(GraphNodeTypes.SetVisible,Visible:false)]),
        new("DelayedShow",GraphNodeTypes.Timer,60,false,[new(GraphNodeTypes.SetVisible,Visible:true),new(GraphNodeTypes.SetOpacity,100)]),
        new("Reveal",GraphNodeTypes.TriggerEnter,60,false,[new(GraphNodeTypes.SetVisible,Visible:true),new(GraphNodeTypes.SetOpacity,100)]),
        new("LeaveHide",GraphNodeTypes.TriggerExit,60,false,[new(GraphNodeTypes.SetVisible,Visible:false)]),
        new("Turn",GraphNodeTypes.Timer,60,true,[new(GraphNodeTypes.Rotate2D,15)]),
        new("Step",GraphNodeTypes.Timer,60,true,[new(GraphNodeTypes.Translate2D,8,SecondaryAmount:0)]),
        new("Burst",GraphNodeTypes.Timer,120,true,[new(GraphNodeTypes.ParticleBurst,16)]),
        new("Animation",GraphNodeTypes.Timer,180,true,[new(GraphNodeTypes.ControlAnimation,Text:"restart")]),
        new("Dim",GraphNodeTypes.Timer,120,false,[new(GraphNodeTypes.SetLightIntensity,25)]),
        new("Impulse",GraphNodeTypes.Timer,120,true,[new(GraphNodeTypes.ApplyImpulse2D,0,SecondaryAmount:20)]),
        new("Moving",GraphNodeTypes.MovementStart,60,false,[new(GraphNodeTypes.ControlAnimation,Text:"resume")]),
        new("Stopped",GraphNodeTypes.MovementStop,60,false,[new(GraphNodeTypes.ControlAnimation,Text:"pause")]),
        new("Material",GraphNodeTypes.TriggerEnter,60,false,[new(GraphNodeTypes.PlayMaterialAudio)]),
        new("KeyReveal",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.SetVisible,Visible:true),new(GraphNodeTypes.SetOpacity,100)]),
        new("Recharge",GraphNodeTypes.Timer,60,true,[new(GraphNodeTypes.AddInt,1)],ParameterUse.Number),
        new("Countdown",GraphNodeTypes.Timer,60,true,[new(GraphNodeTypes.SubtractInt,1)],ParameterUse.Number),
        new("Spend",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.SubtractInt,1)],ParameterUse.Number),
        new("TriggerCount",GraphNodeTypes.TriggerEnter,60,false,[new(GraphNodeTypes.AddInt,1)],ParameterUse.Number),
        new("SwitchVisibility",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.SetInt,1),new(GraphNodeTypes.SetVisible)],ParameterUse.Toggle),
        new("ParameterOpacity",GraphNodeTypes.Timer,1,true,[new(GraphNodeTypes.SetOpacity)],ParameterUse.Number,Watch:true),
        new("ParameterLight",GraphNodeTypes.Timer,1,true,[new(GraphNodeTypes.SetLightIntensity)],ParameterUse.Number,Watch:true),
        new("ParameterVisibility",GraphNodeTypes.Timer,1,true,[new(GraphNodeTypes.SetVisible)],ParameterUse.Toggle,Watch:true),
        new("ParameterMirror",GraphNodeTypes.Timer,1,true,[new(GraphNodeTypes.SetMirror)],ParameterUse.Number,Watch:true),
        new("ParameterTint",GraphNodeTypes.Timer,1,true,[new(GraphNodeTypes.SetTint)],ParameterUse.Number,Watch:true),
        new("ParameterLightRadius",GraphNodeTypes.Timer,1,true,[new(GraphNodeTypes.SetLightRadius)],ParameterUse.Number,Watch:true),
        new("ParameterLightCone",GraphNodeTypes.Timer,1,true,[new(GraphNodeTypes.SetLightCone)],ParameterUse.Number,Watch:true),
        new("ParameterLightColor",GraphNodeTypes.Timer,1,true,[new(GraphNodeTypes.SetLightColor)],ParameterUse.Number,Watch:true),
        new("ParameterLightTint",GraphNodeTypes.Timer,1,true,[new(GraphNodeTypes.SetLightTint)],ParameterUse.Number,Watch:true),
        new("ParameterParticles",GraphNodeTypes.Timer,1,true,[new(GraphNodeTypes.ParticleBurst)],ParameterUse.Number,Watch:true),
        new("ParameterAnimation",GraphNodeTypes.Timer,1,true,[new(GraphNodeTypes.ControlAnimation,Text:"resume")],ParameterUse.Toggle,Watch:true),
        new("ParameterLightSwitch",GraphNodeTypes.Timer,1,true,[new(GraphNodeTypes.SetLightIntensity,100)],ParameterUse.Toggle,Watch:true),
        new("KeyClip",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.SelectAnimation)],Animation:AnimationUse.Clip),
        new("TriggerClip",GraphNodeTypes.TriggerEnter,60,false,[new(GraphNodeTypes.SelectAnimation)],Animation:AnimationUse.Clip),
        new("MoveClip",GraphNodeTypes.MovementStart,60,false,[new(GraphNodeTypes.SelectAnimation)],Animation:AnimationUse.Clip),
        new("StopClip",GraphNodeTypes.MovementStop,60,false,[new(GraphNodeTypes.SelectAnimation)],Animation:AnimationUse.Clip),
        new("FinishHide",GraphNodeTypes.AnimationCompleted,60,false,[new(GraphNodeTypes.SetVisible,Visible:false)],Animation:AnimationUse.Event),
        new("FinishNext",GraphNodeTypes.AnimationCompleted,60,false,[new(GraphNodeTypes.SelectAnimation)],Animation:AnimationUse.Event|AnimationUse.Clip),
        new("MarkerSound",GraphNodeTypes.AnimationMarker,60,false,[new(GraphNodeTypes.PlayMaterialAudio)],Animation:AnimationUse.Event),
        new("MarkerBurst",GraphNodeTypes.AnimationMarker,60,false,[new(GraphNodeTypes.ParticleBurst,16)],Animation:AnimationUse.Event),
        new("MarkerLight",GraphNodeTypes.AnimationMarker,60,false,[new(GraphNodeTypes.SetLightIntensity,100)],Animation:AnimationUse.Event),
        new("KeyHide",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.SetVisible,Visible:false)]),
        new("KeyGhost",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.SetOpacity,40)]),
        new("ReleaseOpaque",GraphNodeTypes.KeyUp,60,false,[new(GraphNodeTypes.SetOpacity,100)]),
        new("KeyMirror",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.SetMirror,1)]),
        new("KeyFocus",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.FollowCamera)]),
        new("RevealSound",GraphNodeTypes.TriggerEnter,60,false,[new(GraphNodeTypes.SetVisible,Visible:true),new(GraphNodeTypes.SetOpacity,100),new(GraphNodeTypes.PlayMaterialAudio)]),
        new("ExitFade",GraphNodeTypes.TriggerExit,60,false,[new(GraphNodeTypes.SetOpacity,0)]),
        new("EnterLight",GraphNodeTypes.TriggerEnter,60,false,[new(GraphNodeTypes.SetLightRadius,160),new(GraphNodeTypes.SetLightIntensity,100)]),
        new("ExitLight",GraphNodeTypes.TriggerExit,60,false,[new(GraphNodeTypes.SetLightIntensity,0)]),
        new("KeyShift",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.Translate2D,16,SecondaryAmount:0)]),
        new("ReleaseBrake",GraphNodeTypes.KeyUp,60,false,[new(GraphNodeTypes.SetVelocity2D,0,SecondaryAmount:0)]),
        new("KeyImpulse",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.ApplyImpulse2D,0,SecondaryAmount:-20)]),
        new("KeyTint",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.SetTint,0xffc070)]),
        new("ReleaseTint",GraphNodeTypes.KeyUp,60,false,[new(GraphNodeTypes.SetTint,0xffffff)]),
        new("KeyLightOn",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.SetLightRadius,160),new(GraphNodeTypes.SetLightIntensity,100)]),
        new("KeyLightOff",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.SetLightIntensity,0)]),
        new("KeyParticles",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.ParticleBurst,16)]),
        new("KeyRestart",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.ControlAnimation,Text:"restart")]),
        new("KeyTurn",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.Rotate2D,90)]),
        new("KeyScale",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.SetScale2D,125,SecondaryAmount:125)]),
        new("KeyPosition",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.SetPosition2D,0,SecondaryAmount:0)]),
        new("MoveCamera",GraphNodeTypes.MovementStart,60,false,[new(GraphNodeTypes.FollowCamera)]),
        new("MoveBurst",GraphNodeTypes.MovementStart,60,false,[new(GraphNodeTypes.ParticleBurst,16)]),
        new("StopBrake",GraphNodeTypes.MovementStop,60,false,[new(GraphNodeTypes.SetVelocity2D,0,SecondaryAmount:0)]),
        new("ContactMaterial",GraphNodeTypes.ContactEnter,60,false,[new(GraphNodeTypes.PlayMaterialAudio)]),
        new("ContactBurst",GraphNodeTypes.ContactEnter,60,false,[new(GraphNodeTypes.ParticleBurst,16)]),
        new("ContactTint",GraphNodeTypes.ContactEnter,60,false,[new(GraphNodeTypes.SetTint,0xffc070)]),
        new("ContactClearTint",GraphNodeTypes.ContactExit,60,false,[new(GraphNodeTypes.SetTint,0xffffff)]),
        new("SensorBoost",GraphNodeTypes.SensorEnter,60,false,[new(GraphNodeTypes.ApplyImpulse2D,0,SecondaryAmount:-20)]),
        new("SensorBrake",GraphNodeTypes.SensorExit,60,false,[new(GraphNodeTypes.SetVelocity2D,0,SecondaryAmount:0)]),
        new("SensorBurst",GraphNodeTypes.SensorEnter,60,false,[new(GraphNodeTypes.ParticleBurst,16)]),
        new("SensorRevealSound",GraphNodeTypes.SensorEnter,60,false,[new(GraphNodeTypes.SetVisible,Visible:true),new(GraphNodeTypes.PlayMaterialAudio)]),
        new("ContactBrake",GraphNodeTypes.ContactEnter,60,false,[new(GraphNodeTypes.SetVelocity2D,0,SecondaryAmount:0)]),
        new("ContactImpulse",GraphNodeTypes.ContactEnter,60,false,[new(GraphNodeTypes.ApplyImpulse2D,0,SecondaryAmount:-20)]),
        new("SensorLightOn",GraphNodeTypes.SensorEnter,60,false,[new(GraphNodeTypes.SetLightRadius,160),new(GraphNodeTypes.SetLightIntensity,100)]),
        new("SensorLightOff",GraphNodeTypes.SensorExit,60,false,[new(GraphNodeTypes.SetLightIntensity,0)]),
        new("ParameterRotation",GraphNodeTypes.Timer,1,true,[new(GraphNodeTypes.SetRotation2D)],ParameterUse.Number,Watch:true),
        new("ParameterScale",GraphNodeTypes.Timer,1,true,[new(GraphNodeTypes.SetScale2D,100,SecondaryAmount:100)],ParameterUse.Number,Watch:true),
        new("ParameterAngularSpeed",GraphNodeTypes.Timer,1,true,[new(GraphNodeTypes.SetAngularVelocity2D)],ParameterUse.Number,Watch:true),
        new("KeyVelocity",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.SetVelocity2D,120,SecondaryAmount:0)]),
        new("KeyAbsoluteRotation",GraphNodeTypes.KeyDown,60,false,[new(GraphNodeTypes.SetRotation2D,0)]),
        new("MoveTint",GraphNodeTypes.MovementStart,60,false,[new(GraphNodeTypes.SetTint,0x6CE3AD)]),
        new("StopClearTint",GraphNodeTypes.MovementStop,60,false,[new(GraphNodeTypes.SetTint,0xFFFFFF)]),
        new("FinishOpacity",GraphNodeTypes.AnimationCompleted,60,false,[new(GraphNodeTypes.SetOpacity,40)],Animation:AnimationUse.Event),
        new("MarkerMirror",GraphNodeTypes.AnimationMarker,60,false,[new(GraphNodeTypes.SetMirror,1)],Animation:AnimationUse.Event),
        new("ContactOpacity",GraphNodeTypes.ContactEnter,60,false,[new(GraphNodeTypes.SetOpacity,40)]),
        new("ContactRestoreOpacity",GraphNodeTypes.ContactExit,60,false,[new(GraphNodeTypes.SetOpacity,100)]),
        new("SensorHide",GraphNodeTypes.SensorEnter,60,false,[new(GraphNodeTypes.SetVisible,Visible:false)])
    ];

    /// <summary>Only the exact selected object's existing compatible parameters are eligible.</summary>
    internal static KeyValuePair<Guid,SceneGraphDraft.ParameterOwner>[] Parameters(SceneGraphDraft draft,Guid owner,Recipe recipe)=>
        recipe.Parameter==ParameterUse.None?[]:SceneGraphDraft.ParameterOwners(draft.Document)
            .Where(p=>p.Value.Entity==owner&&p.Value.Toggle==(recipe.Parameter==ParameterUse.Toggle))
            .OrderBy(p=>p.Value.Label,StringComparer.CurrentCultureIgnoreCase).ThenBy(p=>p.Key).ToArray();

    /// <summary>Watch recipes are regular scene-local parameter change events, not elapsed timers.</summary>
    internal static bool IsWatch(Recipe recipe)=>recipe.Watch;

    /// <summary>Each reactive preset has a meaningful distinct suggested parameter label.</summary>
    internal static string ParameterName(Recipe recipe)=>EditorLocalization.Get(recipe.Id switch
    {
        "ParameterMirror" or "ParameterTint" or "ParameterLightRadius" or "ParameterLightCone" or
        "ParameterLightColor" or "ParameterLightTint" or "ParameterParticles" or
        "ParameterAnimation" or "ParameterLightSwitch" or "ParameterRotation" or "ParameterScale" or "ParameterAngularSpeed"=>"RuleRecipe"+recipe.Id+"Name",
        "TriggerCount"=>"RuleRecipeNewCounterName",
        _ when recipe.Parameter==ParameterUse.Toggle=>"RuleRecipeNewToggleName",
        _ when recipe.Watch=>"RuleRecipeNewValueName",
        _=>"RuleRecipeNewResourceName"
    });

    /// <summary>Suggested owned-parameter values match the action's actual runtime units and limits.</summary>
    internal static (int Minimum,int Maximum,int Initial) ParameterDefaults(Recipe recipe)
    {
        if(recipe.Parameter==ParameterUse.Toggle)return (0,1,IsWatch(recipe)?1:0);
        if(recipe.Id=="ParameterRotation")return (-360,360,0);
        if(recipe.Id=="ParameterScale")return (1,1000,100);
        if(recipe.Id=="ParameterAngularSpeed")return (-1000,1000,0);
        if(recipe.Watch&&SceneGraphDraft.RuleVisualNumber(recipe.Actions[0].Type))
        {
            var (minimum,maximum)=SceneGraphDraft.RuleVisualRange(recipe.Actions[0].Type);
            int initial=recipe.Id switch
            {
                "ParameterMirror" or "ParameterParticles"=>0,
                "ParameterLightRadius"=>160,
                _=>maximum
            };
            return (minimum,maximum,initial);
        }
        return (0,100,recipe.Id is "Countdown" or "Spend"?100:0);
    }

    /// <summary>Animation recipe slots have exact scene-local candidates, separately for event and selected action clip.</summary>
    internal static Guid[] AnimationEvents(SceneGraphDraft draft,Guid owner,Recipe recipe)=>
        recipe.Animation.HasFlag(AnimationUse.Event)?draft.ObjectAnimationEvents(owner,recipe.Event):[];
    internal static Guid[] AnimationClips(SceneGraphDraft draft,Guid owner,Recipe recipe,Guid? animationEvent=null)=>
        recipe.Animation.HasFlag(AnimationUse.Clip)?draft.ObjectAnimationClips(owner)
            .Where(id=>recipe.Event!=GraphNodeTypes.AnimationCompleted||id!=animationEvent).ToArray():[];

    /// <summary>Filter by the exact target, components, available event and existing parameter types.</summary>
    internal static Recipe[] Compatible(SceneGraphDraft draft,Guid owner,bool allowNewParameter=false)
    {
        var actions=draft.ObjectRuleVisualActions(owner).ToHashSet();
        return All().Where(r=>draft.ObjectEventAvailable(owner,r.Event)&&
            r.Actions.All(a=>actions.Contains(a.Type)||r.Parameter!=ParameterUse.None&&GraphNodeTypes.IsInteger(a.Type)&&!GraphNodeTypes.IsBranch(a.Type))&&
            (r.Parameter==ParameterUse.None||Parameters(draft,owner,r).Length>0||allowNewParameter&&draft.Document.Variables.Length<32)&&
            (!r.Animation.HasFlag(AnimationUse.Event)||AnimationEvents(draft,owner,r).Length>0)&&
            (!r.Animation.HasFlag(AnimationUse.Clip)||(r.Animation.HasFlag(AnimationUse.Event)
                ?AnimationEvents(draft,owner,r).Any(id=>AnimationClips(draft,owner,r,id).Length>0)
                :AnimationClips(draft,owner,r).Length>0))).ToArray();
    }

    /// <summary>Resolve the user's explicit parameter choice; preview and form use the very same typed bindings.</summary>
    internal static Filled Bind(SceneGraphDraft draft,Guid owner,Recipe recipe,Guid? parameter,Guid? animationEvent=null,Guid? animationClip=null,Guid? pairOther=null)
    {
        var current=Compatible(draft,owner).SingleOrDefault(r=>r.Id==recipe.Id)??throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        if(SceneGraphDraft.IsContactEvent(current.Event)
            ?pairOther is not Guid other||!draft.ObjectPairTargets(owner,current.Event).Any(p=>p.Other==other):pairOther.HasValue)
            throw new InvalidOperationException(EditorLocalization.Get("RulePairChoose"));
        if(current.Animation.HasFlag(AnimationUse.Event)?animationEvent is not Guid evt||!AnimationEvents(draft,owner,current).Contains(evt):animationEvent.HasValue)
            throw new InvalidOperationException(EditorLocalization.Get("GraphAnimationClipInvalid"));
        if(current.Animation.HasFlag(AnimationUse.Clip)?animationClip is not Guid clip||!AnimationClips(draft,owner,current,animationEvent).Contains(clip):animationClip.HasValue)
            throw new InvalidOperationException(EditorLocalization.Get("GraphAnimationClipInvalid"));
        if(current.Animation!=AnimationUse.None)
        {
            if(parameter.HasValue)throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
            return new(current,current.Actions.Select(a=>a.Type==GraphNodeTypes.SelectAnimation?a with{Clip=animationClip}:a).ToArray(),[],
                AnimationEvent:animationEvent);
        }
        if(current.Parameter==ParameterUse.None)
        {
            if(parameter.HasValue)throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
            return new(current,current.Actions,[],PairOther:pairOther);
        }
        var binding=Parameters(draft,owner,current).SingleOrDefault(p=>p.Key==parameter);
        if(binding.Key==Guid.Empty||binding.Value is null)throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
        Guid id=binding.Key;
        var info=binding.Value;
        int lower=info.Minimum??0,upper=info.Maximum??100;
        return current.Id switch
        {
            "Recharge" or "TriggerCount"=>new(current,[new(GraphNodeTypes.AddInt,1,Destination:id)],[],
                new(id,GraphNodeTypes.BranchIntLt,upper)),
            "Countdown" or "Spend"=>new(current,[new(GraphNodeTypes.SubtractInt,1,Destination:id)],[],
                new(id,GraphNodeTypes.BranchIntGt,lower)),
            "SwitchVisibility"=>new(current,[new(GraphNodeTypes.SetInt,1,Destination:id),new(GraphNodeTypes.SetVisible,Visible:true)],
                [new(GraphNodeTypes.SetInt,0,Destination:id),new(GraphNodeTypes.SetVisible,Visible:false)],new(id,GraphNodeTypes.BranchIntEq,0)),
            "ParameterRotation"=>new(current,[new(GraphNodeTypes.SetRotation2D,Operand:id)],[],WatchVariable:id),
            "ParameterScale"=>new(current,[new(GraphNodeTypes.SetScale2D,Operand:id,SecondaryOperand:id)],[],WatchVariable:id),
            "ParameterAngularSpeed"=>new(current,[new(GraphNodeTypes.SetAngularVelocity2D,Operand:id)],[],WatchVariable:id),
            _ when current.Watch&&current.Parameter==ParameterUse.Number&&SceneGraphDraft.RuleVisualNumber(current.Actions[0].Type)
                =>new(current,[new(current.Actions[0].Type,Operand:id)],[],WatchVariable:id),
            "ParameterVisibility"=>new(current,[new(GraphNodeTypes.SetVisible,Visible:true)],
                [new(GraphNodeTypes.SetVisible,Visible:false)],new(id,GraphNodeTypes.BranchIntEq,1),WatchVariable:id),
            "ParameterAnimation"=>new(current,[new(GraphNodeTypes.ControlAnimation,Text:"resume")],
                [new(GraphNodeTypes.ControlAnimation,Text:"pause")],new(id,GraphNodeTypes.BranchIntEq,1),WatchVariable:id),
            "ParameterLightSwitch"=>new(current,[new(GraphNodeTypes.SetLightIntensity,100)],
                [new(GraphNodeTypes.SetLightIntensity,0)],new(id,GraphNodeTypes.BranchIntEq,1),WatchVariable:id),
            _=>throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"))
        };
    }
}
