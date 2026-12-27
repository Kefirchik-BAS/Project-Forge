namespace ProjectForge.Editor;

/// <summary>One light's effective live settings, kept even when its visual is hidden.</summary>
internal readonly record struct RuntimeLightValue(PointLight2D Settings,bool Visible);
internal sealed record RuntimeLightBaseline(Guid Id,string Name,bool Enabled,PointLight2D Settings);
internal sealed record RuntimeLightingBaseline(int Ambient,RuntimeLightBaseline[] Lights);
internal sealed record RuntimeLightingSnapshot(int Ambient,IReadOnlyDictionary<Guid,RuntimeLightValue> Lights);
internal sealed record RuntimeLightRow(RuntimeLightBaseline Source,RuntimeLightValue? Live,RuntimePoseStatus Status);

[Flags]
internal enum RuntimeLightFields { None=0,Radius=1,Intensity=2,Rgb=4,Tint=8,Cone=16,All=31 }
internal sealed record RuntimeLightTransfer(Guid Id,PointLight2D Authored,RuntimeLightValue Live,RuntimeLightFields Fields);
internal sealed record RuntimeAmbientTransfer(int Authored,int Live);
internal sealed record RuntimeLightingTransfer(RuntimeAmbientTransfer? Ambient,RuntimeLightTransfer[] Lights);

/// <summary>Exact source/runtime comparison and field-specific, non-mutating transfer plan for 2D light parameters.</summary>
internal static class RuntimeLightingComparison
{
    internal static readonly RuntimeLightFields[] Fields=[RuntimeLightFields.Radius,RuntimeLightFields.Intensity,RuntimeLightFields.Rgb,
        RuntimeLightFields.Tint,RuntimeLightFields.Cone];

    /// <summary>Freeze scene ambient and all authored light settings at F5 start, including disabled lights.</summary>
    internal static RuntimeLightingBaseline Baseline(ForgeSceneManifest scene)=>new(SceneLighting2D.Ambient(scene),
        scene.Entities.Select(e=>(Entity:e,Light:SceneLighting2D.Read(e))).Where(x=>x.Light.HasValue)
            .Select(x=>new RuntimeLightBaseline(x.Entity.Id,x.Entity.Name,x.Entity.Enabled,x.Light!.Value)).ToArray());

    /// <summary>UUID matching distinguishes disabled and missing sources from a hidden but still configured light.</summary>
    internal static RuntimeLightRow[] Compare(RuntimeLightingBaseline baseline,RuntimeLightingSnapshot live)=>
        baseline.Lights.Select(source=>
        {
            if(!source.Enabled)return new RuntimeLightRow(source,null,RuntimePoseStatus.Disabled);
            if(!live.Lights.TryGetValue(source.Id,out var value))return new RuntimeLightRow(source,null,RuntimePoseStatus.Missing);
            return new RuntimeLightRow(source,value,!value.Settings.IsValid?RuntimePoseStatus.OutOfBounds:
                value.Visible&&value.Settings==source.Settings?RuntimePoseStatus.Unchanged:RuntimePoseStatus.Changed);
        }).ToArray();

    /// <summary>Return only changed, valid light fields; runtime visibility is deliberately not transferable.</summary>
    internal static RuntimeLightFields Available(PointLight2D source,PointLight2D live)
    {
        if(!source.IsValid||!live.IsValid)return RuntimeLightFields.None;
        RuntimeLightFields fields=RuntimeLightFields.None;
        foreach(var field in Fields)if(Read(source,field)!=Read(live,field))fields|=field;
        return fields;
    }

    /// <summary>Map the five bounded integer values to independent fields.</summary>
    internal static int Read(PointLight2D value,RuntimeLightFields field)=>field switch
    {
        RuntimeLightFields.Radius=>value.Radius,RuntimeLightFields.Intensity=>value.Intensity,RuntimeLightFields.Rgb=>value.Rgb,
        RuntimeLightFields.Tint=>value.Tint,RuntimeLightFields.Cone=>value.ConeDegrees,_=>throw new ArgumentOutOfRangeException(nameof(field))
    };

    /// <summary>Preserve other fields exactly when replacing one light parameter.</summary>
    private static PointLight2D Write(PointLight2D value,RuntimeLightFields field,int target)=>field switch
    {
        RuntimeLightFields.Radius=>value with{Radius=target},RuntimeLightFields.Intensity=>value with{Intensity=target},
        RuntimeLightFields.Rgb=>value with{Rgb=target},RuntimeLightFields.Tint=>value with{Tint=target},
        RuntimeLightFields.Cone=>value with{ConeDegrees=target},_=>throw new ArgumentOutOfRangeException(nameof(field))
    };

    /// <summary>Reject stale selected fields, unknown bits and no-op requests; retain independently edited unselected fields.</summary>
    internal static bool TryPlan(PointLight2D current,RuntimeLightTransfer transfer,out PointLight2D result)
    {
        result=current;
        if(!current.IsValid||transfer.Fields==RuntimeLightFields.None||
            (transfer.Fields&~Available(transfer.Authored,transfer.Live.Settings))!=0)return false;
        var next=current;
        foreach(var field in Fields)
        {
            if((transfer.Fields&field)==0)continue;
            int before=Read(transfer.Authored,field),target=Read(transfer.Live.Settings,field),actual=Read(current,field);
            if(actual!=before&&actual!=target)return false;
            next=Write(next,field,target);
        }
        if(!next.IsValid)return false;
        result=next;return true;
    }

    /// <summary>Ambient is a separate scene value; its captured/range-checked source must still match or already equal the target.</summary>
    internal static bool TryPlanAmbient(int current,RuntimeAmbientTransfer transfer,out int result)
    {
        result=current;
        if(current is <0 or >100||transfer.Authored is <0 or >100||transfer.Live is <0 or >100||
            transfer.Authored==transfer.Live||current!=transfer.Authored&&current!=transfer.Live)return false;
        result=transfer.Live;return true;
    }
}
