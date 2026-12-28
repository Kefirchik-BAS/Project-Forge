using System.Globalization;
using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Bounded settings for one existing accumulation zone; its exact shared key remains unchanged.</summary>
internal sealed record ProgressZoneEditValues(int Target,int Gain,int IntervalTicks,string EnterText,string AlreadyText,string CompleteText)
{
    internal bool IsValid=>Target is >=1 and <=1_000_000&&Gain>=1&&Gain<=Target&&IntervalTicks is >=6 and <=3600&&
        Valid(EnterText)&&Valid(AlreadyText)&&Valid(CompleteText);
    private static bool Valid(string? text)=>text is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(text);
}

internal sealed record ProgressZoneEditShape(GraphDocument Source,Guid Entry,Guid Trigger,string CounterKey,
    Guid Already,Guid Full,Guid Safe,Guid Add,Guid Cap,Guid Completed,Guid Timer,Guid EnterMessage,Guid AlreadyMessage,Guid CompleteMessage,
    HashSet<Guid> Nodes,int Target,int Gain,int IntervalTicks,int OtherWrites)
{
    private string Text(Guid id)=>SceneGraphDraft.ReadValue(Source.Nodes.Single(n=>n.Id==id),"text");
    internal ProgressZoneEditValues Initial=>new(Target,Gain,IntervalTicks,Text(EnterMessage),Text(AlreadyMessage),Text(CompleteMessage));
    internal int ChangedCount(ProgressZoneEditValues value)=>
        (value.Target!=Target?1:0)+(value.Gain!=Gain?1:0)+(value.IntervalTicks!=IntervalTicks?1:0)+
        (value.EnterText!=Text(EnterMessage)?1:0)+(value.AlreadyText!=Text(AlreadyMessage)?1:0)+(value.CompleteText!=Text(CompleteMessage)?1:0);
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _progressEditSource;
    private ForgeSceneManifest? _progressEditScene;
    private ProgressZoneEditShape[] _progressEditShapes=[];

    /// <summary>Cache recognized independent zones by changed immutable graph/scene snapshot.</summary>
    internal ProgressZoneEditShape[] ProgressZoneEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_progressEditSource,Document)&&ReferenceEquals(_progressEditScene,scene))return _progressEditShapes;
        _progressEditSource=Document;_progressEditScene=scene;
        _progressEditShapes=Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter).Select(n=>RecognizeProgressZoneEdit(scene,n))
            .OfType<ProgressZoneEditShape>().ToArray();
        return _progressEditShapes;
    }

    /// <summary>Recognize exact entry/exit presence, periodic event, and all coordinated capped-write branches.</summary>
    private ProgressZoneEditShape? RecognizeProgressZoneEdit(ForgeSceneManifest scene,GraphNode entry)
    {
        var document=Document;
        try
        {
            var nodes=document.Nodes.ToDictionary(n=>n.Id);var edges=new HashSet<GraphConnection>();
            void Require(bool valid){if(!valid)throw new InvalidDataException();}
            GraphNode One(IEnumerable<GraphNode> list)=>list.Take(2).ToArray() is [var item]?item:throw new InvalidDataException();
            GraphNode Out(GraphNode from,string port="out")
            {
                var found=document.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).Take(2).ToArray();
                if(found is not [var edge]||edge.ToPortId!="in"||!nodes.TryGetValue(edge.ToNodeId,out var target))throw new InvalidDataException();
                edges.Add(edge);return target;
            }
            GraphNode Kind(GraphNode node,string type)=>node.NodeTypeId==type?node:throw new InvalidDataException();
            GraphNode Next(GraphNode from,string type,string port="out")=>Kind(Out(from,port),type);
            Guid Ref(GraphNode node,string property)=>ReadId(node,property)??throw new InvalidDataException();
            int Number(GraphNode node,string property)=>int.TryParse(ReadValue(node,property),NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)?value:throw new InvalidDataException();
            void Local(GraphNode node,Guid variable,int value)=>Require(Ref(node,"variable_id")==variable&&Number(node,"value")==value);
            Guid trigger=Ref(entry,"entity_id");
            Require(_triggers.Contains(trigger)&&_sceneEntities.Contains(trigger)&&scene.Entities.Any(e=>e.Id==trigger&&QuestTurnInSettings.SupportsEntity(e)));
            var enterSet=Next(entry,GraphNodeTypes.SetInt);Guid inside=Ref(enterSet,"variable_id");Local(enterSet,inside,1);
            Require(document.Variables.Any(v=>v.Id==inside&&v.Exposed!=true&&v.DefaultValue is {} raw&&raw.TryGetInt32(out int value)&&value==0));
            var already=Next(enterSet,GraphNodeTypes.BranchSessionInt);string key=ReadValue(already,"key");int target=Number(already,"value");
            Require(CollectibleScriptSettings.IsCounterKey(key)&&target is >=1 and <=1_000_000);Shared(already,"ge",target);
            var prompt=Next(already,GraphNodeTypes.Message,"false");var ready=Next(already,GraphNodeTypes.Message,"true");
            var enterEnd=Next(prompt,GraphNodeTypes.End);Require(Next(ready,GraphNodeTypes.End).Id==enterEnd.Id);
            var exit=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerExit&&ReadId(n,"entity_id")==trigger));
            var exitSet=Next(exit,GraphNodeTypes.SetInt);Local(exitSet,inside,0);_=Next(exitSet,GraphNodeTypes.End);
            var near=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchIntEq&&ReadId(n,"variable_id")==inside));Local(near,inside,1);
            Require(document.Nodes.Where(n=>ReadId(n,"variable_id")==inside).Select(n=>n.Id).ToHashSet().SetEquals([enterSet.Id,exitSet.Id,near.Id]));
            Require(!document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&n.Properties.TryGetValue("outputs",out var outputs)&&outputs.ValueKind==JsonValueKind.Object&&
                outputs.EnumerateObject().Any(p=>p.Value.ValueKind==JsonValueKind.String&&p.Value.TryGetGuid(out var destination)&&destination==inside)));
            var timer=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.Timer&&
                document.Connections.Any(e=>e.FromNodeId==n.Id&&e.FromPortId=="out"&&e.ToNodeId==near.Id)));
            int interval=Number(timer,"interval_ticks");Require(Out(timer).Id==near.Id&&interval is >=6 and <=3600&&
                timer.Properties.TryGetValue("repeat",out var repeat)&&repeat.ValueKind==JsonValueKind.True);
            var done=Next(near,GraphNodeTypes.End,"false");var full=Next(near,GraphNodeTypes.BranchSessionInt,"true");Shared(full,"ge",target);
            Require(Next(full,GraphNodeTypes.End,"true").Id==done.Id);
            var safe=Next(full,GraphNodeTypes.BranchSessionInt,"false");
            var add=Next(safe,GraphNodeTypes.CommandSessionInt,"true");int gain=Number(add,"value");
            Require(gain>=1&&gain<=target);Shared(add,"add",gain);Shared(safe,"le",target-gain);
            var cap=Next(safe,GraphNodeTypes.CommandSessionInt,"false");Shared(cap,"set",target);
            var completed=Next(add,GraphNodeTypes.BranchSessionInt);Shared(completed,"ge",target);
            Require(Out(cap).Id==completed.Id&&Next(completed,GraphNodeTypes.End,"false").Id==done.Id);
            var complete=Next(completed,GraphNodeTypes.Message,"true");Require(Next(complete,GraphNodeTypes.End).Id==done.Id);
            Require(new[]{already.Id,full.Id,safe.Id,add.Id,cap.Id,completed.Id,timer.Id,prompt.Id,ready.Id,complete.Id}.Distinct().Count()==10);
            var recognized=edges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
            // The shared counter may intentionally be written by other independent mechanics. Their nodes stay
            // untouched; only an extra edge entering/leaving this exact recipe would invalidate recognition.
            Require(!document.Connections.Any(e=>(recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId))&&!edges.Contains(e)));
            var usage=SceneSessionKeyCatalog.Collect(document,SceneHud.Read(scene),scene.Entities).Single(k=>k.Key==key);
            int otherWrites=Math.Max(0,usage.GraphWrites+usage.BehaviourWrites-2);
            var shape=new ProgressZoneEditShape(document,entry.Id,trigger,key,already.Id,full.Id,safe.Id,add.Id,cap.Id,completed.Id,timer.Id,
                prompt.Id,ready.Id,complete.Id,recognized,target,gain,interval,otherWrites);
            return shape.Initial.IsValid?shape:null;
            void Shared(GraphNode node,string operation,int value)=>Require(ReadValue(node,"operation")==operation&&ReadValue(node,"key")==key&&Number(node,"value")==value);
        }
        catch(InvalidDataException){return null;}
        catch(ArgumentException){return null;}
        catch(KeyNotFoundException){return null;}
        catch(InvalidOperationException){return null;}
    }

    /// <summary>Recompute all coordinated limits and the safe-add boundary in one compiled, undoable graph edit.</summary>
    internal bool ApplyProgressZoneEdit(ForgeSceneManifest scene,ProgressZoneEditShape shape,ProgressZoneEditValues values)
    {
        if(!ReferenceEquals(shape.Source,Document)||ProgressZoneEdits(scene).SingleOrDefault(s=>s.Entry==shape.Entry) is not {} current||
            current.Trigger!=shape.Trigger||current.Timer!=shape.Timer||current.CounterKey!=shape.CounterKey||!values.IsValid)
            throw new InvalidOperationException(EditorLocalization.Get("ScriptProgressEditUnsupported"));
        if(current.ChangedCount(values)==0)return false;
        var patch=new Dictionary<Guid,(string Property,JsonElement Value)>();
        void Number(Guid id,string property,int before,int after){if(before!=after)patch.Add(id,(property,JsonSerializer.SerializeToElement(after)));}
        void Text(Guid id,string before,string after){if(before!=after)patch.Add(id,("text",JsonSerializer.SerializeToElement(after)));}
        foreach(var id in new[]{current.Already,current.Full,current.Cap,current.Completed})Number(id,"value",current.Target,values.Target);
        Number(current.Safe,"value",current.Target-current.Gain,values.Target-values.Gain);
        Number(current.Add,"value",current.Gain,values.Gain);Number(current.Timer,"interval_ticks",current.IntervalTicks,values.IntervalTicks);
        var original=current.Initial;
        Text(current.EnterMessage,original.EnterText,values.EnterText);Text(current.AlreadyMessage,original.AlreadyText,values.AlreadyText);
        Text(current.CompleteMessage,original.CompleteText,values.CompleteText);
        var candidate=Document with{Nodes=Document.Nodes.Select(node=>patch.TryGetValue(node.Id,out var change)?node with
        {Properties=new Dictionary<string,JsonElement>(node.Properties){[change.Property]=change.Value}}:node).ToArray()};
        var checkedDraft=new SceneGraphDraft(candidate,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        _=checkedDraft.Compile();Change(candidate);return true;
    }
}
