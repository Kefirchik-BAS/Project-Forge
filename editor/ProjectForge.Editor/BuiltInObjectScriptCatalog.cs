using System.Security.Cryptography;
using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Portable, configurable object behaviours ready to attach without creating a source file or a demo scene.</summary>
internal static class BuiltInObjectScriptCatalog
{
    private static string T(string key)=>EditorLocalization.Get(key);
    private enum BindingMode { None,Contact,SensorVisitor,SensorZone,Clip,Marker }
    private sealed class Builder
    {
        internal readonly Guid Owner=Guid.NewGuid(),Other=Guid.NewGuid(),Animation=Guid.NewGuid();
        internal readonly SceneGraphDraft Draft;
        private readonly BindingMode Binding;
        internal Builder(string title,GraphObjectScriptPackageFile.Components components,bool trigger,BindingMode binding)
        {
            Binding=binding;
            HashSet<Guid> If(GraphObjectScriptPackageFile.Components flag)=>components.HasFlag(flag) ? [Owner] : [];
            bool pair=binding is BindingMode.Contact or BindingMode.SensorVisitor or BindingMode.SensorZone;
            HashSet<Guid> entities=pair?[Owner,Other]:[Owner];
            HashSet<Guid> triggers=trigger||binding==BindingMode.SensorZone?[Owner]:[];
            if(binding==BindingMode.SensorVisitor)triggers.Add(Other);
            var bodies=If(GraphObjectScriptPackageFile.Components.DynamicBody);
            if(components.HasFlag(GraphObjectScriptPackageFile.Components.AngularBody))bodies.Add(Owner);
            if(binding is BindingMode.Contact or BindingMode.SensorZone)bodies.Add(Other);
            if(binding==BindingMode.SensorVisitor)bodies.Add(Owner);
            var solids=bodies.ToHashSet();if(binding==BindingMode.Contact)solids.Add(Owner);
            IReadOnlyDictionary<Guid,IReadOnlySet<Guid>>? slots=binding is BindingMode.Clip or BindingMode.Marker
                ?new Dictionary<Guid,IReadOnlySet<Guid>>{{Owner,new HashSet<Guid>{Animation}}}:null;
            Draft=SceneGraphDraft.Create(title,triggers,sceneEntities:entities,sceneTargets:[Owner],
                sceneAnimations:If(GraphObjectScriptPackageFile.Components.Animation),
                dynamicBodies:bodies,solidBodies:pair?solids:null,angularBodies:If(GraphObjectScriptPackageFile.Components.AngularBody),
                transformTargets:If(GraphObjectScriptPackageFile.Components.FreeTransform),sceneLights:If(GraphObjectScriptPackageFile.Components.Light),
                sceneEmitters:If(GraphObjectScriptPackageFile.Components.Particles),
                animationClips:binding==BindingMode.Clip?slots:null,animationMarkers:binding==BindingMode.Marker?slots:null);
        }

        /// <summary>Portable source labels are hints; the attachment UI still requires exact target identities.</summary>
        internal Dictionary<Guid,string>? PairCaptions()=>Binding is BindingMode.Contact or BindingMode.SensorVisitor or BindingMode.SensorZone
            ?new(){{Other,T(Binding==BindingMode.SensorVisitor?"BuiltinScriptSensorSlot":"BuiltinScriptOtherSlot")}}:null;
        internal Dictionary<GraphObjectScriptAnimationBindings.Key,string>? AnimationCaptions()=>Binding is BindingMode.Clip or BindingMode.Marker
            ?new(){{new GraphObjectScriptAnimationBindings.Key(Binding==BindingMode.Clip?"clip_id":"marker_id",Animation),T(Binding==BindingMode.Clip?"BuiltinScriptClipSlot":"BuiltinScriptMarkerSlot")}}:null;
        internal Guid Number(string key,int value,int minimum,int maximum)=>
            Draft.SaveObjectParameter(Owner,"",T(key),value,minimum:minimum,maximum:maximum);
        internal Guid Toggle(string key,bool value)=>
            Draft.SaveObjectParameter(Owner,"",T(key),value?1:0,toggle:true);
        internal Guid Rule(string key,string type,SceneGraphDraft.RuleAction[] actions,
            SceneGraphDraft.RuleAction[]? otherwise=null,Guid? condition=null,string compare="",int threshold=0,int ticks=60,
            string inputKey="K",Guid? conditionOperand=null,Guid? watch=null,int watchDirection=0)=>
            Draft.CreateObjectRule(Owner,T(key),type,inputKey,actions,otherwise??[],condition,compare,threshold,
                watchVariable:watch,watchDirection:watchDirection,timerTicks:ticks,conditionOperand:conditionOperand,
                pairOther:GraphNodeTypes.IsPairEvent(type)?Other:null,
                animationEventId:type is GraphNodeTypes.AnimationCompleted or GraphNodeTypes.AnimationMarker?Animation:null);
    }

    /// <summary>Author a player-area interaction or timer using the ordinary enter/exit state and a private condition.</summary>
    private static Guid[] InArea(Builder b,string eventType,SceneGraphDraft.RuleAction[] effects,SceneGraphDraft.RuleAction[]? exitEffects=null)
    {
        var inside=b.Toggle("BuiltinScriptInside",false);
        var leaving=new[]{new SceneGraphDraft.RuleAction(GraphNodeTypes.SetInt,0,Destination:inside)}
            .Concat(exitEffects??[]).ToArray();
        return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.TriggerEnter,[new(GraphNodeTypes.SetInt,1,Destination:inside)]),
            b.Rule("BuiltinScriptExit",GraphNodeTypes.TriggerExit,leaving),
            b.Rule(eventType==GraphNodeTypes.Timer?"BuiltinScriptTick":"BuiltinScriptPress",eventType,effects,
                condition:inside,compare:GraphNodeTypes.BranchIntEq,threshold:1,inputKey:"E")];
    }

    /// <summary>Reuse the bounded inventory arithmetic; parameter limits alone only validate authoring defaults.</summary>
    private static SceneGraphDraft.RuleAction ResourceStep(Guid resource,Guid step,bool restore)
    {
        return Ready(GraphFunctionRecipeCatalog.CreateGameplay(),restore?"GraphRecipeCollect":"GraphRecipeLoss",
            restore ? new object[]{resource,step,100} : new object[]{resource,step},new Dictionary<int,Guid>{[0]=resource});
    }

    /// <summary>Bind the readable ordinary function interface once, by exact parameter IDs rather than graph names.</summary>
    private static SceneGraphDraft.RuleAction Ready(GraphDocument catalog,string name,object[] values,
        IReadOnlyDictionary<int,Guid> outputVariables)
    {
        var function=new SceneGraphDraft(catalog,[]).LocalFunctions().Single(f=>f.Name==T(name));
        var package=GraphFunctionPackage.Capture(catalog,function.Id);
        if(values.Length!=function.Inputs.Length)throw new InvalidOperationException(T("GraphFunctionBindingInvalid"));
        var inputs=new Dictionary<Guid,JsonElement>();
        for(int i=0;i<values.Length;i++)inputs.Add(function.Inputs[i].Id,JsonSerializer.SerializeToElement(values[i]));
        var outputs=outputVariables.ToDictionary(k=>function.Outputs[k.Key].Id,k=>k.Value);
        return new(GraphNodeTypes.CallFunction,Ready:package,Bindings:new ReadyFunctionBindings(inputs,outputs,new Dictionary<Guid,string>()));
    }

    /// <summary>All packages pass the same export, detached closure validation and serialized digest path as local scripts.</summary>
    internal static ProjectObjectScriptLibrary.Entry[] Create()
    {
        var entries=new List<ProjectObjectScriptLibrary.Entry>();
        void Add(string id,string title,Func<Builder,Guid[]> create,
            GraphObjectScriptPackageFile.Components components=GraphObjectScriptPackageFile.Components.None,bool trigger=false,
            BindingMode binding=BindingMode.None)
        {
            var builder=new Builder(T(title),components,trigger,binding);
            var events=create(builder);
            var package=builder.Draft.ExportObjectScript(events[0],builder.Owner,T(title),events.Skip(1).ToArray(),builder.AnimationCaptions(),builder.PairCaptions());
            var detached=GraphObjectScriptPackageFile.Parse(GraphObjectScriptPackageFile.Serialize(package));
            byte[] bytes=GraphObjectScriptPackageFile.Serialize(detached);
            entries.Add(new(id,Convert.ToHexString(SHA256.HashData(bytes)),detached,true));
        }
        // Each instance carries its own state; no initial action is run by attachment.
        Add("visibility-toggle","BuiltinScriptVisibilityToggle",b=>
        {
            var visible=b.Toggle("BuiltinScriptVisibleState",true);
            return [b.Rule("BuiltinScriptToggle",GraphNodeTypes.KeyDown,
                [new(GraphNodeTypes.SetInt,1,Destination:visible),new(GraphNodeTypes.SetVisible,Visible:true)],
                [new(GraphNodeTypes.SetInt,0,Destination:visible),new(GraphNodeTypes.SetVisible,Visible:false)],
                visible,GraphNodeTypes.BranchIntEq,0)];
        });
        Add("hold-opacity","BuiltinScriptHoldOpacity",b=>
        {
            var active=b.Number("BuiltinScriptActiveOpacity",55,0,100);var resting=b.Number("BuiltinScriptRestOpacity",100,0,100);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetOpacity,Operand:active)]),
                b.Rule("BuiltinScriptRelease",GraphNodeTypes.KeyUp,[new(GraphNodeTypes.SetOpacity,Operand:resting)])];
        });
        Add("hold-mirror","BuiltinScriptHoldMirror",b=>
        {
            var active=b.Number("BuiltinScriptActiveMirror",1,0,3);var resting=b.Number("BuiltinScriptRestMirror",0,0,3);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetMirror,Operand:active)]),
                b.Rule("BuiltinScriptRelease",GraphNodeTypes.KeyUp,[new(GraphNodeTypes.SetMirror,Operand:resting)])];
        });
        Add("movement-light","BuiltinScriptMovementLight",b=>
        {
            var active=b.Number("BuiltinScriptActiveLight",100,0,100);var resting=b.Number("BuiltinScriptRestLight",0,0,100);
            return [b.Rule("BuiltinScriptMovementStart",GraphNodeTypes.MovementStart,[new(GraphNodeTypes.SetLightIntensity,Operand:active)]),
                b.Rule("BuiltinScriptMovementStop",GraphNodeTypes.MovementStop,[new(GraphNodeTypes.SetLightIntensity,Operand:resting)])];
        },GraphObjectScriptPackageFile.Components.Light);
        Add("hold-animation","BuiltinScriptHoldAnimation",b=>
            [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.ControlAnimation,Text:"resume")]),
             b.Rule("BuiltinScriptRelease",GraphNodeTypes.KeyUp,[new(GraphNodeTypes.ControlAnimation,Text:"pause")])],
            GraphObjectScriptPackageFile.Components.Animation);
        Add("particle-burst","BuiltinScriptParticleBurst",b=>
        {
            var count=b.Number("BuiltinScriptBurstCount",Math.Min(16,GraphNodeTypes.MaxParticleBurst),1,GraphNodeTypes.MaxParticleBurst);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.ParticleBurst,Operand:count)])];
        },GraphObjectScriptPackageFile.Components.Particles);
        Add("area-visibility","BuiltinScriptAreaVisibility",b=>
            [b.Rule("BuiltinScriptEnter",GraphNodeTypes.TriggerEnter,[new(GraphNodeTypes.SetVisible,Visible:true)]),
             b.Rule("BuiltinScriptExit",GraphNodeTypes.TriggerExit,[new(GraphNodeTypes.SetVisible,Visible:false)])],trigger:true);
        // Press/release merely update a private flag. Periodic movement is authored in its own timer graph.
        Add("held-movement","BuiltinScriptHeldMovement",b=>
        {
            var held=b.Toggle("BuiltinScriptHeld",false);var dx=b.Number("BuiltinScriptDeltaX",4,-100,100);var dy=b.Number("BuiltinScriptDeltaY",0,-100,100);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetInt,1,Destination:held)]),
                b.Rule("BuiltinScriptRelease",GraphNodeTypes.KeyUp,[new(GraphNodeTypes.SetInt,0,Destination:held)]),
                b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[new(GraphNodeTypes.Translate2D,Operand:dx,SecondaryOperand:dy)],
                    condition:held,compare:GraphNodeTypes.BranchIntEq,threshold:1,ticks:1)];
        },GraphObjectScriptPackageFile.Components.FreeTransform);
        Add("held-velocity","BuiltinScriptHeldVelocity",b=>
        {
            var x=b.Number("BuiltinScriptVelocityX",120,-1000,1000);var y=b.Number("BuiltinScriptVelocityY",0,-1000,1000);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetVelocity2D,Operand:x,SecondaryOperand:y)]),
                b.Rule("BuiltinScriptRelease",GraphNodeTypes.KeyUp,[new(GraphNodeTypes.SetVelocity2D,0,SecondaryAmount:0)])];
        },GraphObjectScriptPackageFile.Components.DynamicBody);
        Add("resource-recharge","BuiltinScriptRecharge",b=>
        {
            var resource=b.Number("BuiltinScriptResource",0,0,100);var step=b.Number("BuiltinScriptResourceStep",5,1,100);
            return [b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[ResourceStep(resource,step,true)])];
        });
        Add("resource-drain","BuiltinScriptDrain",b=>
        {
            var resource=b.Number("BuiltinScriptResource",100,0,100);var step=b.Number("BuiltinScriptResourceStep",5,1,100);
            return [b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[ResourceStep(resource,step,false)])];
        });
        Add("light-pulse","BuiltinScriptPulseLight",b=>
        {
            var on=b.Toggle("BuiltinScriptLightState",false);var intensity=b.Number("BuiltinScriptActiveLight",100,0,100);
            return [b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,
                [new(GraphNodeTypes.SetInt,1,Destination:on),new(GraphNodeTypes.SetLightIntensity,Operand:intensity)],
                [new(GraphNodeTypes.SetInt,0,Destination:on),new(GraphNodeTypes.SetLightIntensity,0)],
                on,GraphNodeTypes.BranchIntEq,0)];
        },GraphObjectScriptPackageFile.Components.Light);
        Add("area-light","BuiltinScriptAreaLight",b=>
        {
            var active=b.Number("BuiltinScriptActiveLight",100,0,100);var resting=b.Number("BuiltinScriptRestLight",0,0,100);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.TriggerEnter,[new(GraphNodeTypes.SetLightIntensity,Operand:active)]),
                b.Rule("BuiltinScriptExit",GraphNodeTypes.TriggerExit,[new(GraphNodeTypes.SetLightIntensity,Operand:resting)])];
        },GraphObjectScriptPackageFile.Components.Light,trigger:true);
        Add("interaction-sound","BuiltinScriptInteractionSound",b=>
            [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.PlayMaterialAudio)])]);
        Add("area-sound","BuiltinScriptAreaSound",b=>
            [b.Rule("BuiltinScriptEnter",GraphNodeTypes.TriggerEnter,[new(GraphNodeTypes.PlayMaterialAudio)])],trigger:true);
        Add("held-scale","BuiltinScriptHeldScale",b=>
        {
            var active=b.Number("BuiltinScriptActiveScale",125,1,1000);var resting=b.Number("BuiltinScriptRestScale",100,1,1000);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetScale2D,Operand:active,SecondaryOperand:active)]),
                b.Rule("BuiltinScriptRelease",GraphNodeTypes.KeyUp,[new(GraphNodeTypes.SetScale2D,Operand:resting,SecondaryOperand:resting)])];
        },GraphObjectScriptPackageFile.Components.FreeTransform);
        Add("timer-rotate","BuiltinScriptRotate",b=>
        {
            var delta=b.Number("BuiltinScriptRotationStep",2,-360,360);
            return [b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[new(GraphNodeTypes.Rotate2D,Operand:delta)],ticks:1)];
        },GraphObjectScriptPackageFile.Components.FreeTransform);
        Add("movement-color","BuiltinScriptMovementColor",b=>
        {
            var active=b.Number("BuiltinScriptActiveColor",0x6CE3AD,0,GraphNodeTypes.MaxSpriteTint);
            var resting=b.Number("BuiltinScriptRestColor",0xFFFFFF,0,GraphNodeTypes.MaxSpriteTint);
            return [b.Rule("BuiltinScriptMovementStart",GraphNodeTypes.MovementStart,[new(GraphNodeTypes.SetTint,Operand:active)]),
                b.Rule("BuiltinScriptMovementStop",GraphNodeTypes.MovementStop,[new(GraphNodeTypes.SetTint,Operand:resting)])];
        });
        // A toggle prevents repeated entry from activating a one-shot interaction.
        Add("one-shot-area","BuiltinScriptOneShotArea",b=>
        {
            var used=b.Toggle("BuiltinScriptActivated",false);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.TriggerEnter,
                [new(GraphNodeTypes.SetInt,1,Destination:used),new(GraphNodeTypes.SetVisible,Visible:false),new(GraphNodeTypes.PlayMaterialAudio)],
                condition:used,compare:GraphNodeTypes.BranchIntEq,threshold:0)];
        },trigger:true);
        // Use the ordinary state-cycle function and a private index; no engine-specific state machine is hidden.
        Add("cycle-state","BuiltinScriptCycleState",b=>
        {
            var state=b.Number("BuiltinScriptStateIndex",0,0,31);var count=b.Number("BuiltinScriptStateCount",3,1,32);
            var action=Ready(GraphFunctionRecipeCatalog.CreateStates(),"GraphRecipeCycleState",[state,count],new Dictionary<int,Guid>{[0]=state});
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[action])];
        });
        // An input starts a temporary activation once; a private tick counter controls reactivation and automatic hide.
        Add("timed-visibility","BuiltinScriptTimedVisibility",b=>
        {
            var remaining=b.Number("BuiltinScriptRemaining",0,0,3600);var duration=b.Number("BuiltinScriptDuration",3,1,3600);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,
                [new(GraphNodeTypes.SetInt,Destination:remaining,Operand:duration),new(GraphNodeTypes.SetVisible,Visible:true)],
                condition:remaining,compare:GraphNodeTypes.BranchIntEq,threshold:0),
                b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,
                    [new(GraphNodeTypes.SubtractInt,1,Destination:remaining)],
                    condition:remaining,compare:GraphNodeTypes.BranchIntGt,threshold:0),
                b.Rule("BuiltinScriptExpired",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetVisible,Visible:false)],
                    watch:remaining,watchDirection:-2)];
        });
        // Spend on key K; a separate repeating timer safely replenishes stock only below its authored threshold.
        Add("stock-restock","BuiltinScriptStockRestock",b=>
        {
            var stock=b.Number("BuiltinScriptStock",10,0,10000);var cost=b.Number("BuiltinScriptCost",1,1,10000);
            var threshold=b.Number("BuiltinScriptRestockThreshold",5,0,10000);
            var batch=b.Number("BuiltinScriptRestockBatch",3,1,10000);var capacity=b.Number("BuiltinScriptCapacity",10,1,10000);
            var spend=Ready(GraphFunctionRecipeCatalog.Create(),"GraphRecipeSpend",[stock,cost],new Dictionary<int,Guid>{[0]=stock});
            var restock=Ready(GraphFunctionRecipeCatalog.CreateCommerce(),"GraphRecipeRestock",[stock,threshold,batch,capacity],
                new Dictionary<int,Guid>{[0]=stock});
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[spend]),
                b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[restock])];
        });

        // Ready animation controls target the current clip, so the same script works on imported and built-in artwork.
        Add("animation-toggle","BuiltinScriptAnimationToggle",b=>
        {
            var playing=b.Toggle("BuiltinScriptPlaying",true);
            return [b.Rule("BuiltinScriptToggle",GraphNodeTypes.KeyDown,
                [new(GraphNodeTypes.SetInt,1,Destination:playing),new(GraphNodeTypes.ControlAnimation,Text:"resume")],
                [new(GraphNodeTypes.SetInt,0,Destination:playing),new(GraphNodeTypes.ControlAnimation,Text:"pause")],
                playing,GraphNodeTypes.BranchIntEq,0)];
        },GraphObjectScriptPackageFile.Components.Animation);
        Add("area-animation","BuiltinScriptAreaAnimation",b=>
            [b.Rule("BuiltinScriptEnter",GraphNodeTypes.TriggerEnter,[new(GraphNodeTypes.ControlAnimation,Text:"restart")]),
             b.Rule("BuiltinScriptExit",GraphNodeTypes.TriggerExit,[new(GraphNodeTypes.ControlAnimation,Text:"pause")])],
            GraphObjectScriptPackageFile.Components.Animation,trigger:true);
        Add("movement-animation","BuiltinScriptMovementAnimation",b=>
            [b.Rule("BuiltinScriptMovementStart",GraphNodeTypes.MovementStart,[new(GraphNodeTypes.ControlAnimation,Text:"resume")]),
             b.Rule("BuiltinScriptMovementStop",GraphNodeTypes.MovementStop,[new(GraphNodeTypes.ControlAnimation,Text:"pause")])],
            GraphObjectScriptPackageFile.Components.Animation);
        Add("animation-sound","BuiltinScriptAnimationSound",b=>
            [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.ControlAnimation,Text:"restart"),new(GraphNodeTypes.PlayMaterialAudio)])],
            GraphObjectScriptPackageFile.Components.Animation);
        Add("pulse-scale","BuiltinScriptPulseScale",b=>
        {
            var state=b.Toggle("BuiltinScriptPhase",false);
            var active=b.Number("BuiltinScriptActiveScale",115,1,1000);var resting=b.Number("BuiltinScriptRestScale",100,1,1000);
            return [b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,
                [new(GraphNodeTypes.SetInt,1,Destination:state),new(GraphNodeTypes.SetScale2D,Operand:active,SecondaryOperand:active)],
                [new(GraphNodeTypes.SetInt,0,Destination:state),new(GraphNodeTypes.SetScale2D,Operand:resting,SecondaryOperand:resting)],
                state,GraphNodeTypes.BranchIntEq,0)];
        },GraphObjectScriptPackageFile.Components.FreeTransform);
        Add("blink-opacity","BuiltinScriptBlinkOpacity",b=>
        {
            var state=b.Toggle("BuiltinScriptPhase",false);
            var active=b.Number("BuiltinScriptActiveOpacity",30,0,100);var resting=b.Number("BuiltinScriptRestOpacity",100,0,100);
            return [b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,
                [new(GraphNodeTypes.SetInt,1,Destination:state),new(GraphNodeTypes.SetOpacity,Operand:active)],
                [new(GraphNodeTypes.SetInt,0,Destination:state),new(GraphNodeTypes.SetOpacity,Operand:resting)],
                state,GraphNodeTypes.BranchIntEq,0)];
        });
        Add("area-opacity","BuiltinScriptAreaOpacity",b=>
        {
            var active=b.Number("BuiltinScriptActiveOpacity",45,0,100);var resting=b.Number("BuiltinScriptRestOpacity",100,0,100);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.TriggerEnter,[new(GraphNodeTypes.SetOpacity,Operand:active)]),
                b.Rule("BuiltinScriptExit",GraphNodeTypes.TriggerExit,[new(GraphNodeTypes.SetOpacity,Operand:resting)])];
        },trigger:true);
        Add("switch-light-sound","BuiltinScriptSwitchLightSound",b=>
        {
            var on=b.Toggle("BuiltinScriptLightState",false);var intensity=b.Number("BuiltinScriptActiveLight",100,0,100);
            return [b.Rule("BuiltinScriptToggle",GraphNodeTypes.KeyDown,
                [new(GraphNodeTypes.SetInt,1,Destination:on),new(GraphNodeTypes.SetLightIntensity,Operand:intensity),new(GraphNodeTypes.PlayMaterialAudio)],
                [new(GraphNodeTypes.SetInt,0,Destination:on),new(GraphNodeTypes.SetLightIntensity,0),new(GraphNodeTypes.PlayMaterialAudio)],
                on,GraphNodeTypes.BranchIntEq,0)];
        },GraphObjectScriptPackageFile.Components.Light);
        Add("area-burst","BuiltinScriptAreaBurst",b=>
        {
            var count=b.Number("BuiltinScriptBurstCount",Math.Min(16,GraphNodeTypes.MaxParticleBurst),1,GraphNodeTypes.MaxParticleBurst);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.TriggerEnter,[new(GraphNodeTypes.ParticleBurst,Operand:count),new(GraphNodeTypes.PlayMaterialAudio)])];
        },GraphObjectScriptPackageFile.Components.Particles,trigger:true);
        Add("held-particles","BuiltinScriptHeldParticles",b=>
        {
            var held=b.Toggle("BuiltinScriptHeld",false);
            var count=b.Number("BuiltinScriptBurstCount",Math.Min(8,GraphNodeTypes.MaxParticleBurst),1,GraphNodeTypes.MaxParticleBurst);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetInt,1,Destination:held)]),
                b.Rule("BuiltinScriptRelease",GraphNodeTypes.KeyUp,[new(GraphNodeTypes.SetInt,0,Destination:held)]),
                b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[new(GraphNodeTypes.ParticleBurst,Operand:count)],
                    condition:held,compare:GraphNodeTypes.BranchIntEq,threshold:1,ticks:15)];
        },GraphObjectScriptPackageFile.Components.Particles);
        Add("timed-light","BuiltinScriptTimedLight",b=>
        {
            var remaining=b.Number("BuiltinScriptRemaining",0,0,3600);var duration=b.Number("BuiltinScriptDuration",3,1,3600);
            var intensity=b.Number("BuiltinScriptActiveLight",100,0,100);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,
                [new(GraphNodeTypes.SetInt,Destination:remaining,Operand:duration),new(GraphNodeTypes.SetLightIntensity,Operand:intensity)],
                condition:remaining,compare:GraphNodeTypes.BranchIntEq,threshold:0),
                b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[new(GraphNodeTypes.SubtractInt,1,Destination:remaining)],
                    condition:remaining,compare:GraphNodeTypes.BranchIntGt,threshold:0),
                b.Rule("BuiltinScriptExpired",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetLightIntensity,0)],watch:remaining,watchDirection:-2)];
        },GraphObjectScriptPackageFile.Components.Light);
        Add("area-count","BuiltinScriptAreaCount",b=>
        {
            var count=b.Number("BuiltinScriptResource",0,0,100);var step=b.Number("BuiltinScriptResourceStep",1,1,100);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.TriggerEnter,[ResourceStep(count,step,true)])];
        },trigger:true);
        // Four independent held flags allow simultaneous axes and opposite directions without overwriting velocity.
        Add("free-wasd","BuiltinScriptFreeWasd",b=>
        {
            var events=new List<Guid>();
            foreach(var direction in new[]{("W","Up",0,-4),("S","Down",0,4),("A","Left",-4,0),("D","Right",4,0)})
            {
                var held=b.Toggle("BuiltinScriptHeld"+direction.Item2,false);
                var delta=b.Number("BuiltinScriptStep"+direction.Item2,direction.Item3==0?direction.Item4:direction.Item3,-100,100);
                events.Add(b.Rule("BuiltinScriptPress"+direction.Item2,GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetInt,1,Destination:held)],inputKey:direction.Item1));
                events.Add(b.Rule("BuiltinScriptRelease"+direction.Item2,GraphNodeTypes.KeyUp,[new(GraphNodeTypes.SetInt,0,Destination:held)],inputKey:direction.Item1));
                var move=direction.Item3==0?new SceneGraphDraft.RuleAction(GraphNodeTypes.Translate2D,SecondaryOperand:delta)
                    :new SceneGraphDraft.RuleAction(GraphNodeTypes.Translate2D,Operand:delta);
                events.Add(b.Rule("BuiltinScriptTick"+direction.Item2,GraphNodeTypes.Timer,[move],condition:held,compare:GraphNodeTypes.BranchIntEq,threshold:1,ticks:1));
            }
            return events.ToArray();
        },GraphObjectScriptPackageFile.Components.FreeTransform);
        Add("toggle-movement","BuiltinScriptToggleMovement",b=>
        {
            var moving=b.Toggle("BuiltinScriptMoving",false);var dx=b.Number("BuiltinScriptDeltaX",4,-100,100);var dy=b.Number("BuiltinScriptDeltaY",0,-100,100);
            return [b.Rule("BuiltinScriptToggle",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetInt,1,Destination:moving)],
                [new(GraphNodeTypes.SetInt,0,Destination:moving)],moving,GraphNodeTypes.BranchIntEq,0),
                b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[new(GraphNodeTypes.Translate2D,Operand:dx,SecondaryOperand:dy)],
                    condition:moving,compare:GraphNodeTypes.BranchIntEq,threshold:1,ticks:1)];
        },GraphObjectScriptPackageFile.Components.FreeTransform);
        Add("held-rotation","BuiltinScriptHeldRotation",b=>
        {
            var held=b.Toggle("BuiltinScriptHeld",false);var step=b.Number("BuiltinScriptRotationStep",3,-360,360);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetInt,1,Destination:held)]),
                b.Rule("BuiltinScriptRelease",GraphNodeTypes.KeyUp,[new(GraphNodeTypes.SetInt,0,Destination:held)]),
                b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[new(GraphNodeTypes.Rotate2D,Operand:step)],
                    condition:held,compare:GraphNodeTypes.BranchIntEq,threshold:1,ticks:1)];
        },GraphObjectScriptPackageFile.Components.FreeTransform);
        Add("key-impulse","BuiltinScriptKeyImpulse",b=>
        {
            var x=b.Number("BuiltinScriptImpulseX",0,-1000,1000);var y=b.Number("BuiltinScriptImpulseY",-80,-1000,1000);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.ApplyImpulse2D,Operand:x,SecondaryOperand:y)])];
        },GraphObjectScriptPackageFile.Components.DynamicBody);
        Add("held-spin","BuiltinScriptHeldSpin",b=>
        {
            var speed=b.Number("BuiltinScriptAngularSpeed",60,-1000,1000);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetAngularVelocity2D,Operand:speed)]),
                b.Rule("BuiltinScriptRelease",GraphNodeTypes.KeyUp,[new(GraphNodeTypes.SetAngularVelocity2D,0)])];
        },GraphObjectScriptPackageFile.Components.AngularBody);
        Add("angular-impulse","BuiltinScriptAngularImpulse",b=>
        {
            var impulse=b.Number("BuiltinScriptAngularImpulseAmount",40,-1000,1000);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.ApplyAngularImpulse2D,Operand:impulse)])];
        },GraphObjectScriptPackageFile.Components.AngularBody);
        Add("key-brake","BuiltinScriptKeyBrake",b=>
            [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetVelocity2D,0,SecondaryAmount:0),new(GraphNodeTypes.SetAngularVelocity2D,0)])],
            GraphObjectScriptPackageFile.Components.DynamicBody|GraphObjectScriptPackageFile.Components.AngularBody);
        Add("key-position","BuiltinScriptKeyPosition",b=>
        {
            var x=b.Number("BuiltinScriptPositionX",0,-10000,10000);var y=b.Number("BuiltinScriptPositionY",0,-10000,10000);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetPosition2D,Operand:x,SecondaryOperand:y)])];
        },GraphObjectScriptPackageFile.Components.FreeTransform);
        Add("toggle-particles","BuiltinScriptToggleParticles",b=>
        {
            var enabled=b.Toggle("BuiltinScriptParticleState",false);var count=b.Number("BuiltinScriptBurstCount",Math.Min(8,GraphNodeTypes.MaxParticleBurst),1,GraphNodeTypes.MaxParticleBurst);
            return [b.Rule("BuiltinScriptToggle",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetInt,1,Destination:enabled)],
                [new(GraphNodeTypes.SetInt,0,Destination:enabled)],enabled,GraphNodeTypes.BranchIntEq,0),
                b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[new(GraphNodeTypes.ParticleBurst,Operand:count)],
                    condition:enabled,compare:GraphNodeTypes.BranchIntEq,threshold:1,ticks:15)];
        },GraphObjectScriptPackageFile.Components.Particles);
        Add("cooldown-sound","BuiltinScriptCooldownSound",b=>
        {
            var remaining=b.Number("BuiltinScriptRemaining",0,0,3600);var duration=b.Number("BuiltinScriptDuration",1,1,3600);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,
                [new(GraphNodeTypes.SetInt,Destination:remaining,Operand:duration),new(GraphNodeTypes.PlayMaterialAudio)],
                condition:remaining,compare:GraphNodeTypes.BranchIntEq,threshold:0),
                b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[new(GraphNodeTypes.SubtractInt,1,Destination:remaining)],
                    condition:remaining,compare:GraphNodeTypes.BranchIntGt,threshold:0)];
        });
        // Collision and sensor subscriptions retain one symbolic counterpart slot; no scene object is guessed by name.
        Add("contact-sound","BuiltinScriptContactSound",b=>
            [b.Rule("BuiltinScriptEnter",GraphNodeTypes.ContactEnter,[new(GraphNodeTypes.PlayMaterialAudio)])],binding:BindingMode.Contact);
        Add("contact-tint","BuiltinScriptContactTint",b=>
        {
            var active=b.Number("BuiltinScriptActiveColor",0xF5C25D,0,GraphNodeTypes.MaxSpriteTint);
            var rest=b.Number("BuiltinScriptRestColor",0xFFFFFF,0,GraphNodeTypes.MaxSpriteTint);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.ContactEnter,[new(GraphNodeTypes.SetTint,Operand:active)]),
                b.Rule("BuiltinScriptExit",GraphNodeTypes.ContactExit,[new(GraphNodeTypes.SetTint,Operand:rest)])];
        },binding:BindingMode.Contact);
        Add("contact-opacity","BuiltinScriptContactOpacity",b=>
        {
            var active=b.Number("BuiltinScriptActiveOpacity",55,0,100);var rest=b.Number("BuiltinScriptRestOpacity",100,0,100);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.ContactEnter,[new(GraphNodeTypes.SetOpacity,Operand:active)]),
                b.Rule("BuiltinScriptExit",GraphNodeTypes.ContactExit,[new(GraphNodeTypes.SetOpacity,Operand:rest)])];
        },binding:BindingMode.Contact);
        Add("sensor-visitor-opacity","BuiltinScriptSensorVisitorOpacity",b=>
        {
            var active=b.Number("BuiltinScriptActiveOpacity",35,0,100);var rest=b.Number("BuiltinScriptRestOpacity",100,0,100);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.SensorEnter,[new(GraphNodeTypes.SetOpacity,Operand:active)]),
                b.Rule("BuiltinScriptExit",GraphNodeTypes.SensorExit,[new(GraphNodeTypes.SetOpacity,Operand:rest)])];
        },binding:BindingMode.SensorVisitor);
        Add("sensor-zone-sound-once","BuiltinScriptSensorZoneSoundOnce",b=>
        {
            var used=b.Toggle("BuiltinScriptActivated",false);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.SensorEnter,
                [new(GraphNodeTypes.SetInt,1,Destination:used),new(GraphNodeTypes.PlayMaterialAudio)],
                condition:used,compare:GraphNodeTypes.BranchIntEq,threshold:0)];
        },binding:BindingMode.SensorZone);
        // Clip completion and animation markers are authored as exact symbolic slots, then rebound in the ordinary attachment review.
        Add("clip-hide","BuiltinScriptClipHide",b=>
            [b.Rule("BuiltinScriptClipFinished",GraphNodeTypes.AnimationCompleted,[new(GraphNodeTypes.SetVisible,Visible:false)])],
            GraphObjectScriptPackageFile.Components.Animation,binding:BindingMode.Clip);
        Add("clip-particles","BuiltinScriptClipParticles",b=>
        {
            var count=b.Number("BuiltinScriptBurstCount",Math.Min(16,GraphNodeTypes.MaxParticleBurst),1,GraphNodeTypes.MaxParticleBurst);
            return [b.Rule("BuiltinScriptClipFinished",GraphNodeTypes.AnimationCompleted,[new(GraphNodeTypes.ParticleBurst,Operand:count)])];
        },GraphObjectScriptPackageFile.Components.Animation|GraphObjectScriptPackageFile.Components.Particles,binding:BindingMode.Clip);
        Add("marker-sound","BuiltinScriptMarkerSound",b=>
            [b.Rule("BuiltinScriptMarkerReached",GraphNodeTypes.AnimationMarker,[new(GraphNodeTypes.PlayMaterialAudio)])],
            GraphObjectScriptPackageFile.Components.Animation,binding:BindingMode.Marker);
        Add("marker-particles","BuiltinScriptMarkerParticles",b=>
        {
            var count=b.Number("BuiltinScriptBurstCount",Math.Min(8,GraphNodeTypes.MaxParticleBurst),1,GraphNodeTypes.MaxParticleBurst);
            return [b.Rule("BuiltinScriptMarkerReached",GraphNodeTypes.AnimationMarker,[new(GraphNodeTypes.ParticleBurst,Operand:count)])];
        },GraphObjectScriptPackageFile.Components.Animation|GraphObjectScriptPackageFile.Components.Particles,binding:BindingMode.Marker);
        Add("marker-light","BuiltinScriptMarkerLight",b=>
        {
            var on=b.Toggle("BuiltinScriptLightState",false);var intensity=b.Number("BuiltinScriptActiveLight",100,0,100);
            return [b.Rule("BuiltinScriptMarkerReached",GraphNodeTypes.AnimationMarker,
                [new(GraphNodeTypes.SetInt,1,Destination:on),new(GraphNodeTypes.SetLightIntensity,Operand:intensity)],
                [new(GraphNodeTypes.SetInt,0,Destination:on),new(GraphNodeTypes.SetLightIntensity,0)],on,GraphNodeTypes.BranchIntEq,0)];
        },GraphObjectScriptPackageFile.Components.Animation|GraphObjectScriptPackageFile.Components.Light,binding:BindingMode.Marker);
        // Independent, author-configurable state and feedback behaviours; no scene or demo dependencies.
        Add("counter-keys","BuiltinScriptCounterKeys",b=>
        {
            var count=b.Number("BuiltinScriptCounterValue",0,0,100);var step=b.Number("BuiltinScriptCounterStep",1,1,100);
            return [b.Rule("BuiltinScriptIncrement",GraphNodeTypes.KeyDown,[ResourceStep(count,step,true)],inputKey:"K"),
                b.Rule("BuiltinScriptDecrement",GraphNodeTypes.KeyDown,[ResourceStep(count,step,false)],inputKey:"J"),
                b.Rule("BuiltinScriptResetCounter",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetInt,0,Destination:count)],inputKey:"R")];
        });
        Add("counter-visibility","BuiltinScriptCounterVisibility",b=>
        {
            var count=b.Number("BuiltinScriptCounterValue",0,0,100);var step=b.Number("BuiltinScriptCounterStep",1,1,100);
            var threshold=b.Number("BuiltinScriptThreshold",5,0,100);
            return [b.Rule("BuiltinScriptIncrement",GraphNodeTypes.KeyDown,[ResourceStep(count,step,true)],inputKey:"K"),
                b.Rule("BuiltinScriptDecrement",GraphNodeTypes.KeyDown,[ResourceStep(count,step,false)],inputKey:"J"),
                b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetVisible,Visible:true)],
                    [new(GraphNodeTypes.SetVisible,Visible:false)],count,GraphNodeTypes.BranchIntGt,
                    conditionOperand:threshold,watch:count)];
        });
        Add("resource-low-light","BuiltinScriptResourceLowLight",b=>
        {
            var resource=b.Number("BuiltinScriptResource",100,0,100);
            var drain=b.Number("BuiltinScriptDrainStep",4,1,100);var restore=b.Number("BuiltinScriptRestoreStep",20,1,100);
            var threshold=b.Number("BuiltinScriptThreshold",25,0,100);
            var normal=b.Number("BuiltinScriptRestLight",0,0,100);var alert=b.Number("BuiltinScriptActiveLight",100,0,100);
            return [b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[ResourceStep(resource,drain,false)]),
                b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[ResourceStep(resource,restore,true)]),
                b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetLightIntensity,Operand:normal)],
                    [new(GraphNodeTypes.SetLightIntensity,Operand:alert)],resource,GraphNodeTypes.BranchIntGt,
                    conditionOperand:threshold,watch:resource)];
        },GraphObjectScriptPackageFile.Components.Light);
        Add("timed-hide","BuiltinScriptTimedHide",b=>
        {
            var remaining=b.Number("BuiltinScriptRemaining",0,0,3600);var duration=b.Number("BuiltinScriptDuration",3,1,3600);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,
                [new(GraphNodeTypes.SetInt,Destination:remaining,Operand:duration),new(GraphNodeTypes.SetVisible,Visible:false)],
                condition:remaining,compare:GraphNodeTypes.BranchIntEq,threshold:0),
                b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[new(GraphNodeTypes.SubtractInt,1,Destination:remaining)],
                    condition:remaining,compare:GraphNodeTypes.BranchIntGt,threshold:0),
                b.Rule("BuiltinScriptExpired",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetVisible,Visible:true)],watch:remaining,watchDirection:-2)];
        });
        Add("held-sound","BuiltinScriptHeldSound",b=>
        {
            var held=b.Toggle("BuiltinScriptHeld",false);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetInt,1,Destination:held),new(GraphNodeTypes.PlayMaterialAudio)]),
                b.Rule("BuiltinScriptRelease",GraphNodeTypes.KeyUp,[new(GraphNodeTypes.SetInt,0,Destination:held)]),
                b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[new(GraphNodeTypes.PlayMaterialAudio)],condition:held,compare:GraphNodeTypes.BranchIntEq,threshold:1)];
        });
        Add("timed-burst","BuiltinScriptTimedBurst",b=>
        {
            var remaining=b.Number("BuiltinScriptRemaining",0,0,3600);var duration=b.Number("BuiltinScriptRepeats",3,1,3600);
            var count=b.Number("BuiltinScriptBurstCount",Math.Min(8,GraphNodeTypes.MaxParticleBurst),1,GraphNodeTypes.MaxParticleBurst);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,
                [new(GraphNodeTypes.SetInt,Destination:remaining,Operand:duration),new(GraphNodeTypes.ParticleBurst,Operand:count)],
                condition:remaining,compare:GraphNodeTypes.BranchIntEq,threshold:0),
                b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,
                    [new(GraphNodeTypes.SubtractInt,1,Destination:remaining),new(GraphNodeTypes.ParticleBurst,Operand:count)],
                    condition:remaining,compare:GraphNodeTypes.BranchIntGt,threshold:0)];
        },GraphObjectScriptPackageFile.Components.Particles);
        Add("key-tint-toggle","BuiltinScriptTintToggle",b=>
        {
            var on=b.Toggle("BuiltinScriptPhase",false);var active=b.Number("BuiltinScriptActiveColor",0x6CE3AD,0,GraphNodeTypes.MaxSpriteTint);
            var rest=b.Number("BuiltinScriptRestColor",0xFFFFFF,0,GraphNodeTypes.MaxSpriteTint);
            return [b.Rule("BuiltinScriptToggle",GraphNodeTypes.KeyDown,
                [new(GraphNodeTypes.SetInt,1,Destination:on),new(GraphNodeTypes.SetTint,Operand:active)],
                [new(GraphNodeTypes.SetInt,0,Destination:on),new(GraphNodeTypes.SetTint,Operand:rest)],on,GraphNodeTypes.BranchIntEq,0)];
        });
        Add("key-mirror-toggle","BuiltinScriptMirrorToggle",b=>
        {
            var on=b.Toggle("BuiltinScriptPhase",false);var active=b.Number("BuiltinScriptActiveMirror",1,0,3);
            var rest=b.Number("BuiltinScriptRestMirror",0,0,3);
            return [b.Rule("BuiltinScriptToggle",GraphNodeTypes.KeyDown,
                [new(GraphNodeTypes.SetInt,1,Destination:on),new(GraphNodeTypes.SetMirror,Operand:active)],
                [new(GraphNodeTypes.SetInt,0,Destination:on),new(GraphNodeTypes.SetMirror,Operand:rest)],on,GraphNodeTypes.BranchIntEq,0)];
        });
        Add("contact-impulse","BuiltinScriptContactImpulse",b=>
        {
            var x=b.Number("BuiltinScriptImpulseX",0,-1000,1000);var y=b.Number("BuiltinScriptImpulseY",-80,-1000,1000);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.ContactEnter,[new(GraphNodeTypes.ApplyImpulse2D,Operand:x,SecondaryOperand:y)])];
        },GraphObjectScriptPackageFile.Components.DynamicBody,binding:BindingMode.Contact);
        Add("contact-particles","BuiltinScriptContactParticles",b=>
        {
            var count=b.Number("BuiltinScriptBurstCount",Math.Min(16,GraphNodeTypes.MaxParticleBurst),1,GraphNodeTypes.MaxParticleBurst);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.ContactEnter,[new(GraphNodeTypes.ParticleBurst,Operand:count)])];
        },GraphObjectScriptPackageFile.Components.Particles,binding:BindingMode.Contact);
        Add("clip-sound","BuiltinScriptClipSound",b=>
            [b.Rule("BuiltinScriptClipFinished",GraphNodeTypes.AnimationCompleted,[new(GraphNodeTypes.PlayMaterialAudio)])],
            GraphObjectScriptPackageFile.Components.Animation,binding:BindingMode.Clip);
        Add("marker-tint","BuiltinScriptMarkerTint",b=>
        {
            var active=b.Number("BuiltinScriptActiveColor",0xF5C25D,0,GraphNodeTypes.MaxSpriteTint);
            return [b.Rule("BuiltinScriptMarkerReached",GraphNodeTypes.AnimationMarker,[new(GraphNodeTypes.SetTint,Operand:active)])];
        },GraphObjectScriptPackageFile.Components.Animation,binding:BindingMode.Marker);
        // Legacy player zones gate input and timers without binding arbitrary object names.
        // Entry and exit update a private flag; all effects remain ordinary editable rules.
        Add("area-key-sound","BuiltinScriptAreaKeySound",b=>
            InArea(b,GraphNodeTypes.KeyDown,[new(GraphNodeTypes.PlayMaterialAudio)]),trigger:true);
        Add("area-key-animation","BuiltinScriptAreaKeyAnimation",b=>
            InArea(b,GraphNodeTypes.KeyDown,[new(GraphNodeTypes.ControlAnimation,Text:"restart"),new(GraphNodeTypes.PlayMaterialAudio)]),
            GraphObjectScriptPackageFile.Components.Animation,trigger:true);
        Add("area-key-burst","BuiltinScriptAreaKeyBurst",b=>
        {
            var count=b.Number("BuiltinScriptBurstCount",Math.Min(16,GraphNodeTypes.MaxParticleBurst),1,GraphNodeTypes.MaxParticleBurst);
            return InArea(b,GraphNodeTypes.KeyDown,[new(GraphNodeTypes.ParticleBurst,Operand:count)]);
        },GraphObjectScriptPackageFile.Components.Particles,trigger:true);
        Add("area-key-light","BuiltinScriptAreaKeyLight",b=>
        {
            var active=b.Number("BuiltinScriptActiveLight",100,0,100);var resting=b.Number("BuiltinScriptRestLight",0,0,100);
            return InArea(b,GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetLightIntensity,Operand:active)],
                [new(GraphNodeTypes.SetLightIntensity,Operand:resting)]);
        },GraphObjectScriptPackageFile.Components.Light,trigger:true);
        Add("area-recharge","BuiltinScriptAreaRecharge",b=>
        {
            var resource=b.Number("BuiltinScriptResource",0,0,100);var step=b.Number("BuiltinScriptResourceStep",5,1,100);
            return InArea(b,GraphNodeTypes.Timer,[ResourceStep(resource,step,true)]);
        },trigger:true);
        Add("area-key-count","BuiltinScriptAreaKeyCount",b=>
        {
            var count=b.Number("BuiltinScriptCounterValue",0,0,100);var step=b.Number("BuiltinScriptCounterStep",1,1,100);
            return InArea(b,GraphNodeTypes.KeyDown,[ResourceStep(count,step,true)]);
        },trigger:true);
        Add("held-light","BuiltinScriptHeldLight",b=>
        {
            var active=b.Number("BuiltinScriptActiveLight",100,0,100);var resting=b.Number("BuiltinScriptRestLight",0,0,100);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetLightIntensity,Operand:active)]),
                b.Rule("BuiltinScriptRelease",GraphNodeTypes.KeyUp,[new(GraphNodeTypes.SetLightIntensity,Operand:resting)])];
        },GraphObjectScriptPackageFile.Components.Light);
        Add("held-color","BuiltinScriptHeldColor",b=>
        {
            var active=b.Number("BuiltinScriptActiveColor",0x6CE3AD,0,GraphNodeTypes.MaxSpriteTint);var resting=b.Number("BuiltinScriptRestColor",0xFFFFFF,0,GraphNodeTypes.MaxSpriteTint);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetTint,Operand:active)]),
                b.Rule("BuiltinScriptRelease",GraphNodeTypes.KeyUp,[new(GraphNodeTypes.SetTint,Operand:resting)])];
        });
        Add("movement-sound","BuiltinScriptMovementSound",b=>
        {
            var moving=b.Toggle("BuiltinScriptMoving",false);
            return [b.Rule("BuiltinScriptMovementStart",GraphNodeTypes.MovementStart,[new(GraphNodeTypes.SetInt,1,Destination:moving),new(GraphNodeTypes.PlayMaterialAudio)]),
                b.Rule("BuiltinScriptMovementStop",GraphNodeTypes.MovementStop,[new(GraphNodeTypes.SetInt,0,Destination:moving)]),
                b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[new(GraphNodeTypes.PlayMaterialAudio)],condition:moving,compare:GraphNodeTypes.BranchIntEq,threshold:1,ticks:30)];
        });
        Add("movement-burst","BuiltinScriptMovementBurst",b=>
        {
            var moving=b.Toggle("BuiltinScriptMoving",false);var count=b.Number("BuiltinScriptBurstCount",Math.Min(8,GraphNodeTypes.MaxParticleBurst),1,GraphNodeTypes.MaxParticleBurst);
            return [b.Rule("BuiltinScriptMovementStart",GraphNodeTypes.MovementStart,[new(GraphNodeTypes.SetInt,1,Destination:moving),new(GraphNodeTypes.ParticleBurst,Operand:count)]),
                b.Rule("BuiltinScriptMovementStop",GraphNodeTypes.MovementStop,[new(GraphNodeTypes.SetInt,0,Destination:moving)]),
                b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[new(GraphNodeTypes.ParticleBurst,Operand:count)],condition:moving,compare:GraphNodeTypes.BranchIntEq,threshold:1,ticks:15)];
        },GraphObjectScriptPackageFile.Components.Particles);
        Add("contact-light","BuiltinScriptContactLight",b=>
        {
            var active=b.Number("BuiltinScriptActiveLight",100,0,100);var resting=b.Number("BuiltinScriptRestLight",0,0,100);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.ContactEnter,[new(GraphNodeTypes.SetLightIntensity,Operand:active)]),
                b.Rule("BuiltinScriptExit",GraphNodeTypes.ContactExit,[new(GraphNodeTypes.SetLightIntensity,Operand:resting)])];
        },GraphObjectScriptPackageFile.Components.Light,binding:BindingMode.Contact);
        Add("clip-light-off","BuiltinScriptClipLightOff",b=>
        {
            var resting=b.Number("BuiltinScriptRestLight",0,0,100);
            return [b.Rule("BuiltinScriptClipFinished",GraphNodeTypes.AnimationCompleted,[new(GraphNodeTypes.SetLightIntensity,Operand:resting)])];
        },GraphObjectScriptPackageFile.Components.Animation|GraphObjectScriptPackageFile.Components.Light,binding:BindingMode.Clip);
        // Configurable scene reactions: distinct, exact owner/zone bindings with ordinary editable parameters.
        Add("area-color","BuiltinScriptAreaColor",b=>
        {
            var active=b.Number("BuiltinScriptActiveColor",0x6CE3AD,0,GraphNodeTypes.MaxSpriteTint);var rest=b.Number("BuiltinScriptRestColor",0xFFFFFF,0,GraphNodeTypes.MaxSpriteTint);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.TriggerEnter,[new(GraphNodeTypes.SetTint,Operand:active)]),
                b.Rule("BuiltinScriptExit",GraphNodeTypes.TriggerExit,[new(GraphNodeTypes.SetTint,Operand:rest)])];
        },trigger:true);
        Add("area-mirror","BuiltinScriptAreaMirror",b=>
        {
            var active=b.Number("BuiltinScriptActiveMirror",1,0,3);var rest=b.Number("BuiltinScriptRestMirror",0,0,3);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.TriggerEnter,[new(GraphNodeTypes.SetMirror,Operand:active)]),
                b.Rule("BuiltinScriptExit",GraphNodeTypes.TriggerExit,[new(GraphNodeTypes.SetMirror,Operand:rest)])];
        },trigger:true);
        Add("area-key-opacity","BuiltinScriptAreaKeyOpacity",b=>
        {
            var active=b.Number("BuiltinScriptActiveOpacity",40,0,100);var rest=b.Number("BuiltinScriptRestOpacity",100,0,100);
            return InArea(b,GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetOpacity,Operand:active)],
                [new(GraphNodeTypes.SetOpacity,Operand:rest)]);
        },trigger:true);
        Add("area-loop-particles","BuiltinScriptAreaLoopParticles",b=>
        {
            var count=b.Number("BuiltinScriptBurstCount",Math.Min(8,GraphNodeTypes.MaxParticleBurst),1,GraphNodeTypes.MaxParticleBurst);
            return InArea(b,GraphNodeTypes.Timer,[new(GraphNodeTypes.ParticleBurst,Operand:count)]);
        },GraphObjectScriptPackageFile.Components.Particles,trigger:true);
        Add("key-position-pair","BuiltinScriptKeyPositionPair",b=>
        {
            var ax=b.Number("BuiltinScriptPositionAX",-80,-10000,10000);var ay=b.Number("BuiltinScriptPositionAY",0,-10000,10000);
            var bx=b.Number("BuiltinScriptPositionBX",80,-10000,10000);var by=b.Number("BuiltinScriptPositionBY",0,-10000,10000);
            return [b.Rule("BuiltinScriptPositionFirst",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetPosition2D,Operand:ax,SecondaryOperand:ay)],inputKey:"K"),
                b.Rule("BuiltinScriptPositionSecond",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetPosition2D,Operand:bx,SecondaryOperand:by)],inputKey:"J")];
        },GraphObjectScriptPackageFile.Components.FreeTransform);
        Add("key-turn-step","BuiltinScriptKeyTurnStep",b=>
        {
            var step=b.Number("BuiltinScriptRotationStep",45,-360,360);
            return [b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.Rotate2D,Operand:step)])];
        },GraphObjectScriptPackageFile.Components.FreeTransform);
        Add("key-light-color","BuiltinScriptKeyLightColor",b=>
        {
            var on=b.Toggle("BuiltinScriptPhase",false);var active=b.Number("BuiltinScriptActiveColor",0xFF7040,0,GraphNodeTypes.MaxSpriteTint);
            var rest=b.Number("BuiltinScriptRestColor",0xFFE2AC,0,GraphNodeTypes.MaxSpriteTint);
            return [b.Rule("BuiltinScriptToggle",GraphNodeTypes.KeyDown,
                [new(GraphNodeTypes.SetInt,1,Destination:on),new(GraphNodeTypes.SetLightColor,Operand:active)],
                [new(GraphNodeTypes.SetInt,0,Destination:on),new(GraphNodeTypes.SetLightColor,Operand:rest)],on,GraphNodeTypes.BranchIntEq,0)];
        },GraphObjectScriptPackageFile.Components.Light);
        Add("key-light-radius","BuiltinScriptKeyLightRadius",b=>
        {
            var on=b.Toggle("BuiltinScriptPhase",false);var active=b.Number("BuiltinScriptActiveRadius",400,16,2000);
            var rest=b.Number("BuiltinScriptRestRadius",180,16,2000);
            return [b.Rule("BuiltinScriptToggle",GraphNodeTypes.KeyDown,
                [new(GraphNodeTypes.SetInt,1,Destination:on),new(GraphNodeTypes.SetLightRadius,Operand:active)],
                [new(GraphNodeTypes.SetInt,0,Destination:on),new(GraphNodeTypes.SetLightRadius,Operand:rest)],on,GraphNodeTypes.BranchIntEq,0)];
        },GraphObjectScriptPackageFile.Components.Light);
        Add("sensor-visitor-tint","BuiltinScriptSensorVisitorTint",b=>
        {
            var active=b.Number("BuiltinScriptActiveColor",0x8ADCF2,0,GraphNodeTypes.MaxSpriteTint);var rest=b.Number("BuiltinScriptRestColor",0xFFFFFF,0,GraphNodeTypes.MaxSpriteTint);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.SensorEnter,[new(GraphNodeTypes.SetTint,Operand:active)]),
                b.Rule("BuiltinScriptExit",GraphNodeTypes.SensorExit,[new(GraphNodeTypes.SetTint,Operand:rest)])];
        },binding:BindingMode.SensorVisitor);
        Add("contact-radius","BuiltinScriptContactRadius",b=>
        {
            var active=b.Number("BuiltinScriptActiveRadius",350,16,2000);var rest=b.Number("BuiltinScriptRestRadius",160,16,2000);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.ContactEnter,[new(GraphNodeTypes.SetLightRadius,Operand:active)]),
                b.Rule("BuiltinScriptExit",GraphNodeTypes.ContactExit,[new(GraphNodeTypes.SetLightRadius,Operand:rest)])];
        },GraphObjectScriptPackageFile.Components.Light,binding:BindingMode.Contact);
        Add("clip-show","BuiltinScriptClipShow",b=>
            [b.Rule("BuiltinScriptClipFinished",GraphNodeTypes.AnimationCompleted,[new(GraphNodeTypes.SetVisible,Visible:true)])],
            GraphObjectScriptPackageFile.Components.Animation,binding:BindingMode.Clip);
        Add("marker-opacity","BuiltinScriptMarkerOpacity",b=>
        {
            var opacity=b.Number("BuiltinScriptActiveOpacity",55,0,100);
            return [b.Rule("BuiltinScriptMarkerReached",GraphNodeTypes.AnimationMarker,[new(GraphNodeTypes.SetOpacity,Operand:opacity)])];
        },GraphObjectScriptPackageFile.Components.Animation,binding:BindingMode.Marker);
        // Parameter-driven behaviours are independent reusable adapters. They react only on actual changes,
        // never run implicitly when attached and never write their watched parameter.
        Add("parameter-visibility","BuiltinScriptParameterVisibility",b=>
        {
            var visible=b.Toggle("BuiltinScriptVisibleState",true);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetVisible,Visible:true)],
                [new(GraphNodeTypes.SetVisible,Visible:false)],condition:visible,compare:GraphNodeTypes.BranchIntEq,threshold:1,watch:visible)];
        });
        Add("parameter-opacity","BuiltinScriptParameterOpacity",b=>
        {
            var opacity=b.Number("BuiltinScriptActiveOpacity",100,0,100);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetOpacity,Operand:opacity)],watch:opacity)];
        });
        Add("parameter-color","BuiltinScriptParameterColor",b=>
        {
            var color=b.Number("BuiltinScriptActiveColor",0xFFFFFF,0,GraphNodeTypes.MaxSpriteTint);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetTint,Operand:color)],watch:color)];
        });
        Add("parameter-light","BuiltinScriptParameterLight",b=>
        {
            var intensity=b.Number("BuiltinScriptActiveLight",100,0,100);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetLightIntensity,Operand:intensity)],watch:intensity)];
        },GraphObjectScriptPackageFile.Components.Light);
        Add("counter-color","BuiltinScriptCounterColor",b=>
        {
            var count=b.Number("BuiltinScriptCounterValue",0,0,100);var step=b.Number("BuiltinScriptCounterStep",1,1,100);
            var threshold=b.Number("BuiltinScriptThreshold",5,0,100);
            var active=b.Number("BuiltinScriptActiveColor",0x6CE3AD,0,GraphNodeTypes.MaxSpriteTint);var rest=b.Number("BuiltinScriptRestColor",0xFFFFFF,0,GraphNodeTypes.MaxSpriteTint);
            return [b.Rule("BuiltinScriptIncrement",GraphNodeTypes.KeyDown,[ResourceStep(count,step,true)],inputKey:"K"),
                b.Rule("BuiltinScriptDecrement",GraphNodeTypes.KeyDown,[ResourceStep(count,step,false)],inputKey:"J"),
                b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetTint,Operand:active)],
                    [new(GraphNodeTypes.SetTint,Operand:rest)],condition:count,compare:GraphNodeTypes.BranchIntGe,conditionOperand:threshold,watch:count)];
        });
        Add("resource-empty-sound","BuiltinScriptResourceEmptySound",b=>
        {
            var resource=b.Number("BuiltinScriptResource",100,0,100);var drain=b.Number("BuiltinScriptDrainStep",4,1,100);
            var restore=b.Number("BuiltinScriptRestoreStep",20,1,100);
            return [b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[ResourceStep(resource,drain,false)]),
                b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[ResourceStep(resource,restore,true)]),
                b.Rule("BuiltinScriptExpired",GraphNodeTypes.Timer,[new(GraphNodeTypes.PlayMaterialAudio)],watch:resource,watchDirection:-2)];
        });
        Add("contact-counter","BuiltinScriptContactCounter",b=>
        {
            var count=b.Number("BuiltinScriptCounterValue",0,0,100);var step=b.Number("BuiltinScriptCounterStep",1,1,100);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.ContactEnter,[ResourceStep(count,step,true)]),
                b.Rule("BuiltinScriptResetCounter",GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetInt,0,Destination:count)],inputKey:"R")];
        },binding:BindingMode.Contact);
        Add("area-resource-drain","BuiltinScriptAreaResourceDrain",b=>
        {
            var resource=b.Number("BuiltinScriptResource",100,0,100);var step=b.Number("BuiltinScriptResourceStep",5,1,100);
            return InArea(b,GraphNodeTypes.Timer,[ResourceStep(resource,step,false)]);
        },trigger:true);
        Add("movement-opacity","BuiltinScriptMovementOpacity",b=>
        {
            var active=b.Number("BuiltinScriptActiveOpacity",65,0,100);var rest=b.Number("BuiltinScriptRestOpacity",100,0,100);
            return [b.Rule("BuiltinScriptMovementStart",GraphNodeTypes.MovementStart,[new(GraphNodeTypes.SetOpacity,Operand:active)]),
                b.Rule("BuiltinScriptMovementStop",GraphNodeTypes.MovementStop,[new(GraphNodeTypes.SetOpacity,Operand:rest)])];
        });
        Add("sensor-zone-light","BuiltinScriptSensorZoneLight",b=>
        {
            var active=b.Number("BuiltinScriptActiveLight",100,0,100);var rest=b.Number("BuiltinScriptRestLight",0,0,100);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.SensorEnter,[new(GraphNodeTypes.SetLightIntensity,Operand:active)]),
                b.Rule("BuiltinScriptExit",GraphNodeTypes.SensorExit,[new(GraphNodeTypes.SetLightIntensity,Operand:rest)])];
        },GraphObjectScriptPackageFile.Components.Light,binding:BindingMode.SensorZone);
        // Status-driven visual adapters remain ordinary object-local rules, independent of HUD artwork.
        Add("parameter-mirror","BuiltinScriptParameterMirror",b=>
        {
            var mirror=b.Number("BuiltinScriptActiveMirror",0,0,3);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetMirror,Operand:mirror)],watch:mirror)];
        });
        Add("parameter-scale","BuiltinScriptParameterScale",b=>
        {
            var scale=b.Number("BuiltinScriptActiveScale",100,1,1000);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetScale2D,Operand:scale,SecondaryOperand:scale)],watch:scale)];
        },GraphObjectScriptPackageFile.Components.FreeTransform);
        Add("parameter-light-radius","BuiltinScriptParameterLightRadius",b=>
        {
            var radius=b.Number("BuiltinScriptActiveRadius",180,16,2000);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetLightRadius,Operand:radius)],watch:radius)];
        },GraphObjectScriptPackageFile.Components.Light);
        Add("parameter-light-color","BuiltinScriptParameterLightColor",b=>
        {
            var color=b.Number("BuiltinScriptActiveColor",0xFFE2AC,0,GraphNodeTypes.MaxSpriteTint);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetLightColor,Operand:color)],watch:color)];
        },GraphObjectScriptPackageFile.Components.Light);
        Add("parameter-animation","BuiltinScriptParameterAnimation",b=>
        {
            var running=b.Toggle("BuiltinScriptAnimationRunning",true);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.ControlAnimation,Text:"resume")],
                [new(GraphNodeTypes.ControlAnimation,Text:"pause")],running,GraphNodeTypes.BranchIntEq,1,watch:running)];
        },GraphObjectScriptPackageFile.Components.Animation);
        Add("resource-low-opacity","BuiltinScriptResourceLowOpacity",b=>
        {
            var resource=b.Number("BuiltinScriptResource",100,0,100);var drain=b.Number("BuiltinScriptDrainStep",4,1,100);
            var restore=b.Number("BuiltinScriptRestoreStep",20,1,100);var threshold=b.Number("BuiltinScriptThreshold",25,0,100);
            var low=b.Number("BuiltinScriptActiveOpacity",40,0,100);var normal=b.Number("BuiltinScriptRestOpacity",100,0,100);
            return [b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[ResourceStep(resource,drain,false)]),
                b.Rule("BuiltinScriptPress",GraphNodeTypes.KeyDown,[ResourceStep(resource,restore,true)]),
                b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetOpacity,Operand:normal)],
                    [new(GraphNodeTypes.SetOpacity,Operand:low)],resource,GraphNodeTypes.BranchIntGt,conditionOperand:threshold,watch:resource)];
        });
        Add("counter-particles","BuiltinScriptCounterParticles",b=>
        {
            var count=b.Number("BuiltinScriptCounterValue",0,0,100);var step=b.Number("BuiltinScriptCounterStep",1,1,100);
            var threshold=b.Number("BuiltinScriptThreshold",5,0,100);
            var burst=b.Number("BuiltinScriptBurstCount",Math.Min(16,GraphNodeTypes.MaxParticleBurst),1,GraphNodeTypes.MaxParticleBurst);
            return [b.Rule("BuiltinScriptIncrement",GraphNodeTypes.KeyDown,[ResourceStep(count,step,true)],inputKey:"K"),
                b.Rule("BuiltinScriptDecrement",GraphNodeTypes.KeyDown,[ResourceStep(count,step,false)],inputKey:"J"),
                b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.ParticleBurst,Operand:burst)],
                    condition:count,compare:GraphNodeTypes.BranchIntGe,conditionOperand:threshold,watch:count)];
        },GraphObjectScriptPackageFile.Components.Particles);
        Add("area-key-tint","BuiltinScriptAreaKeyTint",b=>
        {
            var color=b.Number("BuiltinScriptActiveColor",0x6CE3AD,0,GraphNodeTypes.MaxSpriteTint);
            return InArea(b,GraphNodeTypes.KeyDown,[new(GraphNodeTypes.SetTint,Operand:color)]);
        },trigger:true);
        Add("contact-visibility","BuiltinScriptContactVisibility",b=>
            [b.Rule("BuiltinScriptEnter",GraphNodeTypes.ContactEnter,[new(GraphNodeTypes.SetVisible,Visible:true)]),
             b.Rule("BuiltinScriptExit",GraphNodeTypes.ContactExit,[new(GraphNodeTypes.SetVisible,Visible:false)])],binding:BindingMode.Contact);
        Add("sensor-zone-opacity","BuiltinScriptSensorZoneOpacity",b=>
        {
            var active=b.Number("BuiltinScriptActiveOpacity",45,0,100);var rest=b.Number("BuiltinScriptRestOpacity",100,0,100);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.SensorEnter,[new(GraphNodeTypes.SetOpacity,Operand:active)]),
                b.Rule("BuiltinScriptExit",GraphNodeTypes.SensorExit,[new(GraphNodeTypes.SetOpacity,Operand:rest)])];
        },binding:BindingMode.SensorZone);
        // A separate command number commits paired coordinates atomically. Updating X/Y alone never invokes an action.
        Add("parameter-position","BuiltinScriptParameterPosition",b=>
        {
            var x=b.Number("BuiltinScriptPositionX",0,-10000,10000);var y=b.Number("BuiltinScriptPositionY",0,-10000,10000);
            var apply=b.Number("BuiltinScriptApplyNumber",0,0,1000000);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetPosition2D,Operand:x,SecondaryOperand:y)],watch:apply)];
        },GraphObjectScriptPackageFile.Components.FreeTransform);
        Add("parameter-translate","BuiltinScriptParameterTranslate",b=>
        {
            var x=b.Number("BuiltinScriptDeltaX",10,-10000,10000);var y=b.Number("BuiltinScriptDeltaY",0,-10000,10000);
            var apply=b.Number("BuiltinScriptApplyNumber",0,0,1000000);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.Translate2D,Operand:x,SecondaryOperand:y)],watch:apply)];
        },GraphObjectScriptPackageFile.Components.FreeTransform);
        Add("parameter-rotation","BuiltinScriptParameterRotation",b=>
        {
            var angle=b.Number("BuiltinScriptAbsoluteAngle",0,-360,360);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetRotation2D,Operand:angle)],watch:angle)];
        },GraphObjectScriptPackageFile.Components.FreeTransform);
        Add("parameter-velocity","BuiltinScriptParameterVelocity",b=>
        {
            var x=b.Number("BuiltinScriptVelocityX",0,-GraphNodeTypes.MaxVelocityTenths,GraphNodeTypes.MaxVelocityTenths);
            var y=b.Number("BuiltinScriptVelocityY",0,-GraphNodeTypes.MaxVelocityTenths,GraphNodeTypes.MaxVelocityTenths);
            var apply=b.Number("BuiltinScriptApplyNumber",0,0,1000000);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetVelocity2D,Operand:x,SecondaryOperand:y)],watch:apply)];
        },GraphObjectScriptPackageFile.Components.DynamicBody);
        Add("parameter-angular-speed","BuiltinScriptParameterAngularSpeed",b=>
        {
            var speed=b.Number("BuiltinScriptAngularSpeed",0,-1000,1000);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetAngularVelocity2D,Operand:speed)],watch:speed)];
        },GraphObjectScriptPackageFile.Components.AngularBody);
        Add("parameter-light-cone","BuiltinScriptParameterLightCone",b=>
        {
            var angle=b.Number("BuiltinScriptLightConeAngle",90,10,360);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.SetLightCone,Operand:angle)],watch:angle)];
        },GraphObjectScriptPackageFile.Components.Light);
        // Repeated one-shot effects require a changed request number, not an always-true condition.
        Add("parameter-particle-burst","BuiltinScriptParameterParticleBurst",b=>
        {
            var count=b.Number("BuiltinScriptBurstCount",Math.Min(16,GraphNodeTypes.MaxParticleBurst),1,GraphNodeTypes.MaxParticleBurst);
            var apply=b.Number("BuiltinScriptApplyNumber",0,0,1000000);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.ParticleBurst,Operand:count)],watch:apply)];
        },GraphObjectScriptPackageFile.Components.Particles);
        Add("parameter-material-sound","BuiltinScriptParameterMaterialSound",b=>
        {
            var apply=b.Number("BuiltinScriptApplyNumber",0,0,1000000);
            return [b.Rule("BuiltinScriptChanged",GraphNodeTypes.Timer,[new(GraphNodeTypes.PlayMaterialAudio)],watch:apply)];
        });
        Add("parameter-particle-loop","BuiltinScriptParameterParticleLoop",b=>
        {
            var enabled=b.Toggle("BuiltinScriptParticleState",false);
            var count=b.Number("BuiltinScriptBurstCount",Math.Min(8,GraphNodeTypes.MaxParticleBurst),1,GraphNodeTypes.MaxParticleBurst);
            return [b.Rule("BuiltinScriptTick",GraphNodeTypes.Timer,[new(GraphNodeTypes.ParticleBurst,Operand:count)],
                condition:enabled,compare:GraphNodeTypes.BranchIntEq,threshold:1,ticks:15)];
        },GraphObjectScriptPackageFile.Components.Particles);
        Add("contact-mirror","BuiltinScriptContactMirror",b=>
        {
            var active=b.Number("BuiltinScriptActiveMirror",1,0,3);var rest=b.Number("BuiltinScriptRestMirror",0,0,3);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.ContactEnter,[new(GraphNodeTypes.SetMirror,Operand:active)]),
                b.Rule("BuiltinScriptExit",GraphNodeTypes.ContactExit,[new(GraphNodeTypes.SetMirror,Operand:rest)])];
        },binding:BindingMode.Contact);
        Add("sensor-visitor-light","BuiltinScriptSensorVisitorLight",b=>
        {
            var active=b.Number("BuiltinScriptActiveLight",100,0,100);var rest=b.Number("BuiltinScriptRestLight",0,0,100);
            return [b.Rule("BuiltinScriptEnter",GraphNodeTypes.SensorEnter,[new(GraphNodeTypes.SetLightIntensity,Operand:active)]),
                b.Rule("BuiltinScriptExit",GraphNodeTypes.SensorExit,[new(GraphNodeTypes.SetLightIntensity,Operand:rest)])];
        },GraphObjectScriptPackageFile.Components.Light,binding:BindingMode.SensorVisitor);
        Add("clip-opacity","BuiltinScriptClipOpacity",b=>
        {
            var opacity=b.Number("BuiltinScriptResultOpacity",40,0,100);
            return [b.Rule("BuiltinScriptClipFinished",GraphNodeTypes.AnimationCompleted,[new(GraphNodeTypes.SetOpacity,Operand:opacity)])];
        },GraphObjectScriptPackageFile.Components.Animation,binding:BindingMode.Clip);
        return entries.ToArray();
    }
}
