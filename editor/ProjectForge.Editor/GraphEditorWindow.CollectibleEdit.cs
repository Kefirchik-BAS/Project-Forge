using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _collectibleEditButton;

    /// <summary>Balance existing generated pickups without recreating their flags or links.</summary>
    private void AddCollectibleEditButton(WrapPanel toolbar)
    {
        _collectibleEditButton=MakeButton("ScriptCollectibleEditButton",OpenCollectibleEdit);
        _collectibleEditButton.Name="GraphCollectibleEditButton";
        ToolTip.SetTip(_collectibleEditButton,T("ScriptCollectibleEditHelp"));toolbar.Children.Add(_collectibleEditButton);
    }

    private void RefreshCollectibleEditButton()
    {
        if(_collectibleEditButton is not null)_collectibleEditButton.IsVisible=_draft.CollectibleEdits(_scene).Length>0;
    }

    private async void OpenCollectibleEdit()
    {
        if(_saving)return;
        var shapes=_draft.CollectibleEdits(_scene);if(shapes.Length==0)return;
        var source=_draft.Document;
        try
        {
            var result=await new CollectibleEditWindow(_scene,shapes).ShowDialog<CollectibleEditValues?>(this);
            if(result is null||!IsVisible||_saving)return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var fresh=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            if(!IsVisible||_saving||fresh?.Digest!=_digest){_status.Text=T("ScriptCollectibleEditUnsupported");return;}
            TryEdit(()=>{if(!_draft.ApplyCollectibleEdit(_scene,source,result))return;_armed=null;Refresh();_status.Text=T("ScriptCollectibleEditApplied");});
        }
        catch(Exception error){_status.Text=error.Message;}
    }
}
