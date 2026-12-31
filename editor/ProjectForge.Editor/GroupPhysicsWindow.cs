using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Collects group collision-filter and dynamic-body edits without adding or changing the kind of any collider.</summary>
internal sealed class GroupPhysicsWindow : Window
{
    private sealed record Target(ForgeSceneEntity Entity, SceneBox2D Box);
    private sealed record Field(string Name, string Label, double Min, double Max,
        Func<SceneBox2D, double> Read, Func<SceneBox2D, double, SceneBox2D> Write);

    private static readonly Field[] Fields =
    [
        new("Density", "BodyDensity", 0.01, 1000, b => b.Density, (b, v) => b with { Density = v }),
        new("Friction", "BodyFriction", 0, 10, b => b.Friction, (b, v) => b with { Friction = v }),
        new("Bounce", "BodyBounce", 0, 1, b => b.Bounce, (b, v) => b with { Bounce = v }),
        new("Gravity", "BodyGravity", -100, 100, b => b.Gravity, (b, v) => b with { Gravity = v }),
        new("LinearDamping", "BodyLinearDamping", 0, 100, b => b.LinearDamping, (b, v) => b with { LinearDamping = v }),
        new("AngularDamping", "BodyAngularDamping", 0, 100, b => b.AngularDamping, (b, v) => b with { AngularDamping = v }),
        new("InitialVelocityX", "BodyInitialVelocityX", -10000, 10000, b => b.InitialVelocityX, (b,v) => b with { InitialVelocityX = v }),
        new("InitialVelocityY", "BodyInitialVelocityY", -10000, 10000, b => b.InitialVelocityY, (b,v) => b with { InitialVelocityY = v }),
        new("InitialAngularVelocity", "BodyInitialAngularVelocity", -10000, 10000, b => b.InitialAngularVelocity, (b,v) => b with { InitialAngularVelocity = v }),
        new("JumpSpeed", "JumpSpeedLabel", 0.1, 30, b=>b.JumpSpeed,(b,v)=>b with{JumpSpeed=v})
    ];

    internal sealed record ReviewRow(Guid Id,string Name,string Details,bool Changed,bool Missing);
    private readonly Target[] _targets;
    private readonly ForgeSceneEntity[] _entities;
    private readonly TextBox _search=new(){Name="GroupPhysicsSearch"};
    private readonly TextBlock _reviewSummary=new(){Name="GroupPhysicsReviewSummary",TextWrapping=TextWrapping.Wrap};
    private readonly ListBox _reviewList=new(){Name="GroupPhysicsReviewRows",ItemTemplate=new FuncDataTemplate<ReviewRow>((row,_)=>row is null?null:
        new StackPanel{Spacing=3,Margin=new Thickness(3),Children={
            new TextBlock{Text=row.Name+" · "+row.Id.ToString("N")[..8],FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=row.Details,TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=Brush.Parse(row.Changed?"#A4D7B3":row.Missing?"#8792A2":"#BDC8D8")}
        }})};
    private ReviewRow[] _review=[];
    private bool _filling,_valid;
    private readonly ComboBox _layer = new() { Name = "GroupPhysicsLayer", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox[] _filters;
    private readonly TextBox[] _numbers;
    private readonly ComboBox _rotationLock = new() { Name = "GroupPhysicsRotationLock", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _platformer = new() { Name = "GroupPhysicsPlatformer", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _error = new() { Name = "GroupPhysicsError", Foreground = Brushes.Salmon, TextWrapping = TextWrapping.Wrap };
    private readonly Button _apply = new() { Name = "GroupPhysicsApply", IsEnabled = false, IsDefault = true };

    /// <summary>Count selected colliders and dynamic bodies explicitly; missing components are never created.</summary>
    internal GroupPhysicsWindow(ForgeSceneEntity[] entities)
    {
        _entities=entities;
        _targets = entities.Select(e => (Entity: e, Box: SceneBox2D.Read(e)))
            .Where(item => item.Box.HasValue).Select(item => new Target(item.Entity, item.Box!.Value)).ToArray();
        var dynamicTargets = _targets.Where(t => t.Box.Dynamic).ToArray();
        string T(string key) => EditorLocalization.Get(key);
        Title = T("GroupPhysicsTitle"); Width=940;Height=720;MinHeight=470;MinWidth=740;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock { Name = "GroupPhysicsCount",
            Text = EditorLocalization.Format("GroupPhysicsCount", entities.Length, _targets.Length, dynamicTargets.Length),
            FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = T("GroupPhysicsHelp"), TextWrapping = TextWrapping.Wrap });
        void Row(string label, Control control)
        {
            Avalonia.Automation.AutomationProperties.SetName(control, label);
            var row = new Grid { ColumnDefinitions = new("170,*"), ColumnSpacing = 8 };
            row.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(control, 1); row.Children.Add(control); panel.Children.Add(row);
        }
        _layer.ItemsSource = new[] { Keep(_targets.Select(t => t.Box.Layer.ToString(CultureInfo.InvariantCulture))) }
            .Concat(Enumerable.Range(1, 8).Select(i => i.ToString(CultureInfo.InvariantCulture))).ToArray();
        _layer.SelectedIndex = 0; _layer.IsEnabled = _targets.Length > 0;
        Row(T("ColliderLayer"), _layer);
        panel.Children.Add(new TextBlock { Text = T("ColliderFilter"), FontWeight = FontWeight.SemiBold });
        _filters = Enumerable.Range(0, 8).Select(bit =>
        {
            var combo = new ComboBox { Name = "GroupPhysicsFilter" + (bit + 1), HorizontalAlignment = HorizontalAlignment.Stretch,
                IsEnabled = _targets.Length > 0 };
            combo.ItemsSource = new[] { Keep(_targets.Select(t => T((t.Box.CollidesWith & (1 << bit)) != 0 ? "GroupAppearanceOn" : "GroupAppearanceOff"))),
                T("GroupAppearanceOff"), T("GroupAppearanceOn") };
            combo.SelectedIndex = 0; return combo;
        }).ToArray();
        var filterCommands = new WrapPanel();
        foreach (var (key, name, choice) in new[] {
            ("GroupPhysicsAll", "GroupPhysicsAll", 2), ("GroupPhysicsNone", "GroupPhysicsNone", 1), ("GroupPhysicsKeep", "GroupPhysicsKeep", 0) })
        {
            var button = new Button { Name = name, Content = T(key), IsEnabled = _targets.Length > 0, Margin = new Thickness(3) };
            button.Click += (_, _) => { _filling=true;try{foreach(var combo in _filters)combo.SelectedIndex=choice;}finally{_filling=false;RefreshApply();} };
            filterCommands.Children.Add(button);
        }
        panel.Children.Add(filterCommands);
        var masks=new Grid{ColumnDefinitions=new("*,*"),RowDefinitions=new("Auto,Auto,Auto,Auto"),ColumnSpacing=6,RowSpacing=5};
        for(int bit=0;bit<_filters.Length;bit++)
        {
            string label=EditorLocalization.Format("GroupPhysicsLayerNumber",bit+1);
            Avalonia.Automation.AutomationProperties.SetName(_filters[bit],label);
            var pair=new StackPanel{Spacing=2,Children={new TextBlock{Text=label,FontSize=11},_filters[bit]}};
            Grid.SetRow(pair,bit/2);Grid.SetColumn(pair,bit%2);masks.Children.Add(pair);
        }
        panel.Children.Add(masks);
        panel.Children.Add(new TextBlock { Text = EditorLocalization.Format("GroupPhysicsDynamic", dynamicTargets.Length),
            FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        _numbers = Fields.Select(field => new TextBox { Name = "GroupPhysics" + field.Name,
            IsEnabled = dynamicTargets.Length > 0, PlaceholderText = dynamicTargets.Length == 0 ? T("GroupPhysicsNoDynamic") :
                Hint(dynamicTargets.Select(t => field.Read(t.Box).ToString("R", CultureInfo.InvariantCulture))) }).ToArray();
        _rotationLock.ItemsSource = new[] { Keep(dynamicTargets.Select(t => T(t.Box.FixedRotation ? "GroupAppearanceOn" : "GroupAppearanceOff"))),
            T("GroupAppearanceOff"), T("GroupAppearanceOn") };
        _rotationLock.SelectedIndex=0;_rotationLock.IsEnabled=dynamicTargets.Length>0;
        _platformer.ItemsSource=new[]{Keep(dynamicTargets.Select(t=>T(t.Box.Platformer?"GroupAppearanceOn":"GroupAppearanceOff"))),T("GroupAppearanceOff"),T("GroupAppearanceOn")};
        _platformer.SelectedIndex=0;_platformer.IsEnabled=dynamicTargets.Length>0;
        var preset=new ComboBox{Name="GroupPhysicsPreset",ItemsSource=BodyMotionPresets.All,IsEnabled=dynamicTargets.Length>0,
            HorizontalAlignment=HorizontalAlignment.Stretch};
        var presetHelp=new TextBlock{Text=T("GroupPhysicsPresetHelp"),TextWrapping=TextWrapping.Wrap,FontSize=12};
        var presetFill=new Button{Name="GroupPhysicsPresetFill",Content=T("GroupPhysicsPresetFill"),IsEnabled=false};
        Row(T("GroupPhysicsPreset"),preset);panel.Children.Add(presetHelp);panel.Children.Add(presetFill);
        preset.SelectionChanged+=(_,_)=>{
            presetHelp.Text=preset.SelectedItem is BodyMotionPresets.Entry profile?profile.Description:T("GroupPhysicsPresetHelp");
            presetFill.IsEnabled=preset.SelectedItem is BodyMotionPresets.Entry;
        };
        presetFill.Click+=(_,_)=>{
            if(preset.SelectedItem is not BodyMotionPresets.Entry selected)return;
            var values=new Dictionary<string,double>{{"Density",selected.Density},{"Friction",selected.Friction},{"Bounce",selected.Bounce},
                {"Gravity",selected.Gravity},{"LinearDamping",selected.LinearDamping},{"AngularDamping",selected.AngularDamping},{"JumpSpeed",selected.JumpSpeed}};
            _filling=true;
            try
            {
                for(int i=0;i<Fields.Length;i++)if(values.TryGetValue(Fields[i].Name,out var amount))_numbers[i].Text=amount.ToString("R",CultureInfo.InvariantCulture);
                _rotationLock.SelectedIndex=selected.FixedRotation?2:1;_platformer.SelectedIndex=selected.Platformer?2:1;
            }
            finally{_filling=false;RefreshApply();}
        };
        for (int i = 0; i < Fields.Length; i++)
        {
            if(Fields[i].Name=="InitialVelocityX")
            {
                panel.Children.Add(new TextBlock{Text=T("GroupPhysicsMotionHeading"),FontWeight=FontWeight.SemiBold});
                panel.Children.Add(new TextBlock{Text=T("GroupPhysicsMotionHelp"),TextWrapping=TextWrapping.Wrap,FontSize=12});
                Row(T("BodyLock"),_rotationLock);
            }
            if(Fields[i].Name=="JumpSpeed")Row(T("BodyPlatform"),_platformer);
            var f = Fields[i]; var input = _numbers[i];
            ToolTip.SetTip(input, EditorLocalization.Format("GroupPhysicsRange", f.Min.ToString("R", CultureInfo.InvariantCulture),
                f.Max.ToString("R", CultureInfo.InvariantCulture)) + " " + T("InspectorNumericExpressionHelp"));
            Row(T(f.Label), input);
        }
        var layout = new Grid { Margin = new Thickness(12), RowDefinitions = new("*,Auto,Auto"), RowSpacing = 8 };
        var split=new Grid{ColumnDefinitions=new("380,6,*"),ColumnSpacing=6};
        split.ColumnDefinitions[0].MinWidth=295;split.ColumnDefinitions[2].MinWidth=300;
        split.Children.Add(StudioDialog.Section(T("GroupPhysicsTitle"),new ScrollViewer{Content=panel,
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled}));
        StudioDialog.Divider(split,1,0,"GroupPhysicsDivider");
        _search.PlaceholderText=T("GroupGeometrySearch");
        var right=new Grid{RowDefinitions=new("Auto,Auto,*"),RowSpacing=5,Children={_search}};
        Grid.SetRow(_reviewSummary,1);right.Children.Add(_reviewSummary);
        Grid.SetRow(_reviewList,2);right.Children.Add(_reviewList);
        var section=StudioDialog.Section(T("GroupVariationPreview"),right);Grid.SetColumn(section,2);split.Children.Add(section);
        layout.Children.Add(split);_search.TextChanged+=(_,_)=>FilterReview();
        Grid.SetRow(_error, 1); layout.Children.Add(_error);
        _apply.Content = T("SpritePresentationApply"); _apply.Click += (_, _) => Apply();
        var cancel = new Button { Name = "GroupPhysicsCancel", Content = T("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { _apply, cancel } };
        Grid.SetRow(buttons, 2); layout.Children.Add(buttons); Content = layout;
        _layer.SelectionChanged += (_, _) => RefreshApply();
        _rotationLock.SelectionChanged += (_, _) => RefreshApply();
        _platformer.SelectionChanged += (_, _) => RefreshApply();
        foreach (var combo in _filters) combo.SelectionChanged += (_, _) => RefreshApply();
        foreach (var input in _numbers) input.TextChanged += (_, _) => RefreshApply();
        RefreshApply();
    }

    /// <summary>Use exact common values or a mixed-value hint without creating an edit.</summary>
    private static string Hint(IEnumerable<string> values)
    {
        var unique = values.Distinct().Take(2).ToArray();
        return unique.Length == 1 ? EditorLocalization.Format("GroupTransformCurrent", unique[0])
            : EditorLocalization.Get("GroupTransformMixed");
    }

    /// <summary>First choice is neutral, independent of the displayed common/mixed value.</summary>
    private static string Keep(IEnumerable<string> values) => EditorLocalization.Format("GroupAppearanceKeep", Hint(values));

    /// <summary>Enable apply only for a chosen filter/layer or an editable nonempty body field.</summary>
    private void RefreshApply()
    {
        if(_filling)return;
        _error.Text = "";
        _apply.IsEnabled = _targets.Length > 0 && (_layer.SelectedIndex > 0 || _filters.Any(c => c.SelectedIndex > 0) ||
            _rotationLock.SelectedIndex>0 || _platformer.SelectedIndex>0 || _numbers.Any(n => n.IsEnabled && !string.IsNullOrWhiteSpace(n.Text)));
        _valid=TryPlan(out var changes,out var error,out _);_error.Text=error;
        BuildReview(_valid?changes:null);
    }

    /// <summary>Apply explicit per-bit choices, leaving all other collision filters unchanged.</summary>
    private int Filter(int previous)
    {
        for (int bit = 0; bit < _filters.Length; bit++)
            previous = _filters[bit].SelectedIndex switch { 1 => previous & ~(1 << bit), 2 => previous | (1 << bit), _ => previous };
        return previous;
    }

    /// <summary>Build a complete plan first; one invalid dynamic-body value rejects the entire group operation.</summary>
    private bool TryPlan(out Dictionary<Guid,SceneBox2D> changes,out string error,out TextBox? focus)
    {
        changes=new();error="";focus=null;
        foreach (var target in _targets)
        {
            var before = target.Box;
            var filterEdit = before with { Layer = _layer.SelectedIndex > 0 ? _layer.SelectedIndex : before.Layer,
                CollidesWith = Filter(before.CollidesWith) };
            var next = filterEdit;
            if (before.Dynamic)
            {
                next=next with{FixedRotation=_rotationLock.SelectedIndex switch{1=>false,2=>true,_=>next.FixedRotation},
                    Platformer=_platformer.SelectedIndex switch{1=>false,2=>true,_=>next.Platformer}};
                for (int i = 0; i < Fields.Length; i++)
                {
                    var field = Fields[i];
                    double current = field.Read(before), value = current;
                    if ((!string.IsNullOrWhiteSpace(_numbers[i].Text) &&
                        !InspectorNumberExpression.TryEvaluate(_numbers[i].Text, current, out value)) ||
                        !double.IsFinite(value) || value < field.Min || value > field.Max)
                    {
                        error=EditorLocalization.Format("GroupTransformInvalid",target.Entity.Name,EditorLocalization.Get(field.Label));
                        focus=_numbers[i];return false;
                    }
                    next = field.Write(next, value);
                }
                // Refuse rather than silently erase authored angular velocity when rotation is locked.
                if(next.FixedRotation&&next.InitialAngularVelocity!=0)
                {
                    error=EditorLocalization.Format("GroupPhysicsLockedSpin",target.Entity.Name);
                    focus=_numbers[Array.FindIndex(Fields,f=>f.Name=="InitialAngularVelocity")];return false;
                }
            }
            if(next!=before)changes.Add(target.Entity.Id,next);
        }
        return true;
    }

    /// <summary>Show actual collider kind, exact filter bits and changed body fields, including skipped objects.</summary>
    private void BuildReview(IReadOnlyDictionary<Guid,SceneBox2D>? plan)
    {
        string T(string key)=>EditorLocalization.Get(key);
        string N(double value)=>value.ToString("R",CultureInfo.InvariantCulture);
        string Mask(int bits)=>bits==0?"—":string.Join(", ",Enumerable.Range(1,8).Where(i=>(bits&(1<<(i-1)))!=0));
        string Flag(bool value)=>T(value?"GroupAppearanceOn":"GroupAppearanceOff");
        var lookup=_targets.ToDictionary(t=>t.Entity.Id,t=>t.Box);
        _review=_entities.Select(entity=>{
            if(!lookup.TryGetValue(entity.Id,out var before))return new ReviewRow(entity.Id,entity.Name,T("GroupPhysicsReviewMissing"),false,true);
            var lines=new List<string>{T(before.Dynamic?"GroupPhysicsReviewDynamic":before.IsTrigger?"GroupPhysicsReviewTrigger":"GroupPhysicsReviewStatic"),
                T("ColliderLayer")+": "+before.Layer+" · "+T("ColliderFilter")+": "+Mask(before.CollidesWith)};
            bool changed=plan is not null&&plan.TryGetValue(entity.Id,out _);
            if(changed)
            {
                var next=plan![entity.Id];
                if(before.Layer!=next.Layer)lines.Add(T("ColliderLayer")+": "+before.Layer+" → "+next.Layer);
                if(before.CollidesWith!=next.CollidesWith)lines.Add(T("ColliderFilter")+": "+Mask(before.CollidesWith)+" → "+Mask(next.CollidesWith));
                foreach(var field in Fields)if(field.Read(before)!=field.Read(next))
                    lines.Add(T(field.Label)+": "+N(field.Read(before))+" → "+N(field.Read(next)));
                if(before.FixedRotation!=next.FixedRotation)lines.Add(T("BodyLock")+": "+Flag(before.FixedRotation)+" → "+Flag(next.FixedRotation));
                if(before.Platformer!=next.Platformer)lines.Add(T("BodyPlatform")+": "+Flag(before.Platformer)+" → "+Flag(next.Platformer));
            }
            if(!before.Dynamic)lines.Add(T("GroupPhysicsReviewSkipBody"));
            return new ReviewRow(entity.Id,entity.Name,string.Join("\n",lines),changed,false);
        }).ToArray();
        FilterReview();
    }

    private void FilterReview()
    {
        string q=_search.Text?.Trim()??"";
        var filtered=_review.Where(r=>(r.Name+" "+r.Id.ToString("D")+" "+r.Details).Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();
        _reviewList.ItemsSource=filtered.Take(256).ToArray();
        _reviewSummary.Text=_valid?EditorLocalization.Format("GroupPhysicsReviewCount",_review.Count(r=>r.Changed),
            _review.Count(r=>r.Missing),Math.Min(256,filtered.Length),filtered.Length,_review.Length):EditorLocalization.Get("GroupPoseInvalidReview");
    }

    private void Apply()
    {
        if(!_apply.IsEnabled)return;
        if(!TryPlan(out var plan,out var error,out var focus)){_error.Text=error;focus?.Focus();return;}
        var changes=new Dictionary<Guid,ForgeSceneEntity>();
        foreach(var target in _targets)
        {
            if(!plan.TryGetValue(target.Entity.Id,out var next))continue;
            var filterEdit=target.Box with{Layer=next.Layer,CollidesWith=next.CollidesWith};
            // Keep the original component encoding and unrelated fields for a filter-only edit.
            var updated = next == filterEdit
                ? SceneBox2D.WriteFilter(target.Entity, next.Layer, next.CollidesWith)
                : SceneBox2D.Write(target.Entity, next);
            var collider=updated.Components.Single(c=>c.TypeId==SceneBox2D.TypeId);
            changes.Add(target.Entity.Id,target.Entity with{Components=target.Entity.Components.Select(c=>c.TypeId==SceneBox2D.TypeId?collider:c).ToArray()});
        }
        _apply.IsEnabled = false; Close(changes);
    }
}
