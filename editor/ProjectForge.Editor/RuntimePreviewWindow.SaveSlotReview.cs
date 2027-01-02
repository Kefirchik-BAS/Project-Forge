using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    /// <summary>Compact player-visible names, using exact authored identities and a fallback for removed scenes/zones.</summary>
    private static string DescribeCheckpoint(ForgeSceneManifest[] catalog,Guid sceneId,Guid zoneId)
    {
        var scene=catalog.SingleOrDefault(s=>s.SceneId==sceneId);
        static string Short(string value){string safe=PortalRepairWindow.Destination.Safe(value);return safe[..Math.Min(64,safe.Length)];}
        string sceneName=scene is null?sceneId.ToString("D"):Short(scene.Name);
        var zone=scene?.Entities.SingleOrDefault(e=>e.Id==zoneId);
        return sceneName+" · "+(zone is null?zoneId.ToString("D"):Short(zone.Name));
    }
    private static string DescribeSnapshot(int pickups,int healing,int shared,int? health)=>
        EditorLocalization.Format("GameCheckpointData",pickups,healing,shared,health is int hp?
            hp.ToString(System.Globalization.CultureInfo.InvariantCulture):EditorLocalization.Get("GameCheckpointFullHealth"));
    private static string DescribeSnapshot(CheckpointSave saved)=>
        DescribeSnapshot(saved.Collected.Length,saved.UsedHealing.Length,saved.Session.Length,saved.Health)+DescribeWorldObjects(saved.WorldObjects);

    private static string DescribeWorldObjects(SavedWorldObject[]? objects)=>objects is {Length:>0}?
        "\n"+ProjectItems.L("Сохранённые объекты: ","Saved objects: ")+objects.Length:"";

    private string DescribeCurrentCheckpointProgress()
    {
        if(_runtimeService.CaptureCheckpoint() is not {} saved)return "";
        var live=_runtimeService.CheckpointLiveProgress();
        string snapshot=EditorLocalization.Format("GameCheckpointSnapshot",
            DescribeSnapshot(saved.Collected.Length,saved.UsedHealing.Length,saved.SharedState?.Count??0,saved.Health)+DescribeWorldObjects(saved.WorldObjects));
        string current=EditorLocalization.Format("GameCheckpointLive",DescribeSnapshot(live.Pickups,live.Healing,live.Shared,live.Health));
        string differences=EditorLocalization.Format("GameCheckpointChanged",live.ChangedKeys,
            EditorLocalization.Get(live.PickupsChanged||live.HealingChanged?"GameCheckpointChangedYes":"GameCheckpointChangedNo"));
        return snapshot+"\n"+current+"\n"+differences+"\n"+EditorLocalization.Get(_refreshCheckpoint.IsEnabled?
            "GameCheckpointRefreshAvailable":"GameCheckpointRefreshUnavailable");
    }

    /// <summary>Preview uses the same compatibility check as actual loading, never replaces the live world.</summary>
    private static string DescribeSlot(CheckpointSlotReview review,Guid project,ForgeSceneManifest[] catalog,bool automatic)
    {
        string L(string key)=>EditorLocalization.Get(key);
        if(!review.Occupied)return L("GameSaveSlotEmpty");
        if(review.Save is not {} saved)return L("GameSlotUnreadable");
        string place=DescribeCheckpoint(catalog,saved.SceneId,saved.ZoneId);
        try{_=GameCheckpointPersistence.Restore(project,catalog,saved);}
        catch(Exception error) when(IsSaveError(error)){return EditorLocalization.Format("GameSlotIncompatible",place);}
        return EditorLocalization.Format(automatic?"GameSlotAutoLocation":"GameSlotLocation",place)+"\n"+DescribeSnapshot(saved);
    }

    /// <summary>Require explicit replacement confirmation showing the existing contents and new exact checkpoint.</summary>
    private Task<bool> ConfirmSlotOverwriteAsync(string slot,string before,string replacement)
    {
        string L(string key)=>EditorLocalization.Get(key);
        var dialog=new Window{Title=L("GameSlotOverwriteTitle"),Width=520,Height=300,MinWidth=380,MinHeight=240,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var message=new StackPanel{Spacing=8,Children={
            new TextBlock{Text=slot,FontWeight=FontWeight.Bold},
            new TextBlock{Name="GameSlotOverwriteBefore",Text=EditorLocalization.Format("GameSlotOverwriteBefore",before),TextWrapping=TextWrapping.Wrap},
            new TextBlock{Name="GameSlotOverwriteAfter",Text=EditorLocalization.Format("GameSlotOverwriteAfter",replacement),TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=L("GameSlotOverwriteHelp"),TextWrapping=TextWrapping.Wrap}}};
        var cancel=new Button{Name="GameSlotOverwriteCancel",Content=L("Cancel"),IsCancel=true};
        var confirm=new Button{Name="GameSlotOverwriteConfirm",Content=L("GameSlotOverwriteConfirm")};
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,confirm}};
        cancel.Margin=new Thickness(0,0,8,4);confirm.Margin=new Thickness(0,0,0,4);
        var layout=new DockPanel{Margin=new Thickness(16),LastChildFill=true};
        DockPanel.SetDock(buttons,Dock.Bottom);layout.Children.Add(buttons);layout.Children.Add(new ScrollViewer{Content=message});dialog.Content=layout;
        cancel.Click+=(_,_)=>dialog.Close(false);confirm.Click+=(_,_)=>dialog.Close(true);
        dialog.KeyDown+=(_,e)=>{if(e.Key==Key.Escape){dialog.Close(false);e.Handled=true;}};
        dialog.Opened+=(_,_)=>cancel.Focus();
        return dialog.ShowDialog<bool>(this);
    }
}
