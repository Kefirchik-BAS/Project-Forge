using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One authored choice of a particular conversation stage.</summary>
internal sealed record MultiStepDialogueChoice(string Text,int Destination);

/// <summary>Stable shared Int32 state ID; a row without choices is a persistent ending.</summary>
internal sealed record MultiStepDialogueStage(int Id,string Text,MultiStepDialogueChoice[] Choices);

/// <summary>A bounded, acyclic, persistent conversation using exact existing zone and HUD identities.</summary>
internal sealed record MultiStepDialogueSettings(Guid TriggerId,Guid TextId,Guid FirstButton,Guid SecondButton,
    string StateKey,MultiStepDialogueStage[] Stages,string? FirstKey=null,string? SecondKey=null)
{
    internal const int MaxStageId=999999;

    /// <summary>Every row must be reachable from 0, with all choices targeting actual rows and no cycles.</summary>
    internal bool IsValid
    {
        get
        {
            if(TriggerId==Guid.Empty||TextId==Guid.Empty||FirstButton==Guid.Empty||SecondButton==Guid.Empty||
                TextId==FirstButton||TextId==SecondButton||FirstButton==SecondButton||
                !CollectibleScriptSettings.IsCounterKey(StateKey)||
                FirstKey is not null&&!GraphInputKeys.IsSupported(FirstKey)||
                SecondKey is not null&&!GraphInputKeys.IsSupported(SecondKey)||
                FirstKey is not null&&FirstKey==SecondKey||
                Stages is not {Length:>=2 and <=6}||
                Stages.Any(stage=>stage is null||stage.Id<0||stage.Id>MaxStageId||
                    !GraphNodeTypes.ValidHudText(stage.Text)||stage.Choices is not {Length:<=2}||
                    stage.Choices.Any(choice=>choice is null||!GraphNodeTypes.ValidHudText(choice.Text))))
                return false;
            if(Stages.Select(stage=>stage.Id).Distinct().Count()!=Stages.Length)return false;
            var rows=Stages.ToDictionary(stage=>stage.Id);
            if(!rows.TryGetValue(0,out var start)||start.Choices.Length==0)return false;
            if(Stages.SelectMany(stage=>stage.Choices).Any(choice=>!rows.ContainsKey(choice.Destination)))return false;
            var active=new HashSet<int>();var completed=new HashSet<int>();
            return Visit(0)&&completed.Count==rows.Count;

            bool Visit(int id)
            {
                if(completed.Contains(id))return true;
                if(!active.Add(id))return false;
                foreach(var choice in rows[id].Choices)
                    if(!Visit(choice.Destination))return false;
                active.Remove(id);completed.Add(id);return true;
            }
        }
    }

    /// <summary>A legacy passive trigger or an independent zone may own a conversation without changing its collider.</summary>
    internal static ForgeSceneEntity[] AvailableTriggers(ForgeSceneManifest scene,GraphDocument graph)=>
        scene.Entities.Where(entity=>CanAttachTrigger(scene,entity,graph)).ToArray();

    private static bool CanAttachTrigger(ForgeSceneManifest scene,ForgeSceneEntity entity,GraphDocument graph)
    {
        if(SceneTriggerZone2D.Read(entity) is not {} zone)
            return QuestTurnInSettings.CanAttach(scene,entity,graph);
        if(!entity.Enabled||ScenePlayer.Read(scene).Id is not Guid actor||actor==entity.Id||
            scene.Entities.FirstOrDefault(e=>e.Id==actor&&e.Enabled) is not {} player||
            SceneBox2D.Read(player) is not {} body||!body.CanCollide(zone.SensorShape()))return false;
        return !graph.Nodes.Any(node=>(node.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit)&&
            SceneGraphDraft.ReadId(node,"entity_id")==entity.Id);
    }

    /// <summary>Only initially hidden, unbound, unowned authored captions may be used.</summary>
    internal static HudText[] AvailableTexts(ForgeSceneManifest scene,GraphDocument graph)=>
        MissionHudRecipeSettings.AvailableTexts(scene,graph).Where(text=>text.HiddenAtStart).ToArray();

    /// <summary>Never commandeer an existing click handler or any existing button visibility, text or enabled writer.</summary>
    internal static HudButton[] AvailableButtons(ForgeSceneManifest scene,GraphDocument graph)
    {
        var controlled=graph.Nodes.Where(node=>node.NodeTypeId is GraphNodeTypes.SetHudButtonEnabled or GraphNodeTypes.SetHudButtonText)
            .Select(node=>SceneGraphDraft.ReadId(node,"button_id"))
            .Concat(graph.Nodes.Where(node=>node.NodeTypeId==GraphNodeTypes.SetHudVisible)
                .Select(node=>SceneGraphDraft.ReadId(node,"element_id"))).OfType<Guid>().ToHashSet();
        return QuestTurnInSettings.AvailableButtons(scene,graph)
            .Where(button=>button.HiddenAtStart&&button.Binding is null&&!controlled.Contains(button.Id)).ToArray();
    }

    internal static string[] AvailableKeys(ForgeSceneManifest scene,GraphDocument graph)=>QuestTurnInSettings.AvailableKeys(scene,graph);

    /// <summary>Revalidate every exact current UUID and known scene writer before creating the isolated draft.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument graph)=>
        IsValid&&AvailableTriggers(scene,graph).Any(entity=>entity.Id==TriggerId)&&
        !SceneSessionKeyCatalog.WrittenKeys(scene,graph).Contains(StateKey)&&
        AvailableTexts(scene,graph).Any(text=>text.Id==TextId)&&
        new[]{FirstButton,SecondButton}.All(id=>AvailableButtons(scene,graph).Any(button=>button.Id==id))&&
        new[]{FirstKey,SecondKey}.OfType<string>().All(key=>AvailableKeys(scene,graph).Contains(key,StringComparer.Ordinal));
}
