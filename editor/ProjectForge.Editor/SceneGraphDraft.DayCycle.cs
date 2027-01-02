using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Four independently timed phases in ordinary fixed-tick graph execution.
    /// The optional seconds key mirrors the whole-second countdown; legacy mode restarts it on admission/retry.</summary>
    internal Guid InsertDayCycle(DayCyclePlan plan)
    {
        var options=plan.Settings;
        if(!options.IsValid||ScenePrimitives3D.Read(plan.Scene).Length!=0||!options.Lights.All(_sceneLights.Contains)||
            DayCycleSettings.ConflictingGraph(Document,options.PhaseKey,options.Lights,options.RemainingKey)||!_hudTexts.Contains(plan.Caption)||
            !SceneHud.Read(plan.Scene).Texts.Any(t=>t.Id==plan.Caption&&t.Screen==DayCycleAuthoring.Screen&&t.Binding is null&&!t.HiddenAtStart)||
            Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&ReadId(n,"element_id")==plan.Caption))
            throw DayCycleAuthoring.Unavailable();
        var next=CreateIsolatedDraft();double row=Math.Max(50,Document.Nodes.Select(n=>n.Position.Y).DefaultIfEmpty(0).Max()+360);
        Guid Local(string root,int initial)
        {
            string name=root;for(int i=2;next.Document.Variables.Any(v=>v.Name.Equals(name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
            return next.AddVariable(name,initial);
        }
        Guid previousPhase=Local("Day phase applied",-1),remaining=Local("Day phase seconds",0);
        Guid admitted=options.RemainingKey is null?Guid.Empty:Local("Day timer initialized",0);
        Guid Node(string type,int col,string text="",Guid? id=null,int value=0,string? operation=null,Guid? operand=null,bool repeat=false)
        {
            if(row>99500)throw DayCycleAuthoring.Unavailable();
            Guid n=next.AddNode(type,40+col*290,row,type==GraphNodeTypes.CallFunction?id:null);
            if(type!=GraphNodeTypes.End&&type!=GraphNodeTypes.CallFunction&&type!=GraphNodeTypes.Start)
                next.SetProperties(n,text,id,value,sessionOperation:operation,operandVariable:operand,repeat:repeat);
            return n;
        }
        Guid Shared(string type,string key,string op,int amount,int col,Guid? operand=null)=>Node(type,col,key,value:amount,operation:op,operand:operand);
        Guid Phase(int index,int col)=>Shared(GraphNodeTypes.BranchSessionInt,options.PhaseKey,"eq",index,col);
        Guid Set(Guid id,int value,int col)=>Node(GraphNodeTypes.SetInt,col,id:id,value:value);
        Guid Is(Guid id,int value,int col)=>Node(GraphNodeTypes.BranchIntEq,col,id:id,value:value);
        Guid Positive(Guid id,int col)=>Node(GraphNodeTypes.BranchIntGt,col,id:id,value:0);
        Guid Call(Guid fn,int col)=>Node(GraphNodeTypes.CallFunction,col,id:fn);
        Guid Ambient(int value,int col)=>Node(GraphNodeTypes.SetAmbientLight,col,value:value);
        Guid Light(Guid id,int value,int col)=>Node(GraphNodeTypes.SetLightIntensity,col,id:id,value:value);
        Guid Caption(int phase,int col)=>Node(GraphNodeTypes.SetHudText,col,DayCycleAuthoring.Caption(phase),plan.Caption);
        void Link(Guid from,string port,Guid to)=>next.Connect(from,port,to);
        void Chain(params Guid[] ids){for(int i=1;i<ids.Length;i++)Link(ids[i-1],"out",ids[i]);}
        string root=DayCycleAuthoring.L("Применить фазу суток","Apply day phase"),name=root;
        for(int i=2;next.LocalFunctions().Any(f=>f.Name.Equals(name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
        Guid entry=next.AddFunction(name,40,row,options.RemainingKey is null?3400:6000);
        Guid function=next.LocalFunctions().Single(f=>f.EntryNodeId==entry).Id;
        Guid result=next.Document.Connections.Single(e=>e.FromNodeId==entry&&e.FromPortId=="out").ToNodeId;
        Guid prior=entry;string port="out";
        for(int index=0;index<4;index++)
        {
            var phase=options.Phases[index];
            Guid match=Phase(index,1);Link(prior,port,match);prior=match;port="false";
            // Avoid restarting the countdown when the timer's own phase write is observed on the next tick.
            Guid same=Is(previousPhase,index,2);Link(match,"true",same);Link(same,"true",result);
            Guid mark=Set(previousPhase,index,3);Link(same,"false",mark);
            Guid timer,ambient;
            if(options.RemainingKey is not null){row+=160;timer=Set(remaining,phase.DurationSeconds,4);row-=160;ambient=Ambient(phase.AmbientPercent,10);}
            else {timer=Set(remaining,phase.DurationSeconds,4);ambient=Ambient(phase.AmbientPercent,5);}
            if(options.RemainingKey is string seconds)
            {
                // A valid persisted remainder is consumed only on first admission. Later phase
                // changes always start the full new phase, even after an unknown phase.
                Guid first=Is(admitted,0,4),initialize=Set(admitted,1,5);
                Guid atLeast=Shared(GraphNodeTypes.BranchSessionInt,seconds,"ge",1,6);
                Guid atMost=Shared(GraphNodeTypes.BranchSessionInt,seconds,"le",phase.DurationSeconds,7);
                Guid load=Node(GraphNodeTypes.LoadSessionInt,8,seconds,remaining);
                row+=160;Guid write=Shared(GraphNodeTypes.CommandSessionInt,seconds,"set",phase.DurationSeconds,5);row-=160;
                Chain(mark,first);Link(first,"true",initialize);Chain(initialize,atLeast);
                Link(first,"false",timer);Link(atLeast,"false",timer);Link(atLeast,"true",atMost);
                Link(atMost,"false",timer);Link(atMost,"true",load);Chain(load,ambient);
                Chain(timer,write,ambient);
            }
            else Chain(mark,timer,ambient);
            Guid tail=ambient;int col=options.RemainingKey is null?6:11;
            foreach(Guid id in options.Lights){Guid light=Light(id,phase.LightPercent,col++);Chain(tail,light);tail=light;}
            Chain(tail,Caption(index,col),result);row+=options.RemainingKey is null?260:420;
        }
        // Unknown persistence is never rewritten or treated as a valid day phase. Restore authored lighting.
        Guid unknown=Node(GraphNodeTypes.LoadSessionInt,3,options.PhaseKey,previousPhase);
        Link(prior,port,unknown);
        Guid stopped=Set(remaining,0,4),restore=Ambient(SceneLighting2D.Ambient(plan.Scene),5);
        if(options.RemainingKey is not null)Chain(unknown,Set(admitted,1,4),stopped,restore);
        else Chain(unknown,stopped,restore);
        Guid restoreTail=restore;int restoreCol=6;
        foreach(Guid id in options.Lights)
        {
            var light=SceneLighting2D.Read(plan.Scene.Entities.Single(e=>e.Id==id))??throw DayCycleAuthoring.Unavailable();
            Guid n=Light(id,light.Intensity,restoreCol++);Chain(restoreTail,n);restoreTail=n;
        }
        Chain(restoreTail,Caption(-1,restoreCol),result);row+=260;

        var existing=next.Document.Nodes.SingleOrDefault(n=>n.NodeTypeId==GraphNodeTypes.Start);
        Guid start=existing?.Id??Node(GraphNodeTypes.Start,0);
        Guid continuation=next.Document.Connections.SingleOrDefault(e=>e.FromNodeId==start&&e.FromPortId=="out")?.ToNodeId
            ??(existing is null?Node(GraphNodeTypes.End,6):throw DayCycleAuthoring.Unavailable());
        Chain(start,Call(function,2),continuation);row+=260;
        Guid end=Node(GraphNodeTypes.End,12);row+=260;
        // The global observer is read-only for the watched key. External changes converge on the same phase application.
        Guid watch=Node(GraphNodeTypes.SessionIntChanged,0,options.PhaseKey,operation:"0");
        Chain(watch,Call(function,2),end);row+=260;
        // One normal sixty-tick timer, not four differently aligned repeating timers.
        Guid tick=Node(GraphNodeTypes.Timer,0,value:60,repeat:true);
        Guid current=Shared(GraphNodeTypes.BranchSessionInt,options.PhaseKey,"eq",0,1,previousPhase);
        Chain(tick,current);Guid reconcile=Call(function,2);Link(current,"false",reconcile);Chain(reconcile,end);
        Guid running=Positive(remaining,2);Link(current,"true",running);Link(running,"false",end);
        Guid subtract=Node(GraphNodeTypes.SubtractInt,3,id:remaining,value:1);Link(running,"true",subtract);
        Guid expired=Is(remaining,0,4);Chain(subtract,expired);
        if(options.RemainingKey is string savedSeconds)
        {
            Guid persist=Shared(GraphNodeTypes.CommandSessionInt,savedSeconds,"set",0,5,remaining);
            Link(expired,"false",persist);Chain(persist,end);
        }
        else Link(expired,"false",end);
        prior=expired;port="true";row+=260;
        for(int index=0;index<4;index++)
        {
            Guid match=Phase(index,1);Link(prior,port,match);prior=match;port="false";
            Guid advance=Shared(GraphNodeTypes.CommandSessionInt,options.PhaseKey,"set",(index+1)%4,2);
            Link(match,"true",advance);Chain(advance,Call(function,3),end);row+=260;
        }
        Link(prior,port,end);
        _=next.Compile();DayCycleAuthoring.RequireActions(next.Document,plan);
        Change(next.Document);return entry;
    }
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>Apply all reviewed phase literals in one Undo, checking the generated shape again after compilation.</summary>
    internal void UpdateDayCycle(ForgeSceneManifest scene,DayCycleEditShape shape,DayCycleSettings values)
    {
        if(!ReferenceEquals(shape.Source,Document)||!shape.Accepts(values)||DayCycleEdit.Recognize(scene,Document) is not {} actual||actual.Entry!=shape.Entry)
            throw DayCycleAuthoring.Unavailable();
        var next=CreateIsolatedDraft();var nodes=Document.Nodes.ToDictionary(n=>n.Id);
        for(int i=0;i<4;i++)
        {
            var ids=actual.Fields[i];var phase=values.Phases[i];
            foreach(Guid id in ids.Duration)
            {
                var node=nodes[id];
                if(node.NodeTypeId==GraphNodeTypes.SetInt)next.SetProperties(id,"",ReadId(node,"variable_id"),phase.DurationSeconds);
                else next.SetProperties(id,actual.Initial.RemainingKey!,null,phase.DurationSeconds,sessionOperation:ReadValue(node,"operation"));
            }
            next.SetProperties(ids.Ambient,"",null,phase.AmbientPercent);
            foreach(Guid id in ids.Lights)next.SetProperties(id,"",ReadId(nodes[id],"entity_id"),phase.LightPercent);
        }
        _=next.Compile();
        if(DayCycleEdit.Recognize(scene,next.Document) is not {} updated||updated.Entry!=actual.Entry||
            !updated.Initial.Phases.SequenceEqual(values.Phases))throw DayCycleAuthoring.Unavailable();
        Change(next.Document);
    }
}
