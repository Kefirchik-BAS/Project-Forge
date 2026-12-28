using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _progressZoneEditButton;

    /// <summary>Offer settings for a recognized existing accumulation zone.</summary>
    private void AddProgressZoneEditButton(WrapPanel toolbar)
    {
        _progressZoneEditButton=MakeButton("ScriptProgressEditButton",OpenProgressZoneEdit);
        _progressZoneEditButton.Name="GraphProgressZoneEditButton";
        ToolTip.SetTip(_progressZoneEditButton,T("ScriptProgressEditHint"));toolbar.Children.Add(_progressZoneEditButton);
    }

    private void RefreshProgressZoneEditButton()
    {
        if(_progressZoneEditButton is not null)_progressZoneEditButton.IsVisible=_draft.ProgressZoneEdits(_scene).Length>0;
    }

    /// <summary>Use the exact selected zone when several independent accumulation recipes exist.</summary>
    private async void OpenProgressZoneEdit()
    {
        if(_saving)return;
        var shapes=_draft.ProgressZoneEdits(_scene);
        var shape=_selected is Guid id?shapes.SingleOrDefault(s=>s.Nodes.Contains(id)):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("ScriptProgressEditChoose");return;}
        var entity=_scene.Entities.SingleOrDefault(e=>e.Id==shape.Trigger);
        if(entity is null)return;
        try
        {
            var result=await new ProgressZoneEditWindow(shape,entity).ShowDialog<ProgressZoneEditValues?>(this);
            if(result is null||!IsVisible||_saving)return;
            TryEdit(()=>{if(!_draft.ApplyProgressZoneEdit(_scene,shape,result))return;_armed=null;Refresh();_status.Text=T("ScriptProgressEditApplied");});
        }
        catch(InvalidOperationException error){_status.Text=error.Message;}
    }
}
