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

    /// <summary>Reveal existing components and offer unconfigured sections without mutating scene data.</summary>
    private void RefreshParameterMenu(ForgeSceneEntity? entity)
    {
        var menu = new ContextMenu();
        var identity = InspectorIdentity(entity?.Id);
        EditObjectLayersButton.IsEnabled = entity is not null && !_fixedObjects.Contains(entity.Id);
        foreach (var card in InspectorScrollViewer.GetLogicalDescendants().OfType<Border>())
        {
            if (card.Child is not Expander { Tag: string key } section) continue;
            bool used = entity is not null && key switch
            {
                "HeadingObject" or "HeadingTransform" => true,
                "HeadingSpriteAssets" => ForgeSceneSprite2D.ReadAssetPath(entity) is not null,
                "SpritePresentationHeading" => SceneSpritePresentation.Read(entity) is not null,
                "DecorHeading" => SceneDecorBehaviour.Read(entity) is not null,
                "PlayerHeading" => ScenePlayer.Read(_currentScene).Id == entity.Id,
                "CameraHeading" => SceneCamera.Read(_currentScene).Target == entity.Id,
                "ColliderHeader" => SceneBox2D.Read(entity) is not null,
                "LightHeading" => SceneLighting2D.Read(entity) is not null,
                "ParticleHeading" => SceneParticleEmitter.Read(entity) is not null,
                "HeadingAnimation" => SceneAnimationLibrary.Read(entity) is not null,
                _ => true
            };
            used |= identity is { } objectKey && _openedParameters.IsRevealed(objectKey, key);
            card.IsVisible = used;
            if (used || entity is null) continue;
            var option = new MenuItem { Header = EditorLocalization.Get(key) };
            option.Click += (_, _) =>
            {
                if (identity is not { } target || InspectorIdentity(_selectedEntityId) != target) return;
                if (_openedParameters.Reveal(target, key)) SaveInspectorWorkspace();
                card.IsVisible = section.IsExpanded = true;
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
        var canAdd = menu.Items.Count > 0;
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
    }

    /// <summary>Reuse the inspector's right-click menu for keyboard and button activation.</summary>
    private void OnAddParameterClick(object? sender, RoutedEventArgs args) =>
        InspectorScrollViewer.ContextMenu?.Open(InspectorScrollViewer);
}
