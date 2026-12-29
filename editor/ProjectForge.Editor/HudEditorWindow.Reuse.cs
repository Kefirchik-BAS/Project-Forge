using Avalonia.Controls;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

internal sealed partial class HudEditorWindow
{
    private readonly HudReuseContext? _reuseContext;
    private Button? _reuseOpen;
    private bool _reuseBusy;

    /// <summary>Reuse the existing HUD authoring draft; a detached standalone HUD editor cannot read project scenes.</summary>
    private void AddHudReuseTools(WrapPanel toolbar)
    {
        if (_reuseContext is null) return;
        _reuseOpen = Button("HudReuseOpen", PickHudReuse); _reuseOpen.Name = "HudReuseOpen";
        ToolTip.SetTip(_reuseOpen, T("HudReuseHelp")); toolbar.Children.Add(_reuseOpen);
    }

    /// <summary>Load other saved scenes without changing the open HUD; append only after an exact reviewed selection.</summary>
    private async void PickHudReuse()
    {
        if (_reuseBusy || _manipulation.GestureActive || _reuseContext is not { } context || !context.Current() || !Apply()) return;
        var before = _draft;
        _reuseBusy = true; if (_reuseOpen is not null) _reuseOpen.IsEnabled = false;
        try
        {
            var scenes = await context.Service.ListHudReuseScenesAsync(context.Project, context.Target);
            if (!IsVisible || !ReferenceEquals(before, _draft) || !context.Current()) return;
            var result = await new HudReuseWindow(context, scenes, before, _preview.ReadImage, _preview.ReadValue)
                .ShowDialog<HudDocument?>(this);
            if (result is null || !IsVisible || !ReferenceEquals(before, _draft) || !context.Current()) return;
            // Keep exact authored paths even on case-sensitive projects with differently cased assets.
            _assetPaths = _assetPaths.Concat(result.Images.Select(image => image.AssetPath)).Distinct(StringComparer.Ordinal)
                .Order(StringComparer.OrdinalIgnoreCase).ThenBy(path => path, StringComparer.Ordinal).ToArray();
            _asset.ItemsSource = _assetPaths.Select(path => path["Assets/Sprites/".Length..]).ToArray();
            _draft = result;
            int first = result.Texts.Length > before.Texts.Length ? before.Texts.Length :
                result.Images.Length > before.Images.Length ? result.Texts.Length + before.Images.Length :
                result.Texts.Length + result.Images.Length + before.Meters.Length;
            Refresh(first);
            _status.Text = T("HudReuseAdded");
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        { if (IsVisible) _status.Text = error.Message; }
        finally { _reuseBusy = false; if (_reuseOpen is not null) _reuseOpen.IsEnabled = true; }
    }
}
