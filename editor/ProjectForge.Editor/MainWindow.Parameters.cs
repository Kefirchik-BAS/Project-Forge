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
            // Distinguish authored components from editor-only visibility and from default settings on a compatible object.
            bool configured = entity is not null && key switch
            {
                "HeadingObject" or "HeadingTransform" => true,
                "HeadingSpriteAssets" => ForgeSceneSprite2D.ReadAssetPath(entity) is not null,
                "SpritePresentationHeading" => SceneSpritePresentation.Read(entity) is not null,
                "DecorHeading" => SceneDecorBehaviour.Read(entity) is not null,
                "PlayerHeading" => ScenePlayer.Read(_currentScene).Id == entity.Id,
                "CameraHeading" => SceneCamera.Read(_currentScene).Target == entity.Id,
                "ColliderHeader" => SceneBox2D.Read(entity) is not null,
                "TriggerZoneHeading" => SceneTriggerZone2D.Read(entity).HasValue,
                "LightHeading" => SceneLighting2D.Read(entity) is not null,
                "ParticleHeading" => SceneParticleEmitter.Read(entity) is not null,
                "HeadingAnimation" => SceneAnimationLibrary.Read(entity) is not null,
                _ => true
            };
            bool baseVisible=configured||(entity is not null&&(key switch
            {
                // A plain sprite already has editable defaults; first setup is possible even before its component exists.
                "SpritePresentationHeading" or "HeadingAnimation" => entity.PrefabInstance is null&&ForgeSceneSprite2D.IsValidAssetPath(ForgeSceneSprite2D.ReadAssetPath(entity)),
                "PlayerHeading" => StaticSizeCandidate(entity,out _),
                "ColliderHeader" => ComponentBoundsCandidate(entity),
                _ => false
            }));
            bool revealed=identity is { } objectKey&&_openedParameters.IsRevealed(objectKey,key);
            bool used=baseVisible||revealed;
            bool matches = (!favoritesOnly || _openedParameters.IsFavorite(key)) && InspectorSectionMatches(section, key, terms);
            card.IsVisible = used && matches;
            if (card.IsVisible) visibleMatches++;
            if (searching)
            {
                _inspectorSearchExpansions.TryAdd(section, section.IsExpanded);
                if (card.IsVisible && newSearch) section.IsExpanded = true;
            }
            if(entity is null||identity is null)continue;
            var option = new MenuItem { Header = EditorLocalization.Get(key),Tag=key };
            ToolTip.SetTip(option,EditorLocalization.Get("Help"+key));
            var state=key is "HeadingObject" or "HeadingTransform"?InspectorComponentState.Core:
                configured?InspectorComponentState.Configured:InspectorComponentState.NotConfigured;
            choices.Add(new(key,EditorLocalization.Get(key),"Help"+key,option,state,baseVisible||revealed));
            option.Click += (_, _) =>
            {
                if (identity is not { } target || InspectorIdentity(_selectedEntityId) != target) return;
                // Opening an existing section is navigation only. Reveal only an optional card that was not visible.
                if (!used&&_openedParameters.Reveal(target, key)) SaveInspectorWorkspace();
                string[] currentTerms=(InspectorSearch.Text??"").Trim().Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
                bool currentlyMatches=(InspectorFavoritesOnly.IsChecked!=true||_openedParameters.IsFavorite(key))&&InspectorSectionMatches(section,key,currentTerms);
                if(!currentlyMatches)
                {
                    // The explicit catalog destination takes precedence over an unrelated sidebar filter.
                    InspectorSearch.Text="";InspectorFavoritesOnly.IsChecked=false;
                }
                card.IsVisible = section.IsExpanded = true;
                if (_inspectorSearchExpansions.ContainsKey(section)) _inspectorSearchExpansions[section] = true;
                option.IsEnabled = false;
                // Let Avalonia finish routing the menu click before replacing its open popup.
                Dispatcher.UIThread.Post(() =>
                {
                    if (InspectorIdentity(_selectedEntityId) != target) return;
                    RefreshParameterMenu(_currentScene?.Entities.FirstOrDefault(e => e.Id == target.Entity));
                    if(card.IsVisible){section.IsExpanded=true;section.BringIntoView();}
                }, DispatcherPriority.Loaded);
            };
            if(!used&&matches)menu.Items.Add(option);
        }
        // Route parameter editing through the graph session so revision checks and undo remain shared.
        if(identity is {} targetKey && _groupSelection.Length<=1 && !_fixedObjects.Contains(targetKey.Entity))
        {
            var parameters=new MenuItem { Header=EditorLocalization.Get("OwnParameters"),Name="InspectorOwnedParameters" };
            ToolTip.SetTip(parameters,EditorLocalization.Get("OwnHint"));
            parameters.Click+=async (_,_)=>{
                if(InspectorIdentity(_selectedEntityId)!=targetKey || _fixedObjects.Contains(targetKey.Entity))return;
                await ShowSceneGraphAsync(initialObject:targetKey.Entity);
            };
            if(!favoritesOnly&&(!searching||terms.All(term=>EditorLocalization.Get("OwnParameters").Contains(term,StringComparison.OrdinalIgnoreCase))))
                menu.Items.Add(parameters);
            choices.Add(new("OwnParameters",EditorLocalization.Get("OwnParameters"),"OwnHint",parameters,InspectorComponentState.Tool,true));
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
                bool favoritesChanged=false;
                bool ToggleFavorite(string key)
                {
                    if(!InspectorWorkspacePreferences.FavoriteSections.Contains(key,StringComparer.Ordinal)||
                        InspectorIdentity(_selectedEntityId)!=catalogIdentity)return false;
                    var favorites=InspectorWorkspacePreferences.FavoriteSections.Where(_openedParameters.IsFavorite).ToHashSet(StringComparer.Ordinal);
                    if(!favorites.Add(key))favorites.Remove(key);
                    if(!_openedParameters.SetFavorites(favorites))return true;
                    favoritesChanged=true;
                    bool saved=_openedParameters.TrySave();
                    if(!saved)Log(EditorLocalization.Get("InspectorWorkspaceSaveFailed"));
                    return saved;
                }
                var choice=await new InspectorComponentCatalogWindow(originalEntity.Name,available,_openedParameters.IsFavorite,ToggleFavorite).ShowDialog<InspectorComponentChoice?>(this);
                if(!ReferenceEquals(originalScene,_currentScene)||!TryInspectorHeaderTarget(out _,out var actual)||
                    InspectorIdentity(actual.Id)!=catalogIdentity)return;
                if(choice is not null&&available.Contains(choice)&&ReferenceEquals(InspectorScrollViewer.ContextMenu,menu)&&choice.Command.IsEnabled)
                    choice.Command.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                if(favoritesChanged)RefreshParameterMenu(actual);
            };
            if(canAdd)menu.Items.Insert(0,new Separator());
            menu.Items.Insert(0,catalog);
        }
        InspectorSearchStatus.IsVisible = (searching || favoritesOnly) && visibleMatches == 0;
        InspectorSearchStatus.Text = EditorLocalization.Get(favoritesOnly && !InspectorWorkspacePreferences.FavoriteSections.Any(_openedParameters.IsFavorite)
            ? "InspectorFavoritesEmpty" : canAdd ? "InspectorSearchAddMatch" : favoritesOnly ? "InspectorFavoritesNoMatch" : "InspectorSearchNoMatch");
        if (!searching && identity is { } selected && _openedParameters.HasOverrides(selected))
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
