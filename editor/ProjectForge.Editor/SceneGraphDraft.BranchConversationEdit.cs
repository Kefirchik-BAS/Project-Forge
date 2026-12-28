using System.Globalization;
using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Only existing text and physical key literals may change. The shared decision and HUD identities remain immutable.</summary>
internal sealed record BranchConversationEdit(string Prompt,string First,string Second,string Outside,string Unknown,string? FirstKey,string? SecondKey)
{
    internal bool IsValid=>new[]{Prompt,First,Second,Outside,Unknown}.All(text=>text is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(text))&&
        (FirstKey is null||GraphInputKeys.IsSupported(FirstKey))&&(SecondKey is null||GraphInputKeys.IsSupported(SecondKey))&&
        (FirstKey is null||FirstKey!=SecondKey);
}

internal sealed record BranchConversationEditShape(GraphDocument Source,Guid Entry,Guid Trigger,string StateKey,Guid Prompt,Guid First,Guid Second,Guid Outside,Guid Unknown,
    Guid? FirstKeyNode,Guid? SecondKeyNode,Guid? FirstButton,Guid? SecondButton,string[] FreeKeys,HashSet<Guid> Nodes)
{
    private string Read(Guid id,string property)=>SceneGraphDraft.ReadValue(Source.Nodes.Single(n=>n.Id==id),property);
    internal BranchConversationEdit Initial=>new(Read(Prompt,"text"),Read(First,"text"),Read(Second,"text"),Read(Outside,"text"),Read(Unknown,"text"),
        FirstKeyNode is Guid first?Read(first,"key"):null,SecondKeyNode is Guid second?Read(second,"key"):null);
    internal bool Accepts(BranchConversationEdit values)=>values.IsValid&&FirstKeyNode.HasValue==(values.FirstKey is not null)&&SecondKeyNode.HasValue==(values.SecondKey is not null)&&
        (values.FirstKey is null||FreeKeys.Contains(values.FirstKey,StringComparer.Ordinal))&&(values.SecondKey is null||FreeKeys.Contains(values.SecondKey,StringComparer.Ordinal));
    /// <summary>Exact property mutations for changed literals only.</summary>
    internal (Guid Id,string Property,string Before,string After)[] Changes(BranchConversationEdit values)
    {
        var result=new List<(Guid,string,string,string)>();
        Add(Prompt,"text",values.Prompt);Add(First,"text",values.First);Add(Second,"text",values.Second);Add(Outside,"text",values.Outside);Add(Unknown,"text",values.Unknown);
        if(FirstKeyNode is Guid first&&values.FirstKey is string firstKey)Add(first,"key",firstKey);
        if(SecondKeyNode is Guid second&&values.SecondKey is string secondKey)Add(second,"key",secondKey);
        return result.ToArray();
        void Add(Guid id,string property,string value){string before=Read(id,property);if(before!=value)result.Add((id,property,before,value));}
    }
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _branchEditSource;
    private ForgeSceneManifest? _branchEditScene;
    private BranchConversationEditShape[] _branchEditShapes=[];

    /// <summary>Recognize only changed scene/draft snapshots, never infer a choice from captions or layout.</summary>
    internal BranchConversationEditShape[] BranchConversationEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_branchEditSource,Document)&&ReferenceEquals(_branchEditScene,scene))return _branchEditShapes;
        _branchEditSource=Document;_branchEditScene=scene;
        _branchEditShapes=Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter).Select(n=>RecognizeBranchConversationEdit(scene,n)).OfType<BranchConversationEditShape>().ToArray();
        return _branchEditShapes;
    }

    /// <summary>Verify all entry, exit, input, shared choice and terminal edges together with exact writer ownership.</summary>
    private BranchConversationEditShape? RecognizeBranchConversationEdit(ForgeSceneManifest scene,GraphNode entry)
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
            Require(document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&ReadId(n,"entity_id")==trigger)==1);
            var enterSet=Next(entry,GraphNodeTypes.SetInt);Guid inside=Ref(enterSet,"variable_id");
            Require(Number(enterSet,"value")==1&&document.Variables.Any(v=>v.Id==inside&&v.Exposed!=true&&v.DefaultValue is {} value&&value.TryGetInt32(out int initial)&&initial==0));
            var exit=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerExit&&ReadId(n,"entity_id")==trigger));
            var exitSet=Next(exit,GraphNodeTypes.SetInt);Require(Ref(exitSet,"variable_id")==inside&&Number(exitSet,"value")==0);var exitEnd=Next(exitSet,GraphNodeTypes.End);
            Require(!document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&n.Properties.TryGetValue("outputs",out var outputs)&&outputs.ValueKind==JsonValueKind.Object&&
                outputs.EnumerateObject().Any(p=>p.Value.ValueKind==JsonValueKind.String&&p.Value.TryGetGuid(out var destination)&&destination==inside)));
            var unchosen=Next(enterSet,GraphNodeTypes.BranchSessionInt);
            string state=ReadValue(unchosen,"key");Require(CollectibleScriptSettings.IsCounterKey(state));Check(unchosen,0);
            var prompt=Next(unchosen,GraphNodeTypes.Message,"true");var done=Next(prompt,GraphNodeTypes.End);
            var wasFirst=Next(unchosen,GraphNodeTypes.BranchSessionInt,"false");Check(wasFirst,1);
            var first=Next(wasFirst,GraphNodeTypes.Message,"true");
            var wasSecond=Next(wasFirst,GraphNodeTypes.BranchSessionInt,"false");Check(wasSecond,2);
            var second=Next(wasSecond,GraphNodeTypes.Message,"true");var unknown=Next(wasSecond,GraphNodeTypes.Message,"false");
            foreach(var message in new[]{first,second,unknown})Require(Next(message,GraphNodeTypes.End).Id==done.Id);
            var nearNodes=document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchIntEq&&ReadId(n,"variable_id")==inside).ToArray();
            Require(nearNodes.Length==2&&nearNodes.All(n=>Number(n,"value")==1));
            Require(document.Nodes.Where(n=>ReadId(n,"variable_id")==inside).Select(n=>n.Id).ToHashSet().SetEquals(nearNodes.Select(n=>n.Id).Concat([enterSet.Id,exitSet.Id])));
            var writes=new HashSet<Guid>();var branches=new Dictionary<int,(Guid? KeyNode,Guid? Button)>();Guid? outside=null;
            foreach(var near in nearNodes)
            {
                var inputs=document.Connections.Where(e=>e.ToNodeId==near.Id).Select(e=>nodes[e.FromNodeId]).ToArray();
                Require(inputs.Length is >=1 and <=2&&inputs.Select(n=>n.NodeTypeId).Distinct().Count()==inputs.Length);
                Guid? keyNode=null,button=null;
                foreach(var input in inputs)
                {
                    Require(Out(input).Id==near.Id);
                    if(input.NodeTypeId==GraphNodeTypes.KeyDown){keyNode=input.Id;Require(GraphInputKeys.IsSupported(ReadValue(input,"key")));}
                    else if(input.NodeTypeId==GraphNodeTypes.UiClick){button=Ref(input,"button_id");Require(_sceneButtons.Contains(button.Value));}
                    else throw new InvalidDataException();
                }
                var away=Next(near,GraphNodeTypes.Message,"false");outside??=away.Id;
                Require(away.Id==outside&&Next(away,GraphNodeTypes.End).Id==done.Id);
                var condition=Next(near,GraphNodeTypes.BranchSessionInt,"true");Check(condition,0);
                var write=Next(condition,GraphNodeTypes.CommandSessionInt,"true");int branch=Number(write,"value");
                Require(branch is 1 or 2&&ReadValue(write,"operation")=="set"&&ReadValue(write,"key")==state&&writes.Add(write.Id)&&branches.TryAdd(branch,(keyNode,button)));
                Require(Next(write,GraphNodeTypes.Message).Id==(branch==1?first.Id:second.Id));
                var checkFirst=Next(condition,GraphNodeTypes.BranchSessionInt,"false");Check(checkFirst,1);
                Require(Next(checkFirst,GraphNodeTypes.Message,"true").Id==first.Id);
                var checkSecond=Next(checkFirst,GraphNodeTypes.BranchSessionInt,"false");Check(checkSecond,2);
                Require(Next(checkSecond,GraphNodeTypes.Message,"true").Id==second.Id&&Next(checkSecond,GraphNodeTypes.Message,"false").Id==unknown.Id);
            }
            Require(outside.HasValue&&new[]{prompt.Id,first.Id,second.Id,unknown.Id,outside.GetValueOrDefault()}.Distinct().Count()==5&&done.Id!=exitEnd.Id);
            Require(document.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt&&ReadValue(n,"key")==state)
                .Select(n=>n.Id).ToHashSet().SetEquals(writes));
            Require(!SceneSessionKeyCatalog.Collect(document,SceneHud.Read(scene),scene.Entities).Any(k=>k.Key==state&&k.BehaviourWrites>0));
            var recognized=edges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
            Require(!document.Connections.Any(e=>(recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId))&&!edges.Contains(e)));
            var a=branches[1];var b=branches[2];
            Require(a.Button is null||a.Button!=b.Button);
            Require(recognized.Count==24+new[]{a.KeyNode,b.KeyNode,a.Button,b.Button}.Count(id=>id.HasValue));
            var other=document with{Nodes=document.Nodes.Where(n=>n.Id!=a.KeyNode&&n.Id!=b.KeyNode).ToArray()};
            var free=QuestTurnInSettings.AvailableKeys(scene,other);
            var usedButtons=SceneHud.Read(scene).Buttons.Where(x=>new[]{a.Button,b.Button}.Contains(x.Id)).Select(x=>x.Id).ToHashSet();
            Require(new[]{a.Button,b.Button}.OfType<Guid>().All(usedButtons.Contains)&&!document.Nodes.Any(n=>!recognized.Contains(n.Id)&&n.NodeTypeId==GraphNodeTypes.UiClick&&ReadId(n,"button_id") is Guid id&&usedButtons.Contains(id)));
            var shape=new BranchConversationEditShape(document,entry.Id,trigger,state,prompt.Id,first.Id,second.Id,outside.GetValueOrDefault(),unknown.Id,a.KeyNode,b.KeyNode,a.Button,b.Button,free,recognized);
            return shape.Accepts(shape.Initial)?shape:null;

            void Check(GraphNode node,int value)=>Require(ReadValue(node,"operation")=="eq"&&ReadValue(node,"key")==state&&Number(node,"value")==value);
        }
        catch(InvalidDataException){return null;}
        catch(ArgumentException){return null;}
        catch(KeyNotFoundException){return null;}
        catch(InvalidOperationException){return null;}
    }

    /// <summary>Apply a checked immutable draft. No changes to UUIDs, links, HUD, shared keys or saved state.</summary>
    internal bool ApplyBranchConversationEdit(ForgeSceneManifest scene,BranchConversationEditShape shape,BranchConversationEdit values)
    {
        if(!ReferenceEquals(shape.Source,Document)||BranchConversationEdits(scene).SingleOrDefault(s=>s.Entry==shape.Entry) is not {} current||current.Trigger!=shape.Trigger||!current.Accepts(values))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptBranchEditUnsupported"));
        var changes=current.Changes(values);
        if(changes.Length==0)return false;
        var patch=changes.ToDictionary(change=>change.Id);
        var candidate=Document with{Nodes=Document.Nodes.Select(node=>patch.TryGetValue(node.Id,out var change)?node with
        {Properties=new Dictionary<string,JsonElement>(node.Properties){[change.Property]=JsonSerializer.SerializeToElement(change.After)}}:node).ToArray()};
        var checkedDraft=new SceneGraphDraft(candidate,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        _=checkedDraft.Compile();Change(candidate);return true;
    }
}
