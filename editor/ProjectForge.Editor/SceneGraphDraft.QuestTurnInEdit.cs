using System.Globalization;
using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Economy edit for an existing delivery/exchange; keys, completion state, outcome and bindings remain fixed.</summary>
internal sealed record QuestMissionHudEdit(Guid Entry,string InitialText,string ProgressText,string ReadyText)
{
    internal MissionHudRecipeSettings Apply(MissionHudEditShape shape,int required)=>shape.Initial with
    {ProgressThreshold=required,InitialText=InitialText,ProgressText=ProgressText,ReadyText=ReadyText};
}

internal sealed record QuestTurnInEditValues(int Required,int RewardAmount,string SuccessText,QuestMissionHudEdit? Hud=null,CollectibleEditValues? Pickups=null)
{
    internal bool IsValid=>Required is >=1 and <=1_000_000&&RewardAmount is >=0 and <=1_000_000&&
        SuccessText is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(SuccessText);
}

internal sealed record QuestTurnInEditShape(GraphDocument Source,Guid Entry,Guid Trigger,string StockKey,string? CompletionKey,string? RewardKey,
    string? Key,Guid? Button,bool Repeatable,QuestTurnInAction Action,Guid? Destination,
    Guid Enough,Guid Spend,Guid Missing,string MissingFormat,Guid? Capacity,Guid? Award,Guid Success,HashSet<Guid> Nodes,int Required,int RewardAmount,int OtherWrites)
{
    internal QuestTurnInEditValues Initial=>new(Required,RewardAmount,SceneGraphDraft.ReadValue(Source.Nodes.Single(n=>n.Id==Success),"text"));
    internal int ChangedCount(QuestTurnInEditValues value)=>
        (value.Required!=Required?1:0)+(value.RewardAmount!=RewardAmount?1:0)+(value.SuccessText!=Initial.SuccessText?1:0);
    internal string MissingPrefix(int required)=>string.Format(CultureInfo.InvariantCulture,MissingFormat,required);
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _questEditSource;
    private ForgeSceneManifest? _questEditScene;
    private QuestTurnInEditShape[] _questEditShapes=[];

    /// <summary>Cache exact recognized inventory exchange/delivery recipes per immutable scene and graph snapshot.</summary>
    internal QuestTurnInEditShape[] QuestTurnInEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_questEditSource,Document)&&ReferenceEquals(_questEditScene,scene))return _questEditShapes;
        _questEditSource=Document;_questEditScene=scene;
        _questEditShapes=Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter).Select(n=>RecognizeQuestTurnInEdit(scene,n))
            .OfType<QuestTurnInEditShape>().ToArray();
        return _questEditShapes;
    }

    /// <summary>Verify the generated proximity and exact transactional stock/flag/reward guards before editing quantities.</summary>
    private QuestTurnInEditShape? RecognizeQuestTurnInEdit(ForgeSceneManifest scene,GraphNode entry)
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
            void Shared(GraphNode node,string key,string operation,int value)=>Require(ReadValue(node,"operation")==operation&&ReadValue(node,"key")==key&&Number(node,"value")==value);
            Guid trigger=Ref(entry,"entity_id");
            Require(_triggers.Contains(trigger)&&_sceneEntities.Contains(trigger)&&scene.Entities.Any(e=>e.Id==trigger&&QuestTurnInSettings.SupportsEntity(e)));
            var enterSet=Next(entry,GraphNodeTypes.SetInt);Guid inside=Ref(enterSet,"variable_id");InitialLocal(inside);Local(enterSet,inside,1);
            var enterPath=Out(enterSet);bool repeatable=enterPath.NodeTypeId==GraphNodeTypes.Message;
            string? completion=null;GraphNode prompt;GraphNode enterEnd;
            if(repeatable){prompt=enterPath;enterEnd=Next(prompt,GraphNodeTypes.End);}
            else
            {
                Kind(enterPath,GraphNodeTypes.BranchSessionInt);completion=ReadValue(enterPath,"key");
                Require(CollectibleScriptSettings.IsCounterKey(completion));Shared(enterPath,completion,"ge",1);
                var enterAlready=Next(enterPath,GraphNodeTypes.Message,"true");prompt=Next(enterPath,GraphNodeTypes.Message,"false");
                enterEnd=Next(prompt,GraphNodeTypes.End);Require(Next(enterAlready,GraphNodeTypes.End).Id==enterEnd.Id);
            }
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
            var outside=Next(near,GraphNodeTypes.Message,"false");var waiting=Next(outside,GraphNodeTypes.End);
            var active=Next(near,GraphNodeTypes.BranchSessionInt,"true");GraphNode enough;
            if(repeatable)enough=active;
            else
            {
                Shared(active,completion!,"ge",1);var already=Next(active,GraphNodeTypes.Message,"true");
                Require(Next(already,GraphNodeTypes.End).Id==waiting.Id);enough=Next(active,GraphNodeTypes.BranchSessionInt,"false");
            }
            string stock=ReadValue(enough,"key");int required=Number(enough,"value");
            Require(CollectibleScriptSettings.IsCounterKey(stock)&&stock!=completion&&required is >=1 and <=1_000_000);
            Shared(enough,stock,"ge",required);
            var read=Next(enough,GraphNodeTypes.LoadSessionInt,"false");Guid amount=Ref(read,"variable_id");
            Require(amount!=inside&&ReadValue(read,"key")==stock);InitialLocal(amount);
            var missing=Next(read,GraphNodeTypes.MessageInt);Require(Ref(missing,"variable_id")==amount&&Next(missing,GraphNodeTypes.End).Id==waiting.Id);
            Require(document.Nodes.Where(n=>ReadId(n,"variable_id")==amount).Select(n=>n.Id).ToHashSet().SetEquals([read.Id,missing.Id]));
            Require(!document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&n.Properties.TryGetValue("outputs",out var outputs)&&outputs.ValueKind==JsonValueKind.Object&&
                outputs.EnumerateObject().Any(p=>p.Value.ValueKind==JsonValueKind.String&&p.Value.TryGetGuid(out var destination)&&(destination==inside||destination==amount))));
            // Preserve the exact originally authored RU/EN missing-count format, rather than silently translating or replacing arbitrary text.
            string missingText=ReadValue(missing,"text");
            string missingFormat=EditorLocalization.DialogVariants("ScriptQuestMissing").SingleOrDefault(format=>string.Format(CultureInfo.InvariantCulture,format,required)==missingText)
                ??throw new InvalidDataException();
            var enoughTrue=Out(enough,"true");GraphNode spend;GraphNode? capacity=null,award=null;string? reward=null;int rewardAmount=0;
            if(enoughTrue.NodeTypeId==GraphNodeTypes.BranchSessionInt)
            {
                capacity=enoughTrue;reward=ReadValue(capacity,"key");
                Require(CollectibleScriptSettings.IsCounterKey(reward)&&reward!=stock&&reward!=completion&&ReadValue(capacity,"operation")=="le");
                var overflow=Next(capacity,GraphNodeTypes.Message,"false");_=Next(overflow,GraphNodeTypes.End);
                spend=Next(capacity,GraphNodeTypes.CommandSessionInt,"true");
            }
            else spend=Kind(enoughTrue,GraphNodeTypes.CommandSessionInt);
            Shared(spend,stock,"subtract",required);
            GraphNode tail=spend;GraphNode? mark=null;
            if(!repeatable){mark=Next(spend,GraphNodeTypes.CommandSessionInt);Shared(mark,completion!,"set",1);tail=mark;}
            if(capacity is not null)
            {
                award=Next(tail,GraphNodeTypes.CommandSessionInt);rewardAmount=Number(award,"value");
                Require(rewardAmount is >=1 and <=1_000_000);Shared(award,reward!,"add",rewardAmount);
                Shared(capacity,reward!,"le",int.MaxValue-rewardAmount);tail=award;
            }
            else Require(!repeatable);
            var success=Next(tail,GraphNodeTypes.Message);var after=Out(success);
            QuestTurnInAction action;Guid? target=null;
            if(after.NodeTypeId==GraphNodeTypes.End)action=QuestTurnInAction.Stay;
            else if(after.NodeTypeId==GraphNodeTypes.Win){action=QuestTurnInAction.Win;_=Next(after,GraphNodeTypes.End);}
            else if(after.NodeTypeId==GraphNodeTypes.ChangeScene)
            {
                action=QuestTurnInAction.ChangeScene;target=Ref(after,"scene_id");Require(_sceneTargets.Contains(target.Value));_=Next(after,GraphNodeTypes.End);
            }
            else throw new InvalidDataException();
            Require(!repeatable||action==QuestTurnInAction.Stay);
            var usage=SceneSessionKeyCatalog.Collect(document,SceneHud.Read(scene),scene.Entities);
            // External inventory/reward writers are legitimate (pickups or other exchanges). A second known
            // completion-flag writer, however, defeats the one-time guarantee and is not recognized.
            if(completion is not null)
            {
                Require(mark is not null&&document.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt&&
                    ReadValue(n,"key")==completion).Select(n=>n.Id).ToHashSet().SetEquals([mark.Id]));
                Require(!usage.Any(k=>k.Key==completion&&k.BehaviourWrites>0));
            }
            int otherWrites=Math.Max(0,usage.Where(k=>k.Key==stock||k.Key==reward).Sum(k=>k.GraphWrites+k.BehaviourWrites)-(reward is null?1:2));
            var recognized=edges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
            // The atomic success branch must not receive external events or execute other actions.
            Require(!document.Connections.Any(e=>(recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId))&&!edges.Contains(e)));
            var shape=new QuestTurnInEditShape(document,entry.Id,trigger,stock,completion,reward,key,button,repeatable,action,target,enough.Id,spend.Id,
                missing.Id,missingFormat,capacity?.Id,award?.Id,success.Id,recognized,required,rewardAmount,otherWrites);
            return shape.Initial.IsValid?shape:null;
        }
        catch(InvalidDataException){return null;}
        catch(ArgumentException){return null;}
        catch(KeyNotFoundException){return null;}
        catch(InvalidOperationException){return null;}
    }

    /// <summary>Only recognized two-counter displays that read the delivery's exact stock and exclusive completion flag are eligible.</summary>
    internal MissionHudEditShape[] LinkedQuestMissionHuds(ForgeSceneManifest scene,QuestTurnInEditShape quest)
    {
        if(!ReferenceEquals(quest.Source,Document)||quest.Repeatable||quest.CompletionKey is null)return [];
        return MissionHudEdits(scene).Where(h=>h.TwoKeys&&h.ReadyKey==quest.CompletionKey&&h.ProgressKey==quest.StockKey&&
            h.Initial.Threshold==1&&!h.Nodes.Overlaps(quest.Nodes)).ToArray();
    }

    /// <summary>Recompute stock/spend and reward-capacity/award pairs together, without changing completion or shared keys.</summary>
    internal bool ApplyQuestTurnInEdit(ForgeSceneManifest scene,QuestTurnInEditShape shape,QuestTurnInEditValues values)
    {
        if(!ReferenceEquals(shape.Source,Document)||QuestTurnInEdits(scene).SingleOrDefault(s=>s.Entry==shape.Entry) is not {} current||
            current.Trigger!=shape.Trigger||current.Enough!=shape.Enough||current.StockKey!=shape.StockKey||!values.IsValid||values.Pickups is not null||
            (current.RewardKey is null?values.RewardAmount!=0:values.RewardAmount<1))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptQuestEditUnsupported"));
        MissionHudEditShape? linked=null;MissionHudRecipeSettings? hudValues=null;
        if(values.Hud is {} edit)
        {
            linked=LinkedQuestMissionHuds(scene,current).SingleOrDefault(h=>h.Entry==edit.Entry);
            if(linked is null||!linked.Accepts(hudValues=edit.Apply(linked,values.Required)))
                throw new InvalidOperationException(EditorLocalization.Get("ScriptQuestEditHudUnsupported"));
        }
        var patch=new Dictionary<Guid,(string Property,JsonElement Value)>();
        void Number(Guid id,int before,int after){if(before!=after)patch.Add(id,("value",JsonSerializer.SerializeToElement(after)));}
        void Text(Guid id,string after){if(ReadValue(Document.Nodes.Single(n=>n.Id==id),"text")!=after)patch.Add(id,("text",JsonSerializer.SerializeToElement(after)));}
        Number(current.Enough,current.Required,values.Required);Number(current.Spend,current.Required,values.Required);
        Text(current.Missing,current.MissingPrefix(values.Required));
        if(current.Capacity is Guid capacity&&current.Award is Guid award)
        {
            Number(capacity,int.MaxValue-current.RewardAmount,int.MaxValue-values.RewardAmount);
            Number(award,current.RewardAmount,values.RewardAmount);
        }
        Text(current.Success,values.SuccessText);
        if(linked is not null&&hudValues is not null)
            foreach(var change in linked.Changes(hudValues))patch.Add(change.Id,(change.Property,change.After));
        if(patch.Count==0)return false;
        var candidate=Document with{Nodes=Document.Nodes.Select(node=>patch.TryGetValue(node.Id,out var change)?node with
        {Properties=new Dictionary<string,JsonElement>(node.Properties){[change.Property]=change.Value}}:node).ToArray()};
        var checkedDraft=new SceneGraphDraft(candidate,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        _=checkedDraft.Compile();Change(candidate);return true;
    }
}
