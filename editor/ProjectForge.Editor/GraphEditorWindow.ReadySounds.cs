using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Import an explicitly chosen ready clip and update only the still-current inspector draft.</summary>
    private async Task ImportReadyGraphSoundAsync(Guid nodeId,string directory,ComboBox picker,Button button)
    {
        if(_readySoundImportBusy||_selected!=nodeId||!_inspector.Children.Contains(picker))return;
        _readySoundImportBusy=true;button.IsEnabled=false;
        try
        {
            var selection=await new BuiltInSoundWindow().ShowDialog<BuiltInSoundCatalog.Entry?>(this);
            if(selection is null||!IsVisible||_selected!=nodeId||!_inspector.Children.Contains(picker))return;
            var asset=await Task.Run(()=>ProjectAudioAssets.ImportReadyAsync(directory,selection));
            if(!IsVisible)return;
            var row=new KeyOption(asset.RelativePath,Path.GetFileName(asset.RelativePath));
            _audioOptions=(_audioOptions??[]).Where(option=>option.Key!=row.Key).Append(row)
                .OrderBy(option=>option.Key,StringComparer.OrdinalIgnoreCase).ToArray();
            if(_selected==nodeId&&_inspector.Children.Contains(picker))
            {
                picker.ItemsSource=_audioOptions;picker.SelectedItem=row;
                _status.Text=T("ReadySoundGraphImported");
            }
        }
        catch(Exception error)
        {
            if(IsVisible)_status.Text=error.Message;
        }
        finally
        {
            _readySoundImportBusy=false;
            // Another inspector may have been built while the file import was in flight.
            if(IsVisible)
                foreach(var current in _inspector.Children.OfType<Button>().Where(b=>b.Name=="GraphReadySound"))current.IsEnabled=true;
        }
    }
}
