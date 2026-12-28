using ProjectForge.VisualLogic;
using System.Globalization;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Exact read-only proximity portal; saved stock, trigger, input mode and HUD identity stay fixed.</summary>
internal sealed record LockedPortalEditShape(GraphDocument Source,Guid Entry,Guid Trigger,Guid Condition,Guid Failure,Guid Transition,Guid Prompt,
    Guid? KeyNode,string? Key,Guid? Button,string CounterKey,int Required,string Hint,string FailureFormat,string PromptFormat,Guid Destination,
    string[] FreeKeys,HashSet<Guid> Nodes)
{
    internal LockedPortalSettings Initial=>new(CounterKey,Required,Hint,Key,Button,Destination);
    internal bool Accepts(LockedPortalSettings values,IReadOnlySet<Guid> targets)=>values.IsValid&&values.CounterKey==CounterKey&&values.Button==Button&&
        (values.Key is not null)==KeyNode.HasValue&&(values.Key is null||FreeKeys.Contains(values.Key,StringComparer.Ordinal))&&targets.Contains(values.Destination);
    internal string FailurePrefix(LockedPortalSettings values)=>string.Format(CultureInfo.InvariantCulture,FailureFormat,values.BlockMessage,values.Required);
    internal string NearPrompt(LockedPortalSettings values)=>string.Format(CultureInfo.InvariantCulture,PromptFormat,values.Key??"");
    internal int ChangedCount(LockedPortalSettings values)=>(values.Required==Required?0:1)+(values.BlockMessage==Hint?0:1)+(values.Key==Key?0:1)+(values.Destination==Destination?0:1);
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _lockedPortalEditSource;
    private ForgeSceneManifest? _lockedPortalEditScene;
    private LockedPortalEditShape[] _lockedPortalEditShapes=[];

    /// <summary>Recognize only complete independent generated proximity portals.</summary>
    internal LockedPortalEditShape[] LockedPortalEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_lockedPortalEditSource,Document)&&ReferenceEquals(_lockedPortalEditScene,scene))return _lockedPortalEditShapes;
        _lockedPortalEditSource=Document;_lockedPortalEditScene=scene;
        return _lockedPortalEditShapes=Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter).Select(n=>RecognizeLockedPortalEdit(scene,n)).OfType<LockedPortalEditShape>().ToArray();
    }

    private LockedPortalEditShape? RecognizeLockedPortalEdit(ForgeSceneManifest scene,GraphNode entry)
    {
        var doc=Document;
        try
        {
            void Require(bool ok){if(!ok)throw new InvalidDataException();}
            var nodes=doc.Nodes.ToDictionary(n=>n.Id);var edges=new HashSet<GraphConnection>();
            GraphNode One(IEnumerable<GraphNode> list)=>list.Take(2).ToArray() is [var item]?item:throw new InvalidDataException();
            GraphNode Out(GraphNode from,string port="out")
            {
                var found=doc.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).Take(2).ToArray();
                if(found is not [var edge]||edge.ToPortId!="in"||!nodes.TryGetValue(edge.ToNodeId,out var target))throw new InvalidDataException();
                edges.Add(edge);return target;
            }
            GraphNode Next(GraphNode from,string type,string port="out")=>Out(from,port) is {} target&&target.NodeTypeId==type?target:throw new InvalidDataException();
            Guid Ref(GraphNode n,string property)=>ReadId(n,property)??throw new InvalidDataException();
            int Number(GraphNode n,string property)=>int.TryParse(ReadValue(n,property),NumberStyles.Integer,CultureInfo.InvariantCulture,out int v)?v:throw new InvalidDataException();
            bool Initial(Guid id)=>doc.Variables.Any(v=>v.Id==id&&v.Exposed!=true&&v.DefaultValue is {} raw&&raw.TryGetInt32(out int initial)&&initial==0);
            Guid trigger=Ref(entry,"entity_id");
            Require(_triggers.Contains(trigger)&&_sceneEntities.Contains(trigger)&&scene.Entities.Any(e=>e.Id==trigger&&QuestTurnInSettings.SupportsEntity(e))&&
                doc.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&ReadId(n,"entity_id")==trigger)==1);
            var enter=Next(entry,GraphNodeTypes.SetInt);Guid inside=Ref(enter,"variable_id");Require(Initial(inside)&&Number(enter,"value")==1);
            var prompt=Next(enter,GraphNodeTypes.Message);_=Next(prompt,GraphNodeTypes.End);
            var exit=One(doc.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerExit&&ReadId(n,"entity_id")==trigger));
            var leave=Next(exit,GraphNodeTypes.SetInt);Require(Ref(leave,"variable_id")==inside&&Number(leave,"value")==0);_=Next(leave,GraphNodeTypes.End);
            var near=One(doc.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchIntEq&&ReadId(n,"variable_id")==inside));Require(Number(near,"value")==1);
            Require(doc.Nodes.Where(n=>ReadId(n,"variable_id")==inside).Select(n=>n.Id).ToHashSet().SetEquals([enter.Id,leave.Id,near.Id]));
            var inputs=doc.Connections.Where(e=>e.ToNodeId==near.Id).Select(e=>nodes[e.FromNodeId]).ToArray();
            Require(inputs.Length is >=1 and <=2&&inputs.Select(n=>n.NodeTypeId).Distinct().Count()==inputs.Length);
            Guid? keyNode=null,button=null;string? key=null;
            foreach(var input in inputs)
            {
                Require(Out(input).Id==near.Id);
                if(input.NodeTypeId==GraphNodeTypes.KeyDown){keyNode=input.Id;key=ReadValue(input,"key");Require(GraphInputKeys.IsSupported(key));}
                else if(input.NodeTypeId==GraphNodeTypes.UiClick){button=Ref(input,"button_id");Require(_sceneButtons.Contains(button.Value));}
                else return null;
            }
            string promptFormat=EditorLocalization.DialogVariants(key is null?"ScriptLockedPortalNearButton":button.HasValue?"ScriptLockedPortalNearBoth":"ScriptLockedPortalNearKey")
                .SingleOrDefault(format=>string.Format(CultureInfo.InvariantCulture,format,key??"")==ReadValue(prompt,"text"))??throw new InvalidDataException();
            var outside=Next(near,GraphNodeTypes.Message,"false");var end=Next(outside,GraphNodeTypes.End);
            var condition=Next(near,GraphNodeTypes.BranchSessionInt,"true");string stock=ReadValue(condition,"key");int required=Number(condition,"value");
            Require(CollectibleScriptSettings.IsCounterKey(stock)&&ReadValue(condition,"operation")=="ge"&&required is >=1 and <=1_000_000);
            var read=Next(condition,GraphNodeTypes.LoadSessionInt,"false");Guid amount=Ref(read,"variable_id");Require(amount!=inside&&Initial(amount)&&ReadValue(read,"key")==stock);
            var missing=Next(read,GraphNodeTypes.MessageInt);Require(Ref(missing,"variable_id")==amount&&Next(missing,GraphNodeTypes.End).Id==end.Id);
            Require(doc.Nodes.Where(n=>ReadId(n,"variable_id")==amount).Select(n=>n.Id).ToHashSet().SetEquals([read.Id,missing.Id])&&
                !doc.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&n.Properties.TryGetValue("outputs",out var outputs)&&outputs.ValueKind==JsonValueKind.Object&&
                    outputs.EnumerateObject().Any(p=>p.Value.ValueKind==JsonValueKind.String&&p.Value.TryGetGuid(out var destination)&&(destination==inside||destination==amount))));
            var transition=Next(condition,GraphNodeTypes.ChangeScene,"true");Guid target=Ref(transition,"scene_id");
            Require(_sceneTargets.Contains(target)&&target!=scene.SceneId&&Next(transition,GraphNodeTypes.End).Id==end.Id);
            var recognized=edges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
            Require(recognized.Count==14+inputs.Length&&!doc.Connections.Any(e=>(recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId))&&!edges.Contains(e)));
            var other=doc with{Nodes=doc.Nodes.Where(n=>n.Id!=keyNode).ToArray()};var free=QuestTurnInSettings.AvailableKeys(scene,other);
            Require(key is null||free.Contains(key,StringComparer.Ordinal));
            const string marker="\u0001";string failure=ReadValue(missing,"text");
            foreach(string format in EditorLocalization.DialogVariants("ScriptObjectiveProgress"))
            {
                string sample=string.Format(CultureInfo.InvariantCulture,format,marker,required);
                if(!sample.StartsWith(marker,StringComparison.Ordinal))continue;
                string suffix=sample[marker.Length..];if(!failure.EndsWith(suffix,StringComparison.Ordinal)||failure.Length<=suffix.Length)continue;
                string hint=failure[..^suffix.Length];
                var shape=new LockedPortalEditShape(doc,entry.Id,trigger,condition.Id,missing.Id,transition.Id,prompt.Id,keyNode,key,button,stock,required,hint,format,promptFormat,target,free,recognized);
                if(shape.Initial.IsValid)return shape;
            }
            return null;
        }
        catch(InvalidDataException){return null;}catch(ArgumentException){return null;}catch(KeyNotFoundException){return null;}catch(InvalidOperationException){return null;}
    }

    /// <summary>Recheck exact topology and identities, then patch only the chosen literals in one Undo.</summary>
    internal bool ApplyLockedPortalEdit(ForgeSceneManifest scene,LockedPortalEditShape shape,LockedPortalSettings values)
    {
        if(!ReferenceEquals(shape.Source,Document)||LockedPortalEdits(scene).SingleOrDefault(s=>s.Entry==shape.Entry) is not {} current||current.Trigger!=shape.Trigger||
            !current.Accepts(values,_sceneTargets)||values.Destination==scene.SceneId)
            throw new InvalidOperationException(EditorLocalization.Get("ScriptLockedPortalEditUnsupported"));
        var patch=new Dictionary<Guid,(string Property,JsonElement Value)>();
        if(values.Required!=current.Required)patch.Add(current.Condition,("value",JsonSerializer.SerializeToElement(values.Required)));
        if(values.Required!=current.Required||values.BlockMessage!=current.Hint)patch.Add(current.Failure,("text",JsonSerializer.SerializeToElement(current.FailurePrefix(values))));
        if(values.Key!=current.Key&&current.KeyNode is Guid keyNode)
        {patch.Add(keyNode,("key",JsonSerializer.SerializeToElement(values.Key)));patch.Add(current.Prompt,("text",JsonSerializer.SerializeToElement(current.NearPrompt(values))));}
        if(values.Destination!=current.Destination)patch.Add(current.Transition,("scene_id",JsonSerializer.SerializeToElement(values.Destination)));
        if(patch.Count==0)return false;
        var candidate=Document with{Nodes=Document.Nodes.Select(n=>patch.TryGetValue(n.Id,out var change)?n with
            {Properties=new Dictionary<string,JsonElement>(n.Properties){[change.Property]=change.Value}}:n).ToArray()};
        var checkedDraft=new SceneGraphDraft(candidate,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        _=checkedDraft.Compile();Change(candidate);return true;
    }
}
