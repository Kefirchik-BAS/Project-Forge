using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using SkiaSharp;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Actual group tool: world envelopes, offset/rotation, equal gaps, blocked geometry, SHA and one Undo.</summary>
    private async Task VerifyGroupBoundsLayoutAsync(DirectoryInfo root)
    {
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Control parent,string name) where T:Control=>parent.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        static bool Near(double a,double b)=>Math.Abs(a-b)<1e-8;
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }

        var project=await _projectService.CreateAsync(root.FullName,"Group bounds layout");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string asset="Assets/Sprites/group-bounds.png",alternate="Assets/Sprites/group-bounds-alt.png";
        string path=Path.Combine(directory,asset);
        void Image(string file,SKColor color)
        {
            using var bitmap=new SKBitmap(32,16);bitmap.Erase(color);
            using var image=SKImage.FromBitmap(bitmap);using var encoded=image.Encode(SKEncodedImageFormat.Png,100);
            File.WriteAllBytes(Path.Combine(directory,file),encoded.ToArray());
        }
        Image(asset,SKColors.Blue);Image(alternate,SKColors.Green);
        var poseA=new ForgeTransform2D(-100,0,0,1,1);
        var poseB=new ForgeTransform2D(0,40,90,2,1);
        var poseC=new ForgeTransform2D(100,-10,0,1,1);
        ForgeSceneEntity Object(string name,ForgeTransform2D pose,SceneBox2D box)=>SceneBox2D.Write(
            ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},pose),asset),box);
        var a=Object("Left",poseA,new SceneBox2D(20,10,OffsetX:5,Layer:2,CollidesWith:7));
        var b=SceneSpriteRegion.Write(Object("Middle atlas",poseB,new SceneBox2D(10,20,OffsetX:3,OffsetY:4,Dynamic:true,Friction:.7,
            LinearDamping:.2,InitialVelocityX:4)),new TileSourceRect(8,4,8,8));
        var c=Object("Right",poseC,new SceneBox2D(40,10,OffsetX:-5));
        var mask=Object("Masked",new(200,100,0,1,1),new SceneBox2D(31,18,"1"+new string('0',1023)));
        var outside=Object("Collider outside",new(-200,100,0,1,1),new SceneBox2D(20,10,OffsetX:200));
        var animated=new SceneSpriteAnimation([asset,alternate],8,true).Write(Object("Animated",new(200,200,0,1,1),new SceneBox2D(20,10)));
        var parent=Object("Parent",new(-250,-100,0,1,1),new SceneBox2D(20,10));
        var child=Object("Child",ForgeTransform2D.Default,new SceneBox2D(20,10)) with{ParentId=parent.Id};
        ForgeSceneEntity Tight(int n)=>Object("Tight "+n,new(n*10,150,0,1,1),new SceneBox2D(40,10));
        var t1=Tight(0);var t2=Tight(1);var t3=Tight(2);
        var other=new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Other"};
        await _projectService.SaveSceneAsync(project,scene with{Entities=[a,b,c,mask,outside,animated,parent,child,t1,t2,t3,other]});
        await ShowProjectAsync(project);project=_currentProject!;var before=_currentScene!;
        var bytes=File.ReadAllBytes(path);var saved=File.ReadAllBytes(before.SceneFilePath);var manifest=File.ReadAllBytes(project.ProjectFilePath);
        void Unchanged()
        {
            if(!ReferenceEquals(before,_currentScene)||UndoMenu.IsEnabled||HasChanges||!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||
                !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
                throw new Exception("Unconfirmed bounds review changed scene, history or files.");
        }
        async Task<GroupBoundsLayoutWindow> Open()
        {
            Click(GroupBoundsLayoutButton);
            await Until(()=>OwnedWindows.OfType<GroupBoundsLayoutWindow>().Any(w=>w.IsVisible),"Bounds layout window did not open.");
            return OwnedWindows.OfType<GroupBoundsLayoutWindow>().Single(w=>w.IsVisible);
        }
        void Settings(GroupBoundsLayoutWindow dialog,GroupBoundsSource source,GroupBoundsOperation operation)
        {
            Field<ComboBox>(dialog,"GroupBoundsSource").SelectedIndex=(int)source;
            Field<ComboBox>(dialog,"GroupBoundsOperation").SelectedIndex=(int)operation;
        }
        async Task Review(GroupBoundsLayoutWindow dialog,bool applicable,string expected)
        {
            var review=Field<Button>(dialog,"GroupBoundsReview");
            await Until(()=>review.IsEnabled,"Bounds review button unavailable.");
            Click(review);
            await Until(()=>review.IsEnabled&&Field<Button>(dialog,"GroupBoundsApply").IsEnabled==applicable&&
                Field<TextBlock>(dialog,"GroupBoundsStatus").Text?.Contains(expected)==true,"Unexpected bounds review result.");
        }
        async Task Finish(GroupBoundsLayoutWindow dialog,string name)
        {
            Click(Field<Button>(dialog,name));
            await Until(()=>!dialog.IsVisible&&!_confirming&&IsEnabled,"Bounds layout dialog did not close.");
        }
        GroupBoundsRow Row(GroupBoundsLayoutWindow dialog,Guid id)=>Field<ListBox>(dialog,"GroupBoundsRows").Items.OfType<GroupBoundsRow>().Single(r=>r.Target.Id==id);

        // A mask, moving geometry from animation and parent/child world dependencies must block a whole package.
        RefreshHierarchy(selectionIds:[a.Id,mask.Id,animated.Id,parent.Id]);
        var dialog=await Open();Settings(dialog,GroupBoundsSource.Collider,GroupBoundsOperation.Left);
        await Review(dialog,false,EditorLocalization.Get("GroupBoundsBlocked"));
        if(Row(dialog,mask.Id).Blocked!="GroupBoundsMasked"||Row(dialog,animated.Id).Blocked!="GroupBoundsAnimated"||
            Row(dialog,parent.Id).Blocked!="GroupVariationHierarchy")
            throw new Exception("Ambiguous physical or hierarchical bounds were not explained.");
        await Finish(dialog,"GroupBoundsCancel");Unchanged();

        RefreshHierarchy(selectionIds:[a.Id,outside.Id]);
        dialog=await Open();Settings(dialog,GroupBoundsSource.Sprite,GroupBoundsOperation.Left);
        await Review(dialog,false,EditorLocalization.Get("GroupBoundsBlocked"));
        if(Row(dialog,outside.Id).Blocked!="GroupBoundsColliderOutside")
            throw new Exception("A collider extending beyond its sprite was silently ignored.");
        await Finish(dialog,"GroupBoundsCancel");Unchanged();

        RefreshHierarchy(selectionIds:[t1.Id,t2.Id,t3.Id]);
        dialog=await Open();Settings(dialog,GroupBoundsSource.Collider,GroupBoundsOperation.GapX);
        await Review(dialog,false,EditorLocalization.Get("GroupBoundsNoRoom"));
        await Finish(dialog,"GroupBoundsCancel");Unchanged();

        RefreshHierarchy(selectionIds:[a.Id,b.Id,c.Id]);var selection=SelectedIds();
        dialog=await Open();Settings(dialog,GroupBoundsSource.Sprite,GroupBoundsOperation.Left);
        await Review(dialog,true,EditorLocalization.Format("GroupBoundsSummary",2,0,3));
        if(Row(dialog,b.Id).Target.Region!=new TileSourceRect(8,4,8,8)||
            Row(dialog,b.Id).Target.Bounds is not {} spriteBounds||!Near(spriteBounds.Width,64)||!Near(spriteBounds.Height,128))
            throw new Exception("Sprite envelope did not include actual atlas crop, scales and rotation.");
        // One exact collider source and another operation cannot be confirmed using this sprite review.
        Field<ComboBox>(dialog,"GroupBoundsSource").SelectedIndex=(int)GroupBoundsSource.Collider;
        Click(Field<Button>(dialog,"GroupBoundsApply"));
        if(!dialog.IsVisible)throw new Exception("Changed bounds source accepted a stale review.");
        Settings(dialog,GroupBoundsSource.Sprite,GroupBoundsOperation.Left);
        await Review(dialog,true,EditorLocalization.Format("GroupBoundsSummary",2,0,3));
        Image(asset,SKColors.Yellow);await Finish(dialog,"GroupBoundsApply");
        if(StatusText.Text?.Contains(EditorLocalization.Get("GroupTransformStale"))!=true)
            throw new Exception("Changed source bytes did not invalidate sprite bounds.");
        Unchanged();File.WriteAllBytes(path,bytes);

        dialog=await Open();Settings(dialog,GroupBoundsSource.Collider,GroupBoundsOperation.Top);
        await Review(dialog,true,EditorLocalization.Format("GroupBoundsSummary",2,0,3));
        if(Row(dialog,b.Id).Target.Bounds is not {} colliderBounds||!Near(colliderBounds.Left,-14)||!Near(colliderBounds.Top,36)||
            !Near(colliderBounds.Right,6)||!Near(colliderBounds.Bottom,56)||Row(dialog,b.Id).AfterBounds is not {} aligned||!Near(aligned.Top,-15))
            throw new Exception("Collider envelope or top alignment ignored scaled local offset/rotation.");
        Settings(dialog,GroupBoundsSource.Collider,GroupBoundsOperation.GapX);
        await Review(dialog,true,EditorLocalization.Format("GroupBoundsGapResult","70"));
        var middle=Row(dialog,b.Id);
        if(middle.After is not {} future||!Near(future.PositionX,-1)||future.PositionY!=poseB.PositionY||
            middle.AfterBounds is not {} placed||!Near(placed.Left,-15)||!Near(placed.Right,5)||
            Row(dialog,a.Id).Changed||Row(dialog,c.Id).Changed)
            throw new Exception("Equal gaps use actual extents and preserve both extreme objects.");
        var rows=Field<ListBox>(dialog,"GroupBoundsRows");rows.SelectedItem=middle;
        await Until(()=>rows.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.IsEffectivelyVisible&&x.Bounds.Width>0&&x.Bounds.Height>0&&x.Text?.Contains(b.Id.ToString("D"))==true),
            "Bounds layout row did not render.");
        await Task.Delay(150);CaptureTestWindow(dialog,"studio-group-dashboard-bounds-distribute");
        await Finish(dialog,"GroupBoundsApply");var applied=_currentScene!;
        ForgeSceneEntity Entity(Guid id)=>_currentScene!.Entities.Single(e=>e.Id==id);
        var oldB=before.Entities.Single(e=>e.Id==b.Id);var newB=Entity(b.Id);var actual=ForgeSceneTransform2D.Read(newB);
        if(!Near(actual.PositionX,-1)||actual.PositionY!=poseB.PositionY||actual.ScaleX!=poseB.ScaleX||actual.ScaleY!=poseB.ScaleY||
            actual.RotationDegrees!=poseB.RotationDegrees||!newB.Components.Select(x=>x.TypeId).SequenceEqual(oldB.Components.Select(x=>x.TypeId))||
            !newB.Components.Where(x=>x.TypeId!="forge.transform2d").SequenceEqual(oldB.Components.Where(x=>x.TypeId!="forge.transform2d"))||
            !ReferenceEquals(Entity(a.Id),before.Entities.Single(e=>e.Id==a.Id))||!ReferenceEquals(Entity(c.Id),before.Entities.Single(e=>e.Id==c.Id))||
            !ReferenceEquals(Entity(other.Id),before.Entities.Single(e=>e.Id==other.Id))||!SelectedIds().SequenceEqual(selection)||
            !UndoMenu.IsEnabled||!HasChanges||!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||
            !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest)||!File.ReadAllBytes(path).SequenceEqual(bytes))
            throw new Exception("Bounds layout changed non-target fields, objects or files.");
        MoveHistory(false);Unchanged();MoveHistory(true);
        if(!ReferenceEquals(_currentScene,applied))throw new Exception("Bounds layout redo changed snapshot.");
        MoveHistory(false);Unchanged();
    }
}
