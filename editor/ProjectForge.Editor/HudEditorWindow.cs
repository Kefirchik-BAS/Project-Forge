using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Modal authoring of a scene-local HUD. The original scene is unchanged until the user saves.</summary>
internal sealed class HudEditorWindow : Window
{
    private HudDocument _draft;
    private readonly ListBox _list = new();
    private readonly TextBox _text = new() { MaxLength = 300, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 65 };
    private readonly ComboBox _anchor = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox[] _numbers = Enumerable.Range(0, 5).Select(_ => new TextBox()).ToArray();
    private readonly TextBox _color = new() { MaxLength = 7 };
    private readonly TextBlock _status = new() { Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap };
    private readonly HudPreviewCanvas _preview = new();
    private readonly Button _remove, _apply;
    private bool _refreshing;

    /// <summary>Creates a localized list/property editor with an independent resolution-scaled preview.</summary>
    internal HudEditorWindow(HudDocument document)
    {
        HudLayout.Validate(document);
        _draft = document with { Texts = document.Texts.ToArray() };
        Title = T("HudEditor");
        Width = 1000; Height = 670; MinWidth = 780; MinHeight = 490;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(14), ColumnDefinitions = new ColumnDefinitions("205,255,*"),
            RowDefinitions = new RowDefinitions("Auto,*,Auto"), ColumnSpacing = 12, RowSpacing = 8 };
        var help = new TextBlock { Text = T("HudHelp"), TextWrapping = TextWrapping.Wrap };
        Grid.SetColumnSpan(help, 3); grid.Children.Add(help);
        var listPanel = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 6 };
        listPanel.Children.Add(_list);
        var listButtons = new WrapPanel();
        listButtons.Children.Add(Button("HudAdd", Add));
        _remove = Button("HudRemove", Remove);
        listButtons.Children.Add(_remove); Grid.SetRow(listButtons, 1); listPanel.Children.Add(listButtons);
        Grid.SetRow(listPanel, 1); grid.Children.Add(listPanel);
        var fields = new StackPanel { Spacing = 5 };
        void Field(string key, Control control)
        {
            fields.Children.Add(new TextBlock { Text = T(key), FontSize = 11 });
            fields.Children.Add(control);
        }
        Field("HudText", _text);
        _anchor.ItemsSource = new[] { "HudTopLeft", "HudTopRight", "HudBottomLeft", "HudBottomRight", "HudCenter" }.Select(T).ToArray();
        Field("HudAnchor", _anchor);
        string[] labels = ["HudX", "HudY", "HudWidth", "HudHeight", "HudFont"];
        for (int i = 0; i < labels.Length; i++) Field(labels[i], _numbers[i]);
        Field("HudColor", _color);
        _apply = Button("GraphApply", () => { Apply(); });
        fields.Children.Add(_apply);
        var scroll = new ScrollViewer { Content = fields, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        Grid.SetColumn(scroll, 1); Grid.SetRow(scroll, 1); grid.Children.Add(scroll);
        var sample = new Border { Background = new SolidColorBrush(Color.Parse("#202635")), ClipToBounds = true, Child = _preview };
        Grid.SetColumn(sample, 2); Grid.SetRow(sample, 1); grid.Children.Add(sample);
        var footer = new StackPanel { Spacing = 5 };
        footer.Children.Add(_status);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(Button("SaveNow", () => { if (Apply()) Close(_draft); }));
        actions.Children.Add(Button("Cancel", () => Close(null)));
        footer.Children.Add(actions);
        Grid.SetRow(footer, 2); Grid.SetColumnSpan(footer, 3); grid.Children.Add(footer);
        Content = grid;
        _list.SelectionChanged += (_, _) => { if (!_refreshing) LoadSelection(); };
        Refresh(0);
    }

    /// <summary>Looks up the current editor language without changing authored text.</summary>
    private static string T(string key) => EditorLocalization.Get(key);

    /// <summary>Creates a consistent localized action button.</summary>
    private static Button Button(string key, Action action)
    {
        var control = new Button { Content = T(key), Margin = new Thickness(0, 0, 5, 3) };
        control.Click += (_, _) => action();
        return control;
    }

    /// <summary>Refreshes list labels, selection and preview from the current immutable draft.</summary>
    private void Refresh(int index)
    {
        _refreshing = true;
        _list.ItemsSource = _draft.Texts.Select(t => t.Text.Replace('\n', ' ')[..Math.Min(40, t.Text.Length)]).ToArray();
        _list.SelectedIndex = _draft.Texts.Length == 0 ? -1 : Math.Clamp(index, 0, _draft.Texts.Length - 1);
        _refreshing = false;
        LoadSelection();
        _preview.SetDocument(_draft);
    }

    /// <summary>Loads one applied element, leaving all other draft elements untouched.</summary>
    private void LoadSelection()
    {
        int index = _list.SelectedIndex;
        bool selected = index >= 0 && index < _draft.Texts.Length;
        _text.IsEnabled = _anchor.IsEnabled = _color.IsEnabled = _remove.IsEnabled = _apply.IsEnabled = selected;
        foreach (var field in _numbers) field.IsEnabled = selected;
        if (!selected)
        {
            _text.Text = _color.Text = "";
            _anchor.SelectedIndex = -1;
            foreach (var field in _numbers) field.Text = "";
            return;
        }
        var item = _draft.Texts[index];
        _text.Text = item.Text; _anchor.SelectedIndex = (int)item.Anchor; _color.Text = item.Color;
        double[] values = [item.OffsetX, item.OffsetY, item.Width, item.Height, item.FontSize];
        for (int i = 0; i < values.Length; i++) _numbers[i].Text = values[i].ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Validates an entire edit before replacing the selected element or its preview.</summary>
    private bool Apply()
    {
        int index = _list.SelectedIndex;
        if (index < 0) return true;
        var values = new double[_numbers.Length];
        for (int i = 0; i < values.Length; i++)
            if (!double.TryParse(_numbers[i].Text, NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) &&
                !double.TryParse(_numbers[i].Text, NumberStyles.Float, CultureInfo.CurrentCulture, out values[i]))
            { _status.Text = T("HudInvalid"); return false; }
        var elements = _draft.Texts.ToArray();
        elements[index] = elements[index] with { Text = _text.Text ?? "", Anchor = (HudAnchor)_anchor.SelectedIndex,
            OffsetX = values[0], OffsetY = values[1], Width = values[2], Height = values[3], FontSize = values[4], Color = _color.Text ?? "" };
        var candidate = _draft with { Texts = elements };
        try { HudLayout.Validate(candidate); }
        catch (InvalidDataException) { _status.Text = T("HudInvalid"); return false; }
        _draft = candidate;
        _status.Text = "";
        Refresh(index);
        return true;
    }

    /// <summary>Adds one independent text item within the document limit.</summary>
    private void Add()
    {
        if (_draft.Texts.Length >= HudLayout.MaxTexts) { _status.Text = T("HudLimit"); return; }
        if (!Apply()) return;
        var item = new HudText { Id = Guid.NewGuid(), Text = T("HudDefaultText"), Anchor = HudAnchor.TopLeft,
            OffsetX = 12, OffsetY = 12 + 30 * _draft.Texts.Length, Width = 260, Height = 64, FontSize = 22, Color = "#FFFFFF" };
        // Offset remains valid even when adding all 32 items; the layout also clamps to screen bounds.
        item = item with { OffsetY = Math.Min(480, item.OffsetY) };
        _draft = _draft with { Texts = _draft.Texts.Append(item).ToArray() };
        Refresh(_draft.Texts.Length - 1);
    }

    /// <summary>Removes the selected item from the draft only; closing without save keeps the original document.</summary>
    private void Remove()
    {
        int index = _list.SelectedIndex;
        if (index < 0) return;
        _draft = _draft with { Texts = _draft.Texts.Where((_, i) => i != index).ToArray() };
        _status.Text = "";
        Refresh(index);
    }
}

public partial class MainWindow
{
    /// <summary>Applies a complete HUD edit as one scene history command.</summary>
    private async void OnSceneHudClick(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is not { } scene || _dragEntityId.HasValue || _switching || _confirming || _saving) return;
        try
        {
            var previous = SceneHud.Read(scene);
            var dialog = new HudEditorWindow(previous);
            var result = await dialog.ShowDialog<HudDocument?>(this);
            if (result is null || !ReferenceEquals(_currentScene, scene) || previous.Texts.SequenceEqual(result.Texts)) return;
            var next = SceneHud.Write(scene, result);
            RememberScene();
            _currentScene = next;
            SetStatus(EditorLocalization.Get("HudSaved"));
        }
        catch (InvalidDataException error) { SetStatus(error.Message); }
    }
}
