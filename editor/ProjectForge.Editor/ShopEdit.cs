using System.Text.Json;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact literal identities in one existing guarded trade route.</summary>
internal sealed record ShopTradeEdit(Guid PriceCheck,Guid PriceWrite,Guid AmountCheck,Guid AmountWrite,
    Guid? StockCheck,Guid? StockWrite,Guid? RequirementCheck,Guid? RequirementNotice,Guid Success);
internal sealed record ShopOfferEdit(ShopOfferIdentity Identity,ShopTradeEdit Buy,ShopTradeEdit? Sell);
internal sealed record ShopEditShape(GraphDocument Source,ShopPlan Plan,ShopOfferEdit[] Rows,Guid Entry,HashSet<Guid> Nodes)
{
    internal ShopSettings Settings=>Plan.Settings;
    internal bool Accepts(ShopSettings settings)=>settings.IsValid&&settings.CurrencyKey==Settings.CurrencyKey&&
        settings.CurrencyName==Settings.CurrencyName&&settings.DialogueSignal==Settings.DialogueSignal&&settings.Offers.Length==Settings.Offers.Length&&
        settings.Offers.Select((o,i)=>o.Item==Settings.Offers[i].Item&&o.StockKey==Settings.Offers[i].StockKey&&
            o.SellPrice.HasValue==Settings.Offers[i].SellPrice.HasValue&&o.Requirement?.Key==Settings.Offers[i].Requirement?.Key).All(valid=>valid);
}
internal sealed record ShopEditResult(ShopPlan Plan,SceneGraphDraft Draft,GraphDocument Baseline,GraphDocument Expected,Guid Entry);

internal static class ShopEdit
{
    internal static InvalidOperationException Unavailable()=>new(ShopAuthoring.L(
        "Магазин изменён вручную либо использует неизвестные связи. Мастер не заменяет такую логику.",
        "The shop has manual changes or unknown links. This editor does not replace that logic."));
    private static void Require(bool valid){if(!valid)throw Unavailable();}
    private static string Word(GraphNode n,string field)=>n.Properties[field].ValueKind==JsonValueKind.String?
        n.Properties[field].GetString()??throw Unavailable():throw Unavailable();
    private static int Num(GraphNode n,string field)=>n.Properties[field].ValueKind==JsonValueKind.Number&&n.Properties[field].TryGetInt32(out int v)?v:throw Unavailable();
    private static Guid Id(GraphNode n,string field)=>SceneGraphDraft.ReadId(n,field)??throw Unavailable();
    private static GraphNode One(IEnumerable<GraphNode> list)=>list.Take(2).ToArray() is [var n]?n:throw Unavailable();
    private static bool Text(string actual,string ru,string en)=>actual==ru||actual==en;
    private static string TradeLabel(bool sell,ShopOffer option,bool english)=>
        (sell?(english?"Sell ":"Продать "):(english?"Buy ":"Купить "))+option.Amount+" / "+
        (sell?option.SellPrice!.Value:option.Price)+(option.Requirement is null?"":english?" · gate":" · условие");
    private static string TradeSuccess(bool sell,ShopOffer offer,bool english)=>
        (sell?(english?"Sold: ":"Продано: "):(english?"Purchased: ":"Куплено: "))+offer.Item.Name+" × "+offer.Amount;
    private static string Denied(SharedValueRequirement requirement,bool english)=>
        (english?"Requirement not met: ":"Требование не выполнено: ")+requirement.Caption;

    /// <summary>Recognize all generated controls and every transaction, with every exact incident edge,
    /// literal, owner, HUD identity and external reference checked before a field is editable.</summary>
    internal static ShopEditShape? Recognize(ForgeSceneManifest scene,GraphDocument? graph,Guid owner,IReadOnlyList<ForgeItemDefinition> items)
    {
        if(graph is null)return null;
        try
        {
            var hud=SceneHud.Read(scene);string screen=ShopAuthoring.Screen(owner);
            var members=SceneHud.Elements(scene).Where(e=>e.Screen==screen).ToArray();
            if(members.Length==0)return null;
            Require(members.All(e=>e.HiddenAtStart)&&members.Select(e=>e.Id).Distinct().Count()==members.Length);
            var memberIds=members.Select(e=>e.Id).ToHashSet();
            var nodes=graph.Nodes.ToDictionary(n=>n.Id);var outgoing=graph.Connections.ToLookup(e=>e.FromNodeId);
            var owned=new HashSet<Guid>();var edges=new HashSet<Guid>();var events=new HashSet<Guid>();
            var owners=SceneGraphDraft.ObjectRuleOwners(graph);
            Guid player=ScenePlayer.Read(scene).Id??throw Unavailable();
            var seller=scene.Entities.Single(e=>e.Enabled&&e.Id==owner);Require(owner!=player);
            GraphNode Shape(GraphNode n,string type,params string[] fields)
            {Require(n.NodeTypeId==type&&n.NodeVersion==1&&n.Properties.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(fields));owned.Add(n.Id);return n;}
            GraphNode Next(GraphNode n,string port="out")
            {
                var links=outgoing[n.Id].Where(e=>e.FromPortId==port).Take(2).ToArray();
                Require(links.Length==1&&links[0].ToPortId=="in"&&nodes.ContainsKey(links[0].ToNodeId));edges.Add(links[0].Id);
                return nodes[links[0].ToNodeId];
            }
            GraphNode Yes(GraphNode n)=>Next(n,"true");
            GraphNode No(GraphNode n)=>Next(n,"false");
            GraphNode Event(string type,string field,Guid id)
            {
                var node=Shape(One(graph.Nodes.Where(n=>n.NodeTypeId==type&&SceneGraphDraft.ReadId(n,field)==id)),type,field);
                Register(node,true);return node;
            }
            void Register(GraphNode node,bool hasOwner)
            {
                Require(graph.Events.Count(e=>e.EntryNodeId==node.Id&&e.EventTypeId==node.NodeTypeId)==1&&
                    (hasOwner?owners.GetValueOrDefault(node.Id)==owner:!owners.ContainsKey(node.Id)));
                events.Add(node.Id);
            }
            GraphNode Local(GraphNode n,string type,Guid id,int value)
            {Shape(n,type,"variable_id","value");Require(Id(n,"variable_id")==id&&Num(n,"value")==value);return n;}
            void Private(Guid id)
            {Require(graph.Variables.Any(v=>v.Id==id&&v.DataType=="Int32"&&v.Exposed!=true&&v.DefaultValue is {} value&&value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out int zero)&&zero==0));}
            GraphNode Visible(GraphNode n,Guid id,bool visible)
            {Shape(n,GraphNodeTypes.SetHudVisible,"element_id","visible");Require(Id(n,"element_id")==id&&n.Properties["visible"].ValueKind==(visible?JsonValueKind.True:JsonValueKind.False));return n;}
            Guid? end=null;
            void End(GraphNode n)
            {Shape(n,GraphNodeTypes.End);Require(!outgoing[n.Id].Any());if(end.HasValue)Require(end.Value==n.Id);else end=n.Id;}
            // Find the actual normal entry by its private near/open branch. A dialogue's entry has a different exact shape.
            var normal=graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&SceneGraphDraft.ReadId(n,"entity_id")==owner&&owners.GetValueOrDefault(n.Id)==owner)
                .Where(n=>outgoing[n.Id].Any(e=>nodes.TryGetValue(e.ToNodeId,out var nearNode)&&nearNode.NodeTypeId==GraphNodeTypes.SetInt&&
                    outgoing[nearNode.Id].Any(link=>nodes.TryGetValue(link.ToNodeId,out var branch)&&branch.NodeTypeId==GraphNodeTypes.BranchIntEq))).ToArray();
            Require(normal.Length<=1);
            Guid near,opened,prompt=Guid.Empty,entry;GraphNode openTail;GraphNode? exitRoot=null;ShopDialogueBinding? dialogue=null;ShopDialogueSignal? signal=null;
            int radius=0;
            GraphNode Distance(GraphNode n)
            {Shape(n,GraphNodeTypes.BranchDistance2D,"entity_id","other_entity_id","radius");Require(Id(n,"entity_id")==owner&&Id(n,"other_entity_id")==player&&Num(n,"radius")==radius);return n;}
            if(normal.Length==1)
            {
                var enter=Event(GraphNodeTypes.TriggerEnter,"entity_id",owner);entry=enter.Id;
                var set=Shape(Next(enter),GraphNodeTypes.SetInt,"variable_id","value");near=Id(set,"variable_id");Private(near);Local(set,GraphNodeTypes.SetInt,near,1);
                var closed=Shape(Next(set),GraphNodeTypes.BranchIntEq,"variable_id","value");opened=Id(closed,"variable_id");Private(opened);Require(near!=opened);Local(closed,GraphNodeTypes.BranchIntEq,opened,0);
                var show=Shape(Yes(closed),GraphNodeTypes.SetHudVisible,"element_id","visible");prompt=Id(show,"element_id");
                Require(memberIds.Contains(prompt)&&hud.Buttons.Any(b=>b.Id==prompt));End(Next(Visible(show,prompt,true)));End(No(closed));
                string name=seller.Name.Length>45?seller.Name[..45]:seller.Name;
                Require(Text(hud.Buttons.Single(b=>b.Id==prompt).Text,"Торговля: "+name,"Trade: "+name));
                var click=Event(GraphNodeTypes.UiClick,"button_id",prompt);
                var inside=Local(Next(click),GraphNodeTypes.BranchIntEq,near,1);End(No(inside));
                var idle=Local(Yes(inside),GraphNodeTypes.BranchIntEq,opened,0);End(No(idle));
                var open=Local(Yes(idle),GraphNodeTypes.SetInt,opened,1);openTail=Next(Visible(Next(open),prompt,false));
                var exit=Event(GraphNodeTypes.TriggerExit,"entity_id",owner);
                exitRoot=Next(Local(Next(exit),GraphNodeTypes.SetInt,near,0));
            }
            else
            {
                var watcher=One(graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.SessionIntChanged&&
                    ShopAuthoring.DialogueBinding(scene,owner,graph,SceneGraphDraft.ReadValue(n,"key")) is not null&&
                    outgoing[n.Id].Any(e=>nodes.TryGetValue(e.ToNodeId,out var d)&&d.NodeTypeId==GraphNodeTypes.BranchDistance2D&&SceneGraphDraft.ReadId(d,"entity_id")==owner)));
                Shape(watcher,GraphNodeTypes.SessionIntChanged,"key","change_direction");Register(watcher,false);entry=watcher.Id;
                string key=Word(watcher,"key");Require(Num(watcher,"change_direction")==1);
                dialogue=ShopAuthoring.DialogueBinding(scene,owner,graph,key)??throw Unavailable();
                // The original linked dialogue must itself be recognized, with its terminal signal still protected.
                Require(ObjectDialogueEdit.Recognize(scene,graph,owner)?.ShopSignalKey==key);
                near=dialogue.Near;var range=Shape(Next(watcher),GraphNodeTypes.BranchDistance2D,"entity_id","other_entity_id","radius");
                radius=Num(range,"radius");signal=new(key,radius);Require(signal.IsValid);Distance(range);End(No(range));
                var inZone=Local(Yes(range),GraphNodeTypes.BranchIntEq,near,1);End(No(inZone));
                var stage=Local(Yes(inZone),GraphNodeTypes.BranchIntEq,dialogue.Stage,0);End(No(stage));
                var closed=Shape(Yes(stage),GraphNodeTypes.BranchIntEq,"variable_id","value");opened=Id(closed,"variable_id");Private(opened);
                Require(opened!=near&&opened!=dialogue.Stage);Local(closed,GraphNodeTypes.BranchIntEq,opened,0);End(No(closed));
                var open=Local(Yes(closed),GraphNodeTypes.SetInt,opened,1);openTail=Next(Visible(Next(open),dialogue.Prompt,false));
            }
            var panel=new List<Guid>();var cursor=openTail;
            while(cursor.NodeTypeId==GraphNodeTypes.SetHudVisible)
            {
                Guid id=Id(cursor,"element_id");Require(memberIds.Contains(id)&&id!=prompt&&!panel.Contains(id)&&panel.Count<members.Length);
                panel.Add(id);cursor=Next(Visible(cursor,id,true));
            }
            Require(panel.Count>=7&&panel.Concat(prompt==Guid.Empty?Array.Empty<Guid>():new[]{prompt}).ToHashSet().SetEquals(memberIds));
            Guid wallet=panel[^3],status=panel[^2],close=panel[^1];
            Shape(cursor,GraphNodeTypes.SetHudText,"element_id","text");Require(Id(cursor,"element_id")==status);
            Require(Text(Word(cursor,"text"),"Выберите товар. Цена указана за всё количество.","Choose an offer. The price is for the full quantity."));End(Next(cursor));
            var walletText=hud.Texts.Single(t=>t.Id==wallet);var walletBinding=walletText.Binding??throw Unavailable();
            Require(walletBinding.Source==HudValueSource.SessionInt&&walletBinding.SessionKey is not null&&walletText.Text.EndsWith(" · ",StringComparison.Ordinal));
            string currency=walletBinding.SessionKey!,currencyName=walletText.Text[..^3];
            Require(Text(hud.Buttons.Single(b=>b.Id==close).Text,"Закрыть","Close"));
            Require(hud.Texts.Any(t=>t.Id==status&&t.Binding is null));
            void Notice(GraphNode n,string ru,string en)
            {Shape(n,GraphNodeTypes.SetHudText,"element_id","text");Require(Id(n,"element_id")==status&&Text(Word(n,"text"),ru,en));End(Next(n));}
            var closeClick=Event(GraphNodeTypes.UiClick,"button_id",close);
            var closeGate=Local(Next(closeClick),GraphNodeTypes.BranchIntEq,opened,1);End(No(closeGate));
            var hide=Local(Yes(closeGate),GraphNodeTypes.SetInt,opened,0);cursor=Next(hide);
            foreach(Guid id in panel)cursor=Next(Visible(cursor,id,false));
            var after=Local(cursor,GraphNodeTypes.BranchIntEq,near,1);
            if(dialogue is null)
            {
                Require(exitRoot?.Id==hide.Id);End(Next(Visible(Yes(after),prompt,true)));End(Next(Visible(No(after),prompt,false)));
            }
            else
            {
                End(No(after));var idle=Local(Yes(after),GraphNodeTypes.BranchIntEq,dialogue.Stage,0);End(No(idle));End(Next(Visible(Yes(idle),dialogue.Prompt,true)));
                var timer=One(graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.Timer&&
                    outgoing[n.Id].Any(e=>nodes.TryGetValue(e.ToNodeId,out var branch)&&branch.NodeTypeId==GraphNodeTypes.BranchIntEq&&SceneGraphDraft.ReadId(branch,"variable_id")==opened)));
                Shape(timer,GraphNodeTypes.Timer,"interval_ticks","repeat");Register(timer,false);Require(Num(timer,"interval_ticks")==1&&timer.Properties["repeat"].ValueKind==JsonValueKind.True);
                var active=Local(Next(timer),GraphNodeTypes.BranchIntEq,opened,1);End(No(active));
                var range=Distance(Yes(active));Require(No(range).Id==hide.Id);
                var inZone=Local(Yes(range),GraphNodeTypes.BranchIntEq,near,1);Require(No(inZone).Id==hide.Id);
                var stillIdle=Local(Yes(inZone),GraphNodeTypes.BranchIntEq,dialogue.Stage,0);Require(No(stillIdle).Id==hide.Id);
                End(Next(Visible(Yes(stillIdle),dialogue.Prompt,false)));
            }

            // Actual commerce paths, not text or positions, identify the terms.
            GraphNode Shared(GraphNode n,string type,string key,string operation,int value)
            {Shape(n,type,"key","operation","value");Require(Word(n,"key")==key&&Word(n,"operation")==operation&&Num(n,"value")==value);return n;}
            GraphNode Branch(GraphNode n,string key,string operation,int value)=>Shared(n,GraphNodeTypes.BranchSessionInt,key,operation,value);
            GraphNode Command(GraphNode n,string key,string op,int amount)=>Shared(n,GraphNodeTypes.CommandSessionInt,key,op,amount);
            GraphNode TradeStart(Guid id)
            {
                var click=Event(GraphNodeTypes.UiClick,"button_id",id);var first=Next(click);
                if(dialogue is not null){var dist=Distance(first);End(No(dist));first=Yes(dist);}
                var inZone=Local(first,GraphNodeTypes.BranchIntEq,near,1);End(No(inZone));
                var isOpen=Local(Yes(inZone),GraphNodeTypes.BranchIntEq,opened,1);End(No(isOpen));return Yes(isOpen);
            }
            (GraphNode Next,SharedValueRequirement? Requirement,Guid? Check,Guid? Message) Requirement(GraphNode first)
            {
                Shape(first,GraphNodeTypes.BranchSessionInt,"key","operation","value");
                var fail=No(first);
                // Optional existing requirement has an exact bilingual denial, distinguishing it even from a wallet gate on the same key.
                string key=Word(first,"key");int minimum=Num(first,"value");
                var req=new SharedValueRequirement(key,minimum);
                if(req.IsValid&&Word(first,"operation")=="ge"&&fail.NodeTypeId==GraphNodeTypes.SetHudText&&
                    fail.Properties.TryGetValue("text",out var text)&&text.ValueKind==JsonValueKind.String&&
                    Text(text.GetString()!,Denied(req,false),Denied(req,true)))
                {Notice(fail,Denied(req,false),Denied(req,true));return(Yes(first),req,first.Id,fail.Id);}
                return(first,null,null,null);
            }
            var rows=new List<ShopOfferEdit>();int index=0;
            while(index<panel.Count-3&&hud.Images.Any(i=>i.Id==panel[index]))
            {
                Require(index+4<=panel.Count-3&&rows.Count<ShopSettings.MaximumOffers);
                Guid icon=panel[index++],count=panel[index++],buy=panel[index++],stockId=panel[index++];
                var image=hud.Images.Single(i=>i.Id==icon);var counter=hud.Texts.Single(t=>t.Id==count);
                var binding=counter.Binding??throw Unavailable();Require(binding.Source==HudValueSource.SessionInt);
                var item=items.Single(i=>i.QuantityKey==binding.SessionKey&&i.Icon==image.AssetPath&&i.Name==image.Text);
                Require(counter.Text==item.Name+" · ");
                var stockText=hud.Texts.Single(t=>t.Id==stockId);string? stock=stockText.Binding?.SessionKey;
                Require(stockText.Binding is null?Text(stockText.Text,"Запас не ограничен","Unlimited stock"):
                    stockText.Binding.Source==HudValueSource.SessionInt&&stock is not null&&Text(stockText.Text,"У торговца: ","In stock: "));
                var requirement=Requirement(TradeStart(buy));var funds=requirement.Next;int price=Num(funds,"value");
                Branch(funds,currency,"ge",price);Notice(No(funds),"Недостаточно валюты.","Not enough currency.");
                var qty=Branch(Yes(funds),item.QuantityKey,"ge",0);Notice(No(qty),"Некорректный остаток предмета.","Invalid item quantity.");
                var capacity=Yes(qty);long amountLong=(long)(item.Capacity??int.MaxValue)-Num(capacity,"value");
                Require(amountLong is >=1 and <=1_000_000);int amount=(int)amountLong;
                Branch(capacity,item.QuantityKey,"le",(item.Capacity??int.MaxValue)-amount);
                Notice(No(capacity),"Нет места для покупки.","Not enough item capacity.");
                var gate=capacity;Guid? stockCheck=null,stockWrite=null;
                if(stock is not null)
                {
                    gate=Branch(Yes(gate),stock,"ge",amount);stockCheck=gate.Id;
                    Notice(No(gate),"У торговца нет нужного количества.","Not enough merchant stock.");
                }
                var spend=Command(Yes(gate),currency,"subtract",price);var give=Command(Next(spend),item.QuantityKey,"add",amount);
                var tail=give;if(stock is not null){tail=Command(Next(tail),stock,"subtract",amount);stockWrite=tail.Id;}
                var offer=new ShopOffer(item,price,amount,stock,requirement.Requirement);var success=Next(tail);
                Require(offer.IsValid&&Text(hud.Buttons.Single(b=>b.Id==buy).Text,TradeLabel(false,offer,false),TradeLabel(false,offer,true)));
                Notice(success,TradeSuccess(false,offer,false),TradeSuccess(false,offer,true));
                rows.Add(new(new(offer,icon,count,buy,stockId),new(funds.Id,spend.Id,capacity.Id,give.Id,stockCheck,stockWrite,requirement.Check,requirement.Message,success.Id),null));
            }
            Require(rows.Count is >=1 and <=ShopSettings.MaximumOffers);
            var saleOrder=new List<int>();
            while(index<panel.Count-3)
            {
                Guid sell=panel[index++];var requirement=Requirement(TradeStart(sell));var qty=requirement.Next;
                string key=Word(qty,"key");int which=rows.FindIndex(row=>row.Identity.Offer.Item.QuantityKey==key);
                Require(which>=0&&!saleOrder.Contains(which));saleOrder.Add(which);
                var row=rows[which];var offer=row.Identity.Offer;
                Require(requirement.Requirement==offer.Requirement);
                Branch(qty,key,"ge",offer.Amount);Notice(No(qty),"Недостаточно предметов для продажи.","Not enough items to sell.");
                var money=Branch(Yes(qty),currency,"ge",0);Notice(No(money),"Некорректный кошелёк.","Invalid wallet balance.");
                var upper=Yes(money);long priceLong=(long)int.MaxValue-Num(upper,"value");Require(priceLong is >=1 and <=1_000_000);
                int price=(int)priceLong;Branch(upper,currency,"le",int.MaxValue-price);Notice(No(upper),"Кошелёк переполнен.","Wallet is full.");
                var gate=upper;Guid? stockCheck=null,stockWrite=null;
                if(offer.StockKey is string finite)
                {
                    var existing=Branch(Yes(gate),finite,"ge",0);Notice(No(existing),"Некорректный запас торговца.","Invalid merchant stock.");
                    gate=Branch(Yes(existing),finite,"le",int.MaxValue-offer.Amount);stockCheck=gate.Id;
                    Notice(No(gate),"Запас торговца переполнен.","Merchant stock is full.");
                }
                var take=Command(Yes(gate),key,"subtract",offer.Amount);var pay=Command(Next(take),currency,"add",price);
                var tail=pay;if(offer.StockKey is string stock){tail=Command(Next(tail),stock,"add",offer.Amount);stockWrite=tail.Id;}
                offer=offer with{SellPrice=price};var success=Next(tail);
                Require(offer.IsValid&&Text(hud.Buttons.Single(b=>b.Id==sell).Text,TradeLabel(true,offer,false),TradeLabel(true,offer,true)));
                Notice(success,TradeSuccess(true,offer,false),TradeSuccess(true,offer,true));
                rows[which]=row with{Identity=row.Identity with{Offer=offer,Sell=sell},
                    Sell=new(upper.Id,pay.Id,qty.Id,take.Id,stockCheck,stockWrite,requirement.Check,requirement.Message,success.Id)};
            }
            Require(saleOrder.SequenceEqual(saleOrder.Order()));
            string statusText=hud.Texts.Single(t=>t.Id==status).Text;
            Require(saleOrder.Count==0?Text(statusText,"Выберите товар. Цена указана за всё количество.","Choose an offer. The price is for the full quantity."):
                Text(statusText,"Купить или продать указанную стопку. Цена за всё количество.","Buy or sell the shown stack. Price is for the full quantity."));
            var settings=new ShopSettings(currency,currencyName,rows.Select(r=>r.Identity.Offer).ToArray(),signal);
            Require(settings.IsValid);
            IEnumerable<Guid> Mutable(ShopTradeEdit field)=>new Guid?[]{field.PriceCheck,field.PriceWrite,field.AmountCheck,field.AmountWrite,
                field.StockCheck,field.StockWrite,field.RequirementCheck,field.RequirementNotice,field.Success}.OfType<Guid>();
            var mutable=rows.SelectMany(r=>Mutable(r.Buy).Concat(r.Sell is {} sale?Mutable(sale):Array.Empty<Guid>())).ToArray();
            Require(mutable.Distinct().Count()==mutable.Length);
            var plan=new ShopPlan(scene,owner,settings,prompt,close,wallet,status,rows.Select(r=>r.Identity).ToArray(),dialogue);
            Require(plan.PanelElements.SequenceEqual(panel)&&plan.Elements.ToHashSet().SetEquals(memberIds));
            Require(graph.Connections.Where(e=>owned.Contains(e.FromNodeId)||owned.Contains(e.ToNodeId)).All(e=>edges.Contains(e.Id))&&
                graph.Events.Where(e=>owned.Contains(e.EntryNodeId)).Select(e=>e.EntryNodeId).ToHashSet().SetEquals(events)&&
                owners.Keys.Where(owned.Contains).All(events.Contains)&&
                graph.Functions.All(raw=>GraphFunction.TryRead(raw,out var f)&&f is not null&&!owned.Contains(f.EntryNodeId)));
            bool ExternalRef(JsonElement value)=>value.ValueKind switch
            {
                JsonValueKind.String=>Guid.TryParse(value.GetString(),out Guid id)&&(memberIds.Contains(id)||id==opened||dialogue is null&&id==near),
                JsonValueKind.Array=>value.EnumerateArray().Any(ExternalRef),
                JsonValueKind.Object=>value.EnumerateObject().Any(p=>ExternalRef(p.Value)),_=>false
            };
            Require(graph.Nodes.Where(n=>!owned.Contains(n.Id)).All(n=>!n.Properties.Any(p=>ExternalRef(p.Value)))&&
                !SceneHud.Elements(scene).Any(h=>h.Binding is {Source:HudValueSource.GraphInt,VariableId:var id}&&(id==opened||dialogue is null&&id==near)));
            return new(graph,plan,rows.ToArray(),entry,owned);
        }
        catch(Exception e)when(e is InvalidOperationException or InvalidDataException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException or OverflowException or FormatException or JsonException)
        {return null;}
    }

    internal static bool SourcesAvailable(ShopEditShape shape,ProjectSharedKeyReport report,IReadOnlyList<ForgeItemDefinition> items)=>
        shape.Settings.SourcesAvailable(report,items)&&(shape.Settings.DialogueSignal is not {} signal||
            ShopAuthoring.AvailableDialogueSignals(shape.Plan.Scene,shape.Plan.Owner,shape.Source,report).Contains(signal.Key,StringComparer.Ordinal));

    internal static ShopPlan Preview(ShopEditShape shape,ShopSettings settings)
    {
        Require(shape.Accepts(settings));var hud=SceneHud.Read(shape.Plan.Scene);var labels=new Dictionary<Guid,string>();
        var offers=shape.Rows.Select((r,i)=>
        {
            var option=settings.Offers[i];var old=r.Identity.Offer;
            string buy=hud.Buttons.Single(b=>b.Id==r.Identity.Buy).Text;
            labels[r.Identity.Buy]=TradeLabel(false,option,buy==TradeLabel(false,old,true));
            if(r.Identity.Sell is Guid sale)
            {
                string text=hud.Buttons.Single(b=>b.Id==sale).Text;labels[sale]=TradeLabel(true,option,text==TradeLabel(true,old,true));
            }
            return r.Identity with{Offer=option};
        }).ToArray();
        var scene=SceneHud.Write(shape.Plan.Scene,hud with{Buttons=hud.Buttons.Select(b=>labels.TryGetValue(b.Id,out var text)?b with{Text=text}:b).ToArray()});
        return shape.Plan with{Scene=scene,Settings=settings,Offers=offers};
    }

    internal static ShopEditResult Apply(ShopEditShape shape,ShopSettings settings,ForgeSceneManifest[] catalog,IReadOnlyList<ForgeItemDefinition> items)
    {
        Require(shape.Accepts(settings));var actual=Recognize(shape.Plan.Scene,shape.Source,shape.Plan.Owner,items)??throw Unavailable();
        Require(actual.Accepts(settings)&&actual.Entry==shape.Entry);shape=actual;
        var proposed=Preview(shape,settings);var replacements=new Dictionary<Guid,GraphNode>();
        GraphNode Original(Guid id)=>shape.Source.Nodes.Single(n=>n.Id==id);
        void Value(Guid id,int amount)
        {var n=Original(id);replacements[id]=n with{Properties=new(n.Properties){["value"]=JsonSerializer.SerializeToElement(amount)}};}
        void Caption(Guid id,string value)
        {var n=Original(id);replacements[id]=n with{Properties=new(n.Properties){["text"]=JsonSerializer.SerializeToElement(value)}};}
        void Update(ShopTradeEdit fields,ShopOffer old,ShopOffer next,bool sell)
        {
            int price=sell?next.SellPrice!.Value:next.Price;
            Value(fields.PriceCheck,sell?int.MaxValue-price:price);Value(fields.PriceWrite,price);
            Value(fields.AmountCheck,sell?next.Amount:next.Capacity-next.Amount);Value(fields.AmountWrite,next.Amount);
            if(fields.StockCheck is Guid stock)Value(stock,sell?int.MaxValue-next.Amount:next.Amount);
            if(fields.StockWrite is Guid stockWrite)Value(stockWrite,next.Amount);
            if(next.Requirement is {} requirement&&old.Requirement is {} prior&&fields.RequirementCheck is Guid check&&fields.RequirementNotice is Guid notice)
            {Value(check,requirement.Minimum);Caption(notice,Denied(requirement,Word(Original(notice),"text")==Denied(prior,true)));}
            Caption(fields.Success,TradeSuccess(sell,next,Word(Original(fields.Success),"text")==TradeSuccess(sell,old,true)));
        }
        for(int i=0;i<shape.Rows.Length;i++)
        {
            var row=shape.Rows[i];var next=settings.Offers[i];Update(row.Buy,row.Identity.Offer,next,false);
            if(row.Sell is {} sell)Update(sell,row.Identity.Offer,next,true);
        }
        var document=shape.Source with{Nodes=shape.Source.Nodes.Select(n=>replacements.GetValueOrDefault(n.Id,n)).ToArray()};
        var verified=Recognize(proposed.Scene,document,proposed.Owner,items)??throw Unavailable();
        Require(verified.Settings.Offers.SequenceEqual(settings.Offers)&&verified.Entry==shape.Entry&&verified.Nodes.SetEquals(shape.Nodes));
        // Existing context uses exactly the same HUD IDs, keys and scene objects.
        var scene=shape.Plan.Scene;var c=ProjectService.GraphColliderTargets(scene);var a=ProjectService.GraphAnimationTargets(scene);
        var draft=new SceneGraphDraft(shape.Source,c.Triggers,ProjectService.GraphSceneTargets(scene,catalog),ProjectService.GraphEntities(scene),
            ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),a.Animations,a.Clips,c.Dynamic,c.Solid,c.Angular,
            ProjectService.GraphTransformTargets(scene),ProjectService.GraphLights(scene),ProjectService.GraphEmitters(scene),
            ProjectService.GraphObjects3D(scene),ProjectService.GraphDynamicBodies3D(scene),ProjectService.GraphPhysicalBodies3D(scene),
            ProjectService.GraphPositionTargets3D(scene),a.Markers,ProjectService.GraphHudTexts(scene),ProjectService.GraphBehaviourKinds(scene),nativeSensors:c.NativeSensors);
        SceneHud.ValidateBindings(proposed.Scene,document);draft.ApplyShopDocument(shape.Source,document);
        return new(proposed,draft,shape.Source,document,shape.Entry);
    }

    internal static void RequireActions(GraphDocument document,ShopEditResult result,IReadOnlyList<ForgeItemDefinition> items)
    {
        var actual=Recognize(result.Plan.Scene,document,result.Plan.Owner,items)??throw Unavailable();
        var expected=Recognize(result.Plan.Scene,result.Expected,result.Plan.Owner,items)??throw Unavailable();
        var nodes=document.Nodes.ToDictionary(n=>n.Id);
        Require(actual.Entry==expected.Entry&&actual.Settings.Offers.SequenceEqual(expected.Settings.Offers)&&actual.Settings.DialogueSignal==expected.Settings.DialogueSignal&&
            actual.Plan.Elements.SequenceEqual(expected.Plan.Elements)&&actual.Nodes.SetEquals(expected.Nodes)&&
            document.Nodes.Length==result.Expected.Nodes.Length&&result.Expected.Nodes.All(n=>nodes.TryGetValue(n.Id,out var current)&&
                n.NodeTypeId==current.NodeTypeId&&n.NodeVersion==current.NodeVersion&&n.Properties.Count==current.Properties.Count&&
                n.Properties.All(p=>current.Properties.TryGetValue(p.Key,out var value)&&value.GetRawText()==p.Value.GetRawText()))&&
            document.Connections.ToHashSet().SetEquals(result.Expected.Connections));
    }
}

internal sealed partial class SceneGraphDraft
{
    internal void ApplyShopDocument(GraphDocument source,GraphDocument document)
    {
        if(!ReferenceEquals(source,Document))throw ShopEdit.Unavailable();
        _=CreateIsolatedDraft(document).Compile();Change(document);
    }
}
