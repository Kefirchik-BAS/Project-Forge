using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Local dimensions for independent trigger zones, never physical collider edits.</summary>
internal enum GroupTriggerZoneSizeMode { Sprite,Collider,Fixed }

internal readonly record struct GroupTriggerZoneRequest(GroupColliderScope Scope,GroupTriggerZoneSizeMode Mode,
    double Width,double Height,double NewOffsetX,double NewOffsetY,int NewLayer,int NewMask)
{
    internal bool IsValid=>Enum.IsDefined(Scope)&&Enum.IsDefined(Mode)&&
        (Mode!=GroupTriggerZoneSizeMode.Fixed||Width is >=.1 and <=20000&&Height is >=.1 and <=20000)&&
        (Scope==GroupColliderScope.Existing||
            NewOffsetX is >=-10000 and <=10000&&NewOffsetY is >=-10000 and <=10000&&NewLayer is >=1 and <=8&&NewMask is >=0 and <=255);
}

internal sealed record GroupTriggerZoneRow(Guid Id,string Name,SceneTriggerZone2D? Before,SceneTriggerZone2D? After,
    bool Skipped,string? Blocked,string? Asset=null,string? Digest=null,PixelSize? Pixels=null,TileSourceRect? Region=null)
{
    internal bool Changed=>!Skipped&&Blocked is null&&After.HasValue&&After!=Before;
}

internal sealed record GroupTriggerZoneReview(ForgeSceneManifest Source,GroupTriggerZoneRequest Request,
    GroupTriggerZoneRow[] Rows,int Total,string? Error)
{
    internal bool CanApply=>Error is null&&Rows.Any(row=>row.Changed)&&Rows.All(row=>row.Blocked is null);
}

/// <summary>One reviewed group transaction. Existing zone filters and offsets are always preserved.</summary>
internal static class GroupTriggerZonePlan
{
    internal const int Limit=256;
    private const int ImageLimit=32;
    private const long ByteLimit=64L*1024*1024;

    internal static async Task<GroupTriggerZoneReview> InspectAsync(string root,ForgeSceneManifest scene,ForgeSceneEntity[] selected,
        GroupTriggerZoneRequest request,IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden,CancellationToken token)
    {
        if(!request.IsValid||selected.Length is <2 or >Limit||selected.Select(item=>item.Id).Distinct().Count()!=selected.Length)
            throw new InvalidDataException(EditorLocalization.Get("GroupZoneInvalid"));
        var live=scene.Entities.ToDictionary(item=>item.Id);
        if(selected.Any(item=>!live.TryGetValue(item.Id,out var current)||!ReferenceEquals(current,item)))
            throw new InvalidDataException(EditorLocalization.Get("GroupZoneChanged"));
        var images=new Dictionary<string,(string Digest,PixelSize Size)?>(StringComparer.Ordinal);
        long bytes=0;
        var rows=new List<GroupTriggerZoneRow>();
        foreach(var entity in selected)
        {
            token.ThrowIfCancellationRequested();
            var before=SceneTriggerZone2D.Read(entity);
            bool applicable=before.HasValue?request.Scope!=GroupColliderScope.Missing:request.Scope!=GroupColliderScope.Existing;
            if(!applicable){rows.Add(new(entity.Id,entity.Name,before,null,true,null));continue;}
            string? blocked=locked.Contains(entity.Id)||hidden.Contains(entity.Id)?"GroupColliderProtected":
                entity.PrefabInstance is not null?"GroupColliderLinked":null;
            var body=SceneBox2D.Read(entity);
            if(blocked is null&&body is {IsTrigger:true})blocked="TriggerZoneConflict";
            if(blocked is not null){rows.Add(new(entity.Id,entity.Name,before,null,false,blocked));continue;}
            double width=request.Width,height=request.Height;
            string? asset=null,digest=null;PixelSize? pixels=null;TileSourceRect? region=null;
            if(request.Mode==GroupTriggerZoneSizeMode.Collider)
            {
                if(body is not {} box||box.Mask is not null)
                {rows.Add(new(entity.Id,entity.Name,before,null,false,"GroupZoneColliderUnavailable"));continue;}
                width=box.Width;height=box.Height;
            }
            else if(request.Mode==GroupTriggerZoneSizeMode.Sprite)
            {
                asset=ForgeSceneSprite2D.ReadAssetPath(entity);region=SceneSpriteRegion.Read(entity);
                if(SceneAnimationLibrary.Read(entity) is not null)
                {rows.Add(new(entity.Id,entity.Name,before,null,false,"GroupColliderAnimated",asset,Region:region));continue;}
                if(asset is null||!ForgeSceneSprite2D.IsValidAssetPath(asset))
                {rows.Add(new(entity.Id,entity.Name,before,null,false,"GroupColliderSpriteMissing",asset,Region:region));continue;}
                if(!images.TryGetValue(asset,out var image))
                {
                    if(images.Count>=ImageLimit)throw new InvalidDataException(EditorLocalization.Get("GroupColliderImageLimit"));
                    try
                    {
                        var data=await SceneSpriteSwap.ReadTargetAsync(root,new(ProjectResourceKind.Sprite,Path.GetFileName(asset),asset));
                        bytes+=data.Bytes.Length;image=(data.Digest,data.Size);
                    }
                    catch(Exception error)when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
                    {image=null;}
                    if(bytes>ByteLimit)throw new InvalidDataException(EditorLocalization.Get("GroupColliderImageLimit"));
                    images.Add(asset,image);
                }
                if(image is not {} valid||region is {} crop&&!crop.Fits(valid.Size))
                {rows.Add(new(entity.Id,entity.Name,before,null,false,"GroupColliderSpriteMissing",asset,Region:region));continue;}
                digest=valid.Digest;pixels=valid.Size;
                var size=SpritePreviewGeometry.BaseSize(region is {} r?new PixelSize(r.Width,r.Height):valid.Size);
                width=size.Width;height=size.Height;
            }
            var after=before is {} zone?zone with{Width=width,Height=height}:
                new SceneTriggerZone2D(width,height,request.NewOffsetX,request.NewOffsetY,request.NewLayer,request.NewMask);
            rows.Add(new(entity.Id,entity.Name,before,after.IsValid?after:null,false,after.IsValid?null:"GroupZoneInvalid",
                asset,digest,pixels,region));
        }
        token.ThrowIfCancellationRequested();
        int total=scene.Entities.Count(item=>SceneTriggerZone2D.Read(item).HasValue)+rows.Count(row=>row.Changed&&!row.Before.HasValue);
        return new(scene,request,rows.ToArray(),total,total>SceneTriggerZone2D.Limit?"TriggerZoneLimit":null);
    }

    /// <summary>Publish only the exact reviewed scene; preserve the component slot and every other record.</summary>
    internal static ForgeSceneManifest Apply(ForgeSceneManifest scene,GroupTriggerZoneReview review)
    {
        if(!review.CanApply)return scene;
        if(!ReferenceEquals(scene,review.Source))throw new InvalidDataException(EditorLocalization.Get("GroupZoneChanged"));
        var rows=review.Rows.Where(row=>row.Changed).ToDictionary(row=>row.Id);
        if(scene.Entities.Count(item=>rows.TryGetValue(item.Id,out var row)&&SceneTriggerZone2D.Read(item)==row.Before)!=rows.Count)
            throw new InvalidDataException(EditorLocalization.Get("GroupZoneChanged"));
        ForgeSceneEntity Edit(ForgeSceneEntity entity)
        {
            if(!rows.TryGetValue(entity.Id,out var row))return entity;
            var zone=row.After!.Value;
            if(row.Before is not {} before)return SceneTriggerZone2D.Write(entity,zone);
            if(zone!=(before with{Width=zone.Width,Height=zone.Height}))
                throw new InvalidDataException(EditorLocalization.Get("GroupZoneChanged"));
            var old=entity.Components.Single(component=>component.TypeId==SceneTriggerZone2D.TypeId);
            var data=new Dictionary<string,object?>(old.Data){["width"]=zone.Width,["height"]=zone.Height};
            var edited=entity with{Components=entity.Components.Select(component=>ReferenceEquals(component,old)?component with{Data=data}:component).ToArray()};
            if(SceneTriggerZone2D.Read(edited)!=zone)throw new InvalidDataException(EditorLocalization.Get("GroupZoneChanged"));
            return edited;
        }
        var entities=scene.Entities.Select(Edit).ToArray();
        SceneTriggerZone2D.ValidateScene(entities);
        return scene with{Entities=entities};
    }
}
