using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise real group geometry transfer with a 16×16 mask, existing bodies, strict compatibility and one undo.</summary>
    private async Task VerifyGroupColliderCopyAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent,string name) where T:Control=>
            parent.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        var project=await _projectService.CreateAsync(root.FullName,"Collider geometry copy");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string mask=new string(Enumerable.Range(0,256).Select(i=>i%16<5||i/16>=11?'1':'0').ToArray());
        var geometry=new SceneBox2D(42,17,mask,2,-3,Layer:2,CollidesWith:7);
        var dynamicBox=new SceneBox2D(14,15,OffsetX:-3,OffsetY:1,Layer:3,CollidesWith:15,Dynamic:true,
            Density:2,Friction:.7,Bounce:.2,Gravity:.4,FixedRotation:true,LinearDamping:.6,AngularDamping:.8);
        var movingBox=new SceneBox2D(23,31,OffsetX:4,OffsetY:6,Layer:4,CollidesWith:3,TravelX:100,TravelSeconds:4);
        ForgeSceneEntity Make(string name,SceneBox2D? box,double x)=>
            SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},
                new ForgeTransform2D(x,18,25,2,1)),box);
        var source=Make("Source mask",geometry,10);
        var dynamic=Make("Dynamic",dynamicBox,60);
        dynamic=SceneDistanceJoint2D.Write(dynamic,new SceneDistanceJoint2D(source.Id));
        var moving=Make("Moving platform",movingBox,100);
        var oneWay=Make("One way",new SceneBox2D(20,25,OneWay:true),140);
        var trigger=Make("Trigger",new SceneBox2D(20,22,IsTrigger:true,TriggerAction:6),180);
        var missing=Make("No collider",null,220);
        var unrelated=Make("Unrelated",new SceneBox2D(10,12),260);
        await _projectService.SaveSceneAsync(project,scene with{Entities=[source,dynamic,moving,oneWay,trigger,missing,unrelated]});
        await ShowProjectAsync(project);
        var before=_currentScene!;
        var saved=File.ReadAllBytes(before.SceneFilePath);
        var ids=new[]{source.Id,dynamic.Id,moving.Id};
        void Select(params Guid[] selection)=>RefreshHierarchy(selectionIds:selection);
        void Unchanged()
        {
            if(!ReferenceEquals(before,_currentScene)||HasChanges||UndoMenu.IsEnabled||
                !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved))
                throw new Exception("Unapproved geometry operation mutated scene/history.");
        }
        async Task<GroupColliderCopyWindow> Open()
        {
            await Until(()=>GroupColliderCopyButton.IsVisible&&GroupColliderCopyButton.IsEnabled,"Group geometry command unavailable.");
            Click(GroupColliderCopyButton);
            await Until(()=>OwnedWindows.OfType<GroupColliderCopyWindow>().Any(w=>w.IsVisible),"Geometry dialog missing.");
            var dialog=OwnedWindows.OfType<GroupColliderCopyWindow>().Single(w=>w.IsVisible);
            var choices=Find<ComboBox>(dialog,"GroupColliderCopySource");
            choices.SelectedItem=choices.Items.OfType<GroupColliderCopySource>().Single(choice=>choice.Id==source.Id);
            return dialog;
        }
        GroupColliderCopyRow[] Rows(GroupColliderCopyWindow dialog)=>Find<ListBox>(dialog,"GroupColliderCopyRows").Items.OfType<GroupColliderCopyRow>().ToArray();
        async Task Finish(GroupColliderCopyWindow dialog,string button)
        {
            Click(Find<Button>(dialog,button));
            await Until(()=>!dialog.IsVisible&&!_confirming&&IsEnabled,"Geometry dialog did not finish.");
        }
        // Resize exact existing colliders, including trigger regions, without copying masks or body settings.
        var resize=GroupColliderGeometryPlan.Review([source,dynamic,moving,oneWay,trigger,missing,unrelated],
            new(true,true,150,null,2,null),new HashSet<Guid>{unrelated.Id});
        if(resize.Changes.Count!=5||resize.Skipped!=2||
            SceneBox2D.Read(resize.Changes[source.Id])!=(geometry with{Width=63,OffsetX=4})||
            SceneBox2D.Read(resize.Changes[dynamic.Id])!=(dynamicBox with{Width=21,OffsetX=-1})||
            SceneBox2D.Read(resize.Changes[trigger.Id]) is not {IsTrigger:true,TriggerAction:6,Width:30,OffsetX:2}||
            !resize.Changes[dynamic.Id].Components.Where(c=>c.TypeId!=SceneBox2D.TypeId).SequenceEqual(dynamic.Components.Where(c=>c.TypeId!=SceneBox2D.TypeId)))
            throw new Exception("Resize changed collider identity, mask, body, trigger or joint.");
        // The studio editor rejects invalid sizes, previews before/after, then commits one reversible edit.
        Select(ids);GroupPhysicsExpander.IsExpanded=true;
        Click(GroupColliderGeometryButton);
        await Until(()=>OwnedWindows.OfType<GroupColliderGeometryWindow>().Any(w=>w.IsVisible),"Geometry resize dialog missing.");
        var resizeWindow=OwnedWindows.OfType<GroupColliderGeometryWindow>().Single(w=>w.IsVisible);
        Find<ComboBox>(resizeWindow,"GroupGeometrySizeMode").SelectedIndex=1;
        Find<TextBox>(resizeWindow,"GroupGeometryWidth").Text="0";
        if(Find<Button>(resizeWindow,"GroupGeometryApply").IsEnabled)throw new Exception("Invalid resize accepted.");
        Find<TextBox>(resizeWindow,"GroupGeometryWidth").Text="150";
        Find<ComboBox>(resizeWindow,"GroupGeometryOffsetMode").SelectedIndex=1;
        Find<TextBox>(resizeWindow,"GroupGeometryX").Text="2";
        await Until(()=>Find<Button>(resizeWindow,"GroupGeometryApply").IsEnabled,"Valid geometry resize refused.");
        await Task.Delay(80);CaptureTestWindow(resizeWindow,"group-collider-resize");
        Click(Find<Button>(resizeWindow,"GroupGeometryApply"));
        await Until(()=>!resizeWindow.IsVisible&&!_confirming&&IsEnabled,"Geometry resize dialog did not finish.");
        if(!UndoMenu.IsEnabled||!HasChanges||!SelectedIds().ToHashSet().SetEquals(ids)||
            SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==source.Id))!=(geometry with{Width=63,OffsetX=4})||
            SceneBox2D.Read(_currentScene.Entities.Single(e=>e.Id==dynamic.Id))!=(dynamicBox with{Width=21,OffsetX=-1}))
            throw new Exception("Geometry resize did not commit reviewed values.");
        MoveHistory(false);Unchanged();
        GroupPhysicsExpander.IsExpanded=false;
        foreach(var blocked in new[]{(oneWay.Id,"GroupColliderCopyOneWay"),(trigger.Id,"GroupColliderCopyTrigger"),(missing.Id,"GroupColliderCopyMissing")})
        {
            Select(source.Id,dynamic.Id,blocked.Item1);
            var dialog=await Open();
            await Until(()=>Rows(dialog).Any(row=>row.Id==blocked.Item1&&row.Blocked==blocked.Item2)&&
                !Find<Button>(dialog,"GroupColliderCopyApply").IsEnabled,"Incompatible target did not block full copy.");
            await Finish(dialog,"GroupColliderCopyCancel");Unchanged();
        }
        Select(ids);_fixedObjects.Add(dynamic.Id);Select(ids);
        if(GroupColliderCopyMenu.IsEnabled)throw new Exception("Locked geometry group exposed command.");
        _fixedObjects.Remove(dynamic.Id);Select(ids);
        _hiddenObjects.Add(moving.Id);Select(ids);
        var window=await Open();
        await Until(()=>Rows(window).Any(row=>row.Id==moving.Id&&row.Blocked=="GroupColliderProtected")&&
            !Find<Button>(window,"GroupColliderCopyApply").IsEnabled,"Hidden geometry target allowed.");
        await Finish(window,"GroupColliderCopyCancel");Unchanged();
        _hiddenObjects.Remove(moving.Id);Select(ids);
        window=await Open();
        await Until(()=>Find<Button>(window,"GroupColliderCopyApply").IsEnabled&&Rows(window).Length==2&&
            Rows(window).All(row=>row.After?.Mask==mask&&row.After?.OffsetX==2&&row.After?.OffsetY==-3),"Exact geometry preview unavailable.");
        if(Find<Border>(window,"GroupColliderCopyMask").Child is not MaskSurface preview||!preview.Cells.SequenceEqual(mask))
            throw new Exception("Geometry preview did not use exact custom mask.");
        await Task.Delay(100);CaptureTestWindow(window,"group-collider-copy");
        await Finish(window,"GroupColliderCopyCancel");Unchanged();

        window=await Open();
        await Until(()=>Find<Button>(window,"GroupColliderCopyApply").IsEnabled,"Geometry preview unavailable.");
        _fixedObjects.Add(moving.Id);
        await Finish(window,"GroupColliderCopyApply");Unchanged();
        _fixedObjects.Remove(moving.Id);Select(ids);

        window=await Open();
        await Until(()=>Find<Button>(window,"GroupColliderCopyApply").IsEnabled,"Geometry preview unavailable after stale lock.");
        await Finish(window,"GroupColliderCopyApply");
        var after=_currentScene!;
        SceneBox2D Shape(Guid id)=>SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==id))!.Value;
        if(Shape(dynamic.Id)!=GroupColliderCopyPlan.WithGeometry(dynamicBox,geometry)||
            Shape(moving.Id)!=GroupColliderCopyPlan.WithGeometry(movingBox,geometry)||
            SceneDistanceJoint2D.Read(after.Entities.Single(e=>e.Id==dynamic.Id))?.Target!=source.Id||
            !SelectedIds().ToHashSet().SetEquals(ids)||!HasChanges||!UndoMenu.IsEnabled||
            !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved))
            throw new Exception("Geometry copy changed physics, joint, selection or history semantics.");
        foreach(var entity in before.Entities)
        {
            var updated=after.Entities.Single(e=>e.Id==entity.Id);
            if(entity.Id!=dynamic.Id&&entity.Id!=moving.Id)
            {if(!ReferenceEquals(entity,updated))throw new Exception("Untargeted collider changed.");}
            else if(!entity.Components.Select(c=>c.TypeId).SequenceEqual(updated.Components.Select(c=>c.TypeId))||
                !entity.Components.Where(c=>c.TypeId!=SceneBox2D.TypeId).SequenceEqual(updated.Components.Where(c=>c.TypeId!=SceneBox2D.TypeId)))
                throw new Exception("Geometry copy changed component ordering or noncollider data.");
        }
        Select(ids);window=await Open();
        await Until(()=>Rows(window).All(row=>row.Before==row.After)&&!Find<Button>(window,"GroupColliderCopyApply").IsEnabled,
            "No-op geometry copy enabled.");
        await Finish(window,"GroupColliderCopyCancel");
        MoveHistory(false);Unchanged();MoveHistory(true);
        if(!ReferenceEquals(after,_currentScene)||!await SaveCurrentAsync())throw new Exception("Geometry redo/save failed.");
        await ShowProjectAsync(_currentProject!);
        if(Shape(dynamic.Id)!=GroupColliderCopyPlan.WithGeometry(dynamicBox,geometry)||
           Shape(moving.Id)!=GroupColliderCopyPlan.WithGeometry(movingBox,geometry)||
           SceneDistanceJoint2D.Read(_currentScene!.Entities.Single(e=>e.Id==dynamic.Id))?.Target!=source.Id)
            throw new Exception("Geometry and independent physics did not round-trip.");
    }
}
