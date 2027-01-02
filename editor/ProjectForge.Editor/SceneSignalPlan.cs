using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal enum SceneSignalInputKind { Key,HudButton,ZoneEnter,ZoneExit }
internal enum SceneSignalAction { Keep,Show,Hide,Message }
internal sealed record SceneSignalInput(SceneSignalInputKind Kind,string? Key,Guid? Target);
internal sealed record SceneSignalInputChoice(SceneSignalInput Input,string Label)
{public override string ToString()=>Label;}
internal sealed record SceneSignalReceiver(Guid Entry,string Name,SceneSignalAction Action,Guid[] Targets,string Message,Guid[] Actions);
internal sealed record SceneSignalSettings(Guid? Receiver,string Name,SceneSignalAction Action,Guid[] Targets,string Message,SceneSignalInput[] Inputs)
{
    internal const int MaximumInputs=4,MaximumTargets=8;
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument? graph)
    {
        if(Targets is null||Inputs is null||Message is null||!GraphNodeTypes.ValidUserEventName(Name)||
            Inputs.Length>MaximumInputs||Inputs.Distinct().Count()!=Inputs.Length||
            !Inputs.All(SceneSignalAuthoring.AvailableInputs(scene,graph).Select(c=>c.Input).ToHashSet().Contains))return false;
        bool creating=Receiver is null;
        if(Targets.Length>MaximumTargets)return false;
        int newActions=creating?(Action==SceneSignalAction.Message?1:Targets.Length):0;
        if((graph?.Events.Length??1)+Inputs.Length+(creating?1:0)>GraphCompiler.MaxEvents||
            (graph?.Nodes.Length??3)+3*Inputs.Length+(creating?2+newActions:0)>GraphCompiler.MaxGraphNodes||
            (graph?.Connections.Length??2)+2*Inputs.Length+(creating?1+newActions:0)>GraphCompiler.MaxGraphConnections)return false;
        var receivers=SceneSignalAuthoring.Receivers(graph);
        if(creating?receivers.Any(e=>string.Equals(e.Name,Name,StringComparison.OrdinalIgnoreCase)):
            !receivers.Any(e=>e.EntryNodeId==Receiver)||receivers.Any(e=>e.EntryNodeId!=Receiver&&string.Equals(e.Name,Name,StringComparison.OrdinalIgnoreCase)))return false;
        if(Action==SceneSignalAction.Keep)
            return !creating&&Inputs.Length>0&&Targets.Length==0&&Message==""&&receivers.Single(e=>e.EntryNodeId==Receiver).Name==Name;
        if(Action is SceneSignalAction.Show or SceneSignalAction.Hide)
        {
            if(Targets.Length is <1 or >MaximumTargets||Targets.Distinct().Count()!=Targets.Length||Message!=""||
                !Targets.All(SceneSignalAuthoring.AvailableTargets(scene).Select(e=>e.Id).ToHashSet().Contains))return false;
        }
        else if(Action==SceneSignalAction.Message)
        {
            if(Targets.Length!=0||string.IsNullOrWhiteSpace(Message)||Message.Length>300)return false;
        }
        else return false;
        if(creating&&Inputs.Length==0)return false;
        if(!creating)
        {
            var old=SceneSignalAuthoring.Recognize(scene,graph,Receiver!.Value);
            if(old is null)return false;
            if(old.Action==SceneSignalAction.Message?Action!=SceneSignalAction.Message:
                Action is not (SceneSignalAction.Show or SceneSignalAction.Hide)||Targets.Length!=old.Targets.Length)return false;
            if(Inputs.Length==0&&old.Name==Name&&old.Action==Action&&old.Targets.SequenceEqual(Targets)&&old.Message==Message)return false;
        }
        return true;
    }
}

internal static class SceneSignalAuthoring
{
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry);
    internal static string L(string ru,string en)=>ProjectItems.L(ru,en);
    internal static InvalidOperationException Unavailable()=>new(L("Проверьте имя сигнала, свободные источники, цели и ограничения графа.",
        "Check the signal name, free inputs, targets and graph limits."));
    internal static GraphEvent[] Receivers(GraphDocument? graph)=>
        (graph?.Events??[]).Where(e=>e.EventTypeId==GraphNodeTypes.UserEvent&&GraphNodeTypes.ValidUserEventName(e.Name)&&
            graph!.Nodes.Any(n=>n.Id==e.EntryNodeId&&n.NodeTypeId==GraphNodeTypes.UserEvent)).OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();

    /// <summary>Signal sources are exact currently free authored inputs. Opposite zone directions remain independent.</summary>
    internal static SceneSignalInputChoice[] AvailableInputs(ForgeSceneManifest scene,GraphDocument? graph)
    {
        var result=new List<SceneSignalInputChoice>();
        foreach(string key in QuestTurnInSettings.AvailableKeys(scene,graph))
            result.Add(new(new(SceneSignalInputKind.Key,key,null),L("Клавиша ","Key ")+key));
        foreach(var b in QuestTurnInSettings.AvailableButtons(scene,graph).Where(b=>!b.DisabledAtStart))
            result.Add(new(new(SceneSignalInputKind.HudButton,null,b.Id),L("Кнопка HUD · ","HUD button · ")+b.Text+" · "+b.Id.ToString("N")[..8]));
        Guid? player=ScenePlayer.Read(scene).Id;
        if(ScenePrimitives3D.Read(scene).Length!=0||scene.Entities.SingleOrDefault(e=>e.Id==player&&e.Enabled) is not {} actor||
            SceneBox2D.Read(actor) is not {IsTrigger:false} body)return result.ToArray();
        foreach(var e in scene.Entities.Where(e=>e.Enabled&&e.Id!=player&&e.PrefabInstance is null).OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(e=>e.Id))
        {
            if(ObjectiveGateSettings.PassiveShape(e) is not {} zone||!body.CanCollide(zone))continue;
            string label=e.Name+" · "+e.Id.ToString("N")[..8];
            if(!(graph?.Nodes??[]).Any(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&SceneGraphDraft.ReadId(n,"entity_id")==e.Id))
                result.Add(new(new(SceneSignalInputKind.ZoneEnter,null,e.Id),L("Вход в зону · ","Enter zone · ")+label));
            if(!(graph?.Nodes??[]).Any(n=>n.NodeTypeId==GraphNodeTypes.TriggerExit&&SceneGraphDraft.ReadId(n,"entity_id")==e.Id))
                result.Add(new(new(SceneSignalInputKind.ZoneExit,null,e.Id),L("Выход из зоны · ","Exit zone · ")+label));
        }
        return result.ToArray();
    }
    /// <summary>Only independent, passive visual decorations. Visibility does not promise to disable physical obstacles.</summary>
    internal static ForgeSceneEntity[] AvailableTargets(ForgeSceneManifest scene)
    {
        if(ScenePrimitives3D.Read(scene).Length!=0)return [];
        Guid? player=ScenePlayer.Read(scene).Id;
        return scene.Entities.Where(e=>e.Enabled&&e.Id!=player&&e.ParentId is null&&e.PrefabInstance is null&&
            !scene.Entities.Any(other=>other.ParentId==e.Id)&&ForgeSceneSprite2D.ReadAssetPath(e) is not null&&
            e.Components.All(c=>c.TypeId is "forge.transform2d" or "forge.sprite2d" or SceneSpritePresentation.TypeId or
                SceneSpriteRegion.TypeId or SceneSpriteAnimation.TypeId or SceneMaterials.TypeId or SceneShadow2D.TypeId))
            .OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(e=>e.Id).ToArray();
    }

    /// <summary>Only the complete canonical straight-line receiver is editable by this wizard.
    /// Arbitrary receivers remain usable for added sources without modifying their code.</summary>
    internal static SceneSignalReceiver? Recognize(ForgeSceneManifest scene,GraphDocument? graph,Guid entry)
    {
        if(graph is null)return null;
        try
        {
            void Require(bool ok){if(!ok)throw Unavailable();}
            var signal=Receivers(graph).Single(e=>e.EntryNodeId==entry);
            var nodes=graph.Nodes.ToDictionary(n=>n.Id);var owned=new HashSet<Guid>();var edges=new HashSet<GraphConnection>();
            GraphNode Own(GraphNode n,string type,params string[] properties)
            {
                Require(owned.Add(n.Id)&&n.NodeVersion==1&&n.NodeTypeId==type&&
                    n.Properties.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(properties)&&
                    n.Ports is {} ports&&ports.SequenceEqual(GraphNodeTypes.Ports(type)));return n;
            }
            GraphNode Next(GraphNode n)
            {
                var links=graph.Connections.Where(e=>e.FromNodeId==n.Id).Take(2).ToArray();
                Require(links.Length==1&&links[0].FromPortId=="out"&&links[0].ToPortId=="in");
                edges.Add(links[0]);return nodes[links[0].ToNodeId];
            }
            var root=Own(nodes[entry],GraphNodeTypes.UserEvent);var current=Next(root);
            SceneSignalAction action;var targets=new List<Guid>();var actions=new List<Guid>();string message="";
            if(current.NodeTypeId==GraphNodeTypes.Message)
            {
                Own(current,GraphNodeTypes.Message,"text");Require(current.Properties["text"].ValueKind==System.Text.Json.JsonValueKind.String);
                message=current.Properties["text"].GetString()??"";Require(!string.IsNullOrWhiteSpace(message)&&message.Length<=300);
                action=SceneSignalAction.Message;actions.Add(current.Id);current=Next(current);
            }
            else
            {
                Require(current.NodeTypeId==GraphNodeTypes.SetVisible&&current.Properties.TryGetValue("visible",out var visible)&&
                    visible.ValueKind is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False);
                bool shown=current.Properties["visible"].GetBoolean();action=shown?SceneSignalAction.Show:SceneSignalAction.Hide;
                while(current.NodeTypeId==GraphNodeTypes.SetVisible)
                {
                    Require(actions.Count<SceneSignalSettings.MaximumTargets);Own(current,GraphNodeTypes.SetVisible,"entity_id","visible");
                    Require(current.Properties["visible"].ValueKind==(shown?System.Text.Json.JsonValueKind.True:System.Text.Json.JsonValueKind.False));
                    targets.Add(SceneGraphDraft.ReadId(current,"entity_id")??throw Unavailable());actions.Add(current.Id);current=Next(current);
                }
                Require(targets.Count>0&&targets.Distinct().Count()==targets.Count&&targets.All(AvailableTargets(scene).Select(e=>e.Id).ToHashSet().Contains));
            }
            Own(current,GraphNodeTypes.End);
            Require(!graph.Connections.Any(e=>(owned.Contains(e.FromNodeId)||owned.Contains(e.ToNodeId))&&!edges.Contains(e))&&
                graph.Events.Where(e=>owned.Contains(e.EntryNodeId)).ToArray() is [var registered]&&registered.EntryNodeId==entry&&
                registered.PayloadParameters is {Length:0}&&SceneGraphDraft.SignalReceiverIndependent(graph,owned,entry));
            return new(entry,signal.Name,action,targets.ToArray(),message,actions.ToArray());
        }
        catch(Exception ex) when(ex is InvalidOperationException or InvalidDataException or ArgumentException or KeyNotFoundException or
            FormatException or System.Text.Json.JsonException or GraphDiagnosticException){return null;}
    }

    internal static Prepared Prepare(ForgeSceneManifest scene,ForgeSceneManifest[] catalog,SceneGraphSource? source,SceneSignalSettings settings)
    {
        if(!settings.SourcesAvailable(scene,source?.Document))throw Unavailable();
        var draft=QuestJournalAuthoring.MakeDraft(scene,catalog,source);var baseline=draft.Document;
        Guid entry=draft.InsertSceneSignalRoutes(scene,settings);_=draft.Compile();
        return new(draft,baseline,entry);
    }
}

internal sealed partial class SceneGraphDraft
{
    internal static bool SignalReceiverIndependent(GraphDocument graph,HashSet<Guid> owned,Guid receiver)
    {
        if(!TryReadObjectRuleOwners(graph,out var owners)||owners.Keys.Any(owned.Contains)||
            ReadLinks(graph).Any(link=>link.Nodes.Values.Any(owned.Contains)))return false;
        bool References(System.Text.Json.JsonElement v)=>v.ValueKind switch
        {
            System.Text.Json.JsonValueKind.String=>Guid.TryParse(v.GetString(),out Guid id)&&owned.Contains(id),
            System.Text.Json.JsonValueKind.Array=>v.EnumerateArray().Any(References),
            System.Text.Json.JsonValueKind.Object=>v.EnumerateObject().Any(p=>References(p.Value)),_=>false
        };
        return !graph.Functions.Any(References)&&!graph.Nodes.Any(n=>!owned.Contains(n.Id)&&n.Properties.Any(p=>
            !(n.NodeTypeId==GraphNodeTypes.EmitUserEvent&&p.Key=="event_id"&&ReadId(n,"event_id")==receiver)&&References(p.Value)));
    }

    internal Guid InsertSceneSignalRoutes(ForgeSceneManifest scene,SceneSignalSettings settings)
    {
        if(!settings.SourcesAvailable(scene,Document))throw SceneSignalAuthoring.Unavailable();
        var next=CreateIsolatedDraft();double y=Math.Max(50,Document.Nodes.Select(n=>n.Position.Y).DefaultIfEmpty(0).Max()+340);
        if((settings.Receiver is null||settings.Inputs.Length>0)&&y+settings.Inputs.Length*280+280>100000)throw SceneSignalAuthoring.Unavailable();
        Guid receiver;
        if(settings.Receiver is Guid existing)
        {
            receiver=existing;
            if(settings.Action!=SceneSignalAction.Keep)
            {
                var shape=SceneSignalAuthoring.Recognize(scene,Document,receiver)??throw SceneSignalAuthoring.Unavailable();
                next.RenameUserEvent(receiver,settings.Name);
                for(int i=0;i<shape.Actions.Length;i++)
                {
                    if(settings.Action==SceneSignalAction.Message)next.SetProperties(shape.Actions[i],settings.Message,null,0);
                    else next.SetProperties(shape.Actions[i],"",settings.Targets[i],0,visible:settings.Action==SceneSignalAction.Show);
                }
            }
        }
        else
        {
            int count=settings.Action==SceneSignalAction.Message?1:settings.Targets.Length;
            receiver=next.AddUserEventReceiver(40,y,320+count*290);
            next.RenameUserEvent(receiver,settings.Name);
            Guid end=next.Document.Connections.Single(e=>e.FromNodeId==receiver).ToNodeId,previous=receiver;
            for(int i=0;i<count;i++)
            {
                Guid node=next.AddNode(settings.Action==SceneSignalAction.Message?GraphNodeTypes.Message:GraphNodeTypes.SetVisible,320+i*290,y);
                if(settings.Action==SceneSignalAction.Message)next.SetProperties(node,settings.Message,null,0);
                else next.SetProperties(node,"",settings.Targets[i],0,visible:settings.Action==SceneSignalAction.Show);
                next.Connect(previous,"out",node);previous=node;
            }
            next.Connect(previous,"out",end);
        }
        for(int i=0;i<settings.Inputs.Length;i++)
        {
            var input=settings.Inputs[i];double row=y+280*(i+1);
            string type=input.Kind switch
            {
                SceneSignalInputKind.Key=>GraphNodeTypes.KeyDown,SceneSignalInputKind.HudButton=>GraphNodeTypes.UiClick,
                SceneSignalInputKind.ZoneEnter=>GraphNodeTypes.TriggerEnter,SceneSignalInputKind.ZoneExit=>GraphNodeTypes.TriggerExit,
                _=>throw SceneSignalAuthoring.Unavailable()
            };
            Guid source=next.AddNode(type,40,row);next.SetProperties(source,input.Key??"",input.Target,0);
            Guid emit=next.AddUserEventEmitter(receiver,330,row),end=next.AddNode(GraphNodeTypes.End,620,row);
            next.Connect(source,"out",emit);next.Connect(emit,"out",end);
        }
        _=next.Compile();Change(next.Document);return receiver;
    }
}
