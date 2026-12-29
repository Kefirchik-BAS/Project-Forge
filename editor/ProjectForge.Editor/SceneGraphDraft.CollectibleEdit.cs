using System.Globalization;
using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact generated item identity and editable reward; its reserved flag is never edited.</summary>
internal sealed record CollectibleEditShape(GraphDocument Source,Guid Trigger,Guid Entry,Guid Award,Guid Message,CollectibleScriptSettings Initial,Guid? LimitCheck=null,Guid? LimitMessage=null,string? LimitFormat=null);
internal sealed record CollectibleEditValues(Guid[] Entities,int Amount,string Prefix);

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _collectibleEditSource;
    private ForgeSceneManifest? _collectibleEditScene;
    private CollectibleEditShape[] _collectibleEditShapes=[];

    /// <summary>Recognize independent transactional pickups and their generated Start restoration chain.</summary>
    internal CollectibleEditShape[] CollectibleEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_collectibleEditSource,Document)&&ReferenceEquals(_collectibleEditScene,scene))return _collectibleEditShapes;
        _collectibleEditSource=Document;_collectibleEditScene=scene;
        var doc=Document;var nodes=doc.Nodes.ToDictionary(n=>n.Id);
        var restores=new Dictionary<string,(GraphNode Check,GraphNode Hide)>(StringComparer.Ordinal);
        GraphNode? Out(GraphNode from,string port="out")=>doc.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).Take(2).ToArray() is [var edge]&&edge.ToPortId=="in"?nodes.GetValueOrDefault(edge.ToNodeId):null;
        bool Shared(GraphNode n,string type,string key,string op,int amount)=>n.NodeTypeId==type&&ReadValue(n,"key")==key&&ReadValue(n,"operation")==op&&ReadValue(n,"value")==amount.ToString(CultureInfo.InvariantCulture);
        bool Hides(GraphNode n,Guid id)=>n.NodeTypeId==GraphNodeTypes.SetVisible&&ReadId(n,"entity_id")==id&&n.Properties.TryGetValue("visible",out var visible)&&visible.ValueKind==JsonValueKind.False;
        // Start may contain exact generated read-only presentation calls between independent restores.
        // Never skip an arbitrary node/call: all pickup state and control flow still have to match.
        var start=doc.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.Start).Take(2).ToArray() is [var singleStart]?singleStart:null;
        GraphNode? check=start is null?null:Out(start);
        var visited=new HashSet<Guid>();
        HashSet<Guid> previous=start is null?[]:[start.Id];
        while(check is {} current&&visited.Add(current.Id))
        {
            if(current.NodeTypeId==GraphNodeTypes.CallFunction&&CanSkipPickupPresentationCall(scene,current,nodes)&&
                doc.Connections.Where(e=>e.ToNodeId==current.Id).Select(e=>e.FromNodeId).ToHashSet().SetEquals(previous)&&
                doc.Connections.Count(e=>e.ToNodeId==current.Id)==previous.Count&&doc.Connections.Count(e=>e.FromNodeId==current.Id)==1&&
                Out(current) is {} afterCall)
            {previous=[current.Id];check=afterCall;continue;}
            if(current.NodeTypeId!=GraphNodeTypes.BranchSessionInt)break;
            string flag=ReadValue(current,"key");
            if(!flag.StartsWith(CollectibleScriptSettings.FlagPrefix,StringComparison.Ordinal)||
                !Guid.TryParseExact(flag[CollectibleScriptSettings.FlagPrefix.Length..],"N",out var id)||flag!=CollectibleScriptSettings.FlagKey(id)||
                !Shared(current,GraphNodeTypes.BranchSessionInt,flag,"eq",1)||Out(current,"true") is not {} hide||!Hides(hide,id)||
                Out(current,"false") is not {} continuation||Out(hide)?.Id!=continuation.Id||
                !doc.Connections.Where(e=>e.ToNodeId==current.Id).Select(e=>e.FromNodeId).ToHashSet().SetEquals(previous)||
                doc.Connections.Count(e=>e.ToNodeId==current.Id)!=previous.Count||
                doc.Connections.Count(e=>e.ToNodeId==hide.Id)!=1||
                doc.Connections.Count(e=>e.FromNodeId==current.Id)!=2||doc.Connections.Count(e=>e.FromNodeId==hide.Id)!=1||
                !restores.TryAdd(flag,(current,hide)))break;
            previous=[current.Id,hide.Id];check=continuation;
        }
        var usages=SceneSessionKeyCatalog.Collect(doc,SceneHud.Read(scene),scene.Entities);
        var actor=ScenePlayer.Read(scene).Id;
        CollectibleEditShape? Recognize(GraphNode entry)
        {
            try
            {
                void Require(bool ok){if(!ok)throw new InvalidDataException();}
                var edges=new HashSet<GraphConnection>();
                GraphNode Track(GraphNode from,string port="out")
                {
                    var found=doc.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).Take(2).ToArray();
                    if(found is not [var edge]||edge.ToPortId!="in"||!nodes.TryGetValue(edge.ToNodeId,out var target))throw new InvalidDataException();
                    edges.Add(edge);return target;
                }
                GraphNode Next(GraphNode from,string type,string port="out")
                {
                    var target=Track(from,port);Require(target.NodeTypeId==type);return target;
                }
                Guid id=ReadId(entry,"entity_id")??throw new InvalidDataException();
                string flag=CollectibleScriptSettings.FlagKey(id);
                Require(id!=actor&&_triggers.Contains(id)&&scene.Entities.Any(e=>e.Id==id&&CollectibleScriptSettings.SupportsEntity(e))&&
                    doc.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&ReadId(n,"entity_id")==id)==1);
                if(!restores.TryGetValue(flag,out var restore))return null;
                var guard=Next(entry,GraphNodeTypes.BranchSessionInt);Require(Shared(guard,GraphNodeTypes.BranchSessionInt,flag,"eq",0));
                var success=Track(guard,"true");GraphNode? capacity=null,full=null;GraphNode mark;
                if(success.NodeTypeId==GraphNodeTypes.BranchSessionInt)
                {
                    capacity=success;mark=Next(success,GraphNodeTypes.CommandSessionInt,"true");
                    full=Next(success,GraphNodeTypes.Message,"false");_=Next(full,GraphNodeTypes.End);
                }
                else mark=success;
                Require(Shared(mark,GraphNodeTypes.CommandSessionInt,flag,"set",1));
                _=Next(guard,GraphNodeTypes.End,"false");var add=Next(mark,GraphNodeTypes.CommandSessionInt);
                string key=ReadValue(add,"key");Require(ReadValue(add,"operation")=="add");
                if(!int.TryParse(ReadValue(add,"value"),NumberStyles.Integer,CultureInfo.InvariantCulture,out int amount))return null;
                var hide=Next(add,GraphNodeTypes.SetVisible);Require(Hides(hide,id));
                var read=Next(hide,GraphNodeTypes.LoadSessionInt);Require(ReadValue(read,"key")==key);
                Guid local=ReadId(read,"variable_id")??throw new InvalidDataException();
                var message=Next(read,GraphNodeTypes.MessageInt);Require(ReadId(message,"variable_id")==local);
                _=Next(message,GraphNodeTypes.End);
                var recognized=edges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
                Require(recognized.Count==(capacity is null?9:12)&&!doc.Connections.Any(e=>(recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId))&&!edges.Contains(e)));
                Require(doc.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.SetVisible&&ReadId(n,"entity_id")==id).Select(n=>n.Id).ToHashSet().SetEquals([hide.Id,restore.Hide.Id]));
                Require(doc.Nodes.Where(n=>(GraphNodeTypes.IsSession(n.NodeTypeId)||GraphNodeTypes.IsSessionDirect(n.NodeTypeId))&&ReadValue(n,"key")==flag).Select(n=>n.Id).ToHashSet().SetEquals([guard.Id,mark.Id,restore.Check.Id]));
                Require(usages.Any(u=>u.Key==flag&&u.GraphWrites==1&&u.BehaviourWrites==0));
                Require(doc.Variables.Any(v=>v.Id==local&&v.Exposed!=true&&v.DefaultValue is {} raw&&raw.TryGetInt32(out int initial)&&initial==0)&&
                    doc.Nodes.Where(n=>ReadId(n,"variable_id")==local).Select(n=>n.Id).ToHashSet().SetEquals([read.Id,message.Id])&&
                    !doc.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&n.Properties.TryGetValue("outputs",out var outputs)&&outputs.ValueKind==JsonValueKind.Object&&
                       outputs.EnumerateObject().Any(p=>p.Value.ValueKind==JsonValueKind.String&&Guid.TryParse(p.Value.GetString(),out var target)&&target==local)));
                int? limit=null;string? format=null;
                if(capacity is not null&&full is not null)
                {
                    Require(int.TryParse(ReadValue(capacity,"value"),NumberStyles.Integer,CultureInfo.InvariantCulture,out int threshold)&&
                        threshold is >=0 and <=1_000_000&&Shared(capacity,GraphNodeTypes.BranchSessionInt,key,"le",threshold));
                    long total=(long)threshold+amount;Require(total is >=1 and <=1_000_000);int exactLimit=(int)total;limit=exactLimit;
                    format=EditorLocalization.DialogVariants("ScriptCollectibleFull").SingleOrDefault(f=>
                        string.Format(CultureInfo.InvariantCulture,f,exactLimit,amount)==ReadValue(full,"text"))??throw new InvalidDataException();
                }
                var settings=new CollectibleScriptSettings(key,amount,ReadValue(message,"text"),limit);
                return settings.IsValid?new(doc,id,entry.Id,add.Id,message.Id,settings,capacity?.Id,full?.Id,format):null;
            }
            catch(InvalidDataException){return null;}catch(ArgumentException){return null;}catch(InvalidOperationException){return null;}
        }
        return _collectibleEditShapes=doc.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter).Select(Recognize).OfType<CollectibleEditShape>().ToArray();
    }

    /// <summary>Revalidate every selected pickup and commit the entire balancing operation in a single Undo.</summary>
    internal bool ApplyCollectibleEdit(ForgeSceneManifest scene,GraphDocument source,CollectibleEditValues values)
    {
        if(!ReferenceEquals(source,Document)||values.Entities is not {Length:>=1 and <=CollectibleGroupSettings.MaximumItems}||
            values.Entities.Distinct().Count()!=values.Entities.Length)
            throw new InvalidOperationException(EditorLocalization.Get("ScriptCollectibleEditUnsupported"));
        var selected=CollectibleEdits(scene).Where(s=>values.Entities.Contains(s.Trigger)).ToArray();
        if(selected.Length!=values.Entities.Length||selected.Select(s=>s.Initial.CounterKey).Distinct(StringComparer.Ordinal).Count()!=1||
            selected.Any(shape=>!new CollectibleScriptSettings(shape.Initial.CounterKey,values.Amount,values.Prefix,shape.Initial.Capacity).IsValid))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptCollectibleEditUnsupported"));
        var patch=new Dictionary<Guid,(string Property,JsonElement Value)>();
        foreach(var shape in selected)
        {
            if(shape.Initial.Amount!=values.Amount)
            {
                patch.Add(shape.Award,("value",JsonSerializer.SerializeToElement(values.Amount)));
                if(shape.Initial.Capacity is int cap)
                {
                    if(shape.LimitCheck is not Guid check||shape.LimitMessage is not Guid message||shape.LimitFormat is not {} format)
                        throw new InvalidOperationException(EditorLocalization.Get("ScriptCollectibleEditUnsupported"));
                    patch.Add(check,("value",JsonSerializer.SerializeToElement(cap-values.Amount)));
                    patch.Add(message,("text",JsonSerializer.SerializeToElement(string.Format(CultureInfo.InvariantCulture,format,cap,values.Amount))));
                }
            }
            if(shape.Initial.Prefix!=values.Prefix)patch.Add(shape.Message,("text",JsonSerializer.SerializeToElement(values.Prefix)));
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
