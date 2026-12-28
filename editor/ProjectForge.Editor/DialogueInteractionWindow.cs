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
        Title=L("DialogueInteractionTitle");Width=560;Height=465;MinWidth=420;MinHeight=340;WindowStartupLocation=WindowStartupLocation.CenterOwner;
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
        var body=new StackPanel{Spacing=8,Children={new TextBlock{Text=L("DialogueInteractionHelp"),TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=L("DialogueInteractionKeyLabel"),FontWeight=FontWeight.Bold},key,
            new TextBlock{Text=L("DialogueInteractionNearLabel"),FontWeight=FontWeight.Bold},prompt,
            new TextBlock{Text=L("DialogueInteractionPreviewLabel"),FontWeight=FontWeight.Bold},preview}};
        var actions=new WrapPanel{Orientation=Orientation.Horizontal};foreach(var button in new[]{cancel,apply}){button.Margin=new Thickness(0,0,8,4);actions.Children.Add(button);}
        var root=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto"),RowSpacing=8};
        root.Children.Add(new ScrollViewer{Content=body});var footer=new StackPanel{Spacing=6,Children={status,actions}};Grid.SetRow(footer,1);root.Children.Add(footer);Content=root;
        string? previous=key.SelectedItem as string;
        DialogueInteractionSettings? Read()=>key.SelectedItem is string selectedKey?new(selectedKey,(prompt.Text??"").Replace("\r\n","\n")):null;
        void Update()
        {
            var draft=Read();bool valid=draft?.IsValid(scene,source)==true;
            apply.IsEnabled=valid&&draft!=original;
            status.Text=valid?(apply.IsEnabled?"":L("DialogueExistingNoChanges")):keys.Length==0?L("DialogueInteractionNoKey"):L("DialogueInteractionInvalid");
            preview.Text=draft is not null?EditorLocalization.Format("DialogueInteractionPreview",draft.Key,draft.NearText):"";
        }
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
