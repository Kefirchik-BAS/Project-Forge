using ProjectForge.VisualLogic;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Reconfigure only the two exact destinations and denied message; the persistent choice stays the same.</summary>
internal sealed record ChoicePortalEditShape(GraphDocument Source,Guid Entry,Guid Trigger,string ChoiceKey,Guid FirstTransition,Guid SecondTransition,
    Guid BlockMessage,Guid FirstDestination,Guid SecondDestination,HashSet<Guid> Nodes)
{
    internal ChoicePortalSettings Initial=>new(ChoiceKey,FirstDestination,SecondDestination,
        SceneGraphDraft.ReadValue(Source.Nodes.Single(n=>n.Id==BlockMessage),"text"));
    internal int ChangedCount(ChoicePortalSettings values)=>(values.FirstScene==FirstDestination?0:1)+(values.SecondScene==SecondDestination?0:1)+
        (values.BlockMessage==Initial.BlockMessage?0:1);
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _choicePortalEditSource;
    private ForgeSceneManifest? _choicePortalEditScene;
    private ChoicePortalEditShape[] _choicePortalEditShapes=[];

    /// <summary>Recognize only the exact existing read-only 1/2 route and reject arbitrary customized logic.</summary>
    internal ChoicePortalEditShape[] ChoicePortalEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_choicePortalEditSource,Document)&&ReferenceEquals(_choicePortalEditScene,scene))return _choicePortalEditShapes;
        _choicePortalEditSource=Document;_choicePortalEditScene=scene;
        _choicePortalEditShapes=Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter).Select(n=>RecognizeChoicePortalEdit(scene,n)).OfType<ChoicePortalEditShape>().ToArray();
        return _choicePortalEditShapes;
    }

    private ChoicePortalEditShape? RecognizeChoicePortalEdit(ForgeSceneManifest scene,GraphNode entry)
    {
        var doc=Document;
        try
        {
            void Require(bool valid){if(!valid)throw new InvalidDataException();}
            var nodes=doc.Nodes.ToDictionary(n=>n.Id);var edges=new HashSet<GraphConnection>();
            GraphNode Out(GraphNode from,string port="out")
            {
                var found=doc.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).Take(2).ToArray();
                if(found is not [var edge]||edge.ToPortId!="in"||!nodes.TryGetValue(edge.ToNodeId,out var target))throw new InvalidDataException();
                edges.Add(edge);return target;
            }
            GraphNode Next(GraphNode from,string type,string port="out")=>Out(from,port) is {} target&&target.NodeTypeId==type?target:throw new InvalidDataException();
            Guid Ref(GraphNode node,string property)=>ReadId(node,property)??throw new InvalidDataException();
            Guid trigger=Ref(entry,"entity_id");
            Require(_triggers.Contains(trigger)&&_sceneEntities.Contains(trigger)&&scene.Entities.Any(e=>e.Id==trigger&&ObjectiveGateSettings.SupportsEntity(e))&&
                doc.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&ReadId(n,"entity_id")==trigger)==1);
            var first=Next(entry,GraphNodeTypes.BranchSessionInt);
            var second=Next(first,GraphNodeTypes.BranchSessionInt,"false");
            string key=ReadValue(first,"key");
            Require(CollectibleScriptSettings.IsCounterKey(key)&&ReadValue(second,"key")==key&&
                ReadValue(first,"operation")=="eq"&&ReadValue(second,"operation")=="eq"&&ReadValue(first,"value")=="1"&&ReadValue(second,"value")=="2");
            var one=Next(first,GraphNodeTypes.ChangeScene,"true");var two=Next(second,GraphNodeTypes.ChangeScene,"true");
            var blocked=Next(second,GraphNodeTypes.Message,"false");var end=Next(blocked,GraphNodeTypes.End);
            Require(Next(one,GraphNodeTypes.End).Id==end.Id&&Next(two,GraphNodeTypes.End).Id==end.Id);
            var recognized=edges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
            Require(recognized.Count==7&&!doc.Connections.Any(e=>(recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId))&&!edges.Contains(e)));
            var shape=new ChoicePortalEditShape(doc,entry.Id,trigger,key,one.Id,two.Id,blocked.Id,Ref(one,"scene_id"),Ref(two,"scene_id"),recognized);
            return shape.Initial.TargetsValid(_sceneTargets)&&shape.FirstDestination!=scene.SceneId&&shape.SecondDestination!=scene.SceneId?shape:null;
        }
        catch(InvalidDataException){return null;}catch(ArgumentException){return null;}catch(KeyNotFoundException){return null;}catch(InvalidOperationException){return null;}
    }

    /// <summary>Recheck the exact untouched topology and target identity, compile then commit one graph history entry.</summary>
    internal bool ApplyChoicePortalEdit(ForgeSceneManifest scene,ChoicePortalEditShape shape,ChoicePortalSettings values)
    {
        if(!ReferenceEquals(shape.Source,Document)||ChoicePortalEdits(scene).SingleOrDefault(h=>h.Entry==shape.Entry) is not {} current||current.Trigger!=shape.Trigger||
            values.ChoiceKey!=current.ChoiceKey||!values.TargetsValid(_sceneTargets)||values.FirstScene==scene.SceneId||values.SecondScene==scene.SceneId)
            throw new InvalidOperationException(EditorLocalization.Get("ScriptChoicePortalEditUnsupported"));
        if(current.ChangedCount(values)==0)return false;
        var patch=new Dictionary<Guid,(string Property,JsonElement Value)>();
        if(values.FirstScene!=current.FirstDestination)patch.Add(current.FirstTransition,("scene_id",JsonSerializer.SerializeToElement(values.FirstScene)));
        if(values.SecondScene!=current.SecondDestination)patch.Add(current.SecondTransition,("scene_id",JsonSerializer.SerializeToElement(values.SecondScene)));
        if(values.BlockMessage!=current.Initial.BlockMessage)patch.Add(current.BlockMessage,("text",JsonSerializer.SerializeToElement(values.BlockMessage)));
        var candidate=Document with{Nodes=Document.Nodes.Select(node=>patch.TryGetValue(node.Id,out var change)?node with
            {Properties=new Dictionary<string,JsonElement>(node.Properties){[change.Property]=change.Value}}:node).ToArray()};
        var checkedDraft=new SceneGraphDraft(candidate,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        _=checkedDraft.Compile();Change(candidate);return true;
    }
}
