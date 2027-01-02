using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One persistent, bounded character attribute represented by an ordinary shared game value.</summary>
internal sealed record ProgressionAttribute(string Name,string Key,int Cost,int Maximum,
    int MinimumLevel=0,string? RequiredRankKey=null,int RequiredRank=0)
{
    internal bool Valid=>Name is {Length:>0 and <=32}&&Name==Name.Trim()&&!Name.Any(char.IsControl)&&
        CollectibleScriptSettings.IsCounterKey(Key)&&Cost is >=1 and <=50&&Maximum is >=1 and <=50&&
        MinimumLevel is >=0 and <=100&&(RequiredRankKey is null?RequiredRank==0:
            CollectibleScriptSettings.IsCounterKey(RequiredRankKey)&&RequiredRank is >=1 and <=50);
    internal bool HasPrerequisite=>MinimumLevel>0||RequiredRankKey is not null;
}
internal sealed record ProgressionSettings(string ExperienceKey,string LevelKey,string PointsKey,int XpPerLevel,int MaxLevel,int PointsPerLevel,
    string ToggleKey,ProgressionAttribute[] Attributes)
{
    internal const int MaximumAttributes=6;
    internal string[] Outputs=>Attributes.Select(a=>a.Key).Prepend(PointsKey).Prepend(LevelKey).ToArray();
    internal bool IsValid=>CollectibleScriptSettings.IsCounterKey(ExperienceKey)&&CollectibleScriptSettings.IsCounterKey(LevelKey)&&
        CollectibleScriptSettings.IsCounterKey(PointsKey)&&XpPerLevel is >=1 and <=1_000_000&&MaxLevel is >=2 and <=100&&PointsPerLevel is >=1 and <=10&&
        GraphInputKeys.IsSupported(ToggleKey)&&Attributes is {Length:>=1 and <=MaximumAttributes}&&Attributes.All(a=>a is {Valid:true})&&
        Attributes.Select(a=>a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()==Attributes.Length&&
        Outputs.Append(ExperienceKey).Distinct(StringComparer.Ordinal).Count()==Attributes.Length+3&&
        Attributes.Select((a,i)=>a.MinimumLevel<=MaxLevel&&(a.RequiredRankKey is null||
            Attributes.Take(i).Any(prior=>prior.Key==a.RequiredRankKey&&a.RequiredRank<=prior.Maximum))).All(valid=>valid);
    internal string? LevelRequirement(ProgressionAttribute attribute)=>attribute.MinimumLevel==0?null:
        ProgressionAuthoring.L("Требуется уровень ≥ ","Requires level ≥ ")+attribute.MinimumLevel;
    internal string? RankRequirement(ProgressionAttribute attribute)=>attribute.RequiredRankKey is null?null:
        ProgressionAuthoring.L("Требуется ранг «","Requires rank “")+
        Attributes.Single(prior=>prior.Key==attribute.RequiredRankKey).Name+
        ProgressionAuthoring.L("» ≥ ","” ≥ ")+attribute.RequiredRank;
    internal string PanelTitle=>Attributes.Any(a=>a.HasPrerequisite)?
        ProgressionAuthoring.L("Развитие · * — условия","Progression · * = requirements"):
        ProgressionAuthoring.L("Развитие персонажа","Character progression");
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument? graph,ProjectSharedKeyReport report)
    {
        if(!IsValid||report.Incomplete||!ConsumableRecipeSettings.HasPlayer(scene)||ScenePrimitives3D.Read(scene).Length!=0||
            !QuestTurnInSettings.AvailableKeys(scene,graph).Contains(ToggleKey,StringComparer.Ordinal)||
            SceneHud.Elements(scene).Any(h=>h.Screen==ProgressionAuthoring.Screen)||
            report.Rows.Select(r=>r.Key).Union(Outputs.Append(ExperienceKey),StringComparer.Ordinal).Count()>GraphSessionState.MaxKeys)return false;
        var xp=report.Rows.SingleOrDefault(r=>r.Key==ExperienceKey);
        if(xp?.InitialValue is <0||xp?.ItemName is not null)return false;
        var hud=SceneHud.Read(scene);
        if(hud.Texts.Length+4+Attributes.Length>HudLayout.MaxTexts||hud.Buttons.Length+1+Attributes.Length>HudLayout.MaxButtons||
            5+2*Attributes.Length>HudPanelSettings.MaximumElements)return false;
        return Outputs.All(key=>{
            var row=report.Rows.SingleOrDefault(r=>r.Key==key);
            return row is null||row.ItemName is null&&row.InitialValue is null or 0&&
                row.References.All(r=>r.Usage.GraphWrites==0&&r.Usage.BehaviourWrites==0);
        });
    }
}
internal sealed record ProgressionPlan(ForgeSceneManifest Scene,ProgressionSettings Settings,Guid Status,Guid Xp,Guid Level,Guid Points,
    Guid[] Ranks,Guid[] Upgrade,Guid Close)
{
    internal Guid[] Elements=>[Status,Xp,Level,Points,..Ranks,..Upgrade,Close];
}
internal static class ProgressionAuthoring
{
    internal const string Screen="Progression";
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,GraphDocument Expected,Guid Entry);
    internal static string L(string ru,string en)=>ProjectItems.L(ru,en);
    internal static InvalidOperationException Unavailable()=>new(L("Прокачка недоступна: проверьте отдельные общие ключи, значения, игрока и свободную клавишу.","Progression unavailable: check distinct shared keys, values, player and unused key."));
    /// <summary>Find the exact configured experience binding, not a guessed key name.</summary>
    internal static string? ExperienceKey(ForgeSceneManifest scene,GraphDocument? graph)
    {
        var keys=SceneHud.Read(scene).Texts.Where(t=>t.Screen==Screen&&t.Text is "Опыт: " or "XP: "&&
            t.Binding is {Source:HudValueSource.SessionInt,SessionKey:not null}).Select(t=>t.Binding!.SessionKey!).Distinct(StringComparer.Ordinal).ToArray();
        return keys.Length==1&&graph?.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SessionIntChanged&&SceneGraphDraft.ReadValue(n,"key")==keys[0])==true?keys[0]:null;
    }
    internal static ProgressionPlan Create(ForgeSceneManifest scene,ProgressionSettings settings)
    {
        if(!settings.IsValid||!ConsumableRecipeSettings.HasPlayer(scene)||ScenePrimitives3D.Read(scene).Length!=0||SceneHud.Elements(scene).Any(h=>h.Screen==Screen))
            throw Unavailable();
        var hud=SceneHud.Read(scene);
        int count=settings.Attributes.Length;
        if(hud.Texts.Length+4+count>HudLayout.MaxTexts||hud.Buttons.Length+1+count>HudLayout.MaxButtons||
            5+2*count>HudPanelSettings.MaximumElements)throw Unavailable();
        HudText Text(string text,string? key,double y)=>new(){Id=Guid.NewGuid(),Text=text,Binding=key is null?null:new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key},
            Anchor=HudAnchor.Center,OffsetX=0,OffsetY=y,Width=420,Height=34,FontSize=18,Color="#FFFFFF",Screen=Screen,HiddenAtStart=true,FocusPolicy=HudFocusPolicy.ModalPanelMember};
        HudButton Button(string text,double x,double y,double width)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.Center,OffsetX=x,OffsetY=y,
            Width=width,Height=38,FontSize=16,Color="#FFFFFF",Background="#354457",Screen=Screen,HiddenAtStart=true,FocusPolicy=HudFocusPolicy.ModalPanelMember};
        var status=Text(settings.PanelTitle,null,-168);
        var xp=Text(L("Опыт: ","XP: "),settings.ExperienceKey,-124);var level=Text(L("Уровень: ","Level: "),settings.LevelKey,-88);
        var points=Text(L("Очки навыков: ","Skill points: "),settings.PointsKey,-52);
        // Preserve the original two-rank panel. Larger sets use two columns of rank/upgrade
        // pairs, up to three rows, with centered final odd row on the 960×540 canvas.
        bool grid=count>2;
        (double X,double Y) Place(int i)
        {
            if(!grid)return(0,16+i*70);
            int row=i/2,column=i%2,rowCount=Math.Min(2,count-row*2);
            return((column-(rowCount-1)/2d)*436,8+row*64);
        }
        var ranks=settings.Attributes.Select((a,i)=>Text(a.Name+": ",a.Key,Place(i).Y) with
            {OffsetX=Place(i).X-(grid?102:130),Width=grid?232:240,FontSize=grid?16:18}).ToArray();
        // An asterisk flags conditions without crowding the old button geometry. The attempted upgrade
        // reports the exact unmet condition using the game's ordinary message, before any rank write.
        var upgrades=settings.Attributes.Select((a,i)=>Button((a.HasPrerequisite?L("Улучшить* · ","Upgrade* · "):L("Улучшить · ","Upgrade · "))+a.Cost,
            Place(i).X+(grid?114:130),Place(i).Y,grid?180:220)).ToArray();
        var close=Button(L("Закрыть","Close"),0,grid?205:130,220);
        var next=hud with{Texts=hud.Texts.Concat([status,xp,level,points,..ranks]).ToArray(),Buttons=hud.Buttons.Concat([..upgrades,close]).ToArray()};
        HudLayout.Validate(next);
        return new(SceneHud.Write(scene,next),settings,status.Id,xp.Id,level.Id,points.Id,ranks.Select(r=>r.Id).ToArray(),upgrades.Select(b=>b.Id).ToArray(),close.Id);
    }
    internal static Prepared Prepare(ProgressionPlan plan,ForgeSceneManifest[] catalog,SceneGraphSource? source)
    {
        var scene=plan.Scene;var colliders=ProjectService.GraphColliderTargets(scene);
        var targets=ProjectService.GraphSceneTargets(scene,catalog);var entities=ProjectService.GraphEntities(scene);
        var buttons=ProjectService.GraphButtons(scene);var hud=ProjectService.GraphHudElements(scene);var texts=ProjectService.GraphHudTexts(scene);
        var behaviours=ProjectService.GraphBehaviourKinds(scene);var animation=ProjectService.GraphAnimationTargets(scene);
        var transforms=ProjectService.GraphTransformTargets(scene);var lights=ProjectService.GraphLights(scene);var emitters=ProjectService.GraphEmitters(scene);
        var objects3D=ProjectService.GraphObjects3D(scene);var dynamic3D=ProjectService.GraphDynamicBodies3D(scene);
        var physical3D=ProjectService.GraphPhysicalBodies3D(scene);var position3D=ProjectService.GraphPositionTargets3D(scene);
        var draft=source is null?SceneGraphDraft.Create(scene.Name,colliders.Triggers,targets,entities,buttons,hud,animation.Animations,
            animation.Clips,colliders.Dynamic,colliders.Solid,colliders.Angular,transforms,lights,emitters,objects3D,dynamic3D,physical3D,position3D,
            animation.Markers,texts,behaviours,explicitEnd:true,nativeSensors:colliders.NativeSensors):
            new SceneGraphDraft(source.Document,colliders.Triggers,targets,entities,buttons,hud,animation.Animations,
                animation.Clips,colliders.Dynamic,colliders.Solid,colliders.Angular,transforms,lights,emitters,objects3D,dynamic3D,physical3D,position3D,
                animation.Markers,texts,behaviours,nativeSensors:colliders.NativeSensors);
        var baseline=draft.Document;Guid entry=draft.InsertProgression(plan);
        _=draft.Compile();SceneHud.ValidateBindings(scene,draft.Document);
        return new(draft,baseline,draft.Document,entry);
    }
    /// <summary>Protect the complete generated transaction on Save Together; visual repositioning is permitted.</summary>
    internal static void RequireActions(GraphDocument document,Prepared prepared)
    {
        var old=prepared.Baseline.Nodes.Select(n=>n.Id).ToHashSet();
        var required=prepared.Expected.Nodes.Where(n=>!old.Contains(n.Id)).ToArray();
        var ids=required.Select(n=>n.Id).ToHashSet();
        var nodes=document.Nodes.ToDictionary(n=>n.Id);
        if(required.Any(n=>!nodes.TryGetValue(n.Id,out var current)||current.NodeTypeId!=n.NodeTypeId||
            n.Properties.Count!=current.Properties.Count||n.Properties.Any(p=>!current.Properties.TryGetValue(p.Key,out var value)||value.GetRawText()!=p.Value.GetRawText()))||
            prepared.Expected.Connections.Where(c=>ids.Contains(c.FromNodeId)||ids.Contains(c.ToNodeId)).Any(c=>
                !document.Connections.Any(e=>e.FromNodeId==c.FromNodeId&&e.FromPortId==c.FromPortId&&e.ToNodeId==c.ToNodeId&&e.ToPortId==c.ToPortId)))
            throw Unavailable();
    }
}
