using ProjectForge.VisualLogic;
using System.Globalization;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Optional exact linked exit/indicator settings for the existing countdown editor.</summary>
internal sealed record TimedPuzzleFeedback(string? Key,Guid? Button,string Hint,string Success);
internal sealed record TimedPuzzleEditLink(TimedActivationEditShape Timer,ObjectiveGateEditShape Gate,Guid Lamp,Guid Prompt,Guid? KeyNode,Guid? ButtonNode,string PromptFormat,string[] FreeKeys,Guid[] FreeButtons)
{
    internal TimedPuzzleFeedback Initial=>new(Timer.Key,Timer.Button,Gate.Hint,Gate.Initial.Success);
    internal bool Accepts(TimedPuzzleFeedback value)=>(value.Key is not null)==KeyNode.HasValue&&value.Button.HasValue==ButtonNode.HasValue&&
        (value.Key is null||FreeKeys.Contains(value.Key,StringComparer.Ordinal))&&(!value.Button.HasValue||FreeButtons.Contains(value.Button.Value))&&
        new ObjectiveGateEditValues(1,value.Hint,value.Success).IsValid;
    internal string Near(TimedPuzzleFeedback value)=>string.Format(CultureInfo.InvariantCulture,PromptFormat,value.Key??"");

    /// <summary>Patch only explicit input/feedback literals, preserving every graph edge, key and object ID.</summary>
    internal void AddChanges(TimedPuzzleFeedback value,Dictionary<Guid,(string Property,JsonElement Value)> patch)
    {
        var before=Initial;
        void Text(Guid id,string property,string text)=>patch.Add(id,(property,JsonSerializer.SerializeToElement(text)));
        if(value.Key!=before.Key&&KeyNode is Guid key){Text(key,"key",value.Key!);Text(Prompt,"text",Near(value));}
        if(value.Button!=before.Button&&ButtonNode is Guid button)patch.Add(button,("button_id",JsonSerializer.SerializeToElement(value.Button!.Value)));
        if(value.Hint!=before.Hint)Text(Gate.Failure,"text",Gate.FailurePrefix(new(1,value.Hint,value.Success)));
        if(value.Success!=before.Success)Text(Gate.Success,"text",value.Success);
    }
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>Only expose linked options on a complete ordinary countdown, positive lamp and matching threshold-one terminal.</summary>
    internal TimedPuzzleEditLink? LinkedTimedPuzzle(ForgeSceneManifest scene,TimedActivationEditShape timer)
    {
        if(!ReferenceEquals(timer.Source,Document))return null;
        var doc=Document;var gates=ObjectiveGateEdits(scene).Where(g=>g.Key==timer.RemainingKey&&g.Threshold==1).Take(2).ToArray();
        if(gates is not [var gate]||ScenePlayer.Read(scene).Id is not Guid actorId||
            scene.Entities.SingleOrDefault(e=>e.Id==actorId&&e.Enabled) is not {} actor||SceneBox2D.Read(actor) is not {} body||
            gate.Trigger==timer.Trigger||gate.Trigger==actorId||timer.Trigger==actorId)return null;
        bool Compatible(Guid id)=>scene.Entities.SingleOrDefault(e=>e.Id==id&&e.Enabled) is {} entity&&QuestTurnInSettings.SupportsEntity(entity)&&ObjectiveGateSettings.PassiveShape(entity) is {} zone&&body.CanCollide(zone);
        if(!Compatible(gate.Trigger)||!Compatible(timer.Trigger))return null;
        var nodes=doc.Nodes.ToDictionary(n=>n.Id);
        GraphNode? Out(GraphNode from,string port="out")=>doc.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).Take(2).ToArray() is [var edge]&&edge.ToPortId=="in"?nodes.GetValueOrDefault(edge.ToNodeId):null;
        if(!nodes.TryGetValue(timer.Entry,out var entry)||Out(entry) is not {} entered||Out(entered) is not {NodeTypeId:GraphNodeTypes.Message} prompt)return null;
        string? format=EditorLocalization.DialogVariants(timer.Key is null?"ScriptTimedNearButton":timer.Button.HasValue?"ScriptTimedNearBoth":"ScriptTimedNearKey")
            .SingleOrDefault(f=>string.Format(CultureInfo.InvariantCulture,f,timer.Key??"")==ReadValue(prompt,"text"));
        if(format is null)return null;
        var lamps=new List<(Guid Target,Guid Condition)>();
        foreach(var fn in LocalFunctions())
        {
            if(!nodes.TryGetValue(fn.EntryNodeId,out var fnEntry)||Out(fnEntry) is not {NodeTypeId:GraphNodeTypes.BranchSessionInt} condition||
                ReadValue(condition,"key")!=timer.RemainingKey||ReadValue(condition,"value")!="1"||Out(condition,"true") is not {NodeTypeId:GraphNodeTypes.SetVisible} met||
                ReadId(met,"entity_id") is not Guid lamp||lamp==timer.Trigger||lamp==gate.Trigger||
                !met.Properties.TryGetValue("visible",out var visible)||visible.ValueKind!=JsonValueKind.True||
                doc.Nodes.FirstOrDefault(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&ReadId(n,"function_id")==fn.Id) is not {} call||
                !CanSkipPickupPresentationCall(scene,call,nodes)||doc.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.SetVisible&&ReadId(n,"entity_id")==lamp)!=2)continue;
            lamps.Add((lamp,condition.Id));
        }
        if(lamps.Count!=1)return null;var indicator=lamps[0];
        var conditions=doc.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchSessionInt&&ReadValue(n,"key")==timer.RemainingKey).Select(n=>n.Id).ToHashSet();
        if(!conditions.SetEquals(conditions.Where(timer.Nodes.Contains).Append(gate.Condition).Append(indicator.Condition)))return null;
        Guid? keyNode=doc.Nodes.SingleOrDefault(n=>timer.Nodes.Contains(n.Id)&&n.NodeTypeId==GraphNodeTypes.KeyDown)?.Id;
        Guid? buttonNode=doc.Nodes.SingleOrDefault(n=>timer.Nodes.Contains(n.Id)&&n.NodeTypeId==GraphNodeTypes.UiClick)?.Id;
        var other=doc with{Nodes=doc.Nodes.Where(n=>n.Id!=keyNode&&n.Id!=buttonNode).ToArray()};
        var link=new TimedPuzzleEditLink(timer,gate,indicator.Target,prompt.Id,keyNode,buttonNode,format,QuestTurnInSettings.AvailableKeys(scene,other),QuestTurnInSettings.AvailableButtons(scene,other).Select(b=>b.Id).ToArray());
        return link.Accepts(link.Initial)?link:null;
    }
}
