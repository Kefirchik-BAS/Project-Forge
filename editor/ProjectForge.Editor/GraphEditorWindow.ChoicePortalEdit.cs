using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _choicePortalEditButton;

    /// <summary>Offer exact route reconfiguration only for recognized existing two-choice portals.</summary>
    private void AddChoicePortalEditButton(WrapPanel toolbar)
    {
        _choicePortalEditButton=MakeButton("ScriptChoicePortalEditButton",OpenChoicePortalEdit);
        _choicePortalEditButton.Name="GraphChoicePortalEditButton";
        ToolTip.SetTip(_choicePortalEditButton,T("ScriptChoicePortalEditHint"));toolbar.Children.Add(_choicePortalEditButton);
    }

    private void RefreshChoicePortalEditButton()
    {
        if(_choicePortalEditButton is not null)_choicePortalEditButton.IsVisible=_draft.ChoicePortalEdits(_scene).Length>0;
    }

    /// <summary>Revalidate both chosen scene identities and the acquired authoring sources after the modal.</summary>
    private async void OpenChoicePortalEdit()
    {
        if(_saving)return;
        var shapes=_draft.ChoicePortalEdits(_scene);
        var shape=_selected is Guid id?shapes.SingleOrDefault(s=>s.Nodes.Contains(id)):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("ScriptChoicePortalEditChoose");return;}
        var entity=_scene.Entities.SingleOrDefault(e=>e.Id==shape.Trigger);
        if(entity is null)return;
        try
        {
            var destinations=_targets.Select(PortalRepairWindow.Destination.FromScene).ToArray();
            var result=await new ChoicePortalEditWindow(shape,entity,destinations).ShowDialog<ChoicePortalSettings?>(this);
            if(result is null||!IsVisible||_saving)return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var source=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            var fresh=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
            if(!IsVisible||_saving||!ReferenceEquals(shape.Source,_draft.Document)||source?.Digest!=_digest||
                new[]{result.FirstScene,result.SecondScene}.Any(target=>
                    fresh.FirstOrDefault(level=>level.SceneId==target&&level.SceneId!=_scene.SceneId) is not {} latest||
                    _targets.FirstOrDefault(level=>level.SceneId==target) is not {} original||
                    latest.SourceRevision!=original.SourceRevision||!destinations.Contains(PortalRepairWindow.Destination.FromScene(latest))))
            {_status.Text=T("ScriptChoicePortalEditUnsupported");return;}
            TryEdit(()=>{if(!_draft.ApplyChoicePortalEdit(_scene,shape,result))return;_armed=null;Refresh();_status.Text=T("ScriptChoicePortalEditApplied");});
        }
        catch(Exception error){_status.Text=error.Message;}
    }
}
