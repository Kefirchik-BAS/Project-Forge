using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the actual draft picker and scene assignment in one isolated window.</summary>
    private async Task VerifyReadyCameraShelfAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window w,string n) where T:Control=>
            w.GetVisualDescendants().OfType<T>().Single(x=>x.Name==n);
        static async Task Until(Func<bool> done,string error)
        {for(int i=0;i<250&&!done();i++)await Task.Delay(20);if(!done())throw new Exception(error);}
        if(CameraTrackingPresets.All.Count!=12||CameraTrackingPresets.All.Any(p=>!p.Tracking.Valid)||
            CameraTrackingPresets.All.Select(p=>p.Id).Distinct().Count()!=12)
            throw new Exception("Invalid camera shelf profiles");
        var project=await _projectService.CreateAsync(root.FullName,"Ready camera profiles");
        await ShowProjectAsync(project);
        OnAddObjectClick(this,new RoutedEventArgs());
        var scene=_currentScene??throw new Exception("Missing camera scene");
        var target=_selectedEntityId??throw new Exception("Missing camera target");
        CameraOptions.IsExpanded=true;
        CameraZoomInput.Text="1,5";
        CamX.Text="0";CamY.Text="0";CamWidth.Text="40";CamHeight.Text="24";CamHalfLife.Text="0,16";
        CamLimited.IsChecked=true;CamLeft.Text="-1234,5";CamRight.Text="1234,5";CamTop.Text="-800";CamBottom.Text="800";
        var raw=CameraShelfRaw();
        await Until(()=>ReadyCameraShelfButton.IsEnabled,"Camera shelf command unavailable");
        Click(ReadyCameraShelfButton);
        await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="CameraShelfWindow"),"Camera shelf did not open");
        var dialog=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="CameraShelfWindow");
        var search=Find<TextBox>(dialog,"CameraShelfSearch");var list=Find<ListBox>(dialog,"CameraShelfList");
        var use=Find<Button>(dialog,"CameraShelfUse");
        search.Text="unavailable preset 012345";
        await Until(()=>list.ItemCount==0&&!use.IsEnabled,"Empty camera search kept stale selection");
        search.Text="look-right";
        await Until(()=>list.ItemCount==1&&list.SelectedItem is CameraTrackingPresets.Entry {Id:"look-right"}&&use.IsEnabled,
            "Ready camera lookup");
        Find<Slider>(dialog,"CameraShelfTime").Value=52;
        Find<ComboBox>(dialog,"CameraShelfPath").SelectedIndex=1;
        if(Find<Canvas>(dialog,"CameraShelfAfter").Children.Count==0||Find<Canvas>(dialog,"CameraShelfBefore").Children.Count==0)
            throw new Exception("Ready camera viewport preview");
        await Task.Delay(80);CaptureTestWindow(dialog,"studio-camera-ready-shelf");
        Click(Find<Button>(dialog,"CameraShelfCancel"));
        await Until(()=>!dialog.IsVisible,"Camera cancel did not close");
        if(!ReferenceEquals(scene,_currentScene)||!raw.SequenceEqual(CameraShelfRaw()))throw new Exception("Cancel changed camera draft");
        Click(ReadyCameraShelfButton);
        await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="CameraShelfWindow"),"Camera shelf did not reopen");
        dialog=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="CameraShelfWindow");
        Find<TextBox>(dialog,"CameraShelfSearch").Text="look-right";
        var apply=Find<Button>(dialog,"CameraShelfUse");
        await Until(()=>apply.IsEnabled&&Find<ListBox>(dialog,"CameraShelfList").SelectedItem is CameraTrackingPresets.Entry {Id:"look-right"},"Camera ready selection unavailable");
        Click(apply);
        await Until(()=>!dialog.IsVisible&&ReadCameraDraft(out var chosen)&&chosen.OffsetX==160,"Camera profile did not fill draft");
        if(!raw.Skip(5).SequenceEqual(CameraShelfRaw().Skip(5))||CamLimited.IsChecked!=true||
            !ReferenceEquals(scene,_currentScene))throw new Exception("Camera preset changed zoom, edges or scene");
        OnCameraClick(AssignCamera,new RoutedEventArgs());
        var assigned=SceneCamera.Read(_currentScene!);
        if(assigned.Target!=target||assigned.Zoom!=1.5||assigned.Profile.OffsetX!=160||assigned.Profile.Left!=-1234.5)
            throw new Exception("Ready camera assignment lost exact settings");
        MoveHistory(false);
        if(!ReferenceEquals(scene,_currentScene))throw new Exception("Camera assignment was not one Undo");
    }
}
