using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>A bounded project source editor with a declaration outline. It never executes source files.</summary>
internal sealed partial class ProjectCodeWindow : Window
{
    private readonly string _directory, _projectPath;
    private readonly ComboBox _files = new() { Name = "CodeFiles" };
    private readonly TextBox _source = new() { Name = "CodeSource", AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap,
        FontFamily = SourceFont(), HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch };
    private readonly ListBox _outline = new();
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _name = new() { PlaceholderText = EditorLocalization.Get("CodeFileName"), MaxLength = 64 };
    private string? _path, _original;
    private bool _loading;
    private sealed record Buffer(string Original, string Text, int Caret);
    private readonly Dictionary<string, Buffer> _drafts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _positions = new(StringComparer.Ordinal);

    /// <summary>Keep the active filename distinct from the pending selection in the file list.</summary>
    private void UpdateCaption()
    {
        Title = EditorLocalization.Get("CodeTitle") + (_path is null ? "" : " · " + Path.GetFileName(_path)) +
            (_source.Text != _original && _path is not null ? " *" : "") +
            (_drafts.Count == 0 ? "" : "  ·  " + EditorLocalization.Get("CodeBuffers") + " " + _drafts.Count);
    }

    /// <summary>Cycle through project scripts without executing or saving them.</summary>
    private void Cycle(int direction)
    {
        if (_files.ItemCount == 0) return;
        int index = _files.Items.OfType<string>().ToList().IndexOf(Path.GetFileName(_path) ?? "");
        _files.SelectedIndex = index < 0 ? 0 : (index + direction + _files.ItemCount) % _files.ItemCount;
        OpenSelected();
    }
    private sealed record Declaration(string Name, int Offset, int Line)
    {
        public override string ToString() => Line + " · " + Name;
    }

    /// <summary>Choose an installed monospace face, falling back to the editor default if unavailable.</summary>
    private static FontFamily SourceFont()
    {
        var preferred = OperatingSystem.IsWindows() ? "Consolas" : OperatingSystem.IsMacOS() ? "Menlo" : "DejaVu Sans Mono";
        var font = new FontFamily(preferred);
        return FontManager.Current.TryGetGlyphTypeface(new Typeface(font), out _) ? font : FontFamily.Default;
    }

    /// <summary>Recognize common C# type and method declarations for navigation.</summary>
    [GeneratedRegex(@"(?m)^\s*(?:(?:public|private|internal|protected|static|sealed|abstract|partial|async|override|virtual|readonly)\s+)*(?:(?:class|struct|interface|enum|record)\s+(?<name>[A-Za-z_][\w]*)|(?:[\w.<>,?\[\]]+)\s+(?<name>[A-Za-z_][\w]*)\s*\()", RegexOptions.CultureInvariant)]
    private static partial Regex Declarations();
    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]{0,62}\.cs$", RegexOptions.CultureInvariant)]
    private static partial Regex FileName();

    /// <summary>Open only top-level C# files under the project's Scripts directory.</summary>
    internal ProjectCodeWindow(ForgeProjectManifest project, string? selectedFile = null, string? expectedText = null,
        bool bindingNavigation = false, string? listNotice = null, CSharpExportDiagnosticTarget? exportLocation = null)
    {
        _projectPath = Path.GetFullPath(project.ProjectFilePath);
        _directory = Path.Combine(Path.GetDirectoryName(_projectPath)!, "Scripts");
        Title = EditorLocalization.Get("CodeTitle"); Width = 900; Height = 620; MinWidth = 610; MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new Grid { Margin = new Thickness(12), RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto"), RowSpacing = 10 };
        var bar = new WrapPanel { Orientation = Orientation.Horizontal };
        _files.Width = 210; bar.Children.Add(_files); bar.Children.Add(_name);
        Button Button(string key, Action action)
        {
            var b = new Button { Content = EditorLocalization.Get(key), Margin = new Thickness(4, 0) };
            b.Click += (_, _) => action(); return b;
        }
        bar.Children.Add(Button("CodeOpen", OpenSelected));
        bar.Children.Add(Button("CodeNextFile", () => Cycle(1)));
        bar.Children.Add(Button("CodeNew", CreateFile));
        bar.Children.Add(Button("ButtonSave", Save));
        AddCheckControls(bar);
        bar.Children.Add(Button("CodeDiscard", () =>
        {
            if (_path is null) return;
            _loading = true; _source.Text = _original; _loading = false;
            RefreshOutline(); _status.Text = EditorLocalization.Get("CodeDiscarded");
        }));
        root.Children.Add(bar);
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("205,*"), ColumnSpacing = 10 };
        var nav = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 6 };
        nav.Children.Add(new TextBlock { Text = EditorLocalization.Get("CodeOutline"), FontWeight = FontWeight.SemiBold });
        Grid.SetRow(_outline, 1); nav.Children.Add(_outline); body.Children.Add(nav);
        Grid.SetColumn(_source, 1); body.Children.Add(_source); Grid.SetRow(body, 1); root.Children.Add(body);
        Grid.SetRow(_status, 2); root.Children.Add(_status);
        var diagnosticPanel = CreateDiagnosticPanel();
        Grid.SetRow(diagnosticPanel, 3); root.Children.Add(diagnosticPanel); Content = root;
        _source.TextChanged += (_, _) =>
        {
            if (_loading) return;
            RefreshOutline(); UpdateCaption();
            if (_source.Text != _original) _status.Text = EditorLocalization.Get("CodeDirty");
            else if (_status.Text == EditorLocalization.Get("CodeDirty")) _status.Text = Path.GetFileName(_path);
            NotifySourceCheckChanged();
        };
        _outline.SelectionChanged += (_, _) =>
        {
            if (_outline.SelectedItem is not Declaration d) return;
            _source.CaretIndex = Math.Min(d.Offset, _source.Text?.Length ?? 0); _source.Focus();
        };
        KeyDown += (_, e) => { if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Control)) { Save(); e.Handled = true; } };
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Tab || !e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
            Cycle(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1);
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Closing += (_, e) =>
        {
            if (_path is not null && _source.Text != _original)
            { e.Cancel = true; _status.Text = EditorLocalization.Get("CodeSaveBeforeClose"); }
            else if (_drafts.Count > 0)
            {
                e.Cancel = true;
                var file = Path.GetFileName(_drafts.Keys.First());
                if (!_files.Items.OfType<string>().Contains(file))
                    _files.ItemsSource = _files.Items.OfType<string>().Append(file).ToArray();
                _files.SelectedItem = file;
                OpenSelected();
                _status.Text = EditorLocalization.Get("CodeSaveBeforeClose") + " · " + file;
            }
        };
        Closed += (_, _) => _sourceCheckCancellation?.Cancel();
        RefreshFiles();
        if (exportLocation is not null)
        {
            _files.SelectedIndex = -1;
            OpenExportLocation(project, exportLocation);
        }
        else if (listNotice is not null)
        {
            // The caller has intentionally not selected a source file. Do not select or open one.
            _files.SelectedIndex = -1;
            _status.Text = EditorLocalization.Get(listNotice);
        }
        else if (bindingNavigation)
        {
            _files.SelectedIndex = -1;
            if (selectedFile is not null && expectedText is not null && _files.Items.OfType<string>().Contains(selectedFile, StringComparer.Ordinal))
            {
                _files.SelectedItem = selectedFile;
                if (OpenSelected(expectedText)) return;
                _files.SelectedIndex = -1;
            }
            _status.Text = EditorLocalization.Get("BoundSourceListFallback");
        }
        else if (selectedFile is not null && _files.Items.OfType<string>().Contains(selectedFile, StringComparer.Ordinal))
        {
            _files.SelectedItem = selectedFile;
            OpenSelected();
        }
    }

    /// <summary>Navigate only to an explicitly chosen compiler position in the exact saved snapshot.
    /// This is a new, empty code window; on any mismatch leave every file unselected and unmodified.</summary>
    private void OpenExportLocation(ForgeProjectManifest project, CSharpExportDiagnosticTarget location)
    {
        bool opened = false;
        try
        {
            CSharpSourceSnapshot[] sources = ProjectService.ReadSavedCSharpSources(project);
            if (!CSharpSourceCheck.ValidSources(sources) || ProjectService.CSharpSourceDigest(sources) != location.SourceDigest ||
                CSharpDiagnosticNavigation.HasLineMapping(sources.Select(source => source.Text)) ||
                !FileName().IsMatch(location.FileName) || !_files.Items.OfType<string>().Contains(location.FileName, StringComparer.Ordinal))
                return;
            var target = sources.SingleOrDefault(source => source.Name == location.FileName);
            if (target is null || !CSharpDiagnosticNavigation.TryGetOffset(target.Text, location.Line, location.Column, out int offset) ||
                offset != location.Offset) return;
            _files.SelectedItem = location.FileName;
            if (!OpenSelected(target.Text) || !string.Equals(_source.Text, target.Text, StringComparison.Ordinal)) return;
            // Revalidate the entire saved snapshot after the exact file open, not only the target file.
            // Another source could have been added or changed since the first read.
            if (ProjectService.CSharpSourceDigest(ProjectService.ReadSavedCSharpSources(project)) != location.SourceDigest) return;
            _source.SelectionStart = _source.SelectionEnd = offset;
            _source.CaretIndex = offset;
            _status.Text = EditorLocalization.Format("CodeDiagnosticAt", location.FileName, location.Line, location.Column);
            opened = true;
            Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (IsVisible && _path is not null && Path.GetFileName(_path) == location.FileName &&
                    _source.Text == target.Text && _source.CaretIndex == offset) _source.Focus();
            }, Avalonia.Threading.DispatcherPriority.Loaded);
        }
        catch (Exception error) when (CSharpExportDiagnostics.InputError(error) || error is DecoderFallbackException)
        { }
        finally
        {
            if (!opened)
            {
                // Any buffer acquired before an intervening stale check is private and untouched.
                _loading = true; _path = _original = null; _files.SelectedIndex = -1;
                _source.IsUndoEnabled = false; _source.Text = ""; _source.IsUndoEnabled = true;
                // Deferred TextChanged must see an empty unchanged buffer, not mark the list dirty.
                _original = _source.Text;
                _source.CaretIndex = _source.SelectionStart = _source.SelectionEnd = 0;
                RefreshOutline(); UpdateCaption(); _loading = false;
                _status.Text = EditorLocalization.Get("BoundExportLocationStale");
            }
        }
    }

    /// <summary>Reject linked directories and files so editing stays inside the project.</summary>
    private bool SafePath(string path)
    {
        if (!SafeDirectory()) return false;
        return Path.GetDirectoryName(Path.GetFullPath(path)) == Path.GetFullPath(_directory) &&
            (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0);
    }

    /// <summary>Do not enumerate or edit a redirected project root or Scripts directory.</summary>
    private bool SafeDirectory()
    {
        string root = Path.GetDirectoryName(_projectPath)!;
        return Directory.Exists(root) && (File.GetAttributes(root) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == FileAttributes.Directory &&
            (!Directory.Exists(_directory) || (File.GetAttributes(_directory) & FileAttributes.ReparsePoint) == 0);
    }

    /// <summary>Refresh the file selector without traversing subdirectories.</summary>
    private void RefreshFiles()
    {
        try
        {
            if (!SafeDirectory()) throw new IOException("Scripts");
            _files.ItemsSource = Directory.Exists(_directory) ? Directory.GetFiles(_directory, "*.cs").Where(SafePath)
                .Select(p => Path.GetFileName(p)).Where(n => n is not null && FileName().IsMatch(n)).OrderBy(n => n).ToArray() : Array.Empty<string>();
            _files.SelectedIndex = 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _status.Text = e.Message; }
    }

    /// <summary>Stage up to 16 inactive drafts and retain their original contents for conflict detection.</summary>
    private void OpenSelected() => OpenSelected(null);

    /// <summary>Switch buffers, optionally rejecting a disk change before modifying the current selection.</summary>
    private bool OpenSelected(string? expectedText)
    {
        if (_files.SelectedItem is not string name || !FileName().IsMatch(name)) return false;
        try
        {
            string path = Path.Combine(_directory, name);
            if (_path == path && _source.Text != _original)
                return expectedText is null || string.Equals(_source.Text, expectedText, StringComparison.Ordinal);
            if (!_drafts.TryGetValue(path, out var next))
            {
                if (!SafePath(path) || new FileInfo(path).Length > 262144) throw new IOException(name);
                var disk = File.ReadAllText(path);
                next = new Buffer(disk, disk, _positions.GetValueOrDefault(path));
            }
            if (expectedText is not null && !string.Equals(next.Text, expectedText, StringComparison.Ordinal))
            {
                _checkMarkedStale = true; RefreshDiagnosticStatus(); return false;
            }
            if (_path is { } current)
            {
                _positions[current] = _source.CaretIndex;
                if (_source.Text != _original)
                {
                    if ((_drafts.Count >= 16 && !_drafts.ContainsKey(path)) ||
                        Encoding.UTF8.GetByteCount(_source.Text ?? "") > 262144)
                    { _status.Text = EditorLocalization.Get("CodeSaveBeforeSwitch"); return false; }
                    _drafts[current] = new Buffer(_original ?? "", _source.Text ?? "", _source.CaretIndex);
                }
            }
            _drafts.Remove(path);
            _loading = true;
            _path = path; _original = next.Original;
            _source.IsUndoEnabled = false;
            _source.Text = next.Text;
            _source.IsUndoEnabled = true;
            _source.SelectionStart = _source.SelectionEnd = 0;
            _source.CaretIndex = Math.Min(next.Caret, next.Text.Length);
            RefreshOutline(); UpdateCaption(); _status.Text = name;
            NotifySourceCheckChanged();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (expectedText is not null) { _checkMarkedStale = true; RefreshDiagnosticStatus(); }
            _status.Text = e.Message; return false;
        }
        finally { _loading = false; }
    }

    /// <summary>Create an editable C# source file with an exclusive write.</summary>
    private void CreateFile()
    {
        if (_path is not null && _source.Text != _original) { _status.Text = EditorLocalization.Get("CodeSaveBeforeSwitch"); return; }
        string name = (_name.Text ?? "").Trim();
        if (!name.EndsWith(".cs", StringComparison.Ordinal)) name += ".cs";
        if (!FileName().IsMatch(name)) { _status.Text = EditorLocalization.Get("CodeFileName"); return; }
        try
        {
            string path = Path.Combine(_directory, name);
            if (!SafePath(path)) throw new IOException(name);
            Directory.CreateDirectory(_directory);
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                writer.Write("// Project Forge · C#\nusing ProjectForge.GameSdk;\n\nnamespace Game;\n\npublic sealed class @" + Path.GetFileNameWithoutExtension(name) + " : GameBehaviour\n{\n    protected override void OnStart()\n    {\n    }\n}\n");
            RefreshFiles(); _files.SelectedItem = name; OpenSelected(); NotifySourceCheckChanged();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _status.Text = e.Message; }
    }

    /// <summary>Reject external changes and replace the saved file atomically.</summary>
    private void Save()
    {
        if (_path is null) return;
        string text = _source.Text ?? "";
        if (Encoding.UTF8.GetByteCount(text) > 262144) { _status.Text = EditorLocalization.Get("CodeTooLarge"); return; }
        string temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (!SafePath(_path) || !File.Exists(_path) || File.ReadAllText(_path) != _original)
            { _status.Text = EditorLocalization.Get("CodeChanged"); return; }
            File.WriteAllText(temporary, text, new UTF8Encoding(false)); File.Move(temporary, _path, true);
            _original = text; UpdateCaption(); _status.Text = EditorLocalization.Get("CodeSaved"); NotifySourceCheckChanged();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _status.Text = e.Message; }
        finally { File.Delete(temporary); }
    }

    /// <summary>Rebuild the outline from the current buffer without compiling it.</summary>
    private void RefreshOutline()
    {
        string text = _source.Text ?? "";
        if (text.Length > 262144) { _outline.ItemsSource = null; return; }
        _outline.ItemsSource = Declarations().Matches(text).Select(m =>
        {
            var name = m.Groups["name"];
            return new Declaration(name.Value, name.Index, 1 + text.AsSpan(0, name.Index).Count('\n'));
        }).Take(1000).ToArray();
    }
}

public partial class MainWindow
{
    /// <summary>Open the source editor for the active project.</summary>
    private async void OnCodeEditorClick(object? sender, Avalonia.Interactivity.RoutedEventArgs args)
    {
        if (_currentProject is { } project) await new ProjectCodeWindow(project).ShowDialog(this);
    }
}
