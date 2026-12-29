using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _collectionDeliveryEditButton;

    /// <summary>Offer one linked balance editor only when a complete recognized composition is available.</summary>
    private void AddCollectionDeliveryEditButton(WrapPanel toolbar)
    {
        _collectionDeliveryEditButton=MakeButton("ScriptCollectionDeliveryEditButton",OpenCollectionDeliveryEdit);
        _collectionDeliveryEditButton.Name="GraphCollectionDeliveryEditButton";
        ToolTip.SetTip(_collectionDeliveryEditButton,T("ScriptCollectionDeliveryEditHelp"));toolbar.Children.Add(_collectionDeliveryEditButton);
    }

    private void RefreshCollectionDeliveryEditButton()
    {
        if(_collectionDeliveryEditButton is not null)_collectionDeliveryEditButton.IsVisible=_draft.CollectionDeliveryEdits(_scene).Length>0;
    }

    private async void OpenCollectionDeliveryEdit()
    {
        if(_saving)return;
        var shapes=_draft.CollectionDeliveryEdits(_scene);
        var shape=_selected is Guid id?shapes.SingleOrDefault(s=>s.Quest.Nodes.Contains(id)||s.Pickups.Any(p=>p.Entry==id||p.Award==id||p.Message==id)||s.Hud?.Nodes.Contains(id)==true):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("ScriptCollectionDeliveryEditChoose");return;}
        var entity=_scene.Entities.SingleOrDefault(e=>e.Id==shape.Quest.Trigger);if(entity is null)return;
        try
        {
            var result=await new QuestTurnInEditWindow(shape.Quest,entity,_targets,shape.Hud is {} hud?[hud]:[],_scene,shape).ShowDialog<QuestTurnInEditValues?>(this);
            if(result is null||!IsVisible||_saving)return;
            TryEdit(()=>{if(!_draft.ApplyCollectionDeliveryEdit(_scene,shape,result))return;_armed=null;Refresh();_status.Text=T("ScriptCollectionDeliveryEditApplied");});
        }
        catch(InvalidOperationException error){_status.Text=error.Message;}
    }
}
