using Avalonia.Controls;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

internal sealed partial class HudEditorWindow
{
    private Button? _inventoryUndo;
    private HudDocument? _inventoryBefore,_inventoryAfter;

    /// <summary>Attach the small inventory preset and exact local undo next to existing HUD creation actions.</summary>
    private void AddInventoryCounterTools(WrapPanel toolbar)
    {
        var add=Button("HudInventoryAdd",PickInventoryCounters);add.Name="HudInventoryOpen";toolbar.Children.Add(add);
        _inventoryUndo=Button("HudInventoryUndo",UndoInventoryCounters);_inventoryUndo.Name="HudInventoryUndo";_inventoryUndo.IsEnabled=false;toolbar.Children.Add(_inventoryUndo);
    }
    private void RefreshInventoryCounterTools()
    {
        if(_inventoryUndo is not null)_inventoryUndo.IsEnabled=!_manipulation.GestureActive&&_inventoryBefore is not null&&ReferenceEquals(_inventoryAfter,_draft);
    }
    private async void PickInventoryCounters()
    {
        if(_manipulation.GestureActive||!Apply())return;
        var before=_draft;
        var known=SceneSessionKeyCatalog.Collect(_sessionGraph,before,_sessionEntities);
        var result=await new HudInventoryCounterWindow(before,known,_preview.ReadImage).ShowDialog<HudDocument?>(this);
        if(result is null||!IsVisible||!ReferenceEquals(before,_draft))return;
        _inventoryBefore=before;_inventoryAfter=result;_draft=result;Refresh(before.Texts.Length);
        _status.Text=T("HudInventoryAdded");
    }
    /// <summary>Undo only the precise last insertion, never erase a subsequent applied edit.</summary>
    private void UndoInventoryCounters()
    {
        if(_inventoryUndo?.IsEnabled!=true||_manipulation.GestureActive||!Apply())return;
        if(_inventoryBefore is null||!ReferenceEquals(_inventoryAfter,_draft))return;
        _draft=_inventoryBefore;_inventoryBefore=_inventoryAfter=null;Refresh(_list.SelectedIndex);
        _status.Text=T("HudInventoryUndone");
    }
}
