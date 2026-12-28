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
    internal DialogueProximityWindow(ForgeSceneManifest scene,GraphDocument document)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("DialogueProximityTitle");Width=580;Height=500;MinWidth=440;MinHeight=360;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var choices=DialogueProximitySettings.Zones(scene,document).Select(e=>new Choice(e.Id,PortalRepairWindow.Destination.Safe(e.Name)+" · "+e.Id.ToString("D"))).ToArray();
        var zone=new ComboBox{Name="DialogueProximityZone",ItemsSource=choices,SelectedIndex=choices.Length==1?0:-1,
            HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=L("DialogueProximityZoneLabel"),
            ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<Choice>((c,_)=>c is null?null:new TextBlock{Text=c.Label,TextWrapping=TextWrapping.Wrap})};
        var prompt=new TextBox{Name="DialogueProximityPrompt",Text=DialogueProximitySettings.DefaultText,MaxLength=DialogueLabCopy.LineLimit,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=72};
        var preview=new TextBlock{Name="DialogueProximityPreview",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="DialogueProximityStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var apply=new Button{Name="DialogueProximityApply",Content=L("DialogueExistingApplyLabel")};
        var cancel=new Button{Name="DialogueProximityCancel",Content=L("Cancel")};
        var body=new StackPanel{Spacing=8,Children={new TextBlock{Text=L("DialogueProximityHelp"),TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=L("DialogueProximityZoneLabel"),FontWeight=FontWeight.Bold},zone,
            new TextBlock{Text=L("DialogueProximityOutsideLabel"),FontWeight=FontWeight.Bold},prompt,
            new TextBlock{Text=L("DialogueExistingPreviewLabel"),FontWeight=FontWeight.Bold},preview}};
        var actions=new WrapPanel{Orientation=Orientation.Horizontal};foreach(var button in new[]{cancel,apply}){button.Margin=new Thickness(0,0,8,4);actions.Children.Add(button);}
        var footer=new StackPanel{Spacing=6,Children={status,actions}};
        var root=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto"),RowSpacing=8};
        root.Children.Add(new ScrollViewer{Content=body});Grid.SetRow(footer,1);root.Children.Add(footer);Content=root;
        DialogueProximitySettings? Read()=>zone.SelectedItem is Choice choice?new(choice.Id,(prompt.Text??"").Replace("\r\n","\n")):null;
        void Update()
        {
            var draft=Read();apply.IsEnabled=draft?.IsValid(scene,document)==true;
            status.Text=apply.IsEnabled?"":choices.Length==0?L("DialogueProximityNeedsZone"):L("DialogueProximityInvalid");
            preview.Text=draft is not null?EditorLocalization.Format("DialogueProximityPreview",(zone.SelectedItem as Choice)?.Label??"",draft.OutsideText):"";
            ToolTip.SetTip(zone,(zone.SelectedItem as Choice)?.Label);
        }
        zone.SelectionChanged+=(_,_)=>Update();prompt.TextChanged+=(_,_)=>Update();
        apply.Click+=(_,_)=>{if(Read() is { } draft&&draft.IsValid(scene,document))Close(draft);else Update();};
        cancel.Click+=(_,_)=>Close();Update();
    }
}
