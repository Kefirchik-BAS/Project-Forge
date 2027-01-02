using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>One read-only entry point to existing authoring workflows; the window never creates scene data itself.</summary>
internal sealed class GameSystemsWindow : Window
{
    internal enum SystemKind { Player, Items, Defaults, Inventory, Dialogue, Shop, Loot, Breakable, Gear, Progression, Quest, Day, Weather, Hud, Graph, Run, Export, DialogueLibrary, Npc, NpcContact, NpcRelationship, QuestEdit, NpcHealth, QuestJournal, SharedLoadout, PlayerObjectAction, PlayerObjectActionEdit, Storage, CraftStation, SceneSignals }
    internal sealed record Target(Guid? Entity,string Label,string Detail,bool Available,Guid? Node=null,bool OpenHud=false,string? QuestScreen=null,bool ExistingWizard=false,Guid? ActionEntry=null)
    {
        public override string ToString()=>Label;
    }
    internal sealed record SystemRow(SystemKind Kind,string Group,string Title,string Summary,Target[] Targets);
    internal sealed record Choice(SystemKind Kind,Target Target);

    internal GameSystemsWindow(string sceneName,string overview,SystemRow[] rows,Guid? selected)
    {
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        Name="GameSystemsWindow"; Title=L("Игровые системы","Game systems")+" · "+sceneName;
        Width=880;Height=620;MinWidth=650;MinHeight=450;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid{Margin=new Thickness(14),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("300,*"),RowSpacing=10,ColumnSpacing=12};
        var heading=new StackPanel{Spacing=5,Children={
            new TextBlock{Text=L("Создавайте игровые системы, а не отдельные узлы","Create game systems, not individual nodes"),FontSize=19,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Name="GameSystemsOverview",Text=overview,Foreground=Brush.Parse("#B4C1D3"),TextWrapping=TextWrapping.Wrap}}};
        Grid.SetColumnSpan(heading,2);root.Children.Add(heading);
        ListBoxItem RowItem(SystemRow row)
        {
            bool available=row.Targets.Any(t=>t.Available),linked=row.Targets.Any(t=>t.Node is not null||t.OpenHud||t.QuestScreen is not null||t.ExistingWizard);
            string state=row.Targets.Any(t=>t.ExistingWizard&&t.Available)?L("настроено","configured"):linked?L("есть связи","linked"):available?L("доступно","available"):L("нужна настройка","needs setup");
            var stateColor=Brush.Parse(linked?"#91D4A8":available?"#B4C1D3":"#FFC070");
            return new ListBoxItem{Tag=row,Content=new StackPanel{Spacing=2,Children={
                new TextBlock{Text=row.Title,FontWeight=FontWeight.SemiBold},
                new TextBlock{Text=row.Group+" · "+state,FontSize=11,Foreground=stateColor,TextWrapping=TextWrapping.Wrap}}}};
        }
        var list=new ListBox{Name="GameSystemsRows",ItemsSource=rows.Select(RowItem).ToArray()};
        Grid.SetRow(list,1);root.Children.Add(list);
        var title=new TextBlock{FontSize=19,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
        var summary=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#B4C1D3")};
        var pickerLabel=new TextBlock{Text=L("Объект сцены","Scene object"),Foreground=Brush.Parse("#B4C1D3")};
        var picker=new ComboBox{Name="GameSystemsTarget",HorizontalAlignment=HorizontalAlignment.Stretch,MaxDropDownHeight=300};
        var detail=new TextBlock{Name="GameSystemsDetail",TextWrapping=TextWrapping.Wrap,FontSize=14};
        var hint=new TextBlock{Text=L("Мастера используют текущий проект. Изменения вступят в силу только после подтверждения в соответствующем инструменте.",
            "Wizards use the current project. Changes take effect only after confirmation in the relevant tool."),TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#B4C1D3")};
        var body=new StackPanel{Spacing=12,Children={title,summary,pickerLabel,picker,
            new Border{Background=Brush.Parse("#202A37"),Padding=new Thickness(12),CornerRadius=new CornerRadius(5),Child=detail},hint}};
        var panel=new ScrollViewer{Content=body};Grid.SetRow(panel,1);Grid.SetColumn(panel,1);root.Children.Add(panel);
        var open=new Button{Name="GameSystemsOpen",Content=L("Открыть мастер","Open wizard"),MinWidth=125};open.Classes.Add("primary");
        var close=new Button{Content=L("Закрыть","Close")};close.Click+=(_,_)=>Close();
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={close,open}};
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,2);root.Children.Add(footer);Content=root;
        SystemRow? Row()=> (list.SelectedItem as ListBoxItem)?.Tag as SystemRow;
        Target? CurrentTarget()=>picker.SelectedItem as Target;
        void UpdateTarget()
        {
            var t=CurrentTarget();detail.Text=t?.Detail??L("Нет подходящих объектов. Сначала создайте объект или игрока.","No eligible objects. Create an object or player first.");
            detail.Foreground=Brush.Parse(t?.Available==true?"#D9E3F1":"#FFC070");
            open.IsEnabled=t?.Available==true;
            open.Content=t?.Node is not null?L("Открыть связанный узел","Open linked node"):
                t?.OpenHud==true?L("Открыть HUD","Open HUD"):t?.QuestScreen is not null?L("Настроить задание","Edit quest"):t?.ExistingWizard==true?L("Редактировать","Edit"):L("Открыть","Open");
        }
        void UpdateRow()
        {
            if(Row() is not {} row)return;
            title.Text=row.Title;summary.Text=row.Summary;
            pickerLabel.Text=row.Kind==SystemKind.QuestEdit?L("Задание","Quest"):row.Kind==SystemKind.PlayerObjectActionEdit?L("Действие","Action"):L("Объект сцены","Scene object");
            picker.ItemsSource=row.Targets;pickerLabel.IsVisible=picker.IsVisible=row.Targets.Any(t=>t.Entity.HasValue);
            picker.SelectedItem=row.Targets.FirstOrDefault(t=>selected.HasValue&&t.Entity==selected)??row.Targets.FirstOrDefault(t=>t.Available)??row.Targets.FirstOrDefault();
            UpdateTarget();
        }
        void Choose()
        {
            if(Row() is {} row&&CurrentTarget() is {Available:true} target)Close(new Choice(row.Kind,target));
        }
        list.SelectionChanged+=(_,_)=>UpdateRow();picker.SelectionChanged+=(_,_)=>UpdateTarget();open.Click+=(_,_)=>Choose();
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close();}};
        // The first missing prerequisite is a useful starting point, not an automatic mutation.
        int first=Array.FindIndex(rows,r=>r.Kind==SystemKind.Player&&r.Targets.Any(t=>t.Available));
        list.SelectedIndex=first>=0?first:Math.Max(0,Array.FindIndex(rows,r=>r.Kind==SystemKind.Items));
        UpdateRow();
    }
}
