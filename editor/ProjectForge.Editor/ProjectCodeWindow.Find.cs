using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace ProjectForge.Editor;

internal sealed partial class ProjectCodeWindow
{
    private readonly TextBox _findText = new() { Name = "CodeFindText", Width = 235, MaxLength = 256,
        PlaceholderText = EditorLocalization.Get("CodeFind") };
    private readonly CheckBox _findCase = new() { Name = "CodeFindCase", Content = EditorLocalization.Get("CodeFindCase") };
    private readonly TextBlock _findResult = new() { Name = "CodeFindResult", VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Literal search of the visible draft only; keyboard and buttons never save or execute the file.</summary>
    private Control CreateFindBar()
    {
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_findText);
        row.Children.Add(_findCase);
        Button Navigation(string name, bool forward)
        {
            var button = new Button { Name = name, Content = EditorLocalization.Get(name), Margin = new Thickness(4, 0) };
            button.Click += (_, _) => FindInSource(forward);
            return button;
        }
        row.Children.Add(Navigation("CodeFindPrevious", false));
        row.Children.Add(Navigation("CodeFindNext", true));
        row.Children.Add(_findResult);
        _findText.TextChanged += (_, _) => _findResult.Text = "";
        _findCase.IsCheckedChanged += (_, _) => _findResult.Text = "";
        _source.TextChanged += (_, _) => _findResult.Text = "";
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.F && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                _findText.Focus(); _findText.SelectAll(); e.Handled = true;
            }
            else if (e.Key == Key.F3 || (e.Key == Key.Enter && _findText.IsFocused))
            {
                FindInSource(!e.KeyModifiers.HasFlag(KeyModifiers.Shift)); e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        return row;
    }

    /// <summary>Search from the current selection or caret, wrapping once; empty or missing queries retain it.</summary>
    private void FindInSource(bool forward)
    {
        string query = _findText.Text ?? "", source = CurrentText;
        if (_path is null || query.Length == 0) { _findResult.Text = ""; return; }
        var comparison = _findCase.IsChecked == true ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        int low = Math.Clamp(Math.Min(_source.SelectionStart, _source.SelectionEnd), 0, source.Length);
        int high = Math.Clamp(Math.Max(_source.SelectionStart, _source.SelectionEnd), 0, source.Length);
        if (low == high) low = high = Math.Clamp(_source.CaretIndex, 0, source.Length);
        int index = forward
            ? source.IndexOf(query, high, comparison)
            : source.AsSpan(0, low).LastIndexOf(query.AsSpan(), comparison);
        bool wrapped = index < 0;
        if (wrapped)
            index = forward ? source.IndexOf(query, comparison) : source.LastIndexOf(query, comparison);
        if (index < 0) { _findResult.Text = EditorLocalization.Get("CodeFindMissing"); return; }
        _source.Focus();
        _source.CaretIndex = index + query.Length;
        _source.SelectionStart = index;
        _source.SelectionEnd = index + query.Length;
        _findResult.Text = EditorLocalization.Get(wrapped ? "CodeFindWrapped" : "CodeFindFound");
    }
}
