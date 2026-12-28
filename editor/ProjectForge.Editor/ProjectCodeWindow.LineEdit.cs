using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

internal sealed partial class ProjectCodeWindow
{
    /// <summary>Expose three common line operations in one compact menu; operate only on the current draft.</summary>
    private Button CreateLineEditMenu()
    {
        var button = new Button { Name = "CodeLineEditMenu", Content = EditorLocalization.Get("CodeLineEditMenu"), Margin = new Thickness(4, 0) };
        var menu = new MenuFlyout();
        foreach (var (action, label) in new[] { (CSharpSourceLineEdit.Action.ToggleComment, "CodeLineComment"), (CSharpSourceLineEdit.Action.Indent, "CodeLineIndent"), (CSharpSourceLineEdit.Action.Outdent, "CodeLineOutdent") })
        {
            var item = new MenuItem { Name = label, Header = EditorLocalization.Get(label) };
            item.Click += (_, _) => ApplyLineEdit(action); menu.Items.Add(item);
        }
        button.Flyout = menu;
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (!_source.IsFocused || e.Key != Key.Tab || e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Alt)) return;
            bool outdent = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            if (!outdent && _source.SelectionStart == _source.SelectionEnd) return;
            ApplyLineEdit(outdent ? CSharpSourceLineEdit.Action.Outdent : CSharpSourceLineEdit.Action.Indent);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        return button;
    }

    /// <summary>Apply a verified range through the native text editor's single undoable replacement.</summary>
    private void ApplyLineEdit(CSharpSourceLineEdit.Action action)
    {
        if (_path is null) return;
        if (CSharpSourceLineEdit.Prepare(CurrentText, _source.SelectionStart, _source.SelectionEnd, action) is not { } edit)
        { _findResult.Text = EditorLocalization.Get("CodeLineNoChange"); return; }
        _source.Focus(); _source.SelectionStart = edit.Start; _source.SelectionEnd = edit.Start + edit.Length;
        _source.SelectedText = edit.Replacement;
        _source.CaretIndex = edit.SelectionEnd; _source.SelectionStart = edit.SelectionStart; _source.SelectionEnd = edit.SelectionEnd;
    }
}
