using System.Globalization;
using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Text-only edit: stage count and saved shared progress semantics cannot change.</summary>
internal sealed record StagedConversationText(string Near,string Outside,string[] Lines,string Revisit)
{
    internal bool IsValid=>Lines is {Length:>=2 and <=4}&&Lines.All(Valid)&&Valid(Near)&&Valid(Outside)&&Valid(Revisit);
    private static bool Valid(string? text)=>text is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(text);
}

internal sealed record StagedConversationTextShape(GraphDocument Source,Guid Entry,Guid Trigger,string ProgressKey,string? Key,Guid? Button,
    Guid Near,Guid Outside,Guid[] Lines,Guid Revisit,HashSet<Guid> Nodes)
{
    private string Text(Guid id)=>SceneGraphDraft.ReadValue(Source.Nodes.Single(n=>n.Id==id),"text");
    internal StagedConversationText Initial=>new(Text(Near),Text(Outside),Lines.Select(Text).ToArray(),Text(Revisit));
    /// <summary>Resolve exact changed literals without changing a stage's node identity.</summary>
    internal DialogueTextChange[] Changes(StagedConversationText values)
    {
        if(values.Lines.Length!=Lines.Length)return [];
        var result=new List<DialogueTextChange>();
        Add(Near,values.Near);Add(Outside,values.Outside);
        for(int i=0;i<Lines.Length;i++)Add(Lines[i],values.Lines[i]);
        Add(Revisit,values.Revisit);return result.ToArray();
        void Add(Guid id,string value){string before=Text(id);if(before!=value)result.Add(new(id,before,value));}
    }
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _stagedTextSource;
    private ForgeSceneManifest? _stagedTextScene;
    private StagedConversationTextShape[] _stagedTextShapes=[];

    /// <summary>Recheck only a changed graph/scene snapshot; tolerate unrelated authored events and multiple independent guides.</summary>
    internal StagedConversationTextShape[] StagedConversationTexts(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_stagedTextSource,Document)&&ReferenceEquals(_stagedTextScene,scene))return _stagedTextShapes;
        _stagedTextSource=Document;_stagedTextScene=scene;
        _stagedTextShapes=Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter)
            .Select(n=>RecognizeStagedConversationText(scene,n)).OfType<StagedConversationTextShape>().ToArray();
        return _stagedTextShapes;
    }

    /// <summary>Recognize exact ordinary recipe topology and state ownership, never text, visual position or localized names.</summary>
    private StagedConversationTextShape? RecognizeStagedConversationText(ForgeSceneManifest scene,GraphNode entry)
    {
        var document=Document;
        try
        {
            var nodes=document.Nodes.ToDictionary(n=>n.Id);
            var edges=new HashSet<GraphConnection>();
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
            Guid trigger=Ref(entry,"entity_id");
            Require(_triggers.Contains(trigger)&&_sceneEntities.Contains(trigger)&&scene.Entities.Any(e=>e.Id==trigger&&QuestTurnInSettings.SupportsEntity(e)));
            var enterSet=Next(entry,GraphNodeTypes.SetInt);Guid inside=Ref(enterSet,"variable_id");
            Require(Number(enterSet,"value")==1&&document.Variables.Any(v=>v.Id==inside&&v.Exposed!=true&&v.DefaultValue is { } initial&&initial.TryGetInt32(out int value)&&value==0));
            var prompt=Next(enterSet,GraphNodeTypes.Message);_=Next(prompt,GraphNodeTypes.End);
            var exit=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerExit&&ReadId(n,"entity_id")==trigger));
            var exitSet=Next(exit,GraphNodeTypes.SetInt);Require(Ref(exitSet,"variable_id")==inside&&Number(exitSet,"value")==0);_=Next(exitSet,GraphNodeTypes.End);
            var near=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchIntEq&&ReadId(n,"variable_id")==inside));
            Require(Number(near,"value")==1);
            Require(document.Nodes.Where(n=>ReadId(n,"variable_id")==inside).Select(n=>n.Id).ToHashSet().SetEquals([enterSet.Id,exitSet.Id,near.Id]));
            Require(!document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&n.Properties.TryGetValue("outputs",out var outputs)&&
                outputs.ValueKind==JsonValueKind.Object&&outputs.EnumerateObject().Any(p=>p.Value.ValueKind==JsonValueKind.String&&p.Value.TryGetGuid(out var destination)&&destination==inside)));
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
            var condition=Next(near,GraphNodeTypes.BranchSessionInt,"true");
            string progress=ReadValue(condition,"key");int count=Number(condition,"value");
            Require(CollectibleScriptSettings.IsCounterKey(progress)&&count is >=2 and <=4);
            CheckCondition(condition,count);
            var revisit=Next(condition,GraphNodeTypes.Message,"true");Require(Next(revisit,GraphNodeTypes.End).Id==done.Id);
            var lineIds=new Guid[count];var writes=new HashSet<Guid>();
            for(int completed=count-1;completed>=1;completed--)
            {
                condition=Next(condition,GraphNodeTypes.BranchSessionInt,"false");CheckCondition(condition,completed);
                ReadStage(condition,"true",completed+1);
            }
            ReadStage(condition,"false",1);
            Require(lineIds.Append(prompt.Id).Append(outside.Id).Append(revisit.Id).Distinct().Count()==count+3);
            Require(document.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt&&ReadValue(n,"key")==progress)
                .Select(n=>n.Id).ToHashSet().SetEquals(writes));
            Require(!SceneSessionKeyCatalog.Collect(document,SceneHud.Read(scene),scene.Entities).Any(k=>k.Key==progress&&k.BehaviourWrites>0));
            var recognized=edges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
            // No other event may enter a stage, skip its state check, or run an unrelated action after it.
            Require(!document.Connections.Any(e=>(recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId))&&!edges.Contains(e)));
            var shape=new StagedConversationTextShape(document,entry.Id,trigger,progress,key,button,prompt.Id,outside.Id,lineIds,revisit.Id,recognized);
            return shape.Initial.IsValid?shape:null;

            void CheckCondition(GraphNode node,int value)=>Require(ReadValue(node,"operation")=="ge"&&ReadValue(node,"key")==progress&&Number(node,"value")==value);
            void ReadStage(GraphNode from,string port,int stage)
            {
                var write=Next(from,GraphNodeTypes.CommandSessionInt,port);
                Require(ReadValue(write,"operation")=="set"&&ReadValue(write,"key")==progress&&Number(write,"value")==stage&&writes.Add(write.Id));
                var line=Next(write,GraphNodeTypes.Message);lineIds[stage-1]=line.Id;Require(Next(line,GraphNodeTypes.End).Id==done.Id);
            }
        }
        catch(InvalidDataException){return null;}
        catch(ArgumentException){return null;}
        catch(KeyNotFoundException){return null;}
        catch(InvalidOperationException){return null;}
    }

    /// <summary>Apply a checked text-only snapshot with exact original topology, one Undo and no scene/file writes.</summary>
    internal bool ApplyStagedConversationText(ForgeSceneManifest scene,StagedConversationTextShape shape,StagedConversationText values)
    {
        if(!ReferenceEquals(shape.Source,Document)||StagedConversationTexts(scene).SingleOrDefault(s=>s.Entry==shape.Entry) is not {} current||
            current.Trigger!=shape.Trigger||!current.Lines.SequenceEqual(shape.Lines)||!values.IsValid||values.Lines.Length!=current.Lines.Length)
            throw new InvalidOperationException(EditorLocalization.Get("ScriptStagesEditUnsupported"));
        var changes=current.Changes(values);
        if(changes.Length==0)return false;
        var patch=changes.ToDictionary(change=>change.NodeId);
        var candidate=Document with{Nodes=Document.Nodes.Select(node=>patch.TryGetValue(node.Id,out var change)?node with
        {Properties=new Dictionary<string,JsonElement>(node.Properties){["text"]=JsonSerializer.SerializeToElement(change.After)}}:node).ToArray()};
        var checkedDraft=new SceneGraphDraft(candidate,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        _=checkedDraft.Compile();Change(candidate);return true;
    }
}
