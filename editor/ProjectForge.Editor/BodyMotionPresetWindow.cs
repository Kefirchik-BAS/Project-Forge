using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Review the exact editable body values before replacing only the inspector's motion draft.</summary>
internal sealed class BodyMotionPresetWindow : Window
{
    private readonly TextBlock _detail=new(){Name="BodyProfileDetails",TextWrapping=TextWrapping.Wrap};
    private readonly ListBox _list=new(){Name="BodyProfileList",ItemsSource=BodyMotionPresets.All};
    private readonly Button _choose=new(){Name="BodyProfileChoose",Content=EditorLocalization.Get("BodyProfileChoose"),IsEnabled=false};

    internal BodyMotionPresetWindow(string objectName)
    {
        Name="BodyProfileWindow";Title=T("BodyProfileTitle");Width=690;Height=495;MinWidth=450;MinHeight=350;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{Margin=new Thickness(14),RowDefinitions=new RowDefinitions("Auto,*,Auto"),RowSpacing=8};
        grid.Children.Add(new TextBlock{Text=EditorLocalization.Format("BodyProfileHelp",objectName),TextWrapping=TextWrapping.Wrap});
        var body=new Grid{ColumnDefinitions=new ColumnDefinitions("2*,3*"),ColumnSpacing=12};
        _list.ItemTemplate=new FuncDataTemplate<BodyMotionPresets.Entry>((entry,_)=>entry is null?null:
            new TextBlock{Text=entry.ToString(),Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap});
        body.Children.Add(_list);
        var scroll=new ScrollViewer{Content=_detail};Grid.SetColumn(scroll,1);body.Children.Add(scroll);
        Grid.SetRow(body,1);grid.Children.Add(body);
        var cancel=new Button{Name="BodyProfileCancel",Content=T("Cancel")};
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={_choose,cancel}};
        Grid.SetRow(actions,2);grid.Children.Add(actions);Content=grid;
        _list.SelectionChanged+=(_,_)=>Refresh();
        _choose.Click+=(_,_)=>{if(_list.SelectedItem is BodyMotionPresets.Entry selected)Close(selected);};
        cancel.Click+=(_,_)=>Close(null);
        _list.SelectedIndex=0;
    }

    private static string T(string key)=>EditorLocalization.Get(key);
    /// <summary>Display real values; these are not a simulated movement preview.</summary>
    private void Refresh()
    {
        _choose.IsEnabled=_list.SelectedItem is BodyMotionPresets.Entry;
        if(_list.SelectedItem is not BodyMotionPresets.Entry p){_detail.Text="";return;}
        string Field(string key,double value)=>T(key)+": "+value.ToString("G",CultureInfo.CurrentCulture);
        string Flag(string key,bool value)=>T(key)+": "+T(value?"BodyProfileYes":"BodyProfileNo");
        _detail.Text=string.Join("\n",new[]{p.Description,"",Field("BodyDensity",p.Density),Field("BodyFriction",p.Friction),
            Field("BodyBounce",p.Bounce),Field("BodyGravity",p.Gravity),Field("BodyLinearDamping",p.LinearDamping),
            Field("BodyAngularDamping",p.AngularDamping),Flag("BodyLock",p.FixedRotation),Flag("BodyPlatform",p.Platformer),
            Field("JumpSpeedLabel",p.JumpSpeed),Field("BodyInitialVelocityX",0),Field("BodyInitialVelocityY",0),
            Field("BodyInitialAngularVelocity",0)});
    }
}
