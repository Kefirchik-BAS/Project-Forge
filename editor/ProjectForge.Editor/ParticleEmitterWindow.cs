using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ProjectForge.Gameplay;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Edits a single bounded source; Cancel never publishes authored data.</summary>
internal sealed class ParticleEmitterWindow : Window
{
    private readonly TextBox[] _fields;
    private readonly ComboBox _shape;
    private readonly ComboBox _preset;
    private readonly ParticleCanvas _preview=new([],new Point(0,0),1){Name="ParticlePresetPreview",MinHeight=180,ClipToBounds=true,IsHitTestVisible=false};
    private readonly DispatcherTimer _previewTimer=new(){Interval=TimeSpan.FromMilliseconds(50)};
    private readonly TextBlock _previewHint=new(){TextWrapping=TextWrapping.Wrap,FontSize=12,Opacity=.85};
    private readonly ParticleEmitterSettings _original;
    private static readonly Guid PreviewId=new("6a7c3ec0-d417-46e8-824d-a07ca807ac85");
    private ParticleSimulation? _simulation;
    private ParticleEmitterSettings _previewSettings;
    private int _previewTick;
    private bool _filling;
    private readonly TextBlock _error = new() { Foreground = Brushes.Orange, TextWrapping = TextWrapping.Wrap };

    internal ParticleEmitterWindow(ParticleEmitterSettings settings)
    {
        _original=settings;
        Title = EditorLocalization.Get("ParticleEdit");
        Width = 1000; Height = 690; MinWidth = 680; MinHeight = 430;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        string[] labels = ["ParticleRate", "ParticleLife", "ParticleSpeed", "ParticleDirection",
            "ParticleSpread", "ParticleGravity", "ParticleSize", "ParticleColor", "ParticleEndSize", "ParticleEndColor"];
        string[] values = [settings.Rate.ToString(CultureInfo.InvariantCulture), settings.LifetimeTicks.ToString(CultureInfo.InvariantCulture),
            settings.Speed.ToString(CultureInfo.InvariantCulture), settings.Direction.ToString(CultureInfo.InvariantCulture),
            settings.Spread.ToString(CultureInfo.InvariantCulture), settings.Gravity.ToString(CultureInfo.InvariantCulture),
            settings.Size.ToString(CultureInfo.InvariantCulture), "#" + settings.Rgb.ToString("X6", CultureInfo.InvariantCulture),
            settings.EndSize == 0 ? "" : settings.EndSize.ToString(CultureInfo.InvariantCulture),
            settings.EndRgb == -1 ? "" : "#" + settings.EndRgb.ToString("X6", CultureInfo.InvariantCulture)];
        _fields = new TextBox[labels.Length];
        Grid Form()=>new(){ColumnDefinitions=new("*,120"),ColumnSpacing=10,RowSpacing=7};
        var emission=Form();var motion=Form();var appearance=Form();
        for (int i = 0; i < labels.Length; i++)
        {
            var form=i<2?emission:i<6?motion:appearance;
            int row=form.RowDefinitions.Count;
            form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { Text = EditorLocalization.Get(labels[i]), TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center };
            var box = _fields[i] = new TextBox { Name = labels[i], Text = values[i], MaxLength = 8,
                PlaceholderText = i >= 8 ? EditorLocalization.Get("ParticleKeepStart") : null };
            // Field listeners are wired after all controls exist.
            Avalonia.Automation.AutomationProperties.SetName(box, label.Text);
            Grid.SetRow(label, row); form.Children.Add(label);
            Grid.SetRow(box, row); Grid.SetColumn(box, 1); form.Children.Add(box);
        }
        int shapeRow=appearance.RowDefinitions.Count;
        appearance.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var shapeLabel = new TextBlock { Text = EditorLocalization.Get("ParticleShape"), VerticalAlignment = VerticalAlignment.Center };
        _shape = new ComboBox { Name = "ParticleShapeInput", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[] { EditorLocalization.Get("ParticleSquare"), EditorLocalization.Get("ParticleCircle"), EditorLocalization.Get("ParticleDiamond") },
            SelectedIndex = (int)settings.Shape };
        // Shape changes share the same bounded preview reset as other fields.
        Avalonia.Automation.AutomationProperties.SetName(_shape, shapeLabel.Text);
        Grid.SetRow(shapeLabel, shapeRow); appearance.Children.Add(shapeLabel);
        Grid.SetRow(_shape, shapeRow); Grid.SetColumn(_shape, 1); appearance.Children.Add(_shape);
        _preset=new ComboBox{Name="ParticlePresetSelect",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=new[]{EditorLocalization.Get("ParticlePresetCustom")}.Concat(ParticleEmitterPresets.All.Select(entry=>entry.ToString())).ToArray(),SelectedIndex=0};
        var restore=new Button{Name="ParticlePresetRestore",Content=EditorLocalization.Get("ParticlePresetRestore")};
        var browse=new Button{Name="ParticlePresetBrowse",Content=EditorLocalization.Get("ParticlePresetBrowse"),HorizontalAlignment=HorizontalAlignment.Stretch};
        browse.Click+=async(_,_)=>await BrowsePresetsAsync();
        var presetQuick=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=6};
        presetQuick.Children.Add(_preset);Grid.SetColumn(restore,1);presetQuick.Children.Add(restore);
        var presets=new StackPanel{Spacing=5,Children={browse,presetQuick}};
        _preset.SelectionChanged+=(_,_)=>{if(!_filling&&_preset.SelectedIndex>0&&_preset.SelectedIndex<=ParticleEmitterPresets.All.Count)
            Fill(ParticleEmitterPresets.All[_preset.SelectedIndex-1].Settings,false);};
        restore.Click+=(_,_)=>Fill(_original,true);
        foreach(var field in _fields)field.TextChanged+=(_,_)=>FieldChanged();
        _shape.SelectionChanged+=(_,_)=>FieldChanged();
        _previewTimer.Tick+=(_,_)=>AdvancePreview();
        Opened+=(_,_)=>{RefreshPreview();_previewTimer.Start();};
        Closed+=(_,_)=>{_previewTimer.Stop();_simulation=null;};
        var accept = new Button { Name = "ParticleApply", Content = EditorLocalization.Get("SaveNow") };
        var cancel = new Button { Name = "ParticleCancel", Content = EditorLocalization.Get("Cancel") };
        accept.Click += (_, _) => { if (TryRead(out var result)) Close(result); else _error.Text = EditorLocalization.Get("ParticleInvalid"); };
        cancel.Click += (_, _) => Close(null);
        accept.Classes.Add("primary");
        var layout=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        layout.Children.Add(StudioAssetCatalog.Surface(new TextBlock{Text=EditorLocalization.Get("ParticleHint"),TextWrapping=TextWrapping.Wrap}));
        var work=new Grid{ColumnDefinitions=new("*,6,345"),ColumnSpacing=6};
        work.ColumnDefinitions[0].MinWidth=240;work.ColumnDefinitions[2].MinWidth=295;
        var left=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=6};
        left.Children.Add(StudioDialog.Section(EditorLocalization.Get("ParticlePresetTitle"),presets));
        var previewSurface=new Border{Background=Brush.Parse("#17181D"),BorderBrush=Brush.Parse("#4B4A52"),
            BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Child=_preview,ClipToBounds=true};
        Grid.SetRow(previewSurface,1);left.Children.Add(previewSurface);
        var hint=StudioAssetCatalog.Surface(_previewHint);Grid.SetRow(hint,2);left.Children.Add(hint);
        work.Children.Add(left);var divider=StudioDialog.Divider(work,1,0,"StudioParticleDivider");
        var inspector=new ScrollViewer{Name="StudioParticleInspector",Content=new StackPanel{Spacing=8,Children={
            StudioDialog.Section(EditorLocalization.Get("StudioParticleEmission"),emission),
            StudioDialog.Section(EditorLocalization.Get("StudioParticleMotion"),motion),
            StudioDialog.Section(EditorLocalization.Get("StudioParticleAppearance"),appearance)}}};
        Grid.SetColumn(inspector,2);work.Children.Add(inspector);Grid.SetRow(work,1);layout.Children.Add(work);
        var focus=StudioPaneFocus.Create(this,work,divider,inspector,"StudioParticleFocus");
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
            Spacing=8,Children={focus,cancel,accept}};
        var footer=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=8,Children={_error}};
        Grid.SetColumn(buttons,1);footer.Children.Add(buttons);Grid.SetRow(footer,2);layout.Children.Add(footer);
        Content=layout;
    }

    /// <summary>Review a separate, isolated simulation; filters, selection and bookmarks never change pending emitter fields.</summary>
    private async Task BrowsePresetsAsync()
    {
        static string T(string key)=>EditorLocalization.Get(key);
        string?[] pending=_fields.Select(f=>f.Text).ToArray();
        int pendingShape=_shape.SelectedIndex;
        var favorites=ReadyMediaBookmarks.Particle;
        var entries=ParticleEmitterPresets.All;
        var dialog=new Window{Name="ParticlePresetShelf",Title=T("ParticlePresetTitle"),Width=810,Height=590,MinWidth=590,MinHeight=420,
            WindowStartupLocation=WindowStartupLocation.CenterOwner};
        string ShapeName(ParticleShape shape)=>T(shape switch
        {ParticleShape.Circle=>"ParticleCircle",ParticleShape.Diamond=>"ParticleDiamond",_=>"ParticleSquare"});
        string ModeName(ParticleEmitterSettings settings)=>T(settings.Rate==0?"ParticlePresetModeBurst":"ParticlePresetModeContinuous");
        var search=new TextBox{Name="ParticlePresetSearch",PlaceholderText=T("ParticlePresetSearchHint"),MaxLength=128};
        var mode=new ComboBox{Name="ParticlePresetMode",ItemsSource=new[]{T("ParticlePresetModeAll"),T("ParticlePresetModeContinuous"),T("ParticlePresetModeBurst")},
            SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var shape=new ComboBox{Name="ParticlePresetShapeFilter",ItemsSource=new[]{T("ParticlePresetShapeAll"),T("ParticleSquare"),T("ParticleCircle"),T("ParticleDiamond")},
            SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var only=new CheckBox{Name="ParticlePresetFavoritesOnly",Content=T("ParticlePresetFavoritesOnly")};
        var favorite=new Button{Name="ParticlePresetFavorite",HorizontalAlignment=HorizontalAlignment.Left,IsEnabled=false};
        var favoriteStatus=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=12,Opacity=.85};
        var list=new ListBox{Name="ParticlePresetRows"};
        list.ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<PresetRow>((row,_)=>row is null?null:new StackPanel
        {
            Spacing=3,Margin=new Thickness(4),Children={
                new TextBlock{Text=(row.Favorite?"★ ":"")+row.Entry.ToString(),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=ModeName(row.Entry.Settings)+" · "+ShapeName(row.Entry.Settings.Shape),FontSize=12,Opacity=.75}}
        });
        var count=new TextBlock{Name="ParticlePresetCount",FontSize=12,Opacity=.85};
        var title=new TextBlock{Name="ParticlePresetCandidateTitle",FontSize=17,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
        var preview=new ParticleCanvas([],new Point(0,0),1){Name="ParticlePresetCandidatePreview",MinHeight=150,ClipToBounds=true,IsHitTestVisible=false};
        var hint=new TextBlock{TextWrapping=TextWrapping.Wrap,Opacity=.85,FontSize=12};
        var summary=new TextBlock{Name="ParticlePresetCandidateDetails",TextWrapping=TextWrapping.Wrap};
        var accept=new Button{Name="ParticlePresetUse",Content=T("ParticlePresetUse"),IsEnabled=false,IsDefault=true};
        accept.Classes.Add("primary");
        var cancel=new Button{Name="ParticlePresetShelfCancel",Content=T("Cancel"),IsCancel=true};
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(50)};
        ParticleSimulation? simulation=null;ParticleEmitterSettings settings=default;int tick=0;
        string? reviewed=null;bool filtering=false;
        ParticleEmitterPresets.Entry[] CurrentEntries()
        {
            string[] words=(search.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            return entries.Where(e=>(only.IsChecked!=true||favorites.Contains(e.Id))&&
                (mode.SelectedIndex==0||mode.SelectedIndex==1&&e.Settings.Rate>0||mode.SelectedIndex==2&&e.Settings.Rate==0)&&
                (shape.SelectedIndex==0||shape.SelectedIndex==(int)e.Settings.Shape+1)&&
                words.All(word=>(e.Id+" "+e+" "+ModeName(e.Settings)+" "+ShapeName(e.Settings.Shape)).Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray();
        }
        void Step()
        {
            if(simulation is null)return;
            if(settings.Rate==0&&tick%Math.Max(60,settings.LifetimeTicks+30)==0)simulation.QueueBurst(PreviewId,24);
            simulation.Advance(_=>new ParticleOrigin(0,0,0));tick++;
        }
        void Render()
        {
            if(simulation is null)return;
            double life=settings.LifetimeTicks/60.0,radius=Math.Max(settings.Size,settings.FinalSize)/2.0;
            double x=Math.Max(28,settings.Speed*life+radius);
            double y=Math.Max(28,settings.Speed*life+.5*Math.Abs(settings.Gravity)*life*life+radius);
            double width=preview.Bounds.Width>20?preview.Bounds.Width:320,height=preview.Bounds.Height>20?preview.Bounds.Height:150;
            preview.SetFrame(simulation.Capture(),new Point(0,0),Math.Clamp(Math.Min((width-12)/(2*x),(height-12)/(2*y)),.002,3));
        }
        void Review()
        {
            reviewed=null;simulation=null;tick=0;
            preview.SetFrame([],new Point(0,0),1);
            accept.IsEnabled=favorite.IsEnabled=false;summary.Text="";hint.Text="";
            title.Text=T("ParticlePresetNoMatches");title.Tag=null;
            favorite.Content=T("StudioQuickFavoriteAdd");
            if(list.SelectedItem is not PresetRow row)return;
            settings=row.Entry.Settings;reviewed=row.Entry.Id;title.Text=row.Entry.ToString();title.Tag=reviewed;
            favorite.Content=T(favorites.Contains(reviewed)?"StudioQuickFavoriteRemove":"StudioQuickFavoriteAdd");
            summary.Text=EditorLocalization.Format("ParticlePresetCandidateDetails",ModeName(settings),ShapeName(settings.Shape),
                settings.Rate,settings.LifetimeTicks,settings.Speed,settings.Size,settings.FinalSize);
            hint.Text=T(settings.Rate==0?"ParticlePresetBurstPreview":"ParticlePresetLivePreview");
            simulation=new ParticleSimulation();simulation.Add(PreviewId,settings);
            for(int i=0;i<12;i++)Step();
            Render();accept.IsEnabled=favorite.IsEnabled=true;
        }
        void Filter(string? preferred=null)
        {
            string? keep=preferred??(list.SelectedItem as PresetRow)?.Entry.Id;
            var rows=CurrentEntries().Select(e=>new PresetRow(e,favorites.Contains(e.Id))).ToArray();
            filtering=true;
            try
            {
                list.ItemsSource=rows;list.SelectedItem=rows.FirstOrDefault(e=>e.Entry.Id==keep)??rows.FirstOrDefault();
            }
            finally{filtering=false;}
            count.Text=EditorLocalization.Format("ParticlePresetCount",rows.Length,entries.Count);Review();
        }
        ParticleEmitterPresets.Entry? CurrentCandidate()
        {
            if(list.SelectedItem is PresetRow row&&row.Entry.Id==reviewed&&CurrentEntries().Contains(row.Entry))return row.Entry;
            Filter();return null;
        }
        search.TextChanged+=(_,_)=>Filter();mode.SelectionChanged+=(_,_)=>Filter();shape.SelectionChanged+=(_,_)=>Filter();
        only.IsCheckedChanged+=(_,_)=>Filter();list.SelectionChanged+=(_,_)=>{if(!filtering)Review();};
        favorite.Click+=(_,_)=>{
            if(CurrentCandidate() is not {} entry)return;
            bool saved=favorites.Toggle(entry.Id);Filter(entry.Id);
            favoriteStatus.Text=saved?"":T("PrototypeFavoriteSaveFailed");
        };
        accept.Click+=(_,_)=>{if(CurrentCandidate() is {} entry)dialog.Close(entry);};
        cancel.Click+=(_,_)=>dialog.Close(null);
        timer.Tick+=(_,_)=>{for(int i=0;i<3;i++)Step();Render();};
        dialog.Opened+=(_,_)=>{timer.Start();search.Focus();};
        dialog.Closed+=(_,_)=>{timer.Stop();simulation=null;};
        var filters=new StackPanel{Spacing=5,Children={search,mode,shape,only}};
        var shelf=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=5,Children={filters}};
        Grid.SetRow(list,1);shelf.Children.Add(list);Grid.SetRow(count,2);shelf.Children.Add(count);
        var canvas=new Border{Background=Brush.Parse("#17181D"),BorderBrush=Brush.Parse("#4B4A52"),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(5),Child=preview,ClipToBounds=true};
        var detail=new StackPanel{Spacing=7,Children={StudioAssetCatalog.Surface(title),canvas,StudioAssetCatalog.Surface(summary),
            StudioAssetCatalog.Surface(hint),favorite,favoriteStatus}};
        var work=new Grid{ColumnDefinitions=new("*,6,1.15*"),ColumnSpacing=6,Children={shelf}};
        work.ColumnDefinitions[0].MinWidth=210;work.ColumnDefinitions[2].MinWidth=230;
        StudioDialog.Divider(work,1,0,"ParticlePresetShelfDivider");
        var detailScroll=new ScrollViewer{Content=detail};Grid.SetColumn(detailScroll,2);work.Children.Add(detailScroll);
        var layout=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=7,
            Children={StudioAssetCatalog.Surface(new TextBlock{Text=T("ParticlePresetShelfHelp"),TextWrapping=TextWrapping.Wrap})}};
        Grid.SetRow(work,1);layout.Children.Add(work);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,
            Children={cancel,accept}};
        Grid.SetRow(actions,2);layout.Children.Add(actions);dialog.Content=layout;
        Filter(_preset.SelectedIndex>0&&_preset.SelectedIndex<=entries.Count?entries[_preset.SelectedIndex-1].Id:null);
        _previewTimer.Stop();
        ParticleEmitterPresets.Entry? selected;
        try{selected=await dialog.ShowDialog<ParticleEmitterPresets.Entry?>(this);}
        finally{if(IsVisible)_previewTimer.Start();}
        if(selected is null)return;
        // A programmatic or deferred change while reviewing may not be overwritten by an older candidate.
        if(_shape.SelectedIndex!=pendingShape||!pending.SequenceEqual(_fields.Select(f=>f.Text)))
        {_error.Text=T("ParticlePresetDraftChanged");return;}
        int index=Array.IndexOf(entries.ToArray(),selected);
        if(index>=0)Fill(selected.Settings,false,index+1);
    }

    private sealed record PresetRow(ParticleEmitterPresets.Entry Entry,bool Favorite);

    /// <summary>Set the usual editable fields atomically within the dialog, not the scene.</summary>
    private void Fill(ParticleEmitterSettings settings,bool custom,int? selectedPreset=null)
    {
        _filling=true;
        try
        {
            int[] values=[settings.Rate,settings.LifetimeTicks,settings.Speed,settings.Direction,settings.Spread,settings.Gravity,settings.Size];
            for(int i=0;i<values.Length;i++)_fields[i].Text=values[i].ToString(CultureInfo.InvariantCulture);
            _fields[7].Text="#"+settings.Rgb.ToString("X6",CultureInfo.InvariantCulture);
            _fields[8].Text=settings.EndSize==0?"":settings.EndSize.ToString(CultureInfo.InvariantCulture);
            _fields[9].Text=settings.EndRgb==-1?"":"#"+settings.EndRgb.ToString("X6",CultureInfo.InvariantCulture);
            _shape.SelectedIndex=(int)settings.Shape;
            if(custom)_preset.SelectedIndex=0;
            else if(selectedPreset.HasValue)_preset.SelectedIndex=selectedPreset.Value;
        }
        finally{_filling=false;}
        _error.Text="";
        RefreshPreview();
    }

    /// <summary>Manual editing never silently reapplies a preset, and invalid input cannot feed the preview.</summary>
    private void FieldChanged()
    {
        if(_filling)return;
        _error.Text="";
        // Deferred field notifications from a preset write see the completed values and keep its label.
        if(_preset.SelectedIndex>0&&_preset.SelectedIndex<=ParticleEmitterPresets.All.Count&&
            TryRead(out var current)&&current==ParticleEmitterPresets.All[_preset.SelectedIndex-1].Settings)return;
        _preset.SelectedIndex=0;
        RefreshPreview();
    }

    /// <summary>Use the actual fixed-tick simulation and existing particle canvas in a private, bounded preview.</summary>
    private void RefreshPreview()
    {
        _simulation=null;_previewTick=0;
        if(!TryRead(out _previewSettings))
        {
            _previewHint.Text=EditorLocalization.Get("ParticlePresetInvalidPreview");
            _preview.SetFrame([],new Point(0,0),1);
            return;
        }
        _simulation=new ParticleSimulation();
        _simulation.Add(PreviewId,_previewSettings);
        _previewHint.Text=EditorLocalization.Get(_previewSettings.Rate==0?"ParticlePresetBurstPreview":"ParticlePresetLivePreview");
        for(int i=0;i<12;i++)StepPreview();
        RenderPreview();
    }

    /// <summary>Only the isolated preview repeats a sample burst; authored burst-only sources remain silent until triggered.</summary>
    private void StepPreview()
    {
        if(_simulation is null)return;
        if(_previewSettings.Rate==0&&_previewTick%Math.Max(60,_previewSettings.LifetimeTicks+30)==0)
            _simulation.QueueBurst(PreviewId,24);
        _simulation.Advance(_=>new ParticleOrigin(0,0,0));
        _previewTick++;
    }

    private void AdvancePreview()
    {
        if(_simulation is null)return;
        for(int i=0;i<3;i++)StepPreview();
        RenderPreview();
    }

    /// <summary>Fit the possible travel and size so all preset shapes remain visible without changing authored values.</summary>
    private void RenderPreview()
    {
        if(_simulation is null)return;
        double life=_previewSettings.LifetimeTicks/60.0,radius=Math.Max(_previewSettings.Size,_previewSettings.FinalSize)/2.0;
        double x=Math.Max(28,_previewSettings.Speed*life+radius);
        double y=Math.Max(28,_previewSettings.Speed*life+.5*Math.Abs(_previewSettings.Gravity)*life*life+radius);
        double width=_preview.Bounds.Width>20?_preview.Bounds.Width:320,height=_preview.Bounds.Height>20?_preview.Bounds.Height:140;
        double zoom=Math.Clamp(Math.Min((width-12)/(2*x),(height-12)/(2*y)),.002,3);
        _preview.SetFrame(_simulation.Capture(),new Point(0,0),zoom);
    }

    /// <summary>Parse only bounded integer fields and six hexadecimal RGB digits; no partial apply.</summary>
    private bool TryRead(out ParticleEmitterSettings result)
    {
        result = default;
        var numbers = new int[7];
        for (int i = 0; i < numbers.Length; i++)
            if (!int.TryParse(_fields[i].Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out numbers[i])) return false;
        if (!TryColor(_fields[7].Text, out int color)) return false;
        int endSize = 0, endColor = -1;
        if (!string.IsNullOrWhiteSpace(_fields[8].Text) &&
            (!int.TryParse(_fields[8].Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out endSize) || endSize == 0))
            return false;
        if (!string.IsNullOrWhiteSpace(_fields[9].Text) && !TryColor(_fields[9].Text, out endColor)) return false;
        result = new ParticleEmitterSettings(numbers[0], numbers[1], numbers[2], numbers[3], numbers[4], numbers[5], numbers[6], color, endSize, endColor, (ParticleShape)_shape.SelectedIndex);
        return result.IsValid;
    }

    /// <summary>Reads exactly six hexadecimal RGB digits, with optional # prefix.</summary>
    private static bool TryColor(string? text, out int color)
    {
        color = 0;
        string rgb = (text ?? "").Trim();
        if (rgb.StartsWith('#')) rgb = rgb[1..];
        return rgb.Length == 6 && int.TryParse(rgb, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out color);
    }
}
