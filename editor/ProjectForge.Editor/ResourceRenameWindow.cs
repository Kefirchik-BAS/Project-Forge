using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Explicit inspect/confirm for one unreferenced direct asset; no filesystem writes on open, typing or cancellation.</summary>
internal sealed class ResourceRenameWindow : Window
{
    private readonly ProjectResourceEntry _entry;
    private readonly Func<string, Task<ResourceRenamePreview>> _inspect;
    private readonly Func<string, ResourceRenamePreview, Task<bool>> _apply;
    private readonly TextBox _name = new() { Name = "ResourceRenameName", MaxLength = 100 };
    private readonly SelectableTextBlock _destination=new(){Name="ResourceRenameDestination",TextWrapping=TextWrapping.Wrap};
    private readonly SelectableTextBlock _report = new() { Name = "ResourceRenameReport", TextWrapping = TextWrapping.Wrap };
    private readonly Button _check = new() { Name = "ResourceRenameInspect" };
    private readonly Button _confirm = new() { Name = "ResourceRenameApply", IsEnabled = false };
    private readonly Button _cancel = new() { Name = "ResourceRenameCancel", IsCancel = true };
    private ResourceRenamePreview? _preview;
    private string? _inspected;
    private bool _busy, _closed;
    private readonly bool _copy;
    private static string T(string key) => EditorLocalization.Get(key);

    internal ResourceRenameWindow(ProjectResourceEntry entry, Func<string, Task<ResourceRenamePreview>> inspect,
        Func<string, ResourceRenamePreview, Task<bool>> apply, bool copy = false)
    {
        _entry = entry; _inspect = inspect; _apply = apply; _copy = copy;
        Title = T(copy ? "CopyResourceTitle" : "RenameTitle"); Width=850;Height=520;MinWidth=650;MinHeight=400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var body=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("300,6,*"),RowSpacing=8,ColumnSpacing=5};
        var help=new TextBlock{Text=T(copy?"CopyResourceHelp":"RenameHelp"),TextWrapping=TextWrapping.Wrap};
        var header=StudioAssetCatalog.Surface(help);Grid.SetColumnSpan(header,3);body.Children.Add(header);
        var intro=new StackPanel{Spacing=8,Children={
            new TextBlock{Text=T("ResourceRenameSource"),FontWeight=FontWeight.SemiBold},
            new SelectableTextBlock{Text=entry.RelativePath,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=T("RenameName"),TextWrapping=TextWrapping.Wrap}}};
        var row=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=5};
        _name.Text=Path.GetFileNameWithoutExtension(entry.RelativePath);
        Avalonia.Automation.AutomationProperties.SetName(_name,T("RenameName"));
        row.Children.Add(_name);
        var extension=new TextBlock{Text=Path.GetExtension(entry.RelativePath),VerticalAlignment=VerticalAlignment.Center};
        Grid.SetColumn(extension,1);row.Children.Add(extension);intro.Children.Add(row);
        _check.Content=T(copy?"CopyResourceInspect":"RenameInspect");intro.Children.Add(_check);
        var left=StudioDialog.Section(T("RenameName"),intro);Grid.SetRow(left,1);body.Children.Add(left);
        StudioDialog.Divider(body,1,1,"ResourceRenameDivider");
        var right=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=8};
        right.Children.Add(StudioDialog.Section(T("ResourceRenameDestination"),_destination));
        var scroll=new ScrollViewer{Content=_report};
        var report=StudioDialog.Section(T("ResourceRenameReview"),scroll);Grid.SetRow(report,1);right.Children.Add(report);
        Grid.SetRow(right,1);Grid.SetColumn(right,2);body.Children.Add(right);
        _confirm.Content=T(copy?"CopyResourceApply":"RenameApply");_confirm.Classes.Add("primary");
        _cancel.Content=T("Cancel");
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={_cancel,_confirm}};
        Grid.SetRow(buttons,2);Grid.SetColumnSpan(buttons,3);body.Children.Add(buttons);Content=body;
        _name.TextChanged += (_, _) => { if (_inspected != _name.Text) Invalidate(); };
        _check.Click += async (_, _) => await InspectAsync();
        _confirm.Click += async (_, _) => await ApplyAsync();
        _cancel.Click += (_, _) => Close();
        Closing += (_, args) => { if (_busy) args.Cancel = true; };
        Closed += (_, _) => _closed = true;
        Opened += (_, _) => { _name.Focus(); _name.SelectAll(); };
        Invalidate();
    }

    /// <summary>A late same-text notification cannot discard a completed scan; changed text cannot reuse it.</summary>
    private void Invalidate()
    {
        _preview = null; _inspected = null;
        _confirm.IsEnabled = false;
        var destination=ProjectService.RenameDestination(_entry,_name.Text??"");
        _destination.Text=destination??T("RenameInvalidName");
        _check.IsEnabled=!_busy&&destination is not null;
        _report.Text = T(_check.IsEnabled ? (_copy ? "CopyResourceInspectFirst" : "RenameInspectFirst") : "RenameInvalidName");
    }

    /// <summary>Disable input while reading; update only the preview corresponding to this exact typed name.</summary>
    private async Task InspectAsync()
    {
        string stem = _name.Text ?? "";
        if (_busy || ProjectService.RenameDestination(_entry, stem) is null) return;
        _busy = true; _name.IsEnabled = _check.IsEnabled = _confirm.IsEnabled = _cancel.IsEnabled = false;
        _report.Text = T("ResourceLoading");
        _inspected = stem; _preview = null;
        try
        {
            var preview = await _inspect(stem);
            if (_closed || _name.Text != stem) return;
            _preview = preview;
            _destination.Text=preview.Destination;
            var details = new List<string> { preview.Source + " → " + preview.Destination };
            if (preview.CanRename) details.Add(T(_copy ? "CopyResourceReady" : "RenameNoReferences"));
            else
            {
                if (preview.References.Length > 0) details.Add(T("RenameReferences"));
                details.AddRange(preview.References);
                details.AddRange(preview.Blockers);
            }
            _report.Text = string.Join("\n", details);
        }
        catch (Exception) { _report.Text = T(_copy ? "CopyResourceChanged" : "RenameUnknownScope"); }
        finally
        {
            _busy = false;
            if (!_closed)
            {
                _name.IsEnabled = _cancel.IsEnabled = true;
                if (_name.Text != stem) Invalidate();
                else { _check.IsEnabled = true; _confirm.IsEnabled = _preview?.CanRename == true; }
            }
        }
    }

    /// <summary>Do not allow Enter or a stale click to commit a different name from the preview.</summary>
    private async Task ApplyAsync()
    {
        string stem = _name.Text ?? "";
        if (_busy || _inspected != stem || _preview is not { CanRename: true } preview) return;
        _busy = true; _name.IsEnabled = _check.IsEnabled = _confirm.IsEnabled = _cancel.IsEnabled = false;
        _report.Text = T("ResourceLoading");
        bool applied = false;
        try { applied = await _apply(stem, preview); }
        catch (Exception) { }
        finally { _busy = false; }
        if (applied) { Close(preview.Destination); return; }
        _preview = null; _inspected = stem;
        _name.IsEnabled = _check.IsEnabled = _cancel.IsEnabled = true;
        _report.Text = T(_copy ? "CopyResourceChanged" : "RenameChanged");
    }
}
