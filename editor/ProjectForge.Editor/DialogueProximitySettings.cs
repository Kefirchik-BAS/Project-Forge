using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Opt-in proximity for an already recognized dialogue; its zone is an exact existing passive trigger UUID.</summary>
internal sealed record DialogueProximitySettings(Guid Zone,string OutsideText)
{
    internal static string DefaultText=>EditorLocalization.Get("DialogueProximityOutside");
    internal static ForgeSceneEntity[] Zones(ForgeSceneManifest scene,GraphDocument document,Guid? ignoreEnter=null,Guid? ignoreExit=null)
    {
        Guid? player=ScenePlayer.Read(scene).Id;
        if(scene.Entities.FirstOrDefault(e=>e.Id==player&&e.Enabled) is not { } actor||
            SceneBox2D.Read(actor) is not {IsTrigger:false} body)return [];
        // The runtime requires a dynamic player when any enabled object requests native dynamic simulation.
        if(!body.Dynamic&&scene.Entities.Any(e=>e.Enabled&&SceneBox2D.Read(e) is {Dynamic:true} or {Moving:true} or {OneWay:true}))return [];
        var used=document.Nodes.Where(n=>n.Id!=ignoreEnter&&n.Id!=ignoreExit&&n.NodeTypeId is (GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit or GraphNodeTypes.SensorEnter or GraphNodeTypes.SensorExit))
            .Select(n=>SceneGraphDraft.ReadId(n,"entity_id")).ToHashSet();
        return scene.Entities.Where(e=>e.Enabled&&e.Id!=player&&!used.Contains(e.Id)&&
            SceneBox2D.Read(e) is {IsTrigger:true,TriggerAction:0,Dynamic:false,Moving:false} trigger&&body.CanCollide(trigger))
            .OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(e=>e.Id).ToArray();
    }
    internal bool IsValid(ForgeSceneManifest scene,GraphDocument document)=>
        new DialogueGraphText(OutsideText,"1","2","_","_","_","_").IsValid&&Zones(scene,document).Any(e=>e.Id==Zone);
}
