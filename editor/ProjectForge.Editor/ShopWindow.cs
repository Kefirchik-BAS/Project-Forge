using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Author a shop using existing exact project item and state references. No project file is written here.</summary>
internal sealed class ShopWindow:Window
{
    internal sealed record Result(ShopSettings Settings,IReadOnlyDictionary<string,string> IconDigests);
    private sealed record KeyChoice(string? Key,string Label,string Name)
    {public override string ToString()=>Label;}
    private sealed record ItemChoice(ForgeItemDefinition Item)
    {public override string ToString()=>Item.Name+" · "+Path.GetFileName(Item.Icon);}
    private sealed record OfferRow(Border Card,ComboBox Item,TextBox Price,TextBox Amount,ComboBox Stock,ComboBox Requirement,TextBox Minimum,CheckBox SaleEnabled,TextBox SalePrice,Image Picture,TextBlock Summary);
    internal ShopWindow(string ownerName,IReadOnlyList<ForgeItemDefinition> items,ProjectSharedKeyReport report,
        Func<string,Task<InventorySlotIconReview?>> readIcon,Action<ShopSettings> validatePlan,Func<ShopSettings,ShopPlan>? layoutPlan=null,IReadOnlyList<string>? dialogueSignals=null,bool normalAvailable=true,ShopSettings? existing=null)
    {
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control control)=>new(){Spacing=3,Children={Text(title),control}};
        static ComboBox Pick(string name,object[] options,int index=0)=>new(){Name=name,ItemsSource=options,SelectedIndex=options.Length>index?index:-1,HorizontalAlignment=HorizontalAlignment.Stretch};
        static TextBox Entry(string name,string value)=>new(){Name=name,Text=value,MaxLength=7,MinHeight=32};
        static int Number(TextBox field)=>int.TryParse(field.Text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out int v)?v:-1;
        Title=(existing is null?L("Торговец","Shop"):L("Изменить предложения","Edit offers"))+" · "+ownerName;Name="ShopWindow";Width=1030;Height=690;MinWidth=720;MinHeight=500;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var available=items.OrderBy(i=>i.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(i=>i.Id).Select(i=>new ItemChoice(i)).ToArray();
        var keys=report.Rows.Where(r=>CollectibleScriptSettings.IsCounterKey(r.Key))
            .OrderBy(r=>r.ItemName??r.Key,StringComparer.CurrentCultureIgnoreCase).Select(row=>new KeyChoice(row.Key,
            row.Caption+" · "+L("начало","initial")+": "+(row.InitialValue??0),row.ItemName??row.Key)).ToArray();
        var signalKeys=keys.Where(k=>k.Key is string key&&dialogueSignals?.Contains(key,StringComparer.Ordinal)==true).ToArray();
        var modeOptions=normalAvailable?(signalKeys.Length>0?new[]{L("Своя зона и приглашение","Own zone and invitation"),L("По результату диалога","From dialogue result")}:
            new[]{L("Своя зона и приглашение","Own zone and invitation")}):new[]{L("По результату диалога","From dialogue result")};
        var mode=Pick("ShopOpenMode",modeOptions);var signal=Pick("ShopDialogueSignal",signalKeys);var radius=Entry("ShopDialogueRadius","100");
        bool FromDialogue()=>!normalAvailable||mode.SelectedIndex==1;
        var signalPanel=new StackPanel{Spacing=4,Children={Field(L("Сигнал финального ответа","Final-answer signal"),signal),
            Field(L("Расстояние до NPC (1–500)","Distance to NPC (1–500)"),radius),
            Text(L("Выбранный финальный ответ должен увеличивать этот отдельный параметр. Магазин открывается только при новом повышении рядом с NPC; после загрузки сам не откроется. Сигнал не сбрасывается, поэтому можно повторить диалог.",
                "The selected final answer must increase this separate value. The shop opens only on a new increase near the NPC, not on loading. The signal is not reset, so the dialogue can be repeated."))}};
        var requirements=keys.Prepend(new KeyChoice(null,L("Без требования","No requirement"),"")).ToArray();
        var stocks=keys.Prepend(new KeyChoice(null,L("Без ограничения","Unlimited"),"")).ToArray();
        var currency=Pick("ShopCurrency",keys,0);var count=Pick("ShopOfferCount",Enumerable.Range(1,Math.Min(available.Length,ShopSettings.MaximumOffers)).Cast<object>().ToArray(),0);
        var cards=new StackPanel{Spacing=8};
        var previewCards=new StackPanel{Spacing=8};
        var rows=new List<OfferRow>();
        var status=Text("");status.Name="ShopStatus";
        var wallet=Text("");wallet.Name="ShopWalletPreview";wallet.FontWeight=FontWeight.Bold;
        var apply=new Button{Name="ShopCreate",Content=existing is null?L("Создать черновик","Create draft"):L("Изменить черновик","Update draft")};apply.Classes.Add("primary");
        var cancel=new Button{Name="ShopCancel",Content=L("Отмена","Cancel")};
        var cache=new Dictionary<string,Task<InventorySlotIconReview?>>(StringComparer.Ordinal);
        // Draw the same ordinary HUD geometry the authoring operation will create, not a fictional card layout.
        var layoutPreview=new HudPreviewCanvas{Name="ShopHudPreview",IsElementVisible=_=>true,
            ReadImage=path=>cache.TryGetValue(path,out var task)&&task.IsCompletedSuccessfully?task.Result?.Preview:null,
            ReadValue=b=>report.Rows.FirstOrDefault(r=>r.Key==b.SessionKey)?.InitialValue??0};
        var layoutFrame=new Border{Background=Brush.Parse("#161F30"),Height=240,Child=layoutPreview,IsVisible=false};
        var gate=new SemaphoreSlim(1);bool closed=false;long generation=0;
        async Task<InventorySlotIconReview?> Load(string path)
        {
            await gate.WaitAsync();
            try
            {
                if(closed)return null;
                var icon=await readIcon(path);
                if(closed){icon?.Dispose();return null;}return icon;
            }
            finally{gate.Release();}
        }
        Task<InventorySlotIconReview?> Review(string path)
        {
            if(!cache.TryGetValue(path,out var task))cache[path]=task=Load(path);
            return task;
        }
        for(int i=0;i<ShopSettings.MaximumOffers;i++)
        {
            string suffix=i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var item=Pick("ShopItem"+suffix,available,Math.Min(i+1,Math.Max(0,available.Length-1)));
            var price=Entry("ShopPrice"+suffix,"5");var amount=Entry("ShopAmount"+suffix,"1");var stock=Pick("ShopStock"+suffix,stocks,0);
            var requirement=Pick("ShopRequirement"+suffix,requirements,0);var minimum=Entry("ShopMinimum"+suffix,"1");
            var saleEnabled=new CheckBox{Name="ShopSaleEnabled"+suffix,Content=L("Разрешить продажу игроком","Allow player to sell")};
            var salePrice=Entry("ShopSalePrice"+suffix,"3");
            var pair=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=8};
            pair.Children.Add(Field(L("Цена за всё количество","Total price"),price));var second=Field(L("Количество за покупку","Amount per purchase"),amount);Grid.SetColumn(second,1);pair.Children.Add(second);
            var card=StudioAssetCatalog.Surface(new StackPanel{Spacing=6,Children={new TextBlock{Text=L("Предложение","Offer")+" "+(i+1),FontWeight=FontWeight.Bold},
                Field(L("Предмет из библиотеки","Item from library"),item),pair,Field(L("Запас продавца (отдельный параметр)","Seller stock (separate value)"),stock),
                Field(L("Требование (уровень, ранг или параметр)","Requirement (level, rank or value)"),requirement),Field(L("Не меньше","At least"),minimum),saleEnabled,
                Field(L("Цена продажи за то же количество (не выше покупки)","Sell price for the same quantity (not above buy price)"),salePrice)}});
            var picture=new Image{Width=64,Height=64,Stretch=Stretch.Uniform};var summary=Text("");
            var previewRow=new Grid{ColumnDefinitions=new("72,*"),ColumnSpacing=8};previewRow.Children.Add(picture);Grid.SetColumn(summary,1);previewRow.Children.Add(summary);
            previewCards.Children.Add(StudioAssetCatalog.Surface(previewRow));cards.Children.Add(card);rows.Add(new(card,item,price,amount,stock,requirement,minimum,saleEnabled,salePrice,picture,summary));
        }
        if(existing is not null)
        {
            mode.SelectedIndex=existing.DialogueSignal is null?0:normalAvailable?1:0;mode.IsEnabled=false;
            signal.IsEnabled=false;radius.IsReadOnly=true;
            if(existing.DialogueSignal is {} linked)
            {signal.SelectedItem=signalKeys.SingleOrDefault(k=>k.Key==linked.Key);radius.Text=linked.Radius.ToString(System.Globalization.CultureInfo.InvariantCulture);}
            currency.SelectedItem=keys.SingleOrDefault(k=>k.Key==existing.CurrencyKey);currency.IsEnabled=false;
            count.SelectedItem=existing.Offers.Length;count.IsEnabled=false;
            for(int i=0;i<rows.Count;i++)
            {
                var row=rows[i];row.Item.IsEnabled=false;row.Stock.IsEnabled=false;row.Requirement.IsEnabled=false;row.SaleEnabled.IsEnabled=false;
                if(i>=existing.Offers.Length)continue;
                var offer=existing.Offers[i];
                row.Item.SelectedItem=available.SingleOrDefault(c=>c.Item.Id==offer.Item.Id);
                row.Price.Text=offer.Price.ToString(System.Globalization.CultureInfo.InvariantCulture);
                row.Amount.Text=offer.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture);
                row.Stock.SelectedItem=stocks.SingleOrDefault(k=>k.Key==offer.StockKey);
                row.Requirement.SelectedItem=requirements.SingleOrDefault(k=>k.Key==offer.Requirement?.Key);
                row.Minimum.Text=(offer.Requirement?.Minimum??1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                row.SaleEnabled.IsChecked=offer.SellPrice.HasValue;
                row.SalePrice.Text=(offer.SellPrice??1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        int Initial(string key)=>report.Rows.FirstOrDefault(r=>r.Key==key)?.InitialValue??0;
        ShopSettings? Settings()
        {
            if(existing is not null)
            {
                var changed=existing with{Offers=existing.Offers.Select((o,i)=>o with{Price=Number(rows[i].Price),
                    Amount=Number(rows[i].Amount),SellPrice=o.SellPrice.HasValue?Number(rows[i].SalePrice):null,
                    Requirement=o.Requirement is {} requirement?requirement with{Minimum=Number(rows[i].Minimum)}:null}).ToArray()};
                return changed.IsValid&&changed.SourcesAvailable(report,items)?changed:null;
            }
            if(currency.SelectedItem is not KeyChoice {Key:{ } key} money||count.SelectedItem is not int n)return null;
            var offers=new List<ShopOffer>();
            foreach(var r in rows.Take(n))
            {
                if(r.Item.SelectedItem is not ItemChoice selected||r.Stock.SelectedItem is not KeyChoice stock)return null;
                offers.Add(new(selected.Item,Number(r.Price),Number(r.Amount),stock.Key,r.Requirement.SelectedItem is KeyChoice {Key:string req}?new SharedValueRequirement(req,Number(r.Minimum)):null,r.SaleEnabled.IsChecked==true?Number(r.SalePrice):null));
            }
            ShopDialogueSignal? openSignal=null;
            if(FromDialogue())
            {
                if(signal.SelectedItem is not KeyChoice{Key:string signalKey})return null;
                openSignal=new(signalKey,Number(radius));
            }
            var result=new ShopSettings(key,money.Name.Length>40?money.Name[..40]:money.Name,offers.ToArray(),openSignal);
            return result.IsValid&&result.SourcesAvailable(report,items)?result:null;
        }
        // Explain the first blocking field in the current form; Settings remains the authoritative validation.
        string InvalidReason()
        {
            if(report.Incomplete)return L("Не удалось прочитать все параметры проекта. Проверьте источники проекта.","Not all project values could be read. Review project sources.");
            if(currency.SelectedItem is not KeyChoice{Key:string money})return L("Выберите валюту магазина.","Choose a shop currency.");
            if(count.SelectedItem is not int n)return L("Выберите число предложений.","Choose the number of offers.");
            var usedKeys=new HashSet<string>(StringComparer.Ordinal){money};
            var usedItems=new HashSet<Guid>();
            int sales=0;
            for(int i=0;i<n;i++)
            {
                var row=rows[i];string prefix=L("Предложение ","Offer ")+(i+1)+": ";
                if(row.Item.SelectedItem is not ItemChoice selected)return prefix+L("выберите предмет.","choose an item.");
                var item=selected.Item;prefix=L("Предложение ","Offer ")+(i+1)+" · "+item.Name+": ";
                if(!usedItems.Add(item.Id)||!usedKeys.Add(item.QuantityKey))
                    return prefix+L("предмет или его параметр уже используется в другом предложении или как валюта.","item or its value is already used by another offer or as currency.");
                int price=Number(row.Price),amount=Number(row.Amount),limit=Math.Min(1_000_000,item.Capacity??int.MaxValue);
                if(price is <1 or >1_000_000)return prefix+L("цена покупки должна быть от 1 до 1 000 000.","buy price must be 1 to 1,000,000.");
                if(amount<1||amount>limit)return prefix+L("количество за сделку должно быть от 1 до ","amount per transaction must be 1 to ")+limit+".";
                if(row.Stock.SelectedItem is not KeyChoice stock)return prefix+L("выберите запас или «Без ограничения».","choose a stock or Unlimited.");
                if(stock.Key is string stockKey&&!usedKeys.Add(stockKey))return prefix+L("запас должен иметь отдельный параметр.","stock must use a separate value.");
                if(row.Requirement.SelectedItem is KeyChoice{Key:not null}&&(Number(row.Minimum) is <1 or >1_000_000))
                    return prefix+L("минимум требования должен быть от 1 до 1 000 000.","requirement minimum must be 1 to 1,000,000.");
                if(row.SaleEnabled.IsChecked==true)
                {
                    sales++;
                    int sale=Number(row.SalePrice);
                    if(sale<1||sale>price)return prefix+L("цена продажи должна быть от 1 и не выше цены покупки (","sell price must be at least 1 and no higher than the buy price (")+price+").";
                }
            }
            if(FromDialogue())
            {
                if(signal.SelectedItem is not KeyChoice{Key:string signalKey})
                    return L("Выберите отдельный сигнал финального ответа.","Choose a separate final-answer signal.");
                if(usedKeys.Contains(signalKey))return L("Сигнал диалога должен отличаться от валюты и запасов.","Dialogue signal must differ from currency and stock.");
                if(!GraphNodeTypes.ValidDistance2D(Number(radius)))return L("Расстояние до NPC должно быть от 1 до 500.","NPC distance must be 1 to 500.");
            }
            if(n+sales+(FromDialogue()?1:2)>ProjectForge.GameUI.HudLayout.MaxButtons)
                return L("Слишком много кнопок: уменьшите число предложений или отключите продажу некоторых предметов.","Too many buttons: reduce offers or disable resale for some items.");
            return L("Источники предложения недоступны. Проверьте предметы и параметры проекта.","Offer sources are unavailable. Review project items and values.");
        }
        async Task Refresh()
        {
            long request=++generation;int n=count.SelectedItem is int size?size:1;
            signalPanel.IsVisible=FromDialogue();
            wallet.Text=currency.SelectedItem is KeyChoice {Key:{ } key} money?L("Кошелёк: ","Wallet: ")+money.Name+" · "+Initial(key):L("Выберите валюту","Select currency");
            foreach(var (r,i) in rows.Select((r,i)=>(r,i)))
            {
                r.Card.IsVisible=i<n;previewCards.Children[i].IsVisible=i<n;r.Picture.Source=null;r.Minimum.IsEnabled=r.Requirement.SelectedItem is KeyChoice {Key:not null};r.SalePrice.IsEnabled=r.SaleEnabled.IsChecked==true;
                if(i>=n||r.Item.SelectedItem is not ItemChoice selected){r.Summary.Text="";continue;}
                var item=selected.Item;var stock=r.Stock.SelectedItem as KeyChoice;
                r.Summary.Text=item.Name+" × "+r.Amount.Text+"\n"+L("Цена: ","Price: ")+r.Price.Text+" · "+L("У игрока: ","Owned: ")+Initial(item.QuantityKey)
                    +"\n"+L("Запас: ","Stock: ")+(stock?.Key is {} stockKey?Initial(stockKey).ToString():L("без ограничения","unlimited"))
                    +" · "+L("Вместимость: ","Capacity: ")+(item.Capacity?.ToString()??"∞");
                if(r.SaleEnabled.IsChecked==true)r.Summary.Text+="\n"+L("Продажа: ","Sell: ")+r.SalePrice.Text+" / "+r.Amount.Text;
                if(r.Requirement.SelectedItem is KeyChoice {Key:string req})r.Summary.Text+="\n"+L("Требование: ","Requirement: ")+req+" ≥ "+r.Minimum.Text;
            }
            var settings=Settings();apply.IsEnabled=false;layoutPreview.ClearDocument();layoutFrame.IsVisible=false;
            if(settings is null){status.Text=InvalidReason();return;}
            status.Text=L("Проверяем иконки…","Checking icons…");
            foreach(var r in rows.Take(n))
            {
                if(r.Item.SelectedItem is not ItemChoice selected)return;
                var review=await Review(selected.Item.Icon);
                if(closed||request!=generation)return;
                if(review is null){status.Text=L("Иконка предмета недоступна: ","Item icon unavailable: ")+selected.Item.Name;return;}
                r.Picture.Source=review.Preview;
            }
            if(closed||request!=generation)return;
            if(layoutPlan is not null)
            {
                try
                {
                    var plan=layoutPlan(settings);var hud=SceneHud.Read(plan.Scene);var ids=plan.PanelElements.ToHashSet();
                    layoutFrame.IsVisible=true;
                    layoutPreview.SetDocument(hud with{Texts=hud.Texts.Where(e=>ids.Contains(e.Id)).ToArray(),
                        Buttons=hud.Buttons.Where(e=>ids.Contains(e.Id)).ToArray(),Images=hud.Images.Where(e=>ids.Contains(e.Id)).ToArray(),
                        Meters=hud.Meters.Where(e=>ids.Contains(e.Id)).ToArray()});
                    layoutPreview.IsHitTestVisible=false;
                }
                catch(Exception e){layoutFrame.IsVisible=false;status.Text=e.Message;return;}
            }
            status.Text=existing is null?L("Готово. Покупки проверят кошелёк, запас и вместимость.","Ready. Each purchase checks wallet, stock and capacity."):
                L("Готово. Изменяются цены, количество за сделку и существующие пороги. Предметы, ключи, накопленные запасы и сигнал остаются прежними.",
                    "Ready. Edit prices, stack sizes and existing thresholds. Items, keys, persisted stock and signal remain unchanged.");apply.IsEnabled=true;
        }
        void Changed(object? sender,EventArgs args)=>_=Refresh();
        currency.SelectionChanged+=Changed;count.SelectionChanged+=Changed;mode.SelectionChanged+=Changed;signal.SelectionChanged+=Changed;radius.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)_=Refresh();};
        foreach(var r in rows)
        {
            r.Item.SelectionChanged+=Changed;r.Stock.SelectionChanged+=Changed;r.Requirement.SelectionChanged+=Changed;r.SaleEnabled.IsCheckedChanged+=Changed;
            foreach(var field in new[]{r.Price,r.Amount,r.Minimum,r.SalePrice})field.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)_=Refresh();};
        }
        apply.Click+=(_,_)=>{
            try
            {
                var settings=Settings();if(settings is null)return;
                var digests=new Dictionary<string,string>(StringComparer.Ordinal);
                foreach(var item in settings.Offers.Select(o=>o.Item))
                    if(cache.TryGetValue(item.Icon,out var task)&&task.IsCompletedSuccessfully&&task.Result is {} icon)digests[item.Icon]=icon.Digest;
                    else throw new InvalidOperationException(L("Иконка ещё не проверена.","Icon not verified."));
                validatePlan(settings);
                Close(new Result(settings,digests));
            }
            catch(Exception e){status.Text=e.Message;}
        };
        cancel.Click+=(_,_)=>Close(null);
        Closed+=(_,_)=>{closed=true;generation++;layoutPreview.ClearDocument();foreach(var task in cache.Values)if(task.IsCompletedSuccessfully)task.Result?.Dispose();};
        var left=new StackPanel{Spacing=10,Children={Text(existing is null?L("Выберите валюту из общих параметров проекта и товары из библиотеки предметов. Начальный запас задаётся в общем состоянии. До 8 товаров размещаются в два ряда.","Select a currency from shared project values and items from the library. Initial stock is set in shared state. Up to 8 offers fit in two rows."):
            L("Редактируйте цены и размер сделки. Существующие предметы, запас, тип открытия и сигнал не меняются.","Edit prices and stack sizes. Existing items, stock, opening mode and signal do not change.")),Field(L("Открытие магазина","Open shop"),mode),signalPanel,Field(L("Валюта","Currency"),currency),Field(L("Число предложений","Number of offers"),count),cards}};
        var preview=new StackPanel{Spacing=10,Children={new TextBlock{Text=L("Предварительный вид","Preview"),FontWeight=FontWeight.Bold},wallet,layoutFrame,previewCards,Text(L("В игре: откройте магазин через выбранный способ и нажмите «Купить». Продажа возвращает валюту и пополняет конечный запас. Общее требование применяется к покупке и продаже. При недостатке ресурсов или переполнении ничего не меняется. Выход из зоны закрывает окно.","In game: open the shop by the chosen method and click Buy. Selling returns currency and replenishes finite stock. The same requirement applies to buying and selling. Insufficient resources or overflow prevent any change. Leaving the zone closes the shop."))}};
        var content=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};
        content.Children.Add(new ScrollViewer{Content=left});var right=new ScrollViewer{Content=preview};Grid.SetColumn(right,1);content.Children.Add(right);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        var layout=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto,Auto"),RowSpacing=8};layout.Children.Add(content);Grid.SetRow(status,1);layout.Children.Add(status);Grid.SetRow(buttons,2);layout.Children.Add(buttons);Content=layout;
        _=Refresh();
    }
}
