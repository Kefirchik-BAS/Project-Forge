using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _objectiveGateEditButton;

    /// <summary>Expose existing single-counter gate settings when recognized.</summary>
    private void AddObjectiveGateEditButton(WrapPanel toolbar)
    {
        _objectiveGateEditButton=MakeButton("ScriptObjectiveEditButton",OpenObjectiveGateEdit);
        _objectiveGateEditButton.Name="GraphObjectiveGateEditButton";
        ToolTip.SetTip(_objectiveGateEditButton,T("ScriptObjectiveEditHelp"));toolbar.Children.Add(_objectiveGateEditButton);
    }

    private void RefreshObjectiveGateEditButton()
    {
        if(_objectiveGateEditButton is not null)_objectiveGateEditButton.IsVisible=_draft.ObjectiveGateEdits(_scene).Length>0;
    }

    private async void OpenObjectiveGateEdit()
    {
        if(_saving)return;
        var shapes=_draft.ObjectiveGateEdits(_scene);
        var shape=_selected is Guid id?shapes.SingleOrDefault(s=>s.Nodes.Contains(id)):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("ScriptObjectiveEditChoose");return;}
        try
        {
            var result=await new ObjectiveGateEditWindow(shape,_scene,_draft.LinkedObjectiveHuds(_scene,shape),_targets,_draft.LinkedCollectionObjective(_scene,shape)).ShowDialog<ObjectiveGateEditValues?>(this);
            if(result is null||!IsVisible||_saving)return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var fresh=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            if(!IsVisible||_saving||fresh?.Digest!=_digest){_status.Text=T("ScriptObjectiveEditUnsupported");return;}
            TryEdit(()=>{if(!_draft.ApplyObjectiveGateEdit(_scene,shape,result))return;_armed=null;Refresh();_status.Text=T("ScriptObjectiveEditApplied");});
        }
        catch(Exception error){_status.Text=error.Message;}
    }
}
