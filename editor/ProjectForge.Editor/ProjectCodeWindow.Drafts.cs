using Avalonia;
using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class ProjectCodeWindow
{
    private bool _draftReviewOpen;

    /// <summary>Collect only private acquired originals and currently pending text, without reading or writing files.</summary>
    private CSharpDraftReview[] ReviewDrafts()
    {
        var result = _drafts.Select(x => new CSharpDraftReview(Path.GetFileName(x.Key), x.Value.Original, x.Value.Text, false)).ToList();
        if (IsDirty && _path is not null) result.Add(new(Path.GetFileName(_path), _original ?? "", CurrentText, true));
        return result.OrderByDescending(x => x.Active).ThenBy(x => x.Name, StringComparer.Ordinal).ToArray();
    }

    private Button CreateDraftReviewButton()
    {
        var button = new Button { Name = "CodeDraftReviewOpen", Content = EditorLocalization.Get("CodeDraftsTitle"), Margin = new Thickness(4, 0) };
        button.Click += async (_, _) => await ReviewDraftsAsync(); return button;
    }

    /// <summary>Resume only an exact reviewed unsaved buffer; existing disk-conflict protection stays active.</summary>
    private async Task ReviewDraftsAsync()
    {
        if (_draftReviewOpen) return;
        _draftReviewOpen = true;
        try
        {
            var dialog = new CSharpDraftsWindow(ReviewDrafts());
            var reviewed = await dialog.ShowDialog<CSharpDraftReview?>(this);
            if (reviewed is null || !FileName().IsMatch(reviewed.Name)) return;
            var current = ReviewDrafts().SingleOrDefault(x => x.Name == reviewed.Name);
            if (current != reviewed) { _findResult.Text = EditorLocalization.Get("CodeDraftStale"); return; }
            if (reviewed.Active) { _source.Focus(); return; }
            var previous = _files.SelectedItem; var priorFiles = _files.Items.OfType<string>().ToArray();
            bool added = !priorFiles.Contains(reviewed.Name, StringComparer.Ordinal);
            if (added) _files.ItemsSource = priorFiles.Append(reviewed.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            _files.SelectedItem = reviewed.Name;
            if (!OpenSelected(reviewed.Text))
            {
                if (added) _files.ItemsSource = priorFiles;
                _files.SelectedItem = previous; _findResult.Text = EditorLocalization.Get("CodeDraftStale"); return;
            }
            _source.Focus();
        }
        finally { _draftReviewOpen = false; }
    }
}
