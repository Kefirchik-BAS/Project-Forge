using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _branchConversationEditButton;

    /// <summary>Show the re-edit action only for a recognized existing choice recipe.</summary>
    private void AddBranchConversationEditButton(WrapPanel toolbar)
    {
        _branchConversationEditButton=MakeButton("ScriptBranchEditButton",OpenBranchConversationEdit);
        _branchConversationEditButton.Name="GraphBranchConversationEditButton";
        ToolTip.SetTip(_branchConversationEditButton,T("ScriptBranchEditHint"));toolbar.Children.Add(_branchConversationEditButton);
    }

    private void RefreshBranchConversationEditButton()
    {
        if(_branchConversationEditButton is not null)_branchConversationEditButton.IsVisible=_draft.BranchConversationEdits(_scene).Length>0;
    }

    /// <summary>Resolve the exact selected NPC, or the only unambiguous recipe, before opening the isolated editor.</summary>
    private async void OpenBranchConversationEdit()
    {
        if(_saving)return;
        var shapes=_draft.BranchConversationEdits(_scene);
        var shape=_selected is Guid id?shapes.SingleOrDefault(s=>s.Nodes.Contains(id)):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("ScriptBranchEditChoose");return;}
        var entity=_scene.Entities.SingleOrDefault(e=>e.Id==shape.Trigger);
        if(entity is null)return;
        try
        {
            var result=await new BranchConversationEditWindow(shape,entity).ShowDialog<BranchConversationEdit?>(this);
            if(result is null||!IsVisible||_saving)return;
            TryEdit(()=>{if(!_draft.ApplyBranchConversationEdit(_scene,shape,result))return;_armed=null;Refresh();_status.Text=T("ScriptBranchEditApplied");});
        }
        catch(InvalidOperationException error){_status.Text=error.Message;}
    }
}
