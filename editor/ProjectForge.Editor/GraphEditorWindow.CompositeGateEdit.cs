using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _compositeGateEditButton;

    /// <summary>Expose existing goal settings only for exact recognized composite condition graphs.</summary>
    private void AddCompositeGateEditButton(WrapPanel toolbar)
    {
        _compositeGateEditButton=MakeButton("ScriptCompositeEditButton",OpenCompositeGateEdit);
        _compositeGateEditButton.Name="GraphCompositeGateEditButton";
        ToolTip.SetTip(_compositeGateEditButton,T("ScriptCompositeEditHint"));toolbar.Children.Add(_compositeGateEditButton);
    }

    private void RefreshCompositeGateEditButton()
    {
        if(_compositeGateEditButton is not null)_compositeGateEditButton.IsVisible=_draft.CompositeGateEdits(_scene).Length>0;
    }

    /// <summary>Resolve the exact selected composite goal or the only existing goal.</summary>
    private async void OpenCompositeGateEdit()
    {
        if(_saving)return;
        var shapes=_draft.CompositeGateEdits(_scene);
        var shape=_selected is Guid id?shapes.SingleOrDefault(s=>s.Nodes.Contains(id)):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("ScriptCompositeEditChoose");return;}
        var entity=_scene.Entities.SingleOrDefault(e=>e.Id==shape.Trigger);
        if(entity is null)return;
        try
        {
            var result=await new CompositeGateEditWindow(shape,entity,_targets).ShowDialog<CompositeGateEditValues?>(this);
            if(result is null||!IsVisible||_saving)return;
            TryEdit(()=>{if(!_draft.ApplyCompositeGateEdit(_scene,shape,result))return;_armed=null;Refresh();_status.Text=T("ScriptCompositeEditApplied");});
        }
        catch(InvalidOperationException error){_status.Text=error.Message;}
    }
}
