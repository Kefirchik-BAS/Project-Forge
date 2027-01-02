using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Media;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Modal authoring of a scene-local HUD. The original scene is unchanged until the user saves.</summary>
internal sealed partial class HudEditorWindow : Window
{
    private HudDocument _draft;
    private readonly ListBox _list = new() { Name = "HudElementList" };
    private sealed record StudioHudRow(Guid Id,string Glyph,string Color,string Label,string Tip,string Type,string? Screen);
    private Dictionary<string,StudioHudRow> _studioHudRows = new(StringComparer.Ordinal);
    private readonly TextBox _text = new() { MaxLength = 300, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 65 };
    private readonly ComboBox _anchor = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox[] _numbers = Enumerable.Range(0, 5).Select(_ => new TextBox()).ToArray();
    private sealed record BindingChoice(HudBinding? Binding, string Label, int? Sample)
    { public override string ToString() => Label; }
    private readonly ComboBox _binding = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly BindingChoice[] _bindings;
    private readonly TextBox _sessionKey = new() { Name="HudSessionKeyInput", MaxLength = GraphSessionState.MaxKeyLength };
    private readonly SessionKeyPicker _sessionSuggestions;
    private readonly GraphDocument? _sessionGraph;
    private readonly Func<string,int> _initialSessionValue;
    private readonly ForgeSceneEntity[] _sessionEntities;
    private readonly TextBox _background = new() { MaxLength = 7 };
    private readonly ComboBox _asset = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _stretch = new();
    private readonly ReadyHudArtFavorites _readyArtFavorites=ReadyHudArtFavorites.LoadDefault();
    private readonly CheckBox _initialHidden=new(){Name="HudInitiallyHidden"};
    private readonly CheckBox _initialDisabled=new(){Name="HudInitiallyDisabled"};
    private readonly CheckBox _initialPreview=new(){Name="HudInitialPreview"};
    private readonly CheckBox _slice=new(){Name="HudNineSlice"};
    private readonly WrapPanel _marginFields=new();
    private readonly TextBox[] _margins=Enumerable.Range(0,4).Select(i=>new TextBox{Name="HudNineSliceMargin"+i,Width=52,MaxLength=4,Text="8"}).ToArray();
    private string[] _assetPaths;
    private readonly string? _projectDirectory;
    private readonly ProjectBitmapCache? _imageCache;
    private readonly TextBox _fill = new() { MaxLength = 7 };
    private readonly TextBox _minimum = new();
    private readonly TextBox _maximum = new();
    private HudText[] Items => _draft.Texts.Concat(_draft.Images).Concat(_draft.Meters).Concat(_draft.Buttons).ToArray();
    private readonly TextBox _color = new() { MaxLength = 7 };
    // Reserve a status line from the first preview layout; ordinary group status must not resize the HUD canvas.
    private readonly TextBlock _status = new() { Name="HudDraftStatus", Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap, MinHeight = 32 };
    private readonly TextBox _rotation = new() { Text = "0" };
    private readonly HudManipulationLayer _manipulation = new();
    private readonly HudPreviewCanvas _preview = new();
    private readonly Button _remove, _apply, _duplicate;
    private bool _refreshing;
    private int _loadedSelection = -1;
    private HudDocument? _gestureBefore;

    /// <summary>Creates a localized list/property editor with an independent resolution-scaled preview.</summary>
    internal HudEditorWindow(HudDocument document, GraphVariable[]? variables = null, string? projectDirectory = null, Guid? initialSelection = null,
        GraphDocument? sessionGraph = null, ForgeSceneEntity[]? sessionEntities = null, HudReuseContext? reuseContext = null, bool isolatedScreen = false,string? screenGroup=null,Func<string,int>? initialSessionValue=null,
        Func<HudDocument,Task<string?>>? validateSave=null)
    {
        _screenGroup=screenGroup;
        HudLayout.Validate(document);
        _reuseContext = reuseContext;
        _initialSessionValue = initialSessionValue ?? (key => _reuseContext?.Project.SessionDefaults?.FirstOrDefault(d=>d.Key==key)?.Value??0);
        _sessionGraph=sessionGraph;_sessionEntities=sessionEntities??[];
        _sessionSuggestions=new SessionKeyPicker("HudSessionKeySuggestions",_sessionKey);
        _projectDirectory=projectDirectory;
        _draft = document with { Texts = document.Texts.ToArray(), Buttons = document.Buttons.ToArray(), Meters = document.Meters.ToArray(), Images = document.Images.ToArray() };
        _assetPaths = (projectDirectory is null ? Array.Empty<string>() : ListImages(projectDirectory))
            .Concat(document.Images.Select(image => image.AssetPath)).Distinct(StringComparer.Ordinal)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ThenBy(path => path, StringComparer.Ordinal).ToArray();
        _asset.ItemsSource = _assetPaths.Select(path => path["Assets/Sprites/".Length..]).ToArray();
        if (projectDirectory is not null)
        {
            _imageCache = new ProjectBitmapCache(projectDirectory, 64L * 1024 * 1024, exactPathIdentity: true);
            _preview.ReadImage = _imageCache.Get;
        }
        var owned=ParameterRows(_sessionGraph,_sessionEntities);
        var choices = new List<BindingChoice>
        {
            new(null, T("HudStatic"), null),
            new(new HudBinding { Source = HudValueSource.Health }, T("HudHealthBinding"), 100),
            new(new HudBinding { Source = HudValueSource.Collected }, T("HudCollectedBinding"), 0),
            new(new HudBinding { Source = HudValueSource.Goal }, T("HudGoalBinding"), 5),
            new(new HudBinding { Source = HudValueSource.PlayerSpeedPercent }, T("HudPlayerSpeedBinding"), 100),
            new(new HudBinding { Source = HudValueSource.PlayerMoving }, T("HudPlayerMovingBinding"), 1),
            new(new HudBinding { Source = HudValueSource.Fps }, T("GenreFps"), 60),
            new(new HudBinding { Source = HudValueSource.FrameTime }, T("GenreFrameTime"), 167),
            new(new HudBinding { Source = HudValueSource.WorstFrameTime }, T("GenreWorstFrameTime"), 250),
            new(new HudBinding { Source = HudValueSource.UpdateTime }, T("GenreUpdateTime"), 24),
            new(new HudBinding { Source = HudValueSource.ViewTime }, T("GenreViewTime"), 52),
            new(new HudBinding { Source = HudValueSource.Cpu }, T("GenreCpu"), 12),
            new(new HudBinding { Source = HudValueSource.Memory }, T("GenreMemory"), 512),
            new(new HudBinding { Source = HudValueSource.SystemCpu }, T("GenreSystemCpu"), 32),
            new(new HudBinding { Source = HudValueSource.SystemMemoryPercent }, T("GenreSystemMemoryPercent"), 48),
            new(new HudBinding { Source = HudValueSource.SystemMemoryUsedMiB }, T("GenreSystemMemoryUsed"), 8192),
            new(new HudBinding { Source = HudValueSource.NvidiaGpu }, T("GenreNvidiaGpu"), 45),
            new(new HudBinding { Source = HudValueSource.NvidiaVramUsedMiB }, T("GenreNvidiaVram"), 4096),
            new(new HudBinding { Source = HudValueSource.SessionInt }, T("HudSessionBinding"), 0)
        };
        foreach (var variable in variables ?? [])
        {
            if (variable is null || variable.DataType != "Int32") continue;
            var id = new HudBinding { Source = HudValueSource.GraphInt, VariableId = variable.Id };
            int sampleValue = variable.DefaultValue is { ValueKind: System.Text.Json.JsonValueKind.Number } def && def.TryGetInt32(out int number) ? number : 0;
            choices.Add(new(id, owned.FirstOrDefault(r=>r.Id==variable.Id)?.Caption ?? T("HudVariableBinding") + " · " + variable.Name + " (" + variable.Id.ToString("N")[..8] + ")", sampleValue));
        }
        foreach (var binding in document.Texts.Concat(document.Meters).Select(t => t.Binding).Where(binding => binding is not null).Distinct())
            if (binding?.Source != HudValueSource.SessionInt && !choices.Any(choice => choice.Binding == binding)) choices.Add(new(binding, T("HudBindingMissing"), null));
        _bindings = choices.ToArray();
        _binding.ItemsSource = _bindings;
        _preview.ReadValue = binding => binding.Source == HudValueSource.SessionInt ? (binding.SessionKey is {} key?_initialSessionValue(key):0) : _bindings.FirstOrDefault(choice => choice.Binding == binding)?.Sample;
        Title = T("HudEditor");
        Width = 1120; Height = 740; MinWidth = 780; MinHeight = 490;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(10), ColumnDefinitions = new ColumnDefinitions("222,6,*,6,262"),
            RowDefinitions = new RowDefinitions("Auto,*,Auto"), ColumnSpacing = 3, RowSpacing = 8 };
        var help = BuildHudStudioHeader();
        grid.ColumnDefinitions[0].MinWidth=175;
        grid.ColumnDefinitions[2].MinWidth=235;
        grid.ColumnDefinitions[4].MinWidth=210;
        var listDivider=StudioDialog.Divider(grid,1,1,"HudListDivider");
        var inspectorDivider=StudioDialog.Divider(grid,3,1,"HudInspectorDivider");
        Grid.SetColumnSpan(help, 5); grid.Children.Add(help);
        var listPanel = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 6 };
        var find=new TextBox {Name="HudStudioFind",PlaceholderText=T("HudStudioSearch"),MaxLength=120};
        ToolTip.SetTip(find,T("HudStudioSearchHelp"));
        var next=new Button {Name="HudStudioNext",Content="↓",Padding=new Thickness(7,3),IsEnabled=false};
        ToolTip.SetTip(next,T("HudStudioSearchHelp"));
        var findRow=new Grid {ColumnDefinitions=new("*,Auto"),ColumnSpacing=3};
        findRow.Children.Add(find);Grid.SetColumn(next,1);findRow.Children.Add(next);
        listPanel.Children.Add(findRow);
        // Keep string items and indices stable for selecting, searching and manipulating exact authored elements.
        // The visual row gets its role and full identity from the same immutable draft projection, never from text.
        _list.ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<string>((caption,_)=>{
            if(caption is null)return new Border();
            if(!_studioHudRows.TryGetValue(caption,out var entry))return new TextBlock{Text=caption,TextTrimming=TextTrimming.CharacterEllipsis};
            var parts=caption.Split('\n');
            var row=new Grid { Name="HudStudioElementRow",Tag=entry.Id,ColumnDefinitions=new("19,*"),ColumnSpacing=3 };
            var glyph=new TextBlock {Name="HudStudioRoleGlyph",Tag=entry.Id,Text=entry.Glyph,FontSize=12,
                Foreground=Brush.Parse(entry.Color),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,
                IsHitTestVisible=false};
            Avalonia.Automation.AutomationProperties.SetName(glyph,entry.Type);
            row.Children.Add(glyph);
            var label=new StackPanel {Spacing=2};
            label.Children.Add(new TextBlock {Text=entry.Label,TextTrimming=TextTrimming.CharacterEllipsis});
            if(entry.Screen is { Length: >0 } group)
                label.Children.Add(new TextBlock{Text=group,FontSize=11,Opacity=.75,TextTrimming=TextTrimming.CharacterEllipsis});
            if(parts.Length==2)
                label.Children.Add(new TextBlock {Text="#"+parts[1][..8],FontSize=11,Foreground=Brush.Parse("#FFC070")});
            Grid.SetColumn(label,1);row.Children.Add(label);
            ToolTip.SetTip(row,entry.Tip);
            return row;
        });
        Grid.SetRow(_list,1);listPanel.Children.Add(_list);
        // Keep original indices intact for drag, resize and multi-selection. Commit only on navigation.
        void FindElement(int direction)
        {
            string query=find.Text?.Trim()??"";
            if(query.Length==0||!Apply())return;
            var elements=Items;
            int start=_list.SelectedIndex;
            for(int step=1;step<=elements.Length;step++)
            {
                int i=(start+direction*step+elements.Length)%elements.Length;
                var item=elements[i];
                if(!item.Text.Contains(query,StringComparison.OrdinalIgnoreCase)&&
                   !item.Id.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase)&&
                   !item.Id.ToString("N").Contains(query,StringComparison.OrdinalIgnoreCase)&&
                   item.Screen?.Contains(query,StringComparison.OrdinalIgnoreCase)!=true&&
                   item.ShowKey?.Contains(query,StringComparison.OrdinalIgnoreCase)!=true)continue;
                _list.SelectedIndex=i;_list.ScrollIntoView(i);
                return;
            }
            _status.Text=T("RuleNone");
        }
        next.Click+=(_,_)=>FindElement(1);
        find.TextChanged+=(_,_)=>next.IsEnabled=!string.IsNullOrWhiteSpace(find.Text);
        find.KeyDown+=(_,e)=>{
            if(e.Key==Key.Enter){e.Handled=true;FindElement(e.KeyModifiers.HasFlag(KeyModifiers.Shift)?-1:1);}
            else if(e.Key==Key.Escape&&!string.IsNullOrEmpty(find.Text)){find.Text="";e.Handled=true;}
        };
        KeyDown+=(_,e)=>{
            if(e.Handled||e.Key!=Key.F||e.KeyModifiers!=KeyModifiers.Control)return;
            if(_hudFocusMode)_setHudFocus?.Invoke(false);
            if(!_hudFocusMode)Avalonia.Threading.Dispatcher.UIThread.Post(()=>{
                if(IsVisible&&!_hudFocusMode){find.Focus();find.SelectAll();}
            },Avalonia.Threading.DispatcherPriority.Loaded);
            e.Handled=true;
        };
        // Always expose basic creation and selection actions; the ready library is the first scrollable group.
        Button Compact(Button command, string shortKey, string? name = null)
        {
            if(name is not null)command.Name=name;
            string full=command.Content?.ToString()??T(shortKey);
            ToolTip.SetTip(command,full);
            Avalonia.Automation.AutomationProperties.SetName(command,full);
            command.ContentTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<string>((_,_)=>new TextBlock
                {Text=T(shortKey),TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center});
            command.Padding=new Thickness(5,3);command.Margin=new Thickness(0);command.FontSize=12;
            command.HorizontalAlignment=HorizontalAlignment.Stretch;
            return command;
        }
        var quick=new Grid { Name="HudStudioCreateGrid",ColumnDefinitions=new("*,*"),RowDefinitions=new("Auto,Auto,Auto"),ColumnSpacing=4,RowSpacing=4 };
        void Quick(Button command,int row,int column)
        {Grid.SetRow(command,row);Grid.SetColumn(command,column);quick.Children.Add(command);}
        Quick(Compact(Button("HudAdd",Add),"HudStudioAddTextShort","HudStudioAddText"),0,0);
        Quick(Compact(Button("HudAddButton",AddButton),"HudStudioAddButtonShort","HudStudioAddButton"),0,1);
        Quick(Compact(Button("HudAddMeter",AddMeter),"HudStudioAddMeterShort","HudStudioAddMeter"),1,0);
        Quick(Compact(Button("HudAddImage",AddImage),"HudStudioAddImageShort","HudStudioAddImage"),1,1);
        _duplicate=Compact(Button("HudStudioDuplicate",DuplicateSelected),"HudStudioDuplicateShort","HudStudioDuplicate");
        _remove=Compact(Button("HudRemove",Remove),"HudStudioRemoveShort","HudStudioRemove");
        Quick(_duplicate,2,0);Quick(_remove,2,1);
        var listButtons=new WrapPanel();
        var libraryHeader=new TextBlock {Text=T("HudStudioReadyLabel"),Foreground=Brush.Parse("#FFC070"),FontSize=12,FontWeight=FontWeight.SemiBold};
        var genre=Compact(Button("GenreTemplates",PickGenre),"HudStudioReadyTemplatesShort","HudStudioReadyTemplates");
        var readyControls=Compact(Button("HudReadyControls",async()=>await AddReadyControlsAsync()),"HudStudioReadyButtonsShort","HudAddReadyControls");
        ToolTip.SetTip(readyControls,T("HudReadyControlsHelp"));
        var readyArt=Compact(Button("HudArtTitle",async()=>await AddReadyArtAsync()),"HudStudioReadyArtShort","HudAddReadyArt");
        readyArt.IsEnabled=projectDirectory is not null;
        ToolTip.SetTip(readyArt,T("HudArtHelp"));
        var ready=new Grid {Name="HudStudioReadyGrid",ColumnDefinitions=new("*,*"),RowDefinitions=new("Auto,Auto,Auto"),ColumnSpacing=4,RowSpacing=4};
        Grid.SetColumnSpan(genre,2);ready.Children.Add(genre);
        Grid.SetRow(readyControls,1);ready.Children.Add(readyControls);
        Grid.SetRow(readyArt,1);Grid.SetColumn(readyArt,1);ready.Children.Add(readyArt);
        AddGameDataSourceTools(ready);
        var frameButton=Button("HudAddFrame",AddFrame);frameButton.Name="HudAddFrame";
        frameButton.IsEnabled=projectDirectory is not null;
        ToolTip.SetTip(frameButton,T("HudAddFrameHint"));listButtons.Children.Add(frameButton);
        AddHudReuseTools(listButtons);
        if(owned.Length>0)
        {
            var pick=Button("HudOwnPick",async ()=>{
                try { await PickObjectParameterAsync(owned); }
                catch(Exception e){_status.Text=e.Message;}
            });
            pick.Name="PickHudObjectParameter";
            ToolTip.SetTip(pick,T("HudOwnHint"));
            listButtons.Children.Add(pick);
        }
        AddInventoryCounterTools(listButtons);
        foreach (var command in listButtons.Children.OfType<Button>())
        {
            command.FontSize = 12;
            command.Padding = new Thickness(6, 3);
            command.Margin = new Thickness(0, 0, 3, 3);
        }
        var more=new ScrollViewer {Content=listButtons,MaxHeight=58,VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        var commands=new StackPanel {Spacing=4,Children={quick,libraryHeader,ready,more}};
        Grid.SetRow(commands,2);listPanel.Children.Add(commands);
        var elementsPane=StudioDialog.Section(T("HudStudioElements"),listPanel);
        Grid.SetRow(elementsPane,1);grid.Children.Add(elementsPane);
        _anchor.ItemsSource = new[] { "HudTopLeft", "HudTopRight", "HudBottomLeft", "HudBottomRight", "HudCenter" }.Select(T).ToArray();
        _apply = Button("GraphApply", () => { Apply(); });
        var fields = BuildHudStudioProperties();
        var scroll = new ScrollViewer { Content = fields, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        var propertiesPane=StudioDialog.Section(T("HeadingInspector"),scroll);
        Grid.SetColumn(propertiesPane,4); Grid.SetRow(propertiesPane,1);grid.Children.Add(propertiesPane);
        ConfigureHudStudioFocus(grid,elementsPane,propertiesPane,listDivider,inspectorDivider);
        var previewStack = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), RowSpacing = 4 };
        var snap = new CheckBox { Name = "HudStudioSnapEnabled", Content = T("HudSnap"), IsChecked = false };
        ToolTip.SetTip(snap, T("HudSnapHelp"));
        snap.IsCheckedChanged += (_, _) => _manipulation.Snap = snap.IsChecked == true;
        previewStack.Children.Add(BuildHudAspectToolbar(snap,out var aspectFooter));
        var groupTools = BuildGroupLayoutTools();
        Grid.SetRow(groupTools, 1); previewStack.Children.Add(groupTools);
        var viewport = new Grid { ClipToBounds = true };
        viewport.Children.Add(_preview); viewport.Children.Add(_manipulation);
        ToolTip.SetTip(_manipulation, T("HudMouseHelp"));
        var previewHost = new Grid { ClipToBounds = true, Children = { viewport } };
        ConfigureHudAspect(previewHost, viewport);
        Grid.SetRow(previewHost, 2); previewStack.Children.Add(previewHost);
        Grid.SetRow(aspectFooter,3); previewStack.Children.Add(aspectFooter);
        var sample = new Border { Background = new SolidColorBrush(Color.Parse("#141B26")), ClipToBounds = true, Child = previewStack };
        Grid.SetColumn(sample, 2); Grid.SetRow(sample, 1); grid.Children.Add(sample);
        _manipulation.Document = () => _draft;
        _manipulation.Selected = () => _list.SelectedIndex >= 0 ? Items[_list.SelectedIndex].Id : null;
        _manipulation.Select = id =>
        {
            if (_list.SelectedIndex >= 0 && Items[_list.SelectedIndex].Id == id) return Apply();
            if (!Apply()) return false;
            int index = Array.FindIndex(Items, item => item.Id == id);
            if (index < 0) return false;
            _list.SelectedIndex = index; return true;
        };
        _manipulation.ChangeGroup = changes =>
        {
            ChangeHudPlacement(Items.Select(old => changes.GetValueOrDefault(old.Id, old)));
        };
        _manipulation.Change = item =>
        {
            ChangeHudPlacement(Items.Select(old => old.Id == item.Id ? item : old));
        };
        _manipulation.SelectionChanged = () =>
        {
            if (!_manipulation.GestureActive) _gestureBefore = null;
            RefreshGroupLayoutTools(); RefreshHudAspectAvailability();
        };
        _manipulation.SizeChanged += (_, _) => { _manipulation.InvalidateVisual(); RefreshGroupLayoutTools(); };
        var footer = new StackPanel { Spacing = 5 };
        footer.Children.Add(_status);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        if(!isolatedScreen)
        {
            var screens=Button("HudScreens",async()=>await ManageScreensAsync(variables));
            screens.Name="HudScreensButton";actions.Children.Add(screens);
        }
        var saveHud=new Button{Content=T("SaveNow"),Margin=new Thickness(0,0,5,3)};
        saveHud.Click+=async(_,_)=>{
            if(!saveHud.IsEnabled||!Apply())return;
            if(validateSave is null){Close(_draft);return;}
            var reviewed=_draft;
            saveHud.IsEnabled=false;
            try
            {
                string? error=await validateSave(reviewed);
                if(!IsVisible)return;
                // The user can correct fields or navigate while the current graph is being read.
                // Never close with a stale review or silently discard newer, unapplied inspector fields.
                if(!ReferenceEquals(reviewed,_draft)||_manipulation.GestureActive)
                {
                    _status.Text=ProjectItems.L("Черновик изменился. Нажмите «Сохранить» ещё раз.","Draft changed. Press Save again.");
                    return;
                }
                int index=_list.SelectedIndex;
                if(index>=0)
                {
                    if(!TryReadSelection(index,out _,out var pending))return;
                    if(!Items.SequenceEqual(pending))
                    {
                        _status.Text=ProjectItems.L("Черновик изменился. Нажмите «Сохранить» ещё раз.","Draft changed. Press Save again.");
                        return;
                    }
                }
                if(error is not null){_status.Text=error;return;}
                Close(reviewed);
            }
            catch(Exception error) when(error is InvalidDataException or IOException or UnauthorizedAccessException)
            {if(IsVisible)_status.Text=error.Message;}
            finally{if(IsVisible)saveHud.IsEnabled=true;}
        };
        saveHud.Classes.Add("primary");actions.Children.Add(saveHud);
        actions.Children.Add(Button("Cancel", () => Close(null)));
        footer.Children.Add(actions);
        Grid.SetRow(footer, 2); Grid.SetColumnSpan(footer, 5); grid.Children.Add(footer);
        Content = grid;
        _list.SelectionChanged += (_, _) => AcceptHudSelection();
        int initialIndex = initialSelection.HasValue ? Array.FindIndex(Items, item => item.Id == initialSelection.Value) : 0;
        Refresh(initialIndex);
    }

    /// <summary>Preview the merged layout before adding editable elements to the draft.</summary>
    private async void PickGenre()
    {
        if (!Apply()) return;
        var dialog = new Window { Title = T("GenreTemplates"), Width = 780, Height = 555,
            MinWidth = 520, MinHeight = 400, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var grid = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto"), RowSpacing = 10 };
        var picker = new ComboBox { ItemsSource = GenreHud.Names.Select(n => T("Genre" + n)).ToArray(), HorizontalAlignment = HorizontalAlignment.Stretch };
        grid.Children.Add(picker);
        var preview = new HudPreviewCanvas { ReadImage = _preview.ReadImage, ReadValue = binding => binding.Source switch
        {
            HudValueSource.Health => 78, HudValueSource.Goal => 12, HudValueSource.Collected => 4,
            HudValueSource.PlayerSpeedPercent => 130, HudValueSource.SessionInt => binding.SessionKey switch
            { "Ammo" => 24, "Level" => 6, "Lap" => 2, _ => 65 }, _ => _preview.ReadValue?.Invoke(binding)
        } };
        var frame = new Border { Background = new SolidColorBrush(Color.Parse("#161F30")), ClipToBounds = true, Child = preview };
        Grid.SetRow(frame, 1); grid.Children.Add(frame);
        var hint = new TextBlock { TextWrapping = TextWrapping.Wrap };
        Grid.SetRow(hint, 2); grid.Children.Add(hint);
        HudDocument? candidate = null;
        var add = Button("GenreInsert", () => dialog.Close(candidate));
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Children = { add, Button("Cancel", () => dialog.Close()) } };
        Grid.SetRow(actions, 3); grid.Children.Add(actions);
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedIndex < 0) return;
            var extra = GenreHud.Create(GenreHud.Names[picker.SelectedIndex]);
            try
            {
                candidate = GenreHud.Append(_draft, extra);
                preview.SetDocument(candidate);
                var keys = extra.Texts.Concat(extra.Meters).Select(t => t.Binding?.SessionKey).OfType<string>();
                hint.Text = T("GenreHint") + " " + string.Join(", ", keys);
                add.IsEnabled = true;
            }
            catch (InvalidDataException)
            {
                candidate = null; add.IsEnabled = false; preview.SetDocument(_draft); hint.Text = T("GenreLimit");
            }
        };
        dialog.Content = grid; picker.SelectedIndex = 0;
        if (await dialog.ShowDialog<HudDocument?>(this) is not { } result) return;
        int first = _draft.Texts.Length;
        if (result.Texts.Length == first) first += _draft.Images.Length + _draft.Meters.Length;
        _draft = result;
        Refresh(first);
    }

    /// <summary>Looks up the current editor language without changing authored text.</summary>
    private static string T(string key) => EditorLocalization.Get(key);

    /// <summary>Creates a consistent localized action button.</summary>
    private static Button Button(string key, Action action)
    {
        var control = new Button { Content = T(key), Margin = new Thickness(0, 0, 5, 3) };
        control.Click += (_, _) => action();
        return control;
    }

    /// <summary>Refreshes list labels, selection and preview from the current immutable draft.</summary>
    private void Refresh(int index)
    {
        _refreshing = true;
        var elements=Items;
        var captions = elements.Select(t => (t is HudButton ? "▣ " : t is HudMeter ? "▰ " : t is HudImage ? "▧ " : "") +
            t.Text.Replace('\n', ' ').Replace('\r', ' ')[..Math.Min(40,t.Text.Length)]+(t.HiddenAtStart?" · "+T("HudStartHiddenShort"):"")+
            (t is HudButton{DisabledAtStart:true}?" · "+T("HudStartDisabledShort"):"")).ToArray();
        var duplicates=captions.GroupBy(x=>x,StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()>1)
            .Select(g=>g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var keys=captions.Select((caption,i)=>duplicates.Contains(caption)
            ?caption+"\n"+elements[i].Id.ToString("D"):caption).ToArray();
        _studioHudRows=new Dictionary<string,StudioHudRow>(StringComparer.Ordinal);
        for(int i=0;i<keys.Length;i++)
        {
            var element=elements[i];var role=HudStudioRole(element);
            string type=T(role.TypeKey);
            string title=element is HudButton or HudImage or HudMeter?captions[i][2..]:captions[i];
            _studioHudRows.Add(keys[i],new(element.Id,role.Glyph,role.Color,title,
                type+" · "+element.Text+"\n"+HudVisibilityCaption(element)+"\n"+element.Id.ToString("D"),type,element.Screen));
        }
        _list.ItemsSource=keys;
        _list.SelectedIndex = Items.Length == 0 ? -1 : Math.Clamp(index, 0, Items.Length - 1);
        _refreshing = false;
        LoadSelection();
        _preview.SetDocument(_draft);
        _manipulation.InvalidateVisual();
    }

    /// <summary>Loads one applied element, leaving all other draft elements untouched.</summary>
    private void LoadSelection()
    {
        int index = _list.SelectedIndex;
        _loadedSelection = index;
        bool selected = index >= 0 && index < Items.Length;
        RefreshHudStudioProperties(selected ? Items[index] : null);
        RefreshFocusFields(selected?Items[index]:null);
        RefreshReadyButtonGuide(selected?Items[index] as HudButton:null);
        RefreshGroupLayoutTools();
        RefreshInventoryCounterTools();RefreshGameDataTools();
        _text.IsEnabled = _anchor.IsEnabled = _color.IsEnabled = _remove.IsEnabled = _apply.IsEnabled = selected;
        _duplicate.IsEnabled=selected&&CanDuplicate(Items[index]);
        foreach (var field in _numbers) field.IsEnabled = selected;
        _initialHidden.IsEnabled=selected;_initialDisabled.IsVisible=selected&&Items[index] is HudButton;
        _background.IsEnabled = selected && (Items[index] is HudButton or HudMeter);
        _fill.IsEnabled = _minimum.IsEnabled = _maximum.IsEnabled = selected && Items[index] is HudMeter;
        _binding.IsEnabled = selected && Items[index] is not HudButton and not HudImage;
        _asset.IsEnabled = _slice.IsEnabled = selected && Items[index] is HudImage;
        if (!selected)
        {
            _initialHidden.IsChecked=false;_initialDisabled.IsChecked=false;
            _rotation.Text = "0";
            _text.Text = _color.Text = _background.Text = _fill.Text = _minimum.Text = _maximum.Text = "";
            _anchor.SelectedIndex = -1;
            _binding.SelectedIndex = -1;
            _sessionKey.Text = "";
            UpdateSessionKeyField();
            _asset.SelectedIndex = -1; _stretch.IsChecked = false; _slice.IsChecked=false;RefreshSliceControls();
            foreach (var field in _numbers) field.Text = "";
            return;
        }
        var item = Items[index];
        _initialHidden.IsChecked=item.HiddenAtStart;_initialDisabled.IsChecked=item is HudButton{DisabledAtStart:true};
        _binding.SelectedIndex = Array.FindIndex(_bindings, choice => item.Binding?.Source == HudValueSource.SessionInt
            ? choice.Binding?.Source == HudValueSource.SessionInt : choice.Binding == item.Binding);
        _sessionKey.Text = item.Binding?.SessionKey ?? "Счёт";
        UpdateSessionKeyField();
        _asset.SelectedIndex = item is HudImage picture ? Array.FindIndex(_assetPaths, path => StringComparer.Ordinal.Equals(path, picture.AssetPath)) : -1;
        _stretch.IsChecked = item is HudImage current && current.Stretch;
        var margins=(item as HudImage)?.NineSlice;
        _slice.IsChecked=margins is not null;
        int[] cuts=margins is null?[8,8,8,8]:[margins.Left,margins.Top,margins.Right,margins.Bottom];
        for(int i=0;i<4;i++)_margins[i].Text=cuts[i].ToString(CultureInfo.InvariantCulture);
        RefreshSliceControls();
        _background.Text = item switch { HudButton button => button.Background, HudMeter meter => meter.Background, _ => "" };
        _fill.Text = item is HudMeter m ? m.Fill : "";
        _minimum.Text = item is HudMeter min ? min.Minimum.ToString(CultureInfo.InvariantCulture) : "";
        _maximum.Text = item is HudMeter max ? max.Maximum.ToString(CultureInfo.InvariantCulture) : "";
        _rotation.Text = item.Rotation.ToString(CultureInfo.InvariantCulture);
        _text.Text = item.Text; _anchor.SelectedIndex = (int)item.Anchor; _color.Text = item.Color;
        double[] values = [item.OffsetX, item.OffsetY, item.Width, item.Height, item.FontSize];
        for (int i = 0; i < values.Length; i++) _numbers[i].Text = values[i].ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Only a selected image can use margins; simple stretch and nine-slice are mutually exclusive.</summary>
    private void RefreshSliceControls()
    {
        bool enabled=_slice.IsEnabled&&_slice.IsChecked==true;
        _stretch.IsEnabled=_slice.IsEnabled&&!enabled;
        _marginFields.IsVisible=enabled;
        foreach(var field in _margins)field.IsEnabled=enabled;
    }

    /// <summary>Enables literal key editing only when a read-only session binding is selected.</summary>
    private void UpdateSessionKeyField()
    {
        _sessionKey.IsEnabled=_binding.IsEnabled && (_binding.SelectedItem as BindingChoice)?.Binding?.Source==HudValueSource.SessionInt;
        _studioHudSession.IsVisible = _sessionKey.IsEnabled;
        _sessionSuggestions.IsVisible=_sessionKey.IsEnabled;
        if(_sessionKey.IsEnabled)
            _sessionSuggestions.RefreshKeys(SceneSessionKeyCatalog.WithDefaults(SceneSessionKeyCatalog.Collect(_sessionGraph,_draft,_sessionEntities),_reuseContext?.Project.SessionDefaults,_reuseContext is {} context?ProjectItems.List(context.Project):null));
        else _sessionSuggestions.IsEnabled=false;
    }

    /// <summary>Commit the previous inspector before navigating; an invalid edit stays selected for correction.</summary>
    private void AcceptHudSelection()
    {
        if (_refreshing) return;
        int target = _list.SelectedIndex;
        if (_loadedSelection >= 0 && _loadedSelection < Items.Length && target != _loadedSelection)
        {
            var before = _draft;
            if (!CommitHudForm(_loadedSelection))
            {
                _refreshing = true;
                try { _list.SelectedIndex = _loadedSelection; }
                finally { _refreshing = false; }
                return;
            }
            if (!ReferenceEquals(before, _draft))
            {
                Refresh(target);
                return;
            }
        }
        LoadSelection();
        _manipulation.InvalidateVisual();
    }

    /// <summary>One pointer gesture is one reversible draft edit, regardless of pointer event count.</summary>
    private void ChangeHudPlacement(IEnumerable<HudText> items)
    {
        var changed = items.ToArray();
        if (Items.SequenceEqual(changed)) return;
        var candidate = WithItems(changed);
        if (_manipulation.GestureActive)
        {
            _gestureBefore ??= _draft;
            _layoutBefore = _gestureBefore;
        }
        else _layoutBefore = _draft;
        _layoutAfter = candidate;
        _draft = candidate;
        _preview.SetAuthoringTranslation(_draft);
        LoadSelection();
    }

    /// <summary>Validates an entire edit before replacing the selected element or its preview.</summary>
    private bool Apply()
    {
        int index = _list.SelectedIndex;
        if (index < 0) return true;
        if (!CommitHudForm(index)) return false;
        Refresh(index);
        return true;
    }

    private bool CommitHudForm(int index)
    {
        if (!TryReadSelection(index, out var candidate, out var elements)) return false;
        // Exact no-op preserves both undo and redo snapshots. Edits remain in the HUD draft until Save.
        if (!Items.SequenceEqual(elements))
        {
            _layoutBefore = _draft;
            _layoutAfter = candidate;
            _draft = candidate;
        }
        _status.Text = "";
        return true;
    }

    /// <summary>Validate pending form fields without mutating the draft, selection or history.</summary>
    private bool TryReadSelection(int index,out HudDocument candidate,out HudText[] elements)
    {
        candidate=_draft;elements=Items;
        if(index<0||index>=elements.Length)return false;
        var values = new double[_numbers.Length];
        for (int i = 0; i < values.Length; i++)
            if (!double.TryParse(_numbers[i].Text, NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) &&
                !double.TryParse(_numbers[i].Text, NumberStyles.Float, CultureInfo.CurrentCulture, out values[i]))
            { _status.Text = T("HudInvalid"); return false; }
        if (!double.TryParse(_rotation.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double rotation) ||
            !double.IsFinite(rotation) || rotation is < -180 or > 180)
        { _status.Text = T("HudInvalid"); return false; }
        var binding = (_binding.SelectedItem as BindingChoice)?.Binding;
        if (binding?.Source == HudValueSource.SessionInt)
            binding = binding with { SessionKey = _sessionKey.Text };
        if(!TryReadFocusPolicy(out var focusPolicy,out var group))return false;
        bool keepStateLabels=binding?.Source==HudValueSource.SessionInt&&elements[index].Binding?.Source==HudValueSource.SessionInt&&binding.SessionKey==elements[index].Binding!.SessionKey;
        elements[index] = elements[index] with { Text = _text.Text ?? "", Anchor = (HudAnchor)_anchor.SelectedIndex,
            OffsetX = values[0], OffsetY = values[1], Width = values[2], Height = values[3], FontSize = values[4], Rotation = rotation, Color = _color.Text ?? "", Binding = binding, StateLabels=keepStateLabels?elements[index].StateLabels:null,UnknownStateLabel=keepStateLabels?elements[index].UnknownStateLabel:null,StateGateKey=keepStateLabels?elements[index].StateGateKey:null,StateGateLabel=keepStateLabels?elements[index].StateGateLabel:null,QuestReference=keepStateLabels?elements[index].QuestReference:null, HiddenAtStart=_initialHidden.IsChecked==true,FocusPolicy=focusPolicy,Screen=group };
        if (elements[index] is HudButton button) elements[index] = button with { Background = _background.Text ?? "", DisabledAtStart=_initialDisabled.IsChecked==true };
        if (elements[index] is HudMeter meter)
        {
            if (!int.TryParse(_minimum.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int minimum) ||
                !int.TryParse(_maximum.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int maximum))
            { _status.Text = T("HudInvalid"); return false; }
            elements[index] = meter with { Minimum = minimum, Maximum = maximum, Fill = _fill.Text ?? "", Background = _background.Text ?? "" };
        }
        if (elements[index] is HudImage image)
        {
            if (_asset.SelectedIndex < 0 || _asset.SelectedIndex >= _assetPaths.Length)
            { _status.Text = T("HudImageMissing"); return false; }
            string asset=_assetPaths[_asset.SelectedIndex];
            HudNineSlice? margins=null;
            if(_slice.IsChecked==true)
            {
                var cuts=new int[4];
                for(int i=0;i<cuts.Length;i++)
                    if(!int.TryParse(_margins[i].Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out cuts[i]))
                    { _status.Text=T("HudNineSliceInvalid");return false; }
                margins=new(cuts[0],cuts[1],cuts[2],cuts[3]);
                if(_imageCache?.Get(asset) is not {} bitmap||!margins.Fits(bitmap.PixelSize.Width,bitmap.PixelSize.Height))
                { _status.Text=T("HudNineSliceInvalid");return false; }
            }
            elements[index] = image with { AssetPath = asset, Stretch = margins is null&&_stretch.IsChecked == true, NineSlice=margins, Binding = null };
        }
        candidate = WithItems(elements);
        try { HudLayout.Validate(candidate); }
        catch (InvalidDataException) { _status.Text = T("HudInvalid"); return false; }
        return true;
    }

    /// <summary>Adds one independent text item within the document limit.</summary>
    private void Add()=>AddBoundText(null);
    private void AddBoundText(ParameterRow? parameter)
    {
        if (_draft.Texts.Length >= HudLayout.MaxTexts) { _status.Text = T("HudLimit"); return; }
        if (!Apply()) return;
        var item = new HudText { Id = Guid.NewGuid(), Text = parameter is null?T("HudDefaultText"):parameter.Label+" · ", Binding=parameter?.Source, Anchor = HudAnchor.TopLeft,
            OffsetX = 12, OffsetY = 12 + 30 * _draft.Texts.Length, Width = 260, Height = 64, FontSize = 22, Color = "#FFFFFF" };
        // Offset remains valid even when adding all 32 items; the layout also clamps to screen bounds.
        item = item with { OffsetY = Math.Min(480, item.OffsetY) };
        _draft = _draft with { Texts = _draft.Texts.Append(item).ToArray() };
        Refresh(_draft.Texts.Length - 1);
    }

    /// <summary>Creates a button with its own stable identity and default centered layout.</summary>
    private void AddButton()
    {
        if (_draft.Buttons.Length >= HudLayout.MaxButtons) { _status.Text = T("HudButtonLimit"); return; }
        if (!Apply()) return;
        var item = new HudButton { Id = Guid.NewGuid(), Text = T("HudDefaultButton"), Anchor = HudAnchor.Center,
            OffsetX = 0, OffsetY = Math.Min(240, _draft.Buttons.Length * 48), Width = 200, Height = 44, FontSize = 20,
            Color = "#FFFFFF", Background = "#405A78" };
        _draft = _draft with { Buttons = _draft.Buttons.Append(item).ToArray() };
        Refresh(Items.Length - 1);
    }

    /// <summary>Adds a passive meter with an initial health binding and an authored range.</summary>
    private void AddMeter()=>AddBoundMeter(null);
    private void AddBoundMeter(ParameterRow? parameter)
    {
        if (_draft.Meters.Length >= HudLayout.MaxMeters) { _status.Text = T("HudMeterLimit"); return; }
        if (!Apply()) return;
        var item = new HudMeter { Id = Guid.NewGuid(), Text = parameter is null?T("HudDefaultMeter"):parameter.Label+" · ", Anchor = HudAnchor.BottomLeft,
            OffsetX = 12, OffsetY = Math.Min(460, 12 + _draft.Meters.Length * 36), Width = 220, Height = 32, FontSize = 16,
            Color = "#FFFFFF", Fill = "#397E6D", Background = "#263142", Minimum = parameter?.Low??0, Maximum = parameter?.High??100,
            Binding = parameter?.Source??new HudBinding { Source = HudValueSource.Health } };
        _draft = _draft with { Meters = _draft.Meters.Append(item).ToArray() };
        Refresh(_draft.Texts.Length + _draft.Images.Length + _draft.Meters.Length - 1);
    }

    /// <summary>Enumerates bounded direct image references without following redirected project paths.</summary>
    private static string[] ListImages(string directory)
    {
        try
        {
            var folder = Path.Combine(directory, "Assets", "Sprites");
            if (!Directory.Exists(folder) || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(Path.Combine(directory, "Assets")) & FileAttributes.ReparsePoint) != 0) return [];
            return Directory.EnumerateFiles(folder).Take(4096).Select(file => "Assets/Sprites/" + Path.GetFileName(file))
                .Where(path => HudLayout.IsAssetPath(path) && ProjectSpritePath.Resolve(directory, path) is not null).ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>Adds one picture using a preexisting project asset; no source file is modified.</summary>
    private void AddImage()
    {
        if (_draft.Images.Length >= HudLayout.MaxImages) { _status.Text = T("HudImageLimit"); return; }
        if (_assetPaths.Length == 0) { _status.Text = T("HudImportImage"); return; }
        if (!Apply()) return;
        var label = Path.GetFileNameWithoutExtension(_assetPaths[0]);
        var item = new HudImage { Id = Guid.NewGuid(), Text = string.IsNullOrWhiteSpace(label) ? T("HudImageAsset") : label, AssetPath = _assetPaths[0],
            Anchor = HudAnchor.TopLeft, OffsetX = 12, OffsetY = 60, Width = 96, Height = 96, FontSize = 14, Color = "#FFFFFF" };
        _draft = _draft with { Images = _draft.Images.Append(item).ToArray() };
        Refresh(_draft.Texts.Length + _draft.Images.Length - 1);
    }

    /// <summary>Add one ready image with exact preview, original local source and independent HUD identity.</summary>
    private async Task AddReadyArtAsync()
    {
        if(_draft.Images.Length>=HudLayout.MaxImages){_status.Text=T("HudImageLimit");return;}
        if(_projectDirectory is not {} directory)return;
        try
        {
            var result=await new ReadyHudArtWindow(favorites:_readyArtFavorites).ShowDialog<ReadyHudArtWindow.Result?>(this);
            if(result is null||_draft.Images.Length>=HudLayout.MaxImages||!Apply())return;
            var choice=result.Entry;
            string path=ReadyHudArtCatalog.Publish(directory,_assetPaths,choice,result.Tint);
            _assetPaths=_assetPaths.Append(path).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase).ThenBy(p=>p,StringComparer.Ordinal).ToArray();
            _asset.ItemsSource=_assetPaths.Select(p=>p["Assets/Sprites/".Length..]).ToArray();
            var item=new HudImage{Id=Guid.NewGuid(),Text=T(choice.NameKey),AssetPath=path,
                Anchor=choice.IsFrame?HudAnchor.Center:HudAnchor.TopLeft,
                OffsetX=choice.IsFrame?0:12,OffsetY=choice.IsFrame?0:60,Width=choice.IsFrame?300:64,Height=choice.IsFrame?180:64,
                FontSize=14,Color="#FFFFFF",NineSlice=choice.IsFrame?ReadyHudArtCatalog.Margins:null};
            _draft=_draft with{Images=_draft.Images.Append(item).ToArray()};
            Refresh(_draft.Texts.Length+_draft.Images.Length-1);
            _status.Text=EditorLocalization.Format("HudArtAdded",path);
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or NotSupportedException)
        {_status.Text=error.Message;}
    }

    /// <summary>Replace only the selected image source and its explicitly reviewed slice/fit mode, retaining UUID and all other fields.</summary>
    private async Task ReplaceReadyArtAsync()
    {
        if(_projectDirectory is not {} directory)return;
        int index=_list.SelectedIndex;
        if(index<0||index>=Items.Length||Items[index] is not HudImage)return;
        if(!TryReadSelection(index,out _,out var elements)||elements[index] is not HudImage reviewed)return;
        var before=_draft;
        try
        {
            var result=await new ReadyHudArtWindow(reviewed,_readyArtFavorites).ShowDialog<ReadyHudArtWindow.Result?>(this);
            if(result is null)return;
            if(!ReferenceEquals(before,_draft)||_list.SelectedIndex!=index||!TryReadSelection(index,out _,out var current)||current[index] is not HudImage picture||picture!=reviewed)
            {_status.Text=T("HudArtReplaceChanged");return;}
            string path=ReadyHudArtCatalog.Publish(directory,_assetPaths,result.Entry,result.Tint);
            current[index]=picture with {AssetPath=path,NineSlice=result.Entry.IsFrame?ReadyHudArtCatalog.Margins:null,
                Stretch=!result.Entry.IsFrame&&picture.NineSlice is null&&picture.Stretch};
            var replacement=WithItems(current);HudLayout.Validate(replacement);
            _assetPaths=_assetPaths.Append(path).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase).ThenBy(p=>p,StringComparer.Ordinal).ToArray();
            _asset.ItemsSource=_assetPaths.Select(p=>p["Assets/Sprites/".Length..]).ToArray();
            _draft=replacement;Refresh(index);_status.Text=EditorLocalization.Format("HudArtReplaced",path);
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or NotSupportedException)
        {_status.Text=error.Message;}
    }

    /// <summary>Add a project-local sample frame and its nine-slice element in one explicit action.</summary>
    private void AddFrame()
    {
        if(_draft.Images.Length>=HudLayout.MaxImages){_status.Text=T("HudImageLimit");return;}
        if(_projectDirectory is not {} directory||!Apply())return;
        try
        {
            string path=HudFrameExample.Create(directory);
            _assetPaths=_assetPaths.Append(path).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase).ThenBy(path=>path,StringComparer.Ordinal).ToArray();
            _asset.ItemsSource=_assetPaths.Select(p=>p["Assets/Sprites/".Length..]).ToArray();
            var item=new HudImage{Id=Guid.NewGuid(),Text=T("HudDefaultFrame"),AssetPath=path,Anchor=HudAnchor.Center,
                OffsetX=0,OffsetY=0,Width=300,Height=180,FontSize=18,Color="#FFFFFF",NineSlice=HudFrameExample.Margins};
            _draft=_draft with{Images=_draft.Images.Append(item).ToArray()};
            Refresh(_draft.Texts.Length+_draft.Images.Length-1);
            _status.Text=EditorLocalization.Format("HudFrameCreated",path);
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or NotSupportedException)
        {_status.Text=error.Message;}
    }

    /// <summary>Releases only this modal's cached bitmap resources.</summary>
    protected override void OnClosed(EventArgs e)
    {
        _imageCache?.Dispose();
        base.OnClosed(e);
    }

    /// <summary>Splits the combined property list into independently serialized element types.</summary>
    private HudDocument WithItems(IEnumerable<HudText> items)
    {
        var list = items.ToArray();
        return _draft with { Texts = list.Where(x => x is not HudButton and not HudMeter and not HudImage).ToArray(), Buttons = list.OfType<HudButton>().ToArray(), Meters = list.OfType<HudMeter>().ToArray(), Images = list.OfType<HudImage>().ToArray() };
    }

    /// <summary>Check the actual authored type quota before constructing an independent duplicate.</summary>
    private bool CanDuplicate(HudText item)=>item switch
    {
        HudButton=>_draft.Buttons.Length<HudLayout.MaxButtons,
        HudImage=>_draft.Images.Length<HudLayout.MaxImages,
        HudMeter=>_draft.Meters.Length<HudLayout.MaxMeters,
        _=>_draft.Texts.Length<HudLayout.MaxTexts
    };

    /// <summary>Clone the selected draft element with a fresh UUID and a visible in-bounds offset, retaining styling and bindings.</summary>
    private void DuplicateSelected()
    {
        int index=_list.SelectedIndex;
        if(index<0||index>=Items.Length)return;
        if(!CanDuplicate(Items[index])){_status.Text=T("HudLimit");return;}
        if(!Apply())return;
        var item=Items[index];
        // Derive the new offsets from the real reference placement so edge-anchored and centered elements move correctly.
        var position=HudLayout.Arrange(_draft,HudLayout.ReferenceWidth,HudLayout.ReferenceHeight).Single(p=>p.Element.Id==item.Id);
        double maxX=HudLayout.ReferenceWidth-position.Width,maxY=HudLayout.ReferenceHeight-position.Height;
        static double Shift(double value,double maximum)=>value+16<=maximum?value+16:
            value>=16?value-16:value<maximum/2?maximum:0;
        double x=Shift(position.X,maxX),y=Shift(position.Y,maxY);
        double offsetX=item.Anchor switch
        {HudAnchor.TopRight or HudAnchor.BottomRight=>maxX-x,HudAnchor.Center=>x-maxX/2,_=>x};
        double offsetY=item.Anchor switch
        {HudAnchor.BottomLeft or HudAnchor.BottomRight=>maxY-y,HudAnchor.Center=>y-maxY/2,_=>y};
        var copy=item with {Id=Guid.NewGuid(),OffsetX=offsetX,OffsetY=offsetY};
        var candidate=WithItems(Items.Append(copy));
        HudLayout.Validate(candidate);
        _draft=candidate;
        Refresh(Array.FindIndex(Items,element=>element.Id==copy.Id));
        // Button events belong to the exact original button UUID and are deliberately not cloned.
        _status.Text=item is HudButton?T("HudStudioDuplicateButtonNote"):T("HudStudioDuplicateDone");
    }

    /// <summary>Removes the selected item from the draft only; closing without save keeps the original document.</summary>
    private void Remove()
    {
        int index = _list.SelectedIndex;
        if (index < 0) return;
        // A failed save can report that this UUID is still used by a graph.
        // Keep the ordinary draft Undo available so the author can restore it without losing other edits.
        CommitFocusChange(WithItems(Items.Where((_, i) => i != index)),index);
        _status.Text = "";
    }
}

public partial class MainWindow
{
    /// <summary>Applies a complete HUD edit as one scene history command.</summary>
    private async void OnSceneHudClick(object? sender, RoutedEventArgs args) => await ShowHudEditorAsync();

    /// <summary>Open the existing HUD authoring draft, optionally selecting an exact diagnosed image UUID.</summary>
    private async Task ShowHudEditorAsync(Guid? initialSelection = null)
    {
        if (_currentScene is not { } scene || _dragEntityId.HasValue || _switching || _confirming || _saving) return;
        try
        {
            var previous = SceneHud.Read(scene);
            if (initialSelection is Guid id && !previous.Images.Any(image => image.Id == id)) return;
            var project = _currentProject;
            var originalGraph = project is not null ? await ProjectService.ReadSceneGraphSourceAsync(project, scene) : null;
            if (!ReferenceEquals(_currentScene, scene) || !ReferenceEquals(_currentProject, project)) return;
            var directory = project is not null ? Path.GetDirectoryName(project.ProjectFilePath) : null;
            var reuse = project is not null ? new HudReuseContext(_projectService, project, scene,
                () => ReferenceEquals(_currentScene, scene) && ReferenceEquals(_currentProject, project) &&
                    !_saving && !_switching && !_confirming) : null;
            bool Current()=>ReferenceEquals(_currentScene,scene)&&ReferenceEquals(_currentProject,project)&&
                !_saving&&!_switching&&!_confirming;
            bool Same(HudDocument result)=>previous.Texts.SequenceEqual(result.Texts)&&previous.Buttons.SequenceEqual(result.Buttons)&&
                previous.Meters.SequenceEqual(result.Meters)&&previous.Images.SequenceEqual(result.Images);
            HudDocument? validatedDocument=null;
            ForgeSceneManifest? validatedScene=null;
            string Stale()=>ProjectItems.L("Сцена или проект изменились. Закройте окно и откройте редактор снова.",
                "Scene or project changed. Close and reopen the editor.");
            async Task<string?> ValidateSave(HudDocument result)
            {
                validatedDocument=null;validatedScene=null;
                if(!Current())return Stale();
                if(Same(result)){validatedDocument=result;validatedScene=scene;return null;}
                var next=SceneHud.Write(scene,result);
                if(directory is not null)SceneHud.ValidateImageReferences(directory,next);
                // Review the actual current graph while the author's modal and draft are still open.
                if(project is not null)
                {
                    var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
                    if(!Current())return Stale();
                    SceneHud.ValidateBindings(next,source?.Document);
                    var elements=SceneHud.Elements(next).Select(element=>element.Id).ToHashSet();
                    if(source?.Document.Nodes?.Any(n=>n is not null&&
                         (((n.NodeTypeId is GraphNodeTypes.UiClick or GraphNodeTypes.SetHudButtonText or GraphNodeTypes.SetHudButtonEnabled)&&SceneGraphDraft.ReadId(n,"button_id") is Guid button&&!result.Buttons.Any(b=>b.Id==button))||
                         (n.NodeTypeId==GraphNodeTypes.SetHudVisible&&SceneGraphDraft.ReadId(n,"element_id") is Guid element&&!elements.Contains(element))||
                         (n.NodeTypeId==GraphNodeTypes.SetHudText&&SceneGraphDraft.ReadId(n,"element_id") is Guid caption&&!result.Texts.Any(t=>t.Id==caption&&t.Binding is null))))==true)
                        return EditorLocalization.Get("HudElementInUse");
                }
                else SceneHud.ValidateBindings(next,null);
                validatedDocument=result;validatedScene=next;
                return null;
            }
            var dialog=new HudEditorWindow(previous,originalGraph?.Document.Variables,directory,initialSelection,
                originalGraph?.Document,scene.Entities,reuse,validateSave:ValidateSave);
            var result=await dialog.ShowDialog<HudDocument?>(this);
            if(result is null||!Current()||Same(result)||!ReferenceEquals(result,validatedDocument)||validatedScene is null)return;
            RememberScene();
            _currentScene=validatedScene;
            SetStatus(EditorLocalization.Get("HudSaved"));
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException) { SetStatus(error.Message); }
    }
}
