using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the actual appearance-to-painter-order route, depth/ties, protections, exact layer and material preservation.</summary>
    private async Task VerifyGroupDrawOrderAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Field<T>(Control parent,string name) where T:Control=>parent.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }

        var project=await _projectService.CreateAsync(root.FullName,"Group draw order");
        var material=new ForgeMaterial{Id=Guid.NewGuid(),Name="Amber",Tint="#FFC060",Opacity=70,Blend=1};
        project=project with{Materials=[material]};await _projectService.SaveAsync(project);
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double y,SceneSpritePresentation p,bool enabled=true)=>p.Write(
            ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=enabled},new ForgeTransform2D(0,y,17,1,1)));
        var a=SceneMaterials.Assign(Object("Amber back",100,new SceneSpritePresentation(80,90,110,-10,10,1)),material);
        // A following collider exercises exact presentation slot retention rather than canonical append.
        a=SceneBox2D.Write(a,new SceneBox2D(32,16));
        var b=Object("Selected mid",-20,new SceneSpritePresentation(100,100,100,5,-3));
        var c=Object("Front",0,new SceneSpritePresentation(100,100,100,20));
        var h=Object("Hidden highest",0,new SceneSpritePresentation(100,100,100,30));
        var z=Object("Same depth tie",-20,new SceneSpritePresentation(100,100,100,5,-3),enabled:false);
        var legacy=SceneBox2D.Write(Object("Legacy presentation",15,new SceneSpritePresentation(80,100,100)),new SceneBox2D(8,8));
        string prefab=await _projectService.CreatePrefabAsync(project,"Draw order linked",Object("Linked",0,SceneSpritePresentation.Default));
        var linked=await _projectService.InstantiateLinkedPrefabAsync(project,prefab);
        await _projectService.SaveSceneAsync(project,SceneDepthSort.Write(scene with{Entities=[c,a,h,b,z,linked,legacy]},true));
        await ShowProjectAsync(project);project=_currentProject!;var before=_currentScene!;
        _hiddenObjects.Add(h.Id);
        byte[] manifest=File.ReadAllBytes(project.ProjectFilePath),saved=File.ReadAllBytes(before.SceneFilePath);
        void Unchanged()
        {
            if(!ReferenceEquals(before,_currentScene)||UndoMenu.IsEnabled||HasChanges||!File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest)||
                !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved))
                throw new Exception("Unconfirmed draw order edited scene, history or project material library.");
        }

        GroupDrawOrderRow Row(GroupDrawOrderWindow dialog,Guid id)=>Field<ListBox>(dialog,"GroupDrawOrderBefore").Items.OfType<GroupDrawOrderRow>().Single(r=>r.Id==id);
        async Task<GroupDrawOrderWindow> OpenDirect()
        {
            OnGroupDrawOrderClick(this,new RoutedEventArgs());
            await Until(()=>OwnedWindows.OfType<GroupDrawOrderWindow>().Any(w=>w.IsVisible),"Draw order window did not open.");
            var opened=OwnedWindows.OfType<GroupDrawOrderWindow>().Single(w=>w.IsVisible);
            await Until(()=>Field<ListBox>(opened,"GroupDrawOrderBefore").Items.OfType<GroupDrawOrderRow>().Count()==before.Entities.Length,
                "Exact draw-order rows were not ready.");
            return opened;
        }
        async Task Finish(GroupDrawOrderWindow dialog,string name)
        {
            Click(Field<Button>(dialog,name));
            await Until(()=>!dialog.IsVisible&&!_confirming&&IsEnabled,"Draw order window did not close.");
        }

        RefreshHierarchy(selectionIds:[a.Id,linked.Id]);
        var dialog=await OpenDirect();
        if(Row(dialog,linked.Id).Blocked!="GroupDrawOrderLinked"||Field<Button>(dialog,"GroupDrawOrderApply").IsEnabled)
            throw new Exception("Linked instance drawing layer was not protected.");
        await Finish(dialog,"GroupDrawOrderCancel");Unchanged();
        RefreshHierarchy(selectionIds:[a.Id,h.Id]);
        dialog=await OpenDirect();
        if(Row(dialog,h.Id).Blocked!="GroupDrawOrderProtected"||Field<Button>(dialog,"GroupDrawOrderApply").IsEnabled)
            throw new Exception("Hidden target was not protected.");
        await Finish(dialog,"GroupDrawOrderCancel");Unchanged();

        RefreshHierarchy(selectionIds:[a.Id,b.Id,legacy.Id]);var selection=SelectedIds();
        Click(GroupAppearanceButton);
        await Until(()=>OwnedWindows.OfType<GroupAppearanceWindow>().Any(w=>w.IsVisible),"Group appearance did not open.");
        var appearance=OwnedWindows.OfType<GroupAppearanceWindow>().Single(w=>w.IsVisible);
        var launch=Field<Button>(appearance,"GroupAppearanceDrawOrder");
        Field<TextBox>(appearance,"GroupAppearanceOpacity").Text="55";
        await Until(()=>!launch.IsEnabled,"Draw order route would discard an appearance draft.");
        Field<TextBox>(appearance,"GroupAppearanceOpacity").Text="";
        await Until(()=>launch.IsEnabled,"Draw order route unavailable after clearing the draft.");
        Click(launch);
        await Until(()=>!appearance.IsVisible&&OwnedWindows.OfType<GroupDrawOrderWindow>().Any(w=>w.IsVisible),
            "Empty appearance review did not open the actual draw order route.");
        dialog=OwnedWindows.OfType<GroupDrawOrderWindow>().Single(w=>w.IsVisible);
        var ordered=SceneSpritePresentation.DrawOrder(before.Entities,true).Select(e=>e.Id).ToArray();
        if(!Field<ListBox>(dialog,"GroupDrawOrderBefore").Items.OfType<GroupDrawOrderRow>().Select(r=>r.Id).SequenceEqual(ordered)||
            Row(dialog,b.Id).BeforeRank>=Row(dialog,z.Id).BeforeRank||Row(dialog,z.Id).Enabled||
            Row(dialog,h.Id).BeforeVisibleRank is not null||Row(dialog,a.Id).Material!=material.Id||
            Field<TextBlock>(dialog,"GroupDrawOrderDepth").Text!=EditorLocalization.Get("GroupDrawOrderDepthOn"))
            throw new Exception("Exact painter order did not honor real depth ties, hidden state or material identity.");
        // A preset fills the layer request only; it must not perform an authoring edit.
        Click(Field<Button>(dialog,"GroupDrawOrderPresetForeground"));
        await Until(()=>Row(dialog,a.Id).AfterLayer==10&&Row(dialog,b.Id).AfterLayer==10&&Row(dialog,legacy.Id).AfterLayer==10,"Ready layer preset did not fill the review.");
        Unchanged();
        var mode=Field<ComboBox>(dialog,"GroupDrawOrderMode");var number=Field<TextBox>(dialog,"GroupDrawOrderValue");
        mode.SelectedIndex=(int)GroupDrawOrderMode.Shift;number.Text="2000";
        await Until(()=>!Field<Button>(dialog,"GroupDrawOrderApply").IsEnabled&&
            Field<TextBlock>(dialog,"GroupDrawOrderStatus").Text?.Contains(EditorLocalization.Get("GroupDrawOrderRange"))==true,
            "Out-of-range layer translation did not block the entire group.");
        mode.SelectedIndex=(int)GroupDrawOrderMode.Behind;
        await Until(()=>Row(dialog,a.Id).AfterLayer==-16&&Row(dialog,b.Id).AfterLayer==-1&&Row(dialog,legacy.Id).AfterLayer==-6,
            "Behind operation did not retain the selected layer difference.");
        mode.SelectedIndex=(int)GroupDrawOrderMode.Front;
        await Until(()=>Row(dialog,a.Id).AfterLayer==31&&Row(dialog,b.Id).AfterLayer==46&&Row(dialog,legacy.Id).AfterLayer==41&&
            Field<Button>(dialog,"GroupDrawOrderApply").IsEnabled,"Front operation ignored hidden highest layer or failed to preserve differences.");
        var oldA=before.Entities.Single(e=>e.Id==a.Id);var oldB=before.Entities.Single(e=>e.Id==b.Id);
        var oldLegacy=before.Entities.Single(e=>e.Id==legacy.Id);
        var expectedOrder=SceneSpritePresentation.DrawOrder(before.Entities.Select(e=>e.Id==a.Id?
            (SceneSpritePresentation.Read(e)!.Value with{RenderLayer=31}).Write(e):e.Id==b.Id?
            (SceneSpritePresentation.Read(e)!.Value with{RenderLayer=46}).Write(e):e.Id==legacy.Id?
            (SceneSpritePresentation.Read(e)!.Value with{RenderLayer=41}).Write(e):e),true).Select(e=>e.Id).ToArray();
        var beforeList=Field<ListBox>(dialog,"GroupDrawOrderBefore");var afterList=Field<ListBox>(dialog,"GroupDrawOrderAfter");
        if(!afterList.Items.OfType<GroupDrawOrderRow>().Select(r=>r.Id).SequenceEqual(expectedOrder)||
            Row(dialog,h.Id).AfterVisibleRank is not null||Row(dialog,a.Id).AfterVisibleRank!=4||Row(dialog,b.Id).AfterVisibleRank!=6||Row(dialog,legacy.Id).AfterVisibleRank!=5)
            throw new Exception("Proposed painter order differs from shared editor order.");
        var target=Row(dialog,b.Id);beforeList.SelectedItem=target;
        beforeList.ScrollIntoView(target);afterList.ScrollIntoView(target);
        bool Visible(ListBox list)=>list.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.IsEffectivelyVisible&&
            x.Bounds.Width>0&&x.Bounds.Height>0&&x.Text==b.Id.ToString("D"));
        await Until(()=>Visible(beforeList)&&Visible(afterList),"Actual before/after painter rows were not both visible.");
        await Task.Delay(150);CaptureTestWindow(dialog,"studio-group-dashboard-draw-order");
        await Finish(dialog,"GroupDrawOrderApply");var applied=_currentScene!;
        ForgeSceneEntity Entity(Guid id)=>_currentScene!.Entities.Single(e=>e.Id==id);
        var newA=Entity(a.Id);var newB=Entity(b.Id);var newLegacy=Entity(legacy.Id);
        if(SceneSpritePresentation.Read(newA)!=(SceneSpritePresentation.Read(oldA)!.Value with{RenderLayer=31})||
            SceneSpritePresentation.Read(newB)!=(SceneSpritePresentation.Read(oldB)!.Value with{RenderLayer=46})||
            SceneSpritePresentation.Read(newLegacy)!=(SceneSpritePresentation.Read(oldLegacy)!.Value with{RenderLayer=41})||
            oldLegacy.Components.Single(x=>x.TypeId==SceneSpritePresentation.TypeId).SchemaVersion!=1||
            newLegacy.Components.Single(x=>x.TypeId==SceneSpritePresentation.TypeId).SchemaVersion!=2||
            !newLegacy.Components.Select(x=>x.TypeId).SequenceEqual(oldLegacy.Components.Select(x=>x.TypeId))||
            !newLegacy.Components.Where(x=>x.TypeId!=SceneSpritePresentation.TypeId).SequenceEqual(oldLegacy.Components.Where(x=>x.TypeId!=SceneSpritePresentation.TypeId))||
            SceneMaterials.Read(newA)!=material.Id||!newA.Components.Select(c=>c.TypeId).SequenceEqual(oldA.Components.Select(c=>c.TypeId))||
            !newA.Components.Where(x=>x.TypeId!=SceneSpritePresentation.TypeId).SequenceEqual(oldA.Components.Where(x=>x.TypeId!=SceneSpritePresentation.TypeId))||
            newA.Components.Single(x=>x.TypeId==SceneSpritePresentation.TypeId).SchemaVersion!=oldA.Components.Single(x=>x.TypeId==SceneSpritePresentation.TypeId).SchemaVersion||
            !_currentScene.Entities.Select(e=>e.Id).SequenceEqual(before.Entities.Select(e=>e.Id))||
            !ReferenceEquals(Entity(c.Id),before.Entities.Single(e=>e.Id==c.Id))||!ReferenceEquals(Entity(h.Id),before.Entities.Single(e=>e.Id==h.Id))||
            !SelectedIds().SequenceEqual(selection)||!UndoMenu.IsEnabled||!HasChanges||
            !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest)||!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved))
            throw new Exception("Layer editing changed raw entity order, unrelated appearance/materials, other components or files.");
        MoveHistory(false);Unchanged();MoveHistory(true);
        if(!ReferenceEquals(_currentScene,applied))throw new Exception("Painter order redo changed reviewed snapshot.");
        MoveHistory(false);Unchanged();_hiddenObjects.Remove(h.Id);
    }
}
