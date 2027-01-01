using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Snapshot the raw fields so a modal cannot accidentally replace a changed draft or selection.</summary>
    private string?[] CameraShelfRaw()=>[CamX.Text,CamY.Text,CamWidth.Text,CamHeight.Text,CamHalfLife.Text,
        CamLeft.Text,CamTop.Text,CamRight.Text,CamBottom.Text,CameraZoomInput.Text];

    /// <summary>Write only tracking fields, without touching raw limits, zoom, undo or the authored scene.</summary>
    private void ApplyCameraShelfTracking(CameraProfile profile)
    {
        static string Number(double n)=>n.ToString("0.############",CultureInfo.CurrentCulture);
        CamX.Text=Number(profile.OffsetX);CamY.Text=Number(profile.OffsetY);
        CamWidth.Text=Number(profile.DeadWidth);CamHeight.Text=Number(profile.DeadHeight);
        CamHalfLife.Text=Number(profile.HalfLife);
        DrawCameraGuide();
    }

    /// <summary>Open the draft shelf. Scene assignment remains the explicit existing inspector action.</summary>
    private async void OnCameraShelfClick(object? sender,RoutedEventArgs args)
    {
        if(_currentScene is not {} scene||_selectedEntityId is not Guid id||
            scene.Entities.FirstOrDefault(e=>e.Id==id) is not {} entity||
            !CameraZoomInput.IsEnabled)return;
        var raw=CameraShelfRaw();var limited=CamLimited.IsChecked;var aspect=CamAspect.SelectedIndex;
        static double Num(string? s)=>double.TryParse(s?.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint|
            NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out double n)?n:double.NaN;
        var edges=new CameraProfile(0,0,0,0,0,limited==true,limited==true?Num(raw[5]):0,
            limited==true?Num(raw[6]):0,limited==true?Num(raw[7]):0,limited==true?Num(raw[8]):0);
        CameraProfile? draft=ReadCameraDraft(out var current)?current:null;
        var pos=ForgeSceneTransform2D.Read(entity);
        var viewport=aspect switch{1=>new Size(720,540),2=>new Size(540,540),3=>new Size(540,960),
            4=>new Size(1260,540),_=>new Size(960,540)};
        var dialog=new CameraTrackingShelfWindow(entity.Name,raw.Take(5).ToArray(),draft,edges,
            new Point(pos.PositionX,pos.PositionY),viewport,Num(raw[9]));
        var choice=await dialog.ShowDialog<CameraTrackingPresets.Entry?>(this);
        if(choice is null||!ReferenceEquals(scene,_currentScene)||_selectedEntityId!=id||
            limited!=CamLimited.IsChecked||aspect!=CamAspect.SelectedIndex||!raw.SequenceEqual(CameraShelfRaw())||
            !CameraZoomInput.IsEnabled)return;
        ApplyCameraShelfTracking(choice.Tracking);
    }
}
