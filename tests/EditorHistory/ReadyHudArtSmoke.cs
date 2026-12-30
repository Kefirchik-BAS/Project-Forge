using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the contextual HUD catalog, cancellation, exact source reuse and independent saved elements.</summary>
    private async Task VerifyReadyHudArtAsync(DirectoryInfo root)
    {
        string directory=Directory.CreateDirectory(Path.Combine(root.FullName,"ReadyHudArt")).FullName;
        string folder=Directory.CreateDirectory(Path.Combine(directory,"Assets","Sprites")).FullName;
        var entries=ReadyHudArtCatalog.Entries();
        if(entries.Count(e=>e.IsFrame)!=8||entries.Select(e=>e.Id).Distinct().Count()!=entries.Length)
            throw new Exception("Ready HUD catalog identities");
        foreach(var entry in entries)
        {
            using var png=ReadyHudArtCatalog.Encode(entry);
            using var bitmap=SkiaSharp.SKBitmap.Decode(png.ToArray());
            if(bitmap.Width!=(entry.IsFrame?96:64)||bitmap.Height!=bitmap.Width||bitmap.GetPixel(0,0).Alpha!=0||
                (entry.IsFrame&&(bitmap.GetPixel(48,48).Alpha!=255||!ReadyHudArtCatalog.Margins.Fits(bitmap.Width,bitmap.Height))))
                throw new Exception("Ready HUD artwork dimensions");
        }
        var original=HudDocument.Empty;
        var dialog=new HudEditorWindow(original,projectDirectory:directory);
        var opened=dialog.ShowDialog<HudDocument?>(this);
        ReadyHudArtWindow? picker=null;
        async Task Select(string name,bool confirm,string? tint=null)
        {
            dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="HudAddReadyArt").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<100;i++)
            {
                picker=dialog.OwnedWindows.OfType<ReadyHudArtWindow>().FirstOrDefault(w=>w.IsVisible);
                if(picker is not null)break;await Task.Delay(20);
            }
            if(picker is null)throw new Exception("Ready HUD art picker missing");
            picker.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="ReadyHudArtSearch").Text=name;
            if(tint is not null)picker.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="ReadyHudArtTint").Text=tint;
            await Task.Delay(100);
            var button=picker.GetVisualDescendants().OfType<Button>().Single(b=>b.Name==(confirm?"ReadyHudArtAdd":"ReadyHudArtCancel"));
            if(!button.IsEnabled)throw new Exception("Ready HUD art filter did not select");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(150);
            if(picker.IsVisible)throw new Exception("Ready HUD art selection not closed");
        }
        try
        {
            await Task.Delay(100);
            await Select("Amber",false);
            if(Directory.GetFiles(folder).Length!=0||original.Images.Length!=0)throw new Exception("Ready HUD art cancel wrote asset");
            await Select("Amber",true);await Select("Amber",true);await Select("Heart",true,"#F45959");
            if(Directory.GetFiles(folder).Length!=2)throw new Exception("Ready HUD exact reuse");
            CaptureTestWindow(dialog,"ready-hud-art");
            dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("SaveNow"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||await opened is not {} saved||saved.Images.Length!=3||
                saved.Images.Select(i=>i.Id).Distinct().Count()!=3||saved.Images[0].AssetPath!=saved.Images[1].AssetPath||
                saved.Images[0].NineSlice!=ReadyHudArtCatalog.Margins||saved.Images[1].NineSlice!=ReadyHudArtCatalog.Margins||
                saved.Images[2].NineSlice is not null||saved.Images[2].Width!=64||original.Images.Length!=0)
                throw new Exception("Ready HUD art authored data");
            foreach(var pair in new[]{(saved.Images[0],entries.Single(e=>e.Id=="Amber")),(saved.Images[2],entries.Single(e=>e.Id=="Heart"))})
            {
                using var expected=ReadyHudArtCatalog.Encode(pair.Item2,pair.Item2.IsFrame?0xFFFFFF:0xF45959);
                if(!File.ReadAllBytes(Path.Combine(directory,pair.Item1.AssetPath)).SequenceEqual(expected.ToArray()))
                    throw new Exception("Ready HUD exact selected artwork");
            }
        }
        finally{if(picker?.IsVisible==true)picker.Close(null);if(dialog.IsVisible)dialog.Close(null);await opened;}
    }

}
