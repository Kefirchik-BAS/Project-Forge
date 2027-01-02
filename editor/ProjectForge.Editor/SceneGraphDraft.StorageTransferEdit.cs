using System.Globalization;
using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One exact generated transfer direction and all coupled literals that must change together.</summary>
internal sealed record StorageTransferEditRoute(bool Deposit,string From,string To,int Amount,int? Capacity,string? Key,Guid? Button,int Inputs,
    Guid Enough,Guid Limit,Guid Spend,Guid Award,Guid Missing,string MissingFormat,Guid Full,string FullFormat,Guid Success,string SuccessFormat);
internal sealed record StorageTransferEditShape(GraphDocument Source,Guid Entry,Guid Trigger,StorageTransferSettings Initial,
    StorageTransferEditRoute Deposit,StorageTransferEditRoute Withdraw,HashSet<Guid> Nodes);

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _storageEditSource;
    private ForgeSceneManifest? _storageEditScene;
    private StorageTransferEditShape[] _storageEdits=[];

    /// <summary>Recognize exact bounded bidirectional station paths, without taking ownership of arbitrary custom graphs.</summary>
    internal StorageTransferEditShape[] StorageTransferEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_storageEditSource,Document)&&ReferenceEquals(_storageEditScene,scene))return _storageEdits;
        _storageEditSource=Document;_storageEditScene=scene;
        _storageEdits=Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter).Select(n=>RecognizeStorageTransfer(scene,n))
            .OfType<StorageTransferEditShape>().ToArray();
        return _storageEdits;
    }

    private StorageTransferEditShape? RecognizeStorageTransfer(ForgeSceneManifest scene,GraphNode entry)
    {
        var document=Document;
        try
        {
            var nodes=document.Nodes.ToDictionary(n=>n.Id);var edges=new HashSet<GraphConnection>();
            void Require(bool ok){if(!ok)throw new InvalidDataException();}
            GraphNode One(IEnumerable<GraphNode> source)=>source.Take(2).ToArray() is [var item]?item:throw new InvalidDataException();
            GraphNode Out(GraphNode from,string port="out")
            {
                var links=document.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).Take(2).ToArray();
                if(links is not [var link]||link.ToPortId!="in"||!nodes.TryGetValue(link.ToNodeId,out var target))throw new InvalidDataException();
                edges.Add(link);return target;
            }
            GraphNode Next(GraphNode from,string type,string port="out")
            {var target=Out(from,port);Require(target.NodeTypeId==type);return target;}
            Guid Ref(GraphNode n,string property)=>ReadId(n,property)??throw new InvalidDataException();
            int Num(GraphNode n)=>int.TryParse(ReadValue(n,"value"),NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)?value:throw new InvalidDataException();
            string Key(GraphNode n)=>ReadValue(n,"key");
            void Local(GraphNode n,Guid variable,int value)=>Require(Ref(n,"variable_id")==variable&&Num(n)==value);
            void Shared(GraphNode n,string key,string op,int amount)=>Require(Key(n)==key&&ReadValue(n,"operation")==op&&Num(n)==amount);
            string? Format(GraphNode n,string resource,params object[] args)=>EditorLocalization.DialogVariants(resource)
                .SingleOrDefault(f=>string.Format(CultureInfo.InvariantCulture,f,args)==ReadValue(n,"text"));
            Guid trigger=Ref(entry,"entity_id");Guid? actor=ScenePlayer.Read(scene).Id;
            if(trigger==actor||!_triggers.Contains(trigger)||!_sceneEntities.Contains(trigger)||
                scene.Entities.SingleOrDefault(e=>e.Id==trigger) is not {} entity||!QuestTurnInSettings.SupportsEntity(entity)||
                ObjectiveGateSettings.PassiveShape(entity) is not {} zone||scene.Entities.SingleOrDefault(e=>e.Id==actor&&e.Enabled) is not {} player||
                SceneBox2D.Read(player) is not {} body||!body.CanCollide(zone))return null;
            Require(One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&ReadId(n,"entity_id")==trigger)).Id==entry.Id);
            var enterSet=Next(entry,GraphNodeTypes.SetInt);Guid inside=Ref(enterSet,"variable_id");Local(enterSet,inside,1);
            Require(document.Variables.Any(v=>v.Id==inside&&v.Exposed!=true&&v.DefaultValue is {} raw&&raw.TryGetInt32(out int initial)&&initial==0));
            var prompt=Next(enterSet,GraphNodeTypes.Message);_=Next(prompt,GraphNodeTypes.End);
            var exit=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerExit&&ReadId(n,"entity_id")==trigger));
            var exitSet=Next(exit,GraphNodeTypes.SetInt);Local(exitSet,inside,0);_=Next(exitSet,GraphNodeTypes.End);
            var near=document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchIntEq&&ReadId(n,"variable_id")==inside).ToArray();
            Require(near.Length==2&&document.Nodes.Where(n=>ReadId(n,"variable_id")==inside).Select(n=>n.Id).ToHashSet().SetEquals(near.Select(n=>n.Id).Concat([enterSet.Id,exitSet.Id])));
            Require(!document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&n.Properties.TryGetValue("outputs",out var outputs)&&outputs.ValueKind==JsonValueKind.Object&&
                outputs.EnumerateObject().Any(p=>p.Value.ValueKind==JsonValueKind.String&&p.Value.TryGetGuid(out var destination)&&destination==inside)));
            var firstOutside=Next(near[0],GraphNodeTypes.Message,"false");Require(Next(near[1],GraphNodeTypes.Message,"false").Id==firstOutside.Id);
            Require(Format(firstOutside,"ScriptStorageOutside") is not null);_=Next(firstOutside,GraphNodeTypes.End);
            StorageTransferEditRoute Route(GraphNode proximity)
            {
                Local(proximity,inside,1);
                var inputs=document.Connections.Where(e=>e.ToNodeId==proximity.Id).Select(e=>nodes[e.FromNodeId]).ToArray();
                Require(inputs.Length is >=1 and <=2&&inputs.Select(n=>n.NodeTypeId).Distinct().Count()==inputs.Length);
                string? key=null;Guid? button=null;
                foreach(var input in inputs)
                {
                    Require(Out(input).Id==proximity.Id);
                    if(input.NodeTypeId==GraphNodeTypes.KeyDown)
                    {
                        key=Key(input);Require(GraphInputKeys.IsSupported(key)&&One(document.Nodes.Where(n=>SceneGraphDraft.IsKeyEvent(n.NodeTypeId)&&Key(n)==key)).Id==input.Id);
                    }
                    else if(input.NodeTypeId==GraphNodeTypes.UiClick)
                    {
                        Guid hud=Ref(input,"button_id");button=hud;Require(_sceneButtons.Contains(hud)&&One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&ReadId(n,"button_id")==hud)).Id==input.Id);
                    }
                    else throw new InvalidDataException();
                }
                var enough=Next(proximity,GraphNodeTypes.BranchSessionInt,"true");string from=Key(enough);int amount=Num(enough);
                Require(amount is >=1 and <=1_000_000&&CollectibleScriptSettings.IsCounterKey(from));Shared(enough,from,"ge",amount);
                var capacity=Next(enough,GraphNodeTypes.BranchSessionInt,"true");string to=Key(capacity);int threshold=Num(capacity);
                long total=(long)threshold+amount;Require(CollectibleScriptSettings.IsCounterKey(to)&&from!=to&&threshold>=0&&
                    (total==int.MaxValue||total is >=1 and <=1_000_000));Shared(capacity,to,"le",threshold);
                var missing=Next(enough,GraphNodeTypes.Message,"false");_=Next(missing,GraphNodeTypes.End);
                var full=Next(capacity,GraphNodeTypes.Message,"false");_=Next(full,GraphNodeTypes.End);
                var spend=Next(capacity,GraphNodeTypes.CommandSessionInt,"true");Shared(spend,from,"subtract",amount);
                var award=Next(spend,GraphNodeTypes.CommandSessionInt);Shared(award,to,"add",amount);
                var success=Next(award,GraphNodeTypes.Message);_=Next(success,GraphNodeTypes.End);
                var depositFormat=Format(missing,"ScriptStorageNoCarry",amount);
                var withdrawFormat=Format(missing,"ScriptStorageNoStored",amount);
                Require((depositFormat is null)!=(withdrawFormat is null));bool deposit=depositFormat is not null;
                string missingFormat=depositFormat??withdrawFormat??throw new InvalidDataException();
                string fullFormat=Format(full,deposit?"ScriptStorageStoredFull":"ScriptStorageCarryFull",(int)total,amount)??throw new InvalidDataException();
                string successFormat=Format(success,deposit?"ScriptStorageDeposited":"ScriptStorageWithdrawn",amount)??throw new InvalidDataException();
                return new(deposit,from,to,amount,total==int.MaxValue?null:(int)total,key,button,inputs.Length,
                    enough.Id,capacity.Id,spend.Id,award.Id,missing.Id,missingFormat,full.Id,fullFormat,success.Id,successFormat);
            }
            var routes=near.Select(Route).ToArray();var deposit=routes.Single(r=>r.Deposit);var withdraw=routes.Single(r=>!r.Deposit);
            Require(deposit.From==withdraw.To&&deposit.To==withdraw.From&&deposit.Amount==withdraw.Amount);
            var settings=new StorageTransferSettings(deposit.From,deposit.To,deposit.Amount,withdraw.Capacity,deposit.Capacity,deposit.Key,deposit.Button,withdraw.Key,withdraw.Button);
            Require(settings.IsValid);
            var prompts=EditorLocalization.DialogVariants("ScriptStorageNear");var hudLabels=EditorLocalization.DialogVariants("ScriptStorageHud");
            string Input(StorageTransferEditRoute route,string hud)=>string.Join(" / ",new[]{route.Key,route.Button.HasValue?hud:null}.OfType<string>());
            Require(prompts.Length==hudLabels.Length&&prompts.Select((format,i)=>string.Format(CultureInfo.InvariantCulture,format,Input(deposit,hudLabels[i]),Input(withdraw,hudLabels[i])))
                .Contains(ReadValue(prompt,"text"),StringComparer.Ordinal));
            var recognized=edges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
            // The only shared branch target is the outside denial. Every other endpoint is distinct.
            Require(recognized.Count==31+deposit.Inputs+withdraw.Inputs&&!document.Connections.Any(e=>
                (recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId))&&!edges.Contains(e)));
            return new(document,entry.Id,trigger,settings,deposit,withdraw,recognized);
        }
        catch(InvalidDataException){return null;}
        catch(ArgumentException){return null;}
        catch(KeyNotFoundException){return null;}
        catch(InvalidOperationException){return null;}
    }

    /// <summary>Recompute both thresholds, both transactions and their localized messages in one undoable change.</summary>
    internal bool ApplyStorageTransferEdit(ForgeSceneManifest scene,StorageTransferEditShape shape,StorageTransferSettings values,IReadOnlyList<ForgeItemDefinition>? items=null)
    {
        if(!ReferenceEquals(shape.Source,Document)||StorageTransferEdits(scene).SingleOrDefault(s=>s.Entry==shape.Entry) is not {} current||
            current.Trigger!=shape.Trigger||!values.IsValid||!values.CatalogCapacityAllowed(items??[])||values.CarryKey!=current.Initial.CarryKey||values.StoredKey!=current.Initial.StoredKey||
            values.DepositKey!=current.Initial.DepositKey||values.DepositButton!=current.Initial.DepositButton||
            values.WithdrawKey!=current.Initial.WithdrawKey||values.WithdrawButton!=current.Initial.WithdrawButton)
            throw new InvalidOperationException(EditorLocalization.Get("ScriptStorageEditUnsupported"));
        var patch=new Dictionary<Guid,(string Property,JsonElement Value)>();
        void Number(Guid id,int amount){if(ReadValue(Document.Nodes.Single(n=>n.Id==id),"value")!=amount.ToString(CultureInfo.InvariantCulture))patch.Add(id,("value",JsonSerializer.SerializeToElement(amount)));}
        void Text(Guid id,string value){if(ReadValue(Document.Nodes.Single(n=>n.Id==id),"text")!=value)patch.Add(id,("text",JsonSerializer.SerializeToElement(value)));}
        foreach(var route in new[]{current.Deposit,current.Withdraw})
        {
            int cap=values.Limit(route.Deposit);
            Number(route.Enough,values.Amount);Number(route.Spend,values.Amount);Number(route.Award,values.Amount);Number(route.Limit,cap-values.Amount);
            Text(route.Missing,string.Format(CultureInfo.InvariantCulture,route.MissingFormat,values.Amount));
            Text(route.Full,string.Format(CultureInfo.InvariantCulture,route.FullFormat,cap,values.Amount));
            Text(route.Success,string.Format(CultureInfo.InvariantCulture,route.SuccessFormat,values.Amount));
        }
        if(patch.Count==0)return false;
        var candidate=Document with{Nodes=Document.Nodes.Select(node=>patch.TryGetValue(node.Id,out var change)?node with
        {Properties=new Dictionary<string,JsonElement>(node.Properties){[change.Property]=change.Value}}:node).ToArray()};
        var checkedDraft=new SceneGraphDraft(candidate,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        _=checkedDraft.Compile();Change(candidate);return true;
    }
}
