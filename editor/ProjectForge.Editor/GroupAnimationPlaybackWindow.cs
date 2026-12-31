using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Review clip-by-clip playback edits before the existing group transaction writes a single scene revision.</summary>
internal sealed class GroupAnimationPlaybackWindow : Window
{
    internal GroupAnimationPlaybackWindow(ForgeSceneEntity[] selected,IReadOnlySet<Guid> hidden)
    {
        string T(string key)=>EditorLocalization.Get(key);
        Title=T("GroupPlaybackTitle");Name="GroupAnimationPlaybackWindow";Width=790;Height=570;MinWidth=560;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var layout=new Grid{Margin=new Thickness(14),RowDefinitions=new RowDefinitions("Auto,*,Auto"),RowSpacing=8};
        layout.Children.Add(new TextBlock{Text=T("GroupPlaybackHelp"),TextWrapping=TextWrapping.Wrap,FontSize=12});
        var columns=new Grid{ColumnDefinitions=new ColumnDefinitions("270,6,*"),ColumnSpacing=5};
        columns.ColumnDefinitions[0].MinWidth=200;columns.ColumnDefinitions[2].MinWidth=260;
        StudioDialog.Divider(columns,1,0,"GroupPlaybackDivider");
        Grid.SetRow(columns,1);layout.Children.Add(columns);
        var settings=new StackPanel{Spacing=6};
        TextBlock Label(string key)=>new(){Text=T(key),FontSize=12,TextWrapping=TextWrapping.Wrap};
        ComboBox Pick(string name,string label,string[] options)
        {
            settings.Children.Add(Label(label));
            var field=new ComboBox{Name=name,ItemsSource=options,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
            settings.Children.Add(field);return field;
        }
        var scope=Pick("GroupPlaybackScope","GroupPlaybackScope",new[]{T("GroupPlaybackDefault"),T("GroupPlaybackMoving"),T("GroupPlaybackAll")});
        var rateMode=Pick("GroupPlaybackRateMode","GroupPlaybackRate",new[]{T("GroupPlaybackKeep"),T("GroupPlaybackSetFps"),T("GroupPlaybackScaleFps")});
        var rate=new TextBox{Name="GroupPlaybackRateValue",Text="12",IsEnabled=false,MaxLength=3};
        settings.Children.Add(rate);
        string[] flags=[T("GroupPlaybackKeep"),T("GroupPlaybackOn"),T("GroupPlaybackOff")];
        var loop=Pick("GroupPlaybackLoop","AnimationLoop",flags);
        var motion=Pick("GroupPlaybackMotion","AnimationMotionOnly",flags);
        var pingPong=Pick("GroupPlaybackPingPong","AnimationPingPong",flags);
        var reverse=Pick("GroupPlaybackReverse","AnimationReverse",flags);
        columns.Children.Add(StudioDialog.Section(T("GroupPlaybackSettings"),
            new ScrollViewer{Content=settings,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled}));
        var search=new TextBox{Name="GroupPlaybackSearch",PlaceholderText=T("GroupPlaybackSearch")};
        var rows=new ListBox{Name="GroupPlaybackPreview",ItemTemplate=new FuncDataTemplate<GroupAnimationPlaybackRow>((row,_)=>row is null?null:
            new StackPanel{Spacing=3,Margin=new Thickness(3),Children={
                new TextBlock{Text=row.EntityName+(row.ClipName is null?"":" · "+row.ClipName),
                    FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap,MaxLines=2},
                new TextBlock{Text=EditorLocalization.Format("GroupPlaybackIdentity",row.EntityId.ToString("N")[..8],row.ClipId?.ToString("N")[..8]??"—"),
                    FontSize=11,Opacity=.75},
                new TextBlock{Text=Describe(row),TextWrapping=TextWrapping.Wrap,FontSize=11,
                    Foreground=Brush.Parse(row.Unavailable is not null?"#FFA78F":row.Changed?"#A4D7B3":"#BDC8D8")}
            }})};
        var preview=new Grid{RowDefinitions=new RowDefinitions("Auto,*"),RowSpacing=5};preview.Children.Add(search);
        Grid.SetRow(rows,1);preview.Children.Add(rows);
        var section=StudioDialog.Section(T("GroupPlaybackPreview"),preview);
        Grid.SetColumn(section,2);columns.Children.Add(section);
        var status=new TextBlock{Name="GroupPlaybackStatus",TextWrapping=TextWrapping.Wrap,FontSize=12};
        var apply=new Button{Name="GroupPlaybackApply",Content=T("GroupPlaybackApply"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Name="GroupPlaybackCancel",Content=T("Cancel"),IsCancel=true};
        var footer=new StackPanel{Spacing=5,Children={status,new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={apply,cancel}}}};
        Grid.SetRow(footer,2);layout.Children.Add(footer);Content=layout;
        GroupAnimationPlaybackReview? review=null;
        string OnOff(bool value)=>T(value?"GroupPlaybackOn":"GroupPlaybackOff");
        string State(GroupAnimationPlaybackState state)=>EditorLocalization.Format("GroupPlaybackState",state.Rate,OnOff(state.Loop),
            OnOff(state.MotionOnly),OnOff(state.PingPong),OnOff(state.Reverse));
        string Describe(GroupAnimationPlaybackRow row)=>row.Unavailable is string blocked?T(blocked):
            row.Changed&&row.Before is {} before&&row.After is {} after?State(before)+"\n→ "+State(after):
            T("GroupPlaybackUnchanged");
        bool? Flag(ComboBox box)=>box.SelectedIndex switch{1=>true,2=>false,_=>null};
        void Filter()
        {
            var words=(search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            rows.ItemsSource=review?.Rows.Where(row=>words.All(word=>
                (row.EntityName+" "+row.ClipName+" "+row.EntityId.ToString("D")+" "+row.ClipId?.ToString("D")+" "+Describe(row))
                .Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray()??[];
        }
        void Refresh()
        {
            int? absolute=null,percent=null;
            rate.IsEnabled=rateMode.SelectedIndex!=0;
            if(rate.IsEnabled)
            {
                if(!int.TryParse(rate.Text,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out int value)||
                    (rateMode.SelectedIndex==1?value is <1 or >60:value is <25 or >400))
                {
                    review=null;rows.ItemsSource=Array.Empty<GroupAnimationPlaybackRow>();apply.IsEnabled=false;
                    status.Text=T(rateMode.SelectedIndex==1?"GroupPlaybackFpsHint":"GroupPlaybackPercentHint");return;
                }
                if(rateMode.SelectedIndex==1)absolute=value;else percent=value;
            }
            try
            {
                review=GroupAnimationPlaybackPlan.Review(selected,new((GroupAnimationPlaybackScope)Math.Max(0,scope.SelectedIndex),absolute,percent,
                    Flag(loop),Flag(motion),Flag(pingPong),Flag(reverse)),hidden);
                status.Text=EditorLocalization.Format("GroupPlaybackSummary",review.Changes.Count,review.ChangedClips,review.Skipped);
                apply.IsEnabled=review.Changes.Count>0;
                Filter();
            }
            catch(Exception error)
            {
                review=null;rows.ItemsSource=Array.Empty<GroupAnimationPlaybackRow>();apply.IsEnabled=false;status.Text=error.Message;
            }
        }
        scope.SelectionChanged+=(_,_)=>Refresh();
        rateMode.SelectionChanged+=(_,_)=>{
            if(rateMode.SelectedIndex==1)rate.Text="12";
            else if(rateMode.SelectedIndex==2)rate.Text="100";
            Refresh();
        };
        rate.TextChanged+=(_,_)=>Refresh();
        foreach(var box in new[]{loop,motion,pingPong,reverse})box.SelectionChanged+=(_,_)=>Refresh();
        search.TextChanged+=(_,_)=>Filter();
        apply.Click+=(_,_)=>{if(review is {Changes.Count:>0})Close(review.Changes);};
        cancel.Click+=(_,_)=>Close(null);
        Refresh();
    }
}
