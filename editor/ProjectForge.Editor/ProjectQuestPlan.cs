using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One persistent state objective, an owned item threshold, or an exact future trigger entry.
/// Item objectives never spend items. A trigger objective has no key and Required=0.</summary>
internal sealed record QuestGoal(string Title,string? Key,int Required,ForgeItemDefinition? Item=null,Guid? TriggerId=null,bool Exact=false)
{
    internal Guid? DestructionTarget=>GraphNodeTypes.TryGetDestructionEventTarget(Key,out Guid target)?target:null;
    internal bool IsValid=>Title is {Length:>0 and <=80}&&Title==Title.Trim()&&!Title.Any(char.IsControl)&&
        (TriggerId is Guid zone?zone!=Guid.Empty&&Key is null&&Item is null&&Required==0&&!Exact:
            DestructionTarget.HasValue?Item is null&&Exact&&Required==1:
            GraphNodeTypes.IsSessionWatchKey(Key)&&(Item is null||
                Item.Valid&&Key==Item.QuantityKey&&!Exact&&Required is >=1 and <=1_000_000&&Required<=(Item.Capacity??int.MaxValue)));
}
/// <summary>One independently bounded item award; all quest awards are checked before any write.</summary>
internal sealed record QuestItemReward(ForgeItemDefinition Item,int Amount)
{
    internal int Capacity=>Item.Capacity??int.MaxValue;
    internal bool IsValid=>Item is {Valid:true}&&Amount is >=1 and <=1_000_000&&Amount<=Capacity;
}
internal sealed record ProjectQuestSettings(string StateKey,QuestGoal[] Goals,ForgeItemDefinition? Reward,int RewardAmount,string? ExperienceKey=null,int ExperienceAmount=0,string? Title=null,int HudPosition=0,QuestItemReward[]? AdditionalRewards=null,string? ParameterRewardKey=null,int ParameterRewardAmount=0,string? AcceptanceKey=null,int AcceptanceValue=0)
{
    internal const int MaximumGoals=8;
    internal const int MaximumItemRewards=4;
    internal const int PositionCount=6;
    internal const string AcceptedPrefix="Quest.Accepted.";
    internal bool RequiresAcceptance=>AcceptanceKey is not null;
    internal static string AcceptanceFlag(string state)=>AcceptedPrefix+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(state)))[..32];
    internal string AcceptedKey=>AcceptanceFlag(StateKey);
    internal int Pending=>Goals.Length;
    internal int Done=>Goals.Length+1;
    internal int Capacity=>Reward?.Capacity??int.MaxValue;
    internal QuestItemReward[] ItemRewards=>Reward is {} item ? [new QuestItemReward(item,RewardAmount), .. (AdditionalRewards??[])] : AdditionalRewards??[];
    internal string[] GoalKeys=>Goals.Select(g=>g.Key).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
    internal bool IsValid=>GraphNodeTypes.IsSessionWatchKey(StateKey)&&!StateKey.StartsWith(AcceptedPrefix,StringComparison.OrdinalIgnoreCase)&&Goals is {Length:>=1 and <=MaximumGoals}&&HudPosition is >=0 and <PositionCount&&
        (Title is null||Title is {Length:>0 and <=40}&&Title==Title.Trim()&&!Title.Any(char.IsControl))&&Goals.All(g=>g is {IsValid:true})&&
        Goals.Select(g=>g.TriggerId).OfType<Guid>().Distinct().Count()==Goals.Count(g=>g.TriggerId.HasValue)&&
        Goals.Select(g=>g.DestructionTarget).OfType<Guid>().Distinct().Count()==Goals.Count(g=>g.DestructionTarget.HasValue)&&
        (Reward is not null||RewardAmount==0)&&ItemRewards.Length<=MaximumItemRewards&&
        ItemRewards.All(r=>r is {IsValid:true}&&r.Item.QuantityKey!=StateKey&&!r.Item.QuantityKey.StartsWith(AcceptedPrefix,StringComparison.OrdinalIgnoreCase)&&!GoalKeys.Contains(r.Item.QuantityKey))&&
        ItemRewards.Select(r=>r.Item.QuantityKey).Distinct(StringComparer.Ordinal).Count()==ItemRewards.Length&&
        Goals.All(g=>g.Key!=StateKey&&g.Key?.StartsWith(AcceptedPrefix,StringComparison.OrdinalIgnoreCase)!=true)&&
        (ExperienceKey is null?ExperienceAmount==0:CollectibleScriptSettings.IsCounterKey(ExperienceKey)&&
            ExperienceAmount is >=1 and <=1_000_000&&ExperienceKey!=StateKey&&!ExperienceKey.StartsWith(AcceptedPrefix,StringComparison.OrdinalIgnoreCase)&&ItemRewards.All(r=>r.Item.QuantityKey!=ExperienceKey)&&!GoalKeys.Contains(ExperienceKey))&&
        (ParameterRewardKey is null?ParameterRewardAmount==0:CollectibleScriptSettings.IsCounterKey(ParameterRewardKey)&&
            ParameterRewardAmount is >=1 and <=1_000_000&&ParameterRewardKey!=StateKey&&!ParameterRewardKey.StartsWith(AcceptedPrefix,StringComparison.OrdinalIgnoreCase)&&ParameterRewardKey!=ExperienceKey&&
            ItemRewards.All(r=>r.Item.QuantityKey!=ParameterRewardKey)&&!GoalKeys.Contains(ParameterRewardKey))&&
        (AcceptanceKey is null?AcceptanceValue==0:CollectibleScriptSettings.IsCounterKey(AcceptanceKey)&&AcceptanceKey!=StateKey&&
            !AcceptanceKey.StartsWith(AcceptedPrefix,StringComparison.OrdinalIgnoreCase)&&AcceptanceKey!=ExperienceKey&&AcceptanceKey!=ParameterRewardKey&&
            ItemRewards.All(r=>r.Item.QuantityKey!=AcceptanceKey)&&AcceptanceValue!=0&&
            !GoalKeys.Contains(AcceptedKey)&&ItemRewards.All(r=>r.Item.QuantityKey!=AcceptedKey));
    internal static bool ConflictingGraph(GraphDocument? source,string state)=>source?.Nodes.Any(n=>
        (n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)&&SceneGraphDraft.ReadValue(n,"key")==state)==true;
    internal bool TriggersAvailable(ForgeSceneManifest scene,GraphDocument? source)=>Goals.Where(g=>g.TriggerId.HasValue).All(g=>
        scene.Entities.SingleOrDefault(e=>e.Id==g.TriggerId&&e.Enabled) is {} entity&&QuestTurnInSettings.CanAttach(scene,entity,source)&&
        entity.PrefabInstance is null&&!(source?.Nodes??[]).Any(n=>
            (n.NodeTypeId is GraphNodeTypes.SensorEnter or GraphNodeTypes.SensorExit)&&SceneGraphDraft.ReadId(n,"entity_id")==entity.Id));
    /// <summary>Defeat and destruction goals reference only actual enabled scene objects and their private read-only latch.</summary>
    internal bool DestructionGoalsAvailable(ForgeSceneManifest scene)
    {
        var targets=ProjectService.GraphDestructionTargets(scene);
        return Goals.All(g=>g.DestructionTarget is not Guid id||targets.Contains(id));
    }
    /// <summary>A new explicitly named public key is allowed only after a complete census. No project file is written.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument? source,ProjectSharedKeyReport report,IReadOnlyList<ForgeItemDefinition> items)
    {
        if(!IsValid||report.Incomplete||!ConsumableRecipeSettings.HasPlayer(scene)||ConflictingGraph(source,StateKey)||
            !TriggersAvailable(scene,source)||!DestructionGoalsAvailable(scene)||items.Any(i=>i.QuantityKey==StateKey)||ItemRewards.Any(r=>!items.Contains(r.Item))||
            Goals.Any(g=>g.Item is {} item&&!items.Contains(item))||
            !GoalKeys.All(key=>GraphNodeTypes.IsDestructionEventKey(key)||report.Rows.Any(row=>row.Key==key))||
            ItemRewards.Any(r=>!report.Rows.Any(row=>row.Key==r.Item.QuantityKey))||
            ExperienceKey is not null&&(ProgressionAuthoring.ExperienceKey(scene,source)!=ExperienceKey||items.Any(i=>i.QuantityKey==ExperienceKey)||
                !report.Rows.Any(r=>r.Key==ExperienceKey))||
            ParameterRewardKey is not null&&(items.Any(i=>i.QuantityKey==ParameterRewardKey)||
                !report.Rows.Any(r=>r.Key==ParameterRewardKey&&r.ItemName is null)))return false;
        if(RequiresAcceptance&&(!report.Rows.Any(r=>r.Key==AcceptanceKey&&r.ItemName is null)||items.Any(i=>i.QuantityKey==AcceptanceKey||i.QuantityKey==AcceptedKey)||
            report.Rows.Any(r=>r.Key==AcceptedKey)||report.Rows.Length+(report.Rows.Any(r=>r.Key==StateKey)?1:2)>GraphSessionState.MaxKeys||
            ConflictingGraph(source,AcceptedKey)))return false;
        var state=report.Rows.SingleOrDefault(r=>r.Key==StateKey);
        return state is null||state.References.All(r=>r.Usage.GraphWrites==0&&r.Usage.BehaviourWrites==0)&&
            state.InitialValue is null or 0;
    }
}

internal sealed record ProjectQuestPlan(ForgeSceneManifest Scene,ProjectQuestSettings Settings,Guid Caption,Guid Progress,Guid Claim)
{
    internal Guid[] Elements=>[Caption,Progress,Claim];
}
internal static class ProjectQuestAuthoring
{
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry);
    internal static string L(string ru,string en)=>ProjectItems.L(ru,en);
    /// <summary>A real authored reply with one unambiguous persistent result, rather than a guessed name or key.
    /// Use the ordinary shared-value equality; changed dialogue effects can be edited in the graph.
    /// A result already present at project start is not advertised as a future dialogue response.</summary>
    internal sealed record DialogueAnswerResult(Guid Owner,Guid Effect,string Key,int Value,string Label);
    internal static DialogueAnswerResult[] DialogueAnswers(ForgeSceneManifest scene,GraphDocument? graph,ProjectSharedKeyReport report)
    {
        if(graph is null||report.Incomplete)return [];
        var known=report.Rows.Where(r=>r.ItemName is null&&CollectibleScriptSettings.IsCounterKey(r.Key)&&
            !r.Key.StartsWith(ProjectQuestSettings.AcceptedPrefix,StringComparison.OrdinalIgnoreCase)&&
            r.References.Sum(x=>x.Usage.GraphWrites)==1&&r.References.Sum(x=>x.Usage.BehaviourWrites)==0&&
            r.References.All(x=>x.SceneId==scene.SceneId||x.Usage.GraphWrites==0)).ToDictionary(r=>r.Key,StringComparer.Ordinal);
        if(known.Count==0)return [];
        var writers=graph.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)
            .GroupBy(n=>SceneGraphDraft.ReadValue(n,"key")??"",StringComparer.Ordinal)
            .ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.Ordinal);
        var results=new List<DialogueAnswerResult>();
        var ownersWithDialogue=SceneHud.Read(scene).Texts.Select(t=>t.Screen).OfType<string>()
            .Where(s=>s.StartsWith("Dialogue ",StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        foreach(var npc in scene.Entities.Where(x=>x.Enabled&&ownersWithDialogue.Contains("Dialogue "+x.Id.ToString("N"))).OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(x=>x.Id))
        {
            if(ObjectDialogueEdit.Recognize(scene,graph,npc.Id) is not {} dialogue)continue;
            for(int page=0;page<dialogue.Initial.Pages.Count;page++)
            {
                var line=dialogue.Initial.Pages[page];
                for(int reply=0;reply<line.Answers.Count;reply++)
                {
                    var answer=line.Answers[reply];
                    for(int effect=0;effect<answer.Actions.Count;effect++)
                    {
                        var action=answer.Actions[effect];Guid id=dialogue.Rows[page].Answers[reply].Effects[effect];
                        if(action.Operation!="set"||action.Amount is 0 or int.MinValue||!known.TryGetValue(action.Key,out var row)||
                            row.InitialValue.GetValueOrDefault()==action.Amount||!writers.TryGetValue(action.Key,out var owners)||
                            owners.Length!=1||owners[0].Id!=id)continue;
                        // Identifiers disambiguate duplicate visible names; the exact shared key/value remains in the graph.
                        string name=npc.Name.Length>36?npc.Name[..36]+"…":npc.Name;
                        string text=answer.Text.Length>58?answer.Text[..58]+"…":answer.Text;
                        string label=L("Ответ NPC: ","NPC reply: ")+name+" · "+text+"  ("+(page+1)+"."+(reply+1)+" · "+npc.Id.ToString("N")[..6]+
                            (answer.Actions.Count>1?" · "+(effect+1):"")+")";
                        results.Add(new(npc.Id,id,action.Key,action.Amount,label));
                    }
                }
            }
        }
        return results.ToArray();
    }
    internal static string Screen(string state)=>"Quest "+state;
    internal static string Waiting(ProjectQuestSettings settings)=>settings.ItemRewards.Length>0?
        L("Задание выполнено. Освободите место и получите награду.","Objectives complete. Make room and claim the reward."):
        L("Цели выполнены. Проверьте доступность награды.","Objectives complete. Check that the reward can be granted.");
    internal static string Completed(ProjectQuestSettings settings)=>settings.ItemRewards.Length>0||settings.ExperienceKey is not null||settings.ParameterRewardKey is not null?
        L("Задание завершено. Награда получена.","Quest complete. Reward received."):L("Задание завершено.","Quest complete.");
    internal static string Unknown=>L("Неизвестный этап задания. Награда заблокирована.","Unknown quest state. Reward blocked.");
    internal static string Progress(int done,int total,string? title=null)=>
        (title is null?"":title+" · ")+L("Цели: ","Goals: ")+done+"/"+total;
    /// <summary>Six nonoverlapping positions at the reference resolution, preserving the original top-right default.</summary>
    internal static (HudAnchor Anchor,int Offset) Position(int position)=>
        position is >=0 and <ProjectQuestSettings.PositionCount
            ?(position<3?HudAnchor.TopRight:HudAnchor.TopLeft,18+(position%3)*174)
            :throw Unavailable();
    /// <summary>Do not silently cover the HUD of another already authored quest, including moved panels.</summary>
    internal static bool PositionAvailable(ForgeSceneManifest scene,int position)
    {
        if(position is <0 or >=ProjectQuestSettings.PositionCount)return false;
        var (anchor,offset)=Position(position);
        double x=anchor==HudAnchor.TopRight?HudLayout.ReferenceWidth-420-18:18;
        return HudLayout.Arrange(SceneHud.Read(scene),HudLayout.ReferenceWidth,HudLayout.ReferenceHeight)
            .Where(p=>p.Element.Screen?.StartsWith("Quest ",StringComparison.Ordinal)==true)
            .All(p=>p.X+p.Width<=x||p.X>=x+420||p.Y+p.Height<=offset||p.Y>=offset+136);
    }
    internal static string GoalCaption(QuestGoal goal)=>goal.Item is {} item?goal.Title+" · "+item.Name+" × "+goal.Required:goal.Title;
    internal static InvalidOperationException Unavailable()=>new(L("Задание недоступно: проверьте свободный ключ состояния, цели, награду и зоны.",
        "Quest unavailable: check the unused state key, objectives, reward and zones."));
    internal static ProjectQuestPlan Create(ForgeSceneManifest scene,ProjectQuestSettings settings)
    {
        if(!settings.IsValid||!ConsumableRecipeSettings.HasPlayer(scene)||!settings.TriggersAvailable(scene,null)||!settings.DestructionGoalsAvailable(scene))
            throw Unavailable();
        var hud=SceneHud.Read(scene);string screen=Screen(settings.StateKey);
        if(!PositionAvailable(scene,settings.HudPosition)||SceneHud.Elements(scene).Any(e=>e.Screen==screen)||hud.Texts.Length+2>HudLayout.MaxTexts||
            hud.Buttons.Length+1>HudLayout.MaxButtons)throw Unavailable();
        var (anchor,offset)=Position(settings.HudPosition);
        var caption=new HudText{Id=Guid.NewGuid(),Text=GoalCaption(settings.Goals[0]),Anchor=anchor,
            OffsetX=18,OffsetY=offset,Width=420,Height=54,FontSize=18,Color="#FFFFFF",Screen=screen,HiddenAtStart=settings.RequiresAcceptance};
        var progress=new HudText{Id=Guid.NewGuid(),Text=Progress(0,settings.Goals.Length,settings.Title),Anchor=anchor,
            OffsetX=18,OffsetY=offset+58,Width=420,Height=32,FontSize=16,Color="#FFFFFF",Screen=screen,HiddenAtStart=settings.RequiresAcceptance};
        var claim=new HudButton{Id=Guid.NewGuid(),Text=L("Получить награду","Claim reward"),Anchor=anchor,
            OffsetX=18,OffsetY=offset+94,Width=260,Height=42,FontSize=17,Color="#FFFFFF",Background="#354457",Screen=screen,HiddenAtStart=true,FocusPolicy=HudFocusPolicy.HideWhileModal};
        var next=hud with{Texts=hud.Texts.Concat([caption,progress]).ToArray(),Buttons=hud.Buttons.Append(claim).ToArray()};
        HudLayout.Validate(next);
        return new(SceneHud.Write(scene,next),settings,caption.Id,progress.Id,claim.Id);
    }

    /// <summary>Compile exactly against prospective editable HUD and the current scene's real triggers.</summary>
    internal static Prepared Prepare(ProjectQuestPlan plan,ForgeSceneManifest[] catalog,SceneGraphSource? source)
    {
        var scene=plan.Scene;var colliders=ProjectService.GraphColliderTargets(scene);
        var targets=ProjectService.GraphSceneTargets(scene,catalog);var entities=ProjectService.GraphEntities(scene);
        var buttons=ProjectService.GraphButtons(scene);var hud=ProjectService.GraphHudElements(scene);var texts=ProjectService.GraphHudTexts(scene);
        var behaviours=ProjectService.GraphBehaviourKinds(scene);var animation=ProjectService.GraphAnimationTargets(scene);
        var transforms=ProjectService.GraphTransformTargets(scene);var lights=ProjectService.GraphLights(scene);var emitters=ProjectService.GraphEmitters(scene);
        var objects3D=ProjectService.GraphObjects3D(scene);var dynamic3D=ProjectService.GraphDynamicBodies3D(scene);
        var physical3D=ProjectService.GraphPhysicalBodies3D(scene);var position3D=ProjectService.GraphPositionTargets3D(scene);
        var draft=source is null?SceneGraphDraft.Create(scene.Name,colliders.Triggers,targets,entities,buttons,hud,animation.Animations,
            animation.Clips,colliders.Dynamic,colliders.Solid,colliders.Angular,transforms,lights,emitters,objects3D,dynamic3D,physical3D,position3D,
            animation.Markers,texts,behaviours,explicitEnd:true,nativeSensors:colliders.NativeSensors):
            new SceneGraphDraft(source.Document,colliders.Triggers,targets,entities,buttons,hud,animation.Animations,
                animation.Clips,colliders.Dynamic,colliders.Solid,colliders.Angular,transforms,lights,emitters,objects3D,dynamic3D,physical3D,position3D,
                animation.Markers,texts,behaviours,nativeSensors:colliders.NativeSensors);
        draft.SetDestructionTargets(ProjectService.GraphDestructionTargets(scene));
        var baseline=draft.Document;Guid entry=draft.InsertProjectQuest(plan);
        _=draft.Compile();SceneHud.ValidateBindings(scene,draft.Document);return new(draft,baseline,entry);
    }

    /// <summary>Do not publish newly generated HUD after an Undo: require progress, observations and reward route.</summary>
    internal static void RequireActions(GraphDocument document,ProjectQuestPlan plan)
    {
        var settings=plan.Settings;
        bool Executable(GraphNode n)=>document.Connections.Any(e=>e.FromNodeId==n.Id&&e.FromPortId=="out");
        bool Watch(string key)=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SessionIntChanged&&
            SceneGraphDraft.ReadValue(n,"key")==key&&Executable(n)&&
            (GraphNodeTypes.IsDestructionEventKey(key)?SceneGraphDraft.ReadValue(n,"change_direction")=="3"&&SceneGraphDraft.ReadValue(n,"watch_threshold")=="1":
                SceneGraphDraft.ReadValue(n,"change_direction")=="0"));
        bool Command(string key,string op,int amount)=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&
            SceneGraphDraft.ReadValue(n,"key")==key&&SceneGraphDraft.ReadValue(n,"operation")==op&&!n.Properties.ContainsKey("operand_variable_id")&&
            n.Properties.TryGetValue("value",out var number)&&number.ValueKind==System.Text.Json.JsonValueKind.Number&&
            number.TryGetInt32(out int actual)&&actual==amount);
        bool Visible(bool show)=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudVisible&&SceneGraphDraft.ReadId(n,"element_id")==plan.Claim&&
            n.Properties.TryGetValue("visible",out var value)&&value.ValueKind==(show?System.Text.Json.JsonValueKind.True:System.Text.Json.JsonValueKind.False));
        if(!Watch(settings.StateKey)||!settings.GoalKeys.All(Watch)||
            settings.RequiresAcceptance&&(!Watch(settings.AcceptanceKey!)||!Command(settings.AcceptedKey,"set",1)||
                !new[]{plan.Caption,plan.Progress}.All(id=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudVisible&&SceneGraphDraft.ReadId(n,"element_id")==id)))||
            !settings.Goals.Select(g=>g.TriggerId).OfType<Guid>().All(id=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&
                SceneGraphDraft.ReadId(n,"entity_id")==id&&Executable(n)))||
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&SceneGraphDraft.ReadId(n,"button_id")==plan.Claim&&Executable(n))||
            !new[]{plan.Caption,plan.Progress}.All(id=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&SceneGraphDraft.ReadId(n,"element_id")==id))||
            !Visible(true)||!Visible(false)||settings.ItemRewards.Any(r=>!Command(r.Item.QuantityKey,"add",r.Amount))||
            !Enumerable.Range(1,settings.Done).All(stage=>Command(settings.StateKey,"set",stage))||
            settings.ExperienceKey is string xp&&!Command(xp,"add",settings.ExperienceAmount)||
            settings.ParameterRewardKey is string parameter&&!Command(parameter,"add",settings.ParameterRewardAmount))throw Unavailable();
    }
}
