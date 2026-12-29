namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private bool _readingSharedKeys;

    /// <summary>Inspect the current draft and saved project scenes, then reveal an exact graph node without changing drafts.</summary>
    private async Task ShowSharedKeyUsagesAsync()
    {
        if(_readingSharedKeys||_saving||_closePromptPending)return;
        _readingSharedKeys=true;
        var snapshot=_draft.Document;
        try
        {
            var report=await ProjectService.ReadProjectSharedKeysAsync(_project,_scene,snapshot,_targets.Append(_scene).ToArray());
            if(!IsVisible||_closePromptPending||!ReferenceEquals(snapshot,_draft.Document))return;
            var session=_clipboardSession;
            var target=await new ProjectSharedKeysWindow(report,"",_scene.SceneId,session is not null).ShowDialog<ProjectSharedKeyNavigation?>(this);
            if(target is null||!IsVisible||_closePromptPending||_saving||!ReferenceEquals(snapshot,_draft.Document))return;
            if(target.SceneId==_scene.SceneId)
            {
                if(_draft.Find(target.NodeId) is not null&&_cards.ContainsKey(target.NodeId))
                {
                    _armed=null;FocusNode(target.NodeId);ShowGraphSidebar(GraphSidebarSection.Properties);
                }
                return;
            }
            if(session is null||target.SavedGraphDigest is null)return;
            var scene=_targets.SingleOrDefault(s=>s.SceneId==target.SceneId);
            if(scene is null){_status.Text=T("ProjectSharedKeysStaleTarget");return;}
            var fresh=await ProjectService.ReadSceneGraphSourceAsync(_project,scene);
            if(!IsVisible||_closePromptPending||_saving||!ReferenceEquals(snapshot,_draft.Document))return;
            var existing=session.Find(target.SceneId);
            // Never replace another tab's draft or jump to a node from a changed saved source.
            if(fresh is null||fresh.Digest!=target.SavedGraphDigest||
                (existing is not null&&(existing.Source?.Digest!=target.SavedGraphDigest||
                 (existing.Draft is not null&&!ReferenceEquals(existing.Draft.Document,existing.Baseline))))||
                fresh.Document.Nodes.All(n=>n.Id!=target.NodeId))
            {
                _status.Text=T("ProjectSharedKeysStaleTarget");return;
            }
            SwitchTab(session,scene,fresh,target.NodeId);
        }
        catch(Exception error){_status.Text=error.Message;}
        finally{_readingSharedKeys=false;}
    }
}
