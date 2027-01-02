using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal enum InventorySlotAction { None, Consume, Heal, GrantShared }

/// <summary>Shared effect terminology; graph recognition uses the exact authored RU/EN variants.</summary>
internal static class InventorySlotEffectText
{
    internal static string Mode=>ProjectItems.L("Увеличить параметр","Increase parameter");
    internal static string Key=>ProjectItems.L("Параметр (например, опыт или репутация)","Parameter (e.g. XP or reputation)");
    internal static string Amount=>ProjectItems.L("Увеличить на","Increase by");
    internal static string EditHelp=>ProjectItems.L("Для прибавки к параметру можно также изменить её величину.","For a parameter effect, you can also edit the increase.");
    internal static string Sample=>ProjectItems.L("Пробное значение параметра","Sample parameter value");
    internal static string Preview(int before,int after,string key,int initial,int result)=>string.Format(System.Globalization.CultureInfo.InvariantCulture,
        ProjectItems.L("Количество: {0} → {1} · {2}: {3} → {4}","Quantity: {0} → {1} · {2}: {3} → {4}"),before,after,key,initial,result);
    private static string Lang(string ru,string en,int? language)=>language switch{0=>ru,1=>en,_=>ProjectItems.L(ru,en)};
    internal static string Description(InventorySlotSpec spec,int? language=null)=>string.Format(System.Globalization.CultureInfo.InvariantCulture,
        Lang("{0}: списать {1}, увеличить «{2}» на {3}.","{0}: consume {1}, increase ‘{2}’ by {3}.",language),spec.Name,spec.Cost,spec.EffectKey,spec.EffectAmount);
    internal static string Blocked(string key,int? language=null)=>string.Format(System.Globalization.CultureInfo.InvariantCulture,
        Lang("«{0}» переполнен или отрицателен. Предмет не потрачен.","‘{0}’ is full or negative. Item not spent.",language),key);
}

/// <summary>One fixed item stack. The exact public shared key remains its persistent quantity.</summary>
internal sealed record InventorySlotSpec(string Name,string Key,string Icon,InventorySlotAction Action,int Cost,int Healing,string? EffectKey=null,int EffectAmount=0)
{
    internal bool IsValid=>Name is {Length:>0 and <=40}&&!string.IsNullOrWhiteSpace(Name)&&!Name.Any(char.IsControl)&&
        CollectibleScriptSettings.IsCounterKey(Key)&&HudLayout.IsAssetPath(Icon)&&
        (Action==InventorySlotAction.GrantShared?CollectibleScriptSettings.IsCounterKey(EffectKey)&&EffectKey!=Key&&EffectAmount is >=1 and <=1_000_000:EffectKey is null&&EffectAmount==0)&&
        (Action switch{InventorySlotAction.None=>Cost==0&&Healing==0,InventorySlotAction.Consume=>Cost is >=1 and <=1_000_000&&Healing==0,
            InventorySlotAction.Heal=>Cost is >=1 and <=100&&Healing is >=1 and <=100,
            InventorySlotAction.GrantShared=>Cost is >=1 and <=1_000_000&&Healing==0,_=>false});
    internal string Description=>Action switch
    {
        InventorySlotAction.None=>EditorLocalization.Format("InventorySlotDetailNone",Name),
        InventorySlotAction.Consume=>EditorLocalization.Format("InventorySlotDetailConsume",Name,Cost),
        InventorySlotAction.Heal=>EditorLocalization.Format("InventorySlotDetailHeal",Name,Cost,Healing),
        InventorySlotAction.GrantShared=>InventorySlotEffectText.Description(this),
        _=>""
    };
}

internal sealed record InventorySlotsSettings(string Screen,string ToggleKey,InventorySlotSpec[] Slots)
{
    internal const int MaximumSlots=12;
    internal bool IsValid=>Screen is {Length:>0 and <=60}&&!string.IsNullOrWhiteSpace(Screen)&&!Screen.Any(char.IsControl)&&
        GraphInputKeys.IsSupported(ToggleKey)&&Slots is {Length:>=2 and <=MaximumSlots}&&Slots.All(s=>s is not null&&s.IsValid)&&
        Slots.Select(s=>s.Key).Distinct(StringComparer.Ordinal).Count()==Slots.Length&&
        Slots.All(s=>s.EffectKey is null||!Slots.Any(other=>other.Key==s.EffectKey));

    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument? source,ProjectSharedKeyReport report,
        IReadOnlySet<string> icons)
    {
        if(!IsValid||report.Incomplete||ScenePlayer.Read(scene).Id is not Guid player||
            !scene.Entities.Any(e=>e.Id==player&&e.Enabled)||!QuestTurnInSettings.AvailableKeys(scene,source).Contains(ToggleKey,StringComparer.Ordinal)||
            SceneHud.Elements(scene).Any(e=>e.Screen==Screen))return false;
        var known=report.Rows.Where(r=>CollectibleScriptSettings.IsCounterKey(r.Key)).Select(r=>r.Key).ToHashSet(StringComparer.Ordinal);
        return Slots.All(s=>known.Contains(s.Key)&&icons.Contains(s.Icon)&&
            (s.EffectKey is null||report.Rows.Any(row=>row.Key==s.EffectKey&&row.ItemName is null)));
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
        // Preserve the exact layout of 2–8 stacks. Nine to twelve use a compact third row.
        // The same 960×540 reference canvas and ordinary HUD elements are used.
        int total=settings.Slots.Length;
        bool compact=total>8,grid=total>3;
        int columns=compact?4:grid?(total+1)/2:total;
        double spacing=grid?220:total==2?330:270;
        for(int i=0;i<total;i++)
        {
            int row=i/columns,column=i%columns,rowCount=Math.Min(columns,total-row*columns);
            var spec=settings.Slots[i];double x=(column-(rowCount-1)/2d)*spacing;
            double imageY=compact?-205+row*112:grid?-195+row*155:-116;
            double countY=compact?imageY+39:grid?imageY+52:-43;
            double selectorY=compact?imageY+66:grid?imageY+90:8;
            var image=new HudImage{Id=Guid.NewGuid(),Text=spec.Name,AssetPath=spec.Icon,Anchor=HudAnchor.Center,
                OffsetX=x,OffsetY=imageY,Width=compact?52:grid?68:100,Height=compact?52:grid?68:100,FontSize=16,Color="#FFFFFF",Stretch=false,Screen=settings.Screen,HiddenAtStart=true,FocusPolicy=HudFocusPolicy.ModalPanelMember};
            var count=new HudText{Id=Guid.NewGuid(),Text=spec.Name+" × ",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=spec.Key},
                Anchor=HudAnchor.Center,OffsetX=x,OffsetY=countY,Width=grid?200:230,Height=compact?24:grid?28:34,FontSize=compact?14:grid?16:18,Color="#FFFFFF",Screen=settings.Screen,HiddenAtStart=true,FocusPolicy=HudFocusPolicy.ModalPanelMember};
            var selector=Button(spec.Name,x,selectorY,grid?200:230,compact?28:grid?36:44);
            images.Add(image);texts.Add(count);buttons.Add(selector);
            slots.Add(new(spec,image.Id,count.Id,selector.Id));members.AddRange([image.Id,count.Id,selector.Id]);
        }
        var detail=new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("InventorySlotChoose"),Anchor=HudAnchor.Center,
            OffsetX=0,OffsetY=compact?140:grid?109:76,Width=790,Height=compact?42:58,FontSize=compact?16:19,Color="#FFFFFF",Screen=settings.Screen,HiddenAtStart=true,FocusPolicy=HudFocusPolicy.ModalPanelMember};
        var apply=Button(EditorLocalization.Get("InventorySlotUse"),-112,compact?207:grid?183:157,200);
        var close=Button(EditorLocalization.Get("InventorySlotClose"),112,compact?207:grid?183:157,200);
        texts.Add(detail);buttons.Add(apply);buttons.Add(close);members.AddRange([detail.Id,apply.Id,close.Id]);
        var candidate=source with{Texts=texts.ToArray(),Images=images.ToArray(),Buttons=buttons.ToArray()};
        HudLayout.Validate(candidate);
        if(members.Count>HudPanelSettings.MaximumElements)throw Unavailable();
        return new(candidate,settings,slots.ToArray(),detail.Id,apply.Id,close.Id,members.ToArray());

        HudButton Button(string caption,double x,double y,double width,double height=44)=>new(){Id=Guid.NewGuid(),Text=caption,Anchor=HudAnchor.Center,
            OffsetX=x,OffsetY=y,Width=width,Height=height,FontSize=18,Color="#FFFFFF",Background="#354457",Screen=settings.Screen,HiddenAtStart=true,FocusPolicy=HudFocusPolicy.ModalPanelMember};
    }
    private static InvalidOperationException Unavailable()=>new(EditorLocalization.Get("InventorySlotsUnavailable"));
}
