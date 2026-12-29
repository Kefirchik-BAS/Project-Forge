namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private bool _readingSharedKeys;

    /// <summary>Inspect the current draft and saved project scenes, then reveal only an exact current graph node.</summary>
    private async Task ShowSharedKeyUsagesAsync()
    {
        if(_readingSharedKeys||_saving||_closePromptPending)return;
        _readingSharedKeys=true;
        var snapshot=_draft.Document;
        try
        {
            var report=await ProjectService.ReadProjectSharedKeysAsync(_project,_scene,snapshot,_targets.Append(_scene).ToArray());
            if(!IsVisible||_closePromptPending||!ReferenceEquals(snapshot,_draft.Document))return;
            var target=await new ProjectSharedKeysWindow(report,"",_scene.SceneId).ShowDialog<Guid?>(this);
            if(target is Guid id&&ReferenceEquals(snapshot,_draft.Document)&&_draft.Find(id) is not null&&_cards.ContainsKey(id))
            {
                _armed=null;FocusNode(id);ShowGraphSidebar(GraphSidebarSection.Properties);
            }
        }
        catch(Exception error){_status.Text=error.Message;}
        finally{_readingSharedKeys=false;}
    }
}
