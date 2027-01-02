using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Review one saved equipment slot and the actual movement modifier it will apply.</summary>
internal sealed class GearWindow:Window
{
    internal sealed record Result(GearSettings Settings,IReadOnlyDictionary<string,string> IconDigests);
    private sealed record Choice(ForgeItemDefinition Item)
    {public override string ToString()=>Item.Name+" · "+Path.GetFileName(Item.Icon);}
    private sealed record GateChoice(string? Key,string Label){public override string ToString()=>Label;}
    private sealed record Row(Border Card,ComboBox Item,TextBox Speed,ComboBox Requirement,TextBox Minimum,Image Icon,TextBlock Summary);
    internal GearWindow(ForgeSceneManifest scene,GraphDocument? source,IReadOnlyList<ForgeItemDefinition> items,ProjectSharedKeyReport report,
        Func<string,Task<InventorySlotIconReview?>> iconReader,Action<GearSettings> validate,GearSettings? existing=null)
    {
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control control)=>new(){Spacing=3,Children={Text(title),control}};
        static int Number(TextBox field)=>int.TryParse(field.Text,System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,out int value)?value:-1;
        Title=existing is null?L("Слот экипировки · скорость","Equipment slot · speed"):L("Изменить скорость экипировки","Edit equipment speed");Name="GearWindow";Width=920;Height=690;MinWidth=650;MinHeight=470;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var choices=items.OrderBy(i=>i.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(i=>i.Id).Select(x=>new Choice(x)).ToArray();
        var requirements=report.Rows.Where(r=>CollectibleScriptSettings.IsCounterKey(r.Key)).Select(r=>new GateChoice(r.Key,r.Caption)).Prepend(new GateChoice(null,L("Без требования","No requirement"))).ToArray();
        var key=new TextBox{Name="GearSlotKey",Text="Equipment.Movement",MaxLength=64};
        var keysAvailable=QuestTurnInSettings.AvailableKeys(scene,source);
        var toggle=new ComboBox{Name="GearToggle",ItemsSource=keysAvailable,SelectedItem=keysAvailable.Contains("O")?"O":keysAvailable.FirstOrDefault(),HorizontalAlignment=HorizontalAlignment.Stretch};
        var count=new ComboBox{Name="GearCount",ItemsSource=Enumerable.Range(1,Math.Min(3,choices.Length)).ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var secondEnabled=new CheckBox{Name="GearAccessoryEnabled",Content=L("Дополнительный слот аксессуара","Additional accessory slot")};
        var secondKey=new TextBox{Name="GearAccessoryKey",Text="Equipment.Accessory",MaxLength=48};
        var secondItem=new ComboBox{Name="GearAccessoryItem",ItemsSource=choices,SelectedIndex=choices.Length>1?1:-1};
        var secondSpeed=new TextBox{Name="GearAccessorySpeed",Text="110",MaxLength=3};
        var secondGate=new ComboBox{Name="GearAccessoryRequirement",ItemsSource=requirements,SelectedIndex=0};
        var secondMin=new TextBox{Name="GearAccessoryMinimum",Text="1",MaxLength=7};
        var secondCard=new StackPanel{Spacing=6,Children={Field(L("Ключ аксессуара","Accessory key"),secondKey),
            Field(L("Предмет","Item"),secondItem),Field(L("Скорость, % (80–150)","Speed, % (80–150)"),secondSpeed),
            Field(L("Требование","Requirement"),secondGate),Field(L("Не меньше","At least"),secondMin),
            Text(L("Изменения складываются: 125% + 110% = 135%. Снятие любого слота сохраняет эффект другого.","Modifiers add: 125% + 110% = 135%. Removing either slot preserves the other's effect."))}};
        var secondPicture=new Image{Width=64,Height=64,Stretch=Stretch.Uniform};secondCard.Children.Add(secondPicture);
        var rows=new List<Row>();var cards=new StackPanel{Spacing=8};
        var status=Text("");status.Name="GearStatus";
        var apply=new Button{Name="GearCreate",Content=existing is null?L("Создать черновик","Create draft"):L("Изменить черновик","Update draft")};apply.Classes.Add("primary");
        var cancel=new Button{Name="GearCancel",Content=L("Отмена","Cancel")};
        var cache=new Dictionary<string,Task<InventorySlotIconReview?>>(StringComparer.Ordinal);var gate=new SemaphoreSlim(1);long generation=0;bool closed=false;
        async Task<InventorySlotIconReview?> Load(string path)
        {
            await gate.WaitAsync();
            try{if(closed)return null;var icon=await iconReader(path);if(closed){icon?.Dispose();return null;}return icon;}
            finally{gate.Release();}
        }
        Task<InventorySlotIconReview?> Icon(string path)
        {if(!cache.TryGetValue(path,out var task))cache[path]=task=Load(path);return task;}
        for(int i=0;i<3;i++)
        {
            string suffix=i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var pick=new ComboBox{Name="GearItem"+suffix,ItemsSource=choices,SelectedIndex=choices.Length>i?i:-1,HorizontalAlignment=HorizontalAlignment.Stretch};
            var speed=new TextBox{Name="GearSpeed"+suffix,Text=(110+i*10).ToString(System.Globalization.CultureInfo.InvariantCulture),MaxLength=3};
            var requirement=new ComboBox{Name="GearRequirement"+suffix,ItemsSource=requirements,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
            var minimum=new TextBox{Name="GearMinimum"+suffix,Text="1",MaxLength=7};
            var fields=new Grid{ColumnDefinitions=new("2*,*"),ColumnSpacing=8};fields.Children.Add(Field(L("Предмет","Item"),pick));
            var modifier=Field(L("Скорость, % (80–150)","Speed, % (80–150)"),speed);Grid.SetColumn(modifier,1);fields.Children.Add(modifier);
            var picture=new Image{Width=64,Height=64,Stretch=Stretch.Uniform};var summary=Text("");summary.Name="GearSummary"+suffix;
            var inner=new Grid{ColumnDefinitions=new("72,*"),ColumnSpacing=9};inner.Children.Add(picture);
            var values=new StackPanel{Spacing=5,Children={fields,Field(L("Требование (уровень, ранг или параметр)","Requirement (level, rank or value)"),requirement),Field(L("Не меньше","At least"),minimum),summary}};Grid.SetColumn(values,1);inner.Children.Add(values);
            var card=StudioAssetCatalog.Surface(inner);cards.Children.Add(card);rows.Add(new(card,pick,speed,requirement,minimum,picture,summary));
        }
        if(existing is not null)
        {
            key.Text=existing.SlotKey;key.IsReadOnly=true;
            toggle.ItemsSource=new[]{existing.ToggleKey};toggle.SelectedItem=existing.ToggleKey;toggle.IsEnabled=false;
            count.SelectedItem=existing.Options.Length;count.IsEnabled=false;
            secondEnabled.IsChecked=existing.Accessory is not null;secondEnabled.IsEnabled=false;
            secondKey.Text=existing.AccessoryKey??"";secondKey.IsReadOnly=true;
            secondItem.IsEnabled=false;secondGate.IsEnabled=false;secondMin.IsReadOnly=true;
            for(int i=0;i<rows.Count;i++)
            {
                var r=rows[i];r.Item.IsEnabled=false;r.Requirement.IsEnabled=false;r.Minimum.IsReadOnly=true;
                if(i>=existing.Options.Length)continue;
                var option=existing.Options[i];
                r.Item.SelectedItem=choices.SingleOrDefault(c=>c.Item.Id==option.Item.Id);
                r.Speed.Text=option.SpeedPercent.ToString(System.Globalization.CultureInfo.InvariantCulture);
                r.Requirement.SelectedItem=requirements.SingleOrDefault(g=>g.Key==option.Requirement?.Key);
                r.Minimum.Text=(option.Requirement?.Minimum??1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            if(existing.Accessory is {} accessory)
            {
                secondItem.SelectedItem=choices.SingleOrDefault(c=>c.Item.Id==accessory.Item.Id);
                secondSpeed.Text=accessory.SpeedPercent.ToString(System.Globalization.CultureInfo.InvariantCulture);
                secondGate.SelectedItem=requirements.SingleOrDefault(g=>g.Key==accessory.Requirement?.Key);
                secondMin.Text=(accessory.Requirement?.Minimum??1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        GearSettings? Settings()
        {
            if(existing is not null)
            {
                var changed=existing with{Options=existing.Options.Select((o,i)=>o with{SpeedPercent=Number(rows[i].Speed)}).ToArray(),
                    Accessory=existing.Accessory is {} accessory?accessory with{SpeedPercent=Number(secondSpeed)}:null};
                return changed.IsValid?changed:null;
            }
            if(count.SelectedItem is not int n)return null;var options=new List<GearOption>();
            foreach(var r in rows.Take(n))
            {
                if(r.Item.SelectedItem is not Choice c)return null;
                options.Add(new(c.Item,GearOption.StableValue(c.Item.Id),Number(r.Speed),r.Requirement.SelectedItem is GateChoice {Key:string req}?new SharedValueRequirement(req,Number(r.Minimum)):null));
            }
            GearOption? extra=null;string? extraKey=null;
            if(secondEnabled.IsChecked==true)
            {
                if(secondItem.SelectedItem is not Choice selected)return null;
                extra=new(selected.Item,GearOption.StableValue(selected.Item.Id),Number(secondSpeed),
                    secondGate.SelectedItem is GateChoice {Key:string req}?new SharedValueRequirement(req,Number(secondMin)):null);
                extraKey=secondKey.Text?.Trim()??"";
            }
            var result=new GearSettings(key.Text?.Trim()??"",toggle.SelectedItem as string??"",options.ToArray(),extraKey,extra);
            return result.IsValid&&result.SourcesAvailable(scene,source,report,items)?result:null;
        }
        async Task Refresh()
        {
            long request=++generation;int n=count.SelectedItem is int size?size:0;
            var settings=Settings();apply.IsEnabled=false;
            secondCard.IsVisible=secondEnabled.IsChecked==true;secondMin.IsEnabled=secondGate.SelectedItem is GateChoice {Key:not null};
            secondPicture.Source=null;
            for(int i=0;i<rows.Count;i++)
            {
                var r=rows[i];r.Card.IsVisible=i<n;r.Icon.Source=null;r.Minimum.IsEnabled=r.Requirement.SelectedItem is GateChoice {Key:not null};
                if(i>=n||r.Item.SelectedItem is not Choice choice)continue;
                int initial=report.Rows.FirstOrDefault(x=>x.Key==choice.Item.QuantityKey)?.InitialValue??0;
                int speed=Number(r.Speed);r.Summary.Text=L("Начальное количество: ","Initial quantity: ")+initial+
                    " · "+L("Изменение скорости: ","Speed change: ")+(speed-100).ToString("+0;-0;0")+"%";
                if(r.Requirement.SelectedItem is GateChoice {Key:string req})r.Summary.Text+="\n"+L("Требование: ","Requirement: ")+req+" ≥ "+r.Minimum.Text;
            }
            if(settings is null){status.Text=existing is null?L("Нужны разные предметы, допустимые проценты, свободная клавиша и незанятый общий ключ.","Select distinct items, valid percentages, an available key and an unused shared slot key."):
                L("Введите скорость 80–150% для каждого предмета.","Enter speed 80–150% for each item.");return;}
            status.Text=L("Проверяем иконки…","Checking icons…");
            for(int i=0;i<n;i++)
            {
                var icon=await Icon(settings.Options[i].Item.Icon);
                if(closed||request!=generation)return;
                if(icon is null){status.Text=L("Иконка предмета недоступна: ","Item icon unavailable: ")+settings.Options[i].Item.Name;return;}
                rows[i].Icon.Source=icon.Preview;
            }
            if(settings.Accessory is {} extra)
            {
                var reviewed=await Icon(extra.Item.Icon);
                if(closed||request!=generation)return;
                if(reviewed is null){status.Text=L("Иконка аксессуара недоступна.","Accessory icon unavailable.");return;}
                secondPicture.Source=reviewed.Preview;
            }
            if(closed||request!=generation)return;
            status.Text=settings.Accessory is null?L("Готово: выбрать можно только имеющийся предмет. Снятие возвращает 100%.","Ready: only owned items can be equipped. Unequip restores 100%."):
                L("Итог с аксессуаром: ","Total with accessory: ")+string.Join(" · ",settings.Options.Select(o=>o.Item.Name+" "+(o.SpeedPercent+settings.Accessory!.SpeedPercent-100)+"%"));
            if(existing is not null)status.Text+="\n"+L("Ключи слотов, предметы, требования и сохранённый выбор остаются прежними.","Slot keys, items, requirements and saved selection are unchanged.");
            apply.IsEnabled=true;
        }
        void Changed(object? sender,EventArgs args)=>_=Refresh();
        key.TextChanged+=Changed;toggle.SelectionChanged+=Changed;count.SelectionChanged+=Changed;
        secondEnabled.IsCheckedChanged+=Changed;secondKey.TextChanged+=Changed;secondItem.SelectionChanged+=Changed;
        secondSpeed.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)_=Refresh();};secondGate.SelectionChanged+=Changed;secondMin.TextChanged+=Changed;
        foreach(var r in rows){r.Item.SelectionChanged+=Changed;r.Speed.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)_=Refresh();};r.Requirement.SelectionChanged+=Changed;r.Minimum.TextChanged+=Changed;}
        apply.Click+=(_,_)=>{
            try
            {
                var settings=Settings();if(settings is null)return;
                var digests=new Dictionary<string,string>(StringComparer.Ordinal);
                foreach(var option in settings.AllOptions)
                    if(cache.TryGetValue(option.Item.Icon,out var task)&&task.IsCompletedSuccessfully&&task.Result is {} icon)digests[option.Item.Icon]=icon.Digest;
                    else throw new InvalidOperationException(L("Иконки ещё проверяются.","Icons are not yet verified."));
                validate(settings);Close(new Result(settings,digests));
            }
            catch(Exception e){status.Text=e.Message;}
        };
        cancel.Click+=(_,_)=>Close(null);
        Closed+=(_,_)=>{closed=true;generation++;foreach(var task in cache.Values)if(task.IsCompletedSuccessfully)task.Result?.Dispose();};
        var keys=new Grid{ColumnDefinitions=new("2*,*"),ColumnSpacing=8};keys.Children.Add(Field(L("Ключ сохранения слота","Saved slot key"),key));
        var toggleField=Field(L("Клавиша меню","Menu key"),toggle);Grid.SetColumn(toggleField,1);keys.Children.Add(toggleField);
        var body=new StackPanel{Spacing=10,Children={
            Text(existing is null?L("Основной слот с выбираемыми предметами, дополнительно — независимый аксессуар. Значение 100% — исходная скорость игрока. Существующий граф не заменяется.","One primary slot with selectable options, plus an optional independent accessory. 100% is the original player speed. Existing graph logic is not replaced."):
                L("Измените скорость основных предметов и аксессуара. Идентификаторы, условия, клавиша и выбор сохранены.","Change primary item and accessory speed. Identities, requirements, input and selection are preserved.")),
            keys,Field(L("Число вариантов экипировки","Number of equipment options"),count),cards,secondEnabled,secondCard,
            Text(L("В этой сцене эффект применяется при экипировке и восстановлении контрольной точки. Количество предмета не расходуется; при его потере экипировка снимается. В других сценах скорость определяется их собственными настройками.","In this scene, equipping and checkpoint restoration apply the effect. Equipping does not spend the item; losing it unequips it. Other scenes retain their own movement settings."))
        }};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        var layout=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto,Auto"),RowSpacing=8};
        layout.Children.Add(new ScrollViewer{Content=body});Grid.SetRow(status,1);layout.Children.Add(status);Grid.SetRow(buttons,2);layout.Children.Add(buttons);Content=layout;
        _=Refresh();
    }
}
