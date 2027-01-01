using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using SkiaSharp;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the actual group sizing entry point, atlas/current aspect rules, dependency protection and exact history.</summary>
    private async Task VerifyGroupSpriteSizeAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Control parent,string name) where T:Control=>parent.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        var project=await _projectService.CreateAsync(root.FullName,"Group sprite size");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string asset="Assets/Sprites/group-size.png";
        string path=Path.Combine(directory,asset);
        void Image(SKColor color)
        {
            using var bitmap=new SKBitmap(32,16);bitmap.Erase(color);
            using var image=SKImage.FromBitmap(bitmap);using var encoded=image.Encode(SKEncodedImageFormat.Png,100);
            File.WriteAllBytes(path,encoded.ToArray());
        }
        Image(SKColors.Blue);
        var poseA=new ForgeTransform2D(15,-9,30,2,.5);var poseB=new ForgeTransform2D(-10,22,90,1,2);
        ForgeSceneEntity Sprite(string name,ForgeTransform2D pose)=>ForgeSceneSprite2D.Write(
            ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},pose),asset);
        var a=SceneBox2D.Write(Sprite("Whole",poseA),new SceneBox2D(31,18,OffsetX:3,Layer:2,CollidesWith:7));
        var b=SceneSpriteRegion.Write(Sprite("Atlas",poseB),new TileSourceRect(8,4,8,8));
        var parent=Sprite("Parent",ForgeTransform2D.Default);
        var child=Sprite("Child",ForgeTransform2D.Default) with{ParentId=parent.Id};
        var other=new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Other"};
        await _projectService.SaveSceneAsync(project,scene with{Entities=[a,b,parent,child,other]});
        await ShowProjectAsync(project);
        var before=_currentScene!;project=_currentProject!;var bytes=File.ReadAllBytes(path);var saved=File.ReadAllBytes(before.SceneFilePath);
        void Unchanged()
        {
            if(!ReferenceEquals(before,_currentScene)||UndoMenu.IsEnabled||HasChanges||!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved))
                throw new Exception("Unconfirmed group sprite size changed authoring state.");
        }
        async Task<GroupSpriteSizeWindow> Open()
        {
            Click(GroupSpriteSizeButton);
            await Until(()=>OwnedWindows.OfType<GroupSpriteSizeWindow>().Any(w=>w.IsVisible),"Group sprite sizing window did not open.");
            return OwnedWindows.OfType<GroupSpriteSizeWindow>().Single(w=>w.IsVisible);
        }
        async Task Finish(GroupSpriteSizeWindow dialog,string name)
        {
            Click(Field<Button>(dialog,name));
            await Until(()=>!dialog.IsVisible&&!_confirming&&IsEnabled,"Group sprite sizing dialog did not close.");
        }
        ForgeSceneEntity Entity(Guid id)=>_currentScene!.Entities.Single(e=>e.Id==id);
        RefreshHierarchy(selectionIds:[a.Id,parent.Id]);
        var dialog=await Open();
        var rows=Field<ListBox>(dialog,"GroupSpriteSizeRows");
        if(rows.Items.OfType<GroupSpriteSizeRow>().Single(r=>r.Target.Id==parent.Id).Blocked!="GroupVariationHierarchy"||
            Field<Button>(dialog,"GroupSpriteSizeApply").IsEnabled)
            throw new Exception("Parent-dependent world sizing must be blocked.");
        await Finish(dialog,"GroupSpriteSizeCancel");Unchanged();
        RefreshHierarchy(selectionIds:[a.Id,b.Id]);var selection=SelectedIds();
        dialog=await Open();rows=Field<ListBox>(dialog,"GroupSpriteSizeRows");
        GroupSpriteSizeRow Row(Guid id)=>rows.Items.OfType<GroupSpriteSizeRow>().Single(r=>r.Target.Id==id);
        if(Row(a.Id).After!=(poseA with{ScaleX=.5,ScaleY=.125})||Row(b.Id).After!=poseB)
            throw new Exception("Width sizing did not preserve each sprite's current actual aspect.");
        Field<CheckBox>(dialog,"GroupSpriteSizeOriginal").IsChecked=true;
        await Until(()=>Row(a.Id).After==(poseA with{ScaleX=.5,ScaleY=.5})&&Row(b.Id).After==(poseB with{ScaleX=1,ScaleY=1}),
            "Natural source aspect did not restore independent proportions.");
        Field<ComboBox>(dialog,"GroupSpriteSizeMode").SelectedIndex=(int)GroupSpriteSizeMode.Fit;
        Field<TextBox>(dialog,"GroupSpriteSizeWidth").Text="100";Field<TextBox>(dialog,"GroupSpriteSizeHeight").Text="50";
        await Until(()=>Row(a.Id).After==(poseA with{ScaleX=.78125,ScaleY=.78125})&&Row(b.Id).After==(poseB with{ScaleX=.78125,ScaleY=.78125}),
            "Fit did not respect exact source/atlas extent.");
        Field<ComboBox>(dialog,"GroupSpriteSizeMode").SelectedIndex=(int)GroupSpriteSizeMode.Exact;
        Field<TextBox>(dialog,"GroupSpriteSizeWidth").Text="10000";
        await Until(()=>!Field<Button>(dialog,"GroupSpriteSizeApply").IsEnabled,"Out-of-range object scale is applicable.");
        Field<TextBox>(dialog,"GroupSpriteSizeWidth").Text="80";Field<TextBox>(dialog,"GroupSpriteSizeHeight").Text="40";
        await Until(()=>Row(a.Id).After==(poseA with{ScaleX=.625,ScaleY=.625})&&Row(b.Id).After==(poseB with{ScaleX=1.25,ScaleY=.625})&&
            Field<Button>(dialog,"GroupSpriteSizeApply").IsEnabled,"Exact independent size preview did not recover.");
        rows.SelectedItem=Row(b.Id);
        await Until(()=>rows.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.IsEffectivelyVisible&&x.Bounds.Width>0&&x.Bounds.Height>0&&x.Text?.Contains(b.Id.ToString("D"))==true),
            "Sprite sizing review did not render actual row.");
        await Task.Delay(150);CaptureTestWindow(dialog,"studio-group-dashboard-group-sprite-size");
        Image(SKColors.Yellow);await Finish(dialog,"GroupSpriteSizeApply");
        if(StatusText.Text?.Contains(EditorLocalization.Get("GroupTransformStale"))!=true)
            throw new Exception("Changed source bytes did not invalidate world size review.");
        Unchanged();File.WriteAllBytes(path,bytes);
        dialog=await Open();Field<ComboBox>(dialog,"GroupSpriteSizeMode").SelectedIndex=(int)GroupSpriteSizeMode.Exact;
        Field<TextBox>(dialog,"GroupSpriteSizeWidth").Text="80";Field<TextBox>(dialog,"GroupSpriteSizeHeight").Text="40";
        rows=Field<ListBox>(dialog,"GroupSpriteSizeRows");
        await Until(()=>Row(a.Id).After==(poseA with{ScaleX=.625,ScaleY=.625})&&Row(b.Id).After==(poseB with{ScaleX=1.25,ScaleY=.625})&&
            Field<Button>(dialog,"GroupSpriteSizeApply").IsEnabled,"Exact current sizing was not applicable.");
        await Finish(dialog,"GroupSpriteSizeApply");var applied=_currentScene!;
        var oldA=before.Entities.Single(e=>e.Id==a.Id);
        if(ForgeSceneTransform2D.Read(Entity(a.Id))!=(poseA with{ScaleX=.625,ScaleY=.625})||
            ForgeSceneTransform2D.Read(Entity(b.Id))!=(poseB with{ScaleX=1.25,ScaleY=.625})||
            !Entity(a.Id).Components.Select(c=>c.TypeId).SequenceEqual(oldA.Components.Select(c=>c.TypeId))||
            !Entity(a.Id).Components.Where(c=>c.TypeId!="forge.transform2d").SequenceEqual(oldA.Components.Where(c=>c.TypeId!="forge.transform2d"))||
            !ReferenceEquals(Entity(other.Id),before.Entities.Single(e=>e.Id==other.Id))||
            !SelectedIds().SequenceEqual(selection)||!UndoMenu.IsEnabled||!HasChanges||
            !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||!File.ReadAllBytes(path).SequenceEqual(bytes))
            throw new Exception("Group sprite size changed unrelated fields/objects or wrote files.");
        MoveHistory(false);Unchanged();MoveHistory(true);
        if(!ReferenceEquals(_currentScene,applied))throw new Exception("Group sprite size redo did not restore snapshot.");
        MoveHistory(false);Unchanged();
    }
}
