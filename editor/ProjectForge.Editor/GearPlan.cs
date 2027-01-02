using System.Buffers.Binary;
using System.Security.Cryptography;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One stable item choice for the single speed-equipment slot. Zero is reserved for none.</summary>
internal sealed record GearOption(ForgeItemDefinition Item,int Value,int SpeedPercent,SharedValueRequirement? Requirement=null)
{
    internal static int StableValue(Guid id)
    {
        if(id==Guid.Empty)return 0;
        int value=BinaryPrimitives.ReadInt32LittleEndian(SHA256.HashData(id.ToByteArray()))&int.MaxValue;
        return value==0?1:value;
    }
    internal bool IsValid=>Item is {Valid:true}&&Value==StableValue(Item.Id)&&SpeedPercent is >=80 and <=150&&(Requirement is null||Requirement.IsValid);
}

internal sealed record GearSettings(string SlotKey,string ToggleKey,GearOption[] Options)
{
    internal bool IsValid=>GraphNodeTypes.IsSessionWatchKey(SlotKey)&&GraphInputKeys.IsSupported(ToggleKey)&&
        Options is {Length:>=1 and <=3}&&Options.All(o=>o is {IsValid:true})&&
        Options.Select(o=>o.Item.Id).Distinct().Count()==Options.Length&&
        Options.Select(o=>o.Item.QuantityKey).Distinct(StringComparer.Ordinal).Count()==Options.Length&&
        Options.Select(o=>o.Value).Distinct().Count()==Options.Length&&
        Options.All(o=>o.Item.QuantityKey!=SlotKey&&o.Requirement?.Key!=SlotKey);
    internal static bool ConflictingGraph(GraphDocument? source,string slot)=>source?.Nodes.Any(n=>
        n.NodeTypeId==GraphNodeTypes.PlayerSpeed||
        (n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)&&SceneGraphDraft.ReadValue(n,"key")==slot)==true;

    /// <summary>A complete project census is required to claim an unused selection key. A missing key starts at zero;
    /// it is created by the explicit graph selection, never by the editor or a manifest migration.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument? source,ProjectSharedKeyReport report,
        IReadOnlyList<ForgeItemDefinition> items)
    {
        if(!IsValid||report.Incomplete||!ConsumableRecipeSettings.HasPlayer(scene)||
            !QuestTurnInSettings.AvailableKeys(scene,source).Contains(ToggleKey,StringComparer.Ordinal)||
            ConflictingGraph(source,SlotKey)||items.Any(i=>i.QuantityKey==SlotKey)||
            Options.Any(o=>!items.Contains(o.Item)||!report.Rows.Any(row=>row.Key==o.Item.QuantityKey)||o.Requirement is {} req&&!req.Known(report)))return false;
        var slot=report.Rows.SingleOrDefault(r=>r.Key==SlotKey);
        return slot is null||slot.References.All(r=>r.Usage.GraphWrites==0&&r.Usage.BehaviourWrites==0)&&
            (slot.InitialValue is null or 0||Options.Any(o=>o.Value==slot.InitialValue));
    }
}

internal sealed record GearOptionIdentity(GearOption Option,Guid Icon,Guid Count,Guid Equip);
internal sealed record GearPlan(ForgeSceneManifest Scene,GearSettings Settings,Guid Status,Guid Unequip,Guid Close,GearOptionIdentity[] Options)
{
    internal Guid[] Buttons=>Options.Select(o=>o.Equip).Concat([Unequip,Close]).ToArray();
    internal Guid[] Elements=>Options.SelectMany(o=>new[]{o.Icon,o.Count,o.Equip}).Concat([Status,Unequip,Close]).ToArray();
}

internal static class GearAuthoring
{
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry);
    internal static string L(string ru,string en)=>ProjectItems.L(ru,en);
    internal static string Screen=>"Equipment";
    internal static string None=>L("Не экипировано · скорость 100%","Unequipped · speed 100%");
    internal static string Caption(GearOption option)=>L("Экипировано: ","Equipped: ")+option.Item.Name+" · "+option.SpeedPercent+"%";
    internal static InvalidOperationException Unavailable()=>new(L("Слот экипировки недоступен. Выберите свободный общий ключ, клавишу и предметы; существующая логика скорости не заменяется.",
        "Equipment slot unavailable. Choose a free shared key, input and items; existing speed logic is not replaced."));
    internal static GearPlan Create(ForgeSceneManifest scene,GearSettings settings)
    {
        if(!settings.IsValid||!ConsumableRecipeSettings.HasPlayer(scene)||
            SceneHud.Elements(scene).Any(e=>e.Screen==Screen))throw Unavailable();
        var hud=SceneHud.Read(scene);
        if(hud.Texts.Length+settings.Options.Length+1>HudLayout.MaxTexts||
            hud.Images.Length+settings.Options.Length>HudLayout.MaxImages||
            hud.Buttons.Length+settings.Options.Length+2>HudLayout.MaxButtons)throw Unavailable();
        var texts=new List<HudText>(hud.Texts);var images=new List<HudImage>(hud.Images);var buttons=new List<HudButton>(hud.Buttons);
        var options=new List<GearOptionIdentity>();
        double spacing=settings.Options.Length==3?264:330;
        for(int i=0;i<settings.Options.Length;i++)
        {
            var option=settings.Options[i];double x=(i-(settings.Options.Length-1)/2d)*spacing;
            var image=new HudImage{Id=Guid.NewGuid(),Text=option.Item.Name,AssetPath=option.Item.Icon,Anchor=HudAnchor.Center,
                OffsetX=x,OffsetY=-110,Width=100,Height=100,FontSize=16,Color="#FFFFFF",Screen=Screen,HiddenAtStart=true};
            images.Add(image);
            var count=Text(option.Item.Name+" · ",x,-36,246,36,option.Item.QuantityKey);
            var equip=Button(L("Надеть · ","Equip · ")+option.SpeedPercent+"%"+(option.Requirement is null?"":" · "+L("условие","gate")),x,12,246);
            options.Add(new(option,image.Id,count.Id,equip.Id));
        }
        var status=Text(None,0,78,780,48);
        var unequip=Button(L("Снять","Unequip"),-118,150,210);
        var close=Button(L("Закрыть","Close"),118,150,210);
        var next=hud with{Texts=texts.ToArray(),Images=images.ToArray(),Buttons=buttons.ToArray()};
        HudLayout.Validate(next);
        var plan=new GearPlan(SceneHud.Write(scene,next),settings,status.Id,unequip.Id,close.Id,options.ToArray());
        if(plan.Elements.Distinct().Count()!=plan.Elements.Length||plan.Elements.Length>HudPanelSettings.MaximumElements)throw Unavailable();
        return plan;

        HudText Text(string text,double x,double y,double width,double height,string? key=null)
        {
            var t=new HudText{Id=Guid.NewGuid(),Text=text,Binding=key is null?null:new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key},
                Anchor=HudAnchor.Center,OffsetX=x,OffsetY=y,Width=width,Height=height,FontSize=18,Color="#FFFFFF",Screen=Screen,HiddenAtStart=true};
            texts.Add(t);return t;
        }
        HudButton Button(string text,double x,double y,double width)
        {
            var b=new HudButton{Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.Center,OffsetX=x,OffsetY=y,Width=width,Height=44,
                FontSize=17,Color="#FFFFFF",Background="#354457",Screen=Screen,HiddenAtStart=true};
            buttons.Add(b);return b;
        }
    }

    /// <summary>Compile exactly against the prospective HUD and existing scene, without modifying original source.</summary>
    internal static Prepared Prepare(GearPlan plan,ForgeSceneManifest[] catalog,SceneGraphSource? source)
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
        var baseline=draft.Document;Guid entry=draft.InsertGear(plan);
        _=draft.Compile();SceneHud.ValidateBindings(scene,draft.Document);return new(draft,baseline,entry);
    }

    /// <summary>Prevent saving inert generated HUD after an Undo. Require all bindings, observers and actual speed commands.</summary>
    internal static void RequireActions(GraphDocument document,GearPlan plan)
    {
        bool Executable(GraphNode n)=>document.Connections.Any(e=>e.FromNodeId==n.Id&&e.FromPortId=="out");
        bool Watch(string key)=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SessionIntChanged&&
            SceneGraphDraft.ReadValue(n,"key")==key&&SceneGraphDraft.ReadValue(n,"change_direction")=="0"&&Executable(n));
        bool Speed(int value)=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.PlayerSpeed&&
            n.Properties.TryGetValue("percent",out var number)&&number.ValueKind==System.Text.Json.JsonValueKind.Number&&
            number.TryGetInt32(out int actual)&&actual==value);
        bool Set(int value)=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&
            SceneGraphDraft.ReadValue(n,"key")==plan.Settings.SlotKey&&SceneGraphDraft.ReadValue(n,"operation")=="set"&&
            n.Properties.TryGetValue("value",out var number)&&number.ValueKind==System.Text.Json.JsonValueKind.Number&&
            number.TryGetInt32(out int actual)&&actual==value&&!n.Properties.ContainsKey("operand_variable_id"));
        if(!plan.Buttons.All(id=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&SceneGraphDraft.ReadId(n,"button_id")==id&&Executable(n)))||
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.KeyDown&&SceneGraphDraft.ReadValue(n,"key")==plan.Settings.ToggleKey&&Executable(n))||
            !plan.Elements.All(id=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudVisible&&SceneGraphDraft.ReadId(n,"element_id")==id))||
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&SceneGraphDraft.ReadId(n,"element_id")==plan.Status)||
            !Watch(plan.Settings.SlotKey)||!Speed(100)||!Set(0)||
            !plan.Settings.Options.All(o=>Watch(o.Item.QuantityKey)&&Speed(o.SpeedPercent)&&Set(o.Value)&&(o.Requirement is null||Watch(o.Requirement.Key))))throw Unavailable();
    }
}
