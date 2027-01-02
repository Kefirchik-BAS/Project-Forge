using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Choose existing verified panels, then review the actual keys and contents before creating local HUD/graph drafts.</summary>
internal sealed class SharedLoadoutWindow : Window
{
    private sealed record Choice<T>(T? Value,string Label) where T:class { public override string ToString()=>Label; }
    internal SharedLoadoutWindow(SharedInventorySet[] inventories,SharedGearSet[] gear,string[] availableKeys,
        Action<SharedLoadoutChoice> prepare)
    {
        static string L(string ru,string en)=>SharedLoadoutAuthoring.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control control)=>new(){Spacing=4,Children={Text(title),control}};
        Name="SharedLoadoutWindow";Title=L("Инвентарь и экипировка из другой сцены","Inventory and equipment from another scene");
        Width=880;Height=590;MinWidth=650;MinHeight=450;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var inv=new ComboBox{Name="SharedLoadoutInventory",HorizontalAlignment=HorizontalAlignment.Stretch,ItemsSource=new[]{new Choice<SharedInventorySet>(null,L("Не добавлять","Do not add"))}
            .Concat(inventories.Select(x=>new Choice<SharedInventorySet>(x,x.ToString()))).ToArray(),SelectedIndex=0};
        var eq=new ComboBox{Name="SharedLoadoutGear",HorizontalAlignment=HorizontalAlignment.Stretch,ItemsSource=new[]{new Choice<SharedGearSet>(null,L("Не добавлять","Do not add"))}
            .Concat(gear.Select(x=>new Choice<SharedGearSet>(x,x.ToString()))).ToArray(),SelectedIndex=0};
        var ik=new ComboBox{Name="SharedLoadoutInventoryKey",ItemsSource=availableKeys,HorizontalAlignment=HorizontalAlignment.Stretch};
        var gk=new ComboBox{Name="SharedLoadoutGearKey",ItemsSource=availableKeys,HorizontalAlignment=HorizontalAlignment.Stretch};
        var invSummary=Text("");var gearSummary=Text("");var status=Text("");status.Name="SharedLoadoutStatus";
        var invCard=StudioAssetCatalog.Surface(new StackPanel{Spacing=8,Children={Field(L("Инвентарь","Inventory"),inv),Field(L("Клавиша открытия","Open key"),ik),invSummary}});
        var gearCard=StudioAssetCatalog.Surface(new StackPanel{Spacing=8,Children={Field(L("Экипировка","Equipment"),eq),Field(L("Клавиша открытия","Open key"),gk),gearSummary}});
        var grid=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};grid.Children.Add(invCard);Grid.SetColumn(gearCard,1);grid.Children.Add(gearCard);
        var apply=new Button{Name="SharedLoadoutApply",Content=L("Создать черновик","Create draft")};apply.Classes.Add("primary");
        var cancel=new Button{Name="SharedLoadoutCancel",Content=L("Отмена","Cancel")};
        var head=Text(L("Используйте уже настроенные предметы, эффекты и выбор экипировки. Количество и надетые предметы будут общими для сцен, интерфейс и клавиши локальными. Скопированные параметры скорости и содержимое инвентаря можно настраивать для каждой сцены. Исходная сцена не меняется.",
            "Reuse configured items, effects and equipment selection. Quantities and equipped items are shared across scenes; HUD and input are local. Copied speed modifiers and inventory contents are configurable per scene. The source scene is unchanged."));
        var footer=new StackPanel{Spacing=8,Children={status,new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}}}};
        var dock=new DockPanel{Margin=new Thickness(14),LastChildFill=true};DockPanel.SetDock(head,Dock.Top);dock.Children.Add(head);DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);
        dock.Children.Add(new ScrollViewer{Content=grid,Margin=new Thickness(0,12,0,12)});Content=dock;
        SharedInventorySet? Inventory()=>(inv.SelectedItem as Choice<SharedInventorySet>)?.Value;
        SharedGearSet? Gear()=>(eq.SelectedItem as Choice<SharedGearSet>)?.Value;
        SharedLoadoutChoice Selected()=>new(Inventory(),Inventory() is null?null:ik.SelectedItem as string,Gear(),Gear() is null?null:gk.SelectedItem as string);
        static string? Prefer(string? preferred,string? other,string[] keys)=>keys.Contains(preferred??"")&&preferred!=other?preferred:keys.FirstOrDefault(k=>k!=other);
        void Refresh()
        {
            var selection=Selected();ik.IsEnabled=selection.Inventory is not null;gk.IsEnabled=selection.Gear is not null;
            invSummary.Text=selection.Inventory is {} i?string.Join("\n",i.Settings.Slots.Select(s=>s.Description+"\n"+s.Key)):
                L("Выберите исходную сцену и готовую панель.","Choose a source scene and existing panel.");
            gearSummary.Text=selection.Gear is {} g?g.Settings.SlotKey+"\n"+string.Join("\n",g.Settings.AllOptions.Select(o=>o.Item.Name+" · "+o.Item.QuantityKey+" · "+o.SpeedPercent+"%"+(o.Requirement is {} req?" · "+req.Key+" ≥ "+req.Minimum:"")))+
                (g.Settings.AccessoryKey is string k?"\n"+k:""):
                L("Выберите исходную сцену с готовой экипировкой.","Choose a source scene with existing equipment.");
            bool keysOk=(selection.Inventory is null||selection.InventoryKey is not null)&&(selection.Gear is null||selection.GearKey is not null)&&
                (selection.Inventory is null||selection.Gear is null||selection.InventoryKey!=selection.GearKey);
            apply.IsEnabled=(selection.Inventory is not null||selection.Gear is not null)&&keysOk;
            status.Text=keysOk?L("Проверка совместимости и создание графа выполняются перед сохранением.","Compatibility and graph creation are checked before saving."):L("Выберите разные свободные клавиши.","Choose distinct free keys.");
        }
        inv.SelectionChanged+=(_,_)=>{ik.SelectedItem=Prefer(Inventory()?.Settings.ToggleKey,Gear() is null?null:gk.SelectedItem as string,availableKeys);Refresh();};
        eq.SelectionChanged+=(_,_)=>{gk.SelectedItem=Prefer(Gear()?.Settings.ToggleKey,Inventory() is null?null:ik.SelectedItem as string,availableKeys);Refresh();};
        ik.SelectionChanged+=(_,_)=>Refresh();gk.SelectionChanged+=(_,_)=>Refresh();
        apply.Click+=(_,_)=>{
            var selection=Selected();try{prepare(selection);Close(selection);}
            catch(Exception e)when(e is InvalidOperationException or InvalidDataException or ArgumentException or KeyNotFoundException or GraphDiagnosticException){status.Text=e.Message;}
        };cancel.Click+=(_,_)=>Close(null);Refresh();
    }
}
