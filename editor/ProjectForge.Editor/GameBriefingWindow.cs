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
    private readonly TextBlock _count=new(){Name="GameBriefingCount",FontSize=11,TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _previewState=new(){Name="GameBriefingPreviewState",FontSize=11,TextWrapping=TextWrapping.Wrap};
    private readonly Button _apply=new(){Name="GameBriefingApply"};
    private readonly SceneGameBriefing _original;

    internal GameBriefingWindow(ForgeSceneManifest scene)
    {
        string L(string key)=>EditorLocalization.Get(key);
        _original=SceneGameBriefing.Read(scene);_objective.Text=_original.Objective;_instructions.Text=_original.Instructions;
        Title=L("GameBriefingTitle");Width=850;Height=495;MinWidth=590;MinHeight=340;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("*,6,*"),RowSpacing=8,ColumnSpacing=5};
        var header=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=EditorLocalization.Format("GameAuthorScene",scene.Name,scene.SceneId),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=L("GameBriefingAuthorHelp"),TextWrapping=TextWrapping.Wrap}}});
        Grid.SetColumnSpan(header,3);grid.Children.Add(header);
        var clear=new Button{Name="GameBriefingClear",Content=L("GameAuthorClear"),HorizontalAlignment=HorizontalAlignment.Right};
        clear.Click+=(_,_)=>{_objective.Text="";_instructions.Text="";};
        var fields=new StackPanel{Spacing=8,Children={
            new TextBlock{Text=L("GameBriefingObjective"),FontWeight=FontWeight.SemiBold},_objective,
            new TextBlock{Text=L("GameBriefingInstructions"),FontWeight=FontWeight.SemiBold},_instructions,_count,clear}};
        var form=StudioDialog.Section(L("GameAuthorFields"),new ScrollViewer{Content=fields});Grid.SetRow(form,1);grid.Children.Add(form);
        StudioDialog.Divider(grid,1,1,"GameBriefingReviewDivider");
        var previewCard=StudioAssetCatalog.Surface(new StackPanel{Spacing=9,Children={
            new TextBlock{Text=L("GameBriefingPreviewTitle"),FontSize=18,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            _previewState,_preview}});
        var review=StudioDialog.Section(L("GameAuthorPreview"),new ScrollViewer{Content=previewCard});Grid.SetRow(review,1);Grid.SetColumn(review,2);grid.Children.Add(review);
        _apply.Content=L("ForgeApplyShort");_apply.Classes.Add("primary");
        var cancel=new Button{Name="GameBriefingCancel",Content=L("Cancel"),IsCancel=true};
        cancel.Click+=(_,_)=>Close(null);_apply.Click+=(_,_)=>{if(_apply.IsEnabled)Close(Values());};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_apply}};
        Grid.SetRow(buttons,2);Grid.SetColumnSpan(buttons,3);grid.Children.Add(buttons);Content=grid;
        _objective.TextChanged+=(_,_)=>Refresh();_instructions.TextChanged+=(_,_)=>Refresh();Refresh();
    }

    private SceneGameBriefing Values()=>new((_objective.Text??"").Trim(),(_instructions.Text??"").Replace("\r\n","\n").Trim());
    private void Refresh()
    {
        var next=Values();_apply.IsEnabled=next.IsValid&&next!=_original;
        _count.Text=EditorLocalization.Format("GameBriefingLength",next.Objective.Length,SceneGameBriefing.MaximumObjective,
            next.Instructions.Length,SceneGameBriefing.MaximumInstructions,next.Instructions.Length==0?0:next.Instructions.Count(c=>c=='\n')+1);
        _count.Foreground=next.IsValid?Brushes.Gray:Brushes.Gold;
        _previewState.Text=EditorLocalization.Get(next.HasContent?"GameBriefingPreviewEnabled":"GameBriefingPreviewDisabled");
        _preview.Text=next.IsValid?(next.HasContent?next.Describe():EditorLocalization.Get("GameBriefingEmpty")):EditorLocalization.Get("GameBriefingInvalid");
    }
}
