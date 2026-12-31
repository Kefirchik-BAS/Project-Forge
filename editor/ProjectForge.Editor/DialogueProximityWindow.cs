using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Choose an existing eligible passive zone and preview how the current dialogue will open/close; no authored files are accessed.</summary>
internal sealed class DialogueProximityWindow : Window
{
    private sealed record Choice(Guid Id,string Label){public override string ToString()=>Label;}
    internal DialogueProximityWindow(ForgeSceneManifest scene,GraphDocument document,DialogueGraphText dialogue)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("DialogueProximityTitle");Width=870;Height=510;MinWidth=630;MinHeight=380;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var choices=DialogueProximitySettings.Zones(scene,document).Select(e=>new Choice(e.Id,PortalRepairWindow.Destination.Safe(e.Name)+" · "+e.Id.ToString("D"))).ToArray();
        var zone=new ComboBox{Name="DialogueProximityZone",ItemsSource=choices,SelectedIndex=choices.Length==1?0:-1,
            HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=L("DialogueProximityZoneLabel"),
            ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<Choice>((c,_)=>c is null?null:new TextBlock{Text=c.Label,TextWrapping=TextWrapping.Wrap})};
        var search=new TextBox{Name="DialogueProximitySearch",PlaceholderText=L("ArchiveSearchHint"),MaxLength=180};
        var prompt=new TextBox{Name="DialogueProximityPrompt",Text=DialogueProximitySettings.DefaultText,MaxLength=DialogueLabCopy.LineLimit,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=72};
        var preview=new TextBlock{Name="DialogueProximityPreview",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="DialogueProximityStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var apply=new Button{Name="DialogueProximityApply",Content=L("DialogueExistingApplyLabel")};
        var cancel=new Button{Name="DialogueProximityCancel",Content=L("Cancel")};
        var enter=new Button{Name="DialoguePreviewEnter",Content=L("RecipeDialogueEnter")};
        var leave=new Button{Name="DialoguePreviewLeave",Content=L("RecipeDialogueLeave")};
        var state=new TextBlock{Name="DialoguePreviewState",TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold};
        bool inside=false;
        var body=new StackPanel{Spacing=8,Children={
            new TextBlock{Text=L("DialogueProximityZoneLabel"),FontWeight=FontWeight.Bold},search,zone,
            new TextBlock{Text=L("DialogueProximityOutsideLabel"),FontWeight=FontWeight.Bold},prompt}};
        var simulation=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=L("RecipePreviewOnly"),FontSize=11,TextWrapping=TextWrapping.Wrap},
            new WrapPanel{Children={enter,leave}},state}});
        var columns=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=5};
        columns.Children.Add(StudioDialog.Section(L("RecipeEditSettings"),new ScrollViewer{Content=body}));
        StudioDialog.Divider(columns,1,0,"DialogueProximityDivider");
        var review=StudioDialog.Section(L("RecipeEditPreview"),new ScrollViewer{Content=new StackPanel{Spacing=8,Children={simulation,StudioAssetCatalog.Surface(preview)}}});
        Grid.SetColumn(review,2);columns.Children.Add(review);
        apply.Classes.Add("primary");
        var actions=new WrapPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        foreach(var button in new[]{cancel,apply}){button.Margin=new Thickness(0,0,8,4);actions.Children.Add(button);}
        var footer=new StackPanel{Spacing=6,Children={status,actions}};
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        root.Children.Add(StudioAssetCatalog.Surface(new TextBlock{Text=L("DialogueProximityHelp"),TextWrapping=TextWrapping.Wrap}));
        Grid.SetRow(columns,1);root.Children.Add(columns);Grid.SetRow(footer,2);root.Children.Add(footer);Content=root;
        DialogueProximitySettings? Read()=>zone.SelectedItem is Choice choice?new(choice.Id,(prompt.Text??"").Replace("\r\n","\n")):null;
        void Update()
        {
            var draft=Read();apply.IsEnabled=draft?.IsValid(scene,document)==true;
            status.Text=apply.IsEnabled?"":choices.Length==0?L("DialogueProximityNeedsZone"):L("DialogueProximityInvalid");
            preview.Text=draft is not null?EditorLocalization.Format("DialogueProximityPreview",(zone.SelectedItem as Choice)?.Label??"",draft.OutsideText):"";
            ToolTip.SetTip(zone,(zone.SelectedItem as Choice)?.Label);
            enter.IsEnabled=leave.IsEnabled=apply.IsEnabled;
            state.Text=draft is null?L("DialogueProximityZoneLabel"):inside?dialogue.Welcome+"\n"+EditorLocalization.Format("RecipeDialogueOptions",dialogue.LeftChoice,dialogue.RightChoice):draft.OutsideText;
        }
        enter.Click+=(_,_)=>{inside=true;Update();};leave.Click+=(_,_)=>{inside=false;Update();};
        search.TextChanged+=(_,_)=>{var old=zone.SelectedItem as Choice;string q=search.Text?.Trim()??"";
            var visible=choices.Where(c=>c.Label.Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();zone.ItemsSource=visible;zone.SelectedItem=visible.FirstOrDefault(c=>c==old);Update();};
        zone.SelectionChanged+=(_,_)=>{inside=false;Update();};prompt.TextChanged+=(_,_)=>Update();
        apply.Click+=(_,_)=>{if(Read() is { } draft&&draft.IsValid(scene,document))Close(draft);else Update();};
        cancel.Click+=(_,_)=>Close();Update();
    }
}

