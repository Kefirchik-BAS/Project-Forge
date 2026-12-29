using System.Globalization;
using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Only the next fresh start duration and two authored feedback messages may change.</summary>
internal sealed record TimedActivationEditValues(int Seconds,string StartText,string EndText,TimedPuzzleFeedback? Puzzle=null)
{
    internal bool IsValid=>Seconds is >=1 and <=300&&Valid(StartText)&&Valid(EndText);
    private static bool Valid(string? text)=>text is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(text);
}

internal sealed record TimedActivationEditShape(GraphDocument Source,Guid Entry,Guid Trigger,string RemainingKey,string? Key,Guid? Button,
    Guid StartValue,Guid StartMessage,Guid EndMessage,Guid Timer,HashSet<Guid> Nodes,int Seconds)
{
    private string Text(Guid id)=>SceneGraphDraft.ReadValue(Source.Nodes.Single(n=>n.Id==id),"text");
    internal TimedActivationEditValues Initial=>new(Seconds,Text(StartMessage),Text(EndMessage));
    internal int ChangedCount(TimedActivationEditValues value)=>
        (value.Seconds!=Seconds?1:0)+(value.StartText!=Text(StartMessage)?1:0)+(value.EndText!=Text(EndMessage)?1:0);
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _timedEditSource;
    private ForgeSceneManifest? _timedEditScene;
    private TimedActivationEditShape[] _timedEditShapes=[];

    /// <summary>Cache exact recognized countdowns by immutable graph and scene snapshot.</summary>
    internal TimedActivationEditShape[] TimedActivationEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_timedEditSource,Document)&&ReferenceEquals(_timedEditScene,scene))return _timedEditShapes;
        _timedEditSource=Document;_timedEditScene=scene;
        _timedEditShapes=Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter).Select(n=>RecognizeTimedActivationEdit(scene,n))
            .OfType<TimedActivationEditShape>().ToArray();
        return _timedEditShapes;
    }

    /// <summary>Verify the generated proximity/input and 60-tick countdown structure before exposing the convenience editor.</summary>
    private TimedActivationEditShape? RecognizeTimedActivationEdit(ForgeSceneManifest scene,GraphNode entry)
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
            void InitialLocal(Guid variable)=>Require(document.Variables.Any(v=>v.Id==variable&&v.Exposed!=true&&v.DefaultValue is {} raw&&raw.TryGetInt32(out int value)&&value==0));
            Guid trigger=Ref(entry,"entity_id");
            Require(_triggers.Contains(trigger)&&_sceneEntities.Contains(trigger)&&scene.Entities.Any(e=>e.Id==trigger&&QuestTurnInSettings.SupportsEntity(e)));
            var enterSet=Next(entry,GraphNodeTypes.SetInt);Guid inside=Ref(enterSet,"variable_id");InitialLocal(inside);Local(enterSet,inside,1);
            var prompt=Next(enterSet,GraphNodeTypes.Message);_=Next(prompt,GraphNodeTypes.End);
            var exit=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerExit&&ReadId(n,"entity_id")==trigger));
            var exitSet=Next(exit,GraphNodeTypes.SetInt);Local(exitSet,inside,0);_=Next(exitSet,GraphNodeTypes.End);
            var near=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchIntEq&&ReadId(n,"variable_id")==inside));Local(near,inside,1);
            Require(document.Nodes.Where(n=>ReadId(n,"variable_id")==inside).Select(n=>n.Id).ToHashSet().SetEquals([enterSet.Id,exitSet.Id,near.Id]));
            var inputs=document.Connections.Where(e=>e.ToNodeId==near.Id).Select(e=>nodes[e.FromNodeId]).ToArray();
            Require(inputs.Length is >=1 and <=2&&inputs.Select(n=>n.NodeTypeId).Distinct().Count()==inputs.Length);
            string? key=null;Guid? button=null;
            foreach(var input in inputs)
            {
                Require(Out(input).Id==near.Id);
                if(input.NodeTypeId==GraphNodeTypes.KeyDown){key=ReadValue(input,"key");Require(GraphInputKeys.IsSupported(key));}
                else if(input.NodeTypeId==GraphNodeTypes.UiClick){button=Ref(input,"button_id");Require(_sceneButtons.Contains(button.Value));}
                else throw new InvalidDataException();
            }
            var outside=Next(near,GraphNodeTypes.Message,"false");var done=Next(outside,GraphNodeTypes.End);
            var active=Next(near,GraphNodeTypes.BranchSessionInt,"true");string remaining=ReadValue(active,"key");
            Require(CollectibleScriptSettings.IsCounterKey(remaining));Shared(active,"ge",1);
            var running=Next(active,GraphNodeTypes.Message,"true");Require(Next(running,GraphNodeTypes.End).Id==done.Id);
            var start=Next(active,GraphNodeTypes.CommandSessionInt,"false");int seconds=Number(start,"value");Shared(start,"set",seconds);Require(seconds is >=1 and <=300);
            var reset=Next(start,GraphNodeTypes.SetInt);Guid phase=Ref(reset,"variable_id");Require(phase!=inside);InitialLocal(phase);Local(reset,phase,0);
            var started=Next(reset,GraphNodeTypes.Message);Require(Next(started,GraphNodeTypes.End).Id==done.Id);

            // Find the actual one-tick timer by its exact shared branch and independent local phase.
            var increment=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.AddInt&&ReadId(n,"variable_id")==phase));Local(increment,phase,1);
            var ticking=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchSessionInt&&
                document.Connections.Any(e=>e.FromNodeId==n.Id&&e.FromPortId=="true"&&e.ToNodeId==increment.Id)));
            Shared(ticking,"ge",1);Require(Out(ticking,"true").Id==increment.Id);
            var timer=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.Timer&&
                document.Connections.Any(e=>e.FromNodeId==n.Id&&e.FromPortId=="out"&&e.ToNodeId==ticking.Id)));
            Require(Out(timer).Id==ticking.Id&&Number(timer,"interval_ticks")==1&&timer.Properties.TryGetValue("repeat",out var repeat)&&repeat.ValueKind==JsonValueKind.True);
            var wait=Next(ticking,GraphNodeTypes.End,"false");var second=Next(increment,GraphNodeTypes.BranchIntGe);Local(second,phase,60);
            Require(Next(second,GraphNodeTypes.End,"false").Id==wait.Id);
            var resetPhase=Next(second,GraphNodeTypes.SetInt,"true");Local(resetPhase,phase,0);
            var decrement=Next(resetPhase,GraphNodeTypes.CommandSessionInt);Shared(decrement,"subtract",1);
            var remains=Next(decrement,GraphNodeTypes.BranchSessionInt);Shared(remains,"ge",1);
            Require(Next(remains,GraphNodeTypes.End,"true").Id==wait.Id);
            var expired=Next(remains,GraphNodeTypes.Message,"false");Require(Next(expired,GraphNodeTypes.End).Id==wait.Id);
            Require(document.Nodes.Where(n=>ReadId(n,"variable_id")==phase).Select(n=>n.Id).ToHashSet().SetEquals([reset.Id,increment.Id,second.Id,resetPhase.Id]));
            Require(!document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&n.Properties.TryGetValue("outputs",out var outputs)&&outputs.ValueKind==JsonValueKind.Object&&
                outputs.EnumerateObject().Any(p=>p.Value.ValueKind==JsonValueKind.String&&p.Value.TryGetGuid(out var destination)&&(destination==inside||destination==phase))));
            Require(document.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt&&ReadValue(n,"key")==remaining)
                .Select(n=>n.Id).ToHashSet().SetEquals([start.Id,decrement.Id]));
            Require(!SceneSessionKeyCatalog.Collect(document,SceneHud.Read(scene),scene.Entities).Any(k=>k.Key==remaining&&k.BehaviourWrites>0));
            var recognized=edges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
            Require(!document.Connections.Any(e=>(recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId))&&!edges.Contains(e)));
            var shape=new TimedActivationEditShape(document,entry.Id,trigger,remaining,key,button,start.Id,started.Id,expired.Id,timer.Id,recognized,seconds);
            return shape.Initial.IsValid?shape:null;
            void Shared(GraphNode node,string operation,int value)=>Require(ReadValue(node,"operation")==operation&&ReadValue(node,"key")==remaining&&Number(node,"value")==value);
        }
        catch(InvalidDataException){return null;}
        catch(ArgumentException){return null;}
        catch(KeyNotFoundException){return null;}
        catch(InvalidOperationException){return null;}
    }

    /// <summary>Update only the next-start duration and feedback literals; retain all identities and the persisted shared key.</summary>
    internal bool ApplyTimedActivationEdit(ForgeSceneManifest scene,TimedActivationEditShape shape,TimedActivationEditValues values)
    {
        if(!ReferenceEquals(shape.Source,Document)||TimedActivationEdits(scene).SingleOrDefault(s=>s.Entry==shape.Entry) is not {} current||
            current.Trigger!=shape.Trigger||current.StartValue!=shape.StartValue||current.Timer!=shape.Timer||!values.IsValid)
            throw new InvalidOperationException(EditorLocalization.Get("ScriptTimedEditUnsupported"));
        var patch=new Dictionary<Guid,(string Property,JsonElement Value)>();
        if(values.Seconds!=current.Seconds)patch.Add(current.StartValue,("value",JsonSerializer.SerializeToElement(values.Seconds)));
        if(values.StartText!=current.Initial.StartText)patch.Add(current.StartMessage,("text",JsonSerializer.SerializeToElement(values.StartText)));
        if(values.EndText!=current.Initial.EndText)patch.Add(current.EndMessage,("text",JsonSerializer.SerializeToElement(values.EndText)));
        if(values.Puzzle is {} feedback)
        {
            if(LinkedTimedPuzzle(scene,current) is not {} link||!link.Accepts(feedback))throw new InvalidOperationException(EditorLocalization.Get("ScriptTimedEditUnsupported"));
            link.AddChanges(feedback,patch);
        }
        if(patch.Count==0)return false;
        var candidate=Document with{Nodes=Document.Nodes.Select(node=>patch.TryGetValue(node.Id,out var change)?node with
        {Properties=new Dictionary<string,JsonElement>(node.Properties){[change.Property]=change.Value}}:node).ToArray()};
        var checkedDraft=new SceneGraphDraft(candidate,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        _=checkedDraft.Compile();Change(candidate);return true;
    }
}
