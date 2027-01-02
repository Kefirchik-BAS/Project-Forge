using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One configured purchase; price is the total cost of Amount items, not the unit price.</summary>
internal sealed record ShopOffer(ForgeItemDefinition Item,int Price,int Amount,string? StockKey,SharedValueRequirement? Requirement=null,int? SellPrice=null)
{
    internal int Capacity=>Item.Capacity??int.MaxValue;
    internal bool IsValid=>Item is {Valid:true}&&Price is >=1 and <=1_000_000&&Amount is >=1 and <=1_000_000&&
        Amount<=Capacity&&(StockKey is null||CollectibleScriptSettings.IsCounterKey(StockKey))&&(Requirement is null||Requirement.IsValid)&&
        (SellPrice is null||SellPrice.Value>=1&&SellPrice.Value<=Price);
}
internal sealed record ShopSettings(string CurrencyKey,string CurrencyName,ShopOffer[] Offers)
{
    internal const int MaximumOffers=8;
    internal int SaleCount=>Offers.Count(o=>o.SellPrice.HasValue);
    internal bool IsValid=>CollectibleScriptSettings.IsCounterKey(CurrencyKey)&&
        CurrencyName is {Length:>0 and <=40}&&CurrencyName==CurrencyName.Trim()&&!CurrencyName.Any(char.IsControl)&&
        Offers is {Length:>=1 and <=MaximumOffers}&&Offers.All(o=>o is {IsValid:true})&&Offers.Length+SaleCount+2<=HudLayout.MaxButtons&&
        Offers.Select(o=>o.Item.Id).Distinct().Count()==Offers.Length&&
        Keys().Distinct(StringComparer.Ordinal).Count()==1+Offers.Length+Offers.Count(o=>o.StockKey is not null);
    internal IEnumerable<string> Keys()=>Offers.Select(o=>o.Item.QuantityKey).Concat(Offers.Select(o=>o.StockKey).OfType<string>()).Prepend(CurrencyKey);
    /// <summary>Verify the exact reviewed item definitions and all public resource keys, without allocating new session names.</summary>
    internal bool SourcesAvailable(ProjectSharedKeyReport report,IReadOnlyList<ForgeItemDefinition> items)=>
        IsValid&&!report.Incomplete&&Offers.All(o=>items.Contains(o.Item))&&
        Keys().All(key=>report.Rows.Any(row=>row.Key==key))&&Offers.All(o=>o.Requirement is null||o.Requirement.Known(report));
}
internal sealed record ShopOfferIdentity(ShopOffer Offer,Guid Icon,Guid Count,Guid Buy,Guid? Stock,Guid? Sell=null);
internal sealed record ShopPlan(ForgeSceneManifest Scene,Guid Owner,ShopSettings Settings,
    Guid Prompt,Guid Close,Guid Wallet,Guid Status,ShopOfferIdentity[] Offers)
{
    internal Guid[] Buttons=>Offers.Select(o=>o.Buy).Concat(Offers.Select(o=>o.Sell).OfType<Guid>()).Prepend(Close).Prepend(Prompt).ToArray();
    internal Guid[] PanelElements=>Offers.SelectMany(o=>o.Stock is Guid stock?new[]{o.Icon,o.Count,o.Buy,stock}:new[]{o.Icon,o.Count,o.Buy})
        .Concat(Offers.Select(o=>o.Sell).OfType<Guid>()).Concat([Wallet,Status,Close]).ToArray();
    internal Guid[] Elements=>PanelElements.Prepend(Prompt).ToArray();
}

internal static class ShopAuthoring
{
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry);
    internal static string L(string ru,string en)=>ProjectItems.L(ru,en);
    internal static InvalidOperationException Unavailable()=>new(L("Магазин недоступен: проверьте зону, предметы, валюту, запас и лимиты графа/HUD.",
        "Shop unavailable: check the interaction zone, items, currency, stock and graph/HUD limits."));
    internal static string Ready=>L("Выберите товар. Цена указана за всё количество.","Choose an offer. The price is for the full quantity.");
    internal static string Screen(Guid owner)=>"Shop "+owner.ToString("N");

    /// <summary>All controls are ordinary editable HUD elements, with exact bindings to existing shared keys.</summary>
    internal static ShopPlan Create(ForgeSceneManifest zonedScene,Guid owner,ShopSettings settings)
    {
        if(!settings.IsValid||ScenePlayer.Read(zonedScene).Id is not Guid player||owner==player||
            zonedScene.Entities.SingleOrDefault(e=>e.Id==owner&&e.Enabled) is not {} entity||
            !ProjectService.GraphColliderTargets(zonedScene).Triggers.Contains(owner))throw Unavailable();
        var hud=SceneHud.Read(zonedScene);string screen=Screen(owner);
        if(SceneHud.Elements(zonedScene).Any(e=>e.Screen==screen)||
            hud.Images.Length+settings.Offers.Length>HudLayout.MaxImages||
            hud.Texts.Length+2*settings.Offers.Length+2>HudLayout.MaxTexts||
            hud.Buttons.Length+settings.Offers.Length+settings.SaleCount+2>HudLayout.MaxButtons)throw Unavailable();
        var texts=new List<HudText>(hud.Texts);var images=new List<HudImage>(hud.Images);var buttons=new List<HudButton>(hud.Buttons);
        var offers=new List<ShopOfferIdentity>();
        bool trade=settings.SaleCount>0;
        string seller=entity.Name.Length>45?entity.Name[..45]:entity.Name;
        var prompt=Button(L("Торговля: ","Trade: ")+seller,0,180,360);
        // Preserve the established one-to-three offer geometry. Larger shops fit two centered
        // rows of up to four goods on the same reference canvas, without changing HUD quotas.
        int total=settings.Offers.Length;
        bool grid=total>3;
        int columns=grid?(total+1)/2:total;
        double spacing=grid?220:total==3?264:330;
        double width=grid?208:246;
        var close=Button(L("Закрыть","Close"),0,trade?190:183-(grid?0:19),220);
        var wallet=Text(settings.CurrencyName+" · ",0,trade?-248:grid?-242:-178,760,trade?32:36,settings.CurrencyKey);
        var status=Text(trade?L("Купить или продать указанную стопку. Цена за всё количество.","Buy or sell the shown stack. Price is for the full quantity."):Ready,
            0,trade?129:grid?119:104,780,48);
        for(int i=0;i<total;i++)
        {
            int row=i/columns,column=i%columns,rowCount=Math.Min(columns,total-row*columns);
            var offer=settings.Offers[i];double x=(column-(rowCount-1)/2d)*spacing;
            double imageY=trade?-210+row*156:grid?-193+row*153:-108;
            var image=new HudImage{Id=Guid.NewGuid(),Text=offer.Item.Name,AssetPath=offer.Item.Icon,Anchor=HudAnchor.Center,
                OffsetX=x,OffsetY=imageY,Width=trade?40:grid?56:92,Height=trade?40:grid?56:92,FontSize=16,Color="#FFFFFF",Screen=screen,HiddenAtStart=true};
            images.Add(image);
            var count=Text(offer.Item.Name+" · ",x,trade?imageY+34:grid?imageY+43:-36,width,trade?24:grid?26:36,offer.Item.QuantityKey);
            HudText? stock=offer.StockKey is string key?Text(L("У торговца: ","In stock: "),x,trade?imageY+59:grid?imageY+71:4,width,trade?24:grid?26:30,key):null;
            if(stock is null)Text(L("Запас не ограничен","Unlimited stock"),x,trade?imageY+59:grid?imageY+71:4,width,trade?24:grid?26:30);
            // The unlimited label is intentionally represented as its own identity in the offer, too.
            var stockElement=stock??texts[^1];
            var buy=Button(L("Купить ","Buy ")+offer.Amount+" / "+offer.Price+(offer.Requirement is null?"":" · "+L("условие","gate")),x,trade?imageY+86:grid?imageY+107:54,width,trade?28:grid?36:44);
            var sell=offer.SellPrice is int sellPrice?Button(L("Продать ","Sell ")+offer.Amount+" / "+sellPrice+
                (offer.Requirement is null?"":" · "+L("условие","gate")),x,imageY+116,width,28):null;
            offers.Add(new(offer,image.Id,count.Id,buy.Id,stockElement.Id,sell?.Id));
        }
        var result=hud with{Texts=texts.ToArray(),Images=images.ToArray(),Buttons=buttons.ToArray()};
        HudLayout.Validate(result);
        var scene=SceneHud.Write(zonedScene,result);
        var plan=new ShopPlan(scene,owner,settings,prompt.Id,close.Id,wallet.Id,status.Id,offers.ToArray());
        if(plan.Elements.Distinct().Count()!=plan.Elements.Length)throw Unavailable();
        return plan;

        HudText Text(string text,double x,double y,double width,double height,string? key=null)
        {
            var item=new HudText{Id=Guid.NewGuid(),Text=text,Binding=key is null?null:new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key},
                Anchor=HudAnchor.Center,OffsetX=x,OffsetY=y,Width=width,Height=height,FontSize=18,Color="#FFFFFF",Screen=screen,HiddenAtStart=true};
            texts.Add(item);return item;
        }
        HudButton Button(string text,double x,double y,double width,double height=44)
        {
            var item=new HudButton{Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.Center,OffsetX=x,OffsetY=y,
                Width=width,Height=height,FontSize=trade&&height==28?14:17,Color="#FFFFFF",Background="#354457",Screen=screen,HiddenAtStart=true};
            buttons.Add(item);return item;
        }
    }

    /// <summary>Compile one draft against the prospective object, trigger and HUD context.</summary>
    internal static Prepared Prepare(ShopPlan plan,ForgeSceneManifest[] catalog,SceneGraphSource? source)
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
        var baseline=draft.Document;Guid entry=draft.InsertShop(plan);
        _=draft.Compile();SceneHud.ValidateBindings(scene,draft.Document);return new(draft,baseline,entry);
    }

    /// <summary>Do not publish inert shop controls after Undo. Verify expected commands on each actual buy route.</summary>
    internal static void RequireActions(GraphDocument document,ShopPlan plan)
    {
        var owners=SceneGraphDraft.ObjectRuleOwners(document);
        bool Event(string type,string field,Guid id)=>document.Nodes.Any(n=>n.NodeTypeId==type&&
            SceneGraphDraft.ReadId(n,field)==id&&owners.GetValueOrDefault(n.Id)==plan.Owner&&document.Connections.Any(e=>e.FromNodeId==n.Id&&e.FromPortId=="out"));
        if(!Event(GraphNodeTypes.TriggerEnter,"entity_id",plan.Owner)||!Event(GraphNodeTypes.TriggerExit,"entity_id",plan.Owner)||
            !plan.Buttons.All(id=>Event(GraphNodeTypes.UiClick,"button_id",id))||
            !plan.Elements.All(id=>document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudVisible&&SceneGraphDraft.ReadId(n,"element_id")==id))||
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&SceneGraphDraft.ReadId(n,"element_id")==plan.Status))throw Unavailable();
        var nodes=document.Nodes.ToDictionary(n=>n.Id);var outgoing=document.Connections.ToLookup(e=>e.FromNodeId);
        foreach(var identity in plan.Offers)
        {
            var offer=identity.Offer;var pending=new Queue<Guid>();var seen=new HashSet<Guid>();
            pending.Enqueue(document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&SceneGraphDraft.ReadId(n,"button_id")==identity.Buy).Id);
            while(pending.TryDequeue(out var id))
                if(seen.Add(id))foreach(var e in outgoing[id])pending.Enqueue(e.ToNodeId);
            bool Command(string key,string operation,int value)=>seen.Any(id=>nodes.TryGetValue(id,out var n)&&
                n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&SceneGraphDraft.ReadValue(n,"key")==key&&
                SceneGraphDraft.ReadValue(n,"operation")==operation&&!n.Properties.ContainsKey("operand_variable_id")&&
                n.Properties.TryGetValue("value",out var number)&&number.TryGetInt32(out int actual)&&actual==value);
            if(!Command(plan.Settings.CurrencyKey,"subtract",offer.Price)||!Command(offer.Item.QuantityKey,"add",offer.Amount)||
                offer.StockKey is string stock&&!Command(stock,"subtract",offer.Amount)||
                offer.Requirement is {} requirement&&!seen.Any(id=>nodes.TryGetValue(id,out var n)&&
                    n.NodeTypeId==GraphNodeTypes.BranchSessionInt&&SceneGraphDraft.ReadValue(n,"key")==requirement.Key&&SceneGraphDraft.ReadValue(n,"operation")=="ge"&&
                    n.Properties.TryGetValue("value",out var number)&&number.TryGetInt32(out int actual)&&actual==requirement.Minimum))throw Unavailable();
            if(offer.SellPrice is int sale)
            {
                if(identity.Sell is not Guid sell)throw Unavailable();
                pending.Enqueue(document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&SceneGraphDraft.ReadId(n,"button_id")==sell).Id);seen.Clear();
                while(pending.TryDequeue(out var id))
                    if(seen.Add(id))foreach(var e in outgoing[id])pending.Enqueue(e.ToNodeId);
                bool Check(string key,string operation,int value)=>seen.Any(id=>nodes.TryGetValue(id,out var n)&&
                    n.NodeTypeId==GraphNodeTypes.BranchSessionInt&&SceneGraphDraft.ReadValue(n,"key")==key&&
                    SceneGraphDraft.ReadValue(n,"operation")==operation&&!n.Properties.ContainsKey("operand_variable_id")&&
                    n.Properties.TryGetValue("value",out var number)&&number.TryGetInt32(out int actual)&&actual==value);
                if(!Command(plan.Settings.CurrencyKey,"add",sale)||!Command(offer.Item.QuantityKey,"subtract",offer.Amount)||
                    !Check(offer.Item.QuantityKey,"ge",offer.Amount)||!Check(plan.Settings.CurrencyKey,"ge",0)||
                    !Check(plan.Settings.CurrencyKey,"le",int.MaxValue-sale)||
                    offer.Requirement is {} sellRequirement&&!Check(sellRequirement.Key,"ge",sellRequirement.Minimum)||
                    offer.StockKey is string saleStock&&(!Command(saleStock,"add",offer.Amount)||!Check(saleStock,"ge",0)||
                        !Check(saleStock,"le",int.MaxValue-offer.Amount)))throw Unavailable();
            }
            else if(identity.Sell.HasValue)throw Unavailable();
        }
    }
}
