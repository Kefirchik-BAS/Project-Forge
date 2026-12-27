using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>One explicit trial draft for ambient or a point light selected from the exact paused catalog; no live writes in the dialog.</summary>
internal sealed class RuntimeLightingTrialWindow : Window
{
    internal sealed record Choice(RuntimeLightingTrialTarget Target,string Name,RuntimeLightingTrialState State)
    {
        public override string ToString()=>Target.Light is Guid id?Name+" · "+id.ToString("N")[..8]:Name;
    }
    private readonly ListBox _list=new(){Name="RuntimeLightingTrialRows"};
    private readonly Grid _detail=new(){ColumnDefinitions=new("*,*"),ColumnSpacing=12,RowSpacing=8};
    private readonly TextBox[] _inputs=Enumerable.Range(0,5).Select(i=>new TextBox{Name="RuntimeLightingTrialField"+i,MaxLength=i==2?7:4}).ToArray();
    private readonly TextBox _ambient=new(){Name="RuntimeLightingTrialAmbient",MaxLength=3};
    private readonly TextBlock _error=new(){Name="RuntimeLightingTrialError",Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap};
    private readonly Button _apply=new(){Name="RuntimeLightingTrialApply",IsDefault=true};
    private bool _updating;
    private static string T(string key)=>EditorLocalization.Get(key);
    internal RuntimeLightingTrialWindow(IReadOnlyList<Choice> choices,RuntimeLightingTrialTarget? preferred=null)
    {
        Title=T("RuntimeLightingTrialTitle");Width=700;Height=435;MinWidth=550;MinHeight=370;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var layout=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        layout.Children.Add(new TextBlock{Text=T("RuntimeLightingTrialHelp"),TextWrapping=TextWrapping.Wrap});
        var body=new Grid{ColumnDefinitions=new("250,*"),ColumnSpacing=12};
        _list.ItemsSource=choices;body.Children.Add(_list);
        var details=new ScrollViewer{Content=new StackPanel{Spacing=8,Children={_detail,_error}}};
        Grid.SetColumn(details,1);body.Children.Add(details);Grid.SetRow(body,1);layout.Children.Add(body);
        _apply.Content=T("RuntimePoseTrialApply");_apply.Click+=(_,_)=>{if(TryDraft(out var draft))Close(draft);};
        var cancel=new Button{Name="RuntimeLightingTrialCancel",Content=T("Cancel"),IsCancel=true};cancel.Click+=(_,_)=>Close();
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={_apply,cancel}};
        Grid.SetRow(buttons,2);layout.Children.Add(buttons);Content=layout;
        _list.SelectionChanged+=(_,_)=>Populate();foreach(var box in _inputs.Append(_ambient))box.TextChanged+=(_,_)=>Refresh();
        _list.SelectedItem=choices.FirstOrDefault(c=>c.Target==preferred)??choices.FirstOrDefault();Populate();
    }

    /// <summary>Switching the selected source discards the unconfirmed draft and loads its captured settings, not live mutable data.</summary>
    private void Populate()
    {
        _updating=true;
        try
        {
            _detail.Children.Clear();_detail.RowDefinitions.Clear();
            if(_list.SelectedItem is not Choice choice)return;
            if(choice.State.Ambient is int ambient)
            {
                _ambient.Text=ambient.ToString(CultureInfo.InvariantCulture);Row(0,"RuntimeLightingAmbient",_ambient);
            }
            else if(choice.State.Light is {} light)
            {
                string[] labels=["RuntimeLightingRadius","RuntimeLightingIntensity","RuntimeAppearanceTint","RuntimeLightingTint","RuntimeLightingCone"];
                for(int i=0;i<labels.Length;i++)
                {
                    int n=RuntimeLightingComparison.Read(light.Settings,RuntimeLightingComparison.Fields[i]);
                    _inputs[i].Text=i==2?"#"+n.ToString("X6",CultureInfo.InvariantCulture):n.ToString(CultureInfo.InvariantCulture);
                    Row(i,labels[i],_inputs[i]);
                }
                var visible=new TextBlock{Text=T("RuntimeAppearanceVisible")+": "+T(light.Visible?"RuntimeAppearanceYes":"RuntimeAppearanceNo"),TextWrapping=TextWrapping.Wrap};
                _detail.RowDefinitions.Add(new RowDefinition(GridLength.Auto));Grid.SetRow(visible,5);Grid.SetColumnSpan(visible,2);_detail.Children.Add(visible);
            }
        }
        finally{_updating=false;Refresh();}
    }

    /// <summary>Validate every field and preserve hidden/visible state before returning an explicit trial request.</summary>
    private bool TryDraft(out RuntimeLightingTrialEdit? edit)
    {
        edit=null;if(_list.SelectedItem is not Choice choice)return false;
        var before=choice.State;
        bool Int(TextBox box,out int n)=>int.TryParse(box.Text,NumberStyles.None,CultureInfo.InvariantCulture,out n);
        if(before.Ambient.HasValue)
        {
            if(!Int(_ambient,out int ambient)||ambient is <0 or >100)return false;
            edit=new(choice.Target,before,new(ambient,null));return true;
        }
        if(before.Light is not {} light||!Int(_inputs[0],out int radius)||!Int(_inputs[1],out int intensity)||
            !SceneSpritePresentation.TryParseTint(_inputs[2].Text,out int rgb)||!Int(_inputs[3],out int tint)||!Int(_inputs[4],out int cone))return false;
        var desired=new PointLight2D(radius,intensity,rgb,tint,cone);if(!desired.IsValid)return false;
        edit=new(choice.Target,before,new(null,light with{Settings=desired}));return true;
    }

    /// <summary>Only valid bounded values can be submitted; a no-op remains safe.</summary>
    private void Refresh()
    {
        if(_updating)return;
        _apply.IsEnabled=TryDraft(out _);_error.Text=_apply.IsEnabled?"":T("RuntimeLightingTrialInvalid");
    }

    /// <summary>Exact integer or RGB input with a localized row label.</summary>
    private void Row(int row,string label,Control input)
    {
        _detail.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var text=new TextBlock{Text=T(label),VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
        Grid.SetRow(text,row);_detail.Children.Add(text);Grid.SetRow(input,row);Grid.SetColumn(input,1);_detail.Children.Add(input);
    }
}
