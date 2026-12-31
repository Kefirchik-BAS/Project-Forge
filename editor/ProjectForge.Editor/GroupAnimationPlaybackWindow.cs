using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace ProjectForge.Editor;

/// <summary>Review clip-by-clip playback edits before the existing group transaction writes a single scene revision.</summary>
internal sealed class GroupAnimationPlaybackWindow : Window
{
    internal GroupAnimationPlaybackWindow(ForgeSceneEntity[] selected,IReadOnlySet<Guid> hidden,string? directory=null)
    {
        string T(string key)=>EditorLocalization.Get(key);
        Title=T("GroupPlaybackTitle");Name="GroupAnimationPlaybackWindow";Width=940;Height=700;MinWidth=730;MinHeight=500;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var layout=new Grid{Margin=new Thickness(14),RowDefinitions=new RowDefinitions("Auto,*,Auto"),RowSpacing=8};
        layout.Children.Add(new TextBlock{Text=T("GroupPlaybackHelp"),TextWrapping=TextWrapping.Wrap,FontSize=12});
        var columns=new Grid{ColumnDefinitions=new ColumnDefinitions("310,6,*"),ColumnSpacing=5};
        columns.ColumnDefinitions[0].MinWidth=235;columns.ColumnDefinitions[2].MinWidth=330;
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
        bool filling=false;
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
        // Only the chosen clip is played in the local preview. It never advances game state, transitions or scripts.
        ProjectBitmapCache? cache=directory is null?null:new ProjectBitmapCache(directory,64L*1024*1024,true);
        SpriteAnimationCursor? beforeCursor=null,afterCursor=null;
        var originalView=new ClipFramePreview(cache,()=>beforeCursor){Name="GroupPlaybackBeforeFrame",Width=110,Height=88};
        var proposedView=new ClipFramePreview(cache,()=>afterCursor){Name="GroupPlaybackAfterFrame",Width=110,Height=88};
        var beforeLabel=new TextBlock{Name="GroupPlaybackBeforeInfo",HorizontalAlignment=HorizontalAlignment.Center,FontSize=11};
        var afterLabel=new TextBlock{Name="GroupPlaybackAfterInfo",HorizontalAlignment=HorizontalAlignment.Center,FontSize=11};
        StackPanel Card(string label,Control image,Control info)=>new(){Spacing=3,Children={new TextBlock{Text=T(label),HorizontalAlignment=HorizontalAlignment.Center},image,info}};
        var images=new StackPanel{Spacing=15,Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,
            Children={Card("TileOrientationBefore",originalView,beforeLabel),Card("TileOrientationAfter",proposedView,afterLabel)}};
        var play=new Button{Name="GroupPlaybackPreviewPlay",Content=T("GroupPlaybackPreviewPlay"),IsEnabled=false};
        var restart=new Button{Name="GroupPlaybackPreviewRestart",Content=T("GroupPlaybackPreviewRestart"),IsEnabled=false};
        var moving=new CheckBox{Name="GroupPlaybackPreviewMoving",Content=T("GroupPlaybackPreviewMoving"),IsChecked=true};
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1.0/30)};
        var clock=new System.Diagnostics.Stopwatch();long lastTick=0;
        var controls=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,Children={play,restart,moving}};
        foreach(var element in controls.Children)element.Margin=new Thickness(3);
        var visual=new StackPanel{Spacing=4,Children={images,controls,new TextBlock{Text=T("GroupPlaybackPreviewNote"),TextWrapping=TextWrapping.Wrap,FontSize=11,Opacity=.8}}};
        var preview=new Grid{RowDefinitions=new RowDefinitions("Auto,Auto,*"),RowSpacing=5};preview.Children.Add(visual);
        Grid.SetRow(search,1);preview.Children.Add(search);Grid.SetRow(rows,2);preview.Children.Add(rows);
        void Paint()
        {
            originalView.InvalidateVisual();proposedView.InvalidateVisual();
            string Info(SpriteAnimationCursor? cursor)=>cursor is null?"—":EditorLocalization.Format("GroupPlaybackPreviewFrame",
                cursor.CurrentIndex+1,cursor.FrameCount,cursor.DurationSeconds.ToString("0.###",System.Globalization.CultureInfo.CurrentCulture));
            beforeLabel.Text=Info(beforeCursor);afterLabel.Text=Info(afterCursor);
            ToolTip.SetTip(originalView,beforeCursor?.CurrentVisual.Label);ToolTip.SetTip(proposedView,afterCursor?.CurrentVisual.Label);
        }
        void Stop(){timer.Stop();clock.Stop();play.Content=T("GroupPlaybackPreviewPlay");}
        void ResetPreview()
        {
            Stop();beforeCursor=afterCursor=null;
            if(rows.SelectedItem is GroupAnimationPlaybackRow row&&row.ClipId is Guid id&&
                selected.FirstOrDefault(e=>e.Id==row.EntityId) is {} entity&&SceneAnimationLibrary.Read(entity)?.Find(id)?.Clip is {} before)
            {
                beforeCursor=new SpriteAnimationCursor(before);
                if(row.After is {} state)afterCursor=new SpriteAnimationCursor(before with{FramesPerSecond=state.Rate,Loop=state.Loop,
                    MotionOnly=state.MotionOnly,PingPong=state.PingPong,Reverse=state.Reverse});
            }
            play.IsEnabled=restart.IsEnabled=beforeCursor is not null||afterCursor is not null;Paint();
        }
        rows.SelectionChanged+=(_,_)=>ResetPreview();
        timer.Tick+=(_,_)=>{
            long tick=(long)(clock.Elapsed.TotalSeconds*60),amount=tick-lastTick;
            if(amount<=0)return;lastTick=tick;
            var oldBefore=beforeCursor?.CurrentIndex;var oldAfter=afterCursor?.CurrentIndex;
            beforeCursor?.Advance((uint)Math.Min(amount,60),moving.IsChecked==true);
            afterCursor?.Advance((uint)Math.Min(amount,60),moving.IsChecked==true);
            if(oldBefore!=beforeCursor?.CurrentIndex||oldAfter!=afterCursor?.CurrentIndex)Paint();
            if((beforeCursor is null||beforeCursor.Finished)&&(afterCursor is null||afterCursor.Finished))Stop();
        };
        play.Click+=(_,_)=>{
            if(timer.IsEnabled){Stop();return;}
            if((beforeCursor is null||beforeCursor.Finished)&&(afterCursor is null||afterCursor.Finished))
            {beforeCursor?.Restart();afterCursor?.Restart();Paint();}
            lastTick=0;clock.Restart();timer.Start();play.Content=T("GroupPlaybackPreviewPause");
        };
        restart.Click+=(_,_)=>{beforeCursor?.Restart();afterCursor?.Restart();Paint();};
        moving.IsCheckedChanged+=(_,_)=>{beforeCursor?.Restart();afterCursor?.Restart();Paint();};
        Closed+=(_,_)=>{Stop();cache?.Dispose();};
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
            var previous=rows.SelectedItem as GroupAnimationPlaybackRow;
            var found=review?.Rows.Where(row=>words.All(word=>
                (row.EntityName+" "+row.ClipName+" "+row.EntityId.ToString("D")+" "+row.ClipId?.ToString("D")+" "+Describe(row))
                .Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray()??[];
            rows.ItemsSource=found;
            rows.SelectedItem=found.FirstOrDefault(row=>row.EntityId==previous?.EntityId&&row.ClipId==previous?.ClipId)
                ??found.FirstOrDefault(row=>row.Before is not null)??found.FirstOrDefault();
            ResetPreview();
        }
        void Refresh()
        {
            if(filling)return;
            int? absolute=null,percent=null;
            rate.IsEnabled=rateMode.SelectedIndex!=0;
            if(rate.IsEnabled)
            {
                if(!int.TryParse(rate.Text,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out int value)||
                    (rateMode.SelectedIndex==1?value is <1 or >60:value is <25 or >400))
                {
                    review=null;rows.ItemsSource=Array.Empty<GroupAnimationPlaybackRow>();ResetPreview();apply.IsEnabled=false;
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
            if(filling)return;
            if(rateMode.SelectedIndex==1)rate.Text="12";
            else if(rateMode.SelectedIndex==2)rate.Text="100";
            Refresh();
        };
        rate.TextChanged+=(_,_)=>Refresh();
        foreach(var box in new[]{loop,motion,pingPong,reverse})box.SelectionChanged+=(_,_)=>Refresh();
        search.TextChanged+=(_,_)=>Filter();
        apply.Click+=(_,_)=>{if(review is {Changes.Count:>0})Close(review.Changes);};
        cancel.Click+=(_,_)=>Close(null);
        var presets=new WrapPanel();
        void Preset(string key,Action set)
        {
            var button=new Button{Name=key,Content=T(key),Margin=new Thickness(3)};
            button.Click+=(_,_)=>{filling=true;try{set();}finally{filling=false;Refresh();}};
            presets.Children.Add(button);
        }
        Preset("GroupPlaybackHalfSpeed",()=>{rateMode.SelectedIndex=2;rate.Text="50";});
        Preset("GroupPlaybackNormalSpeed",()=>{rateMode.SelectedIndex=2;rate.Text="100";});
        Preset("GroupPlaybackDoubleSpeed",()=>{rateMode.SelectedIndex=2;rate.Text="200";});
        Preset("GroupPlaybackLoopPreset",()=>loop.SelectedIndex=1);
        Preset("GroupPlaybackReversePreset",()=>reverse.SelectedIndex=1);
        Preset("GroupPlaybackReset",()=>{rateMode.SelectedIndex=loop.SelectedIndex=motion.SelectedIndex=pingPong.SelectedIndex=reverse.SelectedIndex=0;});
        settings.Children.Insert(0,new TextBlock{Text=T("GroupAppearancePresets"),FontWeight=FontWeight.SemiBold});
        settings.Children.Insert(1,presets);
        Refresh();
    }
    /// <summary>Show the original bitmap and atlas region with preserved aspect ratio; no scene rendering or game state.</summary>
    private sealed class ClipFramePreview(ProjectBitmapCache? cache,Func<SpriteAnimationCursor?> cursor):Control
    {
        public override void Render(DrawingContext dc)
        {
            base.Render(dc);var bounds=new Rect(Bounds.Size);dc.DrawRectangle(Brush.Parse("#191E27"),null,bounds);
            if(cursor()?.CurrentVisual is not {} frame||cache?.Get(frame.Path) is not {} bitmap)return;
            double w=frame.Region?.Width??bitmap.PixelSize.Width,h=frame.Region?.Height??bitmap.PixelSize.Height;
            var dest=bounds.Deflate(5);double fit=Math.Min(dest.Width/w,dest.Height/h);
            if(!double.IsFinite(fit)||fit<=0)return;
            TileMapCanvas.DrawTile(dc,bitmap,new Rect(dest.X+(dest.Width-w*fit)/2,dest.Y+(dest.Height-h*fit)/2,w*fit,h*fit),frame.Region);
        }
    }
}
