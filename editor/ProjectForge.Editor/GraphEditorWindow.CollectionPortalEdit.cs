using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _collectionPortalEditButton;

    /// <summary>Expose linked balancing only for the complete, recognized local source and destination.</summary>
    private void AddCollectionPortalEditButton(WrapPanel toolbar)
    {
        _collectionPortalEditButton=MakeButton("ScriptCollectionPortalTitle",OpenCollectionPortalEdit);
        _collectionPortalEditButton.Name="GraphCollectionPortalEditButton";
        ToolTip.SetTip(_collectionPortalEditButton,T("ScriptCollectionPortalHelp"));toolbar.Children.Add(_collectionPortalEditButton);
    }

    private void RefreshCollectionPortalEditButton()
    {
        if(_collectionPortalEditButton is not null)_collectionPortalEditButton.IsVisible=_draft.CollectionPortalEdits(_scene).Length>0;
    }

    private async void OpenCollectionPortalEdit()
    {
        if(_saving)return;
        var shapes=_draft.CollectionPortalEdits(_scene);
        var shape=_selected is Guid id?shapes.SingleOrDefault(s=>s.Portal.Nodes.Contains(id)||s.Pickups.Any(p=>p.Entry==id||p.Award==id||p.Message==id)||s.Mission?.Nodes.Contains(id)==true):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("ScriptLockedPortalEditChoose");return;}
        try
        {
            var values=await new CollectionPortalEditWindow(shape,_scene).ShowDialog<CollectionPortalEditValues?>(this);
            if(values is null||!IsVisible||_saving)return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var fresh=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            var catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
            if(!IsVisible||_saving||fresh?.Digest!=_digest||!ReferenceEquals(shape.Source,_draft.Document)||
                catalog.FirstOrDefault(l=>l.SceneId==shape.Portal.Destination) is not {} latest||
                _targets.FirstOrDefault(l=>l.SceneId==shape.Portal.Destination) is not {} original||latest.SourceRevision!=original.SourceRevision)
            {_status.Text=T("ScriptCollectionPortalInvalid");return;}
            TryEdit(()=>{if(!_draft.ApplyCollectionPortalEdit(_scene,shape,values))return;_armed=null;Refresh();_status.Text=T("ScriptCollectionPortalApplied");});
        }
        catch(Exception error){_status.Text=error.Message;}
    }
}
