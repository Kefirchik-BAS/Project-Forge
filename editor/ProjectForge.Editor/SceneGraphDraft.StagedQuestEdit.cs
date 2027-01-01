using System.Globalization;
using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact mutable values of one stage, linked to the originally generated node UUIDs.</summary>
internal sealed record StagedQuestEditStage(Guid Prompt,Guid Missing,Guid Enough,Guid Spend,Guid? Capacity,Guid? Award,Guid Success,Guid Mark);
internal sealed record StagedQuestEditShape(GraphDocument Source,Guid Entry,StagedQuestSettings Initial,int Language,
    StagedQuestEditStage[] Stages,Guid[] CompletionMessages,HashSet<Guid> Nodes)
{
    internal GraphDocument Remaining=>Source with{Nodes=Source.Nodes.Where(n=>!Nodes.Contains(n.Id)).ToArray()};
    internal bool Accepts(StagedQuestSettings values)=>values.IsValid&&values.TriggerId==Initial.TriggerId&&values.StateKey==Initial.StateKey&&
        values.Key==Initial.Key&&values.Button==Initial.Button&&values.Action==Initial.Action&&values.Destination==Initial.Destination&&
        values.Steps.Length==Initial.Steps.Length&&values.Steps.Zip(Initial.Steps).All(pair=>
            pair.First.StockKey==pair.Second.StockKey&&pair.First.RewardKey==pair.Second.RewardKey);
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _stagedQuestEditSource;
    private ForgeSceneManifest? _stagedQuestEditScene;
    private StagedQuestEditShape[] _stagedQuestEdits=[];

    /// <summary>Recognize only complete, unmodified generated control-flow topology (layout and notes are irrelevant).</summary>
    internal StagedQuestEditShape[] StagedQuestEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_stagedQuestEditSource,Document)&&ReferenceEquals(_stagedQuestEditScene,scene))return _stagedQuestEdits;
        _stagedQuestEditSource=Document;_stagedQuestEditScene=scene;
        _stagedQuestEdits=Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter).Select(n=>RecognizeStagedQuest(scene,n))
            .OfType<StagedQuestEditShape>().ToArray();return _stagedQuestEdits;
    }

    private StagedQuestEditShape? RecognizeStagedQuest(ForgeSceneManifest scene,GraphNode entry)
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
            int Num(GraphNode node,string property)=>int.TryParse(ReadValue(node,property),NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)?value:throw new InvalidDataException();
            void Local(GraphNode node,Guid variable,int value)=>Require(Ref(node,"variable_id")==variable&&Num(node,"value")==value&&!node.Properties.ContainsKey("operand_variable_id"));
            void InitialLocal(Guid variable)=>Require(document.Variables.Any(v=>v.Id==variable&&v.Exposed!=true&&v.DefaultValue is {} raw&&raw.TryGetInt32(out int value)&&value==0));
            void Shared(GraphNode node,string key,string operation,int value)=>Require(ReadValue(node,"operation")==operation&&ReadValue(node,"key")==key&&Num(node,"value")==value&&!node.Properties.ContainsKey("operand_variable_id"));
            string Text(GraphNode node)=>ReadValue(node,"text");
            Guid trigger=Ref(entry,"entity_id");Require(_triggers.Contains(trigger)&&_sceneEntities.Contains(trigger));
            var enterSet=Next(entry,GraphNodeTypes.SetInt);Guid inside=Ref(enterSet,"variable_id");InitialLocal(inside);Local(enterSet,inside,1);
            GraphNode first=Next(enterSet,GraphNodeTypes.BranchSessionInt);
            string state=ReadValue(first,"key");Require(CollectibleScriptSettings.IsCounterKey(state));
            List<GraphNode> prompts=[];GraphNode scan=first;Guid? done=null;GraphNode? entryCompleted=null,entryUnknown=null;
            void End(GraphNode from){Guid id=Next(from,GraphNodeTypes.End).Id;Require(done is null||done==id);done=id;}
            for(int i=0;i<=6;i++)
            {
                Shared(scan,state,"eq",i);
                var message=Next(scan,GraphNodeTypes.Message,"true");End(message);
                var other=Out(scan,"false");
                if(other.NodeTypeId==GraphNodeTypes.Message){entryCompleted=message;entryUnknown=other;End(other);break;}
                prompts.Add(message);scan=Kind(other,GraphNodeTypes.BranchSessionInt);
            }
            Require(prompts.Count is >=2 and <=6&&entryCompleted is not null&&entryUnknown is not null);
            var exit=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerExit&&ReadId(n,"entity_id")==trigger));
            var exitSet=Next(exit,GraphNodeTypes.SetInt);Local(exitSet,inside,0);End(exitSet);
            var gate=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchIntEq&&ReadId(n,"variable_id")==inside&&ReadValue(n,"value")=="1"));
            Local(gate,inside,1);
            var inputEdge=One(document.Connections.Where(e=>e.ToNodeId==gate.Id).Select(e=>nodes[e.FromNodeId]));
            string? key=null;Guid? button=null;
            if(inputEdge.NodeTypeId==GraphNodeTypes.KeyDown)key=ReadValue(inputEdge,"key");
            else if(inputEdge.NodeTypeId==GraphNodeTypes.UiClick)button=Ref(inputEdge,"button_id");
            else throw new InvalidDataException();
            Require(Out(inputEdge).Id==gate.Id);var outside=Next(gate,GraphNodeTypes.Message,"false");End(outside);
            scan=Next(gate,GraphNodeTypes.BranchSessionInt,"true");Guid? amount=null;
            var raw=new List<(string Stock,int Required,string? Reward,int RewardAmount,GraphNode Missing,GraphNode Success,StagedQuestEditStage Row)>();
            QuestTurnInAction action=QuestTurnInAction.Stay;Guid? destination=null;
            for(int i=0;i<prompts.Count;i++)
            {
                Shared(scan,state,"eq",i);
                var enough=Next(scan,GraphNodeTypes.BranchSessionInt,"true");string stock=ReadValue(enough,"key");int required=Num(enough,"value");
                Shared(enough,stock,"ge",required);
                var read=Next(enough,GraphNodeTypes.LoadSessionInt,"false");Require(ReadValue(read,"key")==stock);
                Guid snapshot=Ref(read,"variable_id");InitialLocal(snapshot);Require(snapshot!=inside&&(amount is null||amount==snapshot));amount=snapshot;
                var missing=Next(read,GraphNodeTypes.MessageInt);Require(Ref(missing,"variable_id")==snapshot);End(missing);
                var positive=Out(enough,"true");GraphNode? capacity=null,award=null;string? reward=null;int rewardAmount=0;GraphNode spend;
                if(positive.NodeTypeId==GraphNodeTypes.BranchSessionInt)
                {
                    capacity=positive;reward=ReadValue(capacity,"key");
                    var overflow=Next(capacity,GraphNodeTypes.Message,"false");End(overflow);
                    Require(EditorLocalization.DialogVariants("ScriptQuestRewardFull").Contains(Text(overflow),StringComparer.Ordinal));
                    spend=Next(capacity,GraphNodeTypes.CommandSessionInt,"true");award=Next(spend,GraphNodeTypes.CommandSessionInt);
                    rewardAmount=Num(award,"value");Require(rewardAmount is >=1 and <=1_000_000);
                    Shared(award,reward,"add",rewardAmount);Shared(capacity,reward,"le",int.MaxValue-rewardAmount);
                }
                else spend=Kind(positive,GraphNodeTypes.CommandSessionInt);
                Shared(spend,stock,"subtract",required);
                var mark=Next(award??spend,GraphNodeTypes.CommandSessionInt);Shared(mark,state,"set",i+1);
                var success=Next(mark,GraphNodeTypes.Message);var after=Out(success);
                if(i==prompts.Count-1&&after.NodeTypeId==GraphNodeTypes.Win){action=QuestTurnInAction.Win;End(after);}
                else if(i==prompts.Count-1&&after.NodeTypeId==GraphNodeTypes.ChangeScene)
                {action=QuestTurnInAction.ChangeScene;destination=Ref(after,"scene_id");Require(_sceneTargets.Contains(destination.Value));End(after);}
                else Require(after.NodeTypeId==GraphNodeTypes.End&&after.Id==done);
                raw.Add((stock,required,reward,rewardAmount,missing,success,new(prompts[i].Id,missing.Id,enough.Id,spend.Id,capacity?.Id,award?.Id,success.Id,mark.Id)));
                scan=Next(scan,GraphNodeTypes.BranchSessionInt,"false");
            }
            Shared(scan,state,"eq",prompts.Count);
            var inputCompleted=Next(scan,GraphNodeTypes.Message,"true");End(inputCompleted);
            var inputUnknown=Next(scan,GraphNodeTypes.Message,"false");End(inputUnknown);
            string completion=Text(entryCompleted!);
            Require(Text(inputCompleted)==completion&&Text(raw[^1].Success)==completion);
            var recognized=edges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
            // No other input, connection, shared action or private variable reference may share this exact transaction.
            Require(recognized.Count==14+9*raw.Count+3*raw.Count(r=>r.Reward is not null)+(action==QuestTurnInAction.Stay?0:1));
            Require(!document.Connections.Any(e=>(recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId))&&!edges.Contains(e)));
            var eventNodes=document.Nodes.Where(n=>recognized.Contains(n.Id)&&IsEvent(n.NodeTypeId)).ToDictionary(n=>n.Id);
            var events=document.Events.Where(e=>recognized.Contains(e.EntryNodeId)).ToArray();
            Require(eventNodes.Count==3&&events.Length==3&&events.Select(e=>e.EntryNodeId).Distinct().Count()==3&&
                events.All(e=>eventNodes.TryGetValue(e.EntryNodeId,out var n)&&n.NodeTypeId==e.EventTypeId));
            Require(amount is Guid localAmount&&!document.Nodes.Any(n=>!recognized.Contains(n.Id)&&(UsesVariable(n,inside)||UsesVariable(n,localAmount))));
            Require(TryReadObjectRuleOwners(document,out var owners)&&!owners.Keys.Any(recognized.Contains));
            var marks=raw.Select(r=>r.Row.Mark).ToHashSet();
            Require(document.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt&&
                ReadValue(n,"key")==state).Select(n=>n.Id).ToHashSet().SetEquals(marks));
            Require(!SceneSessionKeyCatalog.Collect(document,SceneHud.Read(scene),scene.Entities).Any(k=>k.Key==state&&k.BehaviourWrites>0));
            for(int language=0;language<2;language++)
            {
                if(Text(entryUnknown!)!=Variant("ScriptStagedQuestUnknown",language)||Text(inputUnknown)!=Text(entryUnknown!)||
                    Text(outside)!=Variant("ScriptQuestOutside",language))continue;
                List<StagedQuestStep> steps=[];bool exact=true;
                for(int i=0;i<raw.Count;i++)
                {
                    var r=raw[i];string marker="\u0001";
                    string sample=Variant("ScriptStagedQuestPrompt",language,i+1,raw.Count,marker,r.Required,r.Stock,key??Variant("ScriptStagedQuestHud",language));
                    int at=sample.IndexOf(marker,StringComparison.Ordinal);if(at<0){exact=false;break;}
                    string prefix=sample[..at],suffix=sample[(at+marker.Length)..],text=Text(prompts[i]);
                    if(!text.StartsWith(prefix,StringComparison.Ordinal)||!text.EndsWith(suffix,StringComparison.Ordinal)||text.Length<=prefix.Length+suffix.Length)
                    {exact=false;break;}
                    string title=text.Substring(prefix.Length,text.Length-prefix.Length-suffix.Length);
                    if(Text(r.Missing)!=Variant("ScriptStagedQuestMissing",language,title,r.Required,r.Stock)||
                        i+1<raw.Count&&Text(r.Success)!=Text(prompts[i+1])){exact=false;break;}
                    steps.Add(new(title,r.Stock,r.Required,r.Reward,r.RewardAmount));
                }
                if(!exact)continue;
                var settings=new StagedQuestSettings(trigger,state,steps.ToArray(),key,button,completion,action,destination);
                var shape=new StagedQuestEditShape(document,entry.Id,settings,language,raw.Select(r=>r.Row).ToArray(),
                    [entryCompleted!.Id,inputCompleted.Id,raw[^1].Success.Id],recognized);
                if(settings.SourcesAvailable(scene,shape.Remaining,_sceneTargets))return shape;
            }
            return null;
        }
        catch(Exception error)when(error is InvalidDataException or ArgumentException or KeyNotFoundException or InvalidOperationException or FormatException){return null;}
    }

    /// <summary>Retain the authored message language and exact node/variable/scene UUIDs while changing quantities and descriptions.</summary>
    internal bool ApplyStagedQuestEdit(ForgeSceneManifest scene,StagedQuestEditShape shape,StagedQuestSettings values)
    {
        if(!ReferenceEquals(shape.Source,Document)||Find(shape.Entry) is not {} entry||
            RecognizeStagedQuest(scene,entry) is not {} current||!current.Accepts(values))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptStagedQuestEditUnavailable"));
        var patch=new Dictionary<Guid,(string Property,JsonElement Value)>();
        void Set<T>(Guid id,string property,T value)
        {
            var element=JsonSerializer.SerializeToElement(value);
            if(!JsonElement.DeepEquals(Document.Nodes.Single(n=>n.Id==id).Properties[property],element))
                patch[id]=(property,element);
        }
        string Prompt(int i)=>Variant("ScriptStagedQuestPrompt",current.Language,i+1,values.Steps.Length,values.Steps[i].Title,
            values.Steps[i].Required,values.Steps[i].StockKey,values.Key??Variant("ScriptStagedQuestHud",current.Language));
        for(int i=0;i<values.Steps.Length;i++)
        {
            var step=values.Steps[i];var r=current.Stages[i];
            Set(r.Prompt,"text",Prompt(i));Set(r.Missing,"text",Variant("ScriptStagedQuestMissing",current.Language,step.Title,step.Required,step.StockKey));
            Set(r.Enough,"value",step.Required);Set(r.Spend,"value",step.Required);
            if(r.Capacity is Guid capacity&&r.Award is Guid award){Set(capacity,"value",int.MaxValue-step.RewardAmount);Set(award,"value",step.RewardAmount);}
            if(i+1<values.Steps.Length)Set(r.Success,"text",Prompt(i+1));
        }
        foreach(var id in current.CompletionMessages)Set(id,"text",values.CompletionText);
        if(patch.Count==0)return false;
        var candidate=Document with{Nodes=Document.Nodes.Select(n=>patch.TryGetValue(n.Id,out var change)?n with
            {Properties=new Dictionary<string,JsonElement>(n.Properties){[change.Property]=change.Value}}:n).ToArray()};
        _=CreateIsolatedDraft(candidate).Compile();Change(candidate);return true;
    }

    private static string Variant(string key,int language,params object[] args)=>
        string.Format(CultureInfo.InvariantCulture,EditorLocalization.DialogVariants(key)[language],args);
}
