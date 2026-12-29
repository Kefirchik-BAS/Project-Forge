using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Explicit item selection; preview changes to future rewards, not historic inventory.</summary>
internal sealed class CollectibleEditWindow:Window
{
    private sealed record Choice(CollectibleEditShape Shape,string Label){public override string ToString()=>Label;}

    internal CollectibleEditWindow(ForgeSceneManifest scene,CollectibleEditShape[] shapes)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("ScriptCollectibleEditTitle");Width=850;Height=690;MinWidth=500;MinHeight=420;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var choices=shapes.Select(s=>new Choice(s,PortalRepairWindow.Destination.Safe(scene.Entities.Single(e=>e.Id==s.Trigger).Name)+" · "+s.Trigger.ToString("D")+" · "+s.Initial.Amount+(s.Initial.Capacity is int cap?" · "+EditorLocalization.Format("ScriptCollectibleEditLimit",cap):""))).ToArray();
        var key=new ComboBox{Name="CollectibleEditKey",ItemsSource=shapes.Select(s=>s.Initial.CounterKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),HorizontalAlignment=HorizontalAlignment.Stretch};
        var items=new ListBox{Name="CollectibleEditItems",SelectionMode=SelectionMode.Multiple,Height=190};
        var amount=new TextBox{Name="CollectibleEditAmount",MaxLength=3};
        var prefix=new TextBox{Name="CollectibleEditPrefix",MaxLength=160};
        var preview=new TextBlock{Name="CollectibleEditPreview",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="CollectibleEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var all=new Button{Name="CollectibleEditAll",Content=L("GraphCollectibleGroupAll")};
        var clear=new Button{Name="CollectibleEditClear",Content=L("GraphCollectibleGroupClear")};
        var cancel=new Button{Name="CollectibleEditCancel",Content=L("Cancel")};
        var apply=new Button{Name="CollectibleEditApply",Content=L("DialogueExistingApplyLabel")};
        Choice[] selected()=>items.SelectedItems!.OfType<Choice>().ToArray();
        CollectibleEditValues? Read()
        {
            var picked=selected();
            if(picked.Length is <1 or >CollectibleGroupSettings.MaximumItems||key.SelectedItem is not string shared||
                !int.TryParse(amount.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int units)||
                picked.Any(c=>!new CollectibleScriptSettings(shared,units,prefix.Text??"",c.Shape.Initial.Capacity).IsValid)||
                picked.All(c=>c.Shape.Initial.Amount==units&&c.Shape.Initial.Prefix==prefix.Text))return null;
            return new(picked.Select(c=>c.Shape.Trigger).ToArray(),units,prefix.Text??"");
        }
        void Update()
        {
            var picked=selected();var values=Read();apply.IsEnabled=values is not null;
            preview.Text=picked.Length>CollectibleGroupSettings.MaximumItems?L("ScriptCollectibleEditInvalid"):values is null?L("ScriptCollectibleEditNoChanges"):
                EditorLocalization.Format("ScriptCollectibleEditPreview",picked.Length,picked.Sum(c=>c.Shape.Initial.Amount),picked.Length*values.Amount,values.Prefix)+"\n"+
                string.Join("\n",picked.Select(c=>c.Label+" → "+values.Amount+(c.Shape.Initial.Capacity is int cap?" · "+EditorLocalization.Format("ScriptCollectibleLimitPreview",cap,cap-values.Amount):"")));
            bool tooLarge=int.TryParse(amount.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int units)&&
                picked.Any(c=>c.Shape.Initial.Capacity is int cap&&units>cap);
            status.Text=tooLarge?L("ScriptCollectibleEditLimitInvalid"):picked.Length>CollectibleGroupSettings.MaximumItems?L("ScriptCollectibleEditInvalid"):"";
        }
        void SwitchKey()
        {
            var available=choices.Where(c=>c.Shape.Initial.CounterKey==(key.SelectedItem as string)).ToArray();
            items.ItemsSource=available;items.SelectedItems!.Clear();all.IsEnabled=available.Length is >=1 and <=CollectibleGroupSettings.MaximumItems;
            amount.Text=available.FirstOrDefault()?.Shape.Initial.Amount.ToString(CultureInfo.InvariantCulture)??"";
            prefix.Text=available.FirstOrDefault()?.Shape.Initial.Prefix??"";Update();
        }
        var buttons=new WrapPanel{Children={all,clear}};var footer=new WrapPanel{Children={cancel,apply}};
        foreach(var b in new[]{all,clear,cancel,apply})b.Margin=new Thickness(0,0,8,4);
        var fields=new StackPanel{Spacing=8,Children={new TextBlock{Text=L("ScriptCollectibleCounter")},key,
            new TextBlock{Text=L("ScriptCollectibleEditChoose"),TextWrapping=TextWrapping.Wrap},items,buttons,
            new TextBlock{Text=L("GraphCollectibleGroupPerItem")},amount,new TextBlock{Text=L("ScriptInteractionPrefix")},prefix}};
        var body=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};body.Children.Add(new ScrollViewer{Content=fields});
        var right=new ScrollViewer{Content=preview};Grid.SetColumn(right,1);body.Children.Add(right);
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(new TextBlock{Text=L("ScriptCollectibleEditHelp"),TextWrapping=TextWrapping.Wrap});
        Grid.SetRow(body,1);grid.Children.Add(body);var controls=new StackPanel{Spacing=4,Children={status,footer}};Grid.SetRow(controls,2);grid.Children.Add(controls);Content=grid;
        key.SelectionChanged+=(_,_)=>SwitchKey();
        items.SelectionChanged+=(_,_)=>Update();amount.TextChanged+=(_,_)=>Update();prefix.TextChanged+=(_,_)=>Update();
        all.Click+=(_,_)=>{items.SelectedItems!.Clear();foreach(var c in items.Items)items.SelectedItems!.Add(c);};
        clear.Click+=(_,_)=>items.SelectedItems!.Clear();
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{if(Read() is {} values)Close(values);else Update();};
        key.SelectedIndex=0;SwitchKey();
    }
}
