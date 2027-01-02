using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Exactly one reviewed object-owned shop. All checks precede the atomic shared-state purchase.</summary>
    internal Guid InsertShop(ShopPlan plan)
    {
        if(!plan.Settings.IsValid||!plan.Offers.Select(o=>o.Offer).SequenceEqual(plan.Settings.Offers)||
            plan.Offers.Any(o=>o.Offer.SellPrice.HasValue!=o.Sell.HasValue)||
            !_triggers.Contains(plan.Owner)||!_sceneEntities.Contains(plan.Owner)||
            (plan.Settings.DialogueSignal is null?plan.Dialogue is not null||plan.Prompt==Guid.Empty:
                plan.Dialogue is null||plan.Prompt!=Guid.Empty||ShopAuthoring.DialogueBinding(plan.Scene,plan.Owner,Document,plan.Settings.DialogueSignal.Key)!=plan.Dialogue)||
            plan.Elements.Distinct().Count()!=plan.Elements.Length||!plan.Elements.All(_hudElements.Contains)||
            !plan.Buttons.All(_sceneButtons.Contains)||!_hudTexts.Contains(plan.Status)||
            Document.Nodes.Any(n=>plan.Dialogue is null&&(n.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit or GraphNodeTypes.SensorEnter or GraphNodeTypes.SensorExit)&&
                ReadId(n,"entity_id")==plan.Owner||
                n.NodeTypeId==GraphNodeTypes.UiClick&&ReadId(n,"button_id") is Guid b&&plan.Buttons.Contains(b)))
            throw ShopAuthoring.Unavailable();
        var hud=SceneHud.Read(plan.Scene);
        string screen=ShopAuthoring.Screen(plan.Owner);
        bool Bound(Guid id,string key)=>hud.Texts.Any(t=>t.Id==id&&t.Screen==screen&&t.HiddenAtStart&&
            t.Binding is {Source:HudValueSource.SessionInt,SessionKey:var actual}&&actual==key);
        if(!Bound(plan.Wallet,plan.Settings.CurrencyKey)||!plan.Elements.All(id=>SceneHud.Elements(plan.Scene).Any(e=>e.Id==id&&e.Screen==screen&&e.HiddenAtStart))||
            plan.Offers.Any(o=>!Bound(o.Count,o.Offer.Item.QuantityKey)||
                !hud.Images.Any(i=>i.Id==o.Icon&&i.AssetPath==o.Offer.Item.Icon)||
                o.Stock is not Guid stock|| (o.Offer.StockKey is string key?!Bound(stock,key):
                    !hud.Texts.Any(t=>t.Id==stock&&t.Binding is null))))
            throw ShopAuthoring.Unavailable();

        var next=CreateIsolatedDraft();double row=Math.Max(50,Document.Nodes.Select(n=>n.Position.Y).DefaultIfEmpty(0).Max()+320);
        var events=new List<Guid>();
        string L(string ru,string en)=>ShopAuthoring.L(ru,en);
        Guid Local(string prefix)
        {
            string root=prefix+" "+plan.Owner.ToString("N")[..8],name=root;
            for(int i=2;next.Document.Variables.Any(v=>v.Name.Equals(name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
            return next.AddVariable(name,0);
        }
        Guid near=plan.Dialogue?.Near??Local("Shop near"),opened=Local("Shop opened");
        Guid player=ScenePlayer.Read(plan.Scene).Id??throw ShopAuthoring.Unavailable();
        Guid Node(string type,int col,string text="",Guid? id=null,int value=0,bool visible=true,string? operation=null,Guid? other=null)
        {
            if(row>99500)throw ShopAuthoring.Unavailable();
            Guid n=next.AddNode(type,40+col*290,row);
            if(type!=GraphNodeTypes.End)next.SetProperties(n,text,id,value,visible:visible,sessionOperation:operation,otherEntity:other);
            return n;
        }
        Guid Distance(int col)=>Node(GraphNodeTypes.BranchDistance2D,col,id:plan.Owner,value:plan.Settings.DialogueSignal!.Radius,other:player);
        Guid End()=>Node(GraphNodeTypes.End,25);
        Guid Set(Guid id,int value,int col)=>Node(GraphNodeTypes.SetInt,col,id:id,value:value);
        Guid Is(Guid id,int value,int col)=>Node(GraphNodeTypes.BranchIntEq,col,id:id,value:value);
        Guid Show(Guid id,bool visible,int col)=>Node(GraphNodeTypes.SetHudVisible,col,id:id,visible:visible);
        Guid Shared(string type,string key,string op,int amount,int col)=>Node(type,col,key,value:amount,operation:op);
        Guid Event(string type,Guid id){Guid n=Node(type,0,id:id);events.Add(n);return n;}
        void Link(Guid from,string port,Guid to)=>next.Connect(from,port,to);
        void Chain(params Guid[] ids){for(int i=1;i<ids.Length;i++)Link(ids[i-1],"out",ids[i]);}
        Guid end=End();row+=260;
        Guid Notice(string text,int col){Guid n=Node(GraphNodeTypes.SetHudText,col,text,plan.Status);Chain(n,end);return n;}
        // Leaving or closing the shop shares the exact hide path; the prompt is shown only while nearby.
        Guid hide=Set(opened,0,0),tail=hide;int column=1;
        foreach(Guid element in plan.PanelElements){Guid n=Show(element,false,column++);Chain(tail,n);tail=n;}
        Guid nearAfterClose=Is(near,1,column++);Chain(tail,nearAfterClose);
        Guid entry;
        if(plan.Dialogue is {} dialogue)
        {
            // Restore the original talk invitation only if the original dialogue is still idle and its actual zone is occupied.
            Guid idle=Is(dialogue.Stage,0,column),showPrompt=Show(dialogue.Prompt,true,column+1);
            Link(nearAfterClose,"true",idle);Link(nearAfterClose,"false",end);
            Link(idle,"true",showPrompt);Link(idle,"false",end);Chain(showPrompt,end);row+=260;
            // No second trigger or prompt, and the shared result is read-only. Its watcher baseline is the loaded session.
            entry=Node(GraphNodeTypes.SessionIntChanged,0,dialogue.Key,operation:"1");
            Guid distance=Distance(1),nearNow=Is(near,1,2),stageIdle=Is(dialogue.Stage,0,3),closed=Is(opened,0,4);
            Chain(entry,distance);Link(distance,"false",end);Link(distance,"true",nearNow);
            Link(nearNow,"false",end);Link(nearNow,"true",stageIdle);
            Link(stageIdle,"false",end);Link(stageIdle,"true",closed);Link(closed,"false",end);
            Guid open=Set(opened,1,5);Link(closed,"true",open);tail=Show(dialogue.Prompt,false,6);Chain(open,tail);column=7;
            foreach(Guid element in plan.PanelElements){Guid n=Show(element,true,column++);Chain(tail,n);tail=n;}
            Chain(tail,Notice(ShopAuthoring.Ready,column));row+=260;
            // The existing dialogue exit is left untouched. A short gameplay timer closes the merchant even for a missing/moving target.
            Guid timer=Node(GraphNodeTypes.Timer,0,value:1),active=Is(opened,1,1),stillNear=Distance(2),stillInZone=Is(near,1,3),stillIdle=Is(dialogue.Stage,0,4);
            Chain(timer,active);Link(active,"false",end);Link(active,"true",stillNear);
            Link(stillNear,"false",hide);Link(stillNear,"true",stillInZone);
            Link(stillInZone,"false",hide);Link(stillInZone,"true",stillIdle);
            Guid keepHidden=Show(dialogue.Prompt,false,5);Link(stillIdle,"false",hide);Link(stillIdle,"true",keepHidden);
            // A same-step re-entry may reveal the original prompt; keep it hidden while the shop is open.
            Chain(keepHidden,end);row+=260;
        }
        else
        {
            Guid showPrompt=Show(plan.Prompt,true,column),hidePrompt=Show(plan.Prompt,false,column+1);
            Link(nearAfterClose,"true",showPrompt);Link(nearAfterClose,"false",hidePrompt);Chain(showPrompt,end);Chain(hidePrompt,end);
            row+=260;
            Guid exit=Event(GraphNodeTypes.TriggerExit,plan.Owner);Chain(exit,Set(near,0,1),hide);
            row+=260;
            entry=Event(GraphNodeTypes.TriggerEnter,plan.Owner);Guid notOpened=Is(opened,0,2),promptOnEnter=Show(plan.Prompt,true,3);
            Chain(entry,Set(near,1,1),notOpened);
            Link(notOpened,"true",promptOnEnter);Chain(promptOnEnter,end);Link(notOpened,"false",end);
            row+=260;
            Guid prompt=Event(GraphNodeTypes.UiClick,plan.Prompt),inZone=Is(near,1,1),closed=Is(opened,0,2);
            Chain(prompt,inZone);Link(inZone,"false",end);Link(inZone,"true",closed);Link(closed,"false",end);
            Guid open=Set(opened,1,3);Link(closed,"true",open);tail=Show(plan.Prompt,false,4);Chain(open,tail);column=5;
            foreach(Guid element in plan.PanelElements){Guid n=Show(element,true,column++);Chain(tail,n);tail=n;}
            Chain(tail,Notice(ShopAuthoring.Ready,column));row+=260;
        }
        Guid close=Event(GraphNodeTypes.UiClick,plan.Close),isOpen=Is(opened,1,1);
        Chain(close,isOpen);Link(isOpen,"true",hide);Link(isOpen,"false",end);
        row+=260;
        foreach(var identity in plan.Offers)
        {
            var offer=identity.Offer;string name=offer.Item.Name;
            Guid purchase=Event(GraphNodeTypes.UiClick,identity.Buy);Guid nearCheck;
            if(plan.Dialogue is not null)
            {
                Guid distance=Distance(1);Chain(purchase,distance);Link(distance,"false",end);row+=260;nearCheck=Is(near,1,1);Link(distance,"true",nearCheck);
            }
            else{nearCheck=Is(near,1,1);Chain(purchase,nearCheck);}
            Guid openCheck=Is(opened,1,2);Link(nearCheck,"false",end);Link(nearCheck,"true",openCheck);Link(openCheck,"false",end);
            Guid funds=Shared(GraphNodeTypes.BranchSessionInt,plan.Settings.CurrencyKey,"ge",offer.Price,3);
            if(offer.Requirement is {} requirement)
            {
                Guid required=Shared(GraphNodeTypes.BranchSessionInt,requirement.Key,"ge",requirement.Minimum,3);
                Link(openCheck,"true",required);Link(required,"true",funds);Link(required,"false",Notice(requirement.Denied,4));row+=260;
            }
            else Link(openCheck,"true",funds);
            Link(funds,"false",Notice(L("Недостаточно валюты.","Not enough currency."),4));
            row+=260;
            Guid nonnegative=Shared(GraphNodeTypes.BranchSessionInt,offer.Item.QuantityKey,"ge",0,4);
            Link(funds,"true",nonnegative);Link(nonnegative,"false",Notice(L("Некорректный остаток предмета.","Invalid item quantity."),5));
            row+=260;
            Guid capacity=Shared(GraphNodeTypes.BranchSessionInt,offer.Item.QuantityKey,"le",offer.Capacity-offer.Amount,5);
            Link(nonnegative,"true",capacity);Link(capacity,"false",Notice(L("Нет места для покупки.","Not enough item capacity."),6));
            row+=260;
            Guid gate=capacity;
            if(offer.StockKey is string stock)
            {
                Guid available=Shared(GraphNodeTypes.BranchSessionInt,stock,"ge",offer.Amount,6);
                Link(gate,"true",available);Link(available,"false",Notice(L("У торговца нет нужного количества.","Not enough merchant stock."),7));
                gate=available;row+=260;
            }
            // The runtime commits this entire dispatch or discards all writes on error/quota failure.
            Guid spend=Shared(GraphNodeTypes.CommandSessionInt,plan.Settings.CurrencyKey,"subtract",offer.Price,7);
            Link(gate,"true",spend);
            Guid give=Shared(GraphNodeTypes.CommandSessionInt,offer.Item.QuantityKey,"add",offer.Amount,8);Chain(spend,give);
            tail=give;
            if(offer.StockKey is string stockKey)
            {
                Guid decrease=Shared(GraphNodeTypes.CommandSessionInt,stockKey,"subtract",offer.Amount,9);
                Chain(tail,decrease);tail=decrease;
            }
            Chain(tail,Notice(L("Куплено: ","Purchased: ")+name+" × "+offer.Amount,10));
            row+=260;
        }
        // Selling uses the same reviewed stack size and access requirement. Check every arithmetic
        // bound before writing. Finite merchant stock is replenished, unlimited stock has no key.
        foreach(var identity in plan.Offers.Where(o=>o.Sell.HasValue))
        {
            var offer=identity.Offer;int price=offer.SellPrice!.Value;
            Guid sell=Event(GraphNodeTypes.UiClick,identity.Sell!.Value);Guid nearCheck;
            if(plan.Dialogue is not null)
            {
                Guid distance=Distance(1);Chain(sell,distance);Link(distance,"false",end);row+=260;nearCheck=Is(near,1,1);Link(distance,"true",nearCheck);
            }
            else{nearCheck=Is(near,1,1);Chain(sell,nearCheck);}
            Guid openCheck=Is(opened,1,2);Link(nearCheck,"false",end);Link(nearCheck,"true",openCheck);Link(openCheck,"false",end);
            Guid prior=openCheck;string port="true";
            void Guard(string key,string op,int amount,string text,int col)
            {
                Guid check=Shared(GraphNodeTypes.BranchSessionInt,key,op,amount,col);
                Link(prior,port,check);Link(check,"false",Notice(text,col+1));prior=check;port="true";row+=260;
            }
            if(offer.Requirement is {} requirement)Guard(requirement.Key,"ge",requirement.Minimum,requirement.Denied,3);
            Guard(offer.Item.QuantityKey,"ge",offer.Amount,L("Недостаточно предметов для продажи.","Not enough items to sell."),4);
            Guard(plan.Settings.CurrencyKey,"ge",0,L("Некорректный кошелёк.","Invalid wallet balance."),5);
            Guard(plan.Settings.CurrencyKey,"le",int.MaxValue-price,L("Кошелёк переполнен.","Wallet is full."),6);
            if(offer.StockKey is string stock)
            {
                Guard(stock,"ge",0,L("Некорректный запас торговца.","Invalid merchant stock."),7);
                Guard(stock,"le",int.MaxValue-offer.Amount,L("Запас торговца переполнен.","Merchant stock is full."),8);
            }
            Guid take=Shared(GraphNodeTypes.CommandSessionInt,offer.Item.QuantityKey,"subtract",offer.Amount,9);
            Link(prior,port,take);
            Guid pay=Shared(GraphNodeTypes.CommandSessionInt,plan.Settings.CurrencyKey,"add",price,10);
            Chain(take,pay);
            Guid last=pay;
            if(offer.StockKey is string finite){Guid replenish=Shared(GraphNodeTypes.CommandSessionInt,finite,"add",offer.Amount,11);Chain(last,replenish);last=replenish;}
            Chain(last,Notice(L("Продано: ","Sold: ")+offer.Item.Name+" × "+offer.Amount,12));row+=260;
        }
        var owned=WithObjectRuleOwners(next.Document,events.Select(id=>new KeyValuePair<Guid,Guid>(id,plan.Owner)));
        var final=CreateIsolatedDraft(owned);_=final.Compile();
        ShopAuthoring.RequireActions(owned,plan);
        Change(owned);return entry;
    }
}
