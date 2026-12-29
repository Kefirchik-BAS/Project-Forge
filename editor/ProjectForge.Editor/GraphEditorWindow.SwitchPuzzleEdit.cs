using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _switchPuzzleEditButton;

    /// <summary>Offer one linked editor for a recognized existing complete puzzle.</summary>
    private void AddSwitchPuzzleEditButton(WrapPanel toolbar)
    {
        _switchPuzzleEditButton=MakeButton("GraphSwitchPuzzleEditTitle",OpenSwitchPuzzleEdit);
        _switchPuzzleEditButton.Name="GraphSwitchPuzzleEditButton";ToolTip.SetTip(_switchPuzzleEditButton,T("GraphSwitchPuzzleEditHelp"));
        toolbar.Children.Add(_switchPuzzleEditButton);
    }

    private void RefreshSwitchPuzzleEditButton()
    {
        if(_switchPuzzleEditButton is not null)_switchPuzzleEditButton.IsVisible=_draft.SwitchPuzzleEdits(_scene).Length>0;
    }

    private async void OpenSwitchPuzzleEdit()
    {
        if(_saving)return;
        var shapes=_draft.SwitchPuzzleEdits(_scene);var shape=_selected is Guid id?shapes.SingleOrDefault(s=>s.Nodes.Contains(id)):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("GraphSwitchPuzzleEditInvalid");return;}
        try
        {
            var result=await new SwitchPuzzleEditWindow(shape,_scene,_targets).ShowDialog<SwitchPuzzleEditValues?>(this);
            if(result is null||!IsVisible||_saving)return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var fresh=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            if(!IsVisible||_saving||fresh?.Digest!=_digest||!ReferenceEquals(shape.Source,_draft.Document))
            {_status.Text=T("GraphSwitchPuzzleEditInvalid");return;}
            if(shape.Gate.Destination is Guid target)
            {
                var catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
                if(!IsVisible||_saving||!ReferenceEquals(shape.Source,_draft.Document)||catalog.FirstOrDefault(l=>l.SceneId==target) is not {} latest||
                    _targets.FirstOrDefault(l=>l.SceneId==target) is not {} original||latest.SourceRevision!=original.SourceRevision)
                {_status.Text=T("GraphSwitchPuzzleEditInvalid");return;}
            }
            TryEdit(()=>{if(!_draft.ApplySwitchPuzzleEdit(_scene,shape,result))return;_armed=null;Refresh();_status.Text=T("GraphSwitchPuzzleEditApplied");});
        }
        catch(Exception error){_status.Text=error.Message;}
    }
}
