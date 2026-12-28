using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _stagedConversationTextButton;

    /// <summary>Provide the dedicated text editor only when a recognized sequence exists in the graph.</summary>
    private void AddStagedConversationTextButton(WrapPanel toolbar)
    {
        _stagedConversationTextButton=MakeButton("ScriptStagesEditButton",OpenStagedConversationText);
        _stagedConversationTextButton.Name="GraphStagedConversationTextButton";
        ToolTip.SetTip(_stagedConversationTextButton,T("ScriptStagesEditHint"));toolbar.Children.Add(_stagedConversationTextButton);
    }

    private void RefreshStagedConversationTextButton()
    {
        if(_stagedConversationTextButton is not null)_stagedConversationTextButton.IsVisible=_draft.StagedConversationTexts(_scene).Length>0;
    }

    /// <summary>Resolve exactly one sequence from the selected node or an unambiguous single-sequence graph.</summary>
    private async void OpenStagedConversationText()
    {
        if(_saving)return;
        var shapes=_draft.StagedConversationTexts(_scene);
        var shape=_selected is Guid id?shapes.SingleOrDefault(s=>s.Nodes.Contains(id)):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("ScriptStagesEditChoose");return;}
        var entity=_scene.Entities.SingleOrDefault(e=>e.Id==shape.Trigger);
        if(entity is null)return;
        try
        {
            var result=await new StagedConversationTextWindow(shape,entity).ShowDialog<StagedConversationText?>(this);
            if(result is null||!IsVisible||_saving)return;
            TryEdit(()=>{if(!_draft.ApplyStagedConversationText(_scene,shape,result))return;_armed=null;Refresh();_status.Text=T("ScriptStagesEditApplied");});
        }
        catch(InvalidOperationException error){_status.Text=error.Message;}
    }
}
