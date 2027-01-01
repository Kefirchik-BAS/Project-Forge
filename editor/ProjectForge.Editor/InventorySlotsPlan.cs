using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal enum InventorySlotAction { None, Consume, Heal }

/// <summary>One fixed item stack. The exact public shared key remains its persistent quantity.</summary>
internal sealed record InventorySlotSpec(string Name,string Key,string Icon,InventorySlotAction Action,int Cost,int Healing)
{
    internal bool IsValid=>Name is {Length:>0 and <=40}&&!string.IsNullOrWhiteSpace(Name)&&!Name.Any(char.IsControl)&&
        CollectibleScriptSettings.IsCounterKey(Key)&&HudLayout.IsAssetPath(Icon)&&
        (Action switch{InventorySlotAction.None=>Cost==0&&Healing==0,InventorySlotAction.Consume=>Cost is >=1 and <=1_000_000&&Healing==0,
            InventorySlotAction.Heal=>Cost is >=1 and <=100&&Healing is >=1 and <=100,_=>false});
    internal string Description=>Action switch
    {
        InventorySlotAction.None=>EditorLocalization.Format("InventorySlotDetailNone",Name),
        InventorySlotAction.Consume=>EditorLocalization.Format("InventorySlotDetailConsume",Name,Cost),
        _=>EditorLocalization.Format("InventorySlotDetailHeal",Name,Cost,Healing)
    };
}

internal sealed record InventorySlotsSettings(string Screen,string ToggleKey,InventorySlotSpec[] Slots)
{
    internal bool IsValid=>Screen is {Length:>0 and <=60}&&!string.IsNullOrWhiteSpace(Screen)&&!Screen.Any(char.IsControl)&&
        GraphInputKeys.IsSupported(ToggleKey)&&Slots is {Length:>=2 and <=3}&&Slots.All(s=>s is not null&&s.IsValid)&&
        Slots.Select(s=>s.Key).Distinct(StringComparer.Ordinal).Count()==Slots.Length;

    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument? source,ProjectSharedKeyReport report,
        IReadOnlySet<string> icons)
    {
        if(!IsValid||report.Incomplete||ScenePlayer.Read(scene).Id is not Guid player||
            !scene.Entities.Any(e=>e.Id==player&&e.Enabled)||!QuestTurnInSettings.AvailableKeys(scene,source).Contains(ToggleKey,StringComparer.Ordinal)||
            SceneHud.Elements(scene).Any(e=>e.Screen==Screen))return false;
        var known=report.Rows.Where(r=>CollectibleScriptSettings.IsCounterKey(r.Key)).Select(r=>r.Key).ToHashSet(StringComparer.Ordinal);
        return Slots.All(s=>known.Contains(s.Key)&&icons.Contains(s.Icon));
    }
}

internal sealed record InventorySlotIdentity(InventorySlotSpec Spec,Guid Icon,Guid Count,Guid Selector);
internal sealed record InventorySlotsPlan(HudDocument Hud,InventorySlotsSettings Settings,InventorySlotIdentity[] Slots,
    Guid Detail,Guid Use,Guid Close,Guid[] Elements)
{
    internal IReadOnlyDictionary<string,string> IconDigests { get; init; } = new Dictionary<string,string>(StringComparer.Ordinal);

    /// <summary>Create ordinary, editable scene HUD elements. No new runtime format or persistent selection state.</summary>
    internal static InventorySlotsPlan Create(HudDocument source,InventorySlotsSettings settings)
    {
        if(!settings.IsValid||source.Texts.Concat(source.Images).Concat(source.Meters).Concat(source.Buttons).Any(e=>e.Screen==settings.Screen)||
            source.Texts.Length+settings.Slots.Length+1>HudLayout.MaxTexts||source.Images.Length+settings.Slots.Length>HudLayout.MaxImages||
            source.Buttons.Length+settings.Slots.Length+2>HudLayout.MaxButtons)throw Unavailable();
        var texts=new List<HudText>(source.Texts);var images=new List<HudImage>(source.Images);var buttons=new List<HudButton>(source.Buttons);
        var slots=new List<InventorySlotIdentity>();var members=new List<Guid>();
        double spacing=settings.Slots.Length==2?330:270;
        for(int i=0;i<settings.Slots.Length;i++)
        {
            var spec=settings.Slots[i];double x=(i-(settings.Slots.Length-1)/2d)*spacing;
            var image=new HudImage{Id=Guid.NewGuid(),Text=spec.Name,AssetPath=spec.Icon,Anchor=HudAnchor.Center,
                OffsetX=x,OffsetY=-116,Width=100,Height=100,FontSize=16,Color="#FFFFFF",Stretch=false,Screen=settings.Screen,HiddenAtStart=true};
            var count=new HudText{Id=Guid.NewGuid(),Text=spec.Name+" × ",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=spec.Key},
                Anchor=HudAnchor.Center,OffsetX=x,OffsetY=-43,Width=230,Height=34,FontSize=18,Color="#FFFFFF",Screen=settings.Screen,HiddenAtStart=true};
            var selector=Button(spec.Name,x,8,230);
            images.Add(image);texts.Add(count);buttons.Add(selector);
            slots.Add(new(spec,image.Id,count.Id,selector.Id));members.AddRange([image.Id,count.Id,selector.Id]);
        }
        var detail=new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("InventorySlotChoose"),Anchor=HudAnchor.Center,
            OffsetX=0,OffsetY=76,Width=790,Height=58,FontSize=19,Color="#FFFFFF",Screen=settings.Screen,HiddenAtStart=true};
        var apply=Button(EditorLocalization.Get("InventorySlotUse"),-112,157,200);
        var close=Button(EditorLocalization.Get("InventorySlotClose"),112,157,200);
        texts.Add(detail);buttons.Add(apply);buttons.Add(close);members.AddRange([detail.Id,apply.Id,close.Id]);
        var candidate=source with{Texts=texts.ToArray(),Images=images.ToArray(),Buttons=buttons.ToArray()};
        HudLayout.Validate(candidate);
        if(members.Count>HudPanelSettings.MaximumElements)throw Unavailable();
        return new(candidate,settings,slots.ToArray(),detail.Id,apply.Id,close.Id,members.ToArray());

        HudButton Button(string caption,double x,double y,double width)=>new(){Id=Guid.NewGuid(),Text=caption,Anchor=HudAnchor.Center,
            OffsetX=x,OffsetY=y,Width=width,Height=44,FontSize=18,Color="#FFFFFF",Background="#354457",Screen=settings.Screen,HiddenAtStart=true};
    }
    private static InvalidOperationException Unavailable()=>new(EditorLocalization.Get("InventorySlotsUnavailable"));
}
