using System.Text;

namespace ProjectForge.Editor;

internal sealed partial class ProjectCodeWindow
{
    private bool _projectSearchOpen;

    /// <summary>Collect only ordinary top-level scripts; live/inactive drafts override saved text without writing them.</summary>
    private CSharpSourceSnapshot[]? AcquireSearchSources()
    {
        try
        {
            if (!SafeDirectory()) return null;
            var paths = new HashSet<string>(StringComparer.Ordinal);
            if (Directory.Exists(_directory))
                foreach (string path in Directory.EnumerateFiles(_directory, "*.cs"))
                {
                    if (!FileName().IsMatch(Path.GetFileName(path))) continue;
                    if (!SafePath(path) || paths.Count >= CSharpSourceCheck.MaxSources) return null;
                    paths.Add(path);
                }
            if (_path is not null) paths.Add(_path);
            foreach (string path in _drafts.Keys) paths.Add(path);
            if (paths.Count > CSharpSourceCheck.MaxSources) return null;
            var sources = new List<CSharpSourceSnapshot>(); int total = 0;
            foreach (string path in paths)
            {
                if (!SafePath(path)) return null;
                string content = path == _path ? CurrentText : _drafts.TryGetValue(path, out var draft) ? draft.Text : ReadBuffer(path).Text;
                int bytes = StrictUtf8.GetByteCount(content);
                if (bytes > SourceByteLimit || (total += bytes) > CSharpSourceCheck.MaxTotalBytes) return null;
                sources.Add(new(Path.GetFileName(path), content));
            }
            return sources.Count == 0 || CSharpSourceCheck.ValidSources(sources) ? sources.ToArray() : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or DecoderFallbackException or EncoderFallbackException)
        { return null; }
    }

    /// <summary>Jump to an explicitly selected exact snapshot; reject changed text before switching the active draft.</summary>
    private async Task SearchProjectAsync()
    {
        if (_projectSearchOpen) return;
        _projectSearchOpen = true;
        try
        {
            var dialog = new CSharpProjectSearchWindow(AcquireSearchSources, _findText.Text ?? "", _findCase.IsChecked == true);
            var match = await dialog.ShowDialog<CSharpProjectMatch?>(this);
            if (match is null) return;
            string name = match.Source.Name;
            if (!FileName().IsMatch(name)) return;
            string path = Path.Combine(_directory, name);
            if (_path == path)
            {
                if (CurrentText != match.Source.Text) { _findResult.Text = EditorLocalization.Get("CodeProjectSearchStale"); return; }
            }
            else
            {
                var previous = _files.SelectedItem;
                var priorFiles = _files.Items.OfType<string>().ToArray();
                bool added = !priorFiles.Contains(name, StringComparer.Ordinal);
                if (added) _files.ItemsSource = priorFiles.Append(name).OrderBy(x => x, StringComparer.Ordinal).ToArray();
                _files.SelectedItem = name;
                if (!OpenSelected(match.Source.Text))
                {
                    if (added) _files.ItemsSource = priorFiles;
                    _files.SelectedItem = previous; _findResult.Text = EditorLocalization.Get("CodeProjectSearchStale"); return;
                }
            }
            if (CurrentText != match.Source.Text || match.Offset < 0 || match.Length <= 0 || match.Offset > CurrentText.Length - match.Length)
            { _findResult.Text = EditorLocalization.Get("CodeProjectSearchStale"); return; }
            _source.Focus(); _source.CaretIndex = match.Offset + match.Length;
            _source.SelectionStart = match.Offset; _source.SelectionEnd = match.Offset + match.Length;
            _findResult.Text = EditorLocalization.Format("CodeProjectAt", name, match.Line, match.Column);
        }
        finally { _projectSearchOpen = false; }
    }
}
