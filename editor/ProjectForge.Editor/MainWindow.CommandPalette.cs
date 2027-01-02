using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private sealed record PaletteEntry(string Label, string Keywords, Action Execute,string Category="PaletteCategoryProject",
        string? Key=null,bool Available=true,string? Requirement=null)
    {
        public override string ToString() => Label;
    }

    private static readonly string[] PaletteCategories=["PaletteCategoryAll","PaletteCategoryProject","PaletteCategoryScene",
        "PaletteCategoryAssets","PaletteCategoryLogic","PaletteCategoryGroup","PaletteCategoryWorkspace"];

    /// <summary>Classify stable command IDs rather than guessing from translated labels or current search terms.</summary>
    private static string PaletteCategory(string key)=>key switch
    {
        "ButtonFitView" or "SceneQuickTitle" or "SceneOverviewTitle" or "RoomLayoutTitle" or "GameObjectWizardTitle" or "StudioSpriteToolsHint" or "BatchSpriteTitle" or
        "SceneObjectFindMenu" or "SceneHistoryTitle" or "SceneSelectionSetsManage" or "SelectionCombineTitle" or
        "PreviousSelection" or "NextSelection" or "ComponentQueryTitle" or "SimilarSceneTitle" or "MaterialSelectMatching"
            =>"PaletteCategoryScene",
        "ButtonImport" or "DockToggle" or "DockLocate" or "ObjectSourcesTitle" or "ResourceBrowser" or "ResourceBrowserFloating" or
        "PrototypeGalleryTitle" or "MaterialAudit" or "DependencyTitle" or "MaterialsTitle" or "AnimationReuseTitle" or "NewAnimationClipTitle"
            =>"PaletteCategoryAssets",
        "MechanicsTitle" or "GraphEditor" or "ControlMapTitle" or "CodeTitle" or "HudEditor" or "InventorySlotsTitle"
            =>"PaletteCategoryLogic",
        _ when key.Contains("Prefab",StringComparison.Ordinal)=>"PaletteCategoryAssets",
        _ when key.StartsWith("Hierarchy",StringComparison.Ordinal)||key.StartsWith("Group",StringComparison.Ordinal)||
               key.StartsWith("Pinned",StringComparison.Ordinal)||key.Contains("PinnedInspector",StringComparison.Ordinal)||key=="ObjectArrayTitle"
            =>"PaletteCategoryGroup",
        _ when key.StartsWith("Workspace",StringComparison.Ordinal)=>"PaletteCategoryWorkspace",
        _=>"PaletteCategoryProject"
    };

    /// <summary>Expose existing tools and local profiles without duplicating their behavior.</summary>
    private IEnumerable<PaletteEntry> PaletteCommands(bool includeUnavailable=false)
    {
        PaletteEntry Tool(string key, string aliases, Action<object?, RoutedEventArgs> handler,bool available=true,string? requirement=null) =>
            new(EditorLocalization.Get(key), aliases, () => handler(this, new RoutedEventArgs()),PaletteCategory(key),key,available,requirement);

        var keys = _workspaceShortcuts.Bindings;
        PaletteEntry Bound(string key, string chord, string aliases, Action<object?, RoutedEventArgs> handler) =>
            new(ShortcutLabel(key, chord), aliases, () => handler(this, new RoutedEventArgs()),PaletteCategory(key),key);
        // The first rows cover the ordinary create → edit → test → inspect → export workflow.
        // Every command uses its existing UI handler, including dirty-source and export-readiness checks.
        if (_layoutOpen && _currentProject is not null && _currentScene is not null)
        {
            if (!_saving && !_switching && !_confirming)
                yield return Bound("MenuSave", "Ctrl+S", "сохранить сцена проект save scene project", OnSaveProjectClick);
            if (!_saving && !_switching && !_confirming)
                yield return Tool("StudioProject","настройки проекта project settings",OnStudioProjectClick);
            if(CanOpenGameSystems())yield return Tool("GameSystemsTitle","системы магазин добыча задания экипировка диалог погода game systems quests gear loot",OnGameSystemsClick);
            if(CanOpenSessionDefaults()&&CanUseResources())yield return Tool("ProjectDialogueTitle","диалог диалоги реплики ветвление библиотека dialogue branches library conversation",OnProjectDialogueClick);
            if(CanOpenSessionDefaults())yield return Tool("ProjectItemsTitle","предметы каталог библиотека инвентарь item library inventory loot",OnProjectItemsClick);
            if(CanOpenSessionDefaults())yield return Tool("SessionDefaultsTitle","стартовый инвентарь параметры валюта задания initial inventory currency quest shared defaults",OnSessionDefaultsClick);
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
        if(includeUnavailable||CanOpenSceneOverview()) yield return Tool("SceneOverviewTitle","миникарта найти координаты перейти сцена map overview navigate",OnSceneOverviewClick,CanOpenSceneOverview(),"PaletteNeedsScene");
        if(includeUnavailable||CanOpenViewportSpriteBatch()) yield return Tool("BatchSpriteTitle","набор спрайтов расстановка повтор кольцо сетка batch sprite arrange pattern repeat",OnViewportSpriteBatchClick,CanOpenViewportSpriteBatch(),"PaletteNeedsScene2D");
        if(includeUnavailable||CanCreatePrototypeShape()) yield return Tool("GameObjectWizardTitle","игрок камера преграда предмет финиш триггер механика объект player camera obstacle collectible finish trigger game object",OnGameObjectWizardClick,CanCreatePrototypeShape(),"PaletteNeedsScene2D");
        if(includeUnavailable||CanCreatePrototypeShape()) yield return Tool("RoomLayoutTitle","комната сетка помещения стены пол проёмы room layout connected floor walls",OnRoomLayoutClick,CanCreatePrototypeShape(),"PaletteNeedsScene2D");
        if(CanOpenViewportAuthoringTools()&&StudioSpriteTools.IsEffectivelyVisible) yield return new PaletteEntry(EditorLocalization.Get("StudioSpriteToolsHint"),
            "инструменты спрайтов кисть штамп пипетка ластик sprite tools brush stamp picker eraser",
            ()=>OnStudioSpriteTools(StudioSpriteTools,new RoutedEventArgs()),"PaletteCategoryScene");
        yield return Bound("DockToggle", keys.ResourceDock, "ресурсы панель assets browser drawer", OnToggleResourceDock);
        yield return Bound("DockLocate", keys.LocateResource, "спрайт материал источник выделение locate asset sprite", OnLocateResource);
        if (InspectorObjectSources.IsEnabled) yield return Tool("ObjectSourcesTitle", "источники объекта кадры звук материал object sources asset references", OnObjectResourceSourcesClick);
        yield return Bound("MechanicsTitle", keys.Mechanics, "механики mechanics", OnMechanicsClick);
        yield return Bound("GraphEditor", keys.Logic, "логика граф graph logic", OnSceneGraphClick);
        if (_layoutOpen) yield return Tool("ControlMapTitle", "управление игрок клавиши HUD controls input map keyboard", OnSceneControlMapClick);
        yield return Bound("CodeTitle", keys.Script, "код скрипты code scripts c#", OnCodeEditorClick);
        yield return Bound("HudEditor", keys.Hud, "интерфейс игры hud ui", OnSceneHudClick);
        if(includeUnavailable||CanOpenInventorySlots())yield return Tool("InventorySlotsTitle","инвентарь слоты предметы аптечка ресурсы использование inventory item slots medkit use",OnInventorySlotsClick,CanOpenInventorySlots(),"InventorySlotsNeedsPlayer");
        yield return Tool("ResourceBrowser", "ресурсы файлы assets resources browser", OnResourceBrowserClick);
        if(CanCreatePrototypeShape()&&_currentProject is {} prototypeProject&&_currentScene is {} prototypeScene)
        {
            yield return Tool("PrototypeGalleryTitle","готовые ассеты изображения иконки спрайты sprite gallery assets icons",OnPrototypeGalleryClick);
            foreach(var shape in PrototypeShapeAsset.QuickShapes())
                yield return new PaletteEntry(EditorLocalization.Get(PrototypeShapeAsset.ActionKey(shape)),
                    "создать фигура спрайт прототип create prototype shape sprite "+shape,
                    ()=>CreatePrototypeShape(shape,prototypeProject,prototypeScene),"PaletteCategoryAssets");
        }
        yield return Tool("ResourceBrowserFloating", "ресурсы вынос окно floating assets browser", OnFloatingResourceBrowserClick);
        yield return Tool("MaterialAudit", "проверка материалов ссылки material usage audit", OnMaterialAuditClick);
        yield return Tool("DependencyTitle", "зависимости ссылки ресурсы поиск dependencies references usage", OnDependencySearchClick);
        yield return Bound("MaterialsTitle", keys.Materials, "материалы materials", OnMaterialsClick);
        if (_layoutOpen) yield return Tool("PrefabCatalog", "каталог шаблоны префаб поиск предпросмотр prefab visual catalog preview", OnPrefabCatalogClick);
        if (includeUnavailable||SaveBranchPrefabButton.IsEnabled) yield return Tool("SaveBranchPrefab", "сохранить ветвь шаблон префаб branch prefab save", OnSaveBranchPrefabClick,SaveBranchPrefabButton.IsEnabled,"PaletteNeedsObject");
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
        if (includeUnavailable||GroupRenameMenu.IsEnabled) yield return Tool("GroupRenameTitle", "массовое переименование имена префикс суффикс нумерация group batch rename prefix suffix number", OnGroupRenameClick,GroupRenameMenu.IsEnabled,"PaletteNeedsGroup");
        if (includeUnavailable||GroupTransformMenu.IsEnabled) yield return Tool("GroupTransformTitle", "группа множественная правка transform group edit", OnGroupTransformClick,GroupTransformMenu.IsEnabled,"PaletteNeedsGroup");
        if (includeUnavailable||GroupSpriteSizeMenu.IsEnabled) yield return Tool("GroupSpriteSizeTitle","группа размер спрайтов одинаковая ширина высота world size sprite group resize fit",OnGroupSpriteSizeClick,GroupSpriteSizeMenu.IsEnabled,"PaletteNeedsSpriteGroup");
        if (GroupPivotMenu.IsEnabled) yield return Tool("GroupPivotTitle", "группа центр поворот масштаб group pivot rotate scale", OnGroupPivotClick);
        if (includeUnavailable||GroupFormationMenu.IsEnabled) yield return Tool("GroupFormationTitle","группа форма ряд сетка кольцо дуга group formation row grid ring arc",OnGroupFormationClick,GroupFormationMenu.IsEnabled,"PaletteNeedsGroup");
        if(includeUnavailable||GroupBoundsLayoutMenu.IsEnabled) yield return Tool("GroupBoundsLayoutTitle","выравнять по границам края одинаковые зазоры распределение спрайт коллайдер align bounds edges equal gaps distribute",OnGroupBoundsLayoutClick,GroupBoundsLayoutMenu.IsEnabled,"PaletteNeedsBoundsGroup");
        if (GroupAnimationRemoveMenu.IsEnabled) yield return Tool("GroupAnimationRemoveTitle","группа удалить снять анимацию закрепить кадр group remove animation",OnGroupAnimationRemoveClick);
        if (GroupColliderRemoveMenu.IsEnabled) yield return Tool("GroupColliderRemoveTitle","группа удалить коллайдеры group remove colliders",OnGroupColliderRemoveClick);
        if (GroupBindingRemoveMenu.IsEnabled) yield return Tool("GroupBindingRemoveTitle","группа снять привязку C# group remove script binding",OnGroupBindingRemoveClick);
        if (GroupVariationMenu.IsEnabled) yield return Tool("GroupVariationTitle", "разброс декор разнообразие случайный масштаб поворот variation random scatter transform", OnGroupVariationClick);
        if (GroupAppearanceMenu.IsEnabled) yield return Tool("GroupAppearanceTitle", "группа внешний вид цвет прозрачность спрайт материал group appearance tint opacity material", OnGroupAppearanceClick);
        if(includeUnavailable||GroupAppearanceMenu.IsEnabled)yield return Tool("GroupDrawOrderTitle","слой порядок отрисовки передний задний план глубина Y draw painter order render layer depth foreground background",OnGroupDrawOrderClick,GroupAppearanceMenu.IsEnabled,"PaletteNeedsGroup");
        if (includeUnavailable||CanUseSceneSelectionSets()) yield return Tool("ComponentQueryTitle", "найти выделить компоненты без коллайдера фильтр component missing select", OnComponentQueryClick,CanUseSceneSelectionSets(),"PaletteNeedsScene2D");
        if (CanSelectSimilarSceneObjects()) yield return Tool("SimilarSceneTitle", "выделить похожие спрайт компоненты атлас select similar sprite component crop", OnSceneSimilarSelectionClick);
        if (MatchingMaterialIds().Length > 0) yield return Tool("MaterialSelectMatching", "выделить по материалам одинаковый материал выбрать все same material select matching", OnSelectMatchingMaterialClick);
        if (GroupMaterialsMenu.IsEnabled) yield return Tool("GroupMaterialsTitle", "группа назначение отвязка материалы group assign detach material", OnGroupMaterialsClick);
        if (includeUnavailable||AnimationReuseButton.IsEnabled) yield return Tool("AnimationReuseTitle", "перенос импорт анимаций из сцены reuse animation import library scene", OnAnimationReuseClick,AnimationReuseButton.IsEnabled,"PaletteNeedsAnimation");
        if (includeUnavailable||NewAnimationClipButton.IsEnabled) yield return Tool("NewAnimationClipTitle", "новый клип анимация кадры атлас new animation clip frames atlas", OnNewAnimationClipClick,NewAnimationClipButton.IsEnabled,"PaletteNeedsAnimation");
        if (includeUnavailable||GroupAnimationMenu.IsEnabled) yield return Tool("GroupAnimationTitle", "группа копировать анимация клип кадры group copy animation clip frames", OnGroupAnimationClick,GroupAnimationMenu.IsEnabled,"PaletteNeedsAnimationGroup");
        if (GroupAnimationPlaybackMenu.IsEnabled) yield return Tool("GroupPlaybackTitle", "группа анимация темп скорость fps повтор обратное воспроизведение group animation playback speed loop", OnGroupAnimationPlaybackClick);
        if (includeUnavailable||GroupColliderMenu.IsEnabled) yield return Tool("GroupColliderTitle", "группа создать добавить подогнать по спрайтам статический коллайдер препятствие group create add static box collider refit existing collider fit sprite", OnGroupColliderClick,GroupColliderMenu.IsEnabled,"PaletteNeedsGroup");
        if (includeUnavailable||GroupBindingMenu.IsEnabled) yield return Tool("GroupBindingTitle", "назначить скрипт C# группе объектов group assign script class", OnGroupBindingClick,GroupBindingMenu.IsEnabled,"PaletteNeedsGroup");
        if (GroupParameterMenu.IsEnabled) yield return Tool("GroupParameterTitle", "группа копировать параметры C# настройка экземпляров group copy C# parameters instances", OnGroupParameterClick);
        if (includeUnavailable||GroupEffectEditMenu.IsEnabled) yield return Tool("GroupEffectEditTitle", "группа создать настроить компоненты свет тень частицы group configure add effects shadow light particle", OnGroupEffectEditClick,GroupEffectEditMenu.IsEnabled,"PaletteNeedsGroup");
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
            "фокус сцена focus scene", () => OnFocusSceneClick(this, new RoutedEventArgs()),"PaletteCategoryWorkspace");
        yield return Tool("WorkspaceShortcuts", "горячие клавиши shortcuts keyboard", OnWorkspaceShortcutsClick);
        yield return Tool("WorkspaceProfiles", "профили workspace profiles", OnWorkspaceProfilesClick);
        if (_layoutOpen && ProjectHierarchyPanel.IsVisible)
        {
            yield return new PaletteEntry(EditorLocalization.Get("LeftRailAll"), "левая панель все разделы left rail all sections", () => SetLeftRailMode(LeftRailMode.All),"PaletteCategoryWorkspace");
            yield return new PaletteEntry(EditorLocalization.Get("LeftRailHierarchy"), "левая панель полная иерархия left rail full hierarchy", () => SetLeftRailMode(LeftRailMode.Hierarchy),"PaletteCategoryWorkspace");
            yield return new PaletteEntry(EditorLocalization.Get("LeftRailProject"), "левая панель проект сцены left rail project scenes", () => SetLeftRailMode(LeftRailMode.Project),"PaletteCategoryWorkspace");
            yield return new PaletteEntry(EditorLocalization.Get("LeftRailAssets"), "левая панель ресурсы префабы left rail assets prefabs", () => SetLeftRailMode(LeftRailMode.Assets),"PaletteCategoryWorkspace");
        }
        if (_layoutOpen)
        {
            yield return new PaletteEntry(EditorLocalization.Get("WorkspacePresetScene"), "раскладка сцена layout scene", () => ApplyWorkspacePreset(WorkspacePreset.Scene),"PaletteCategoryWorkspace");
            yield return new PaletteEntry(EditorLocalization.Get("WorkspacePresetResources"), "раскладка ресурсы layout resources", () => ApplyWorkspacePreset(WorkspacePreset.Resources),"PaletteCategoryWorkspace");
            yield return new PaletteEntry(EditorLocalization.Get("WorkspacePresetConsole"), "раскладка консоль layout console", () => ApplyWorkspacePreset(WorkspacePreset.Console),"PaletteCategoryWorkspace");
            if (_previousPresetLayout is not null)
                yield return new PaletteEntry(EditorLocalization.Get("WorkspacePresetPrevious"), "раскладка назад previous layout", RestorePreviousWorkspacePreset,"PaletteCategoryWorkspace");
        }
        foreach (var profile in _workspaceProfiles.Items)
            yield return new PaletteEntry(EditorLocalization.Get("WorkspaceQuickSwitch") + " › " + profile.Name,
                "профиль profile", () =>
                {
                    if (_workspaceProfiles.Items.Contains(profile)) ApplyPanelProfile(profile.Layout);
                },"PaletteCategoryWorkspace");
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
        var commands = PaletteCommands(includeUnavailable:true).ToArray();
        var search = new TextBox { Name = "CommandPaletteSearch", PlaceholderText = EditorLocalization.Get("PaletteHint"), MaxLength = 200 };
        var category=new ComboBox{Name="CommandPaletteCategory",HorizontalAlignment=HorizontalAlignment.Stretch};
        category.ItemsSource=PaletteCategories.Select(key=>EditorLocalization.Get(key)).ToArray();
        category.SelectedIndex=0;
        Avalonia.Automation.AutomationProperties.SetName(category,EditorLocalization.Get("PaletteCategoryLabel"));
        var resultCount=new TextBlock{Name="CommandPaletteCount",FontSize=11,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
        var results = new ListBox { Name = "CommandPaletteResults" };
        results.ItemTemplate=new FuncDataTemplate<PaletteEntry>((entry,_)=>
            entry is null?null:new StackPanel{Spacing=2,Margin=new Thickness(3),Children={
                new TextBlock{Text=entry.Label,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=EditorLocalization.Get(entry.Category)+(entry.Available?"":" · "+EditorLocalization.Get("PaletteNotAvailable")),FontSize=11,Opacity=entry.Available ? .75 : .65,TextWrapping=TextWrapping.Wrap}}});
        var empty = new TextBlock { Name = "CommandPaletteEmpty", Text = EditorLocalization.Get("PaletteDiscoverEmpty"), Margin = new Thickness(10), TextWrapping = TextWrapping.Wrap };
        var unavailable=new CheckBox{Name="CommandPaletteShowUnavailable",Content=EditorLocalization.Get("PaletteShowUnavailable")};
        var filter=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=8,Children={category}};
        Grid.SetColumn(resultCount,1);filter.Children.Add(resultCount);
        var body = new Grid { Margin = new Thickness(12), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto"),RowSpacing=6 };
        body.Children.Add(search);Grid.SetRow(filter,1);body.Children.Add(filter);
        Grid.SetRow(unavailable,2);body.Children.Add(unavailable);
        var area=new Grid{ColumnDefinitions=new("1.2*,6,*"),ColumnSpacing=6};
        area.ColumnDefinitions[0].MinWidth=215;area.ColumnDefinitions[2].MinWidth=190;
        var listPanel=new Grid{Children={results,empty}};
        area.Children.Add(StudioDialog.Section(EditorLocalization.Get("PaletteResults"),listPanel));
        StudioDialog.Divider(area,1,0,"CommandPaletteDivider");
        var selectedTitle=new TextBlock{Name="CommandPaletteSelectedTitle",FontSize=16,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
        var selectedCategory=new TextBlock{FontSize=11,Opacity=.8,TextWrapping=TextWrapping.Wrap};
        var selectedHelp=new TextBlock{Name="CommandPaletteSelectedHelp",TextWrapping=TextWrapping.Wrap};
        var selectedState=new TextBlock{Name="CommandPaletteSelectionState",Foreground=Brush.Parse("#FFC070"),FontSize=12,TextWrapping=TextWrapping.Wrap};
        var detail=new StackPanel{Spacing=8,Children={selectedTitle,selectedCategory,selectedHelp,selectedState}};
        var detailPanel=StudioDialog.Section(EditorLocalization.Get("PaletteAbout"),new ScrollViewer{Content=detail,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled});
        Grid.SetColumn(detailPanel,2);area.Children.Add(detailPanel);
        Grid.SetRow(area,3);body.Children.Add(area);
        var hint = new TextBlock { Text = EditorLocalization.Get("PaletteKeys"), TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center };
        var open=new Button{Name="CommandPaletteOpen",Content=EditorLocalization.Get("PaletteOpen"),IsEnabled=false};
        open.Classes.Add("primary");
        var footer=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=6,Children={hint}};
        Grid.SetColumn(open,1);footer.Children.Add(open);Grid.SetRow(footer,4);body.Children.Add(footer);
        var window = new Window
        {
            Name = "CommandPaletteWindow", Title = EditorLocalization.Get("PaletteTitle"), Content = body,
            Width = 820, Height = 535, MinWidth = 555, MinHeight = 370,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };

        string shownQuery = "";int shownCategory=0;bool shownUnavailable=false,refreshing=false;
        bool CurrentResults() => shownQuery == (search.Text ?? "")&&shownCategory==category.SelectedIndex&&shownUnavailable==(unavailable.IsChecked==true);
        void SelectionChanged()
        {
            var selected=results.SelectedItem as PaletteEntry;
            if(selected is null||!CurrentResults()||!results.Items.Contains(selected))
            {
                selectedTitle.Text=EditorLocalization.Get("PaletteChoose");selectedCategory.Text="";
                selectedHelp.Text=EditorLocalization.Get("PaletteDiscoverHelp");selectedState.Text="";open.IsEnabled=false;return;
            }
            selectedTitle.Text=selected.Label;selectedCategory.Text=EditorLocalization.Get(selected.Category);
            selectedHelp.Text=EditorLocalization.Get(CommandPaletteGuide.HelpKey(selected.Key,selected.Category));
            selectedState.Text=selected.Available?EditorLocalization.Get("PaletteAvailable"):
                EditorLocalization.Get(selected.Requirement??"PaletteContextChanged");
            open.IsEnabled=selected.Available;
        }
        void Refresh()
        {
            if(refreshing)return;
            refreshing=true;
            try
            {
                shownQuery = search.Text ?? "";shownCategory=category.SelectedIndex;shownUnavailable=unavailable.IsChecked==true;
                var visible=shownUnavailable?commands.AsEnumerable():commands.Where(c=>c.Available);
                var scoped=shownCategory>0&&shownCategory<PaletteCategories.Length?visible.Where(c=>c.Category==PaletteCategories[shownCategory]):visible;
                var matches = FilterPalette(scoped, shownQuery);
                results.ItemsSource = matches;
                resultCount.Text=EditorLocalization.Format("PaletteResultCount",matches.Length,commands.Count(c=>shownUnavailable||c.Available));
                results.SelectedIndex = matches.Length > 0 ? 0 : -1;
                empty.IsVisible = matches.Length == 0;
                results.IsVisible = !empty.IsVisible;
            }
            finally{refreshing=false;}
            SelectionChanged();
        }

        void Accept()
        {
            // A typed query may change before Avalonia delivers its TextChanged event.
            // Never execute the highlighted row of the previous result set or an unavailable tool.
            if (!CurrentResults()) { Refresh(); return; }
            if (results.SelectedItem is PaletteEntry {Available:true} selected && results.Items.Contains(selected)) window.Close(selected);
        }

        search.PropertyChanged+=(_,change)=>{if(change.Property==TextBox.TextProperty)Refresh();};
        category.SelectionChanged+=(_,_)=>Refresh();
        unavailable.IsCheckedChanged+=(_,_)=>Refresh();
        results.SelectionChanged+=(_,_)=>{if(!refreshing)SelectionChanged();};
        open.Click+=(_,_)=>Accept();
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
            !PaletteCommands().Any(command => command.Label == chosen.Label && command.Keywords == chosen.Keywords&&command.Category==chosen.Category&&command.Key==chosen.Key&&command.Available))
        { SetStatus(EditorLocalization.Get("PaletteContextChanged"), warning: true); return; }
        chosen.Execute();
    }
}
