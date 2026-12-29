using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>
    /// A generated read-only HUD/indicator Start call does not mutate pickup flags, stock or pickup visibility.
    /// Recognize it as transparent without moving any authored node, also restoring editability of older projects.
    /// </summary>
    private bool CanSkipPickupPresentationCall(ForgeSceneManifest scene,GraphNode call,IReadOnlyDictionary<Guid,GraphNode> nodes)
    {
        if(!SupportedFunctions(Document.Functions)||ReadId(call,"function_id") is not Guid functionId||
            LocalFunctions().SingleOrDefault(f=>f.Id==functionId) is not {} function||function.Inputs.Length!=0||function.Outputs.Length!=0||
            call.Properties.Any(p=>p.Key!="function_id"))return false;
        // Exact mission matcher accepts only the generated read-only captions and bounded refresh.
        if(RecognizeMissionHudEdit(scene,function,true) is not null)return true;
        // The visibility function must be an exact diamond, targeting one independent nonphysical sprite.
        var doc=Document;var edges=new HashSet<GraphConnection>();
        GraphNode? Out(GraphNode from,string port="out")
        {
            var found=doc.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).Take(2).ToArray();
            if(found is not [var edge]||edge.ToPortId!="in"||!nodes.TryGetValue(edge.ToNodeId,out var target))return null;
            edges.Add(edge);return target;
        }
        if(!nodes.TryGetValue(function.EntryNodeId,out var entry)||entry.NodeTypeId!=GraphNodeTypes.FunctionEntry||
            Out(entry) is not {NodeTypeId:GraphNodeTypes.BranchSessionInt} condition||
            ReadValue(condition,"operation")!="ge"||!CollectibleScriptSettings.IsCounterKey(ReadValue(condition,"key"))||
            !int.TryParse(ReadValue(condition,"value"),out int threshold)||threshold is <1 or >1_000_000||
            Out(condition,"true") is not {NodeTypeId:GraphNodeTypes.SetVisible} met||
            Out(condition,"false") is not {NodeTypeId:GraphNodeTypes.SetVisible} unmet||
            Out(met) is not {NodeTypeId:GraphNodeTypes.ReturnFunction} result||Out(unmet)?.Id!=result.Id||
            ReadId(met,"entity_id") is not Guid target||ReadId(unmet,"entity_id")!=target||
            !met.Properties.TryGetValue("visible",out var a)||!unmet.Properties.TryGetValue("visible",out var b)||
            a.ValueKind is not (System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False)||
            b.ValueKind is not (System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False)||a.ValueKind==b.ValueKind||
            scene.Entities.SingleOrDefault(e=>e.Id==target) is not {} sprite||!sprite.Enabled||target==ScenePlayer.Read(scene).Id||
            ForgeSceneSprite2D.ReadAssetPath(sprite) is null||SceneBox2D.Read(sprite) is not null||
            SceneDecorBehaviour.Read(sprite) is not null||SceneCSharpBehaviour.Read(sprite) is not null)return false;
        var recognized=edges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
        if(recognized.Count!=5||doc.Connections.Any(e=>(recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId))&&!edges.Contains(e)))return false;
        var calls=doc.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&ReadId(n,"function_id")==functionId).Select(n=>n.Id).ToHashSet();
        return calls.Count>=2&&doc.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.Timer&&ReadValue(n,"interval_ticks")==StateIndicatorRecipeSettings.RefreshTicks.ToString(System.Globalization.CultureInfo.InvariantCulture)&&
            n.Properties.TryGetValue("repeat",out var repeat)&&repeat.ValueKind==System.Text.Json.JsonValueKind.True&&
            doc.Connections.Any(e=>e.FromNodeId==n.Id&&e.FromPortId=="out"&&calls.Contains(e.ToNodeId)));
    }
}
