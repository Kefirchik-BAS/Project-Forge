using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise independent materialization and the exact known-writer policy without creating native windows.</summary>
    internal static async Task<ForgeSceneEntity> VerifyEncounterCopyPolicyCoreForSmoke(ProjectService service,
        ForgeProjectManifest project, ForgeSceneManifest scene)
    {
        // Independent materialization retains motion/activation but must not reuse the original NPC's output.
        var encounter=new SceneDecorBehaviour("encounter",70,120,ApproachSpeed:100,DetectionRadius:180,StopDistance:24,
            ActivationKey:"Npc.Active",StateKey:"Npc.State",Route:"100,0;-80,60",RoutePingPong:true);
        var npc=encounter.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="NPC",Enabled=true},
            new ForgeTransform2D(100,0,0,1,1)));
        var expected=encounter with{StateKey=""};
        var singleCopy=CopyObjects([npc]).Single();
        var movedCopy=CopyObjects([npc],(0d,0d),preserveEncounterOutput:true).Single();
        var npcFixture=scene with{Entities=[npc]};
        var npcSelection=new HashSet<Guid>{npc.Id};
        var sourceCheck=ObjectArrayPlan.CheckSources(npcFixture,npcSelection,new HashSet<Guid>());
        if(sourceCheck is not null)throw new Exception("NPC array source rejected: "+sourceCheck);
        var npcArray=ObjectArrayPlan.Create(ObjectArrayPlan.Review(npcFixture,npcSelection,new("1","3","40","0",ObjectArrayPattern.Line),sourceCheck));
        if(singleCopy.Id==npc.Id||SceneDecorBehaviour.Read(singleCopy)!=expected||SceneDecorBehaviour.Read(movedCopy)!=encounter||npcArray.Length!=2||
            npcArray.Any(c=>c.Id==npc.Id||SceneDecorBehaviour.Read(c)!=expected)||SceneDecorBehaviour.Read(npc)!=encounter)
            throw new Exception("Encounter copy did not isolate its output while preserving movement and activation.");
        string npcPrefab=await service.CreatePrefabAsync(project,"NPC output source",npc);
        var independent=await service.PreparePrefabPlacementAsync(project,npcPrefab,false);
        var linked=await service.PreparePrefabPlacementAsync(project,npcPrefab,true);
        var legacyNpc=await service.InstantiatePrefabAsync(project,npcPrefab);
        if(SceneDecorBehaviour.Read(independent.Copies.Single())!=expected||
            SceneDecorBehaviour.Read((await service.InstantiatePrefabEntitiesAsync(project,npcPrefab)).Single())!=expected||
            SceneDecorBehaviour.Read(legacyNpc)!=expected||SceneDecorBehaviour.Read(linked.Copies.Single())!=encounter||
            linked.Copies.Single().PrefabInstance is null||SceneDecorBehaviour.Read((await service.ReadPrefabEntitiesAsync(project,npcPrefab)).Single())!=encounter)
            throw new Exception("Encounter prefab policy changed the source/link or shared an independent output.");
        if(!EncounterCopyPolicy.CanPreserveCutOutput([npc],[])||EncounterCopyPolicy.CanPreserveCutOutput([npc],[npc])||
            !EncounterCopyPolicy.ConflictingOutputs([encounter,encounter]).SetEquals(new[]{"Npc.State"})||
            !EncounterCopyPolicy.ConflictingOutputs([encounter],new[]{"Npc.State"}).Contains("Npc.State")||
            EncounterCopyPolicy.ConflictingOutputs([encounter,expected]).Count!=0)
            throw new Exception("Encounter exact known writer census incorrect.");
        // The compiled key census distinguishes reads and event subscriptions from actual writes.
        var graph=SceneGraphDraft.Create("NPC output census",[]);
        var message=graph.Document.Nodes.Single(n=>n.NodeTypeId==ProjectForge.VisualLogic.GraphNodeTypes.Message).Id;
        var end=graph.Document.Nodes.Single(n=>n.NodeTypeId==ProjectForge.VisualLogic.GraphNodeTypes.End).Id;
        if(graph.Compile().SessionWriteKeys.Length!=0)throw new Exception("Read-only graph reports a writer.");
        var write=graph.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.CommandSessionInt,500,130);
        graph.SetProperties(write,"Npc.State",null,9,sessionOperation:"set");
        graph.Connect(message,"out",write);
        graph.Connect(write,"out",end);
        if(!graph.Compile().SessionWriteKeys.SequenceEqual(new[]{"Npc.State"})||
            !EncounterCopyPolicy.ConflictingOutputs([encounter],graph.Compile().SessionWriteKeys).Contains("Npc.State"))
            throw new Exception("Actual compiled writer is absent from conflict protection.");
        return npc;
    }

    /// <summary>Verify actual native runtime output conflict protection, independently of the array dialog.</summary>
    private static void VerifyEncounterCopyRuntimeForSmoke(DirectoryInfo root,ForgeSceneEntity npc)
    {
        // Start a real world from two authored entities with the same output. Both follow their own routes.
        // The observer stays outside both routes. Only the Box2D profile needs a dynamic player.
        var actor=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Player",Enabled=true},new ForgeTransform2D(-500,0,0,1,1));
        if(Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D")=="1")
            actor=SceneBox2D.Write(actor,new SceneBox2D(4,4,Dynamic:true));
        var oldDuplicate=ForgeSceneTransform2D.Write(npc with{Id=Guid.NewGuid()},new ForgeTransform2D(300,0,0,1,1));
        using(var world=EngineRuntimeService.StartScene(root.FullName,[actor,npc,oldDuplicate],actor,60,"WASD",
            session:ProjectForge.VisualLogic.GraphSessionState.FromValues([new("Npc.Active",1),new("Npc.State",77)])))
        {
            world.SetPaused(true);world.Step();
            var warnings=world.DrainBehaviourDiagnostics().Where(d=>d.Callback=="Configuration").ToArray();
            if(world.SessionState.Read("Npc.State")!=77||warnings.Length!=2||
                warnings.Select(d=>d.Entity.Value).ToHashSet().SetEquals(new[]{npc.Id,oldDuplicate.Id})==false||
                world.CaptureSnapshot().Single(e=>e.Id==npc.Id).Transform.PositionX<=100||
                world.CaptureSnapshot().Single(e=>e.Id==oldDuplicate.Id).Transform.PositionX<=300)
                throw new Exception("Ambiguous encounter outputs were not suppressed independently of real NPC movement.");
        }
    }

    /// <summary>Run only the changed NPC authoring and native paths in the focused Windows profile.</summary>
    private async Task VerifyEncounterCopyAndRuntimeAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"NPC independent routes");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var npc=await VerifyEncounterCopyPolicyCoreForSmoke(_projectService,project,scene);
        VerifyEncounterCopyRuntimeForSmoke(root,npc);
    }

    /// <summary>Exercise the actual edit-menu array dialog, complete branch remapping and single history operation.</summary>
    private async Task VerifyObjectArrayAsync(DirectoryInfo root)
    {
        static void Click(Control control, RoutedEvent routed) => control.RaiseEvent(new RoutedEventArgs(routed));
        static T Find<T>(Control parent, string name) where T : Control =>
            parent.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Until(Func<bool> done, string message)
        {
            for (int i = 0; i < 250; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(message);
        }
        var project = await _projectService.CreateAsync(root.FullName, "Object array");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var a = SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Group root" },
            new ForgeTransform2D(10, 20, 15, 1, 2)), new SceneBox2D(20, 30, Dynamic:true));
        var b = SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Child", ParentId = a.Id },
            new ForgeTransform2D(25, 30, -12, 2, 1)), new SceneBox2D(22, 30));
        a = SceneLighting2D.Write(SceneDistanceJoint2D.Write(a, new SceneDistanceJoint2D(b.Id)), PointLight2D.Default);
        await _projectService.SaveSceneAsync(project, scene with { Entities = [a, b] });
        await ShowProjectAsync(project);
        var before = _currentScene!;
        var saved = File.ReadAllBytes(before.SceneFilePath);
        var ids = new[] { a.Id, b.Id };
        if (ObjectArrayPlan.CheckSources(before, ids.ToHashSet(), new HashSet<Guid> { a.Id }) != "ObjectArrayBindings")
            throw new Exception("Graph references were not protected.");
        // All patterns share the same identity and budget validation, and exact original-relative offsets.
        var border=ObjectArrayPlan.Cells(new("3","4","80","60",ObjectArrayPattern.Border));
        var checker=ObjectArrayPlan.Cells(new("3","4","80","60",ObjectArrayPattern.Checkerboard));
        var staggered=ObjectArrayPlan.Cells(new("3","4","80","60",ObjectArrayPattern.Staggered));
        var line=ObjectArrayPlan.Cells(new("ignored","4","-25","20",ObjectArrayPattern.Line));
        var ring=ObjectArrayPlan.Cells(new("ignored","4","100","ignored",ObjectArrayPattern.Ring));
        if(border is not {Length:9}||border.Any(c=>c.Row==1&&c.Column is 1 or 2)||
            checker is not {Length:5}||checker.Any(c=>(c.Row+c.Column)%2!=0)||
            staggered is not {Length:11}||!staggered.Contains(new ObjectArrayCell(1,0,40,60))||
            line is not {Length:3}||line[^1]!=new ObjectArrayCell(0,3,-75,60)||
            ring is not {Length:3}||!ring.SequenceEqual(new[]{new ObjectArrayCell(0,1,-100,100),
                new ObjectArrayCell(0,2,-200,0),new ObjectArrayCell(0,3,-100,-100)})||
            ObjectArrayPlan.Cells(new("1","4","0","0",ObjectArrayPattern.Line)) is not null||
            ObjectArrayPlan.Cells(new("1","4","-100","0",ObjectArrayPattern.Ring)) is not null)
            throw new Exception("Object array pattern offsets are not exact.");
        var triangle=ObjectArrayPlan.Cells(new("3","4","80","60",ObjectArrayPattern.Triangle));
        var arc=ObjectArrayPlan.Cells(new("ignored","3","100","-180",ObjectArrayPattern.Arc));
        var jitterRequest=new ObjectArrayRequest("3","4","-80","60",ObjectArrayPattern.Jitter,"1234","25");
        var jitter=ObjectArrayPlan.Cells(jitterRequest);
        if(triangle is not {Length:8}||!triangle.Contains(new ObjectArrayCell(1,0,40,60))||
            !triangle.Contains(new ObjectArrayCell(2,1,160,120))||
            arc is not {Length:2}||!arc.SequenceEqual(new[]{new ObjectArrayCell(0,1,-100,-100),new ObjectArrayCell(0,2,-200,0)})||
            jitter is not {Length:11}||!jitter.SequenceEqual(ObjectArrayPlan.Cells(jitterRequest)!)||
            jitter.SequenceEqual(ObjectArrayPlan.Cells(jitterRequest with{Seed="1235"})!)||
            jitter.Any(cell=>Math.Abs(cell.X+cell.Column*80)>20.000000001||Math.Abs(cell.Y-cell.Row*60)>15.000000001)||
            ObjectArrayPlan.Cells(jitterRequest with{JitterPercent="46"}) is not null||
            ObjectArrayPlan.Cells(jitterRequest with{Seed="-1"}) is not null||
            ObjectArrayPlan.Cells(new("5","3","80","60",ObjectArrayPattern.Triangle)) is not null||
            ObjectArrayPlan.Cells(new("ignored","3","100","360",ObjectArrayPattern.Arc)) is not null)
            throw new Exception("Triangle, arc or deterministic scatter geometry is incorrect.");
        var circleReview=ObjectArrayPlan.Review(before,ids.ToHashSet(),new("1","4","100","0",ObjectArrayPattern.Ring),null);
        var circleCopies=ObjectArrayPlan.Create(circleReview);
        if(!circleReview.CanApply||circleCopies.Length!=6||circleCopies.Select(e=>e.Id).Distinct().Count()!=6||
            circleCopies.Chunk(2).Any(pair=>pair[1].ParentId!=pair[0].Id||SceneDistanceJoint2D.Read(pair[0])?.Target!=pair[1].Id))
            throw new Exception("Ring placement lost independent branch identities.");
        var npc=await VerifyEncounterCopyPolicyCoreForSmoke(_projectService,project,before);
        VerifyEncounterCopyRuntimeForSmoke(root,npc);
        void Budget(ForgeSceneEntity source, string error)
        {
            var fixture = before with { Entities = [source] };
            var selected = new HashSet<Guid> { source.Id };
            var request = new ObjectArrayRequest("2", "17", "30", "30");
            var review = ObjectArrayPlan.Review(fixture, selected, request,
                ObjectArrayPlan.CheckSources(fixture, selected, new HashSet<Guid>()));
            if (review.Error != error) throw new Exception("Array failed to enforce " + error + ": " + review.Error);
        }
        var budgetObject = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Budget", Enabled = false };
        Budget(SceneShadow2D.Write(budgetObject, ShadowBox2D.Default), "ShadowLimit");
        Budget(SceneParticleEmitter.Write(budgetObject, ProjectForge.Gameplay.ParticleEmitterSettings.Default), "ParticleLimit");
        var external = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Outside" };
        var externalScene = before with { Entities = [SceneDistanceJoint2D.Write(before.Entities[0], new SceneDistanceJoint2D(external.Id)), before.Entities[1], external] };
        if (ObjectArrayPlan.CheckSources(externalScene, ids.ToHashSet(), new HashSet<Guid>()) != "ObjectArrayExternalJoint")
            throw new Exception("External joint was not protected.");
        void Select() => RefreshHierarchy(selectionIds: ids);
        void Unchanged()
        {
            if (!ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled || HasChanges ||
                !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved))
                throw new Exception("Array preview changed authored scene, history or source.");
        }
        async Task<ObjectArrayWindow> Open()
        {
            Click(ObjectArrayMenu, MenuItem.ClickEvent);
            await Until(() => OwnedWindows.OfType<ObjectArrayWindow>().Any(w => w.IsVisible), "Array dialog unavailable.");
            return OwnedWindows.OfType<ObjectArrayWindow>().Single(w => w.IsVisible);
        }
        async Task CloseDialog(ObjectArrayWindow dialog, string button)
        {
            Click(Find<Button>(dialog, button), Button.ClickEvent);
            await Until(() => !dialog.IsVisible && !_confirming && IsEnabled, "Array dialog did not finish.");
        }
        RefreshHierarchy(a.Id);
        var dialog = await Open();
        await Until(() => !Find<Button>(dialog, "ObjectArrayApply").IsEnabled, "Incomplete branch allowed.");
        await CloseDialog(dialog, "ObjectArrayCancel"); Unchanged();
        Select();
        _fixedObjects.Add(a.Id); Select();
        if (ObjectArrayMenu.IsEnabled) throw new Exception("Locked array allowed.");
        _fixedObjects.Remove(a.Id); Select();
        dialog = await Open();
        Find<TextBox>(dialog, "ObjectArrayRows").Text = "32";
        Find<TextBox>(dialog, "ObjectArrayColumns").Text = "32";
        await Until(() => !Find<Button>(dialog, "ObjectArrayApply").IsEnabled, "Array object limit missed.");
        Find<TextBox>(dialog, "ObjectArrayRows").Text = "2";
        Find<TextBox>(dialog, "ObjectArrayColumns").Text = "9";
        await Until(() => !Find<Button>(dialog, "ObjectArrayApply").IsEnabled &&
            Find<TextBlock>(dialog, "ObjectArrayStatus").Text == EditorLocalization.Get("LightLimit"), "Array light budget missed.");
        Find<TextBox>(dialog, "ObjectArrayColumns").Text = "3";
        Find<TextBox>(dialog, "ObjectArrayStepX").Text = "10000";
        await Until(() => !Find<Button>(dialog, "ObjectArrayApply").IsEnabled &&
            Find<TextBlock>(dialog, "ObjectArrayStatus").Text == EditorLocalization.Get("ObjectArrayBounds"), "Array bounds missed.");
        Find<TextBox>(dialog, "ObjectArrayStepX").Text = "-75";
        Find<TextBox>(dialog, "ObjectArrayStepY").Text = "80,5";
        await Until(() => Find<Button>(dialog, "ObjectArrayApply").IsEnabled &&
            Find<ListBox>(dialog, "ObjectArrayPreview").Items.OfType<ObjectArrayRow>().Any(row => row.Pose.PositionX == -140 && row.Pose.PositionY == 100.5),
            "Exact array preview unavailable.");
        var preview = Find<ListBox>(dialog, "ObjectArrayPreview").Items.OfType<ObjectArrayRow>().ToArray();
        if (preview.Length != 10) throw new Exception("Array preview count incorrect.");
        await Task.Delay(100);
        CaptureTestWindow(dialog, "object-array-preview");
        await CloseDialog(dialog, "ObjectArrayCancel"); Unchanged();

        dialog=await Open();
        Find<ComboBox>(dialog,"ObjectArrayPattern").SelectedIndex=(int)ObjectArrayPattern.Jitter;
        Find<TextBox>(dialog,"ObjectArraySeed").Text="345";
        Find<TextBox>(dialog,"ObjectArrayJitter").Text="30";
        var previewRows=Find<ListBox>(dialog,"ObjectArrayPreview");
        await Until(()=>previewRows.Items.OfType<ObjectArrayRow>().Count()==6&&
            Find<Button>(dialog,"ObjectArrayApply").IsEnabled,"Jitter preview unavailable.");
        await Task.Delay(50);
        var firstJitter=previewRows.Items.OfType<ObjectArrayRow>().ToArray();
        Click(Find<Button>(dialog,"ObjectArraySeedNext"),Button.ClickEvent);
        await Until(()=>previewRows.Items.OfType<ObjectArrayRow>().Count()==6&&!firstJitter.Select(row=>row.Pose)
            .SequenceEqual(previewRows.Items.OfType<ObjectArrayRow>().Select(row=>row.Pose)),"Seed preview not refreshed.");
        var secondJitter=previewRows.Items.OfType<ObjectArrayRow>().ToArray();
        if(firstJitter.Length!=6||secondJitter.Length!=6||firstJitter.Select(row=>row.Pose).SequenceEqual(secondJitter.Select(row=>row.Pose))||
            Find<TextBox>(dialog,"ObjectArraySeed").Text!="346"||!Find<Button>(dialog,"ObjectArrayApply").IsEnabled)
            throw new Exception("Seed variant did not update the exact preview.");
        await Task.Delay(80);CaptureTestWindow(dialog,"object-array-jitter");
        await CloseDialog(dialog,"ObjectArrayApply");
        var placed=_currentScene!.Entities.Skip(2).ToArray();
        if(placed.Length!=secondJitter.Length||!placed.Select(ForgeSceneTransform2D.Read).SequenceEqual(secondJitter.Select(row=>row.Pose))||
            placed.Chunk(2).Any(pair=>pair[1].ParentId!=pair[0].Id||SceneDistanceJoint2D.Read(pair[0])?.Target!=pair[1].Id))
            throw new Exception("Jitter placement differed from reviewed geometry or internal links.");
        MoveHistory(false);Unchanged();Select();

        dialog = await Open();
        await Until(() => Find<Button>(dialog, "ObjectArrayApply").IsEnabled, "Ordinary array unavailable.");
        _fixedObjects.Add(a.Id); // Simulate authoring state changing while the modal review is open.
        await CloseDialog(dialog, "ObjectArrayApply"); Unchanged();
        _fixedObjects.Remove(a.Id); Select();

        dialog = await Open();
        await Until(() => Find<Button>(dialog, "ObjectArrayApply").IsEnabled, "Ordinary array unavailable after stale review.");
        await CloseDialog(dialog, "ObjectArrayApply");
        var copies = _currentScene!.Entities.Skip(2).ToArray();
        if (copies.Length != 6 || copies.Select(e => e.Id).Distinct().Count() != 6 ||
            copies.Any(e => ids.Contains(e.Id)) || !_currentScene.Entities.Take(2).SequenceEqual(before.Entities) ||
            !SelectedIds().ToHashSet().SetEquals(copies.Select(e => e.Id)))
            throw new Exception("Array IDs, originals or selection changed.");
        foreach (var pair in copies.Chunk(2))
        {
            var pa = ForgeSceneTransform2D.Read(pair[0]); var pb = ForgeSceneTransform2D.Read(pair[1]);
            if (pair[0].ParentId is not null || pair[1].ParentId != pair[0].Id ||
                SceneDistanceJoint2D.Read(pair[0])?.Target != pair[1].Id ||
                pb.PositionX - pa.PositionX != 15 || pb.PositionY - pa.PositionY != 10 ||
                pa.RotationDegrees != 15 || pb.RotationDegrees != -12)
                throw new Exception("Array pose or internal link was not preserved.");
        }
        if (!HasChanges || !UndoMenu.IsEnabled || !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved))
            throw new Exception("Array did not create an unsaved atomic edit.");
        var after = _currentScene;
        MoveHistory(false); Unchanged();
        MoveHistory(true);
        if (!ReferenceEquals(after, _currentScene)) throw new Exception("Array redo did not restore exact draft.");
        if (!await SaveCurrentAsync()) throw new Exception("Array normal save failed.");
        await ShowProjectAsync(_currentProject!);
        if (!_currentScene!.Entities.Select(entity => entity.Id).SequenceEqual(after!.Entities.Select(entity => entity.Id)) ||
            !_currentScene.Entities.Skip(2).Chunk(2).All(pair => pair[1].ParentId == pair[0].Id &&
                SceneDistanceJoint2D.Read(pair[0])?.Target == pair[1].Id))
            throw new Exception("Array UUIDs and internal links failed save/reopen.");
    }
}
