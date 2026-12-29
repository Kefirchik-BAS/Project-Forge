using ProjectForge.VisualLogic;
using System.Globalization;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Optional matching HUD caption settings, tied to the same objective key and original threshold.</summary>
internal sealed record ObjectiveHudEdit(Guid Entry,string Initial,string Progress,string Ready)
{
    internal MissionHudRecipeSettings Apply(MissionHudEditShape shape,int threshold)=>shape.Initial with
    {Threshold=threshold,InitialText=Initial,ProgressText=Progress,ReadyText=Ready};
}
internal sealed record ObjectiveGateEditValues(int Threshold,string Hint,string Success,ObjectiveHudEdit? Hud=null,CollectionObjectiveEditValues? Collection=null)
{
    internal bool IsValid=>Threshold is >=1 and <=1_000_000&&Hint is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(Hint)&&
        Success is {Length:>0 and <=280}&&!string.IsNullOrWhiteSpace(Success);
}
internal sealed record ObjectiveGateEditShape(GraphDocument Source,Guid Trigger,Guid Entry,Guid Condition,Guid Failure,Guid Success,
    string Key,int Threshold,string Hint,string FailureFormat,ObjectiveGateAction Action,Guid? Destination,HashSet<Guid> Nodes)
{
    internal ObjectiveGateEditValues Initial=>new(Threshold,Hint,SceneGraphDraft.ReadValue(Source.Nodes.Single(n=>n.Id==Success),"text"));
    internal string FailurePrefix(ObjectiveGateEditValues values)=>string.Format(CultureInfo.InvariantCulture,FailureFormat,values.Hint,values.Threshold);
    internal int ChangedCount(ObjectiveGateEditValues values)=>
        (values.Threshold==Threshold?0:1)+(values.Hint==Hint?0:1)+(values.Success==Initial.Success?0:1);
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _objectiveEditSource;
    private ForgeSceneManifest? _objectiveEditScene;
    private ObjectiveGateEditShape[] _objectiveEditShapes=[];

    /// <summary>Recognize only complete generated single-counter gates.</summary>
    internal ObjectiveGateEditShape[] ObjectiveGateEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_objectiveEditSource,Document)&&ReferenceEquals(_objectiveEditScene,scene))return _objectiveEditShapes;
        _objectiveEditSource=Document;_objectiveEditScene=scene;
        return _objectiveEditShapes=Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter).Select(n=>RecognizeObjectiveGateEdit(scene,n)).OfType<ObjectiveGateEditShape>().ToArray();
    }

    private ObjectiveGateEditShape? RecognizeObjectiveGateEdit(ForgeSceneManifest scene,GraphNode entry)
    {
        var doc=Document;
        try
        {
            void Require(bool ok){if(!ok)throw new InvalidDataException();}
            var nodes=doc.Nodes.ToDictionary(n=>n.Id);var edges=new HashSet<GraphConnection>();
            GraphNode Out(GraphNode from,string port="out")
            {
                var found=doc.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).Take(2).ToArray();
                if(found is not [var edge]||edge.ToPortId!="in"||!nodes.TryGetValue(edge.ToNodeId,out var target))throw new InvalidDataException();
                edges.Add(edge);return target;
            }
            GraphNode Next(GraphNode from,string type,string port="out")=>Out(from,port) is {} target&&target.NodeTypeId==type?target:throw new InvalidDataException();
            Guid trigger=ReadId(entry,"entity_id")??throw new InvalidDataException();
            Require(_triggers.Contains(trigger)&&_sceneEntities.Contains(trigger)&&scene.Entities.Any(e=>e.Id==trigger&&ObjectiveGateSettings.SupportsEntity(e))&&
                doc.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&ReadId(n,"entity_id")==trigger)==1);
            var condition=Next(entry,GraphNodeTypes.BranchSessionInt);string key=ReadValue(condition,"key");
            Require(CollectibleScriptSettings.IsCounterKey(key)&&ReadValue(condition,"operation")=="ge");
            if(!int.TryParse(ReadValue(condition,"value"),NumberStyles.Integer,CultureInfo.InvariantCulture,out int threshold)||threshold is <1 or >1_000_000)return null;
            var success=Next(condition,GraphNodeTypes.Message,"true");var terminal=Out(success);
            ObjectiveGateAction action;Guid? destination=null;
            if(terminal.NodeTypeId==GraphNodeTypes.Win)action=ObjectiveGateAction.Win;
            else if(terminal.NodeTypeId==GraphNodeTypes.ChangeScene)
            {
                action=ObjectiveGateAction.ChangeScene;destination=ReadId(terminal,"scene_id");Require(destination is Guid id&&_sceneTargets.Contains(id)&&id!=scene.SceneId);
            }
            else return null;
            _=Next(terminal,GraphNodeTypes.End);
            var read=Next(condition,GraphNodeTypes.LoadSessionInt,"false");Guid local=ReadId(read,"variable_id")??throw new InvalidDataException();
            var fail=Next(read,GraphNodeTypes.MessageInt);_=Next(fail,GraphNodeTypes.End);
            Require(ReadValue(read,"key")==key&&ReadId(fail,"variable_id")==local&&doc.Variables.Any(v=>v.Id==local&&v.Exposed!=true&&v.DefaultValue is {} raw&&raw.TryGetInt32(out int initial)&&initial==0)&&
                doc.Nodes.Where(n=>ReadId(n,"variable_id")==local).Select(n=>n.Id).ToHashSet().SetEquals([read.Id,fail.Id])&&
                !doc.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&n.Properties.TryGetValue("outputs",out var outputs)&&outputs.ValueKind==JsonValueKind.Object&&
                    outputs.EnumerateObject().Any(p=>p.Value.ValueKind==JsonValueKind.String&&Guid.TryParse(p.Value.GetString(),out var target)&&target==local)));
            var recognized=edges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
            Require(recognized.Count==8&&!doc.Connections.Any(e=>(recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId))&&!edges.Contains(e)));
            const string marker="\u0001";
            string text=ReadValue(fail,"text");
            foreach(string format in EditorLocalization.DialogVariants("ScriptObjectiveProgress"))
            {
                string sample=string.Format(CultureInfo.InvariantCulture,format,marker,threshold);
                int offset=sample.IndexOf(marker,StringComparison.Ordinal);if(offset!=0)continue;
                string suffix=sample[marker.Length..];
                if(!text.EndsWith(suffix,StringComparison.Ordinal)||text.Length<=suffix.Length)continue;
                string hint=text[..^suffix.Length];
                var shape=new ObjectiveGateEditShape(doc,trigger,entry.Id,condition.Id,fail.Id,success.Id,key,threshold,hint,format,action,destination,recognized);
                if(shape.Initial.IsValid)return shape;
            }
            return null;
        }
        catch(InvalidDataException){return null;}catch(ArgumentException){return null;}catch(InvalidOperationException){return null;}
    }

    /// <summary>Only exact single-key HUDs with the currently matching threshold can be opted into synchronization.</summary>
    internal MissionHudEditShape[] LinkedObjectiveHuds(ForgeSceneManifest scene,ObjectiveGateEditShape shape)=>
        MissionHudEdits(scene).Where(h=>!h.TwoKeys&&h.ReadyKey==shape.Key&&h.Initial.Threshold==shape.Threshold).ToArray();

    /// <summary>Patch only explicit literals in a checked private source; one graph history entry.</summary>
    internal bool ApplyObjectiveGateEdit(ForgeSceneManifest scene,ObjectiveGateEditShape shape,ObjectiveGateEditValues values)
    {
        if(values.Collection is not null)return ApplyCollectionObjectiveEdit(scene,shape,values);
        if(!ReferenceEquals(shape.Source,Document)||ObjectiveGateEdits(scene).SingleOrDefault(s=>s.Entry==shape.Entry) is not {} current||current.Trigger!=shape.Trigger||!values.IsValid)
            throw new InvalidOperationException(EditorLocalization.Get("ScriptObjectiveEditUnsupported"));
        var patch=new Dictionary<Guid,(string Property,JsonElement Value)>();
        if(values.Threshold!=current.Threshold)patch.Add(current.Condition,("value",JsonSerializer.SerializeToElement(values.Threshold)));
        if(values.Threshold!=current.Threshold||values.Hint!=current.Hint)patch.Add(current.Failure,("text",JsonSerializer.SerializeToElement(current.FailurePrefix(values))));
        if(values.Success!=current.Initial.Success)patch.Add(current.Success,("text",JsonSerializer.SerializeToElement(values.Success)));
        if(values.Hud is {} edit)
        {
            if(LinkedObjectiveHuds(scene,current).SingleOrDefault(h=>h.Entry==edit.Entry) is not {} hud||!hud.Accepts(edit.Apply(hud,values.Threshold)))
                throw new InvalidOperationException(EditorLocalization.Get("ScriptObjectiveEditUnsupported"));
            foreach(var change in hud.Changes(edit.Apply(hud,values.Threshold)))patch.Add(change.Id,(change.Property,change.After));
        }
        if(patch.Count==0)return false;
        var candidate=Document with{Nodes=Document.Nodes.Select(n=>patch.TryGetValue(n.Id,out var change)?n with
            {Properties=new Dictionary<string,JsonElement>(n.Properties){[change.Property]=change.Value}}:n).ToArray()};
        var checkedDraft=new SceneGraphDraft(candidate,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        _=checkedDraft.Compile();Change(candidate);return true;
    }
}
