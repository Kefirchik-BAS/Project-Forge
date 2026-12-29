using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Author a player-facing objective and instructions with a plain-text launch/help preview.</summary>
internal sealed class GameBriefingWindow : Window
{
    private readonly TextBox _objective=new(){Name="GameBriefingObjective",MaxLength=SceneGameBriefing.MaximumObjective};
    private readonly TextBox _instructions=new(){Name="GameBriefingInstructions",MaxLength=SceneGameBriefing.MaximumInstructions,
        AcceptsReturn=true,MinHeight=95,TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _preview=new(){Name="GameBriefingPreview",TextWrapping=TextWrapping.Wrap};
    private readonly Button _apply=new(){Name="GameBriefingApply"};
    private readonly SceneGameBriefing _original;

    internal GameBriefingWindow(ForgeSceneManifest scene)
    {
        string L(string key)=>EditorLocalization.Get(key);
        _original=SceneGameBriefing.Read(scene);_objective.Text=_original.Objective;_instructions.Text=_original.Instructions;
        Title=L("GameBriefingTitle");Width=610;Height=485;MinWidth=380;MinHeight=320;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var fields=new StackPanel{Spacing=8,Children={new TextBlock{Text=L("GameBriefingAuthorHelp"),TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=L("GameBriefingObjective"),FontWeight=FontWeight.Bold},_objective,
            new TextBlock{Text=L("GameBriefingInstructions"),FontWeight=FontWeight.Bold},_instructions,
            new TextBlock{Text=L("GameBriefingPreviewTitle"),FontWeight=FontWeight.Bold},_preview}};
        _apply.Content=L("ForgeApplyShort");
        var cancel=new Button{Name="GameBriefingCancel",Content=L("Cancel"),IsCancel=true};
        cancel.Click+=(_,_)=>Close(null);_apply.Click+=(_,_)=>{if(_apply.IsEnabled)Close(Values());};
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        cancel.Margin=new Thickness(0,0,8,4);buttons.Children.Add(cancel);buttons.Children.Add(_apply);
        var layout=new DockPanel{Margin=new Thickness(16),LastChildFill=true};
        DockPanel.SetDock(buttons,Dock.Bottom);layout.Children.Add(buttons);layout.Children.Add(new ScrollViewer{Content=fields});Content=layout;
        _objective.TextChanged+=(_,_)=>Refresh();_instructions.TextChanged+=(_,_)=>Refresh();Refresh();
    }

    private SceneGameBriefing Values()=>new((_objective.Text??"").Trim(),(_instructions.Text??"").Replace("\r\n","\n").Trim());
    private void Refresh()
    {
        var next=Values();_apply.IsEnabled=next.IsValid&&next!=_original;
        _preview.Text=next.IsValid?(next.HasContent?next.Describe():EditorLocalization.Get("GameBriefingEmpty")):EditorLocalization.Get("GameBriefingInvalid");
    }
}
