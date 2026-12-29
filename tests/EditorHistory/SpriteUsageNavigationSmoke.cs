using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SkiaSharp;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Navigate exact live/saved sprite references and frame identities through the ordinary audit menu.</summary>
    private async Task VerifySpriteUsageNavigationAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent,string name) where T:Control=>
            parent.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        var project=await _projectService.CreateAsync(root.FullName,"Sprite usage navigation");
        var main=await _projectService.LoadMainSceneAsync(project);
        var other=await _projectService.CreateSceneAsync(project,"Second level");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string atlas="Assets/Sprites/usage-atlas.png", prefab="Assets/Sprites/usage-prefab.png",
            missing="Assets/Sprites/usage-missing.png";
        void Image(string path,SKColor color)
        {
            using var bitmap=new SKBitmap(32,16);bitmap.Erase(color);
            using var image=SKImage.FromBitmap(bitmap);using var data=image.Encode(SKEncodedImageFormat.Png,100);
            File.WriteAllBytes(Path.Combine(directory,path),data.ToArray());
        }
        Image(atlas,SKColors.Blue);Image(prefab,SKColors.Green);
        var live=ForgeSceneSprite2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Actor"},atlas);
        var id=Guid.NewGuid();var idle=Guid.NewGuid();var walk=Guid.NewGuid();
        var library=new SceneAnimationLibrary(idle,
        [
            new(idle,"Idle",new([atlas],8,true)),
            new(walk,"Walk",new([atlas,atlas],12,true,Regions:[new TileSourceRect(0,0,16,16),new TileSourceRect(16,0,16,16)]))
        ]);
        var actor=library.Write(ForgeSceneSprite2D.Write(new ForgeSceneEntity{Id=id,Name="Actor"},atlas));
        var distractor=ForgeSceneSprite2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Actor"},atlas);
        await _projectService.SaveSceneAsync(project,main with{Entities=[live]});
        await _projectService.SaveSceneAsync(project,other with{Entities=[actor,distractor]});
        await _projectService.CreatePrefabAsync(project,"Report only",ForgeSceneSprite2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Prefab use"},prefab));
        await ShowProjectAsync(project);project=_currentProject!;
        var baseline=_currentScene!;
        byte[] mainBytes=File.ReadAllBytes(baseline.SceneFilePath),otherBytes=File.ReadAllBytes(other.SceneFilePath);
        RememberScene();_currentScene=baseline with{Entities=[ForgeSceneSprite2D.Write(live,missing)]};
        RefreshHierarchy(live.Id);
        var draft=_currentScene;
        var entries=await _projectService.InspectSpriteAssetsAsync(project,draft,includeNavigation:true);
        var usages=entries.Single(row=>row.AssetPath==atlas).SpriteUsages!;
        if(usages.Length!=5||usages.Count(u=>u.EntityId==id&&u.ClipId==walk)!=2||
           entries.Single(row=>row.AssetPath==missing).SpriteUsages?.Single().EntityId!=live.Id||
           entries.Single(row=>row.AssetPath==prefab).SpriteUsages is not null)
            throw new Exception("Typed sprite audit omitted exact uses or inferred a prefab target.");
        var savedAudit=await _projectService.InspectSpriteAssetsAsync(project);
        if(savedAudit.Any(row=>row.SpriteUsages is not null)||savedAudit.Any(row=>row.AssetPath==missing))
            throw new Exception("Report-only/saved scope changed.");

        async Task<AssetAuditWindow> Open(string resource)
        {
            await Until(()=>!_spriteAuditBusy,"Previous sprite audit still busy.");
            SpriteAuditMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(()=>OwnedWindows.OfType<AssetAuditWindow>().Any(w=>w.IsVisible),"Sprite audit did not open.");
            var dialog=OwnedWindows.OfType<AssetAuditWindow>().Single(w=>w.IsVisible);
            Find<TextBox>(dialog,"AssetAuditSearch").Text=resource;
            await Until(()=>Find<TextBox>(dialog,"AssetAuditDetail").Text?.StartsWith(resource,StringComparison.Ordinal)==true,
                "Exact audit resource unavailable.");
            return dialog;
        }
        async Task SelectFrame(AssetAuditWindow dialog)
        {
            Find<TextBox>(dialog,"SpriteUsageSearch").Text=walk.ToString("D");
            var list=Find<ListBox>(dialog,"SpriteUsageList");
            await Until(()=>list.Items.OfType<SpriteAssetUsage>().Count()==2&&
                list.Items.OfType<SpriteAssetUsage>().All(u=>u.EntityId==id&&u.ClipId==walk),"Exact clip search failed.");
            list.SelectedItem=list.Items.OfType<SpriteAssetUsage>().Single(u=>u.FrameIndex==1);
            await Until(()=>Find<Button>(dialog,"SpriteUsageOpen").IsEnabled,"Exact frame action unavailable.");
        }
        async Task Closed(AssetAuditWindow dialog)=>await Until(()=>!dialog.IsVisible,"Audit did not close.");
        async Task Pending(string key)
        {
            await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Title==EditorLocalization.Get("PendingTitle")),"Dirty audit navigation did not ask.");
            var prompt=OwnedWindows.Single(w=>w.IsVisible&&w.Title==EditorLocalization.Get("PendingTitle"));
            Click(prompt.GetLogicalDescendants().OfType<Button>().Single(button=>Equals(button.Content,EditorLocalization.Get(key))));
            await Until(()=>!prompt.IsVisible&&!_spriteAuditBusy&&!_confirming&&!_switching&&IsEnabled,"Audit navigation did not settle.");
        }
        void DraftIntact()
        {
            if(!ReferenceEquals(draft,_currentScene)||!HasChanges||!UndoMenu.IsEnabled||
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(mainBytes))
                throw new Exception("Audit navigation altered dirty scene or history.");
        }

        var dialog=await Open(prefab);
        await Until(()=>Find<ListBox>(dialog,"SpriteUsageList").Items.Count==0&&!Find<Button>(dialog,"SpriteUsageOpen").IsEnabled,
            "Report-only prefab exposed a scene action.");
        dialog.Close();await Closed(dialog);DraftIntact();
        dialog=await Open(missing);
        await Until(()=>Find<Button>(dialog,"SpriteUsageOpen").IsEnabled,"Live missing base sprite could not be navigated.");
        Click(Find<Button>(dialog,"SpriteUsageOpen"));await Closed(dialog);
        await Until(()=>!_spriteAuditBusy&&_selectedEntityId==live.Id,"Live base use was not selected.");DraftIntact();

        dialog=await Open(atlas);await SelectFrame(dialog);
        await Task.Delay(100);CaptureTestWindow(dialog,"sprite-usage-navigation");
        Click(Find<Button>(dialog,"SpriteUsageOpen"));await Closed(dialog);await Pending("Cancel");DraftIntact();

        dialog=await Open(atlas);await SelectFrame(dialog);
        var moved=library.Replace(walk,library.Find(walk)!.Clip with{Regions=[new TileSourceRect(0,0,16,16),new TileSourceRect(0,0,16,16)]});
        await _projectService.SaveSceneAsync(project,other with{Entities=[moved.Write(actor),distractor]});
        Click(Find<Button>(dialog,"SpriteUsageOpen"));await Closed(dialog);await Pending("SkipSave");
        File.WriteAllBytes(other.SceneFilePath,otherBytes);DraftIntact();
        if(StatusText.Text?.Contains(EditorLocalization.Get("SpriteUsageChanged"))!=true)
            throw new Exception("Changed exact frame was not refused.");

        dialog=await Open(atlas);await SelectFrame(dialog);
        Click(Find<Button>(dialog,"SpriteUsageOpen"));await Closed(dialog);await Pending("SaveNow");
        await Until(()=>_currentScene?.SceneId==other.SceneId&&_selectedEntityId==actor.Id&&
            _animationOwner==actor.Id&&_animationClipId==walk&&AnimationFrameList.SelectedIndex==1,"Exact saved animation use was not navigated.");
        await Task.Delay(120);
        if(AnimationFrameList.SelectedIndex!=1||_animationClipId!=walk||HasChanges||UndoMenu.IsEnabled ||
           !File.ReadAllBytes(other.SceneFilePath).SequenceEqual(otherBytes)||
           ForgeSceneSprite2D.ReadAssetPath((await _projectService.LoadSceneAsync(_currentProject!,Path.GetFileName(baseline.SceneFilePath))).Entities.Single())!=missing)
            throw new Exception("Audit navigation lost frame selection or bypassed ordinary save.");
    }
}
