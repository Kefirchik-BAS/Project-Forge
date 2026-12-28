using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _lockedPortalEditButton;

    /// <summary>Expose existing generated explicit key/HUD portals without replacing authored nodes.</summary>
    private void AddLockedPortalEditButton(WrapPanel toolbar)
    {
        _lockedPortalEditButton=MakeButton("ScriptLockedPortalEditButton",OpenLockedPortalEdit);
        _lockedPortalEditButton.Name="GraphLockedPortalEditButton";
        ToolTip.SetTip(_lockedPortalEditButton,T("ScriptLockedPortalEditHelp"));toolbar.Children.Add(_lockedPortalEditButton);
    }

    private void RefreshLockedPortalEditButton()
    {
        if(_lockedPortalEditButton is not null)_lockedPortalEditButton.IsVisible=_draft.LockedPortalEdits(_scene).Length>0;
    }

    /// <summary>Check exact current graph and destination source revisions after modal selection.</summary>
    private async void OpenLockedPortalEdit()
    {
        if(_saving)return;
        var shapes=_draft.LockedPortalEdits(_scene);
        var shape=_selected is Guid id?shapes.SingleOrDefault(s=>s.Nodes.Contains(id)):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("ScriptLockedPortalEditChoose");return;}
        try
        {
            var destinations=_targets.Select(PortalRepairWindow.Destination.FromScene).ToArray();
            var result=await new LockedPortalEditWindow(shape,_scene.Entities.Single(e=>e.Id==shape.Trigger),destinations).ShowDialog<LockedPortalSettings?>(this);
            if(result is null||!IsVisible||_saving)return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var source=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            var catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
            if(!IsVisible||_saving||!ReferenceEquals(shape.Source,_draft.Document)||source?.Digest!=_digest||
                catalog.FirstOrDefault(l=>l.SceneId==result.Destination&&l.SceneId!=_scene.SceneId) is not {} latest||
                _targets.FirstOrDefault(l=>l.SceneId==result.Destination) is not {} original||
                latest.SourceRevision!=original.SourceRevision||!destinations.Contains(PortalRepairWindow.Destination.FromScene(latest)))
            {_status.Text=T("ScriptLockedPortalEditUnsupported");return;}
            TryEdit(()=>{if(!_draft.ApplyLockedPortalEdit(_scene,shape,result))return;_armed=null;Refresh();_status.Text=T("ScriptLockedPortalEditApplied");});
        }
        catch(Exception error){_status.Text=error.Message;}
    }
}
