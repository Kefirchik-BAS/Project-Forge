using ProjectForge.VisualLogic;
using System.Globalization;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Exact binary puzzle identity: an existing switch, independent generated lamp and one threshold-one exit.</summary>
internal sealed record SwitchPuzzleEditShape(GraphDocument Source,Guid Entry,Guid Station,Guid Lamp,Guid IndicatorCondition,Guid StateCondition,
    Guid Prompt,Guid OnNode,Guid OffNode,Guid? KeyNode,Guid? ButtonNode,string? Key,Guid? Button,string StateKey,string PromptFormat,
    string[] FreeKeys,Guid[] FreeButtons,ObjectiveGateEditShape Gate,HashSet<Guid> Nodes)
{
    internal SwitchPuzzleEditValues Initial=>new(Key,Button,SceneGraphDraft.ReadValue(Source.Nodes.Single(n=>n.Id==OnNode),"text"),
        SceneGraphDraft.ReadValue(Source.Nodes.Single(n=>n.Id==OffNode),"text"),Gate.Hint,Gate.Initial.Success);
    internal bool Accepts(SwitchPuzzleEditValues values)=>new SharedSwitchSettings(StateKey,values.On,values.Off,values.Key,values.Button).IsValid&&
        (values.Key is not null)==KeyNode.HasValue&&(values.Button.HasValue)==ButtonNode.HasValue&&
        (values.Key is null||FreeKeys.Contains(values.Key,StringComparer.Ordinal))&&
        (!values.Button.HasValue||FreeButtons.Contains(values.Button.Value))&&new ObjectiveGateEditValues(1,values.Hint,values.Success).IsValid;
    internal string Near(SwitchPuzzleEditValues values)=>string.Format(CultureInfo.InvariantCulture,PromptFormat,values.Key??"");
}
internal sealed record SwitchPuzzleEditValues(string? Key,Guid? Button,string On,string Off,string Hint,string Success);

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _switchPuzzleSource;
    private ForgeSceneManifest? _switchPuzzleScene;
    private SwitchPuzzleEditShape[] _switchPuzzleEdits=[];

    /// <summary>Recognize only the complete exact switch/lamp/exit composition; never take over unrelated key writers or events.</summary>
    internal SwitchPuzzleEditShape[] SwitchPuzzleEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_switchPuzzleSource,Document)&&ReferenceEquals(_switchPuzzleScene,scene))return _switchPuzzleEdits;
        _switchPuzzleSource=Document;_switchPuzzleScene=scene;
        var doc=Document;
        if(!doc.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetVisible)||!doc.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.TriggerExit)||
            !doc.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&ReadValue(n,"operation")=="set"))return _switchPuzzleEdits=[];
        // An exact binary writer must provide both set literals for a threshold-one objective key.
        var gates=ObjectiveGateEdits(scene).Where(g=>g.Threshold==1&&doc.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&ReadValue(n,"key")==g.Key&&ReadValue(n,"operation")=="set"&&ReadValue(n,"value")=="0")&&
            doc.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&ReadValue(n,"key")==g.Key&&ReadValue(n,"operation")=="set"&&ReadValue(n,"value")=="1")).ToArray();
        if(gates.Length==0||ScenePlayer.Read(scene).Id is not Guid actorId||
            scene.Entities.SingleOrDefault(e=>e.Id==actorId&&e.Enabled) is not {} actor||SceneBox2D.Read(actor) is not {} actorBody)return _switchPuzzleEdits=[];
        var nodes=doc.Nodes.ToDictionary(n=>n.Id);
        var usage=SceneSessionKeyCatalog.Collect(doc,SceneHud.Read(scene),scene.Entities);
        GraphNode? UniqueOut(GraphNode from,string port="out")=>doc.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).Take(2).ToArray() is [var edge]&&edge.ToPortId=="in"?nodes.GetValueOrDefault(edge.ToNodeId):null;
        bool Compatible(Guid id)=>scene.Entities.SingleOrDefault(e=>e.Id==id&&e.Enabled) is {} entity&&QuestTurnInSettings.SupportsEntity(entity)&&ObjectiveGateSettings.PassiveShape(entity) is {} box&&actorBody.CanCollide(box);
        SwitchPuzzleEditShape? Recognize(GraphNode entry)
        {
            try
            {
                void Require(bool ok){if(!ok)throw new InvalidDataException();}
                var edges=new HashSet<GraphConnection>();
                GraphNode One(IEnumerable<GraphNode> list)=>list.Take(2).ToArray() is [var node]?node:throw new InvalidDataException();
                GraphNode Out(GraphNode from,string port="out")
                {
                    var found=doc.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).Take(2).ToArray();
                    if(found is not [var link]||link.ToPortId!="in"||!nodes.TryGetValue(link.ToNodeId,out var target))throw new InvalidDataException();
                    edges.Add(link);return target;
                }
                GraphNode Next(GraphNode from,string type,string port="out")=>Out(from,port) is {} n&&n.NodeTypeId==type?n:throw new InvalidDataException();
                Guid Ref(GraphNode n,string property)=>ReadId(n,property)??throw new InvalidDataException();
                Guid station=Ref(entry,"entity_id");Require(station!=actorId&&Compatible(station)&&doc.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&ReadId(n,"entity_id")==station)==1);
                var enter=Next(entry,GraphNodeTypes.SetInt);Guid inside=Ref(enter,"variable_id");
                Require(ReadValue(enter,"value")=="1"&&doc.Variables.Any(v=>v.Id==inside&&v.Exposed!=true&&v.DefaultValue is {} raw&&raw.TryGetInt32(out int initial)&&initial==0));
                var prompt=Next(enter,GraphNodeTypes.Message);_=Next(prompt,GraphNodeTypes.End);
                var exit=One(doc.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerExit&&ReadId(n,"entity_id")==station));
                var leave=Next(exit,GraphNodeTypes.SetInt);Require(Ref(leave,"variable_id")==inside&&ReadValue(leave,"value")=="0");_=Next(leave,GraphNodeTypes.End);
                var near=One(doc.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchIntEq&&ReadId(n,"variable_id")==inside));Require(ReadValue(near,"value")=="1");
                Require(doc.Nodes.Where(n=>ReadId(n,"variable_id")==inside).Select(n=>n.Id).ToHashSet().SetEquals([enter.Id,leave.Id,near.Id])&&
                    !doc.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&n.Properties.TryGetValue("outputs",out var outputs)&&outputs.ValueKind==JsonValueKind.Object&&
                        outputs.EnumerateObject().Any(p=>p.Value.ValueKind==JsonValueKind.String&&p.Value.TryGetGuid(out var destination)&&destination==inside)));
                var inputs=doc.Connections.Where(e=>e.ToNodeId==near.Id).Select(e=>nodes[e.FromNodeId]).ToArray();
                Require(inputs.Length is >=1 and <=2&&inputs.Select(n=>n.NodeTypeId).Distinct().Count()==inputs.Length);
                Guid? keyNode=null,buttonNode=null,button=null;string? key=null;
                foreach(var input in inputs)
                {
                    Require(Out(input).Id==near.Id);
                    if(input.NodeTypeId==GraphNodeTypes.KeyDown){keyNode=input.Id;key=ReadValue(input,"key");Require(GraphInputKeys.IsSupported(key));}
                    else if(input.NodeTypeId==GraphNodeTypes.UiClick){buttonNode=input.Id;button=Ref(input,"button_id");Require(_sceneButtons.Contains(button.Value));}
                    else return null;
                }
                string format=EditorLocalization.DialogVariants(key is null?"ScriptSwitchNearButton":button.HasValue?"ScriptSwitchNearBoth":"ScriptSwitchNearKey")
                    .SingleOrDefault(f=>string.Format(CultureInfo.InvariantCulture,f,key??"")==ReadValue(prompt,"text"))??throw new InvalidDataException();
                var outside=Next(near,GraphNodeTypes.Message,"false");Require(EditorLocalization.DialogVariants("ScriptSwitchOutside").Contains(ReadValue(outside,"text")));
                var done=Next(outside,GraphNodeTypes.End);
                var state=Next(near,GraphNodeTypes.BranchSessionInt,"true");string stock=ReadValue(state,"key");
                Require(CollectibleScriptSettings.IsCounterKey(stock)&&ReadValue(state,"operation")=="eq"&&ReadValue(state,"value")=="0");
                var turnOn=Next(state,GraphNodeTypes.CommandSessionInt,"true");var turnOff=Next(state,GraphNodeTypes.CommandSessionInt,"false");
                Require(ReadValue(turnOn,"key")==stock&&ReadValue(turnOn,"operation")=="set"&&ReadValue(turnOn,"value")=="1"&&
                    ReadValue(turnOff,"key")==stock&&ReadValue(turnOff,"operation")=="set"&&ReadValue(turnOff,"value")=="0"&&
                    !usage.Any(k=>k.Key==stock&&k.BehaviourWrites>0)&&
                    doc.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt&&ReadValue(n,"key")==stock)
                        .Select(n=>n.Id).ToHashSet().SetEquals([turnOn.Id,turnOff.Id]));
                var on=Next(turnOn,GraphNodeTypes.Message);var off=Next(turnOff,GraphNodeTypes.Message);
                Require(Next(on,GraphNodeTypes.End).Id==done.Id&&Next(off,GraphNodeTypes.End).Id==done.Id);
                var recognized=edges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
                Require(recognized.Count==15+inputs.Length&&!doc.Connections.Any(e=>(recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId))&&!edges.Contains(e)));
                var gate= gates.SingleOrDefault(g=>g.Key==stock)??throw new InvalidDataException();
                Require(gate.Trigger!=station&&gate.Trigger!=actorId&&Compatible(gate.Trigger));
                // Reuse the exact W573 read-only indicator matcher, then require its positive threshold-one lamp branch.
                var lamps=new List<(Guid Target,Guid Condition,Guid[] Nodes)>();
                foreach(var fn in LocalFunctions())
                {
                    if(!nodes.TryGetValue(fn.EntryNodeId,out var fnEntry)||UniqueOut(fnEntry) is not {NodeTypeId:GraphNodeTypes.BranchSessionInt} condition||
                        ReadValue(condition,"key")!=stock||ReadValue(condition,"value")!="1"||
                        UniqueOut(condition,"true") is not {NodeTypeId:GraphNodeTypes.SetVisible} met||
                        UniqueOut(condition,"false") is not {NodeTypeId:GraphNodeTypes.SetVisible} unmet||
                        ReadId(met,"entity_id") is not Guid lamp||lamp==station||lamp==gate.Trigger||
                        !met.Properties.TryGetValue("visible",out var visible)||visible.ValueKind!=JsonValueKind.True||
                        doc.Nodes.FirstOrDefault(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&ReadId(n,"function_id")==fn.Id) is not {} call||
                        !CanSkipPickupPresentationCall(scene,call,nodes)||
                        doc.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.SetVisible&&ReadId(n,"entity_id")==lamp)!=2)continue;
                    lamps.Add((lamp,condition.Id,[fnEntry.Id,condition.Id,met.Id,unmet.Id]));
                }
                Require(lamps.Count==1);var indicator=lamps[0];
                Require(doc.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchSessionInt&&ReadValue(n,"key")==stock).Select(n=>n.Id).ToHashSet()
                    .SetEquals([state.Id,gate.Condition,indicator.Condition]));
                var other=doc with{Nodes=doc.Nodes.Where(n=>n.Id!=keyNode&&n.Id!=buttonNode).ToArray()};
                var freeKeys=QuestTurnInSettings.AvailableKeys(scene,other);var freeButtons=QuestTurnInSettings.AvailableButtons(scene,other).Select(b=>b.Id).ToArray();
                recognized.UnionWith(gate.Nodes);recognized.UnionWith(indicator.Nodes);
                var shape=new SwitchPuzzleEditShape(doc,entry.Id,station,indicator.Target,indicator.Condition,state.Id,prompt.Id,on.Id,off.Id,keyNode,buttonNode,key,button,stock,format,freeKeys,freeButtons,gate,recognized);
                return shape.Accepts(shape.Initial)?shape:null;
            }
            catch(InvalidDataException){return null;}catch(ArgumentException){return null;}catch(InvalidOperationException){return null;}catch(KeyNotFoundException){return null;}
        }
        return _switchPuzzleEdits=doc.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter).Select(Recognize).OfType<SwitchPuzzleEditShape>().ToArray();
    }

    /// <summary>Change only exact input and caption literals in one Undo; binary state, lamp, gate and scene bindings remain unchanged.</summary>
    internal bool ApplySwitchPuzzleEdit(ForgeSceneManifest scene,SwitchPuzzleEditShape shape,SwitchPuzzleEditValues values)
    {
        if(!ReferenceEquals(shape.Source,Document)||SwitchPuzzleEdits(scene).SingleOrDefault(s=>s.Entry==shape.Entry) is not {} current||current.Station!=shape.Station||current.Lamp!=shape.Lamp||
            current.Gate.Entry!=shape.Gate.Entry||!current.Accepts(values))throw new InvalidOperationException(EditorLocalization.Get("GraphSwitchPuzzleEditInvalid"));
        var before=current.Initial;var patch=new Dictionary<Guid,(string Property,JsonElement Value)>();
        void Text(Guid id,string property,string value)=>patch.Add(id,(property,JsonSerializer.SerializeToElement(value)));
        if(values.Key!=before.Key&&current.KeyNode is Guid key){Text(key,"key",values.Key!);Text(current.Prompt,"text",current.Near(values));}
        if(values.Button!=before.Button&&current.ButtonNode is Guid button)patch.Add(button,("button_id",JsonSerializer.SerializeToElement(values.Button!.Value)));
        if(values.On!=before.On)Text(current.OnNode,"text",values.On);
        if(values.Off!=before.Off)Text(current.OffNode,"text",values.Off);
        if(values.Hint!=before.Hint)Text(current.Gate.Failure,"text",current.Gate.FailurePrefix(new(1,values.Hint,values.Success)));
        if(values.Success!=before.Success)Text(current.Gate.Success,"text",values.Success);
        if(patch.Count==0)return false;
        var candidate=Document with{Nodes=Document.Nodes.Select(n=>patch.TryGetValue(n.Id,out var change)?n with
            {Properties=new Dictionary<string,JsonElement>(n.Properties){[change.Property]=change.Value}}:n).ToArray()};
        var checkedDraft=new SceneGraphDraft(candidate,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        _=checkedDraft.Compile();Change(candidate);return true;
    }
}
