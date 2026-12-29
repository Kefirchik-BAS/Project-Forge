using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _timedActivationEditButton;

    /// <summary>Expose existing timer settings only for recognized countdown graphs.</summary>
    private void AddTimedActivationEditButton(WrapPanel toolbar)
    {
        _timedActivationEditButton=MakeButton("ScriptTimedEditButton",OpenTimedActivationEdit);
        _timedActivationEditButton.Name="GraphTimedActivationEditButton";
        ToolTip.SetTip(_timedActivationEditButton,T("ScriptTimedEditHint"));toolbar.Children.Add(_timedActivationEditButton);
    }

    private void RefreshTimedActivationEditButton()
    {
        if(_timedActivationEditButton is not null)_timedActivationEditButton.IsVisible=_draft.TimedActivationEdits(_scene).Length>0;
    }

    /// <summary>Resolve one exact countdown from the selected node, or the only existing countdown.</summary>
    private async void OpenTimedActivationEdit()
    {
        if(_saving)return;
        var shapes=_draft.TimedActivationEdits(_scene);
        var shape=_selected is Guid id?shapes.SingleOrDefault(s=>s.Nodes.Contains(id)):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("ScriptTimedEditChoose");return;}
        var entity=_scene.Entities.SingleOrDefault(e=>e.Id==shape.Trigger);
        if(entity is null)return;
        try
        {
            var result=await new TimedActivationEditWindow(shape,entity,_scene,_draft.LinkedTimedPuzzle(_scene,shape)).ShowDialog<TimedActivationEditValues?>(this);
            if(result is null||!IsVisible||_saving)return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var fresh=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            if(!IsVisible||_saving||fresh?.Digest!=_digest||!ReferenceEquals(shape.Source,_draft.Document)){_status.Text=T("ScriptTimedEditUnsupported");return;}
            if(result.Puzzle is not null&&_draft.LinkedTimedPuzzle(_scene,shape)?.Gate.Destination is Guid target)
            {
                var catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
                if(!IsVisible||_saving||!ReferenceEquals(shape.Source,_draft.Document)||catalog.FirstOrDefault(s=>s.SceneId==target) is not {} latest||
                    _targets.FirstOrDefault(s=>s.SceneId==target) is not {} original||latest.SourceRevision!=original.SourceRevision){_status.Text=T("ScriptTimedEditUnsupported");return;}
            }
            TryEdit(()=>{if(!_draft.ApplyTimedActivationEdit(_scene,shape,result))return;_armed=null;Refresh();_status.Text=T("ScriptTimedEditApplied");});
        }
        catch(Exception error){_status.Text=error.Message;}
    }
}
