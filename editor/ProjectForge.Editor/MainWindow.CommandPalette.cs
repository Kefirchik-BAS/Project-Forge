using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private sealed record PaletteEntry(string Label, string Keywords, Action Execute)
    {
        public override string ToString() => Label;
    }

    /// <summary>Expose existing tools and local profiles without duplicating their behavior.</summary>
    private IEnumerable<PaletteEntry> PaletteCommands()
    {
        PaletteEntry Tool(string key, string aliases, Action<object?, RoutedEventArgs> handler) =>
            new(EditorLocalization.Get(key), aliases, () => handler(this, new RoutedEventArgs()));

        var keys = _workspaceShortcuts.Bindings;
        PaletteEntry Bound(string key, string chord, string aliases, Action<object?, RoutedEventArgs> handler) =>
            new(ShortcutLabel(key, chord), aliases, () => handler(this, new RoutedEventArgs()));
        // The first rows cover the ordinary create → edit → test → inspect → export workflow.
        // Every command uses its existing UI handler, including dirty-source and export-readiness checks.
        if (_layoutOpen && _currentProject is not null && _currentScene is not null)
        {
            if (!_saving && !_switching && !_confirming)
                yield return Bound("MenuSave", "Ctrl+S", "сохранить сцена проект save scene project", OnSaveProjectClick);
            if (!_saving && !_switching && !_confirming)
                yield return Tool("StudioProject","настройки проекта project settings",OnStudioProjectClick);
            if (RunPreviewButton.IsEnabled) yield return Bound("PaletteRunScene", "F5", "проверить запустить игра предпросмотр run play preview test", OnRunClick);
            if (PauseRuntimeButton.IsEnabled)
                yield return Bound(_runtimePaused ? "ButtonResume" : "ButtonPause", "F7", "пауза продолжить игра pause resume runtime", OnPauseRuntimeClick);
            if (StepRuntimeButton.IsEnabled) yield return Bound("ButtonStep", "F6", "шаг кадр симуляция step runtime", OnStepRuntimeClick);
            if (StopRuntimeButton.IsEnabled) yield return Bound("ButtonStop", "Shift+F5", "остановить игра stop preview", OnStopClick);
            if (_runtimeService is null && !_boundPreviewBusy)
            {
                yield return Tool("ProjectInspect", "проверить проект диагностика готовность inspect project diagnostics readiness", OnProjectInspectClick);
                yield return Tool("ExportGame", "экспорт сборка игры windows exe publish build export game", OnExportGame);
                yield return Tool("ButtonImport", "импорт изображение спрайт import sprite image", OnImportSpriteClick);
                if (SceneTitleButton.IsEffectivelyVisible)
                    yield return Tool("SceneQuickTitle", "переключить уровень открыть сцену switch level scene", OnViewportScenePickerClick);
                yield return Tool("HelpFirstProject", "справка инструкция первый проект tutorial help first project", OnFirstProjectHelpClick);
            }
            yield return Bound("ButtonFitView", keys.FitScene, "вписать всё сцена вид fit all viewport scene", OnFitViewClick);
        }
        yield return Bound("DockToggle", keys.ResourceDock, "ресурсы панель assets browser drawer", OnToggleResourceDock);
        yield return Bound("DockLocate", keys.LocateResource, "спрайт материал источник выделение locate asset sprite", OnLocateResource);
        if (InspectorObjectSources.IsEnabled) yield return Tool("ObjectSourcesTitle", "источники объекта кадры звук материал object sources asset references", OnObjectResourceSourcesClick);
        yield return Bound("MechanicsTitle", keys.Mechanics, "механики mechanics", OnMechanicsClick);
        yield return Bound("GraphEditor", keys.Logic, "логика граф graph logic", OnSceneGraphClick);
        if (_layoutOpen) yield return Tool("ControlMapTitle", "управление игрок клавиши HUD controls input map keyboard", OnSceneControlMapClick);
        yield return Bound("CodeTitle", keys.Script, "код скрипты code scripts c#", OnCodeEditorClick);
        yield return Bound("HudEditor", keys.Hud, "интерфейс игры hud ui", OnSceneHudClick);
        yield return Tool("ResourceBrowser", "ресурсы файлы assets resources browser", OnResourceBrowserClick);
        if(CanCreatePrototypeShape()&&_currentProject is {} prototypeProject&&_currentScene is {} prototypeScene)
        {
            yield return Tool("PrototypeGalleryTitle","готовые ассеты изображения иконки спрайты sprite gallery assets icons",OnPrototypeGalleryClick);
            foreach(var shape in PrototypeShapeAsset.QuickShapes())
                yield return new PaletteEntry(EditorLocalization.Get(PrototypeShapeAsset.ActionKey(shape)),
                    "создать фигура спрайт прототип create prototype shape sprite "+shape,
                    ()=>CreatePrototypeShape(shape,prototypeProject,prototypeScene));
        }
        yield return Tool("ResourceBrowserFloating", "ресурсы вынос окно floating assets browser", OnFloatingResourceBrowserClick);
        yield return Tool("MaterialAudit", "проверка материалов ссылки material usage audit", OnMaterialAuditClick);
        yield return Tool("DependencyTitle", "зависимости ссылки ресурсы поиск dependencies references usage", OnDependencySearchClick);
        yield return Bound("MaterialsTitle", keys.Materials, "материалы materials", OnMaterialsClick);
        if (_layoutOpen) yield return Tool("PrefabCatalog", "каталог шаблоны префаб поиск предпросмотр prefab visual catalog preview", OnPrefabCatalogClick);
        if (SaveBranchPrefabButton.IsEnabled) yield return Tool("SaveBranchPrefab", "сохранить ветвь шаблон префаб branch prefab save", OnSaveBranchPrefabClick);
        if (_layoutOpen) yield return Tool("SceneObjectFindMenu", "найти объект сцены поиск переход find scene object navigate", OnSceneObjectFinderClick);
        if (_layoutOpen) yield return Tool("SceneHistoryTitle", "история сцены отмена возврат snapshots scene history undo redo", OnSceneHistoryReviewClick);
        if (_layoutOpen) yield return Tool("SceneSelectionSetsManage", "наборы выделения сохранить группу uuid saved selection sets", OnSceneSelectionSetsManageClick);
        if (CanUseSceneSelectionSets()) yield return Tool("SelectionCombineTitle", "наборы выделения объединить пересечение исключить toggle selection set combine union intersection", OnSceneSelectionCombineClick);
        if (HierarchyCollapseAllButton.IsEnabled && HierarchyCollapseActions.IsVisible) yield return Tool("HierarchyCollapseAll", "дерево свернуть ветви collapse hierarchy", OnHierarchyCollapseAllClick);
        if (HierarchyExpandAllButton.IsEnabled && HierarchyCollapseActions.IsVisible) yield return Tool("HierarchyExpandAll", "дерево раскрыть ветви expand hierarchy", OnHierarchyExpandAllClick);
        if (HierarchySelectParentButton.IsEnabled) yield return Tool("HierarchySelectParent", "выделить родитель уровень вверх select parent ascend", OnHierarchySelectParentClick);
        if (HierarchySelectChildrenButton.IsEnabled) yield return Tool("HierarchySelectChildren", "выделить прямые дети потомки select children descend", OnHierarchySelectChildrenClick);
        if (HierarchySelectBranchButton.IsEnabled) yield return Tool("HierarchySelectBranch", "выделить ветвь потомки select branch subtree", OnHierarchySelectBranchClick);
        if (HierarchyTransformButton.IsEnabled) yield return Tool("HierarchyTransformTitle", "иерархия ветвь потомки поворот масштаб subtree transform branch pivot", OnHierarchyTransformClick);
        if (ChangeHierarchyParentButton.IsEnabled) yield return Tool("HierarchyParentTitle", "иерархия родитель объект reparent hierarchy organize", OnChangeHierarchyParentClick);
        if (RefreshSelectedPrefabsButton.IsEnabled) yield return Tool("PrefabBatchSelected", "обновить выбранные шаблоны batch refresh selected prefabs", OnRefreshSelectedPrefabsClick);
        if (RefreshScenePrefabsButton.IsEnabled) yield return Tool("PrefabBatchScene", "обновить все шаблоны сцены batch refresh scene prefabs", OnRefreshScenePrefabsClick);
        if (RestorePrefabBackupButton.IsEnabled) yield return Tool("PrefabBackupTitle", "резервные копии шаблона восстановить prefab backup restore", OnRestorePrefabBackupClick);
        if (ReplacePrefabSourceButton.IsEnabled) yield return Tool("ReplacePrefabTitle", "изменить источник шаблон префаб prefab replace source", OnReplacePrefabSourceClick);
        if (InsertLinkedPrefabButton.IsEnabled) yield return Tool("InsertLinkedPrefab", "связанный шаблон префаб prefab linked instance", OnInsertLinkedPrefabClick);
        if (RefreshLinkedPrefabButton.IsEnabled) yield return Tool("RefreshLinkedPrefab", "обновить шаблон prefab refresh inherited", OnRefreshLinkedPrefabClick);
        if (ResetPrefabOverridesButton.IsEnabled) yield return Tool("PrefabResetTitle", "сброс локальные группы шаблон prefab reset overrides", OnResetPrefabOverridesClick);
        if (DetachLinkedPrefabButton.IsEnabled) yield return Tool("DetachLinkedPrefab", "отвязать шаблон префаб unpack detach prefab", OnDetachLinkedPrefabClick);
        if (PreviousSelectionMenu.IsEnabled) yield return Tool("PreviousSelection", "назад история выделения previous selection back", OnPreviousSelectionClick);
        if (NextSelectionMenu.IsEnabled) yield return Tool("NextSelection", "вперёд история выделения next selection forward", OnNextSelectionClick);
        if (PinCurrentInspectorMenu.IsEnabled) yield return Tool("PinCurrentInspector", "закрепить объект сравнение инспектор pin inspector compare", OnPinCurrentInspectorClick);
        if (EditPinnedAppearanceMenu.IsEnabled) yield return Tool("PinnedAppearanceTitle", "закреплённый объект цвет слой прозрачность отражение pinned object appearance tint layer opacity mirror", OnEditPinnedAppearanceClick);
        if (EditPinnedInspectorMenu.IsEnabled) yield return Tool("PinnedTransformTitle", "закреплённый объект трансформация pinned object transform", OnEditPinnedInspectorClick);
        if (FindPinnedInspectorMenu.IsEnabled) yield return Tool("FindPinnedInspector", "найти закреплённый объект find pinned object", OnFindPinnedInspectorClick);
        if (ClearPinnedInspectorMenu.IsEnabled) yield return Tool("ClearPinnedInspector", "снять закрепление unpin inspector", OnClearPinnedInspectorClick);
        if (HierarchyGroupMenu.IsEnabled) yield return Tool("HierarchyGroupTitle", "иерархия группа новый родитель hierarchy group new parent siblings", OnHierarchyGroupClick);
        if (ObjectArrayMenu.IsEnabled) yield return Tool("ObjectArrayTitle", "массив копий сетка ряд столбец array duplicate grid", OnObjectArrayClick);
        if (GroupRenameMenu.IsEnabled) yield return Tool("GroupRenameTitle", "массовое переименование имена префикс суффикс нумерация group batch rename prefix suffix number", OnGroupRenameClick);
        if (GroupTransformMenu.IsEnabled) yield return Tool("GroupTransformTitle", "группа множественная правка transform group edit", OnGroupTransformClick);
        if (GroupPivotMenu.IsEnabled) yield return Tool("GroupPivotTitle", "группа центр поворот масштаб group pivot rotate scale", OnGroupPivotClick);
        if (GroupVariationMenu.IsEnabled) yield return Tool("GroupVariationTitle", "разброс декор разнообразие случайный масштаб поворот variation random scatter transform", OnGroupVariationClick);
        if (GroupAppearanceMenu.IsEnabled) yield return Tool("GroupAppearanceTitle", "группа внешний вид цвет прозрачность спрайт материал group appearance tint opacity material", OnGroupAppearanceClick);
        if (CanUseSceneSelectionSets()) yield return Tool("ComponentQueryTitle", "найти выделить компоненты без коллайдера фильтр component missing select", OnComponentQueryClick);
        if (CanSelectSimilarSceneObjects()) yield return Tool("SimilarSceneTitle", "выделить похожие спрайт компоненты атлас select similar sprite component crop", OnSceneSimilarSelectionClick);
        if (MatchingMaterialIds().Length > 0) yield return Tool("MaterialSelectMatching", "выделить по материалам одинаковый материал выбрать все same material select matching", OnSelectMatchingMaterialClick);
        if (GroupMaterialsMenu.IsEnabled) yield return Tool("GroupMaterialsTitle", "группа назначение отвязка материалы group assign detach material", OnGroupMaterialsClick);
        if (AnimationReuseButton.IsEnabled) yield return Tool("AnimationReuseTitle", "перенос импорт анимаций из сцены reuse animation import library scene", OnAnimationReuseClick);
        if (NewAnimationClipButton.IsEnabled) yield return Tool("NewAnimationClipTitle", "новый клип анимация кадры атлас new animation clip frames atlas", OnNewAnimationClipClick);
        if (GroupAnimationMenu.IsEnabled) yield return Tool("GroupAnimationTitle", "группа копировать анимация клип кадры group copy animation clip frames", OnGroupAnimationClick);
        if (GroupAnimationPlaybackMenu.IsEnabled) yield return Tool("GroupPlaybackTitle", "группа анимация темп скорость fps повтор обратное воспроизведение group animation playback speed loop", OnGroupAnimationPlaybackClick);
        if (GroupColliderMenu.IsEnabled) yield return Tool("GroupColliderTitle", "группа создать добавить статический коллайдер препятствие group create add static box collider", OnGroupColliderClick);
        if (GroupBindingMenu.IsEnabled) yield return Tool("GroupBindingTitle", "назначить скрипт C# группе объектов group assign script class", OnGroupBindingClick);
        if (GroupParameterMenu.IsEnabled) yield return Tool("GroupParameterTitle", "группа копировать параметры C# настройка экземпляров group copy C# parameters instances", OnGroupParameterClick);
        if (GroupEffectEditMenu.IsEnabled) yield return Tool("GroupEffectEditTitle", "группа создать настроить компоненты свет тень частицы group configure add effects shadow light particle", OnGroupEffectEditClick);
        if (GroupEffectMenu.IsEnabled) yield return Tool("GroupEffectTitle", "группа копировать свет частицы эффекты group copy light particles effect", OnGroupEffectClick);
        if (GroupColliderCopyMenu.IsEnabled) yield return Tool("GroupColliderCopyTitle", "группа копировать форма коллайдер маска смещение group copy collider geometry mask offset", OnGroupColliderCopyClick);
        if (GroupColliderGeometryMenu.IsEnabled) yield return Tool("GroupGeometryTitle", "группа размеры коллизий ширина высота смещения collider geometry resize offset", OnGroupColliderGeometryClick);
        if (GroupPhysicsMenu.IsEnabled) yield return Tool("GroupPhysicsTitle", "группа коллизия фильтр физика плотность трение group physics collider collision filter density friction", OnGroupPhysicsClick);
        if (GroupEnableMenu.IsEnabled) yield return Tool("GroupEnableTitle", "группа активировать включить runtime group enable active", OnGroupEnableClick);
        if (GroupDisableMenu.IsEnabled) yield return Tool("GroupDisableTitle", "группа деактивировать выключить runtime group disable inactive", OnGroupDisableClick);
        if (SceneArchiveButton.IsEnabled)
            yield return Tool("SceneArchive", "архив сцен scene archive", OnSceneArchiveClick);
        yield return Tool("WorkspaceSettings", "панели настройки panels settings", OnWorkspaceSettingsClick);
        yield return Tool("WorkspaceSwapPanels", "стыковка dock swap side panels", OnSwapPanelsClick);
        yield return Tool("WorkspaceToggleOutput", "нижняя панель console dock output width", OnToggleOutputDockClick);
        yield return Tool("WorkspaceBottomPanelToggle", "нижняя панель свернуть развернуть output bottom panel collapse restore", OnToggleBottomPanelClick);
        yield return new PaletteEntry(ShortcutLabel("FocusSceneTip", _workspaceShortcuts.Bindings.FocusScene),
            "фокус сцена focus scene", () => OnFocusSceneClick(this, new RoutedEventArgs()));
        yield return Tool("WorkspaceShortcuts", "горячие клавиши shortcuts keyboard", OnWorkspaceShortcutsClick);
        yield return Tool("WorkspaceProfiles", "профили workspace profiles", OnWorkspaceProfilesClick);
        if (_layoutOpen && ProjectHierarchyPanel.IsVisible)
        {
            yield return new PaletteEntry(EditorLocalization.Get("LeftRailAll"), "левая панель все разделы left rail all sections", () => SetLeftRailMode(LeftRailMode.All));
            yield return new PaletteEntry(EditorLocalization.Get("LeftRailHierarchy"), "левая панель полная иерархия left rail full hierarchy", () => SetLeftRailMode(LeftRailMode.Hierarchy));
            yield return new PaletteEntry(EditorLocalization.Get("LeftRailProject"), "левая панель проект сцены left rail project scenes", () => SetLeftRailMode(LeftRailMode.Project));
            yield return new PaletteEntry(EditorLocalization.Get("LeftRailAssets"), "левая панель ресурсы префабы left rail assets prefabs", () => SetLeftRailMode(LeftRailMode.Assets));
        }
        if (_layoutOpen)
        {
            yield return new PaletteEntry(EditorLocalization.Get("WorkspacePresetScene"), "раскладка сцена layout scene", () => ApplyWorkspacePreset(WorkspacePreset.Scene));
            yield return new PaletteEntry(EditorLocalization.Get("WorkspacePresetResources"), "раскладка ресурсы layout resources", () => ApplyWorkspacePreset(WorkspacePreset.Resources));
            yield return new PaletteEntry(EditorLocalization.Get("WorkspacePresetConsole"), "раскладка консоль layout console", () => ApplyWorkspacePreset(WorkspacePreset.Console));
            if (_previousPresetLayout is not null)
                yield return new PaletteEntry(EditorLocalization.Get("WorkspacePresetPrevious"), "раскладка назад previous layout", RestorePreviousWorkspacePreset);
        }
        foreach (var profile in _workspaceProfiles.Items)
            yield return new PaletteEntry(EditorLocalization.Get("WorkspaceQuickSwitch") + " › " + profile.Name,
                "профиль profile", () =>
                {
                    if (_workspaceProfiles.Items.Contains(profile)) ApplyPanelProfile(profile.Layout);
                });
    }

    /// <summary>Match all bilingual query tokens, preferring exact label, label prefix and all-label matches over aliases.
    /// Stable ranking keeps the beginner workflow first when no query is entered and retains every old match.</summary>
    private static PaletteEntry[] FilterPalette(IEnumerable<PaletteEntry> commands, string? query)
    {
        var words = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return commands.ToArray();
        string phrase = string.Join(" ", words);
        string Label(PaletteEntry entry) => string.Join(" ", entry.Label.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        int Rank(PaletteEntry entry)
        {
            string label = Label(entry);
            if (label.Equals(phrase, StringComparison.OrdinalIgnoreCase)) return 0;
            if (label.StartsWith(phrase, StringComparison.OrdinalIgnoreCase)) return 1;
            return words.All(word => label.Contains(word, StringComparison.OrdinalIgnoreCase)) ? 2 : 3;
        }
        return commands.Where(c => words.All(word =>
            c.Label.Contains(word, StringComparison.OrdinalIgnoreCase) ||
            c.Keywords.Contains(word, StringComparison.OrdinalIgnoreCase))).OrderBy(Rank).ToArray();
    }

    /// <summary>Close the search window before opening any selected modal tool.</summary>
    private async void OnPaletteClick(object? sender, RoutedEventArgs args)
    {
        if (!CanUseResources() || _workspaceSideDrag is not null || _hierarchyDrag is not null ||
            _dockPointer is not null || _isPanning || _brushStroke is not null || _eraseOperation is not null ||
            _currentProject is not { } project || _currentScene is not { } scene) return;
        var selectedIds = SelectedIds().ToHashSet();
        var selectedLead = _selectedEntityId;
        var runtime = _runtimeService;
        var paused = _runtimePaused;
        var commands = PaletteCommands().ToArray();
        var search = new TextBox { Name = "CommandPaletteSearch", PlaceholderText = EditorLocalization.Get("PaletteHint"), MaxLength = 200 };
        var results = new ListBox { Name = "CommandPaletteResults" };
        var empty = new TextBlock { Name = "CommandPaletteEmpty", Text = EditorLocalization.Get("PaletteEmpty"), Margin = new Thickness(10), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var body = new Grid { Margin = new Thickness(12), RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        body.Children.Add(search);
        Grid.SetRow(results, 1);
        body.Children.Add(results);
        Grid.SetRow(empty, 1);
        body.Children.Add(empty);
        var hint = new TextBlock { Text = EditorLocalization.Get("PaletteKeys"), Margin = new Thickness(0,8,0,0) };
        Grid.SetRow(hint, 2);
        body.Children.Add(hint);
        var window = new Window
        {
            Name = "CommandPaletteWindow", Title = EditorLocalization.Get("PaletteTitle"), Content = body,
            Width = 520, Height = 410, MinWidth = 350, MinHeight = 210,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };

        string shownQuery = "";
        bool CurrentResults() => shownQuery == (search.Text ?? "");
        void Refresh()
        {
            shownQuery = search.Text ?? "";
            var matches = FilterPalette(commands, shownQuery);
            results.ItemsSource = matches;
            results.SelectedIndex = matches.Length > 0 ? 0 : -1;
            empty.IsVisible = matches.Length == 0;
            results.IsVisible = !empty.IsVisible;
        }

        void Accept()
        {
            // A typed query may change before Avalonia delivers its TextChanged event.
            // Never execute the highlighted row of the previous result set.
            if (!CurrentResults()) { Refresh(); return; }
            if (results.SelectedItem is PaletteEntry selected && results.Items.Contains(selected)) window.Close(selected);
        }

        search.TextChanged += (_, _) => Refresh();
        search.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Up or Key.Down)) return;
            if (!CurrentResults()) { Refresh(); e.Handled = true; return; }
            if (results.ItemCount == 0) return;
            results.SelectedIndex = Math.Clamp(results.SelectedIndex + (e.Key == Key.Up ? -1 : 1), 0, results.ItemCount - 1);
            results.ScrollIntoView(results.SelectedIndex);
            e.Handled = true;
        };
        results.DoubleTapped += (_, e) =>
        {
            if (e.Source is Control control && control.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault() is { } row &&
                ReferenceEquals(row.Content, results.SelectedItem)) Accept();
        };
        window.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) window.Close();
            else if (e.Key == Key.Enter) Accept();
            else return;
            e.Handled = true;
        };
        window.Opened += (_, _) => search.Focus();
        Refresh();
        var chosen = await window.ShowDialog<PaletteEntry?>(this);
        if (chosen is null) return;
        if (!CanUseResources() || !ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, _currentScene) ||
            selectedLead != _selectedEntityId || !selectedIds.SetEquals(SelectedIds()) ||
            !ReferenceEquals(runtime, _runtimeService) || paused != _runtimePaused ||
            !PaletteCommands().Any(command => command.Label == chosen.Label && command.Keywords == chosen.Keywords))
        { SetStatus(EditorLocalization.Get("PaletteContextChanged"), warning: true); return; }
        chosen.Execute();
    }
}
