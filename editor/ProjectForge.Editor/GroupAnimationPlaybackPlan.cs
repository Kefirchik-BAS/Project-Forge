namespace ProjectForge.Editor;

internal enum GroupAnimationPlaybackScope { Default,Moving,All }

/// <summary>Independent optional edits; a null field retains its exact authored value.</summary>
internal sealed record GroupAnimationPlaybackRequest(GroupAnimationPlaybackScope Scope,int? AbsoluteRate=null,int? PercentRate=null,
    bool? Loop=null,bool? MotionOnly=null,bool? PingPong=null,bool? Reverse=null);

internal sealed record GroupAnimationPlaybackState(int Rate,bool Loop,bool MotionOnly,bool PingPong,bool Reverse)
{
    internal static GroupAnimationPlaybackState Read(SceneSpriteAnimation clip)=>
        new(clip.FramesPerSecond,clip.Loop,clip.MotionOnly,clip.PingPong,clip.Reverse);
}

internal sealed record GroupAnimationPlaybackRow(Guid EntityId,string EntityName,Guid? ClipId,string? ClipName,
    GroupAnimationPlaybackState? Before,GroupAnimationPlaybackState? After,string? Unavailable)
{
    internal bool Changed=>Unavailable is null&&Before is not null&&After is not null&&Before!=After;
}

internal sealed record GroupAnimationPlaybackReview(GroupAnimationPlaybackRow[] Rows,Dictionary<Guid,ForgeSceneEntity> Changes)
{
    internal int ChangedClips=>Rows.Count(row=>row.Changed);
    internal int Skipped=>Rows.Count(row=>row.Unavailable is not null);
}

/// <summary>Build a bounded read-only plan from the exact selected entities. Never generates frames, clips or bindings.</summary>
internal static class GroupAnimationPlaybackPlan
{
    internal static GroupAnimationPlaybackReview Review(ForgeSceneEntity[] selected,GroupAnimationPlaybackRequest request,
        IReadOnlySet<Guid> hidden)
    {
        if(selected.Length is <2 or >GroupAnimationCopyPlan.Limit||selected.Select(e=>e.Id).Distinct().Count()!=selected.Length||
            !Enum.IsDefined(request.Scope)||request.AbsoluteRate.HasValue&&request.PercentRate.HasValue||
            request.AbsoluteRate is <1 or >60||request.PercentRate is <25 or >400)
            throw new InvalidDataException(EditorLocalization.Get("GroupPlaybackInvalid"));
        var rows=new List<GroupAnimationPlaybackRow>();
        var changes=new Dictionary<Guid,ForgeSceneEntity>();
        foreach(var entity in selected)
        {
            void Skip(string key)=>rows.Add(new(entity.Id,entity.Name,null,null,null,null,key));
            if(hidden.Contains(entity.Id)){Skip("GroupPlaybackProtected");continue;}
            if(entity.PrefabInstance is not null){Skip("GroupPlaybackLinked");continue;}
            var library=SceneAnimationLibrary.Read(entity);
            if(library is null){Skip("GroupPlaybackNoAnimation");continue;}
            var targets=request.Scope switch
            {
                GroupAnimationPlaybackScope.Default=>new HashSet<Guid>{library.DefaultId},
                GroupAnimationPlaybackScope.Moving=>library.MovingId is Guid moving?new HashSet<Guid>{moving}:new HashSet<Guid>(),
                _=>library.Clips.Select(clip=>clip.Id).ToHashSet()
            };
            if(targets.Count==0){Skip("GroupPlaybackNoMoving");continue;}
            var replacements=new Dictionary<Guid,SceneSpriteAnimation>();
            foreach(var named in library.Clips.Where(clip=>targets.Contains(clip.Id)))
            {
                var clip=named.Clip;
                var before=GroupAnimationPlaybackState.Read(clip);
                int fps=request.AbsoluteRate??(request.PercentRate is int percent?
                    (int)Math.Round(clip.FramesPerSecond*percent/100.0,MidpointRounding.AwayFromZero):clip.FramesPerSecond);
                string? blocked=fps is <1 or >60?"GroupPlaybackRateRange":
                    request.Loop==true&&!clip.Loop&&named.NextId.HasValue?"GroupPlaybackTransition":null;
                if(blocked is not null)
                {
                    rows.Add(new(entity.Id,entity.Name,named.Id,named.Name,before,null,blocked));
                    continue;
                }
                var updated=clip with{FramesPerSecond=fps,Loop=request.Loop??clip.Loop,
                    MotionOnly=request.MotionOnly??clip.MotionOnly,PingPong=request.PingPong??clip.PingPong,Reverse=request.Reverse??clip.Reverse};
                updated.Validate();
                var after=GroupAnimationPlaybackState.Read(updated);
                rows.Add(new(entity.Id,entity.Name,named.Id,named.Name,before,after,null));
                if(before!=after)replacements.Add(named.Id,updated);
            }
            if(replacements.Count==0)continue;
            // Keep legacy single-clip storage when no named library migration is needed. A named set retains
            // all original UUIDs, default/moving selections, completion links, holds, regions and markers.
            bool legacy=entity.Components.Single(c=>c.TypeId==SceneSpriteAnimation.TypeId).SchemaVersion is 1 or 2 or 3;
            var revised=library with{Clips=library.Clips.Select(clip=>replacements.TryGetValue(clip.Id,out var next)?clip with{Clip=next}:clip).ToArray()};
            revised.Validate();
            changes.Add(entity.Id,legacy?revised.Default.Clip.Write(entity):revised.Write(entity));
        }
        return new(rows.ToArray(),changes);
    }
}
