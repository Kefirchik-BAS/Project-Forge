using System.Security.Cryptography;
using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Portable, configurable object behaviours ready to attach without creating a source file or a demo scene.</summary>
internal static class BuiltInObjectScriptCatalog
{
    private static string T(string key)=>EditorLocalization.Get(key);
    private sealed class Builder
    {
        internal readonly Guid Owner=Guid.NewGuid();
        internal readonly SceneGraphDraft Draft;
        internal Builder(string title,GraphObjectScriptPackageFile.Components components,bool trigger)
        {
            HashSet<Guid> If(GraphObjectScriptPackageFile.Components flag)=>components.HasFlag(flag) ? [Owner] : [];
            Draft=SceneGraphDraft.Create(title,trigger ? [Owner] : [],sceneEntities:[Owner],sceneTargets:[Owner],
                sceneAnimations:If(GraphObjectScriptPackageFile.Components.Animation),
                dynamicBodies:If(GraphObjectScriptPackageFile.Components.DynamicBody),angularBodies:If(GraphObjectScriptPackageFile.Components.AngularBody),
                transformTargets:If(GraphObjectScriptPackageFile.Components.FreeTransform),sceneLights:If(GraphObjectScriptPackageFile.Components.Light),
                sceneEmitters:If(GraphObjectScriptPackageFile.Components.Particles));
        }
        internal Guid Number(string key,int value,int minimum,int maximum)=>
            Draft.SaveObjectParameter(Owner,"",T(key),value,minimum:minimum,maximum:maximum);
        internal Guid Toggle(string key,bool value)=>
            Draft.SaveObjectParameter(Owner,"",T(key),value?1:0,toggle:true);
        internal Guid Rule(string key,string type,SceneGraphDraft.RuleAction[] actions,
            SceneGraphDraft.RuleAction[]? otherwise=null,Guid? condition=null,string compare="",int threshold=0,int ticks=60)=>
            Draft.CreateObjectRule(Owner,T(key),type,"K",actions,otherwise??[],condition,compare,threshold,timerTicks:ticks);
    }

    /// <summary>Reuse the bounded inventory arithmetic; parameter limits alone only validate authoring defaults.</summary>
    private static SceneGraphDraft.RuleAction ResourceStep(Guid resource,Guid step,bool restore)
    {
        var catalog=GraphFunctionRecipeCatalog.CreateGameplay();
        var function=new SceneGraphDraft(catalog,[]).LocalFunctions().Single(f=>
            f.Name==T(restore?"GraphRecipeCollect":"GraphRecipeLoss"));
        var package=GraphFunctionPackage.Capture(catalog,function.Id);
        var inputs=new Dictionary<Guid,JsonElement>{
            [function.Inputs[0].Id]=JsonSerializer.SerializeToElement(resource),
            [function.Inputs[1].Id]=JsonSerializer.SerializeToElement(step)};
        if(restore)inputs[function.Inputs[2].Id]=JsonSerializer.SerializeToElement(100);
        var bindings=new ReadyFunctionBindings(inputs,new Dictionary<Guid,Guid>{[function.Outputs[0].Id]=resource},
            new Dictionary<Guid,string>());
        return new(GraphNodeTypes.CallFunction,Ready:package,Bindings:bindings);
    }

    /// <summary>All packages pass the same export, detached closure validation and serialized digest path as local scripts.</summary>
    internal static ProjectObjectScriptLibrary.Entry[] Create()
    {
        var entries=new List<ProjectObjectScriptLibrary.Entry>();
        void Add(string id,string title,Func<Builder,Guid[]> create,
            GraphObjectScriptPackageFile.Components components=GraphObjectScriptPackageFile.Components.None,bool trigger=false)
        {
            var builder=new Builder(T(title),components,trigger);
            var events=create(builder);
            var package=builder.Draft.ExportObjectScript(events[0],builder.Owner,T(title),events.Skip(1).ToArray());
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
        return entries.ToArray();
    }
}
