namespace ProjectForge.Editor;

/// <summary>Four independently selectable visual-only fields. Visibility and shared material values are not copied.</summary>
[Flags]
internal enum RuntimeAppearanceFields { None=0,Opacity=1,Tint=2,MirrorX=4,MirrorY=8,All=15 }
internal sealed record RuntimeAppearanceTransfer(Guid Id,RuntimeAppearanceValue Authored,RuntimeAppearanceValue Live,RuntimeAppearanceFields Fields);

/// <summary>Plan a reversible authoring edit without touching the runtime or shared material library.</summary>
internal static class RuntimeAppearanceTransferPlan
{
    internal const int BatchLimit=64;
    internal static readonly RuntimeAppearanceFields[] Fields=[RuntimeAppearanceFields.Opacity,RuntimeAppearanceFields.Tint,
        RuntimeAppearanceFields.MirrorX,RuntimeAppearanceFields.MirrorY];

    /// <summary>Only changed, valid fields are eligible; a linked material owns opacity and RGB, not local reflection.</summary>
    internal static RuntimeAppearanceFields Available(RuntimeAppearanceValue source,RuntimeAppearanceValue live)
    {
        if(!source.Presentation.IsValid||!live.Presentation.IsValid||source.HasMaterial!=live.HasMaterial)return RuntimeAppearanceFields.None;
        var before=source.Presentation;var after=live.Presentation;
        RuntimeAppearanceFields allowed=RuntimeAppearanceFields.None;
        if(!source.HasMaterial)
        {
            if(before.OpacityPercent!=after.OpacityPercent)allowed|=RuntimeAppearanceFields.Opacity;
            if(before.TintRgb!=after.TintRgb)allowed|=RuntimeAppearanceFields.Tint;
        }
        if(before.MirrorX!=after.MirrorX)allowed|=RuntimeAppearanceFields.MirrorX;
        if(before.MirrorY!=after.MirrorY)allowed|=RuntimeAppearanceFields.MirrorY;
        return allowed;
    }

    /// <summary>Read each scalar independently, so stale edits to selected fields reject the whole transfer.</summary>
    private static int Read(SceneSpritePresentation p,RuntimeAppearanceFields field)=>field switch
    {
        RuntimeAppearanceFields.Opacity=>p.OpacityPercent,
        RuntimeAppearanceFields.Tint=>p.TintRgb,
        RuntimeAppearanceFields.MirrorX=>p.MirrorFlags&1,
        RuntimeAppearanceFields.MirrorY=>p.MirrorFlags&2,
        _=>throw new ArgumentOutOfRangeException(nameof(field))
    };

    /// <summary>Replace only the selected scalar or reflection bit, preserving all other authored data.</summary>
    private static SceneSpritePresentation Write(SceneSpritePresentation p,RuntimeAppearanceFields field,int value)=>field switch
    {
        RuntimeAppearanceFields.Opacity=>p with{OpacityPercent=value},
        RuntimeAppearanceFields.Tint=>p with{TintRgb=value},
        RuntimeAppearanceFields.MirrorX=>p with{MirrorFlags=(p.MirrorFlags&~1)|value},
        RuntimeAppearanceFields.MirrorY=>p with{MirrorFlags=(p.MirrorFlags&~2)|value},
        _=>throw new ArgumentOutOfRangeException(nameof(field))
    };

    /// <summary>Reject invalid/unchanged/unknown fields and stale selected values; an already applied target is an idempotent no-op.</summary>
    internal static bool TryPlan(SceneSpritePresentation current,bool hasMaterial,RuntimeAppearanceTransfer transfer,out SceneSpritePresentation result)
    {
        result=current;
        if(!current.IsValid||hasMaterial!=transfer.Authored.HasMaterial||
            transfer.Fields==RuntimeAppearanceFields.None||(transfer.Fields&~Available(transfer.Authored,transfer.Live))!=0)return false;
        var next=current;
        foreach(var field in Fields)
        {
            if((transfer.Fields&field)==0)continue;
            int before=Read(transfer.Authored.Presentation,field),target=Read(transfer.Live.Presentation,field),actual=Read(current,field);
            if(actual!=before&&actual!=target)return false;
            next=Write(next,field,target);
        }
        if(!next.IsValid)return false;
        result=next;return true;
    }
}
