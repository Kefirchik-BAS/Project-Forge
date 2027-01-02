using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One of four fixed day phases; point-light intensity applies to every explicitly selected light.</summary>
internal sealed record DayCyclePhase(int AmbientPercent,int DurationSeconds,int LightPercent)
{
    internal bool IsValid=>AmbientPercent is >=0 and <=100&&DurationSeconds is >=1 and <=3600&&LightPercent is >=0 and <=100;
}
internal sealed record DayCycleSettings(string PhaseKey,DayCyclePhase[] Phases,Guid[] Lights,string? RemainingKey=null)
{
    internal bool IsValid=>GraphNodeTypes.IsSessionWatchKey(PhaseKey)&&
        (RemainingKey is null||GraphNodeTypes.IsSessionWatchKey(RemainingKey)&&RemainingKey!=PhaseKey)&&Phases is {Length:4}&&Phases.All(p=>p is {IsValid:true})&&
        Lights is {Length:<=4}&&Lights.All(id=>id!=Guid.Empty)&&Lights.Distinct().Count()==Lights.Length;
    internal static bool ConflictingGraph(GraphDocument? source,string key,IReadOnlyCollection<Guid> lights,string? remainingKey=null)=>source?.Nodes.Any(n=>
        n.NodeTypeId==GraphNodeTypes.SetAmbientLight||
        n.NodeTypeId==GraphNodeTypes.SetLightIntensity&&SceneGraphDraft.ReadId(n,"entity_id") is Guid id&&lights.Contains(id)||
        (n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)&&(SceneGraphDraft.ReadValue(n,"key")==key||remainingKey is not null&&SceneGraphDraft.ReadValue(n,"key")==remainingKey))==true;
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument? source,ProjectSharedKeyReport report)
    {
        if(!IsValid||report.Incomplete||ScenePrimitives3D.Read(scene).Length!=0||
            !Lights.All(ProjectService.GraphLights(scene).Contains)||ConflictingGraph(source,PhaseKey,Lights,RemainingKey))return false;
        var phase=report.Rows.SingleOrDefault(r=>r.Key==PhaseKey);
        bool Free(ProjectSharedKeyRow? row)=>row is null||row.ItemName is null&&row.References.All(r=>r.Usage.GraphWrites==0&&r.Usage.BehaviourWrites==0);
        if(!Free(phase)||phase?.InitialValue is int seededPhase&&(seededPhase<0||seededPhase>3))return false;
        if(RemainingKey is not string seconds)return true;
        var remaining=report.Rows.SingleOrDefault(r=>r.Key==seconds);
        int duration=Phases[phase?.InitialValue??0].DurationSeconds;
        return Free(remaining)&&(remaining?.InitialValue is not int secondsSeed||secondsSeed==0||secondsSeed>=1&&secondsSeed<=duration)&&
            report.Rows.Select(r=>r.Key).Union([PhaseKey,seconds],StringComparer.Ordinal).Count()<=GraphSessionState.MaxKeys;
    }
}
internal sealed record DayCyclePlan(ForgeSceneManifest Scene,DayCycleSettings Settings,Guid Caption);

internal static class DayCycleAuthoring
{
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry);
    internal static string L(string ru,string en)=>ProjectItems.L(ru,en);
    internal static string Screen=>"Day cycle";
    internal static string PhaseName(int phase)=>phase switch
    {
        0=>L("Утро","Morning"),1=>L("День","Day"),2=>L("Вечер","Evening"),3=>L("Ночь","Night"),
        _=>L("Неизвестная фаза · цикл остановлен","Unknown phase · cycle paused")
    };
    internal static string Caption(int phase)=>L("Время суток: ","Time of day: ")+PhaseName(phase);
    internal static InvalidOperationException Unavailable()=>new(L("Цикл суток недоступен: нужен свободный общий ключ, 4 корректные фазы и незанятые световые параметры 2D.",
        "Day cycle unavailable: use a free shared key, four valid phases and unclaimed 2D lighting parameters."));

    internal static DayCyclePlan Create(ForgeSceneManifest scene,DayCycleSettings settings)
    {
        if(!settings.IsValid||ScenePrimitives3D.Read(scene).Length!=0||!settings.Lights.All(ProjectService.GraphLights(scene).Contains))
            throw Unavailable();
        var hud=SceneHud.Read(scene);
        if(hud.Texts.Length>=HudLayout.MaxTexts||SceneHud.Elements(scene).Any(e=>e.Screen==Screen))throw Unavailable();
        var caption=new HudText{Id=Guid.NewGuid(),Text=Caption(0),Anchor=HudAnchor.BottomRight,
            OffsetX=18,OffsetY=18,Width=420,Height=42,FontSize=18,Color="#FFFFFF",Screen=Screen};
        return new(SceneHud.Write(scene,hud with{Texts=hud.Texts.Append(caption).ToArray()}),settings,caption.Id);
    }

    /// <summary>Compile exactly against prospective editable HUD and the selected light UUIDs.</summary>
    internal static Prepared Prepare(DayCyclePlan plan,ForgeSceneManifest[] catalog,SceneGraphSource? source)
    {
        var scene=plan.Scene;var colliders=ProjectService.GraphColliderTargets(scene);
        var targets=ProjectService.GraphSceneTargets(scene,catalog);var entities=ProjectService.GraphEntities(scene);
        var buttons=ProjectService.GraphButtons(scene);var hud=ProjectService.GraphHudElements(scene);var texts=ProjectService.GraphHudTexts(scene);
        var behaviours=ProjectService.GraphBehaviourKinds(scene);var animation=ProjectService.GraphAnimationTargets(scene);
        var transforms=ProjectService.GraphTransformTargets(scene);var lights=ProjectService.GraphLights(scene);var emitters=ProjectService.GraphEmitters(scene);
        var objects3D=ProjectService.GraphObjects3D(scene);var dynamic3D=ProjectService.GraphDynamicBodies3D(scene);
        var physical3D=ProjectService.GraphPhysicalBodies3D(scene);var position3D=ProjectService.GraphPositionTargets3D(scene);
        var draft=source is null?SceneGraphDraft.Create(scene.Name,colliders.Triggers,targets,entities,buttons,hud,animation.Animations,
            animation.Clips,colliders.Dynamic,colliders.Solid,colliders.Angular,transforms,lights,emitters,objects3D,dynamic3D,physical3D,position3D,
            animation.Markers,texts,behaviours,explicitEnd:true,nativeSensors:colliders.NativeSensors):
            new SceneGraphDraft(source.Document,colliders.Triggers,targets,entities,buttons,hud,animation.Animations,
                animation.Clips,colliders.Dynamic,colliders.Solid,colliders.Angular,transforms,lights,emitters,objects3D,dynamic3D,physical3D,position3D,
                animation.Markers,texts,behaviours,nativeSensors:colliders.NativeSensors);
        var baseline=draft.Document;Guid entry=draft.InsertDayCycle(plan);
        _=draft.Compile();SceneHud.ValidateBindings(scene,draft.Document);return new(draft,baseline,entry);
    }

    /// <summary>Prevent publication of inert HUD following Undo; verify authored phase writes and actual light commands.</summary>
    internal static void RequireActions(GraphDocument document,DayCyclePlan plan)
    {
        var settings=plan.Settings;
        bool Executable(GraphNode n)=>document.Connections.Any(e=>e.FromNodeId==n.Id&&e.FromPortId=="out");
        bool Literal(GraphNode n,string field,int value)=>n.Properties.TryGetValue(field,out var number)&&
            number.ValueKind==System.Text.Json.JsonValueKind.Number&&number.TryGetInt32(out int actual)&&actual==value;
        bool Phase(int phase)=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&
            SceneGraphDraft.ReadValue(n,"key")==settings.PhaseKey&&SceneGraphDraft.ReadValue(n,"operation")=="set"&&
            Literal(n,"value",phase)&&!n.Properties.ContainsKey("operand_variable_id"));
        bool RemainingActions(string key)=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.LoadSessionInt&&SceneGraphDraft.ReadValue(n,"key")==key)&&
            document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&SceneGraphDraft.ReadValue(n,"key")==key&&
                SceneGraphDraft.ReadValue(n,"operation")=="set"&&n.Properties.ContainsKey("operand_variable_id"))&&
            settings.Phases.All(p=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&SceneGraphDraft.ReadValue(n,"key")==key&&
                SceneGraphDraft.ReadValue(n,"operation")=="set"&&Literal(n,"value",p.DurationSeconds)&&!n.Properties.ContainsKey("operand_variable_id")));
        bool Ambient(int value)=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetAmbientLight&&Literal(n,"percent",value));
        bool Light(Guid id,int value)=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetLightIntensity&&Literal(n,"percent",value)&&
            SceneGraphDraft.ReadId(n,"entity_id")==id);
        if(!document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.Start&&Executable(n))||
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.Timer&&Literal(n,"interval_ticks",60)&&
                n.Properties.TryGetValue("repeat",out var repeat)&&repeat.ValueKind==System.Text.Json.JsonValueKind.True&&Executable(n))||
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SessionIntChanged&&SceneGraphDraft.ReadValue(n,"key")==settings.PhaseKey&&Executable(n))||
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&SceneGraphDraft.ReadId(n,"element_id")==plan.Caption)||
            settings.RemainingKey is string seconds&&!RemainingActions(seconds)||!Enumerable.Range(0,4).All(Phase)||!settings.Phases.All(p=>Ambient(p.AmbientPercent)&&settings.Lights.All(id=>Light(id,p.LightPercent))))
            throw Unavailable();
    }
}

/// <summary>Stable literal locations, not names or node coordinates; editing never recreates phase, local or HUD identities.</summary>
internal sealed record DayCycleEditPhase(Guid[] Duration,Guid Ambient,Guid[] Lights);
internal sealed record DayCycleEditShape(GraphDocument Source,Guid Entry,DayCycleSettings Initial,DayCycleEditPhase[] Fields)
{
    internal bool Accepts(DayCycleSettings values)=>values.IsValid&&values.PhaseKey==Initial.PhaseKey&&
        values.RemainingKey==Initial.RemainingKey&&values.Lights.SequenceEqual(Initial.Lights)&&
        (Initial.Lights.Length!=0||values.Phases.Select(p=>p.LightPercent).SequenceEqual(Initial.Phases.Select(p=>p.LightPercent)));
}
internal static class DayCycleEdit
{
    /// <summary>Follow the exact generated apply/watch/timer routes for legacy and persistent seconds.
    /// Later ordinary Start continuations and read-only shared-key uses are not rebuilt.</summary>
    internal static DayCycleEditShape? Recognize(ForgeSceneManifest scene,GraphDocument? graph)
    {
        if(graph is null||ScenePrimitives3D.Read(scene).Length!=0)return null;
        var text=SceneHud.Read(scene).Texts.Where(t=>t.Screen==DayCycleAuthoring.Screen&&t.Binding is null&&!t.HiddenAtStart).ToArray();
        if(text.Length!=1||SceneHud.Elements(scene).Count(e=>e.Screen==DayCycleAuthoring.Screen)!=1)return null;
        var matches=new List<DayCycleEditShape>();
        foreach(var fn in graph.Functions.Select(f=>GraphFunction.TryRead(f,out var function)?function:null).OfType<GraphFunction>())
        {
            try{matches.Add(Read(scene,graph,fn,text[0].Id));}
            catch(Exception e)when(e is InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException){}
        }
        return matches.Count==1?matches[0]:null;
    }
    private static DayCycleEditShape Read(ForgeSceneManifest scene,GraphDocument graph,GraphFunction fn,Guid caption)
    {
        void Require(bool good){if(!good)throw new InvalidDataException();}
        Require(fn.Inputs.Length==0&&fn.Outputs.Length==0);
        var nodes=graph.Nodes.ToDictionary(n=>n.Id);
        var outgoing=graph.Connections.ToLookup(e=>e.FromNodeId);var incoming=graph.Connections.ToLookup(e=>e.ToNodeId);
        var visited=new HashSet<Guid>();var edges=new HashSet<Guid>();
        GraphNode Shape(GraphNode n,string type,params string[] keys)
        {Require(n.NodeTypeId==type&&n.NodeVersion==1&&n.Properties.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(keys));visited.Add(n.Id);return n;}
        GraphNode Next(GraphNode n,string port="out")
        {
            var links=outgoing[n.Id].Where(e=>e.FromPortId==port).Take(2).ToArray();
            Require(links.Length==1&&links[0].ToPortId=="in"&&nodes.ContainsKey(links[0].ToNodeId));edges.Add(links[0].Id);return nodes[links[0].ToNodeId];
        }
        Guid Ref(GraphNode n,string field)=>SceneGraphDraft.ReadId(n,field)??throw new InvalidDataException();
        int Num(GraphNode n,string field="value")=>n.Properties[field].ValueKind==System.Text.Json.JsonValueKind.Number&&n.Properties[field].TryGetInt32(out int v)?v:throw new InvalidDataException();
        string Word(GraphNode n,string field)=>n.Properties[field].ValueKind==System.Text.Json.JsonValueKind.String?
            n.Properties[field].GetString()??throw new InvalidDataException():throw new InvalidDataException();
        GraphNode T(GraphNode n)=>Next(n,"true");GraphNode F(GraphNode n)=>Next(n,"false");
        GraphNode Local(GraphNode n,string type,Guid id,int amount)
        {Shape(n,type,"variable_id","value");Require(Ref(n,"variable_id")==id&&Num(n)==amount);return n;}
        GraphNode Shared(GraphNode n,string type,string key,string op,int amount)
        {Shape(n,type,"key","operation","value");Require(Word(n,"key")==key&&Word(n,"operation")==op&&Num(n)==amount);return n;}
        GraphNode Load(GraphNode n,string key,Guid id)
        {Shape(n,GraphNodeTypes.LoadSessionInt,"key","variable_id");Require(Word(n,"key")==key&&Ref(n,"variable_id")==id);return n;}
        GraphNode Operand(GraphNode n,string type,string key,string op,Guid id)
        {Shape(n,type,"key","operation","operand_variable_id");Require(Word(n,"key")==key&&Word(n,"operation")==op&&Ref(n,"operand_variable_id")==id);return n;}
        GraphNode Call(GraphNode n)
        {Shape(n,GraphNodeTypes.CallFunction,"function_id");Require(Ref(n,"function_id")==fn.Id);return n;}
        void Private(Guid id,int initial)
        {
            var v=graph.Variables.Single(v=>v.Id==id);Require(v.DataType=="Int32"&&v.Exposed!=true&&v.DefaultValue is {} value&&
                value.ValueKind==System.Text.Json.JsonValueKind.Number&&value.TryGetInt32(out int num)&&num==initial);
        }
        Guid? ret=null,end=null;
        void Return(GraphNode n){Shape(n,GraphNodeTypes.ReturnFunction);Require(!outgoing[n.Id].Any());if(ret.HasValue)Require(ret.Value==n.Id);else ret=n.Id;}
        void End(GraphNode n){Shape(n,GraphNodeTypes.End);Require(!outgoing[n.Id].Any());if(end.HasValue)Require(end.Value==n.Id);else end=n.Id;}
        string CaptionRu(int i)=>"Время суток: "+(i switch{0=>"Утро",1=>"День",2=>"Вечер",3=>"Ночь",_=>"Неизвестная фаза · цикл остановлен"});
        string CaptionEn(int i)=>"Time of day: "+(i switch{0=>"Morning",1=>"Day",2=>"Evening",3=>"Night",_=>"Unknown phase · cycle paused"});
        void Caption(GraphNode n,int phase)
        {Shape(n,GraphNodeTypes.SetHudText,"element_id","text");Require(Ref(n,"element_id")==caption&&(Word(n,"text")==CaptionRu(phase)||Word(n,"text")==CaptionEn(phase)));Return(Next(n));}
        var entry=Shape(nodes[fn.EntryNodeId],GraphNodeTypes.FunctionEntry);var cursor=Next(entry);
        string phaseKey=Word(cursor,"key");Require(GraphNodeTypes.IsSessionWatchKey(phaseKey));
        Guid previous=Ref(T(cursor),"variable_id");Private(previous,-1);
        Guid remaining=Guid.Empty,admitted=Guid.Empty;string? remainingKey=null;
        var phases=new List<DayCyclePhase>();var fields=new List<DayCycleEditPhase>();Guid[]? lights=null;
        for(int i=0;i<4;i++)
        {
            var match=Shared(cursor,GraphNodeTypes.BranchSessionInt,phaseKey,"eq",i);cursor=F(match);
            var prior=Local(T(match),GraphNodeTypes.BranchIntEq,previous,i);Return(T(prior));
            var mark=Local(F(prior),GraphNodeTypes.SetInt,previous,i);var first=Next(mark);
            GraphNode timer,ambient;var durationNodes=new List<Guid>();
            if(first.NodeTypeId==GraphNodeTypes.BranchIntEq)
            {
                if(i==0){admitted=Ref(first,"variable_id");Private(admitted,0);}Require(admitted!=Guid.Empty);
                Local(first,GraphNodeTypes.BranchIntEq,admitted,0);
                var initialize=Local(T(first),GraphNodeTypes.SetInt,admitted,1);
                var minimum=Next(initialize);
                if(i==0){remainingKey=Word(minimum,"key");Require(remainingKey!=phaseKey&&GraphNodeTypes.IsSessionWatchKey(remainingKey));}
                Require(remainingKey is not null);
                Shared(minimum,GraphNodeTypes.BranchSessionInt,remainingKey!,"ge",1);
                var maximum=T(minimum);timer=F(first);int time=Num(timer);
                Shared(maximum,GraphNodeTypes.BranchSessionInt,remainingKey!,"le",time);durationNodes.Add(maximum.Id);
                Require(F(minimum).Id==timer.Id&&F(maximum).Id==timer.Id);
                if(i==0){remaining=Ref(timer,"variable_id");Private(remaining,0);}
                var load=Load(T(maximum),remainingKey!,remaining);
                var write=Shared(Next(timer),GraphNodeTypes.CommandSessionInt,remainingKey!,"set",time);durationNodes.Add(write.Id);
                ambient=Next(write);Require(Next(load).Id==ambient.Id);
            }
            else
            {
                Require(remainingKey is null);timer=first;
                if(i==0){remaining=Ref(timer,"variable_id");Private(remaining,0);}
                ambient=Next(timer);
            }
            int seconds=Num(timer);Local(timer,GraphNodeTypes.SetInt,remaining,seconds);durationNodes.Add(timer.Id);
            Shape(ambient,GraphNodeTypes.SetAmbientLight,"percent");int background=Num(ambient,"percent");
            var tail=Next(ambient);var targets=new List<Guid>();var lightNodes=new List<Guid>();int? intensity=null;
            while(tail.NodeTypeId==GraphNodeTypes.SetLightIntensity)
            {
                Shape(tail,GraphNodeTypes.SetLightIntensity,"entity_id","percent");int value=Num(tail,"percent");
                Guid id=Ref(tail,"entity_id");Require(targets.Count<4&&!targets.Contains(id)&&ProjectService.GraphLights(scene).Contains(id)&&
                    (!intensity.HasValue||intensity.Value==value));intensity=value;targets.Add(id);lightNodes.Add(tail.Id);tail=Next(tail);
            }
            lights??=targets.ToArray();Require(lights.SequenceEqual(targets));Caption(tail,i);
            var phase=new DayCyclePhase(background,seconds,intensity??0);Require(phase.IsValid);phases.Add(phase);fields.Add(new(durationNodes.ToArray(),ambient.Id,lightNodes.ToArray()));
        }
        Require(previous!=remaining&&previous!=admitted&&remaining!=admitted);
        var unknown=Load(cursor,phaseKey,previous);var stop=Next(unknown);
        if(remainingKey is not null)stop=Next(Local(stop,GraphNodeTypes.SetInt,admitted,1));
        var restore=Shape(Next(Local(stop,GraphNodeTypes.SetInt,remaining,0)),GraphNodeTypes.SetAmbientLight,"percent");
        Require(Num(restore,"percent") is >=0 and <=100);
        var fall=Next(restore);foreach(Guid id in lights!)
        {
            Shape(fall,GraphNodeTypes.SetLightIntensity,"entity_id","percent");Require(Ref(fall,"entity_id")==id&&Num(fall,"percent") is >=0 and <=100);fall=Next(fall);
        }
        Caption(fall,-1);
        // Watch and single fixed-tick clock use the same locals, exact phase key and function.
        var watch=Shape(graph.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SessionIntChanged&&SceneGraphDraft.ReadValue(n,"key")==phaseKey&&
            outgoing[n.Id].Any(e=>nodes.TryGetValue(e.ToNodeId,out var target)&&target.NodeTypeId==GraphNodeTypes.CallFunction&&SceneGraphDraft.ReadId(target,"function_id")==fn.Id)),
            GraphNodeTypes.SessionIntChanged,"key","change_direction");
        Require(Num(watch,"change_direction")==0);End(Next(Call(Next(watch))));
        var tick=Shape(graph.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Timer&&outgoing[n.Id].Any(e=>nodes.TryGetValue(e.ToNodeId,out var target)&&
            target.NodeTypeId==GraphNodeTypes.BranchSessionInt&&SceneGraphDraft.ReadId(target,"operand_variable_id")==previous)),GraphNodeTypes.Timer,"interval_ticks","repeat");
        Require(Num(tick,"interval_ticks")==60&&tick.Properties["repeat"].ValueKind==System.Text.Json.JsonValueKind.True);
        var current=Operand(Next(tick),GraphNodeTypes.BranchSessionInt,phaseKey,"eq",previous);End(Next(Call(F(current))));
        var running=Local(T(current),GraphNodeTypes.BranchIntGt,remaining,0);End(F(running));
        var subtract=Local(T(running),GraphNodeTypes.SubtractInt,remaining,1);
        var expired=Local(Next(subtract),GraphNodeTypes.BranchIntEq,remaining,0);
        if(remainingKey is string saved)End(Next(Operand(F(expired),GraphNodeTypes.CommandSessionInt,saved,"set",remaining)));else End(F(expired));
        cursor=T(expired);
        for(int i=0;i<4;i++)
        {
            var match=Shared(cursor,GraphNodeTypes.BranchSessionInt,phaseKey,"eq",i);cursor=F(match);
            var advance=Shared(T(match),GraphNodeTypes.CommandSessionInt,phaseKey,"set",(i+1)%4);
            End(Next(Call(Next(advance))));
        }
        End(cursor);
        // Exactly one further caller lies on the linear Start path. Later authoring may prepend other calls.
        var startCall=Call(graph.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&SceneGraphDraft.ReadId(n,"function_id")==fn.Id&&!visited.Contains(n.Id)));
        _=Next(startCall);
        var parent=startCall;var traced=new HashSet<Guid>();
        while(parent.NodeTypeId!=GraphNodeTypes.Start)
        {
            Require(traced.Add(parent.Id));var links=incoming[parent.Id].ToArray();
            Require(links.Length==1&&links[0].FromPortId=="out"&&links[0].ToPortId=="in");if(parent.Id==startCall.Id)edges.Add(links[0].Id);
            parent=nodes[links[0].FromNodeId];Require(!visited.Contains(parent.Id)&&outgoing[parent.Id].Count()==1);
        }
        var ownerMap=SceneGraphDraft.ObjectRuleOwners(graph);Require(!ownerMap.ContainsKey(watch.Id)&&!ownerMap.ContainsKey(tick.Id)&&
            graph.Events.Count(e=>e.EntryNodeId==watch.Id)==1&&graph.Events.Count(e=>e.EntryNodeId==tick.Id)==1);
        Require(graph.Events.Where(e=>visited.Contains(e.EntryNodeId)).All(e=>e.EntryNodeId==watch.Id||e.EntryNodeId==tick.Id));
        Require(graph.Connections.Where(e=>visited.Contains(e.FromNodeId)||visited.Contains(e.ToNodeId)).All(e=>edges.Contains(e.Id)));
        bool PrivateRef(System.Text.Json.JsonElement v)=>v.ValueKind switch
        {
            System.Text.Json.JsonValueKind.String=>Guid.TryParse(v.GetString(),out Guid id)&&(id==previous||id==remaining||id==caption||admitted!=Guid.Empty&&id==admitted),
            System.Text.Json.JsonValueKind.Array=>v.EnumerateArray().Any(PrivateRef),
            System.Text.Json.JsonValueKind.Object=>v.EnumerateObject().Any(p=>PrivateRef(p.Value)),_=>false
        };
        Require(graph.Nodes.Where(n=>!visited.Contains(n.Id)).All(n=>!n.Properties.Any(p=>PrivateRef(p.Value))&&
            n.NodeTypeId!=GraphNodeTypes.SetAmbientLight&&!(n.NodeTypeId==GraphNodeTypes.SetLightIntensity&&SceneGraphDraft.ReadId(n,"entity_id") is Guid id&&lights!.Contains(id))&&
            !(remainingKey is not null&&(n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)&&SceneGraphDraft.ReadValue(n,"key")==remainingKey)));
        var initial=new DayCycleSettings(phaseKey,phases.ToArray(),lights!,remainingKey);Require(initial.IsValid);
        return new(graph,entry.Id,initial,fields.ToArray());
    }
}
