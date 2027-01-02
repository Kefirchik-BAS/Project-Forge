using ProjectForge.VisualLogic;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Recognized scene-owned authoring sets. Copies reuse exact project keys, not another scene's UUIDs or live state.</summary>
internal sealed record SharedInventorySet(Guid SceneId,string SceneName,Guid Entry,InventorySlotsSettings Settings,string Digest)
{
    public override string ToString()=>SceneName+" · "+Settings.Screen+" · "+Settings.Slots.Length;
}
internal sealed record SharedGearSet(Guid SceneId,string SceneName,GearEditShape Shape,string Digest)
{
    internal GearSettings Settings=>Shape.Settings;
    public override string ToString()=>SceneName+" · "+Settings.SlotKey;
}
internal sealed record SharedLoadoutCatalog(SharedInventorySet[] Inventories,SharedGearSet[] Gear)
{
    internal static async Task<SharedLoadoutCatalog> ReadAsync(ForgeProjectManifest project,ForgeSceneManifest current,
        SceneGraphSource? currentSource,ForgeSceneManifest[] scenes,ProjectSharedKeyReport report)
    {
        if(report.Incomplete)return new([],[]);
        var inventory=new List<SharedInventorySet>();var gear=new List<SharedGearSet>();var items=ProjectItems.List(project);
        foreach(var scene in scenes)
        {
            var hud=SceneHud.Read(scene);
            // No need to load unrelated graphs. The complete bounded report supplies the authoritative writer census.
            if(hud.Images.Length==0||hud.Buttons.Length<3)continue;
            var source=scene.SceneId==current.SceneId?currentSource:await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(source is null)continue;
            try
            {
                var draft=QuestJournalAuthoring.MakeDraft(scene,scenes,source);
                foreach(var edit in draft.InventorySlotsEdits(scene))
                {
                    var panel=draft.HudPanelEdits(scene).SingleOrDefault(p=>p.Entry==edit.Entry);
                    if(panel?.Initial.ToggleKey is not string key)continue;
                    var settings=new InventorySlotsSettings(edit.Screen,key,edit.Slots.Select(s=>s.Initial).ToArray());
                    if(settings.IsValid)inventory.Add(new(scene.SceneId,scene.Name,edit.Entry,settings,source.Digest));
                }
                if(GearEdit.Recognize(scene,source.Document,items) is {} recognized)
                    gear.Add(new(scene.SceneId,scene.Name,recognized,source.Digest));
            }
            catch(Exception error)when(error is InvalidDataException or InvalidOperationException or ArgumentException or GraphDiagnosticException or KeyNotFoundException)
            { /* Unrecognized sources never authorize a foreign shared-key writer. */ }
        }
        return new(inventory.OrderBy(x=>x.SceneName,StringComparer.CurrentCultureIgnoreCase).ThenBy(x=>x.Settings.Screen,StringComparer.CurrentCultureIgnoreCase).ToArray(),
            gear.OrderBy(x=>x.SceneName,StringComparer.CurrentCultureIgnoreCase).ToArray());
    }

    /// <summary>All writers of either selection key must belong to complete compatible generated equipment.
    /// Per-scene speed and input may differ; item identity, selection values and permission gates may not.</summary>
    internal bool SharedGearAvailable(GearSettings settings,ProjectSharedKeyReport report,IReadOnlyList<ForgeItemDefinition> items)
    {
        if(report.Incomplete||!settings.IsValid||settings.AllOptions.Any(o=>!items.Contains(o.Item)||
            !report.Rows.Any(row=>row.Key==o.Item.QuantityKey)||o.Requirement is {} req&&!req.Known(report)))return false;
        bool Same(GearSettings a)=>a.SlotKey==settings.SlotKey&&a.AccessoryKey==settings.AccessoryKey&&
            a.Options.Select(o=>o with{SpeedPercent=100}).SequenceEqual(settings.Options.Select(o=>o with{SpeedPercent=100}))&&
            (a.Accessory is null?settings.Accessory is null:settings.Accessory is {} accessory&&(a.Accessory with{SpeedPercent=100})==(accessory with{SpeedPercent=100}));
        foreach(var key in new[]{settings.SlotKey,settings.AccessoryKey}.OfType<string>())
        {
            GearOption[] options=key==settings.SlotKey?settings.Options:settings.Accessory is {} extra?[extra]:[];
            var row=report.Rows.SingleOrDefault(r=>r.Key==key);
            if(row is null||row.ItemName is not null||row.InitialValue is int initial&&initial!=0&&!options.Any(o=>o.Value==initial))return false;
            int writers=0;
            foreach(var reference in row.References)
            {
                if(reference.Usage.BehaviourWrites!=0)return false;
                if(reference.Usage.GraphWrites==0)continue;
                var owner=Gear.SingleOrDefault(g=>g.SceneId==reference.SceneId);
                if(owner is null||!Same(owner.Settings)||reference.SavedGraphDigest is string digest&&digest!=owner.Digest)return false;
                var owned=owner.Shape.Nodes.Values.ToHashSet();
                var writes=owner.Shape.Source.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)
                    .Where(n=>SceneGraphDraft.ReadValue(n,"key")==key).ToArray();
                if(writes.Length!=reference.Usage.GraphWrites||writes.Any(n=>!owned.Contains(n.Id)))return false;
                writers+=writes.Length;
            }
            if(writers==0)return false;
        }
        return true;
    }
    internal static async Task<bool> CanEditGearAsync(ForgeProjectManifest project,ForgeSceneManifest scene,SceneGraphSource source,
        ForgeSceneManifest[] scenes,ProjectSharedKeyReport report,IReadOnlyList<ForgeItemDefinition> items,GearEditShape shape)
    {
        if(GearEdit.SourcesAvailable(shape,report,items))return true;
        var catalog=await ReadAsync(project,scene,source,scenes,report);
        return catalog.Gear.Any(g=>g.SceneId==scene.SceneId&&g.Shape.Entry==shape.Entry&&SameGear(g.Settings,shape.Settings))&&
            catalog.SharedGearAvailable(shape.Settings,report,items);
    }
    internal bool IsGearSelectionKey(string key)=>Gear.Any(g=>g.Settings.SlotKey==key||g.Settings.AccessoryKey==key);
    internal static bool SameInventory(InventorySlotsSettings a,InventorySlotsSettings b)=>a.Screen==b.Screen&&a.ToggleKey==b.ToggleKey&&a.Slots.SequenceEqual(b.Slots);
    internal static bool SameGear(GearSettings a,GearSettings b)=>a.SlotKey==b.SlotKey&&a.ToggleKey==b.ToggleKey&&a.AccessoryKey==b.AccessoryKey&&
        a.Options.SequenceEqual(b.Options)&&a.Accessory==b.Accessory;
}

internal sealed record SharedLoadoutChoice(SharedInventorySet? Inventory,string? InventoryKey,SharedGearSet? Gear,string? GearKey);
internal sealed record SharedLoadoutPrepared(ForgeSceneManifest Scene,SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry,
    InventorySlotsPlan? Inventory,GearPlan? Gear);

internal static class SharedLoadoutAuthoring
{
    internal static string L(string ru,string en)=>ProjectItems.L(ru,en);
    internal static InvalidOperationException Unavailable()=>new(L("Набор несовместим с этой сценой: проверьте свободные клавиши, место HUD, игрока и общие параметры.",
        "The set is incompatible with this scene: check free keys, HUD capacity, player and shared data."));
    internal static SharedLoadoutPrepared Prepare(ForgeSceneManifest scene,ForgeSceneManifest[] scenes,SceneGraphSource? source,
        SharedLoadoutCatalog available,SharedLoadoutChoice choice,ProjectSharedKeyReport report,IReadOnlyList<ForgeItemDefinition> items,IReadOnlySet<string> icons)
    {
        if(report.Incomplete||!ConsumableRecipeSettings.HasPlayer(scene)||choice.Inventory is null&&choice.Gear is null)throw Unavailable();
        var current=scene;InventorySlotsPlan? inventory=null;GearPlan? gear=null;
        if(choice.Inventory is {} selected)
        {
            var actual=available.Inventories.SingleOrDefault(x=>x.SceneId==selected.SceneId&&x.Entry==selected.Entry&&x.Digest==selected.Digest);
            if(actual is null||actual.SceneId==scene.SceneId||!SharedLoadoutCatalog.SameInventory(actual.Settings,selected.Settings)||choice.InventoryKey is null)throw Unavailable();
            var settings=actual.Settings with{ToggleKey=choice.InventoryKey};
            if(!settings.SourcesAvailable(scene,source?.Document,report,icons)||settings.Slots.Any(s=>available.IsGearSelectionKey(s.Key)||s.EffectKey is string key&&available.IsGearSelectionKey(key)))throw Unavailable();
            inventory=InventorySlotsPlan.Create(SceneHud.Read(current),settings);current=SceneHud.Write(current,inventory.Hud);
        }
        if(choice.Gear is {} selectedGear)
        {
            var actual=available.Gear.SingleOrDefault(x=>x.SceneId==selectedGear.SceneId&&x.Digest==selectedGear.Digest);
            if(actual is null||actual.SceneId==scene.SceneId||!SharedLoadoutCatalog.SameGear(actual.Settings,selectedGear.Settings)||choice.GearKey is null||choice.GearKey==choice.InventoryKey)throw Unavailable();
            var settings=actual.Settings with{ToggleKey=choice.GearKey};
            if(!available.SharedGearAvailable(settings,report,items)||!QuestTurnInSettings.AvailableKeys(scene,source?.Document).Contains(settings.ToggleKey,StringComparer.Ordinal)||
                GearSettings.ConflictingGraph(source?.Document,settings.SlotKey)||settings.AccessoryKey is string key&&GearSettings.ConflictingGraph(source?.Document,key)||
                settings.AllOptions.Any(o=>!icons.Contains(o.Item.Icon)))throw Unavailable();
            gear=GearAuthoring.Create(current,settings);current=gear.Scene;
        }
        var draft=QuestJournalAuthoring.MakeDraft(current,scenes,source);var baseline=draft.Document;
        if(inventory is not null)inventory=inventory with{Hud=SceneHud.Read(current)};
        Guid entry=draft.InsertSharedLoadout(current,inventory,gear);
        _=draft.Compile();SceneHud.ValidateBindings(current,draft.Document);
        var prepared=new SharedLoadoutPrepared(current,draft,baseline,entry,inventory,gear);
        RequireActions(prepared,draft.Document,scenes,items);return prepared;
    }
    internal static void RequireActions(SharedLoadoutPrepared plan,GraphDocument document,ForgeSceneManifest[] scenes,IReadOnlyList<ForgeItemDefinition> items)
    {
        if(plan.Inventory is {} inventory)
        {
            var draft=GearEdit.Draft(plan.Scene,scenes,document);
            var edit=draft.InventorySlotsEdits(plan.Scene).SingleOrDefault(x=>x.Screen==inventory.Settings.Screen&&x.Slots.Select(s=>s.Icon).SequenceEqual(inventory.Slots.Select(s=>s.Icon)));
            if(edit is null||!edit.Slots.Select(s=>s.Initial).SequenceEqual(inventory.Settings.Slots)||draft.HudPanelEdits(plan.Scene).SingleOrDefault(p=>p.Entry==edit.Entry)?.Initial.ToggleKey!=inventory.Settings.ToggleKey)throw Unavailable();
        }
        if(plan.Gear is {} gear&& (GearEdit.Recognize(plan.Scene,document,items) is not {} actual||!SharedLoadoutCatalog.SameGear(actual.Settings,gear.Settings)))throw Unavailable();
    }
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>One graph undo for both reusable systems; a failed second generator never leaves a partial draft.</summary>
    internal Guid InsertSharedLoadout(ForgeSceneManifest scene,InventorySlotsPlan? inventory,GearPlan? gear)
    {
        var next=CreateIsolatedDraft();Guid entry=Guid.Empty;
        if(inventory is not null)entry=next.InsertInventorySlots(scene,inventory);
        if(gear is not null){var gearEntry=next.InsertGear(gear);if(entry==Guid.Empty)entry=gearEntry;}
        if(entry==Guid.Empty)throw SharedLoadoutAuthoring.Unavailable();
        _=next.Compile();Change(next.Document);return entry;
    }
}
