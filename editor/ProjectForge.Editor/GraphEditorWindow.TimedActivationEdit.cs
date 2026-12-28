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
            var result=await new TimedActivationEditWindow(shape,entity).ShowDialog<TimedActivationEditValues?>(this);
            if(result is null||!IsVisible||_saving)return;
            TryEdit(()=>{if(!_draft.ApplyTimedActivationEdit(_scene,shape,result))return;_armed=null;Refresh();_status.Text=T("ScriptTimedEditApplied");});
        }
        catch(InvalidOperationException error){_status.Text=error.Message;}
    }
}
