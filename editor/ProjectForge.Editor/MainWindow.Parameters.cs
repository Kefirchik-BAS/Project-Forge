using Avalonia;
using Avalonia.Layout;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private readonly InspectorWorkspacePreferences _openedParameters = InspectorWorkspacePreferences.LoadDefault();

    /// <summary>Use the project, scene and entity IDs to reject delayed menu commands after selection changes.</summary>
    private InspectorObjectKey? InspectorIdentity(Guid? entity) =>
        entity is Guid id && _currentProject is { } project && _currentScene is { } scene
            ? new InspectorObjectKey(project.ProjectId, scene.SceneId, id) : null;

    /// <summary>Keep session preferences even if the local profile is temporarily unwritable.</summary>
    private void SaveInspectorWorkspace()
    {
        if (!_openedParameters.TrySave()) Log(EditorLocalization.Get("InspectorWorkspaceSaveFailed"));
    }

    private readonly Dictionary<Expander, bool> _inspectorSearchExpansions = new();
    private string _lastInspectorQuery = "";
    private InspectorObjectKey? _lastInspectorSearchObject;
    private bool _lastInspectorFavoritesOnly;

    /// <summary>Read labels (not editable field values) for case-insensitive section-level search.</summary>
    private static bool InspectorSectionMatches(Expander section, string key, string[] terms)
    {
        if (terms.Length == 0) return true;
        var labels = new List<string> { EditorLocalization.Get(key), key };
        foreach (var item in section.GetLogicalDescendants())
        {
            if (item is TextBlock { Text: { } label }) labels.Add(label);
            else if (item is ContentControl { Content: string content }) labels.Add(content);
        }
        // Every word must occur somewhere within this section, so "цвет свет" can find Lighting.
        return terms.All(term => labels.Any(label => label.Contains(term, StringComparison.CurrentCultureIgnoreCase)));
    }

    /// <summary>Filter the selected object's inspector on text changes, never recording scene history.</summary>
    private void OnInspectorSearchChanged(object? sender, TextChangedEventArgs args) =>
        RefreshParameterMenu(_currentScene?.Entities.FirstOrDefault(e => e.Id == _selectedEntityId));

    /// <summary>Combine favorites-only mode with the existing search; selection and fields remain untouched.</summary>
    private void OnInspectorFavoritesOnlyClick(object? sender, RoutedEventArgs args) =>
        RefreshParameterMenu(_currentScene?.Entities.FirstOrDefault(e => e.Id == _selectedEntityId));

    /// <summary>Offer stable section names in a local preferences dialog.</summary>
    private async void OnInspectorFavoritesConfigureClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is null) return;
        await BuildInspectorFavoritesDialog().ShowDialog(this);
    }

    /// <summary>Choose favorites together; cancel or close without applying preserves the previous set.</summary>
    private Window BuildInspectorFavoritesDialog()
    {
        string T(string key) => EditorLocalization.Get(key);
        var dialog = new Window { Title = T("InspectorFavoritesConfigure"), Width = 390, Height = 535,
            MinWidth = 315, MinHeight = 340, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var root = new Grid { Margin = new Thickness(12), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 8 };
        root.Children.Add(new TextBlock { Text = T("InspectorFavoritesHint"), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        var options = new StackPanel { Spacing = 3 };
        var boxes = InspectorWorkspacePreferences.FavoriteSections.Select(key => new CheckBox
        {
            Content = T(key), Tag = key, IsChecked = _openedParameters.IsFavorite(key), Name = "Favorite_" + key
        }).ToArray();
        foreach (var box in boxes) options.Children.Add(box);
        var scroll = new ScrollViewer { Content = options };
        Grid.SetRow(scroll, 1); root.Children.Add(scroll);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var clear = new Button { Content = T("InspectorFavoritesClear"), Name = "InspectorFavoritesClear", Margin = new Thickness(0,0,6,0) };
        var apply = new Button { Content = T("ButtonSave"), Name = "InspectorFavoritesSave", IsDefault = true, Margin = new Thickness(0,0,6,0) };
        var close = new Button { Content = T("WorkspaceProfileClose"), Name = "InspectorFavoritesCancel", IsCancel = true };
        actions.Children.Add(clear); actions.Children.Add(apply); actions.Children.Add(close);
        Grid.SetRow(actions, 2); root.Children.Add(actions); dialog.Content = root;
        clear.Click += (_, _) => { foreach (var box in boxes) box.IsChecked = false; };
        close.Click += (_, _) => dialog.Close();
        apply.Click += (_, _) =>
        {
            if (_openedParameters.SetFavorites(boxes.Where(box => box.IsChecked == true).Select(box => (string)box.Tag!)))
            {
                _lastInspectorQuery = ""; // A newly visible matching section should expand like a new search.
                SaveInspectorWorkspace();
            }
            RefreshParameterMenu(_currentScene?.Entities.FirstOrDefault(e => e.Id == _selectedEntityId));
            dialog.Close();
        };
        return dialog;
    }

    /// <summary>Return to the normal inspector and restore expansion states from before the filter.</summary>
    private void OnClearInspectorSearch(object? sender, RoutedEventArgs args) => InspectorSearch.Text = "";

    /// <summary>Reveal existing components and offer unconfigured sections without mutating scene data.</summary>
    private void RefreshParameterMenu(ForgeSceneEntity? entity)
    {
        var menu = new ContextMenu();
        var choices=new List<InspectorComponentChoice>();
        var identity = InspectorIdentity(entity?.Id);
        string query = InspectorSearch.Text?.Trim() ?? "";
        bool searching = query.Length != 0 && identity is not null;
        bool favoritesOnly = InspectorFavoritesOnly.IsChecked == true && identity is not null;
        InspectorFavoritesOnly.IsEnabled = entity is not null;
        InspectorFavoritesConfigure.IsEnabled = _currentProject is not null;
        string[] terms = searching ? query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];
        bool newSearch = searching && (query != _lastInspectorQuery || identity != _lastInspectorSearchObject ||
            favoritesOnly != _lastInspectorFavoritesOnly);
        if (!searching)
        {
            foreach (var saved in _inspectorSearchExpansions) saved.Key.IsExpanded = saved.Value;
            _inspectorSearchExpansions.Clear();
        }
        _lastInspectorQuery = searching ? query : "";
        _lastInspectorSearchObject = searching ? identity : null;
        _lastInspectorFavoritesOnly = favoritesOnly;
        InspectorSearch.IsEnabled = entity is not null;
        ClearInspectorSearch.IsEnabled = query.Length != 0;
        int visibleMatches = 0;
        EditObjectLayersButton.IsEnabled = entity is not null && !_fixedObjects.Contains(entity.Id);
        foreach (var card in InspectorScrollViewer.GetLogicalDescendants().OfType<Border>())
        {
            if (card.Child is not Expander { Tag: string key } section) continue;
            bool used = entity is not null && key switch
            {
                "HeadingObject" or "HeadingTransform" => true,
                "HeadingSpriteAssets" => ForgeSceneSprite2D.ReadAssetPath(entity) is not null,
                // A plain sprite already has editable default appearance; don't make the author first
                // reveal a fictitious missing component merely to choose its color.
                "SpritePresentationHeading" => SceneSpritePresentation.Read(entity) is not null ||
                    (entity.PrefabInstance is null && ForgeSceneSprite2D.IsValidAssetPath(ForgeSceneSprite2D.ReadAssetPath(entity))),
                "DecorHeading" => SceneDecorBehaviour.Read(entity) is not null,
                // First player setup is an authoring action on a normal sprite, even before assignment.
                "PlayerHeading" => ScenePlayer.Read(_currentScene).Id == entity.Id || StaticSizeCandidate(entity, out _),
                "CameraHeading" => SceneCamera.Read(_currentScene).Target == entity.Id,
                "ColliderHeader" => SceneBox2D.Read(entity) is not null || StaticSizeCandidate(entity, out _),
                "LightHeading" => SceneLighting2D.Read(entity) is not null,
                "ParticleHeading" => SceneParticleEmitter.Read(entity) is not null,
                // First-clip creation and set import are authoring actions on an ordinary sprite,
                // even before an animation component exists. Keep their containing card discoverable.
                "HeadingAnimation" => SceneAnimationLibrary.Read(entity) is not null ||
                    (entity.PrefabInstance is null && ForgeSceneSprite2D.IsValidAssetPath(ForgeSceneSprite2D.ReadAssetPath(entity))),
                _ => true
            };
            used |= identity is { } objectKey && _openedParameters.IsRevealed(objectKey, key);
            bool matches = (!favoritesOnly || _openedParameters.IsFavorite(key)) && InspectorSectionMatches(section, key, terms);
            card.IsVisible = used && matches;
            if (card.IsVisible) visibleMatches++;
            if (searching)
            {
                _inspectorSearchExpansions.TryAdd(section, section.IsExpanded);
                if (card.IsVisible && newSearch) section.IsExpanded = true;
            }
            if (used || entity is null || !matches) continue;
            var option = new MenuItem { Header = EditorLocalization.Get(key),Tag=key };
            ToolTip.SetTip(option,EditorLocalization.Get("Help"+key));
            choices.Add(new(key,EditorLocalization.Get(key),"Help"+key,option));
            option.Click += (_, _) =>
            {
                if (identity is not { } target || InspectorIdentity(_selectedEntityId) != target) return;
                if (_openedParameters.Reveal(target, key)) SaveInspectorWorkspace();
                card.IsVisible = section.IsExpanded = true;
                if (_inspectorSearchExpansions.ContainsKey(section)) _inspectorSearchExpansions[section] = true;
                option.IsEnabled = false;
                // Let Avalonia finish routing the menu click before replacing its open popup.
                Dispatcher.UIThread.Post(() =>
                {
                    if (InspectorIdentity(_selectedEntityId) != target) return;
                    RefreshParameterMenu(_currentScene?.Entities.FirstOrDefault(e => e.Id == target.Entity));
                    section.BringIntoView();
                }, DispatcherPriority.Loaded);
            };
            menu.Items.Add(option);
        }
        // Route parameter editing through the graph session so revision checks and undo remain shared.
        if(identity is {} targetKey && !favoritesOnly && _groupSelection.Length<=1 &&
            !_fixedObjects.Contains(targetKey.Entity) &&
            (!searching || terms.All(term=>EditorLocalization.Get("OwnParameters").Contains(term,StringComparison.OrdinalIgnoreCase))))
        {
            var parameters=new MenuItem { Header=EditorLocalization.Get("OwnParameters"),Name="InspectorOwnedParameters" };
            ToolTip.SetTip(parameters,EditorLocalization.Get("OwnHint"));
            parameters.Click+=async (_,_)=>{
                if(InspectorIdentity(_selectedEntityId)!=targetKey || _fixedObjects.Contains(targetKey.Entity))return;
                await ShowSceneGraphAsync(initialObject:targetKey.Entity);
            };
            menu.Items.Add(parameters);
            choices.Add(new("OwnParameters",EditorLocalization.Get("OwnParameters"),"OwnHint",parameters));
        }
        var canAdd = menu.Items.Count > 0;
        if(identity is {} catalogIdentity&&choices.Count>0)
        {
            var catalog=new MenuItem{Name="InspectorComponentCatalog",Header=EditorLocalization.Get("InspectorComponentCatalogTitle")};
            ToolTip.SetTip(catalog,EditorLocalization.Get("InspectorComponentCatalogHelp"));
            var available=choices.ToArray();
            catalog.Click+=async(_,_)=>
            {
                if(!TryInspectorHeaderTarget(out var originalScene,out var originalEntity)||
                    InspectorIdentity(originalEntity.Id)!=catalogIdentity||!ReferenceEquals(InspectorScrollViewer.ContextMenu,menu))return;
                menu.Close();
                var choice=await new InspectorComponentCatalogWindow(originalEntity.Name,available).ShowDialog<InspectorComponentChoice?>(this);
                if(choice is null||!available.Contains(choice)||!ReferenceEquals(originalScene,_currentScene)||
                    !TryInspectorHeaderTarget(out _,out var actual)||InspectorIdentity(actual.Id)!=catalogIdentity||
                    !ReferenceEquals(InspectorScrollViewer.ContextMenu,menu)||!choice.Command.IsEnabled)return;
                choice.Command.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            };
            menu.Items.Insert(0,new Separator());menu.Items.Insert(0,catalog);
        }
        InspectorSearchStatus.IsVisible = (searching || favoritesOnly) && visibleMatches == 0;
        InspectorSearchStatus.Text = EditorLocalization.Get(favoritesOnly && !InspectorWorkspacePreferences.FavoriteSections.Any(_openedParameters.IsFavorite)
            ? "InspectorFavoritesEmpty" : canAdd ? "InspectorSearchAddMatch" : favoritesOnly ? "InspectorFavoritesNoMatch" : "InspectorSearchNoMatch");
        if (identity is { } selected && _openedParameters.HasOverrides(selected))
        {
            if (canAdd) menu.Items.Add(new Separator());
            var reset = new MenuItem { Header = EditorLocalization.Get("InspectorResetReveals") };
            reset.Click += (_, _) =>
            {
                if (InspectorIdentity(_selectedEntityId) != selected) return;
                if (_openedParameters.Reset(selected)) SaveInspectorWorkspace();
                reset.IsEnabled = false;
                Dispatcher.UIThread.Post(() =>
                {
                    if (InspectorIdentity(_selectedEntityId) != selected) return;
                    RefreshParameterMenu(_currentScene?.Entities.FirstOrDefault(e => e.Id == selected.Entity));
                }, DispatcherPriority.Loaded);
            };
            menu.Items.Add(reset);
        }
        AddParameter.Content = EditorLocalization.Get(canAdd || menu.Items.Count == 0 ? "AddParameterLabel" : "InspectorSectionsLabel");
        AddParameter.IsEnabled = menu.Items.Count > 0;
        InspectorScrollViewer.ContextMenu = AddParameter.IsEnabled ? menu : null;
        RefreshOwnedParameters();
    }

    /// <summary>Open the same exact component/parameter menu from the sticky inspector action or right click.</summary>
    private void OnAddParameterClick(object? sender, RoutedEventArgs args) =>
        InspectorScrollViewer.ContextMenu?.Open(InspectorScrollViewer);
}
