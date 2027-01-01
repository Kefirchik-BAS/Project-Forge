using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media.Imaging;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Collects a partial, atomic appearance edit without changing the material library or scene.</summary>
internal sealed class GroupAppearanceWindow : Window
{
    private sealed record Target(ForgeSceneEntity Entity, SceneSpritePresentation Appearance, Guid? Material);
    internal sealed record AppearanceReviewRow(Guid Id,string Name,ForgeSceneEntity Entity,SceneSpritePresentation Before,
        SceneSpritePresentation? After,bool Detach,string? Error,Control? Focus)
    {
        internal bool Changed=>After is {} pose&&Before!=pose;
    }
    private sealed record NumericField(string Name, string Label, int Min, int Max,
        Func<SceneSpritePresentation, int> Read, Func<SceneSpritePresentation, int, SceneSpritePresentation> Write);

    private static readonly NumericField[] Fields =
    [
        new("Opacity", "SpriteOpacityLabel", 0, 100, p => p.OpacityPercent, (p, v) => p with { OpacityPercent = v }),
        new("ParallaxX", "SpriteParallaxXLabel", 0, 200, p => p.ParallaxXPercent, (p, v) => p with { ParallaxXPercent = v }),
        new("ParallaxY", "SpriteParallaxYLabel", 0, 200, p => p.ParallaxYPercent, (p, v) => p with { ParallaxYPercent = v }),
        new("RenderLayer", "SpriteRenderLayerLabel", -1000, 1000, p => p.RenderLayer, (p, v) => p with { RenderLayer = v }),
        new("SortOffset", "SpriteSortOffsetLabel", -10000, 10000, p => p.SortOffsetY, (p, v) => p with { SortOffsetY = v })
    ];

    private readonly Target[] _targets;
    private readonly bool _pinned;
    private AppearanceReviewRow[] _review=[];
    private ListBox? _reviewList;
    private TextBox? _reviewSearch;
    private TextBlock? _reviewSummary;
    private PreviewSwatch? _beforeView,_afterView;
    private AppearanceReviewRow? _selectedReview;
    private ProjectBitmapCache? _bitmapCache;
    private bool _filling;
    private Button? _drawOrder;
    private readonly TextBox[] _numbers;
    private readonly TextBox _tint = new() { Name = "GroupAppearanceTint", MaxLength = 7 };
    private readonly ComboBox _blend = new() { Name = "GroupAppearanceBlend", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _mirrorX = new() { Name = "GroupAppearanceMirrorX", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _mirrorY = new() { Name = "GroupAppearanceMirrorY", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _detach = new() { Name = "GroupAppearanceDetach" };
    private readonly TextBlock _error = new() { Name = "GroupAppearanceError", Foreground = Brushes.Salmon, TextWrapping = TextWrapping.Wrap };
    private readonly Button _apply = new() { Name = "GroupAppearanceApply", IsEnabled = false, IsDefault = true };

    /// <summary>Show common/mixed values; an empty field or first combo option preserves each object's current setting.</summary>
    internal GroupAppearanceWindow(ForgeSceneEntity[] entities, bool pinned = false,string? directory=null,Action? requestDrawOrder=null)
    {
        _pinned=pinned;
        _targets = entities.Select(e => new Target(e, SceneSpritePresentation.Read(e) ?? SceneSpritePresentation.Default,
            SceneMaterials.Read(e))).ToArray();
        string T(string key) => EditorLocalization.Get(key);
        Title = T(pinned ? "PinnedAppearanceTitle" : "GroupAppearanceTitle"); Width = pinned?540:900; Height = 680; MinWidth = pinned?480:720; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Spacing = 9 };
        panel.Children.Add(new TextBlock { Text = pinned ? EditorLocalization.Format("PinnedAppearanceTarget", entities.Single().Name) : EditorLocalization.Format("GroupTransformCount", entities.Length), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold });
        panel.Children.Add(new TextBlock { Text = T(pinned ? "PinnedAppearanceHelp" : "GroupAppearanceHelp"), TextWrapping = TextWrapping.Wrap });
        void Row(string key, Control control)
        {
            string label = T(key);
            Avalonia.Automation.AutomationProperties.SetName(control, label);
            var row = new Grid { ColumnDefinitions = new(pinned?"205,*":"150,*"), ColumnSpacing = 8 };
            row.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(control, 1); row.Children.Add(control); panel.Children.Add(row);
        }
        _numbers = Fields.Select(field => new TextBox { Name = "GroupAppearance" + field.Name,
            PlaceholderText = Hint(_targets.Select(t => field.Read(t.Appearance).ToString(CultureInfo.InvariantCulture))) }).ToArray();
        for (int i = 0; i < Fields.Length; i++)
        {
            var field = Fields[i]; var input = _numbers[i];
            ToolTip.SetTip(input, EditorLocalization.Format("GroupAppearanceRange", field.Min, field.Max) + " " + T("InspectorNumericExpressionHelp"));
            Row(field.Label, input);
        }
        _tint.PlaceholderText = Hint(_targets.Select(t => t.Appearance.TintRgb.ToString("X6", CultureInfo.InvariantCulture)));
        if (pinned)
        {
            Avalonia.Automation.AutomationProperties.SetName(_tint, T("SpriteTintLabel"));
            Row("SpriteTintLabel", ForgeColorPicker.Row(this, _tint, _targets.Single().Appearance.TintRgb));
        }
        else Row("SpriteTintLabel", ForgeColorPicker.Row(this,_tint,_targets.Select(t=>t.Appearance.TintRgb).Distinct().Take(2).Count()==1?_targets[0].Appearance.TintRgb:0xFFFFFF));
        SetOptions(_blend, _targets.Select(t => t.Appearance.BlendMode == 0 ? T("SpriteBlendNormal") : T("SpriteBlendAdditive")),
            T("SpriteBlendNormal"), T("SpriteBlendAdditive"));
        SetOptions(_mirrorX, _targets.Select(t => T(t.Appearance.MirrorX ? "GroupAppearanceOn" : "GroupAppearanceOff")),
            T("GroupAppearanceOff"), T("GroupAppearanceOn"));
        SetOptions(_mirrorY, _targets.Select(t => T(t.Appearance.MirrorY ? "GroupAppearanceOn" : "GroupAppearanceOff")),
            T("GroupAppearanceOff"), T("GroupAppearanceOn"));
        Row("SpriteBlendLabel", _blend); Row("SpriteMirrorX", _mirrorX); Row("SpriteMirrorY", _mirrorY);
        int linked = _targets.Count(t => t.Material.HasValue);
        _detach.IsVisible = linked > 0;
        _detach.Content = new TextBlock { Text = EditorLocalization.Format("GroupAppearanceDetach", linked), TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(_detach);
        var layout = new Grid { Margin = new Thickness(12), RowDefinitions = new("*,Auto,Auto"), RowSpacing = 8 };
        var settingsScroll=new ScrollViewer { Content = panel, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        if(pinned)layout.Children.Add(settingsScroll);
        else
        {
            if(directory is not null)_bitmapCache=new ProjectBitmapCache(directory,64L*1024*1024,true);
            var presets=new WrapPanel{Orientation=Orientation.Horizontal};
            void Preset(string key,Action set)
            {
                var button=new Button{Name=key,Content=T(key),Margin=new Thickness(3)};
                button.Click+=(_,_)=>{_filling=true;try{Clear();set();}finally{_filling=false;RefreshApply();}};
                presets.Children.Add(button);
            }
            void Clear(){foreach(var input in _numbers.Append(_tint))input.Text="";_blend.SelectedIndex=_mirrorX.SelectedIndex=_mirrorY.SelectedIndex=0;_detach.IsChecked=false;}
            Preset("GroupAppearancePresetDecor",()=>_numbers[0].Text="60");
            Preset("GroupAppearancePresetBackground",()=>{_numbers[1].Text="50";_numbers[2].Text="50";});
            Preset("GroupAppearancePresetGlow",()=>{_numbers[0].Text="100";_blend.SelectedIndex=2;});
            Preset("GroupAppearancePresetNeutral",()=>{
                _numbers[0].Text=_numbers[1].Text=_numbers[2].Text="100";_numbers[3].Text=_numbers[4].Text="0";
                _tint.Text="FFFFFF";_blend.SelectedIndex=1;_mirrorX.SelectedIndex=_mirrorY.SelectedIndex=1;
            });
            Preset("GroupAppearancePresetClear",()=>{});
            panel.Children.Insert(2,new TextBlock{Text=T("GroupAppearancePresets"),FontWeight=FontWeight.SemiBold});
            panel.Children.Insert(3,presets);
            if(requestDrawOrder is {} openOrder)
            {
                var drawOrder=new Button{Name="GroupAppearanceDrawOrder",Content=T("GroupDrawOrderTitle"),
                    HorizontalAlignment=HorizontalAlignment.Stretch};
                _drawOrder=drawOrder;
                ToolTip.SetTip(drawOrder,T("GroupDrawOrderAppearanceHelp"));
                drawOrder.Click+=(_,_)=>{if(DrawOrderDraftEmpty()){openOrder();Close();}};
                panel.Children.Insert(4,drawOrder);
            }
            var split=new Grid{ColumnDefinitions=new("350,6,*"),ColumnSpacing=6};
            split.ColumnDefinitions[0].MinWidth=285;split.ColumnDefinitions[2].MinWidth=290;
            split.Children.Add(StudioDialog.Section(T("GroupAppearanceTitle"),settingsScroll));StudioDialog.Divider(split,1,0,"GroupAppearanceDivider");
            _reviewSearch=new TextBox{Name="GroupAppearanceSearch",PlaceholderText=T("GroupGeometrySearch")};
            _reviewSummary=new TextBlock{Name="GroupAppearanceReviewSummary",TextWrapping=TextWrapping.Wrap,FontSize=12};
            _reviewList=new ListBox{Name="GroupAppearanceRows",
                ItemTemplate=new FuncDataTemplate<AppearanceReviewRow>((row,_)=>row is null?null:
                    new StackPanel{Spacing=3,Margin=new Thickness(3),Children={
                        new TextBlock{Text=row.Name+" · "+row.Id.ToString("N")[..8],FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                        new TextBlock{Text=RowDescription(row),TextWrapping=TextWrapping.Wrap,FontSize=11,
                            Foreground=row.Error is not null?Brushes.Gold:row.Changed?Brushes.MediumAquamarine:Brushes.Gray}}})};
            _beforeView=new PreviewSwatch(_bitmapCache,()=>_selectedReview, false){Width=100,Height=88};
            _afterView=new PreviewSwatch(_bitmapCache,()=>_selectedReview, true){Width=100,Height=88};
            var images=new StackPanel{Orientation=Orientation.Horizontal,Spacing=14,HorizontalAlignment=HorizontalAlignment.Center,
                Children={new StackPanel{Children={new TextBlock{Text=T("TileOrientationBefore"),HorizontalAlignment=HorizontalAlignment.Center},_beforeView}},
                    new StackPanel{Children={new TextBlock{Text=T("TileOrientationAfter"),HorizontalAlignment=HorizontalAlignment.Center},_afterView}}}};
            var right=new Grid{RowDefinitions=new("Auto,Auto,Auto,Auto,*"),RowSpacing=5,Children={images}};
            var imageHint=new TextBlock{Text=T("GroupAppearancePreviewHint"),TextWrapping=TextWrapping.Wrap,FontSize=11,Opacity=.8};
            Grid.SetRow(imageHint,1);right.Children.Add(imageHint);Grid.SetRow(_reviewSearch,2);right.Children.Add(_reviewSearch);
            Grid.SetRow(_reviewSummary,3);right.Children.Add(_reviewSummary);Grid.SetRow(_reviewList,4);right.Children.Add(_reviewList);
            var section=StudioDialog.Section(T("GroupAppearancePreview"),right);Grid.SetColumn(section,2);split.Children.Add(section);layout.Children.Add(split);
            _reviewSearch.TextChanged+=(_,_)=>FilterReview();
            _reviewList.SelectionChanged+=(_,_)=>{_selectedReview=_reviewList?.SelectedItem as AppearanceReviewRow;
                _beforeView?.InvalidateVisual();_afterView?.InvalidateVisual();};
            Closed+=(_,_)=>{_beforeView?.Dispose();_afterView?.Dispose();_bitmapCache?.Dispose();};
        }
        Grid.SetRow(_error, 1); layout.Children.Add(_error);
        _apply.Content = T("SpritePresentationApply"); _apply.Click += (_, _) => Apply();
        var cancel = new Button { Name = "GroupAppearanceCancel", Content = T("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { _apply, cancel } };
        Grid.SetRow(buttons, 2); layout.Children.Add(buttons); Content = layout;
        foreach (var input in _numbers.Append(_tint)) input.TextChanged += (_, _) => RefreshApply();
        foreach (var combo in new[] { _blend, _mirrorX, _mirrorY }) combo.SelectionChanged += (_, _) => RefreshApply();
        _detach.IsCheckedChanged += (_, _) => RefreshApply();
        Opened += (_, _) => _numbers[0].Focus();
        RefreshApply();
    }

    /// <summary>Describe a common value or mixed selection without putting an editable value in the input.</summary>
    private static string Hint(IEnumerable<string> values)
    {
        var unique = values.Distinct().Take(2).ToArray();
        return unique.Length == 1 ? EditorLocalization.Format("GroupTransformCurrent", unique[0])
            : EditorLocalization.Get("GroupTransformMixed");
    }

    /// <summary>The first option is a neutral keep command even when every member has the same value.</summary>
    private static void SetOptions(ComboBox combo, IEnumerable<string> values, string off, string on)
    {
        combo.ItemsSource = new[] { EditorLocalization.Format("GroupAppearanceKeep", Hint(values)), off, on };
        combo.SelectedIndex = 0;
    }

    /// <summary>Do not discard even a numerically equivalent or invalid unsubmitted appearance draft when changing tools.</summary>
    private bool DrawOrderDraftEmpty()=>_numbers.Append(_tint).All(f=>string.IsNullOrWhiteSpace(f.Text))&&
        _blend.SelectedIndex==0&&_mirrorX.SelectedIndex==0&&_mirrorY.SelectedIndex==0&&_detach.IsChecked!=true;

    /// <summary>Only actual field choices enable apply; permission to detach by itself is not a request to edit.</summary>
    private void RefreshApply()
    {
        if(_filling)return;
        if(_drawOrder is not null)_drawOrder.IsEnabled=DrawOrderDraftEmpty();
        _error.Text = "";
        _apply.IsEnabled = _numbers.Append(_tint).Any(f => !string.IsNullOrWhiteSpace(f.Text)) ||
            _blend.SelectedIndex > 0 || _mirrorX.SelectedIndex > 0 || _mirrorY.SelectedIndex > 0;
        if(_pinned)return;
        _review=Review();
        _error.Text=_review.FirstOrDefault(row=>row.Error is not null)?.Error??"";
        FilterReview();
    }

    /// <summary>Show exact field changes and material detachment, with all targets evaluated and a bounded visible list.</summary>
    private void FilterReview()
    {
        if(_reviewList is null||_reviewSummary is null)return;
        var q=_reviewSearch?.Text?.Trim()??"";
        var prior=_selectedReview?.Id;
        var filtered=q.Length==0?_review:_review.Where(row=>(row.Name+" "+row.Id.ToString("D")+" "+RowDescription(row)).Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();
        _reviewList.ItemsSource=filtered.Take(256).ToArray();
        _reviewList.SelectedItem=filtered.Take(256).FirstOrDefault(row=>row.Id==prior)??filtered.FirstOrDefault();
        _reviewSummary.Text=EditorLocalization.Format("GroupAppearanceReviewCount",_review.Count(row=>row.Changed&&row.Error is null),
            _review.Count(row=>row.Detach),_review.Count(row=>row.Error is not null),Math.Min(filtered.Length,256),filtered.Length);
    }

    private static string RowDescription(AppearanceReviewRow row)
    {
        string T(string key)=>EditorLocalization.Get(key);
        if(row.Error is not null)return row.Error;
        if(row.After is not {} after||after==row.Before)return T("GroupEntityUnchanged");
        var before=row.Before;var lines=new List<string>();
        foreach(var field in Fields)if(field.Read(before)!=field.Read(after))
            lines.Add(T(field.Label)+": "+field.Read(before)+" → "+field.Read(after));
        if(before.TintRgb!=after.TintRgb)lines.Add(T("SpriteTintLabel")+": #"+before.TintRgb.ToString("X6")+" → #"+after.TintRgb.ToString("X6"));
        if(before.BlendMode!=after.BlendMode)lines.Add(T("SpriteBlendLabel")+": "+T(before.IsAdditive?"SpriteBlendAdditive":"SpriteBlendNormal")+
            " → "+T(after.IsAdditive?"SpriteBlendAdditive":"SpriteBlendNormal"));
        if(before.MirrorX!=after.MirrorX)lines.Add(T("SpriteMirrorX")+": "+T(after.MirrorX?"GroupAppearanceOn":"GroupAppearanceOff"));
        if(before.MirrorY!=after.MirrorY)lines.Add(T("SpriteMirrorY")+": "+T(after.MirrorY?"GroupAppearanceOn":"GroupAppearanceOff"));
        if(row.Detach)lines.Add(T("GroupAppearanceReviewDetach"));
        return string.Join(" · ",lines);
    }

    /// <summary>Use the shared numeric grammar, but require an integer result in each field's authored range.</summary>
    private static bool TryInteger(string? text, int current, int min, int max, out int result)
    {
        result = current;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!InspectorNumberExpression.TryEvaluate(text, current, out double value) ||
            value < min || value > max || value != Math.Truncate(value)) return false;
        result = (int)value;
        return true;
    }

    /// <summary>Apply a tri-state mirror choice without modifying the other axis.</summary>
    private static int Mirror(int flags, int bit, int choice) => choice switch
    {
        1 => flags & ~bit, 2 => flags | bit, _ => flags
    };

    /// <summary>Compute exact numeric/tint/material outcomes for every member without constructing authored entities.</summary>
    private AppearanceReviewRow[] Review()
    {
        int? tint=null;bool badTint=false;
        if(!string.IsNullOrWhiteSpace(_tint.Text))
        {
            if(SceneSpritePresentation.TryParseTint(_tint.Text,out int rgb))tint=rgb;else badTint=true;
        }
        var result=new List<AppearanceReviewRow>(_targets.Length);
        foreach(var target in _targets)
        {
            var before=target.Appearance;var next=before;string? error=null;Control? focus=null;
            if(badTint){error=EditorLocalization.Get("GroupAppearanceInvalidTint");focus=_tint;}
            else for(int i=0;i<Fields.Length;i++)
            {
                var field=Fields[i];
                if(!TryInteger(_numbers[i].Text,field.Read(before),field.Min,field.Max,out int value))
                {error=EditorLocalization.Format("GroupTransformInvalid",target.Entity.Name,EditorLocalization.Get(field.Label));focus=_numbers[i];break;}
                next=field.Write(next,value);
            }
            if(error is not null){result.Add(new(target.Entity.Id,target.Entity.Name,target.Entity,before,null,false,error,focus));continue;}
            next=next with{TintRgb=tint??next.TintRgb,BlendMode=_blend.SelectedIndex>0?_blend.SelectedIndex-1:next.BlendMode,
                MirrorFlags=Mirror(Mirror(next.MirrorFlags,1,_mirrorX.SelectedIndex),2,_mirrorY.SelectedIndex)};
            bool sharedChanged=target.Material.HasValue&&(before.TintRgb!=next.TintRgb||before.OpacityPercent!=next.OpacityPercent||before.BlendMode!=next.BlendMode);
            if(sharedChanged&&_detach.IsChecked!=true)
            {error=EditorLocalization.Format("GroupAppearanceMaterialProtected",target.Entity.Name);focus=_detach;}
            result.Add(new(target.Entity.Id,target.Entity.Name,target.Entity,before,next,sharedChanged&&error is null,error,focus));
        }
        return result.ToArray();
    }

    /// <summary>Recompute the complete plan on Apply; one invalid member blocks all changes.</summary>
    private void Apply()
    {
        if(!_apply.IsEnabled)return;
        var rows=Review();
        if(rows.FirstOrDefault(row=>row.Error is not null) is {} invalid)
        {_error.Text=invalid.Error;invalid.Focus?.Focus();return;}
        var changes=new Dictionary<Guid,ForgeSceneEntity>();
        foreach(var row in rows.Where(row=>row.Changed))
        {
            var updated=row.After!.Value.Write(row.Entity);
            changes.Add(row.Id,row.Detach?SceneMaterials.Detach(updated):updated);
        }
        _apply.IsEnabled=false;Close(changes);
    }

    /// <summary>Local source crop, actual CPU tint, independent opacity and sprite reflection; no scene or material library write.</summary>
    private sealed class PreviewSwatch(ProjectBitmapCache? cache,Func<AppearanceReviewRow?> selected,bool after):Control,IDisposable
    {
        private readonly SpriteTintCache tint=new(32L*1024*1024,24);
        public override void Render(DrawingContext context)
        {
            base.Render(context);var bounds=new Rect(Bounds.Size);context.DrawRectangle(new SolidColorBrush(Color.Parse("#242A34")),null,bounds);
            if(selected() is not {} row||(after?row.After:row.Before) is not {} appearance)return;
            var dest=bounds.Deflate(5);
            if(ForgeSceneSprite2D.ReadAssetPath(row.Entity) is string path&&cache?.Get(path) is {} image)
            {
                tint.BeginFrame();
                if(tint.Get(image,appearance.TintRgb) is {} colored)
                {
                    var crop=SceneSpriteRegion.Read(row.Entity);
                    double w=crop?.Width??colored.PixelSize.Width,h=crop?.Height??colored.PixelSize.Height;
                    double fitted=Math.Min(dest.Width/w,dest.Height/h);
                    if(double.IsFinite(fitted)&&fitted>0)
                    {
                        var fittedRect=new Rect(dest.X+(dest.Width-w*fitted)/2,dest.Y+(dest.Height-h*fitted)/2,w*fitted,h*fitted);
                        using(context.PushOpacity(appearance.Opacity))TileMapCanvas.DrawTile(context,colored,fittedRect,crop,
                            new TileOrientation(0,appearance.MirrorX,appearance.MirrorY));
                    }
                    tint.EndFrame();return;
                }
                tint.EndFrame();
            }
            var rgb=appearance.TintRgb;
            context.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)appearance.AlphaByte,(byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb)),null,dest.Deflate(12));
        }
        public void Dispose()=>tint.Dispose();
    }
}
