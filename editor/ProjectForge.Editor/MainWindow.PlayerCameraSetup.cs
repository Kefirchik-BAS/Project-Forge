using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Top-down control uses a regular non-dynamic solid box, like the existing top-down player preset.
    /// No implicit physics conversion, existing assignment replacement or autonomous motion replacement.</summary>
    private bool CanSetUpPlayerCamera(ForgeSceneManifest scene, ForgeSceneEntity entity)
    {
        if (!entity.Enabled || _fixedObjects.Contains(entity.Id) || _hiddenObjects.Contains(entity.Id) ||
            _groupSelection.Length > 1 || !StaticSizeCandidate(entity, out _) ||
            SceneDecorBehaviour.Read(entity) is not null) return false;
        var player = ScenePlayer.Read(scene);
        var camera = SceneCamera.Read(scene);
        if ((player.Id is Guid playerId && playerId != entity.Id) ||
            (camera.Target is Guid cameraId && cameraId != entity.Id)) return false;
        return SceneBox2D.Read(entity) is null or
            { Dynamic: false, Platformer: false, IsTrigger: false, Mask: null, OneWay: false, Moving: false, TargetScene: null };
    }

    /// <summary>Expose the combined action directly in the existing player card, with no asset reads during refresh.</summary>
    private void RefreshPlayerCameraSetup()
    {
        if (PlayerCameraSetupButton is null) return;
        var scene = _currentScene;
        var entity = scene?.Entities.FirstOrDefault(e => e.Id == _selectedEntityId);
        PlayerCameraSetupButton.IsVisible = StaticSizeCandidate(entity, out _);
        PlayerCameraSetupButton.IsEnabled = scene is not null && entity is not null &&
            CanSetUpPlayerCamera(scene, entity);
        ToolTip.SetTip(PlayerCameraSetupButton, EditorLocalization.Get(PlayerCameraSetupButton.IsEnabled ?
            "PlayerCameraSetupHelp" : "PlayerCameraSetupConflict"));
    }

    /// <summary>Commit explicitly requested player/camera settings and, only if missing, a fitted solid box as one scene snapshot.</summary>
    private void OnPlayerCameraSetupClick(object? sender, RoutedEventArgs args)
    {
        if (!PlayerCameraSetupButton.IsEnabled || !PlayerCameraSetupButton.IsEffectivelyVisible ||
            !CanUseSceneSelectionSets() || _bindingBusy || _importingSprites ||
            !TryInspectorTransformTarget(true, out var scene, out var entity, out _) ||
            !CanSetUpPlayerCamera(scene, entity)) return;
        if (!double.TryParse(PlayerSpeed.Text?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var speed) || !double.IsFinite(speed) || speed is < 1 or > 10000)
        {
            SetStatus(EditorLocalization.Get("PlayerSpeedError"), warning: true);
            PlayerSpeed.Focus();
            return;
        }
        try
        {
            var player = ScenePlayer.Read(scene);
            var camera = SceneCamera.Read(scene);
            var nextPlayer = new ScenePlayer(entity.Id, speed);
            var nextCamera = camera with { Target = entity.Id };
            var updated = entity;
            if (SceneBox2D.Read(entity) is null)
            {
                if (!StaticSizeCandidate(entity, out var asset) || !TrySpriteSizeBasis(entity, asset, out var pixels, out var basis) ||
                    GetSpriteBitmap(asset)?.PixelSize != pixels || basis.Width < .1 || basis.Height < .1)
                { SetStatus(EditorLocalization.Get("ColliderFitUnavailable"), warning: true); return; }
                var box = new SceneBox2D(basis.Width, basis.Height);
                updated = SceneBox2D.Write(entity, box);
                if (SceneBox2D.Read(updated) != box) throw new InvalidDataException(EditorLocalization.Get("ColliderFitUnavailable"));
            }
            if (ReferenceEquals(entity, updated) && player == nextPlayer && camera == nextCamera)
            { SetStatus(EditorLocalization.Get("InspectorTransformUnchanged")); return; }
            var next = scene;
            if (!ReferenceEquals(entity, updated))
            {
                var entities = scene.Entities.Select(item => item.Id == entity.Id ? updated : item).ToArray();
                ProjectService.ValidateLinkedPrefabScene(entities);
                next = scene with { Entities = entities };
            }
            if (player != nextPlayer) next = nextPlayer.Write(next);
            if (camera != nextCamera) next = nextCamera.Write(next);
            RememberScene();
            _currentScene = next;
            RefreshHierarchy(entity.Id);
            SetStatus(EditorLocalization.Get("PlayerCameraSetupDone"));
        }
        catch (InvalidDataException error)
        { SetStatus(error.Message, warning: true); }
    }
}
