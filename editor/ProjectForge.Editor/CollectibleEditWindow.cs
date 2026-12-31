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
        Title=L("ScriptCollectibleEditTitle");Width=980;Height=690;MinWidth=660;MinHeight=420;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var choices=shapes.Select(s=>new Choice(s,PortalRepairWindow.Destination.Safe(scene.Entities.Single(e=>e.Id==s.Trigger).Name)+" · "+s.Trigger.ToString("D")+" · "+s.Initial.Amount+(s.Initial.Capacity is int cap?" · "+EditorLocalization.Format("ScriptCollectibleEditLimit",cap):""))).ToArray();
        var key=new ComboBox{Name="CollectibleEditKey",ItemsSource=shapes.Select(s=>s.Initial.CounterKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),HorizontalAlignment=HorizontalAlignment.Stretch};
        var search=new TextBox{Name="CollectibleEditSearch",PlaceholderText=L("ArchiveSearchHint"),MaxLength=180};
        var itemCount=new TextBlock{Name="CollectibleEditCount",FontSize=11};
        var items=new ListBox{Name="CollectibleEditItems",SelectionMode=SelectionMode.Multiple,Height=190,
            ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<Choice>((row,_)=>row is null?null:new TextBlock{Text=row.Label,TextWrapping=TextWrapping.Wrap})};
        var amount=new TextBox{Name="CollectibleEditAmount",MaxLength=3};
        var prefix=new TextBox{Name="CollectibleEditPrefix",MaxLength=160};
        var preview=new TextBlock{Name="CollectibleEditPreview",TextWrapping=TextWrapping.Wrap};
        var stock=new TextBox{Name="CollectibleEditPreviewStock",Text="0",MaxLength=11};
        var simulated=new TextBlock{Name="CollectibleEditSimulation",TextWrapping=TextWrapping.Wrap};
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
            itemCount.Text=EditorLocalization.Format("RecipePreviewSelection",picked.Length,items.Items.Count);
            preview.Text=picked.Length>CollectibleGroupSettings.MaximumItems?L("ScriptCollectibleEditInvalid"):values is null?L("ScriptCollectibleEditNoChanges"):
                EditorLocalization.Format("ScriptCollectibleEditPreview",picked.Length,picked.Sum(c=>c.Shape.Initial.Amount),picked.Length*values.Amount,values.Prefix)+"\n"+
                string.Join("\n",picked.Select(c=>c.Label+" → "+values.Amount+(c.Shape.Initial.Capacity is int cap?" · "+EditorLocalization.Format("ScriptCollectibleLimitPreview",cap,cap-values.Amount):"")));
            bool tooLarge=int.TryParse(amount.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int units)&&
                picked.Any(c=>c.Shape.Initial.Capacity is int cap&&units>cap);
            bool validStock=int.TryParse(stock.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int current);
            bool validAmount=int.TryParse(amount.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int reward)&&reward is >=1 and <=100;
            simulated.Text=!validStock||!validAmount?L("RecipeStockInvalid"):picked.Length==0?L("RecipeStockPick"):
                string.Join("\n",picked.Take(CollectibleGroupSettings.MaximumItems).Select(c=>{
                    bool pass=c.Shape.Initial.Capacity is not int cap||current<=cap-reward;
                    return c.Label+"\n"+(!pass?EditorLocalization.Format("RecipeStockDenied",current):current>int.MaxValue-reward?EditorLocalization.Format("RecipeStockOverflow",current):EditorLocalization.Format("RecipeStockGain",current,current+reward));
                }));
            status.Text=tooLarge?L("ScriptCollectibleEditLimitInvalid"):picked.Length>CollectibleGroupSettings.MaximumItems?L("ScriptCollectibleEditInvalid"):"";
        }
        Choice[] available=[];
        void Filter(){
            var previous=selected();string query=search.Text?.Trim()??"";
            var visible=available.Where(c=>c.Label.Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
            items.ItemsSource=visible;items.SelectedItems!.Clear();foreach(var c in previous.Where(visible.Contains))items.SelectedItems!.Add(c);
            all.IsEnabled=visible.Length is >=1 and <=CollectibleGroupSettings.MaximumItems;Update();
        }
        void SwitchKey()
        {
            available=choices.Where(c=>c.Shape.Initial.CounterKey==(key.SelectedItem as string)).ToArray();
            items.SelectedItems!.Clear();search.Text="";Filter();
            amount.Text=available.FirstOrDefault()?.Shape.Initial.Amount.ToString(CultureInfo.InvariantCulture)??"";
            prefix.Text=available.FirstOrDefault()?.Shape.Initial.Prefix??"";Update();
        }
        var buttons=new WrapPanel{Children={all,clear}};var footer=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}};apply.Classes.Add("primary");
        foreach(var b in new[]{all,clear,cancel,apply})b.Margin=new Thickness(0,0,8,4);
        var fields=new StackPanel{Spacing=8,Children={new TextBlock{Text=L("ScriptCollectibleCounter")},key,
            new TextBlock{Text=L("ScriptCollectibleEditChoose"),TextWrapping=TextWrapping.Wrap},search,items,itemCount,buttons,
            new TextBlock{Text=L("GraphCollectibleGroupPerItem")},amount,new TextBlock{Text=L("ScriptInteractionPrefix")},prefix}};
        var body=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=5};
        body.Children.Add(StudioDialog.Section(L("RecipeEditSettings"),new ScrollViewer{Content=fields}));
        StudioDialog.Divider(body,1,0,"CollectibleEditDivider");
        var simulation=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=L("RecipeStockHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11},
            new TextBlock{Text=L("RecipeStockCurrent")},stock,simulated
        }});
        var right=StudioDialog.Section(L("RecipeEditPreview"),new ScrollViewer{Content=new StackPanel{Spacing=8,Children={simulation,StudioAssetCatalog.Surface(preview)}}});
        Grid.SetColumn(right,2);body.Children.Add(right);
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        grid.Children.Add(StudioAssetCatalog.Surface(new TextBlock{Text=L("ScriptCollectibleEditHelp"),TextWrapping=TextWrapping.Wrap}));
        Grid.SetRow(body,1);grid.Children.Add(body);var controls=new StackPanel{Spacing=4,Children={status,footer}};Grid.SetRow(controls,2);grid.Children.Add(controls);Content=grid;
        search.TextChanged+=(_,_)=>Filter();stock.TextChanged+=(_,_)=>Update();
        key.SelectionChanged+=(_,_)=>SwitchKey();
        items.SelectionChanged+=(_,_)=>Update();amount.TextChanged+=(_,_)=>Update();prefix.TextChanged+=(_,_)=>Update();
        all.Click+=(_,_)=>{items.SelectedItems!.Clear();foreach(var c in items.Items)items.SelectedItems!.Add(c);};
        clear.Click+=(_,_)=>items.SelectedItems!.Clear();
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{if(Read() is {} values)Close(values);else Update();};
        key.SelectedIndex=0;SwitchKey();
    }
}

