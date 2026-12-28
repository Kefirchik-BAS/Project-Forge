using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class ProjectCodeWindow
{
    private const double DefaultSourceFontSize = 14;
    private const double MinSourceFontSize = 10, MaxSourceFontSize = 26;
    private readonly TextBlock _sourcePosition = new() { Name = "CodeViewPosition", VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _sourceFontLabel = new() { Name = "CodeViewFont", VerticalAlignment = VerticalAlignment.Center };
    private string? _lineIndexText;
    private int[] _lineStarts = [0];

    /// <summary>Source navigation and reading preferences are independent of the draft, diagnostic state and file history.</summary>
    private Control CreateSourceStatus()
    {
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_sourcePosition);
        row.Children.Add(_sourceFontLabel);
        _sourceFontLabel.Margin = new Thickness(14, 0, 4, 0);
        Button FontButton(string key, Func<double> size)
        {
            var button = new Button { Name = key, Content = EditorLocalization.Get(key), Margin = new Thickness(3, 0) };
            button.Click += (_, _) =>
            {
                _source.FontSize = Math.Clamp(size(), MinSourceFontSize, MaxSourceFontSize);
                RefreshSourceViewStatus();
            };
            return button;
        }
        row.Children.Add(FontButton("CodeViewZoomOut", () => _source.FontSize - 1));
        row.Children.Add(FontButton("CodeViewZoomIn", () => _source.FontSize + 1));
        row.Children.Add(FontButton("CodeViewZoomReset", () => DefaultSourceFontSize));
        var wrap = new CheckBox { Name = "CodeViewWrap", Content = EditorLocalization.Get("CodeViewWrap"), Margin = new Thickness(10, 0) };
        wrap.IsCheckedChanged += (_, _) => _source.TextWrapping = wrap.IsChecked == true ? TextWrapping.Wrap : TextWrapping.NoWrap;
        row.Children.Add(wrap);
        _source.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.CaretIndexProperty || e.Property == TextBox.SelectionStartProperty ||
                e.Property == TextBox.SelectionEndProperty || e.Property == TextBox.TextProperty)
                RefreshSourceViewStatus();
        };
        var body = new StackPanel { Spacing = 3 };
        body.Children.Add(_status);
        body.Children.Add(row);
        RefreshSourceViewStatus();
        return body;
    }

    /// <summary>Index physical line starts once per changed buffer, not on every caret or selection event.</summary>
    private void RefreshSourceViewStatus()
    {
        _sourceFontLabel.Text = EditorLocalization.Format("CodeViewFont", _source.FontSize);
        if (_path is null) { _sourcePosition.Text = ""; return; }
        string text = CurrentText;
        if (!ReferenceEquals(text, _lineIndexText))
        {
            var starts = new List<int> { 0 };
            for (int i = 0; i < text.Length; ++i)
            {
                if (text[i] is not ('\r' or '\n' or '\u0085' or '\u2028' or '\u2029')) continue;
                if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') ++i;
                starts.Add(i + 1);
            }
            _lineStarts = starts.ToArray();
            _lineIndexText = text;
        }
        int caret = Math.Clamp(_source.CaretIndex, 0, text.Length);
        int line = Array.BinarySearch(_lineStarts, caret);
        if (line < 0) line = ~line - 1;
        // A caret between CR and LF still represents the preceding physical line end.
        int column = caret - _lineStarts[line] + 1;
        if (caret > 0 && caret < text.Length && text[caret - 1] == '\r' && text[caret] == '\n') --column;
        int selected = Math.Abs(Math.Clamp(_source.SelectionEnd, 0, text.Length) - Math.Clamp(_source.SelectionStart, 0, text.Length));
        _sourcePosition.Text = EditorLocalization.Format("CodeViewPosition", line + 1, column, _lineStarts.Length, selected);
    }
}
