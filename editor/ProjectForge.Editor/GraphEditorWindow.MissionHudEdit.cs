using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _missionHudEditButton;

    /// <summary>Expose only a recognized mission HUD function; arbitrary graph modifications are not overwritten.</summary>
    private void AddMissionHudEditButton(WrapPanel toolbar)
    {
        _missionHudEditButton=MakeButton("GraphMissionEditButton",OpenMissionHudEdit);
        _missionHudEditButton.Name="GraphMissionEditButton";
        ToolTip.SetTip(_missionHudEditButton,T("GraphMissionEditHint"));toolbar.Children.Add(_missionHudEditButton);
    }

    private void RefreshMissionHudEditButton()
    {
        if(_missionHudEditButton is not null)_missionHudEditButton.IsVisible=_draft.MissionHudEdits(_scene).Length>0;
    }

    private async void OpenMissionHudEdit()
    {
        if(_saving)return;
        var shapes=_draft.MissionHudEdits(_scene);
        var shape=_selected is Guid id?shapes.SingleOrDefault(s=>s.Nodes.Contains(id)):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("GraphMissionEditChoose");return;}
        var target=SceneHud.Read(_scene).Texts.SingleOrDefault(t=>t.Id==shape.Target);
        if(target is null)return;
        try
        {
            var result=await new MissionHudEditWindow(shape,target).ShowDialog<MissionHudEditValues?>(this);
            if(result is null||!IsVisible||_saving)return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var fresh=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            if(!IsVisible||_saving||fresh?.Digest!=_digest||!ReferenceEquals(shape.Source,_draft.Document))
            {_status.Text=T("GraphMissionEditUnsupported");return;}
            TryEdit(()=>{if(!_draft.ApplyMissionHudEdit(_scene,shape,result.Settings,result.TerminalText))return;_armed=null;Refresh();_status.Text=T("GraphMissionEditApplied");});
        }
        catch(Exception error){_status.Text=error.Message;}
    }
}
