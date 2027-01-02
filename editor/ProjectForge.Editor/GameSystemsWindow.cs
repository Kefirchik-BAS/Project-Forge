using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>One read-only entry point to existing authoring workflows; the window never creates scene data itself.</summary>
internal sealed class GameSystemsWindow : Window
{
    internal enum SystemKind { Player, Items, Defaults, Inventory, Dialogue, Shop, Loot, Breakable, Gear, Progression, Quest, Day, Weather, Hud, Graph, Run, Export, DialogueLibrary, Npc, NpcContact, NpcRelationship, QuestEdit, NpcHealth, QuestJournal, SharedLoadout, PlayerObjectAction, PlayerObjectActionEdit, Storage, CraftStation, SceneSignals, Objects, TriggerZone, Checkpoint, LevelMap, SharedSwitch, ProgressZone, TimedActivation, LockedPortal, ChoicePortal, CompositeGate, RepeatableExchange, Controls, Briefing, Ending }
    internal sealed record Target(Guid? Entity,string Label,string Detail,bool Available,Guid? Node=null,bool OpenHud=false,string? QuestScreen=null,bool ExistingWizard=false,Guid? ActionEntry=null,SystemKind? Prerequisite=null,bool LocateOnly=false,GuidedWorldEditRoute? WorldEdit=null,SceneSignalInput? SignalInput=null,bool RunFromStartup=false)
    {
        public override string ToString()=>Label;
    }
    internal sealed record SystemRow(SystemKind Kind,string Group,string Title,string Summary,Target[] Targets);
    internal sealed record Choice(SystemKind Kind,Target Target,bool Locate=false);
    private sealed record Category(string? Key,string Caption,SystemKind[]? Path=null,Guid? Entity=null){public override string ToString()=>Caption;}
    private sealed record StatusChoice(GameSystemDiscovery.FilterState Value,string Caption){public override string ToString()=>Caption;}

    internal GameSystemsWindow(string sceneName,string overview,SystemRow[] rows,Guid? selected,bool objectMode=false)
    {
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        Name="GameSystemsWindow"; Title=L("Игровые системы","Game systems")+" · "+sceneName;
        Width=940;Height=690;MinWidth=740;MinHeight=500;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid{Margin=new Thickness(14),RowDefinitions=new("Auto,Auto,*,Auto"),ColumnDefinitions=new("310,*"),RowSpacing=10,ColumnSpacing=12};
        var heading=new StackPanel{Spacing=5,Children={
            new TextBlock{Text=L("Создавайте игровые системы, а не отдельные узлы","Create game systems, not individual nodes"),FontSize=19,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Name="GameSystemsOverview",Text=overview,Foreground=Brush.Parse("#B4C1D3"),TextWrapping=TextWrapping.Wrap}}};
        Grid.SetColumnSpan(heading,2);root.Children.Add(heading);
        ListBoxItem RowItem(SystemRow row)
        {
            bool available=row.Targets.Any(t=>t.Available),linked=row.Targets.Any(GameSystemDiscovery.Linked);
            string state=row.Targets.Any(t=>(t.ExistingWizard||t.LocateOnly)&&t.Available)?L("настроено","configured"):linked?L("есть связи","linked"):available?L("доступно","available"):L("нужна настройка","needs setup");
            var stateColor=Brush.Parse(linked?"#91D4A8":available?"#B4C1D3":"#FFC070");
            return new ListBoxItem{Tag=row,Content=new StackPanel{Spacing=2,Children={
                new TextBlock{Text=row.Title,FontWeight=FontWeight.SemiBold},
                new TextBlock{Text=row.Group+" · "+state,FontSize=11,Foreground=stateColor,TextWrapping=TextWrapping.Wrap}}}};
        }
        var search=new TextBox{Name="GameSystemsSearch",PlaceholderText=L("Что хотите создать? Например: крафт, квест, разговор","What do you want to make? E.g. crafting, quest, dialogue"),MaxLength=120};
        // Workflows are navigation through existing tools, not templates or automatic project changes.
        var paths=new[]{
            new Category(null,L("Путь: первая игра","Path: first game"),[SystemKind.Player,SystemKind.Objects,SystemKind.TriggerZone,SystemKind.Items,SystemKind.Defaults,SystemKind.Npc,SystemKind.Dialogue,SystemKind.Inventory,SystemKind.Quest,SystemKind.Checkpoint,SystemKind.LevelMap,SystemKind.LockedPortal,SystemKind.Hud,SystemKind.Controls,SystemKind.Briefing,SystemKind.Ending,SystemKind.Run,SystemKind.Export]),
            new Category(null,L("Путь: предметы и экономика","Path: items and economy"),[SystemKind.Items,SystemKind.Defaults,SystemKind.Inventory,SystemKind.Gear,SystemKind.Storage,SystemKind.CraftStation,SystemKind.Shop,SystemKind.Loot,SystemKind.SharedLoadout]),
            new Category(null,L("Путь: диалоги и задания","Path: dialogues and quests"),[SystemKind.Npc,SystemKind.NpcRelationship,SystemKind.Dialogue,SystemKind.DialogueLibrary,SystemKind.Quest,SystemKind.QuestEdit,SystemKind.QuestJournal,SystemKind.Run]),
            new Category(null,L("Путь: интерактивный мир","Path: interactive world"),[SystemKind.Objects,SystemKind.TriggerZone,SystemKind.Npc,SystemKind.NpcHealth,SystemKind.NpcContact,SystemKind.SceneSignals,SystemKind.SharedSwitch,SystemKind.ProgressZone,SystemKind.TimedActivation,SystemKind.CompositeGate,SystemKind.ChoicePortal,SystemKind.Breakable,SystemKind.PlayerObjectAction,SystemKind.Loot,SystemKind.Day,SystemKind.Weather,SystemKind.Run])
        };
        var categories=rows.Select(r=>r.Group).Distinct().Select(g=>new Category(g,g)).Prepend(new Category(null,L("Все разделы","All categories"))).ToList();
        if(selected is Guid id)
        {
            string label=rows.SelectMany(r=>r.Targets).FirstOrDefault(t=>t.Entity==id)?.Label??id.ToString("N")[..8];
            categories.Insert(1,new Category(null,L("Объект: ","Object: ")+label,Entity:id));
        }
        categories.AddRange(paths);
        int initialGroup=objectMode&&categories.Count>1&&categories[1].Entity.HasValue?1:0;
        var group=new ComboBox{Name="GameSystemsGroup",ItemsSource=categories.ToArray(),SelectedIndex=initialGroup,MaxDropDownHeight=420,HorizontalAlignment=HorizontalAlignment.Stretch};
        var state=new ComboBox{Name="GameSystemsState",ItemsSource=new[]{
            new StatusChoice(GameSystemDiscovery.FilterState.All,L("Все состояния","All states")),
            new StatusChoice(GameSystemDiscovery.FilterState.Available,L("Можно открыть","Can open")),
            new StatusChoice(GameSystemDiscovery.FilterState.Linked,L("Есть связи","Linked")),
            new StatusChoice(GameSystemDiscovery.FilterState.Blocked,L("Требуется настройка","Needs setup"))},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var clear=new Button{Name="GameSystemsClear",Content=L("Сброс","Reset")};
        var filter=new Grid{ColumnDefinitions=new("2*,*,*,Auto"),ColumnSpacing=7,Children={search}};
        Grid.SetColumn(group,1);filter.Children.Add(group);Grid.SetColumn(state,2);filter.Children.Add(state);Grid.SetColumn(clear,3);filter.Children.Add(clear);
        Grid.SetColumnSpan(filter,2);Grid.SetRow(filter,1);root.Children.Add(filter);
        var list=new ListBox{Name="GameSystemsRows",ItemsSource=rows.Select(RowItem).ToArray()};
        var count=new TextBlock{Name="GameSystemsResults",Foreground=Brush.Parse("#B4C1D3")};
        var left=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=5,Children={count}};Grid.SetRow(list,1);left.Children.Add(list);
        Grid.SetRow(left,2);root.Children.Add(left);
        var title=new TextBlock{FontSize=19,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
        var summary=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#B4C1D3")};
        var pickerLabel=new TextBlock{Text=L("Объект сцены","Scene object"),Foreground=Brush.Parse("#B4C1D3")};
        var picker=new ComboBox{Name="GameSystemsTarget",HorizontalAlignment=HorizontalAlignment.Stretch,MaxDropDownHeight=300};
        var detail=new TextBlock{Name="GameSystemsDetail",TextWrapping=TextWrapping.Wrap,FontSize=14};
        var prerequisite=new Button{Name="GameSystemsPrerequisite",HorizontalAlignment=HorizontalAlignment.Left,IsVisible=false};
        var locate=new Button{Name="GameSystemsLocate",Content=L("Найти объект на сцене","Locate object in scene"),HorizontalAlignment=HorizontalAlignment.Left,IsVisible=false};
        var hint=new TextBlock{Text=L("Мастера используют текущий проект. Изменения вступят в силу только после подтверждения в соответствующем инструменте.",
            "Wizards use the current project. Changes take effect only after confirmation in the relevant tool."),TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#B4C1D3")};
        var body=new StackPanel{Spacing=12,Children={title,summary,pickerLabel,picker,
            new Border{Background=Brush.Parse("#202A37"),Padding=new Thickness(12),CornerRadius=new CornerRadius(5),Child=detail},prerequisite,locate,hint}};
        var panel=new ScrollViewer{Content=body};Grid.SetRow(panel,2);Grid.SetColumn(panel,1);root.Children.Add(panel);
        var open=new Button{Name="GameSystemsOpen",Content=L("Открыть мастер","Open wizard"),MinWidth=125};open.Classes.Add("primary");
        var close=new Button{Content=L("Закрыть","Close")};close.Click+=(_,_)=>Close();
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={close,open}};
        Grid.SetRow(footer,3);Grid.SetColumnSpan(footer,2);root.Children.Add(footer);Content=root;
        SystemRow? Row()=> (list.SelectedItem as ListBoxItem)?.Tag as SystemRow;
        Target? CurrentTarget()=>picker.SelectedItem as Target;
        void UpdateTarget()
        {
            var t=CurrentTarget();detail.Text=t?.Detail??L("Нет подходящих объектов. Сначала создайте объект или игрока.","No eligible objects. Create an object or player first.");
            detail.Foreground=Brush.Parse(t?.Available==true?"#D9E3F1":"#FFC070");
            open.IsEnabled=t?.Available==true;
            locate.IsVisible=t?.Entity.HasValue==true&&t.LocateOnly==false;
            var next=t is {Available:false,Prerequisite: {} kind}?rows.FirstOrDefault(r=>r.Kind==kind):null;
            // Do not offer a dead end: the destination must itself be usable or lead to another explicit setup step.
            prerequisite.IsVisible=next is not null&&next.Kind!=Row()?.Kind&&next.Targets.Any(x=>x.Available||x.Prerequisite.HasValue);
            prerequisite.Content=next is not null?L("Сначала: ","First: ")+next.Title:"";
            open.Content=t?.LocateOnly==true?L("Выбрать на сцене","Select in scene"):t?.Node is not null?L("Открыть связанный узел","Open linked node"):
                t?.OpenHud==true?L("Открыть HUD","Open HUD"):t?.QuestScreen is not null?L("Настроить задание","Edit quest"):t?.ExistingWizard==true?L("Редактировать","Edit"):
                Row()?.Kind==SystemKind.Run?L("Запустить","Play"):L("Открыть","Open");
        }
        void UpdateRow(Target? retain=null)
        {
            if(Row() is not {} row)
            {
                title.Text=L("Ничего не найдено","No matches");summary.Text=L("Попробуйте другое название механики или сбросьте фильтры.","Try another mechanic name or reset the filters.");
                picker.ItemsSource=Array.Empty<Target>();pickerLabel.IsVisible=picker.IsVisible=false;UpdateTarget();
                detail.Text=L("Для выбранных условий нет доступных систем. Измените фильтр или сбросьте его.","No systems match these filters. Change or reset the filters.");return;
            }
            title.Text=row.Title;summary.Text=row.Summary;
            pickerLabel.Text=row.Kind==SystemKind.QuestEdit?L("Задание","Quest"):row.Kind==SystemKind.PlayerObjectActionEdit?L("Действие","Action"):row.Kind==SystemKind.Inventory?L("Панель инвентаря","Inventory panel"):row.Kind==SystemKind.Run?L("Откуда запустить","Launch from"):L("Объект сцены","Scene object");
            picker.ItemsSource=row.Targets;pickerLabel.IsVisible=picker.IsVisible=row.Targets.Length>1||row.Targets.Any(t=>t.Entity.HasValue);
            picker.SelectedItem=row.Targets.FirstOrDefault(t=>ReferenceEquals(t,retain))??row.Targets.FirstOrDefault(t=>selected.HasValue&&t.Entity==selected&&t.Available)??row.Targets.FirstOrDefault(t=>selected.HasValue&&t.Entity==selected)??row.Targets.FirstOrDefault(t=>t.Available)??row.Targets.FirstOrDefault();
            UpdateTarget();
        }
        void Choose()
        {
            if(Row() is {} row&&CurrentTarget() is {Available:true} target)Close(new Choice(row.Kind,target,target.LocateOnly));
        }
        bool filtering=false;
        void ApplyFilters(bool reset=false,bool widenScope=false)
        {
            if(filtering)return;
            var prior=Row()?.Kind;var target=CurrentTarget();filtering=true;
            try
            {
                // Reset returns to the context the user opened, rather than silently switching a selected object.
                if(reset){search.Text="";group.SelectedIndex=widenScope?0:initialGroup;state.SelectedIndex=0;}
                var category=group.SelectedItem as Category;
                var results=GameSystemDiscovery.Filter(rows,search.Text??"",category?.Key,
                    (state.SelectedItem as StatusChoice)?.Value??GameSystemDiscovery.FilterState.All,category?.Path,category?.Entity);
                count.Text=category?.Path is {} path?
                    L("Предлагаемых шагов: ","Suggested steps: ")+results.Length+" / "+path.Length:
                    L("Найдено систем: ","Systems found: ")+results.Length+" / "+rows.Length;
                var displayed=results.Select(r=>category?.Path is {} order?
                    RowItem(r with{Title=(Array.IndexOf(order,r.Kind)+1)+". "+r.Title}):RowItem(r)).ToArray();list.ItemsSource=displayed;
                int index=Array.FindIndex(results,r=>r.Kind==prior);
                if(index<0)index=Array.FindIndex(results,r=>r.Targets.Any(t=>t.Available));
                list.SelectedIndex=index>=0?index:results.Length>0?0:-1;
                UpdateRow(Row()?.Kind==prior?target:null);
            }
            finally{filtering=false;}
        }
        list.SelectionChanged+=(_,_)=>{if(!filtering)UpdateRow();};
        picker.SelectionChanged+=(_,_)=>UpdateTarget();open.Click+=(_,_)=>Choose();
        search.TextChanged+=(_,_)=>ApplyFilters();group.SelectionChanged+=(_,_)=>ApplyFilters();state.SelectionChanged+=(_,_)=>ApplyFilters();
        clear.Click+=(_,_)=>ApplyFilters(true);
        prerequisite.Click+=(_,_)=>{
            if(CurrentTarget() is not {Available:false,Prerequisite: {} kind})return;
            // Opening an explicit prerequisite may legitimately require another object or project-wide tool.
            ApplyFilters(true,true);
            var option=list.Items.OfType<ListBoxItem>().FirstOrDefault(i=>i.Tag is SystemRow r&&r.Kind==kind);
            if(option is null)return;
            list.SelectedItem=option;list.ScrollIntoView(option);
        };
        locate.Click+=(_,_)=>{
            if(Row() is {} row&&CurrentTarget() is {Entity: {}} t)Close(new Choice(row.Kind,t,true));
        };
        KeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){e.Handled=true;Close();}
            else if(e.Key==Key.F&&e.KeyModifiers.HasFlag(KeyModifiers.Control)){e.Handled=true;search.Focus();search.SelectAll();}
        };
        // Suggest the missing player first; do not mutate a project merely by opening the dashboard.
        int first=Array.FindIndex(rows,r=>r.Kind==SystemKind.Player&&r.Targets.Any(t=>t.Available&&!t.LocateOnly));
        list.SelectedIndex=first>=0?first:Math.Max(0,Array.FindIndex(rows,r=>r.Kind==SystemKind.Items));
        count.Text=L("Найдено систем: ","Systems found: ")+rows.Length+" / "+rows.Length;
        UpdateRow();
        if(objectMode)ApplyFilters();
    }
}
