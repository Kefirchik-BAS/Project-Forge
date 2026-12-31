using Avalonia.Controls;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private (Guid NodeId,GraphDocument Revision,string Path)? _readySoundSelection;

    /// <summary>Retain an unapplied imported choice only while this exact node and graph revision remain selected.</summary>
    private void ValidateReadySoundSelection()
    {
        if(_readySoundSelection is {} pending&&(_selected!=pending.NodeId||_groupNodes.Count>1||
            !ReferenceEquals(_draft.Document,pending.Revision)))_readySoundSelection=null;
    }

    private string ReadySoundInspectorPath(GraphNode node)=>_readySoundSelection is {} pending&&
        pending.NodeId==node.Id&&ReferenceEquals(_draft.Document,pending.Revision)?pending.Path:SceneGraphDraft.ReadValue(node,"asset_path");

    /// <summary>Track only explicit selection of another entry in the same live picker; ignore detached controls.</summary>
    private void TrackReadySoundSelection(Guid nodeId,ComboBox picker)
    {
        picker.SelectionChanged+=(_,_)=>{
            if(_readySoundImportBusy||CurrentReadySoundPicker(nodeId)!=picker||_readySoundSelection is not {} pending||
                pending.NodeId!=nodeId||!ReferenceEquals(_draft.Document,pending.Revision))return;
            if(picker.SelectedItem is KeyOption entry&&entry.Key!=pending.Path&&picker.IsKeyboardFocusWithin)
                _readySoundSelection=(nodeId,pending.Revision,entry.Key);
        };
    }

    /// <summary>Resolve the live picker for exactly the selected node, even after an inspector rebuild.</summary>
    private ComboBox? CurrentReadySoundPicker(Guid nodeId)=>_selected==nodeId
        ?_inspector.Children.OfType<ComboBox>().SingleOrDefault(c=>c.Name=="GraphAudioClipInput"):null;

    /// <summary>Import an explicitly chosen ready clip and update only the still-current inspector draft.</summary>
    private async Task ImportReadyGraphSoundAsync(Guid nodeId,string directory,ComboBox picker,Button button)
    {
        if(_readySoundImportBusy||_selected!=nodeId||!_inspector.Children.Contains(picker))return;
        var revision=_draft.Document;
        _readySoundImportBusy=true;button.IsEnabled=false;
        try
        {
            var selection=await new BuiltInSoundWindow().ShowDialog<BuiltInSoundCatalog.Entry?>(this);
            if(selection is null||!IsVisible||_selected!=nodeId||!ReferenceEquals(_draft.Document,revision)||CurrentReadySoundPicker(nodeId) is null)return;
            var asset=await Task.Run(()=>ProjectAudioAssets.ImportReadyAsync(directory,selection));
            if(!IsVisible)return;
            var row=new KeyOption(asset.RelativePath,Path.GetFileName(asset.RelativePath));
            _audioOptions=(_audioOptions??[]).Where(option=>option.Key!=row.Key).Append(row)
                .OrderBy(option=>option.Key,StringComparer.OrdinalIgnoreCase).ToArray();
            if(ReferenceEquals(_draft.Document,revision)&&CurrentReadySoundPicker(nodeId) is {} currentPicker)
            {
                _readySoundSelection=(nodeId,revision,row.Key);
                currentPicker.ItemsSource=_audioOptions;
                currentPicker.SelectedIndex=Array.FindIndex(_audioOptions,option=>option.Key==row.Key);
                // A modal-close layout pass may rebuild the inspector or reset its item source.
                // Reconcile on the same document/selection, before re-enabling the import button.
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(()=>{
                    if(!IsVisible||_readySoundSelection is not {} pending||pending.NodeId!=nodeId||
                        !ReferenceEquals(_draft.Document,revision)||CurrentReadySoundPicker(nodeId) is not {} live)return;
                    if(live.SelectedItem is not KeyOption selected||selected.Key!=pending.Path)
                        live.SelectedIndex=Array.FindIndex(_audioOptions??[],option=>option.Key==pending.Path);
                },Avalonia.Threading.DispatcherPriority.Loaded);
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
