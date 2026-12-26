using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Trusted host proposal bound to an exact editor snapshot and locally selected entity; never serialized to a model.</summary>
internal sealed class LocalAiPositionProposal
{
    private readonly ForgeSceneManifest _snapshot;
    private readonly ForgeSceneEntity _entity;
    private readonly ForgeSceneComponent _component;
    private readonly double _beforeX,_beforeY,_x,_y;
    internal Guid TargetId=>_entity.Id;
    internal double BeforeX=>_beforeX;
    internal double BeforeY=>_beforeY;
    internal double X=>_x;
    internal double Y=>_y;

    private LocalAiPositionProposal(ForgeSceneManifest snapshot,ForgeSceneEntity entity,ForgeSceneComponent component,double bx,double by,double x,double y)
    { _snapshot=snapshot;_entity=entity;_component=component;_beforeX=bx;_beforeY=by;_x=x;_y=y; }

    /// <summary>Bind only a validated position draft to one existing local 2D entity, with exact original coordinates.</summary>
    internal static LocalAiPositionProposal? Create(ForgeSceneManifest scene,LocalAiFocusChoice? focus,LocalAiMoveDraft draft)
    {
        if(focus is null||focus.Is3D||focus.Id==Guid.Empty||!Position(draft.X)||!Position(draft.Y))return null;
        var matches=scene.Entities.Where(e=>e.Id==focus.Id).Take(2).ToArray();
        if(matches.Length!=1||!Read(matches[0],out var component,out double x,out double y)||
            Math.Round(x,3)!=draft.BeforeX||Math.Round(y,3)!=draft.BeforeY||x==draft.X&&y==draft.Y)return null;
        return new(scene,matches[0],component!,x,y,draft.X,draft.Y);
    }

    /// <summary>Revalidate the exact current snapshot, target and before position. Only return a new in-memory scene; no file changes.</summary>
    internal bool TryPlan(ForgeSceneManifest current,IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden,out ForgeSceneManifest result)
    {
        result=current;
        if(!ReferenceEquals(current,_snapshot)||locked.Contains(TargetId)||hidden.Contains(TargetId))return false;
        var matches=current.Entities.Where(e=>e.Id==TargetId).Take(2).ToArray();
        if(matches.Length!=1||!ReferenceEquals(matches[0],_entity)||
            !Read(matches[0],out var component,out double x,out double y)||!ReferenceEquals(component,_component)||
            x!=_beforeX||y!=_beforeY)return false;
        // Preserve other transform fields, unknown extension data, ordering and unrelated component/entity references.
        var updated=_component with{Data=new(_component.Data){["position_x"]=_x,["position_y"]=_y}};
        var target=_entity with{Components=_entity.Components.Select(c=>ReferenceEquals(c,_component)?updated:c).ToArray()};
        result=current with{Entities=current.Entities.Select(e=>ReferenceEquals(e,_entity)?target:e).ToArray()};
        return true;
    }

    /// <summary>Require one existing version-1 component with explicit finite coordinates, rather than a default or coerced string.</summary>
    private static bool Read(ForgeSceneEntity entity,out ForgeSceneComponent? component,out double x,out double y)
    {
        x=y=0;component=null;
        var matches=entity.Components.Where(c=>c.TypeId=="forge.transform2d").Take(2).ToArray();
        if(matches.Length!=1||matches[0].SchemaVersion!=1||matches[0].Data is not { } data||
            !data.TryGetValue("position_x",out var bx)||!data.TryGetValue("position_y",out var by)||
            !Number(bx,out x)||!Number(by,out y))return false;
        component=matches[0];return true;
    }

    /// <summary>Accept only numeric CLR values or JSON numbers within the same bounded range as the draft.</summary>
    private static bool Number(object? value,out double result)
    {
        result=value switch{double d=>d,float f=>f,int i=>i,long l=>l,decimal m=>(double)m,
            JsonElement j when j.ValueKind==JsonValueKind.Number&&j.TryGetDouble(out double n)=>n,_=>double.NaN};
        return Position(result);
    }
    private static bool Position(double value)=>double.IsFinite(value)&&Math.Abs(value)<=LocalAiMoveDraft.Limit;
}
