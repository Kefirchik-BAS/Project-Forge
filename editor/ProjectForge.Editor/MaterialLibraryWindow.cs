using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ProjectForge.Audio;

namespace ProjectForge.Editor;

/// <summary>Edits a private copy of the project material library and previews its 2D appearance.</summary>
internal sealed partial class MaterialLibraryWindow : Window
{
    internal sealed record Result(ForgeMaterial[] Materials, Guid? Assign, bool Detach, Guid? ApplyPhysics = null);
    private sealed record SoundRow(string? Path, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record Row(ForgeMaterial Material)
    {
        public override string ToString() => Material.Name + " · " + Material.Tint;
    }

    private readonly List<ForgeMaterial> _materials;
    private readonly HashSet<Guid> _knownMaterialIds;
    private readonly Func<Task<AssetAuditEntry[]>>? _inspectReferences;
    private readonly Button _references = new() { Name = "MaterialLibraryReferences", IsEnabled = false };
    private bool _referenceScan;
    private readonly ListBox _list = new() { Name = "MaterialLibraryList", MinHeight = 140 };
    private readonly TextBox _search = new() { Name = "MaterialLibrarySearch" };
    private readonly TextBox _name = new() { Name = "MaterialLibraryName", MaxLength = 80 };
    private readonly TextBox _tint = new() { Name = "MaterialLibraryTint", MaxLength = 7 };
    private readonly Slider _opacity = new() { Name = "MaterialLibraryOpacity", Minimum = 0, Maximum = 100, TickFrequency = 1, IsSnapToTickEnabled = true };
    private readonly ComboBox _blend = new() { Name = "MaterialLibraryBlend", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _template = new() { Name = "MaterialLibraryTemplate", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _sound = new() { Name = "MaterialLibrarySound", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly NumericUpDown _soundVolume = new() { Name = "MaterialLibrarySoundVolume", Minimum = 0, Maximum = 100, Increment = 5, FormatString = "0" };
    private SoundRow[] _soundOptions;
    private bool _readySoundImportBusy;
    private readonly string? _projectDirectory;
    private readonly Button _readySound = new() { Name = "MaterialLibraryReadySound", IsEnabled = false };
    private readonly Button _soundPlay = new() { Name = "MaterialLibrarySoundPlay", IsEnabled = false };
    private readonly Button _soundStop = new() { Name = "MaterialLibrarySoundStop", IsEnabled = false };
    private readonly TextBlock _soundStatus = new() { Name = "MaterialLibrarySoundStatus", TextWrapping = TextWrapping.Wrap, FontSize = 11 };
    private AudioPlayback? _soundPlayback;
    private bool _previewLoading;
    private bool _closed;
    private long _previewGeneration;
    private readonly CheckBox _physical = new() { Name = "MaterialLibraryPhysics" };
    private readonly NumericUpDown _density = new() { Name = "MaterialLibraryDensity", Minimum = 0.01m, Maximum = 1000, Increment = 0.1m, FormatString = "0.###" };
    private readonly NumericUpDown _friction = new() { Name = "MaterialLibraryFriction", Minimum = 0, Maximum = 10, Increment = 0.05m, FormatString = "0.###" };
    private readonly NumericUpDown _bounce = new() { Name = "MaterialLibraryBounce", Minimum = 0, Maximum = 1, Increment = 0.05m, FormatString = "0.###" };
    private readonly Border _swatch = new() { Height = 64, CornerRadius = new CornerRadius(6) };
    private readonly TextBlock _status = new() { Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap };
    private readonly Button _assign;
    private readonly Button _applyPhysics;
    private readonly bool _canApplyPhysics;
    private readonly Button _duplicate;
    private readonly Button _add;
    private readonly bool _canAssign;
    private string _acceptedQuery = "";
    private int _index = -1;
    private bool _loading;

    /// <summary>Build a local draft; no project data is written until the dialog is accepted.</summary>
    internal MaterialLibraryWindow(ForgeMaterial[] materials, bool canAssign, Guid? current, Guid? selected = null, bool canApplyPhysics = false, ProjectAudioAsset[]? audioAssets = null, string? projectDirectory = null, Func<Task<AssetAuditEntry[]>>? inspectReferences = null)
    {
        SceneMaterials.Validate(materials);
        _projectDirectory = projectDirectory;
        _inspectReferences = inspectReferences;
        _knownMaterialIds = materials.Select(m => m.Id).ToHashSet();
        _soundOptions = new[] { new SoundRow(null, T("MaterialSoundNone")) }
            .Concat((audioAssets ?? []).Where(a => a.Clip is not null && ProjectForge.VisualLogic.GraphCompiler.IsAudioAssetPath(a.RelativePath))
                .Select(a => new SoundRow(a.RelativePath, System.IO.Path.GetFileName(a.RelativePath))))
            .ToArray();
        _canAssign = canAssign; _canApplyPhysics = canApplyPhysics && canAssign;
        _materials = materials.Length == 0 ? SceneMaterials.Templates.Select(Create).ToList() : materials.ToList();
        Title = T("MaterialsTitle"); Width = 750; Height = 540; MinWidth = 580; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(14), ColumnDefinitions = new("*,1.2*"),
            RowDefinitions = new("*,Auto"), ColumnSpacing = 14, RowSpacing = 10 };
        var left = new Grid { RowDefinitions = new("Auto,Auto,*,Auto,Auto"), RowSpacing = 7 };
        left.Children.Add(new TextBlock { Text = T("MaterialList"), FontSize = 16 });
        _search.PlaceholderText = T("MaterialAuditSearch");
        Grid.SetRow(_search, 1); left.Children.Add(_search);
        Grid.SetRow(_list, 2); left.Children.Add(_list);
        _template.ItemsSource = SceneMaterials.Templates.Select(t => T(t.Key)).ToArray();
        _template.SelectedIndex = 0; Grid.SetRow(_template, 3); left.Children.Add(_template);
        _add = new Button { Name = "MaterialLibraryAdd", Content = T("MaterialAdd"), HorizontalAlignment = HorizontalAlignment.Stretch };
        _duplicate = new Button { Name = "MaterialLibraryDuplicate", Content = T("MaterialDuplicate"), HorizontalAlignment = HorizontalAlignment.Stretch };
        _add.Click += (_, _) => Add(); _duplicate.Click += (_, _) => Duplicate();
        _references.Content = T("MaterialReferences");
        _references.HorizontalAlignment = HorizontalAlignment.Stretch;
        _references.Click += async (_, _) => await ShowReferencesAsync();
        _readyMaterial.Content = T("ReadyMaterialShelfOpen");
        _readyMaterial.Click += async (_, _) => await ShowReadyMaterialShelfAsync();
        var actions = new StackPanel { Spacing = 5, Children = { _readyMaterial, _add, _duplicate, _references } };
        Grid.SetRow(actions, 4); left.Children.Add(actions); grid.Children.Add(left);
        var right = new StackPanel { Spacing = 6 };
        void Field(string key, Control control)
        {
            right.Children.Add(new TextBlock { Text = T(key), FontSize = 12 });
            right.Children.Add(control);
        }
        Field("MaterialName", _name); Field("MaterialTint", ForgeColorPicker.Row(this, _tint));
        Field("MaterialOpacity", _opacity);
        _blend.ItemsSource = new[] { T("MaterialNormal"), T("MaterialAdditive") };
        Field("MaterialBlend", _blend); Field("MaterialPreview", _swatch);
        _physical.Content = T("MaterialPhysicsPreset");
        right.Children.Add(_physical);
        right.Children.Add(new TextBlock { Text = T("MaterialPhysicsHelp"), TextWrapping = TextWrapping.Wrap, FontSize = 11 });
        Field("BodyDensity", _density); Field("BodyFriction", _friction); Field("BodyBounce", _bounce);
        Field("MaterialSound", _sound); Field("GraphAudioVolume", _soundVolume);
        _soundPlay.Content = T("AudioPlay"); _soundStop.Content = T("AudioStop");
        _readySound.Content=T("ReadySoundTitle");
        ToolTip.SetTip(_readySound,T("ReadySoundMaterialHint"));
        right.Children.Add(new WrapPanel { Children = { _readySound, _soundPlay, _soundStop } });
        right.Children.Add(_soundStatus);
        right.Children.Add(new TextBlock { Text = T("MaterialSoundHelp"), TextWrapping = TextWrapping.Wrap, FontSize = 11 });
        right.Children.Add(_status);
        var scroll = new ScrollViewer { Content = right, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        Grid.SetColumn(scroll, 1); grid.Children.Add(scroll);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        _assign = new Button { Name = "MaterialLibraryAssign", Content = T("MaterialAssign"), IsEnabled = canAssign, Margin = new Thickness(4) };
        _assign.Click += (_, _) => Finish(true, false);
        _applyPhysics = new Button { Name = "MaterialLibraryApplyPhysics", Content = T("MaterialPhysicsApply"), IsEnabled = false, Margin = new Thickness(4) };
        _applyPhysics.Click += (_, _) => Finish(false, false, true);
        var detach = new Button { Content = T("MaterialDetach"), IsEnabled = canAssign && current.HasValue, Margin = new Thickness(4) };
        detach.Click += (_, _) => Finish(false, true);
        var save = new Button { Name = "MaterialLibrarySave", Content = T("SaveNow"), Margin = new Thickness(4) };
        save.Click += (_, _) => Finish(false, false);
        var cancel = new Button { Name = "MaterialLibraryCancel", Content = T("Cancel"), IsCancel = true, Margin = new Thickness(4) };
        cancel.Click += (_, _) => Close(null);
        buttons.Children.Add(_assign); buttons.Children.Add(_applyPhysics); buttons.Children.Add(detach); buttons.Children.Add(save); buttons.Children.Add(cancel);
        Grid.SetRow(buttons, 1); Grid.SetColumnSpan(buttons, 2); grid.Children.Add(buttons); Content = grid;
        _list.SelectionChanged += (_, _) => Select();
        _search.TextChanged += (_, _) => Search();
        _tint.TextChanged += (_, _) => Preview();
        _opacity.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) Preview(); };
        _blend.SelectionChanged += (_, _) => Preview();
        _physical.IsCheckedChanged += (_, _) => RefreshPhysicsFields();
        _sound.SelectionChanged += (_, _) => { if (!_loading) StopSoundPreview(); RefreshSoundFields(); };
        _soundVolume.ValueChanged += (_, _) => { if (!_loading) StopSoundPreview(); };
        _soundPlay.Click += async (_, _) => await PlaySoundPreviewAsync();
        _readySound.Click += async (_, _) => await ImportReadySoundAsync();
        _soundStop.Click += (_, _) => StopSoundPreview();
        Closed += (_, _) => { _closed = true; StopSoundPreview(); };
        var initial = selected ?? current;
        int index = initial.HasValue ? _materials.FindIndex(m => m.Id == initial) : -1;
        Refresh(index < 0 ? _materials[0].Id : _materials[index].Id);
    }

    private static string T(string key) => EditorLocalization.Get(key);
    private static ForgeMaterial Create((string Key, string Tint, int Opacity, int Blend, ForgeMaterialPhysics? Physics) template) =>
        new() { Id = Guid.NewGuid(), Name = T(template.Key), Tint = template.Tint, Opacity = template.Opacity, Blend = template.Blend, Physics = template.Physics };

    /// <summary>Preserve the draft selection by UUID; filtered row positions never address the underlying material list.</summary>
    private void Refresh(Guid? preferred)
    {
        _loading = true;
        string query = _acceptedQuery.Trim();
        var rows = _materials.Where(material => material.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                material.Id.ToString("D").Contains(query, StringComparison.OrdinalIgnoreCase) ||
                material.Id.ToString("N").Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(material => new Row(material)).ToArray();
        _list.ItemsSource = rows;
        _list.SelectedItem = rows.FirstOrDefault(row => row.Material.Id == preferred) ?? rows.FirstOrDefault();
        _index = _list.SelectedItem is Row selected ? _materials.FindIndex(material => material.Id == selected.Material.Id) : -1;
        _loading = false; LoadFields();
    }

    /// <summary>Load fields only for a valid selected draft, disabling editing and assignment when no result matches.</summary>
    private void LoadFields()
    {
        StopSoundPreview();
        _loading = true;
        bool selected = _index >= 0;
        _name.IsEnabled = _tint.IsEnabled = _opacity.IsEnabled = _blend.IsEnabled = selected;
        _assign.IsEnabled = _canAssign && selected;
        _duplicate.IsEnabled = selected && _materials.Count < SceneMaterials.Limit;
        _add.IsEnabled = _materials.Count < SceneMaterials.Limit;
        _readyMaterial.IsEnabled = !_closed && !_readyMaterialBusy && _materials.Count < SceneMaterials.Limit;
        if (selected)
        {
            var material = _materials[_index];
            _name.Text = material.Name; _tint.Text = material.Tint; _opacity.Value = material.Opacity; _blend.SelectedIndex = material.Blend;
            _physical.IsChecked = material.Physics is not null;
            var sound = material.Sound;
            // Keep a missing authored path visible, so ordinary library edits do not erase it.
            var options = sound is not null && !_soundOptions.Any(row => row.Path == sound.AssetPath)
                ? _soundOptions.Append(new SoundRow(sound.AssetPath, T("GraphMissing") + " · " + sound.AssetPath)).ToArray()
                : _soundOptions;
            _sound.ItemsSource = options;
            _sound.SelectedItem = options.First(row => row.Path == sound?.AssetPath);
            _soundVolume.Value = sound?.Volume ?? 100;
            var physics = material.Physics ?? ForgeMaterialPhysics.Default;
            _density.Value = (decimal)physics.Density; _friction.Value = (decimal)physics.Friction; _bounce.Value = (decimal)physics.Bounce;
        }
        else
        {
            _name.Text = ""; _tint.Text = ""; _opacity.Value = 100; _blend.SelectedIndex = 0;
            _swatch.Background = null; _physical.IsChecked = false;
            _sound.ItemsSource = _soundOptions; _sound.SelectedIndex = 0; _soundVolume.Value = 100;
        }
        _loading = false; RefreshPhysicsFields(); RefreshSoundFields(); RefreshReferenceButton(); _status.Text = selected ? "" : T("MaterialSearchEmpty"); Preview();
    }

    /// <summary>Reference lookup is available only for previously saved material identities, not new private drafts.</summary>
    private bool CanInspectReferences() => !_closed && _inspectReferences is not null && _index >= 0 &&
        _knownMaterialIds.Contains(_materials[_index].Id);

    private void RefreshReferenceButton() => _references.IsEnabled = !_referenceScan && CanInspectReferences();

    /// <summary>Read the current project audit on demand; keep unsaved material fields intact and ignore a stale selection.</summary>
    private async Task ShowReferencesAsync()
    {
        if (_referenceScan || !CanInspectReferences() || _inspectReferences is null) return;
        Guid id = _materials[_index].Id;
        _referenceScan = true; RefreshReferenceButton(); StopSoundPreview();
        try
        {
            var entries = await _inspectReferences();
            if (_closed || _index < 0 || _materials[_index].Id != id) return;
            await new AssetAuditWindow(entries, AssetAuditKind.Material, id.ToString("D")).ShowDialog(this);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
            System.Text.Json.JsonException or InvalidOperationException)
        {
            if (!_closed && _index >= 0 && _materials[_index].Id == id)
                _status.Text = T("MaterialAudit") + " " + error.Message;
        }
        finally { _referenceScan = false; RefreshReferenceButton(); }
    }

    /// <summary>Expose physics fields only when explicitly enabled for a valid draft, independently from visual assignment.</summary>
    private void RefreshPhysicsFields()
    {
        if (_loading) return;
        _physical.IsEnabled = _index >= 0;
        bool enabled = _index >= 0 && _physical.IsChecked == true;
        _density.IsEnabled = _friction.IsEnabled = _bounce.IsEnabled = enabled;
        _applyPhysics.IsEnabled = _canApplyPhysics && enabled;
    }

    /// <summary>Enable volume only when a clip is selected for the current draft.</summary>
    private void RefreshSoundFields()
    {
        if (_loading) return;
        _sound.IsEnabled = _index >= 0;
        _soundVolume.IsEnabled = _index >= 0 && _sound.SelectedItem is SoundRow { Path: not null };
        RefreshSoundPreviewButtons();
    }

    /// <summary>Playback is explicit and limited to a valid catalog entry, never a missing authored path.</summary>
    private bool CanPreviewSound() => !_closed && _projectDirectory is not null && _index >= 0 &&
        _sound.SelectedItem is SoundRow { Path: not null } row && Array.Exists(_soundOptions, option => option.Path == row.Path) &&
        _soundVolume.Value is >= 0 and <= 100;

    /// <summary>Keep a single load in flight and allow Stop to invalidate it before playback begins.</summary>
    private void RefreshSoundPreviewButtons()
    {
        _readySound.IsEnabled = !_closed && !_readySoundImportBusy && _projectDirectory is not null && _index >= 0;
        _soundPlay.IsEnabled = !_previewLoading && CanPreviewSound();
        _soundStop.IsEnabled = !_closed && (_soundPlayback is not null || _previewLoading);
    }

    /// <summary>Copy a confirmed ready WAV into project resources without committing the material draft.</summary>
    private async Task ImportReadySoundAsync()
    {
        if(_readySoundImportBusy||_closed||_index<0||_projectDirectory is not string directory)return;
        var material=_materials[_index].Id;
        StopSoundPreview();_readySoundImportBusy=true;RefreshSoundPreviewButtons();
        try
        {
            var selection=await new BuiltInSoundWindow().ShowDialog<BuiltInSoundCatalog.Entry?>(this);
            if(selection is null||_closed||_index<0||_materials[_index].Id!=material)return;
            var asset=await Task.Run(()=>ProjectAudioAssets.ImportReadyAsync(directory,selection));
            if(_closed)return;
            var row=new SoundRow(asset.RelativePath,Path.GetFileName(asset.RelativePath));
            _soundOptions=_soundOptions.Where(option=>option.Path!=row.Path).Append(row).ToArray();
            if(_index<0)return;
            // Keep unsaved fields and a missing authored path intact, even if another material was selected.
            var prior=_sound.SelectedItem as SoundRow;
            var selected=_materials[_index].Id==material?row:prior;
            var options=selected is not null&&!_soundOptions.Any(option=>option.Path==selected.Path)
                ?_soundOptions.Append(selected).ToArray():_soundOptions;
            _sound.ItemsSource=options;
            _sound.SelectedItem=options.FirstOrDefault(option=>option.Path==selected?.Path);
            if(_materials[_index].Id==material)_soundStatus.Text=T("ReadySoundMaterialImported");
        }
        catch(Exception error)
        {
            if(!_closed&&_index>=0&&_materials[_index].Id==material)_soundStatus.Text=error.Message;
        }
        finally{_readySoundImportBusy=false;RefreshSoundPreviewButtons();}
    }

    /// <summary>Load the selected project-local PCM off the UI thread, then play once at the unsaved draft gain.</summary>
    private async Task PlaySoundPreviewAsync()
    {
        if (_previewLoading || !CanPreviewSound() || _sound.SelectedItem is not SoundRow { Path: string path } ||
            _projectDirectory is not string directory || _soundVolume.Value is not decimal volume) return;
        StopSoundPreview();
        long generation = _previewGeneration;
        _previewLoading = true; RefreshSoundPreviewButtons();
        try
        {
            var clip = await Task.Run(() => ProjectAudioAssets.ReadForPlayback(directory, path));
            if (_closed || generation != _previewGeneration) return;
            if (!AudioPlayback.TryOpen(false, out _soundPlayback) || _soundPlayback is null || _soundPlayback.IsSilent)
            {
                _soundPlayback?.Dispose(); _soundPlayback = null;
                _soundStatus.Text = T("AudioUnavailable"); return;
            }
            ulong voice = _soundPlayback.Add(clip);
            _soundPlayback.SetVolume(voice, (int)volume / 100f);
            _soundPlayback.Play(voice);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
            InvalidOperationException or ArgumentException or PlatformNotSupportedException or DllNotFoundException or
            EntryPointNotFoundException or BadImageFormatException)
        {
            if (!_closed && generation == _previewGeneration)
            {
                _soundPlayback?.Dispose(); _soundPlayback = null;
                _soundStatus.Text = error.Message;
            }
        }
        finally { _previewLoading = false; RefreshSoundPreviewButtons(); }
    }

    /// <summary>Stop immediately on Stop, clip or gain changes, selection changes, or closure without committing anything.</summary>
    private void StopSoundPreview()
    {
        ++_previewGeneration;
        _soundPlayback?.Dispose(); _soundPlayback = null;
        _soundStatus.Text = "";
        RefreshSoundPreviewButtons();
    }

    /// <summary>Validate the current fields before switching, adding or accepting; no selected row means no uncommitted edit.</summary>
    private bool Commit()
    {
        if (_index < 0) return true;
        var next = _materials[_index] with { Name = _name.Text?.Trim() ?? "", Tint = _tint.Text?.Trim().ToUpperInvariant() ?? "",
            Opacity = (int)Math.Round(_opacity.Value), Blend = _blend.SelectedIndex,
            Physics = _physical.IsChecked == true ? new((double)(_density.Value ?? 0), (double)(_friction.Value ?? -1), (double)(_bounce.Value ?? -1)) : null,
            Sound = _sound.SelectedItem is SoundRow { Path: string path } ? new(path, (int)(_soundVolume.Value ?? -1)) : null };
        if (next.Sound is { IsValid: false }) { _status.Text = T("GraphAudioInvalid"); return false; }
        if (next.Physics is { IsValid: false }) { _status.Text = T("MaterialPhysicsInvalid"); return false; }
        try { SceneMaterials.Validate([next]); }
        catch (InvalidDataException) { _status.Text = T("MaterialInvalid"); return false; }
        _materials[_index] = next; _status.Text = ""; return true;
    }

    /// <summary>Switch selected material without losing invalid text or confusing filtered list indices with the source list.</summary>
    private void Select()
    {
        if (_loading || _list.SelectedItem is not Row row) return;
        Guid? previous = _index >= 0 ? _materials[_index].Id : null;
        if (previous == row.Material.Id) return;
        if (!Commit())
        {
            _loading = true;
            _list.SelectedItem = _list.Items.Cast<Row>().FirstOrDefault(candidate => candidate.Material.Id == previous);
            _loading = false;
            return;
        }
        Refresh(row.Material.Id);
    }

    /// <summary>Filter the draft only after validating the edited row; reject a filter change if it would hide invalid edits.</summary>
    private void Search()
    {
        if (_loading) return;
        Guid? previous = _index >= 0 ? _materials[_index].Id : null;
        if (!Commit())
        {
            _loading = true; _search.Text = _acceptedQuery; _loading = false;
            return;
        }
        _acceptedQuery = _search.Text ?? "";
        Refresh(previous);
    }

    /// <summary>Reveal a newly created draft regardless of the previous filter.</summary>
    private void RevealNew(ForgeMaterial material)
    {
        _materials.Add(material);
        _loading = true; _search.Text = _acceptedQuery = ""; _loading = false;
        Refresh(material.Id);
    }

    /// <summary>Add a fresh predefined appearance without copying or replacing existing identities.</summary>
    private void Add()
    {
        if (_materials.Count >= SceneMaterials.Limit || !Commit()) return;
        RevealNew(Create(SceneMaterials.Templates[Math.Max(0, _template.SelectedIndex)]));
    }

    /// <summary>Duplicate the selected draft's authored appearance under a fresh UUID and a bounded, unique display name.</summary>
    private void Duplicate()
    {
        if (_index < 0 || _materials.Count >= SceneMaterials.Limit || !Commit()) return;
        var original = _materials[_index];
        string suffix = " " + T("MaterialCopySuffix");
        int number = 1;
        string name;
        do
        {
            string ending = suffix + (number == 1 ? "" : " " + number.ToString(CultureInfo.InvariantCulture));
            string prefix = original.Name[..Math.Min(original.Name.Length, 80 - ending.Length)];
            if (prefix.Length > 0 && char.IsHighSurrogate(prefix[^1])) prefix = prefix[..^1];
            name = prefix.TrimEnd() + ending;
            number++;
        }
        while (_materials.Any(material => material.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
        RevealNew(original with { Id = Guid.NewGuid(), Name = name });
    }

    /// <summary>Show the authored color and opacity on a neutral background.</summary>
    private void Preview()
    {
        if (_loading || _index < 0 || !SceneSpritePresentation.TryParseTint(_tint.Text, out int rgb)) return;
        var color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        _swatch.Background = new SolidColorBrush(color, _opacity.Value / 100);
        RenderOptions.SetBitmapBlendingMode(_swatch, _blend.SelectedIndex == 1 ? BitmapBlendingMode.Plus : BitmapBlendingMode.SourceOver);
    }

    private void Finish(bool assign, bool detach, bool physics = false)
    {
        if (assign && (_index < 0 || !_canAssign) || physics && (_index < 0 || !_canApplyPhysics || _physical.IsChecked != true) || !Commit()) return;
        Close(new Result(_materials.ToArray(), assign ? _materials[_index].Id : null, detach, physics ? _materials[_index].Id : null));
    }
}
