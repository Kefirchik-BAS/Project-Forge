using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Temporary Avalonia adapter for the independent GameUI layout; only authored buttons receive input.</summary>
internal sealed class HudPreviewCanvas : Canvas
{
    private HudDocument? _document;
    internal Action<Guid>? Activated { get; set; }
    internal Func<HudBinding, int?>? ReadValue { get; set; }
    internal Func<string, Bitmap?>? ReadImage { get; set; }
    internal Func<Guid, bool>? IsElementVisible { get; set; }
    internal Func<Guid, bool>? IsButtonEnabled { get; set; }

    /// <summary>Applies runtime visibility and availability in place, preserving control identities.</summary>
    internal void RefreshVisibility()
    {
        var visibility = IsElementVisible;
        var availability = IsButtonEnabled;
        if (visibility is null && availability is null) return;
        foreach (var child in Children)
            if (child.Tag is Guid id)
            {
                if (visibility is not null)
                {
                    bool visible = visibility(id);
                    if (child.IsVisible != visible) child.IsVisible = visible;
                }
                if (child is Button button && availability is not null)
                {
                    bool enabled = availability(id);
                    if (button.IsEnabled != enabled) button.IsEnabled = enabled;
                }
            }
    }
    private sealed class BoundLabel(HudText item, TextBlock control, ProgressBar? meter = null)
    {
        internal HudText Item = item;
        internal readonly TextBlock Control = control;
        internal readonly ProgressBar? Meter = meter;
        internal readonly HudBinding? GateBinding=item.StateGateKey is string key?new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}:null;
        internal int? Last,LastGate;
    }
    private readonly List<BoundLabel> _boundLabels = new();

    /// <summary>Updates only changed text values, never rebuilding controls or losing button focus.</summary>
    internal void RefreshValues()
    {
        foreach (var label in _boundLabels)
        {
            int? next = ReadValue?.Invoke(label.Item.Binding!);
            int? gate=label.GateBinding is {} binding?ReadValue?.Invoke(binding):null;
            if (label.Last == next&&label.LastGate==gate) continue;
            label.Last = next;label.LastGate=gate;
            label.Control.Text = HudLayout.DisplayText(label.Item, next,gate);
            if (label.Item is HudMeter meter && label.Meter is { } bar) bar.Value = HudLayout.MeterFraction(meter, next);
        }
    }

    /// <summary>Creates a passive overlay that recomputes only on document or viewport size changes.</summary>
    internal HudPreviewCanvas()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        SizeChanged += (_, _) => Redraw();
    }

    /// <summary>Detach HUD images and bindings before their scene-owned decoded textures are released.</summary>
    internal void ClearDocument()
    {
        _document = null;
        Children.Clear();
        _boundLabels.Clear();
        IsHitTestVisible = false;
    }

    /// <summary>Replaces the authored document on level change, never rebuilding a static HUD each frame.</summary>
    internal void SetDocument(HudDocument document)
    {
        if (ReferenceEquals(_document, document)) return;
        // Caption changes preserve the existing focus, hit testing and bound diagnostics.
        if (_document is { } previous && previous.Version == document.Version &&
            ReferenceEquals(previous.Meters, document.Meters) && ReferenceEquals(previous.Images, document.Images) &&
            (ReferenceEquals(previous.Buttons, document.Buttons) || (previous.Buttons.Length == document.Buttons.Length &&
                previous.Buttons.Zip(document.Buttons).All(pair => pair.First with { Text = pair.Second.Text } == pair.Second))) &&
            (ReferenceEquals(previous.Texts, document.Texts) || (previous.Texts.Length == document.Texts.Length &&
                previous.Texts.Zip(document.Texts).All(pair => pair.First == pair.Second ||
                    (pair.First.Binding is null && pair.Second.Binding is null && pair.First with { Text = pair.Second.Text } == pair.Second)))))
        {
            for (int i = 0; i < document.Texts.Length; i++)
                if (previous.Texts[i].Text != document.Texts[i].Text)
                    foreach (var child in Children)
                        if (child is Border { Child: TextBlock label, Tag: Guid id } && id == document.Texts[i].Id)
                            label.Text = document.Texts[i].Text;
            for (int i = 0; i < document.Buttons.Length; i++)
                if (previous.Buttons[i].Text != document.Buttons[i].Text)
                    foreach (var child in Children)
                        if (child is Button { Tag: Guid id } button && id == document.Buttons[i].Id)
                            button.Content = document.Buttons[i].Text;
            _document = document;
            return;
        }
        _document = document;
        Redraw();
    }

    /// <summary>During passive authoring, move exact existing HUD controls for offset-only changes.</summary>
    internal void SetAuthoringTranslation(HudDocument document)
    {
        if (ReferenceEquals(_document, document)) return;
        if (!TryMoveAuthoringVisuals(document))
        {
            SetDocument(document);
            return;
        }
        _document = document;
        RefreshValues();
        RefreshVisibility();
    }

    /// <summary>Preflight a pure translation; all other edits and resource updates use the existing redraw.</summary>
    private bool TryMoveAuthoringVisuals(HudDocument document)
    {
        // Runtime buttons, live visibility callbacks and arbitrary image providers keep the ordinary path.
        if (_document is not { } previous || previous.Version != document.Version ||
            Activated is not null || IsElementVisible is not null || IsButtonEnabled is not null ||
            IsKeyboardFocusWithin ||
            !OnlyOffsetsChanged(previous.Texts, document.Texts) ||
            !OnlyOffsetsChanged(previous.Images, document.Images) ||
            !OnlyOffsetsChanged(previous.Meters, document.Meters) ||
            !OnlyOffsetsChanged(previous.Buttons, document.Buttons)) return false;
        ProjectBitmapCache? imageCache = null;
        if (document.Images.Length != 0)
        {
            // Only the exact passive editor's positive bitmap cache is eligible. Never invoke
            // an arbitrary provider, decode a new file or retain a negative result during preflight.
            var reader = ReadImage;
            if (reader?.Target is not ProjectBitmapCache owner ||
                reader != (Func<string, Bitmap?>)owner.Get) return false;
            imageCache = owner;
        }
#if FORGE_EDITOR_TEST
        // Same-DLL A/B control, never present in a production build.
        if (Environment.GetEnvironmentVariable("FORGE_DISABLE_HUD_TRANSLATION") == "1") return false;
#endif

        // Use the complete validated layout and its existing order, dimensions and clamping.
        // Do not move any control until every current child and binding matches.
        var placements = HudLayout.Arrange(document, Bounds.Width, Bounds.Height);
        if (placements.Length != Children.Count) return false;
        int bound = 0;
        for (int i = 0; i < placements.Length; i++)
        {
            var placement = placements[i];
            var child = Children[i];
            if (child.Tag is not Guid id || id != placement.Element.Id ||
                child.Width != placement.Width || child.Height != placement.Height) return false;
            if (placement.Element is HudImage picture &&
                (picture.NineSlice is not null ||
                 child is not Image { Source: Bitmap bitmap, IsHitTestVisible: false } image ||
                 !ReferenceEquals(imageCache?.FindCached(picture.AssetPath), bitmap) ||
                 image.Stretch != (picture.Stretch ? Stretch.Fill : Stretch.Uniform) ||
                 image.Opacity != 1 ||
                 (picture.Rotation == 0 ? image.RenderTransform is not null :
                    image.RenderTransform is not RotateTransform rotation || rotation.Angle != picture.Rotation ||
                    image.RenderTransformOrigin != new RelativePoint(.5, .5, RelativeUnit.Relative))))
                return false;
            if (placement.Element.Binding is not null)
            {
                if (bound >= _boundLabels.Count || _boundLabels[bound++].Item.Id != id) return false;
            }
        }
        if (bound != _boundLabels.Count) return false;
        bound = 0;
        for (int i = 0; i < placements.Length; i++)
        {
            var placement = placements[i];
            var child = Children[i];
            SetLeft(child, placement.X); SetTop(child, placement.Y);
            if (placement.Element.Binding is not null) _boundLabels[bound++].Item = placement.Element;
        }
        return true;
    }

    /// <summary>Record equality includes the complete derived element style, binding and identity.</summary>
    private static bool OnlyOffsetsChanged(HudText[] before, HudText[] after)
    {
        if (before.Length != after.Length) return false;
        for (int i = 0; i < before.Length; i++)
        {
            if (ReferenceEquals(before[i], after[i])) continue;
            if ((before[i] with { OffsetX = after[i].OffsetX, OffsetY = after[i].OffsetY }) != after[i])
                return false;
        }
        return true;
    }

    /// <summary>Apply authored rotation about each element's center in both editor and game previews.</summary>
    private void AddPlaced(Control control, HudText item, HudPlacement placement)
    {
        if (item.Rotation != 0)
        {
            control.RenderTransformOrigin = new RelativePoint(.5, .5, RelativeUnit.Relative);
            control.RenderTransform = new RotateTransform(item.Rotation);
        }
        SetLeft(control, placement.X); SetTop(control, placement.Y); Children.Add(control);
    }

    /// <summary>Draws the renderer-neutral layout without world-camera transforms.</summary>
    private void Redraw()
    {
        Children.Clear();
        _boundLabels.Clear();
        if (_document is null) return;
        IsHitTestVisible = Activated is not null && _document.Buttons.Length != 0;
        foreach (var placement in HudLayout.Arrange(_document, Bounds.Width, Bounds.Height))
        {
            var item = placement.Element;
            var alignment = item.Anchor switch
            {
                HudAnchor.TopRight or HudAnchor.BottomRight => TextAlignment.Right,
                HudAnchor.Center => TextAlignment.Center,
                _ => TextAlignment.Left
            };
            if (item is HudImage picture && ReadImage?.Invoke(picture.AssetPath) is { } bitmap)
            {
                if(picture.NineSlice is {} margins)
                {
                    var patches=HudNineSliceLayout.Arrange(margins,bitmap.PixelSize.Width,bitmap.PixelSize.Height,
                        placement.Width,placement.Height,placement.Width/picture.Width);
                    if(patches.Length>0)
                    {
                        AddPlaced(new HudNineSliceImage(bitmap,patches){Tag=picture.Id,Width=placement.Width,
                            Height=placement.Height,IsHitTestVisible=false,ClipToBounds=true},item,placement);
                        continue;
                    }
                    // Invalid or replaced image uses the existing caption fallback, not a distorted frame.
                }
                else
                {
                    var image = new Image
                    {
                        Source = bitmap, Tag = picture.Id, Width = placement.Width, Height = placement.Height,
                        Stretch = picture.Stretch ? Stretch.Fill : Stretch.Uniform, IsHitTestVisible = false
                    };
                    AddPlaced(image, item, placement);
                    continue;
                }
            }
            if (item is HudButton button)
            {
                var control = new Button
                {
                    Tag = button.Id, Content = button.Text, FontSize = Math.Max(1, placement.FontSize),
                    Foreground = new SolidColorBrush(Color.Parse(button.Color)), Background = new SolidColorBrush(Color.Parse(button.Background)),
                    Width = placement.Width, Height = placement.Height, ClipToBounds = true,
                    // Authored HUD can be scaled down to a small preview; theme minimums and fixed padding must not clip its caption.
                    MinWidth = 0, MinHeight = 0, Padding = new Thickness(Math.Min(3, placement.Height / 10)),
                    BorderThickness = new Thickness(Math.Min(1, placement.Height / 20)), HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center, IsHitTestVisible = Activated is not null
                };
                control.Click += (_, _) => Activated?.Invoke(button.Id);
                AddPlaced(control, item, placement);
                continue;
            }
            if (item is HudMeter meter)
            {
                var bar = new ProgressBar
                {
                    Minimum = 0, Maximum = 1, Value = 0, Tag = meter.Id,
                    Foreground = new SolidColorBrush(Color.Parse(meter.Fill)),
                    Background = new SolidColorBrush(Color.Parse(meter.Background)),
                    HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                    IsHitTestVisible = false
                };
                var meterLabel = new TextBlock
                {
                    Text = HudLayout.DisplayText(meter, null), Foreground = new SolidColorBrush(Color.Parse(meter.Color)),
                    FontSize = Math.Max(1, placement.FontSize), HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
                };
                var grid = new Grid { Tag = meter.Id, Width = placement.Width, Height = placement.Height, ClipToBounds = true, IsHitTestVisible = false };
                grid.Children.Add(bar); grid.Children.Add(meterLabel);
                _boundLabels.Add(new BoundLabel(meter, meterLabel, bar));
                AddPlaced(grid, item, placement);
                continue;
            }
            bool diagnostic = item.Binding is { } binding && HudLayout.IsDiagnosticSource(binding.Source);
            var box = new Border
            {
                Tag = item.Id, IsHitTestVisible = false,
                Width = placement.Width, Height = placement.Height, ClipToBounds = true,
                Background = diagnostic ? new SolidColorBrush(Color.Parse("#DB101925")) : null,
                Padding = new Thickness(diagnostic ? placement.FontSize * .45 : 0, 0),
                Child = new TextBlock
                {
                    Text = HudLayout.DisplayText(item, null), FontSize = Math.Max(1, placement.FontSize), Foreground = new SolidColorBrush(Color.Parse(item.Color)),
                    VerticalAlignment = diagnostic ? Avalonia.Layout.VerticalAlignment.Center : Avalonia.Layout.VerticalAlignment.Top,
                    TextAlignment = alignment, TextWrapping = TextWrapping.Wrap, IsHitTestVisible = false
                }
            };
            if (item.Binding is not null && box.Child is TextBlock label) _boundLabels.Add(new BoundLabel(item, label));
            AddPlaced(box, item, placement);
        }
        RefreshValues();
        RefreshVisibility();
    }
}
