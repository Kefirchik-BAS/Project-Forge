using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One explicit 2D contact-entry voice addressed by exact scene entities, never an arbitrary audio path.</summary>
internal sealed record ContactSoundRecipeSettings(Guid DynamicBody,Guid OtherBody,Guid SoundTarget)
{
    internal sealed record Body(Guid Id,string Name,SceneBox2D Shape,ForgeMaterial? Material)
    {
        internal ForgeMaterialSound? Sound => Material?.Sound is {IsValid:true} sound?sound:null;
        public override string ToString()=>PortalRepairWindow.Destination.Safe(Name)+" · "+Id.ToString("D");
    }

    /// <summary>Use the authored enabled solid-collider and linked material contracts; no WAV or device access.</summary>
    internal static Body[] Bodies(ForgeSceneManifest scene,ForgeMaterial[] materials)
    {
        var lookup=materials.ToDictionary(m=>m.Id);
        return scene.Entities.Where(e=>e.Enabled).Select(e=>(Entity:e,Shape:SceneBox2D.Read(e)))
            .Where(item=>item.Shape is {IsTrigger:false}).Select(item=>new Body(item.Entity.Id,item.Entity.Name,item.Shape!.Value,
                SceneMaterials.Read(item.Entity) is Guid id?lookup.GetValueOrDefault(id):null))
            .OrderBy(item=>item.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(item=>item.Id).ToArray();
    }
    internal static bool IsDynamic(Body body)=>body.Shape.Dynamic&&!body.Shape.Moving;
    internal static bool Compatible(Body first,Body second)=>IsDynamic(first)&&first.Id!=second.Id&&first.Shape.CanCollide(second.Shape);

    /// <summary>Contact bindings are unordered by UUID; a reversed existing entry must also prevent insertion.</summary>
    internal static bool Used(GraphDocument graph,Guid first,Guid second)
    {
        var pair=GraphContactPair.Create(first,second);
        return graph.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.ContactEnter&&SceneGraphDraft.ReadId(n,"entity_id") is Guid a&&
            SceneGraphDraft.ReadId(n,"other_entity_id") is Guid b&&GraphContactPair.Create(a,b)==pair);
    }

    internal string? Error(Body[] bodies,GraphDocument graph)
    {
        var first=bodies.FirstOrDefault(b=>b.Id==DynamicBody);var second=bodies.FirstOrDefault(b=>b.Id==OtherBody);
        if(first is null||second is null||!Compatible(first,second))return "GraphContactSoundPair";
        if(Used(graph,DynamicBody,OtherBody))return "GraphContactSoundUsed";
        var target=SoundTarget==first.Id?first:SoundTarget==second.Id?second:null;
        return target?.Sound is not null?null:"GraphContactSoundNeedsMaterial";
    }
}
