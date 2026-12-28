using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _questTurnInEditButton;

    /// <summary>Offer settings for recognized existing quest deliveries and repeatable exchanges.</summary>
    private void AddQuestTurnInEditButton(WrapPanel toolbar)
    {
        _questTurnInEditButton=MakeButton("ScriptQuestEditButton",OpenQuestTurnInEdit);
        _questTurnInEditButton.Name="GraphQuestTurnInEditButton";
        ToolTip.SetTip(_questTurnInEditButton,T("ScriptQuestEditHint"));toolbar.Children.Add(_questTurnInEditButton);
    }

    private void RefreshQuestTurnInEditButton()
    {
        if(_questTurnInEditButton is not null)_questTurnInEditButton.IsVisible=_draft.QuestTurnInEdits(_scene).Length>0;
    }

    /// <summary>Resolve the exact selected delivery or exchange, or the only existing one.</summary>
    private async void OpenQuestTurnInEdit()
    {
        if(_saving)return;
        var shapes=_draft.QuestTurnInEdits(_scene);
        var shape=_selected is Guid id?shapes.SingleOrDefault(s=>s.Nodes.Contains(id)):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("ScriptQuestEditChoose");return;}
        var entity=_scene.Entities.SingleOrDefault(e=>e.Id==shape.Trigger);
        if(entity is null)return;
        try
        {
            var result=await new QuestTurnInEditWindow(shape,entity,_targets,_draft.LinkedQuestMissionHuds(_scene,shape),_scene).ShowDialog<QuestTurnInEditValues?>(this);
            if(result is null||!IsVisible||_saving)return;
            TryEdit(()=>{if(!_draft.ApplyQuestTurnInEdit(_scene,shape,result))return;_armed=null;Refresh();_status.Text=T("ScriptQuestEditApplied");});
        }
        catch(InvalidOperationException error){_status.Text=error.Message;}
    }
}
