using System.Globalization;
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

    private readonly TextBox _gotoText = new() { Name = "CodeGotoText", Width = 120, MaxLength = 17,
        PlaceholderText = EditorLocalization.Get("CodeGotoPlaceholder") };
    private readonly TextBlock _gotoResult = new() { Name = "CodeGotoResult", VerticalAlignment = VerticalAlignment.Center };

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
        row.Children.Add(_gotoText);
        var go = new Button { Name = "CodeGotoLine", Content = EditorLocalization.Get("CodeGotoLine"), Margin = new Thickness(4, 0) };
        go.Click += (_, _) => GoToSourcePosition();
        row.Children.Add(go); row.Children.Add(_gotoResult);
        var replace = new Button { Name = "CodeReplaceOpen", Content = EditorLocalization.Get("CodeReplaceTitle"), Margin = new Thickness(4, 0) };
        replace.Click += async (_, _) => await ReplaceSourceAsync(); row.Children.Add(replace);
        var projectFind = new Button { Name = "CodeProjectSearchOpen", Content = EditorLocalization.Get("CodeProjectSearchTitle"), Margin = new Thickness(4, 0) };
        projectFind.Click += async (_, _) => await SearchProjectAsync(); row.Children.Add(projectFind);
        row.Children.Add(CreateLineEditMenu());
        row.Children.Add(CreateDraftReviewButton());
        _gotoText.TextChanged += (_, _) => _gotoResult.Text = "";
        _findText.TextChanged += (_, _) => _findResult.Text = "";
        _findCase.IsCheckedChanged += (_, _) => _findResult.Text = "";
        _source.TextChanged += (_, _) => { _findResult.Text = ""; _gotoResult.Text = ""; };
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.F && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) _ = SearchProjectAsync();
                else { _findText.Focus(); _findText.SelectAll(); }
                e.Handled = true;
            }
            else if (e.Key == Key.H && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                _ = ReplaceSourceAsync(); e.Handled = true;
            }
            else if (e.Key == Key.G && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                _gotoText.Focus(); _gotoText.SelectAll(); e.Handled = true;
            }
            else if (e.Key == Key.Enter && _gotoText.IsFocused)
            {
                GoToSourcePosition(); e.Handled = true;
            }
            else if (e.Key == Key.F3 || (e.Key == Key.Enter && _findText.IsFocused))
            {
                FindInSource(!e.KeyModifiers.HasFlag(KeyModifiers.Shift)); e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        return row;
    }

    private bool _replaceOpen;

    /// <summary>Use an exact reviewed snapshot, never a changed active source or disk file.</summary>
    private async Task ReplaceSourceAsync()
    {
        if (_path is not string path || _replaceOpen) return;
        string original = CurrentText;
        _replaceOpen = true;
        try
        {
            var dialog = new CSharpSourceReplaceWindow(Path.GetFileName(path), original, _findText.Text ?? "", _findCase.IsChecked == true);
            var reviewed = await dialog.ShowDialog<CSharpSourceReplacement?>(this);
            if (reviewed is null || _path != path || CurrentText != original) return;
            var confirmed = CSharpSourceReplace.Prepare(original, reviewed.Query, reviewed.Replacement, reviewed.MatchCase);
            if (confirmed is null || confirmed != reviewed || confirmed.Count == 0 || confirmed.Preview == original) return;
            _source.Focus();
            _source.SelectAll();
            _source.SelectedText = confirmed.Preview;
            _findResult.Text = EditorLocalization.Format("CodeReplaceApplied", confirmed.Count);
        }
        finally { _replaceOpen = false; }
    }

    /// <summary>Navigate to a physical one-based UTF-16 position in the visible draft; never interprets #line.</summary>
    private void GoToSourcePosition()
    {
        if (_path is null) { _gotoResult.Text = ""; return; }
        string[] fields = (_gotoText.Text ?? "").Trim().Split(':');
        int column = 1;
        if (fields.Length is < 1 or > 2 ||
            !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out int line) ||
            (fields.Length == 2 && !int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out column)) ||
            !CSharpDiagnosticNavigation.TryGetOffset(CurrentText, line, column, out int offset))
        { _gotoResult.Text = EditorLocalization.Get("CodeGotoInvalid"); return; }
        _source.Focus();
        _source.CaretIndex = _source.SelectionStart = _source.SelectionEnd = offset;
        _findResult.Text = "";
        _gotoResult.Text = string.Format(CultureInfo.CurrentCulture, EditorLocalization.Get("CodeGotoAt"), line, column);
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
        _gotoResult.Text = "";
        _source.Focus();
        _source.CaretIndex = index + query.Length;
        _source.SelectionStart = index;
        _source.SelectionEnd = index + query.Length;
        _findResult.Text = EditorLocalization.Get(wrapped ? "CodeFindWrapped" : "CodeFindFound");
    }
}
