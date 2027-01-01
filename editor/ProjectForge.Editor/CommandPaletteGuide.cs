namespace ProjectForge.Editor;

/// <summary>Stable tool keys describe actual editor actions, not inferred meanings of translated labels.</summary>
internal static class CommandPaletteGuide
{
    internal static string HelpKey(string? command,string category)=>command switch
    {
        "MenuSave"=>"PaletteGuideMenuSave",
        "StudioProject"=>"PaletteGuideStudioProject",
        "PaletteRunScene"=>"PaletteGuidePaletteRunScene",
        "ProjectInspect"=>"PaletteGuideProjectInspect",
        "ExportGame"=>"PaletteGuideExportGame",
        "ButtonImport"=>"PaletteGuideButtonImport",
        "SceneQuickTitle"=>"PaletteGuideSceneQuickTitle",
        "SceneOverviewTitle"=>"PaletteGuideSceneOverviewTitle",
        "BatchSpriteTitle"=>"PaletteGuideBatchSpriteTitle",
        "RoomLayoutTitle"=>"PaletteGuideRoomLayoutTitle",
        "MechanicsTitle"=>"PaletteGuideMechanicsTitle",
        "GraphEditor"=>"PaletteGuideGraphEditor",
        "ControlMapTitle"=>"PaletteGuideControlMapTitle",
        "CodeTitle"=>"PaletteGuideCodeTitle",
        "HudEditor"=>"PaletteGuideHudEditor",
        "ResourceBrowser"=>"PaletteGuideResourceBrowser",
        "PrototypeGalleryTitle"=>"PaletteGuidePrototypeGalleryTitle",
        "PrefabCatalog"=>"PaletteGuidePrefabCatalog",
        "SaveBranchPrefab"=>"PaletteGuideSaveBranchPrefab",
        "SceneObjectFindMenu"=>"PaletteGuideSceneObjectFindMenu",
        "SceneHistoryTitle"=>"PaletteGuideSceneHistoryTitle",
        "SceneSelectionSetsManage"=>"PaletteGuideSceneSelectionSetsManage",
        "GroupRenameTitle"=>"PaletteGuideGroupRenameTitle",
        "GroupFormationTitle"=>"PaletteGuideGroupFormationTitle",
        "GroupBoundsLayoutTitle"=>"PaletteGuideGroupBoundsLayoutTitle",
        "GroupTransformTitle"=>"PaletteGuideGroupTransformTitle",
        "GroupDrawOrderTitle"=>"PaletteGuideGroupDrawOrderTitle",
        "GroupSpriteSizeTitle"=>"PaletteGuideGroupSpriteSizeTitle",
        "GroupColliderTitle"=>"PaletteGuideGroupColliderTitle",
        "GroupAnimationTitle"=>"PaletteGuideGroupAnimationTitle",
        "GroupBindingTitle"=>"PaletteGuideGroupBindingTitle",
        "GroupEffectEditTitle"=>"PaletteGuideGroupEffectEditTitle",
        "NewAnimationClipTitle"=>"PaletteGuideNewAnimationClipTitle",
        "AnimationReuseTitle"=>"PaletteGuideAnimationReuseTitle",
        "ComponentQueryTitle"=>"PaletteGuideComponentQueryTitle",
        "WorkspaceSettings"=>"PaletteGuideWorkspaceSettings",
        "WorkspaceProfiles"=>"PaletteGuideWorkspaceProfiles",
        "WorkspaceShortcuts"=>"PaletteGuideWorkspaceShortcuts",
        _=>category switch
        {
            "PaletteCategoryScene"=>"PaletteGuideScene",
            "PaletteCategoryAssets"=>"PaletteGuideAssets",
            "PaletteCategoryLogic"=>"PaletteGuideLogic",
            "PaletteCategoryGroup"=>"PaletteGuideGroup",
            "PaletteCategoryWorkspace"=>"PaletteGuideWorkspace",
            _=>"PaletteGuideProject"
        }
    };
}
