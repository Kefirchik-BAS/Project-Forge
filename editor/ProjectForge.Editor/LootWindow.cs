using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Review the exact weighted outcomes from the project item library before creating an editable graph.</summary>
internal sealed class LootWindow:Window
{
    private sealed record Choice(ForgeItemDefinition Item)
    {public override string ToString()=>Item.Name+" · "+Path.GetFileName(Item.Icon);}
    private sealed record Row(Border Card,ComboBox Item,TextBox Amount,TextBox Weight,Image Icon,TextBlock Summary);
    internal LootWindow(string name,IReadOnlyList<ForgeItemDefinition> items,ProjectSharedKeyReport report,
        Func<string,Task<InventorySlotIconReview?>> iconReader,Action<LootSettings> validate,LootSettings? existing=null,bool afterDefeat=false)
    {
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control control)=>new(){Spacing=3,Children={Text(title),control}};
        static int Number(TextBox field)=>int.TryParse(field.Text,System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,out int value)?value:0;
        Title=(existing is null?(afterDefeat?L("Награда за поражение / разрушение","Defeat / destruction reward"):L("Случайная добыча","Random loot")):L("Изменить таблицу добычи","Edit loot table"))+" · "+name;Name="LootWindow";Width=900;Height=620;MinWidth=650;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var choices=items.OrderBy(i=>i.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(i=>i.Id).Select(x=>new Choice(x)).ToArray();
        var count=new ComboBox{Name="LootCount",ItemsSource=Enumerable.Range(1,Math.Min(LootSettings.MaximumOffers,choices.Length)).ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var empty=new CheckBox{Name="LootAllowEmpty",Content=L("Возможен пустой результат","Allow empty result")};
        var emptyWeight=new TextBox{Name="LootEmptyWeight",Text="10",MaxLength=7,IsEnabled=false};
        var emptySummary=Text("");emptySummary.Name="LootEmptySummary";
        var rows=new List<Row>();var cards=new StackPanel{Spacing=8};
        var status=Text("");status.Name="LootStatus";
        var apply=new Button{Name="LootCreate",Content=existing is null?L("Создать черновик","Create draft"):L("Изменить черновик","Update draft")};apply.Classes.Add("primary");
        var cancel=new Button{Name="LootCancel",Content=L("Отмена","Cancel")};
        var cache=new Dictionary<string,Task<InventorySlotIconReview?>>(StringComparer.Ordinal);
        var gate=new SemaphoreSlim(1);long generation=0;bool closed=false;
        async Task<InventorySlotIconReview?> Load(string path)
        {
            await gate.WaitAsync();
            try
            {
                if(closed)return null;
                var icon=await iconReader(path);
                if(closed){icon?.Dispose();return null;}return icon;
            }
            finally{gate.Release();}
        }
        Task<InventorySlotIconReview?> Icon(string path)
        {
            if(!cache.TryGetValue(path,out var task))cache[path]=task=Load(path);
            return task;
        }
        for(int i=0;i<LootSettings.MaximumOffers;i++)
        {
            string suffix=i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var pick=new ComboBox{Name="LootItem"+suffix,ItemsSource=choices,SelectedIndex=choices.Length>i?i:-1,HorizontalAlignment=HorizontalAlignment.Stretch};
            var amount=new TextBox{Name="LootAmount"+suffix,Text="1",MaxLength=7};
            var weight=new TextBox{Name="LootWeight"+suffix,Text="10",MaxLength=7};
            var fields=new Grid{ColumnDefinitions=new("*,*,*"),ColumnSpacing=8};
            fields.Children.Add(Field(L("Предмет","Item"),pick));var a=Field(L("Количество","Amount"),amount);Grid.SetColumn(a,1);fields.Children.Add(a);
            var w=Field(L("Вес","Weight"),weight);Grid.SetColumn(w,2);fields.Children.Add(w);
            var picture=new Image{Width=64,Height=64,Stretch=Stretch.Uniform};
            var summary=Text("");summary.Name="LootSummary"+suffix;
            var inner=new Grid{ColumnDefinitions=new("72,*"),ColumnSpacing=9};
            inner.Children.Add(picture);var values=new StackPanel{Spacing=5,Children={fields,summary}};Grid.SetColumn(values,1);inner.Children.Add(values);
            var card=StudioAssetCatalog.Surface(inner);cards.Children.Add(card);rows.Add(new(card,pick,amount,weight,picture,summary));
        }
        if(existing is not null)
        {
            count.SelectedItem=existing.Offers.Length;count.IsEnabled=false;
            empty.IsChecked=existing.EmptyWeight>0;empty.IsEnabled=false;
            emptyWeight.Text=existing.EmptyWeight.ToString(System.Globalization.CultureInfo.InvariantCulture);
            for(int i=0;i<rows.Count;i++)
            {
                var row=rows[i];row.Item.IsEnabled=false;
                if(i>=existing.Offers.Length)continue;
                var offer=existing.Offers[i];
                row.Item.SelectedItem=choices.SingleOrDefault(c=>c.Item.Id==offer.Item.Id);
                row.Amount.Text=offer.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture);
                row.Weight.Text=offer.Weight.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        LootSettings? Settings()
        {
            if(existing is not null)
            {
                int emptyValue=existing.EmptyWeight>0?Number(emptyWeight):0;
                if(existing.EmptyWeight>0&&emptyValue<=0)return null;
                var changed=existing with{Offers=existing.Offers.Select((o,i)=>o with{Amount=Number(rows[i].Amount),Weight=Number(rows[i].Weight)}).ToArray(),
                    EmptyWeight=emptyValue};
                return changed.IsValid&&changed.SourcesAvailable(report,items)?changed:null;
            }
            if(count.SelectedItem is not int n)return null;
            var offers=new List<LootOffer>();
            foreach(var r in rows.Take(n))
            {
                if(r.Item.SelectedItem is not Choice c)return null;
                offers.Add(new(c.Item,Number(r.Amount),Number(r.Weight)));
            }
            int miss=empty.IsChecked==true?Number(emptyWeight):0;
            if(empty.IsChecked==true&&miss<=0)return null;
            var result=new LootSettings(offers.ToArray(),miss);
            return result.IsValid&&result.SourcesAvailable(report,items)?result:null;
        }
        // Point to the invalid outcome and limit; the unchanged LootSettings contract still decides readiness.
        string InvalidReason()
        {
            if(report.Incomplete)return L("Не удалось прочитать все параметры проекта. Проверьте источники проекта.","Not all project values could be read. Review project sources.");
            if(count.SelectedItem is not int n)return L("Выберите число вариантов.","Choose the number of outcomes.");
            int miss=empty.IsChecked==true?Number(emptyWeight):0;
            if(empty.IsChecked==true&&(miss<1||miss>1_000_000))return L("Вес пустого результата должен быть от 1 до 1 000 000.","Empty outcome weight must be 1 to 1,000,000.");
            long total=miss;
            var ids=new HashSet<Guid>();var keys=new HashSet<string>(StringComparer.Ordinal);
            for(int i=0;i<n;i++)
            {
                var row=rows[i];string prefix=L("Вариант ","Outcome ")+(i+1)+": ";
                if(row.Item.SelectedItem is not Choice selected)return prefix+L("выберите предмет.","choose an item.");
                var item=selected.Item;prefix=L("Вариант ","Outcome ")+(i+1)+" · "+item.Name+": ";
                if(!ids.Add(item.Id)||!keys.Add(item.QuantityKey))return prefix+L("предмет или его параметр уже есть в другом варианте.","item or its value is already used by another outcome.");
                int amount=Number(row.Amount),limit=Math.Min(1_000_000,item.Capacity??int.MaxValue);
                if(amount<1||amount>limit)return prefix+L("количество должно быть от 1 до ","amount must be 1 to ")+limit+".";
                int weight=Number(row.Weight);
                if(weight<1||weight>1_000_000)return prefix+L("вес должен быть от 1 до 1 000 000.","weight must be 1 to 1,000,000.");
                total+=weight;
            }
            if(total>1_000_000)return L("Общая сумма весов (включая пустой результат) должна быть не выше 1 000 000.","Total weight (including empty result) must not exceed 1,000,000.");
            return L("Источники награды недоступны. Проверьте предметы и параметры проекта.","Reward sources are unavailable. Review project items and values.");
        }
        async Task Refresh()
        {
            long request=++generation;int n=count.SelectedItem is int size?size:0;
            var settings=Settings();apply.IsEnabled=false;emptyWeight.IsEnabled=empty.IsChecked==true;
            emptySummary.Text=empty.IsChecked!=true?"":L("Шанс пустого результата: ","Empty result chance: ")+(settings is null?"—":(100d*settings.EmptyWeight/settings.TotalWeight).ToString("0.##")+"%");
            for(int i=0;i<rows.Count;i++)
            {
                var r=rows[i];r.Card.IsVisible=i<n;r.Icon.Source=null;
                if(i>=n||r.Item.SelectedItem is not Choice choice)continue;
                int initial=report.Rows.FirstOrDefault(x=>x.Key==choice.Item.QuantityKey)?.InitialValue??0;
                string share=settings is null?"—":(100d*settings.Offers[i].Weight/settings.TotalWeight).ToString("0.##")+"%";
                r.Summary.Text= L("Вероятность: ","Chance: ")+share+" · "+L("У игрока: ","Owned: ")+initial+
                    " · "+L("Вместимость: ","Capacity: ")+(choice.Item.Capacity?.ToString()??"∞");
            }
            if(settings is null){status.Text=InvalidReason();return;}
            status.Text=L("Загрузка иконок…","Loading icons…");
            for(int i=0;i<n;i++)
            {
                var icon=await Icon(settings.Offers[i].Item.Icon);
                if(closed||request!=generation)return;
                // The icon is a preview only: a missing image does not change item identity or the graph.
                if(icon is not null)rows[i].Icon.Source=icon.Preview;
            }
            if(closed||request!=generation)return;
            status.Text=settings.EmptyWeight>0?L("Готово: один результат, включая пустой, только один раз.","Ready: one result, including empty, once only."):L("Готово: будет выдан один из вариантов, только один раз.","Ready: one outcome is granted, once only.");
            if(existing is not null)status.Text+="\n"+L("Предметы и факт ранее полученной добычи сохраняются.","Item identities and the previously collected flag are unchanged.");
            apply.IsEnabled=true;
        }
        void Changed(object? sender,EventArgs args)=>_=Refresh();
        count.SelectionChanged+=Changed;empty.IsCheckedChanged+=Changed;
        emptyWeight.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)_=Refresh();};
        foreach(var r in rows)
        {
            r.Item.SelectionChanged+=Changed;
            foreach(var field in new[]{r.Amount,r.Weight})field.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)_=Refresh();};
        }
        apply.Click+=(_,_)=>{
            try{var settings=Settings();if(settings is null)return;validate(settings);Close(settings);}
            catch(Exception e){status.Text=e.Message;}
        };
        cancel.Click+=(_,_)=>Close(null);
        Closed+=(_,_)=>{closed=true;generation++;foreach(var task in cache.Values)if(task.IsCompletedSuccessfully)task.Result?.Dispose();};
        var body=new StackPanel{Spacing=10,Children={
            Text(existing is null?(afterDefeat?L("После поражения NPC или разрушения объекта один случайный вариант будет выдан прямо в инвентарь. Веса 70 и 30 дают 70% и 30%.","After NPC defeat or object destruction one random outcome goes directly into inventory. Weights 70 and 30 give 70% and 30%."):
                L("При входе игрока в зону предмета выбирается один вариант пропорционально весу. Например, веса 70 и 30 дают 70% и 30%.","When the player enters the pickup zone, one outcome is drawn proportionally to its weight. Weights 70 and 30 give 70% and 30%.")):
                L("Измените вес и количество существующих вариантов. Уже полученная добыча повторно не разыгрывается.",
                    "Edit the weight and amount of existing outcomes. Previously collected loot will not be drawn again.")),
            Field(L("Число вариантов предметов","Number of item outcomes"),count),empty,Field(L("Вес пустого результата","Empty result weight"),emptyWeight),emptySummary,cards,
            Text(afterDefeat?L("Место проверяется для всех возможных результатов. При полной сумке награда ожидает освобождения места в этой сцене, в том числе после загрузки. Ничего не разыгрывается заранее; после выдачи второй награды не будет. Состояние поражения и коллизия объекта не меняются этим мастером.",
                "Every possible outcome must fit before the draw. If full, the reward waits for space in this scene, including after loading. No premature draw or repeat reward. This wizard does not change defeat state or object collision."):
                L("Для честного розыгрыша необходимо свободное место для каждого возможного результата. Если места нет, объект останется и награда не будет потрачена. После успешного подбора объект скрывается, факт подбора сохраняется контрольной точкой.","Every possible outcome must fit before the draw. If there is no space, the pickup remains and no reward is consumed. After success the pickup is hidden and the checkpoint preserves its collected flag."))
        }};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        var layout=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto,Auto"),RowSpacing=8};
        layout.Children.Add(new ScrollViewer{Content=body});Grid.SetRow(status,1);layout.Children.Add(status);Grid.SetRow(buttons,2);layout.Children.Add(buttons);Content=layout;
        _=Refresh();
    }
}
