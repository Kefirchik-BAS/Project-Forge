using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Configure a complete workshop, with live stock names and the actual authored HUD preview.</summary>
internal sealed class CraftStationWindow:Window
{
    internal sealed record Result(CraftStationSettings Settings,IReadOnlyDictionary<string,string> IconDigests);
    internal sealed record ItemChoice(ForgeItemDefinition? Item)
    {
        public override string ToString()=>Item is {} item?item.Name+" · "+item.QuantityKey:ProjectItems.L("Нет материала","No material");
    }
    private sealed record KeyChoice(string? Key,string Label){public override string ToString()=>Label;}
    private sealed record Row(Border Card,ComboBox Output,TextBox Amount,ComboBox[] Inputs,TextBox[] Quantities,ComboBox Gate,TextBox Minimum);
    internal CraftStationWindow(string ownerName,IReadOnlyList<ForgeItemDefinition> items,ProjectSharedKeyReport report,
        Func<string,Task<InventorySlotIconReview?>> readIcon,Func<CraftStationSettings,CraftStationPlan> previewPlan,Action<CraftStationSettings> validate,
        CraftStationSettings? existing=null)
    {
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static ComboBox Pick(string name,object[] options,int index=0)=>new(){Name=name,ItemsSource=options,SelectedIndex=options.Length>index?index:-1,HorizontalAlignment=HorizontalAlignment.Stretch};
        static TextBox Entry(string name)=>new(){Name=name,Text="1",MaxLength=7,MinWidth=56};
        static int Number(TextBox field)=>int.TryParse(field.Text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out int v)?v:-1;
        Title=(existing is null?L("Мастерская предметов","Item workshop"):L("Изменить рецепты мастерской","Edit workshop recipes"))+" · "+ownerName;Name="CraftStationWindow";Width=1040;Height=690;MinWidth=740;MinHeight=490;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var choices=items.OrderBy(i=>i.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(i=>i.Id).Select(i=>new ItemChoice(i)).ToArray();
        var optional=choices.Prepend(new ItemChoice(null)).ToArray();
        var keys=report.Rows.Where(r=>CollectibleScriptSettings.IsCounterKey(r.Key)).Select(r=>new KeyChoice(r.Key,r.Caption))
            .Prepend(new KeyChoice(null,L("Без требования","No requirement"))).ToArray();
        var count=Pick("CraftStationCount",Enumerable.Range(1,Math.Min(4,choices.Length)).Cast<object>().ToArray());
        var cards=new StackPanel{Spacing=8};var summaries=new StackPanel{Spacing=8};var rows=new List<Row>();
        var status=Text("");status.Name="CraftStationStatus";
        var apply=new Button{Name="CraftStationCreate",Content=existing is null?L("Создать черновик","Create draft"):L("Применить к черновику","Apply to draft")};apply.Classes.Add("primary");
        var cancel=new Button{Name="CraftStationCancel",Content=L("Отмена","Cancel")};
        var cache=new Dictionary<string,Task<InventorySlotIconReview?>>(StringComparer.Ordinal);var gate=new SemaphoreSlim(1);
        bool closed=false;long generation=0;
        var preview=new HudPreviewCanvas{Name="CraftStationHudPreview",IsElementVisible=_=>true,IsHitTestVisible=false,
            ReadImage=path=>cache.TryGetValue(path,out var task)&&task.IsCompletedSuccessfully?task.Result?.Preview:null,
            ReadValue=b=>report.Rows.FirstOrDefault(r=>r.Key==b.SessionKey)?.InitialValue??0};
        var frame=new Border{Background=Brush.Parse("#161F30"),Height=240,Child=preview,IsVisible=false};
        async Task<InventorySlotIconReview?> Load(string path)
        {
            await gate.WaitAsync();
            try{if(closed)return null;var icon=await readIcon(path);if(closed){icon?.Dispose();return null;}return icon;}
            finally{gate.Release();}
        }
        Task<InventorySlotIconReview?> Review(string path)
        {
            if(!cache.TryGetValue(path,out var task))cache[path]=task=Load(path);
            return task;
        }
        for(int i=0;i<4;i++)
        {
            int outputIndex=choices.Length==0?0:(i+1)%choices.Length;
            var output=Pick("CraftStationOutput"+i,choices,outputIndex);var amount=Entry("CraftStationAmount"+i);
            var ins=new ComboBox[3];var quantities=new TextBox[3];
            var content=new StackPanel{Spacing=5,Children={new TextBlock{Text=L("Рецепт ","Recipe ")+(i+1),FontWeight=FontWeight.Bold}}};
            void Field(string title,Control choice,Control number)
            {
                content.Children.Add(Text(title));
                var grid=new Grid{ColumnDefinitions=new("*,86"),ColumnSpacing=6};grid.Children.Add(choice);Grid.SetColumn(number,1);grid.Children.Add(number);content.Children.Add(grid);
            }
            Field(L("Результат / количество","Output / amount"),output,amount);
            for(int j=0;j<3;j++)
            {
                int selected=j==0&&choices.Length>=2?(outputIndex==0?2:1):0;
                ins[j]=Pick("CraftStationInput"+i+"_"+j,optional,selected);quantities[j]=Entry("CraftStationUnits"+i+"_"+j);
                Field(j==0?L("Материал 1 / количество","Material 1 / amount"):L("Материал ","Material ")+(j+1)+L(" (необязательно)"," (optional)"),ins[j],quantities[j]);
            }
            var requirement=Pick("CraftStationGate"+i,keys);var minimum=Entry("CraftStationMinimum"+i);
            Field(L("Требование / минимум","Requirement / minimum"),requirement,minimum);
            var card=StudioAssetCatalog.Surface(content);cards.Children.Add(card);rows.Add(new(card,output,amount,ins,quantities,requirement,minimum));
        }
        if(existing is not null)
        {
            string Num(int value)=>value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            count.SelectedItem=existing.Recipes.Length;count.IsEnabled=false;
            for(int i=0;i<existing.Recipes.Length;i++)
            {
                var recipe=existing.Recipes[i];var row=rows[i];
                row.Output.SelectedItem=choices.Single(c=>c.Item==recipe.Output);row.Output.IsEnabled=false;row.Amount.Text=Num(recipe.Amount);
                for(int j=0;j<3;j++)
                {
                    var ingredient=j<recipe.Inputs.Length?recipe.Inputs[j]:null;
                    row.Inputs[j].SelectedItem=optional.Single(c=>c.Item==ingredient?.Item);row.Inputs[j].IsEnabled=false;
                    row.Quantities[j].Text=Num(ingredient?.Amount??1);
                }
                row.Gate.SelectedItem=keys.Single(k=>k.Key==recipe.Requirement?.Key);row.Gate.IsEnabled=false;
                row.Minimum.Text=Num(recipe.Requirement?.Minimum??1);
            }
        }
        CraftStationSettings? Read()
        {
            if(count.SelectedItem is not int n)return null;
            var recipes=new List<CraftStationRecipe>();
            foreach(var row in rows.Take(n))
            {
                if(row.Output.SelectedItem is not ItemChoice{Item:{ } output}||row.Inputs[0].SelectedItem is not ItemChoice{Item:not null})return null;
                var inputs=row.Inputs.Select((c,i)=>(Choice:c.SelectedItem as ItemChoice,Amount:Number(row.Quantities[i])))
                    .Where(x=>x.Choice?.Item is not null).Select(x=>new CraftIngredient(x.Choice!.Item!,x.Amount)).ToArray();
                var requirement=row.Gate.SelectedItem is KeyChoice{Key:string key}?new SharedValueRequirement(key,Number(row.Minimum)):null;
                recipes.Add(new(inputs,output,Number(row.Amount),requirement));
            }
            var settings=new CraftStationSettings(recipes.ToArray());return settings.SourcesAvailable(report,items)&&
                (existing is null||CraftStationEdit.SameIdentity(existing,settings))?settings:null;
        }
        async Task Refresh()
        {
            long request=++generation;int n=count.SelectedItem is int size?size:0;
            apply.IsEnabled=false;preview.ClearDocument();frame.IsVisible=false;summaries.Children.Clear();
            foreach(var (row,i) in rows.Select((r,i)=>(r,i)))
            {
                row.Card.IsVisible=i<n;
                for(int j=0;j<3;j++)row.Quantities[j].IsEnabled=row.Inputs[j].SelectedItem is ItemChoice{Item:not null};
                row.Minimum.IsEnabled=row.Gate.SelectedItem is KeyChoice{Key:not null};
            }
            var settings=Read();
            if(settings is null){status.Text=L("Выберите разные материалы и результат; каждый результат должен быть уникальным. Количество положительное и не выше вместимости.","Choose distinct inputs and output, unique outputs across recipes, positive quantities within capacity.");return;}
            status.Text=L("Проверяем рецепты и иконки…","Checking recipes and icons…");
            try
            {
                var plan=previewPlan(settings);
                foreach(var recipe in settings.Recipes)
                {
                    var icon=await Review(recipe.Output.Icon);
                    if(closed||request!=generation)return;
                    if(icon is null){status.Text=L("Не найдена иконка: ","Icon unavailable: ")+recipe.Output.Name;return;}
                    string stock(ForgeItemDefinition item)=>(report.Rows.FirstOrDefault(r=>r.Key==item.QuantityKey)?.InitialValue??0).ToString();
                    var caption=Text(recipe.Output.Name+" × "+recipe.Amount+" · "+L("вместимость: ","capacity: ")+(recipe.Output.Capacity?.ToString()??"∞")+
                        "\n"+string.Join("\n",recipe.Inputs.Select(input=>input.Item.Name+" × "+input.Amount+" / "+L("начальный запас: ","initial stock: ")+stock(input.Item)))+
                        (recipe.Requirement is {} requirement?"\n"+requirement.Caption:""));
                    var grid=new Grid{ColumnDefinitions=new("56,*"),ColumnSpacing=8};grid.Children.Add(new Image{Source=icon.Preview,Width=48,Height=48,Stretch=Stretch.Uniform});Grid.SetColumn(caption,1);grid.Children.Add(caption);
                    summaries.Children.Add(StudioAssetCatalog.Surface(grid));
                }
                if(closed||request!=generation)return;
                var hud=SceneHud.Read(plan.Scene);var ids=plan.PanelElements.ToHashSet();
                frame.IsVisible=true;preview.SetDocument(hud with{Texts=hud.Texts.Where(e=>ids.Contains(e.Id)).ToArray(),Buttons=hud.Buttons.Where(e=>ids.Contains(e.Id)).ToArray(),
                    Images=hud.Images.Where(e=>ids.Contains(e.Id)).ToArray(),Meters=hud.Meters.Where(e=>ids.Contains(e.Id)).ToArray()});
                bool changed=existing is null||!CraftStationEdit.SameValues(existing,settings);
                status.Text=changed?L("Готово. Проверяется весь рецепт; при нехватке любого материала или места ничего не списывается.",
                    "Ready. The whole recipe is checked; missing materials or capacity spend nothing."):
                    L("Количество и требования не изменены.","Quantities and requirements are unchanged.");apply.IsEnabled=changed;
            }
            catch(Exception e){if(!closed&&request==generation)status.Text=e.Message;}
        }
        void Changed(object? sender,EventArgs args)=>_=Refresh();
        count.SelectionChanged+=Changed;
        foreach(var row in rows)
        {
            foreach(var combo in row.Inputs.Append(row.Output).Append(row.Gate))combo.SelectionChanged+=Changed;
            foreach(var field in row.Quantities.Append(row.Amount).Append(row.Minimum))field.PropertyChanged+=(_,args)=>{if(args.Property==TextBox.TextProperty)_=Refresh();};
        }
        apply.Click+=(_,_)=>{
            try
            {
                var settings=Read();if(settings is null||existing is not null&&CraftStationEdit.SameValues(existing,settings))return;
                var digests=new Dictionary<string,string>(StringComparer.Ordinal);
                foreach(var recipe in settings.Recipes)
                {
                    if(!cache.TryGetValue(recipe.Output.Icon,out var task)||!task.IsCompletedSuccessfully||task.Result is not {} icon)throw CraftStationAuthoring.Unavailable();
                    digests[recipe.Output.Icon]=icon.Digest;
                }
                validate(settings);Close(new Result(settings,digests));
            }catch(Exception e){status.Text=e.Message;}
        };
        cancel.Click+=(_,_)=>Close(null);
        Closed+=(_,_)=>{closed=true;generation++;preview.ClearDocument();summaries.Children.Clear();foreach(var task in cache.Values)if(task.IsCompletedSuccessfully)task.Result?.Dispose();};
        var left=new StackPanel{Spacing=7,Children={Text(existing is null?L("Укажите 1–4 рецепта. Игрок откроет окно у мастерской. Остатки берутся из общих данных и сохраняются вместе с игрой.",
            "Set one to four recipes. The player opens the panel near the workshop. Stock uses the shared saved game data."):
            L("Предметы, порядок, условия и связи сохранены. Измените количество материалов, результата и минимум существующего требования.",
                "Items, order, gate keys and links are retained. Edit ingredient and output quantities and the existing minimum.")),Text(L("Количество рецептов","Number of recipes")),count,cards}};
        var right=new StackPanel{Spacing=8,Children={Text(L("Реальный интерфейс игры (начальные значения)","Actual game HUD (initial values)")),frame,summaries}};
        var body=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=6};
        body.Children.Add(StudioDialog.Section(L("Рецепты","Recipes"),new ScrollViewer{Content=left}));StudioDialog.Divider(body,1,0,"CraftStationDivider");
        var section=StudioDialog.Section(L("Проверка","Review"),new ScrollViewer{Content=right});Grid.SetColumn(section,2);body.Children.Add(section);
        var root=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto"),RowSpacing=10};root.Children.Add(body);
        var footer=new StackPanel{Spacing=6,Children={status,new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}}}};
        Grid.SetRow(footer,1);root.Children.Add(footer);Content=root;_=Refresh();
    }
}
