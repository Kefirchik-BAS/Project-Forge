using Avalonia;
using Avalonia.Layout;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Reveal existing components and offer unconfigured sections without mutating scene data.</summary>
    private void RefreshParameterMenu(ForgeSceneEntity? entity)
    {
        var menu = new ContextMenu();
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
            card.IsVisible = used;
            if (used || entity is null) continue;
            var option = new MenuItem { Header = EditorLocalization.Get(key) };
            option.Click += (_, _) =>
            {
                card.IsVisible = section.IsExpanded = true;
                option.IsEnabled = false;
                Dispatcher.UIThread.Post(() => section.BringIntoView(), DispatcherPriority.Loaded);
            };
            menu.Items.Add(option);
        }
        AddParameter.IsEnabled = menu.Items.Count > 0;
        InspectorScrollViewer.ContextMenu = AddParameter.IsEnabled ? menu : null;
    }

    /// <summary>Reuse the inspector's right-click menu for keyboard and button activation.</summary>
    private void OnAddParameterClick(object? sender, RoutedEventArgs args) =>
        InspectorScrollViewer.ContextMenu?.Open(InspectorScrollViewer);
}
