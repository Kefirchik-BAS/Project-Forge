using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>A bounded visual-only draft. Input is validated before any live write; cancellation closes with no result.</summary>
internal sealed class RuntimeAppearanceTrialWindow : Window
{
    private readonly SceneSpritePresentation _source;
    private readonly TextBox _opacity=new(){Name="RuntimeAppearanceTrialOpacity",MaxLength=3};
    private readonly TextBox _tint=new(){Name="RuntimeAppearanceTrialTint",MaxLength=7};
    private readonly CheckBox _mirrorX=new(){Name="RuntimeAppearanceTrialMirrorX"};
    private readonly CheckBox _mirrorY=new(){Name="RuntimeAppearanceTrialMirrorY"};
    private readonly TextBlock _error=new(){Name="RuntimeAppearanceTrialError",Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap};
    private readonly Button _apply=new(){Name="RuntimeAppearanceTrialApply",IsDefault=true};
    private static string T(string key)=>EditorLocalization.Get(key);
    internal RuntimeAppearanceTrialWindow(string name,SceneSpritePresentation source,bool hasMaterial)
    {
        _source=source;Title=T("RuntimeAppearanceTrialTitle")+" · "+name;
        Width=500;Height=360;MinWidth=420;MinHeight=320;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _opacity.Text=source.OpacityPercent.ToString(CultureInfo.InvariantCulture);
        _tint.Text="#"+source.TintRgb.ToString("X6",CultureInfo.InvariantCulture);
        _mirrorX.Content=T("RuntimeAppearanceMirrorX");_mirrorY.Content=T("RuntimeAppearanceMirrorY");
        _mirrorX.IsChecked=source.MirrorX;_mirrorY.IsChecked=source.MirrorY;
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        var top=new TextBlock{Text=T(hasMaterial?"RuntimeAppearanceTrialMaterialHelp":"RuntimeAppearanceTrialHelp"),TextWrapping=TextWrapping.Wrap};
        grid.Children.Add(top);
        var fieldGrid=new Grid{ColumnDefinitions=new("*,*"),RowDefinitions=new("Auto,Auto,Auto,Auto,Auto"),RowSpacing=8,ColumnSpacing=12};
        void Row(int row,string label,Control input)
        {
            var text=new TextBlock{Text=T(label),VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
            Grid.SetRow(text,row);fieldGrid.Children.Add(text);Grid.SetRow(input,row);Grid.SetColumn(input,1);fieldGrid.Children.Add(input);
        }
        Row(0,"RuntimeAppearanceOpacity",_opacity);Row(1,"RuntimeAppearanceTint",_tint);
        Grid.SetRow(_mirrorX,2);Grid.SetRow(_mirrorY,3);Grid.SetColumnSpan(_mirrorX,2);Grid.SetColumnSpan(_mirrorY,2);
        fieldGrid.Children.Add(_mirrorX);fieldGrid.Children.Add(_mirrorY);
        Grid.SetRow(_error,4);Grid.SetColumnSpan(_error,2);fieldGrid.Children.Add(_error);
        Grid.SetRow(fieldGrid,1);grid.Children.Add(fieldGrid);
        _apply.Content=T("RuntimePoseTrialApply");_apply.Click+=(_,_)=>{if(TryDraft(out var result))Close(result);};
        var cancel=new Button{Name="RuntimeAppearanceTrialCancel",Content=T("Cancel"),IsCancel=true};cancel.Click+=(_,_)=>Close();
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={_apply,cancel}};
        Grid.SetRow(actions,2);grid.Children.Add(actions);Content=grid;
        _opacity.TextChanged+=(_,_)=>Refresh();_tint.TextChanged+=(_,_)=>Refresh();
        _mirrorX.IsCheckedChanged+=(_,_)=>Refresh();_mirrorY.IsCheckedChanged+=(_,_)=>Refresh();Refresh();
    }

    /// <summary>Require an exact bounded integer alpha and six-digit RGB; keep all other fields from the captured presentation.</summary>
    private bool TryDraft(out SceneSpritePresentation result)
    {
        result=_source;
        if(!int.TryParse(_opacity.Text,NumberStyles.None,CultureInfo.InvariantCulture,out int opacity)||opacity is <0 or >100||
            !SceneSpritePresentation.TryParseTint(_tint.Text,out int rgb))return false;
        result=_source with{OpacityPercent=opacity,TintRgb=rgb,MirrorFlags=(_mirrorX.IsChecked==true?1:0)|(_mirrorY.IsChecked==true?2:0)};
        return result.IsValid;
    }

    /// <summary>Invalid input cannot be applied; valid no-op drafts add no history in the runtime.</summary>
    private void Refresh()
    {
        _apply.IsEnabled=TryDraft(out _);_error.Text=_apply.IsEnabled?"":T("RuntimeAppearanceTrialInvalid");
    }
}
