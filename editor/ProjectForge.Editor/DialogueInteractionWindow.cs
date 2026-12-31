using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Preview the explicit-key dialogue transition without changing the saved scene, graph, or another input handler.</summary>
internal sealed class DialogueInteractionWindow : Window
{
    internal DialogueInteractionWindow(ForgeSceneManifest scene,DialogueTextShape source)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("DialogueInteractionTitle");Width=850;Height=500;MinWidth=630;MinHeight=380;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var original=DialogueInteractionSettings.Current(source);
        var keys=DialogueInteractionSettings.AvailableKeys(scene,source.Source,source.Topology.InteractionEntry);
        int selected=Array.IndexOf(keys,original?.Key??"E");
        if(selected<0&&original is null&&keys.Length>0)selected=0;
        var key=new ComboBox{Name="DialogueInteractionKey",ItemsSource=keys,SelectedIndex=selected,HorizontalAlignment=HorizontalAlignment.Stretch,
            PlaceholderText=L("DialogueInteractionKeyLabel")};
        var prompt=new TextBox{Name="DialogueInteractionPrompt",Text=original?.NearText??(key.SelectedItem is string initial?DialogueInteractionSettings.DefaultText(initial):""),
            MaxLength=DialogueLabCopy.LineLimit,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=70};
        var preview=new TextBlock{Name="DialogueInteractionPreview",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="DialogueInteractionStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var apply=new Button{Name="DialogueInteractionApply",Content=L("DialogueExistingApplyLabel")};
        var cancel=new Button{Name="DialogueInteractionCancel",Content=L("Cancel")};
        int state=0; // 0 outside, 1 awaiting explicit input, 2 dialogue opening.
        var enter=new Button{Name="DialogueInteractionPreviewEnter",Content=L("RecipeDialogueEnter")};
        var leave=new Button{Name="DialogueInteractionPreviewLeave",Content=L("RecipeDialogueLeave")};
        var press=new Button{Name="DialogueInteractionPreviewPress"};
        var caption=new TextBlock{Name="DialogueInteractionPreviewCaption",TextWrapping=TextWrapping.Wrap};
        var fields=new StackPanel{Spacing=8,Children={
            new TextBlock{Text=L("DialogueInteractionKeyLabel"),FontWeight=FontWeight.Bold},key,
            new TextBlock{Text=L("DialogueInteractionNearLabel"),FontWeight=FontWeight.Bold},prompt}};
        var simulation=StudioAssetCatalog.Surface(new StackPanel{Spacing=6,Children={
            new TextBlock{Text=L("RecipePreviewOnly"),FontSize=11,TextWrapping=TextWrapping.Wrap},
            new WrapPanel{Children={enter,press,leave}},caption}});
        var body=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=5};
        body.Children.Add(StudioDialog.Section(L("RecipeEditSettings"),new ScrollViewer{Content=fields}));
        StudioDialog.Divider(body,1,0,"DialogueInteractionDivider");
        var right=StudioDialog.Section(L("RecipeEditPreview"),new ScrollViewer{Content=new StackPanel{Spacing=8,Children={simulation,StudioAssetCatalog.Surface(preview)}}});
        Grid.SetColumn(right,2);body.Children.Add(right);
        apply.Classes.Add("primary");
        var actions=new WrapPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};foreach(var button in new[]{cancel,apply}){button.Margin=new Thickness(0,0,8,4);actions.Children.Add(button);}
        var root=new Grid{Margin=new Thickness(14),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        root.Children.Add(StudioAssetCatalog.Surface(new TextBlock{Text=L("DialogueInteractionHelp"),TextWrapping=TextWrapping.Wrap}));
        Grid.SetRow(body,1);root.Children.Add(body);var footer=new StackPanel{Spacing=6,Children={status,actions}};Grid.SetRow(footer,2);root.Children.Add(footer);Content=root;
        string? previous=key.SelectedItem as string;
        DialogueInteractionSettings? Read()=>key.SelectedItem is string selectedKey?new(selectedKey,(prompt.Text??"").Replace("\r\n","\n")):null;
        void Update()
        {
            var draft=Read();bool valid=draft?.IsValid(scene,source)==true;
            apply.IsEnabled=valid&&draft!=original;
            status.Text=valid?(apply.IsEnabled?"":L("DialogueExistingNoChanges")):keys.Length==0?L("DialogueInteractionNoKey"):L("DialogueInteractionInvalid");
            enter.IsEnabled=valid&&state==0;press.IsEnabled=valid&&state==1;leave.IsEnabled=valid&&state!=0;
            press.Content=draft is null?L("RecipeDialogueInteract"):EditorLocalization.Format("RecipeDialoguePress",draft.Key);
            caption.Text=!valid?L("DialogueInteractionInvalid"):state==0?source.Initial.Outside??"":state==1?draft!.NearText:
                source.Initial.Welcome+"\n"+EditorLocalization.Format("RecipeDialogueOptions",source.Initial.LeftChoice,source.Initial.RightChoice);
            preview.Text=draft is not null?EditorLocalization.Format("DialogueInteractionPreview",draft.Key,draft.NearText):"";
        }
        enter.Click+=(_,_)=>{if(enter.IsEnabled)state=1;Update();};
        press.Click+=(_,_)=>{if(press.IsEnabled)state=2;Update();};
        leave.Click+=(_,_)=>{if(leave.IsEnabled)state=0;Update();};
        key.SelectionChanged+=(_,_)=>{
            // A generated prompt follows a changed key; an independently authored prompt is never silently replaced.
            if(key.SelectedItem is string next&&(string.IsNullOrEmpty(prompt.Text)||previous is not null&&prompt.Text==DialogueInteractionSettings.DefaultText(previous)))
                prompt.Text=DialogueInteractionSettings.DefaultText(next);
            previous=key.SelectedItem as string;Update();
        };
        prompt.TextChanged+=(_,_)=>Update();
        apply.Click+=(_,_)=>{if(Read() is { } draft&&draft!=original&&draft.IsValid(scene,source))Close(draft);else Update();};
        cancel.Click+=(_,_)=>Close();Update();
    }
}
