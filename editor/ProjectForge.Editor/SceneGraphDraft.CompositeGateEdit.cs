using System.Globalization;
using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Thresholds and feedback only: keys, ALL/ANY topology, destination and saved values stay fixed.</summary>
internal sealed record CompositeGateEditValues(int FirstThreshold,int SecondThreshold,string? FirstHint,string SecondHint,string SuccessText)
{
    internal bool IsValid=>FirstThreshold is >=1 and <=1_000_000&&SecondThreshold is >=1 and <=1_000_000&&
        (FirstHint is null||Valid(FirstHint,160))&&Valid(SecondHint,160)&&Valid(SuccessText,300);
    private static bool Valid(string? text,int max)=>text is {Length:>0}&&text.Length<=max&&!string.IsNullOrWhiteSpace(text);
}

/// <summary>Preserves the authored language of the generated numeric failure suffix, not the current editor locale.</summary>
internal sealed record CompositeFailureEdit(Guid MessageId,string Format,string Hint)
{
    internal string Prefix(string hint,string key,int threshold)=>string.Format(CultureInfo.InvariantCulture,Format,hint,key,threshold);

    /// <summary>Recover only exact generated Russian/English prefix formats; arbitrary custom captions are not overwritten.</summary>
    internal static CompositeFailureEdit? Read(Guid id,string text,string key,int threshold,bool requireBoth)
    {
        const string marker="\u0001";
        foreach(string format in EditorLocalization.DialogVariants(requireBoth?"ScriptCompositeProgress":"ScriptCompositeAnyProgress"))
        {
            string model=string.Format(CultureInfo.InvariantCulture,format,marker,key,threshold);
            int separator=model.IndexOf(marker,StringComparison.Ordinal);
            if(separator<0)continue;
            string before=model[..separator],after=model[(separator+marker.Length)..];
            if(!text.StartsWith(before,StringComparison.Ordinal)||!text.EndsWith(after,StringComparison.Ordinal)||text.Length<before.Length+after.Length)continue;
            string hint=text.Substring(before.Length,text.Length-before.Length-after.Length);
            if(hint is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(hint))return new(id,format,hint);
        }
        return null;
    }
}

internal sealed record CompositeGateEditShape(GraphDocument Source,Guid Entry,Guid Trigger,Guid First,Guid Second,
    string FirstKey,string SecondKey,int FirstThreshold,int SecondThreshold,bool RequireBoth,ObjectiveGateAction Action,Guid? Destination,
    CompositeFailureEdit? FirstFailure,CompositeFailureEdit SecondFailure,Guid Success,HashSet<Guid> Nodes)
{
    internal CompositeGateEditValues Initial=>new(FirstThreshold,SecondThreshold,FirstFailure?.Hint,SecondFailure.Hint,
        SceneGraphDraft.ReadValue(Source.Nodes.Single(n=>n.Id==Success),"text"));
    internal int ChangedCount(CompositeGateEditValues value)
    {
        var before=Initial;
        return (value.FirstThreshold!=before.FirstThreshold?1:0)+(value.SecondThreshold!=before.SecondThreshold?1:0)+
            (value.FirstHint!=before.FirstHint?1:0)+(value.SecondHint!=before.SecondHint?1:0)+(value.SuccessText!=before.SuccessText?1:0);
    }
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _compositeEditSource;
    private ForgeSceneManifest? _compositeEditScene;
    private CompositeGateEditShape[] _compositeEditShapes=[];

    /// <summary>Discover generated composite conditions only on a changed immutable graph/scene snapshot.</summary>
    internal CompositeGateEditShape[] CompositeGateEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_compositeEditSource,Document)&&ReferenceEquals(_compositeEditScene,scene))return _compositeEditShapes;
        _compositeEditSource=Document;_compositeEditScene=scene;
        _compositeEditShapes=Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter).Select(n=>RecognizeCompositeGateEdit(scene,n))
            .OfType<CompositeGateEditShape>().ToArray();
        return _compositeEditShapes;
    }

    /// <summary>Verify the generated conjunction/disjunction, read-only failure snapshots and terminal outcome.</summary>
    private CompositeGateEditShape? RecognizeCompositeGateEdit(ForgeSceneManifest scene,GraphNode entry)
    {
        var document=Document;
        try
        {
            var nodes=document.Nodes.ToDictionary(n=>n.Id);var edges=new HashSet<GraphConnection>();
            void Require(bool valid){if(!valid)throw new InvalidDataException();}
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
            Require(_triggers.Contains(trigger)&&_sceneEntities.Contains(trigger)&&scene.Entities.Any(e=>e.Id==trigger&&ObjectiveGateSettings.SupportsEntity(e)));
            var first=Next(entry,GraphNodeTypes.BranchSessionInt);
            string firstKey=ReadValue(first,"key");int firstThreshold=Number(first,"value");
            Require(ReadValue(first,"operation")=="ge"&&CollectibleScriptSettings.IsCounterKey(firstKey)&&firstThreshold is >=1 and <=1_000_000);
            var firstTrue=Out(first,"true");
            bool both=firstTrue.NodeTypeId==GraphNodeTypes.BranchSessionInt;
            var second=both?firstTrue:Next(first,GraphNodeTypes.BranchSessionInt,"false");
            string secondKey=ReadValue(second,"key");int secondThreshold=Number(second,"value");
            Require(first.Id!=second.Id&&ReadValue(second,"operation")=="ge"&&CollectibleScriptSettings.IsCounterKey(secondKey)&&
                firstKey!=secondKey&&secondThreshold is >=1 and <=1_000_000);
            var success=Next(second,GraphNodeTypes.Message,"true");
            if(!both)Require(firstTrue.Id==success.Id);
            var terminal=Out(success);
            // The authored Recovery/Quest-style samples may update one HUD caption immediately before Win.
            // That existing caption is deliberately not changed by this editor.
            if(terminal.NodeTypeId==GraphNodeTypes.SetHudText)
            {
                Require(_hudTexts.Contains(Ref(terminal,"element_id")));terminal=Out(terminal);
            }
            ObjectiveGateAction action;Guid? destination=null;
            if(terminal.NodeTypeId==GraphNodeTypes.Win)action=ObjectiveGateAction.Win;
            else if(terminal.NodeTypeId==GraphNodeTypes.ChangeScene)
            {
                action=ObjectiveGateAction.ChangeScene;destination=Ref(terminal,"scene_id");Require(_sceneTargets.Contains(destination.Value));
            }
            else throw new InvalidDataException();
            _=Next(terminal,GraphNodeTypes.End);

            var read2=Next(second,GraphNodeTypes.LoadSessionInt,"false");Guid snapshot=Ref(read2,"variable_id");
            Require(ReadValue(read2,"key")==secondKey&&document.Variables.Any(v=>v.Id==snapshot&&v.Exposed!=true&&v.DefaultValue is {} raw&&raw.TryGetInt32(out int value)&&value==0));
            var failure2=Next(read2,GraphNodeTypes.MessageInt);Require(Ref(failure2,"variable_id")==snapshot);
            var waiting=Next(failure2,GraphNodeTypes.End);
            var secondFailure=CompositeFailureEdit.Read(failure2.Id,ReadValue(failure2,"text"),secondKey,secondThreshold,both)??throw new InvalidDataException();
            CompositeFailureEdit? firstFailure=null;var snapshotNodes=new HashSet<Guid>{read2.Id,failure2.Id};
            if(both)
            {
                var read1=Next(first,GraphNodeTypes.LoadSessionInt,"false");Require(ReadValue(read1,"key")==firstKey&&Ref(read1,"variable_id")==snapshot);
                var failure1=Next(read1,GraphNodeTypes.MessageInt);Require(Ref(failure1,"variable_id")==snapshot&&Next(failure1,GraphNodeTypes.End).Id==waiting.Id);
                Require(read1.Id!=read2.Id&&failure1.Id!=failure2.Id);snapshotNodes.Add(read1.Id);snapshotNodes.Add(failure1.Id);
                firstFailure=CompositeFailureEdit.Read(failure1.Id,ReadValue(failure1,"text"),firstKey,firstThreshold,true)??throw new InvalidDataException();
            }
            Require(document.Nodes.Where(n=>ReadId(n,"variable_id")==snapshot).Select(n=>n.Id).ToHashSet().SetEquals(snapshotNodes));
            Require(!document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&n.Properties.TryGetValue("outputs",out var outputs)&&outputs.ValueKind==JsonValueKind.Object&&
                outputs.EnumerateObject().Any(p=>p.Value.ValueKind==JsonValueKind.String&&p.Value.TryGetGuid(out var id)&&id==snapshot)));
            var recognized=edges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
            // Other independent writers/readers of the public inventory/state keys are allowed; no edges into this gate are.
            Require(!document.Connections.Any(e=>(recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId))&&!edges.Contains(e)));
            var shape=new CompositeGateEditShape(document,entry.Id,trigger,first.Id,second.Id,firstKey,secondKey,firstThreshold,secondThreshold,both,action,destination,
                firstFailure,secondFailure,success.Id,recognized);
            return shape.Initial.IsValid?shape:null;
        }
        catch(InvalidDataException){return null;}
        catch(ArgumentException){return null;}
        catch(KeyNotFoundException){return null;}
        catch(InvalidOperationException){return null;}
    }

    /// <summary>Update both comparison literals and their exact generated feedback together, without changing saved values or links.</summary>
    internal bool ApplyCompositeGateEdit(ForgeSceneManifest scene,CompositeGateEditShape shape,CompositeGateEditValues values)
    {
        if(!ReferenceEquals(shape.Source,Document)||CompositeGateEdits(scene).SingleOrDefault(s=>s.Entry==shape.Entry) is not {} current||
            current.Trigger!=shape.Trigger||current.First!=shape.First||current.Second!=shape.Second||!values.IsValid||
            current.RequireBoth!=(values.FirstHint is not null))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptCompositeEditUnsupported"));
        if(current.ChangedCount(values)==0)return false;
        var patch=new Dictionary<Guid,(string Property,JsonElement Value)>();
        void Number(Guid id,int before,int after){if(before!=after)patch.Add(id,("value",JsonSerializer.SerializeToElement(after)));}
        void Text(Guid id,string after)
        {
            if(ReadValue(Document.Nodes.Single(n=>n.Id==id),"text")!=after)patch.Add(id,("text",JsonSerializer.SerializeToElement(after)));
        }
        Number(current.First,current.FirstThreshold,values.FirstThreshold);Number(current.Second,current.SecondThreshold,values.SecondThreshold);
        if(current.FirstFailure is {} first&&values.FirstHint is {} hint)Text(first.MessageId,first.Prefix(hint,current.FirstKey,values.FirstThreshold));
        Text(current.SecondFailure.MessageId,current.SecondFailure.Prefix(values.SecondHint,current.SecondKey,values.SecondThreshold));
        Text(current.Success,values.SuccessText);
        var candidate=Document with{Nodes=Document.Nodes.Select(node=>patch.TryGetValue(node.Id,out var change)?node with
        {Properties=new Dictionary<string,JsonElement>(node.Properties){[change.Property]=change.Value}}:node).ToArray()};
        var checkedDraft=new SceneGraphDraft(candidate,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        _=checkedDraft.Compile();Change(candidate);return true;
    }
}
