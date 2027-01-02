using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Manage project item definitions in a detached draft. All existing generated game logic remains editable.</summary>
internal sealed class ProjectItemsWindow:Window
{
    internal sealed record KeyChoice(string Value,string Label){public override string ToString()=>Label;}
    private sealed record IconChoice(string Path){public override string ToString()=>System.IO.Path.GetFileName(Path)+" · "+Path;}
    internal ProjectItemsWindow(ForgeProjectManifest project,ProjectSharedKeyReport report,string[] icons)
    {
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static Control Field(string title,Control control)=>new StackPanel{Spacing=3,Children={Text(title),control}};
        static TextBox Entry(string name,int max)=>new(){Name=name,MaxLength=max,MinHeight=32};
        static int Int(TextBox input)=>int.TryParse(input.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)?value:-1;
        Title=EditorLocalization.Get("ProjectItemsTitle");Name="ProjectItemsWindow";Width=920;Height=690;MinWidth=650;MinHeight=460;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var original=ProjectItems.List(project);var draft=original.ToList();
        var assetChoices=icons.Where(ProjectForge.GameUI.HudLayout.IsAssetPath).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(i=>new IconChoice(i)).ToArray();
        var search=Entry("ItemLibrarySearch",120);search.PlaceholderText=L("Название, ключ, UUID или иконка","Name, key, UUID or icon");
        var list=new ListBox{Name="ItemLibraryList"};
        var useFilter=new ComboBox{Name="ItemLibraryUseFilter",ItemsSource=new[]{L("Все действия","All actions"),L("Только хранить","Keep only"),L("Расходовать","Consume"),L("Лечение","Healing"),L("Увеличение параметра","Parameter increase")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var capacityFilter=new ComboBox{Name="ItemLibraryCapacityFilter",ItemsSource=new[]{L("Любая вместимость","Any capacity"),L("С лимитом","Limited"),L("Без лимита","Unlimited")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var usageFilter=new ComboBox{Name="ItemLibraryBindingFilter",ItemsSource=new[]{L("Все ключи","All keys"),L("Есть привязки","Has references"),L("Нет найденных привязок","No detected references")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var shown=Text("");shown.Name="ItemLibraryFilterCount";shown.Opacity=.8;
        var usageByKey=report.Rows.ToDictionary(r=>r.Key,StringComparer.Ordinal);
        string ModeLabel(string value)=>value switch{"consume"=>L("Расход","Consume"),"heal"=>L("Лечение","Healing"),"grant_shared"=>L("Параметр","Parameter"),_=>L("Хранение","Keep")};
        list.ItemTemplate=new FuncDataTemplate<ForgeItemDefinition>((item,_)=>item is null?null:new StackPanel{Spacing=3,Margin=new Thickness(3),Children={
            new TextBlock{Text=item.Name,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=ModeLabel(item.UseMode)+" · "+L("Вместимость: ","Capacity: ")+(item.Capacity?.ToString()??"∞"),FontSize=12,Opacity=.8},
            new TextBlock{Text=item.QuantityKey,FontSize=11,Opacity=.7,TextWrapping=TextWrapping.Wrap}}});
        var create=new Button{Name="ItemLibraryNew",Content=L("+ Предмет","+ Item")};
        var duplicate=new Button{Name="ItemLibraryDuplicate",Content=L("Дублировать","Duplicate")};
        var remove=new Button{Name="ItemLibraryRemove",Content=L("Удалить карточку","Remove definition")};
        ToolTip.SetTip(duplicate,L("Новый UUID и ключ количества; параметры и иконка копируются, количество и графы нет.","New UUID and quantity key; settings and icon are copied, not quantity or graphs."));
        var name=Entry("ItemLibraryName",40);var key=new TextBox{Name="ItemLibraryKey",IsReadOnly=true};
        var keyChoices=new ComboBox{Name="ItemLibraryKeyChoice",HorizontalAlignment=HorizontalAlignment.Stretch};
        var icon=new ComboBox{Name="ItemLibraryIcon",HorizontalAlignment=HorizontalAlignment.Stretch,ItemsSource=assetChoices};
        var iconView=new Image{Name="ItemLibraryIconPreview",Width=76,Height=76,Stretch=Stretch.Uniform};
        var iconSurface=new Border{Child=iconView,Width=92,Height=92,Background=Brush.Parse("#171E28"),CornerRadius=new CornerRadius(5),HorizontalAlignment=HorizontalAlignment.Left};
        bool closed=false;long revision=0;InventorySlotIconReview? decoded=null;var iconGate=new SemaphoreSlim(1);
        async void RefreshIcon()
        {
            long request=++revision;iconView.Source=null;decoded?.Dispose();decoded=null;
            if(icon.SelectedItem is not IconChoice choice)return;
            await iconGate.WaitAsync();
            try
            {
                if(closed||request!=revision)return;
                var review=await InventorySlotIconReview.ReadAsync(Path.GetDirectoryName(project.ProjectFilePath)!,choice.Path);
                if(closed||request!=revision){review?.Dispose();return;}
                decoded=review;iconView.Source=review?.Preview;
            }
            finally{iconGate.Release();}
        }
        Closed+=(_,_)=>{closed=true;revision++;iconView.Source=null;decoded?.Dispose();decoded=null;};
        var add=Entry("ItemLibraryPickup",3);var capacity=Entry("ItemLibraryCapacity",7);
        var mode=new ComboBox{Name="ItemLibraryUse",ItemsSource=new[]{L("Только хранить","Keep only"),L("Расходовать","Consume"),L("Восстановить здоровье","Restore health"),InventorySlotEffectText.Mode},HorizontalAlignment=HorizontalAlignment.Stretch};
        var cost=Entry("ItemLibraryCost",7);var heal=Entry("ItemLibraryHealing",3);
        var target=new ComboBox{Name="ItemLibraryEffectKey",HorizontalAlignment=HorizontalAlignment.Stretch};
        var increase=Entry("ItemLibraryEffectAmount",7);
        var sharedFields=new StackPanel{Spacing=5,Children={Field(InventorySlotEffectText.Key,target),
            Field(InventorySlotEffectText.Amount,increase)},IsVisible=false};
        var set=new Button{Name="ItemLibrarySet",Content=L("Применить карточку","Apply definition")};set.Classes.Add("primary");
        var save=new Button{Name="ItemLibrarySave",Content=EditorLocalization.Get("ButtonSave")};save.Classes.Add("primary");
        var cancel=new Button{Name="ItemLibraryCancel",Content=EditorLocalization.Get("Cancel"),IsCancel=true};
        var status=Text("");status.Name="ItemLibraryStatus";status.Foreground=Brushes.Gold;
        var references=Text("");references.Name="ItemLibraryReferences";
        var notice=Text(L("Одна карточка задаёт имя, иконку, подбор и расход. Выбирайте её в настройках подбора и инвентаря. Ключ количества постоянен и используется в сохранениях; уже созданные графы не переписываются автоматически.",
            "One definition sets name, icon, pickup and use. Select it in pickup and inventory authoring. Its quantity key stays stable in saves; existing graphs are not rewritten automatically."));
        static Grid Pair(Control left,Control right,string columns="*,*")
        {var g=new Grid{ColumnDefinitions=new(columns),ColumnSpacing=8};g.Children.Add(left);Grid.SetColumn(right,1);g.Children.Add(right);return g;}
        var keyChoiceField=Field(L("Привязать прежний ключ или создать новый","Link an existing key or create a new one"),keyChoices);
        var fields=new StackPanel{Spacing=8,Children={notice,Field(L("Название предмета","Item name"),name),keyChoiceField,
            Field(L("Постоянный ключ количества","Stable quantity key"),key),references,
            Pair(Field(L("Иконка из ресурсов","Icon from assets"),icon),iconSurface,"*,92"),
            Pair(Field(L("Количество при подборе","Pickup amount"),add),Field(L("Вместимость (0 — без ограничения)","Capacity (0 — unlimited)"),capacity)),
            Field(L("При использовании","On use"),mode),
            Pair(Field(L("Расход за действие","Cost per use"),cost),Field(L("Лечение","Healing"),heal)),sharedFields}};
        var nav=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=6};
        nav.Children.Add(new StackPanel{Spacing=5,Children={search,useFilter,capacityFilter,usageFilter,shown}});Grid.SetRow(list,1);nav.Children.Add(list);
        var navButtons=new WrapPanel{Children={create,duplicate,remove}};Grid.SetRow(navButtons,2);nav.Children.Add(navButtons);
        var grid=new Grid{Margin=new Thickness(10),ColumnDefinitions=new("300,6,*"),RowDefinitions=new("*,Auto"),ColumnSpacing=6,RowSpacing=8};
        grid.ColumnDefinitions[0].MinWidth=180;grid.ColumnDefinitions[2].MinWidth=335;
        grid.Children.Add(StudioDialog.Section(L("Предметы проекта","Project items"),nav));
        StudioDialog.Divider(grid,1,0,"ItemLibraryDivider");
        var right=StudioDialog.Section(L("Настройка предмета","Item settings"),new ScrollViewer{Content=fields});Grid.SetColumn(right,2);grid.Children.Add(right);
        var revert=new Button{Name="ItemLibraryDiscardCard",Content=L("Отменить правку карточки","Discard definition edit")};
        var footer=new StackPanel{Spacing=6,Children={status,new DockPanel{LastChildFill=true,Children={
            new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={set,revert}},
            new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,save}}}}}};
        DockPanel.SetDock(((DockPanel)footer.Children[1]).Children[0],Dock.Left);
        Grid.SetRow(footer,1);Grid.SetColumnSpan(footer,3);grid.Children.Add(footer);Content=grid;
        bool loading=false,pending=false;Guid editingId=Guid.NewGuid();ForgeItemDefinition? editing=null;
        // A new card can be started by choosing its icon, quantity or action before typing a name.
        // Track the whole raw form so filters and navigation cannot discard a partially entered card.
        (string? Name,string? Key,string? Icon,string? Pickup,string? Capacity,int Mode,string? Cost,string? Heal,string? Target,string? Increase) Form()=>
            (name.Text,key.Text,(icon.SelectedItem as IconChoice)?.Path,add.Text,capacity.Text,mode.SelectedIndex,cost.Text,heal.Text,
                (target.SelectedItem as KeyChoice)?.Value,increase.Text);
        var pristine=Form();
        ForgeItemDefinition? Read()
        {
            string? modeValue=mode.SelectedIndex switch{0=>"none",1=>"consume",2=>"heal",3=>"grant_shared",_=>null};
            if(modeValue is null||icon.SelectedItem is not IconChoice selected||Int(capacity)<0)return null;
            var row=new ForgeItemDefinition(editingId,name.Text?.Trim()??"",key.Text??"",selected.Path,Int(add),
                Int(capacity)==0?null:Int(capacity),modeValue,modeValue=="none"?0:Int(cost),modeValue=="heal"?Int(heal):0,modeValue=="grant_shared"?(target.SelectedItem as KeyChoice)?.Value:null,
                modeValue=="grant_shared"?Int(increase):0);
            return row.Valid&&!draft.Any(item=>item.Id!=editingId&&(item.QuantityKey==row.QuantityKey||item.EffectKey==row.QuantityKey||item.QuantityKey==row.EffectKey))&&
                (editing is not null||draft.Count<ProjectItems.Maximum)?row:null;
        }
        void Review(bool edit=true)
        {
            if(loading)return;
            var value=Read();if(edit)pending=editing is null?Form()!=pristine:value!=editing;
            cost.IsEnabled=mode.SelectedIndex>0;heal.IsEnabled=mode.SelectedIndex==2;sharedFields.IsVisible=mode.SelectedIndex==3;
            set.IsEnabled=value is not null&&(editing is null||value!=editing);revert.IsEnabled=pending;
            // Save is the user's explicit commit. A valid current card doesn't require a redundant Apply click.
            save.IsEnabled=!pending||value is not null;create.IsEnabled=!pending&&draft.Count<ProjectItems.Maximum;
            bool hidden=editing is not null&&list.SelectedItem is not ForgeItemDefinition;
            remove.IsEnabled=editing is not null&&!pending&&!hidden;duplicate.IsEnabled=remove.IsEnabled&&draft.Count<ProjectItems.Maximum;
            list.IsEnabled=!pending;search.IsEnabled=!pending;useFilter.IsEnabled=capacityFilter.IsEnabled=usageFilter.IsEnabled=!pending;
            var usage=report.Rows.FirstOrDefault(r=>r.Key==key.Text);
            references.Text=L("Сцен с привязками: ","Scenes using key: ")+(usage?.References.Length??0)+
                " · "+L("Начальный запас: ","Initial stock: ")+(usage?.InitialValue??0);
            status.Text=pending?(value is null?EditorLocalization.Get("ProjectItemsInvalid"):L("Сохраните библиотеку или примените карточку для выбора другого предмета.","Save the library, or apply the definition to select another item.")):
                hidden?L("Выбранный предмет скрыт фильтрами: ","Selected item is hidden by the filters: ")+editing!.Name:
                draft.Count+" / "+ProjectItems.Maximum+" · "+L("Количество сохраняется по постоянному ключу.","Quantity is saved under the stable key.");
        }
        void Load(ForgeItemDefinition? item)
        {
            loading=true;editing=item;editingId=item?.Id??Guid.NewGuid();
            name.Text=item?.Name??"";
            var choices=new[]{new KeyChoice(ProjectItems.NewKey(editingId),L("Новый постоянный ключ","New stable key"))}
                .Concat(report.Rows.Where(r=>CollectibleScriptSettings.IsCounterKey(r.Key)&&
                    !draft.Any(d=>d.Id!=editingId&&(d.QuantityKey==r.Key||d.EffectKey==r.Key))).Select(r=>new KeyChoice(r.Key,r.Caption))).ToList();
            if(item is not null&&!choices.Any(c=>c.Value==item.QuantityKey))choices.Add(new(item.QuantityKey,item.QuantityKey));
            keyChoices.ItemsSource=choices.ToArray();keyChoices.SelectedItem=choices.First(c=>c.Value==(item?.QuantityKey??ProjectItems.NewKey(editingId)));
            keyChoices.IsEnabled=item is null;keyChoiceField.IsVisible=item is null;key.Text=item?.QuantityKey??ProjectItems.NewKey(editingId);
            icon.SelectedItem=item is null?assetChoices.FirstOrDefault():assetChoices.FirstOrDefault(i=>i.Path==item.Icon);
            add.Text=(item?.PickupAmount??1).ToString(CultureInfo.InvariantCulture);capacity.Text=(item?.Capacity??0).ToString(CultureInfo.InvariantCulture);
            var targets=report.Rows.Where(r=>CollectibleScriptSettings.IsCounterKey(r.Key)&&r.ItemName is null&&
                !draft.Any(d=>d.QuantityKey==r.Key)).Select(r=>new KeyChoice(r.Key,r.Caption)).ToList();
            if(item?.EffectKey is string saved&&!targets.Any(c=>c.Value==saved))targets.Add(new(saved,saved+" · "+L("прежний ключ","previous key")));
            target.ItemsSource=targets.ToArray();target.SelectedItem=item?.EffectKey is string existing?targets.FirstOrDefault(c=>c.Value==existing):targets.FirstOrDefault();
            increase.Text=(item?.EffectAmount??1).ToString(CultureInfo.InvariantCulture);
            mode.SelectedIndex=item?.UseMode switch{"consume"=>1,"heal"=>2,"grant_shared"=>3,_=>0};cost.Text=(item?.Cost??1).ToString(CultureInfo.InvariantCulture);
            heal.Text=(item?.Healing??25).ToString(CultureInfo.InvariantCulture);
            pristine=Form();loading=false;pending=false;Review(false);
        }
        void Refresh(Guid? selected)
        {
            loading=true;string q=search.Text?.Trim()??"";
            bool Match(ForgeItemDefinition item)
            {
                bool used=usageByKey.TryGetValue(item.QuantityKey,out var usage)&&usage.References.Length>0;
                bool action=useFilter.SelectedIndex switch{1=>item.UseMode=="none",2=>item.UseMode=="consume",3=>item.UseMode=="heal",4=>item.UseMode=="grant_shared",_=>true};
                bool cap=capacityFilter.SelectedIndex switch{1=>item.Capacity.HasValue,2=>!item.Capacity.HasValue,_=>true};
                bool bindings=usageFilter.SelectedIndex switch{1=>used,2=>!used,_=>true};
                return action&&cap&&bindings&&(q.Length==0||item.Name.Contains(q,StringComparison.CurrentCultureIgnoreCase)||
                    item.QuantityKey.Contains(q,StringComparison.OrdinalIgnoreCase)||item.Id.ToString("N").Contains(q,StringComparison.OrdinalIgnoreCase)||
                    item.Id.ToString("D").Contains(q,StringComparison.OrdinalIgnoreCase)||item.Icon.Contains(q,StringComparison.OrdinalIgnoreCase));
            }
            var visible=draft.Where(Match).OrderBy(r=>r.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(r=>r.Id).ToArray();
            shown.Text=visible.Length+" / "+draft.Count+(report.Incomplete?" · "+L("Привязки проверены не полностью","Reference scan incomplete"):"");
            list.ItemsSource=visible;list.SelectedItem=visible.FirstOrDefault(i=>i.Id==selected);loading=false;
            // Keep the already chosen card in the editor even when a temporary filter hides its row.
            Load(selected.HasValue?draft.FirstOrDefault(i=>i.Id==selected):null);
        }
        // Discard only the uncommitted form; the explicit catalogue save is independent.
        revert.Click+=(_,_)=>Load(editing);
        list.SelectionChanged+=(_,_)=>{if(!loading&&!pending)Load(list.SelectedItem as ForgeItemDefinition);};
        search.PropertyChanged+=(_,args)=>{if(args.Property==TextBox.TextProperty&&!loading&&!pending)Refresh(editing?.Id);};
        foreach(var filter in new[]{useFilter,capacityFilter,usageFilter})
            filter.SelectionChanged+=(_,_)=>{if(!loading&&!pending)Refresh(editing?.Id);};
        void Reveal(Guid id)
        {
            loading=true;search.Text="";useFilter.SelectedIndex=capacityFilter.SelectedIndex=usageFilter.SelectedIndex=0;loading=false;Refresh(id);
        }
        duplicate.Click+=(_,_)=>{
            if(!duplicate.IsEnabled||editing is not {} item||pending)return;
            var copy=ProjectItems.CopyDefinition(item,draft,report.Rows.Select(r=>r.Key));
            draft.Add(copy);Reveal(copy.Id);name.Focus();
            status.Text=L("Создана отдельная карточка в черновике. Ключ новый, запас не перенесён; сохраните библиотеку.","Created a separate draft definition. New key, no quantity copied; save the library.");
        };
        create.Click+=(_,_)=>{if(!create.IsEnabled)return;loading=true;list.SelectedItem=null;loading=false;Load(null);name.Focus();};
        keyChoices.SelectionChanged+=(_,_)=>{if(!loading&&editing is null&&keyChoices.SelectedItem is KeyChoice choice){key.Text=choice.Value;Review();}};
        foreach(var f in new[]{name,add,capacity,cost,heal,increase})f.PropertyChanged+=(_,args)=>{if(args.Property==TextBox.TextProperty)Review();};
        icon.SelectionChanged+=(_,_)=>{Review();RefreshIcon();};mode.SelectionChanged+=(_,_)=>Review();target.SelectionChanged+=(_,_)=>Review();
        void Commit(ForgeItemDefinition row)
        {
            int ix=draft.FindIndex(i=>i.Id==row.Id);
            if(ix<0)draft.Add(row);else draft[ix]=row;
        }
        set.Click+=(_,_)=>{if(!set.IsEnabled||Read() is not {} row)return;Commit(row);
            pending=false;Reveal(row.Id);};
        remove.Click+=(_,_)=>{if(!remove.IsEnabled||editing is not {} item||pending)return;draft.Remove(item);Refresh(null);
            status.Text=L("Убрана только карточка. Количество, графы и сохранения остались прежними.","Only the definition was removed. Quantity, graphs and saves remain unchanged.");};
        save.Click+=(_,_)=>{
            if(!save.IsEnabled)return;
            if(pending)
            {
                if(Read() is not {} row)return;
                Commit(row);
            }
            var rows=draft.ToArray();ProjectItems.Validate(rows);Close(rows);
        };
        cancel.Click+=(_,_)=>Close(null);Refresh(original.FirstOrDefault()?.Id);
    }
}

public partial class MainWindow
{
    /// <summary>Open named items from project settings, without changing the current scene or its unsaved draft.</summary>
    private async void OnProjectItemsClick(object? sender,RoutedEventArgs args)
    {
        if(!CanOpenSessionDefaults()||_currentProject is not {} project||_currentScene is not {} scene)return;
        bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene);
        _switching=true;
        try
        {
            var graph=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
            var report=await ProjectService.ReadProjectSharedKeysAsync(project,scene,graph?.Document,catalog);
            string root=Path.GetDirectoryName(project.ProjectFilePath)!;
            var icons=ProjectResourceCatalog.Scan(root).Entries.Where(e=>e.Kind==ProjectResourceKind.Sprite).Select(e=>e.RelativePath).ToArray();
            if(!Current())return;
            var rows=await new ProjectItemsWindow(project,report,icons).ShowDialog<ForgeItemDefinition[]?>(this);
            if(rows is null||!Current())return;
            var updated=await ProjectService.UpdateItemsAsync(project,rows);
            if(Current()){_currentProject=updated;SetStatus(EditorLocalization.Get("ProjectItemsSaved"));}
        }
        catch(Exception error){if(Current())ReportError(EditorLocalization.Get("ProjectItemsTitle"),error);}
        finally{_switching=false;}
    }
}
