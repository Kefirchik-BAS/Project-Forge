using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;
public partial class MainWindow
{
    /// <summary>Copy full v2 light/v4 particles to existing and missing targets at exact scene limits, via actual group inspector.</summary>
    private async Task VerifyGroupEffectCopyAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent,string name) where T:Control=>
            parent.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        var material=new ForgeMaterial{Id=Guid.NewGuid(),Name="Shared lamp",Tint="#88AABB",Opacity=83};
        var project=(await _projectService.CreateAsync(root.FullName,"Effect settings copy")) with{Materials=[material]};
        await _projectService.SaveAsync(project);
        var scene=await _projectService.LoadMainSceneAsync(project);
        var sourceLight=new PointLight2D(285,73,0xF9AA27,42,110);
        var sourceParticles=new ParticleEmitterSettings(0,93,217,-30,37,-12,7,0xFEC123,2,0x10BACD,ParticleShape.Diamond);
        var oldLight=PointLight2D.Default;var oldParticles=ParticleEmitterSettings.Default;
        ForgeSceneEntity Make(string name,double x,bool active=true)=>ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=active},new ForgeTransform2D(x,18,x%360,2,1));
        ForgeSceneEntity Effects(ForgeSceneEntity e,PointLight2D? light,ParticleEmitterSettings? particles)=>
            SceneParticleEmitter.Write(SceneLighting2D.Write(e,light),particles);
        var source=Effects(Make("Twin lamp",10),sourceLight,sourceParticles);
        var replacement=SceneMaterials.Assign(SceneShadow2D.Write(Effects(Make("Twin lamp",50),oldLight,oldParticles),
            new ShadowBox2D(24,62,3,-7)),material);
        var addition=SceneBox2D.Write(Make("Add effects",90,false),new SceneBox2D(14,32,Dynamic:true));
        var overflow=Make("Extra",120);
        var filler=Enumerable.Range(0,29).Select(i=>Effects(Make("Budget "+i,200+i*10,false),
            i<13?oldLight:null,oldParticles)).ToArray();
        await _projectService.SaveSceneAsync(project,scene with{Entities=[source,replacement,addition,overflow,..filler]});
        await ShowProjectAsync(project);
        project=_currentProject!;var before=_currentScene!;
        byte[] sceneBytes=File.ReadAllBytes(before.SceneFilePath),projectBytes=File.ReadAllBytes(project.ProjectFilePath);
        var ids=new[]{source.Id,replacement.Id,addition.Id};
        void Select(params Guid[] selection)=>RefreshHierarchy(selectionIds:selection);
        void Unchanged()
        {
            if(!ReferenceEquals(before,_currentScene)||HasChanges||UndoMenu.IsEnabled||
                !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(sceneBytes)||
                !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(projectBytes))
                throw new Exception("Unapproved effect transfer changed scene, project or history.");
        }
        async Task<GroupEffectCopyWindow> Open()
        {
            await Until(()=>GroupEffectButton.IsVisible&&GroupEffectButton.IsEnabled,"Group effects unavailable.");
            Click(GroupEffectButton);
            await Until(()=>OwnedWindows.OfType<GroupEffectCopyWindow>().Any(w=>w.IsVisible),"Effect dialog unavailable.");
            var dialog=OwnedWindows.OfType<GroupEffectCopyWindow>().Single(w=>w.IsVisible);
            var choices=Find<ComboBox>(dialog,"GroupEffectSource");
            choices.SelectedItem=choices.Items.OfType<GroupEffectSource>().Single(x=>x.Id==source.Id);
            return dialog;
        }
        GroupEffectRow[] Rows(GroupEffectCopyWindow w)=>Find<ListBox>(w,"GroupEffectRows").Items.OfType<GroupEffectRow>().ToArray();
        Button Apply(GroupEffectCopyWindow w)=>Find<Button>(w,"GroupEffectApply");
        async Task Finish(GroupEffectCopyWindow w,string button)
        {
            Click(Find<Button>(w,button));
            await Until(()=>!w.IsVisible&&!_confirming&&IsEnabled,"Effect dialog did not close.");
        }

        // Direct group creation and selective editing use existing writers without touching the live scene.
        var targets=before.Entities.Where(e=>ids.Contains(e.Id)).ToArray();
        var request=new GroupEffectEditRequest(GroupEffectMode.AddMissing,sourceLight,
            GroupEffectMode.ExistingOnly,sourceParticles,GroupEffectMode.AddMissing,new ShadowBox2D(77,31,2,4),false);
        var edit=GroupEffectEditPlan.Review(before,targets,request,new HashSet<Guid>(),new HashSet<Guid>());
        var edited=edit.Scene.Entities.Single(e=>e.Id==addition.Id);
        if(!edit.CanApply||edit.Lights!=SceneLighting2D.Limit||SceneLighting2D.Read(edited)!=sourceLight||
            SceneParticleEmitter.Read(edited).HasValue||SceneShadow2D.Read(edited)!=request.Shadow||
            SceneShadow2D.Read(edit.Scene.Entities.Single(e=>e.Id==replacement.Id))!=new ShadowBox2D(24,62,3,-7)||
            !ReferenceEquals(before.Entities.Single(e=>e.Id==overflow.Id),edit.Scene.Entities.Single(e=>e.Id==overflow.Id)))
            throw new Exception("Direct group effect edit did not preserve existing data or scene scope.");
        var blockedShadow=GroupEffectEditPlan.Review(before,targets,request with{ShadowFromCollider=true},new HashSet<Guid>(),new HashSet<Guid>());
        if(blockedShadow.CanApply||!ReferenceEquals(blockedShadow.Scene,before)||
            !blockedShadow.Rows.Any(r=>r.Blocked=="GroupEffectEditNoCollider"))
            throw new Exception("Direct group effect edit did not block missing collider geometry.");
        var protectedEdit=GroupEffectEditPlan.Review(before,targets,request,new HashSet<Guid>{addition.Id},new HashSet<Guid>());
        if(protectedEdit.CanApply||!ReferenceEquals(protectedEdit.Scene,before))
            throw new Exception("Direct group effect edit changed protected entities.");
        Unchanged();

        // Two additional emitters exceed both authored limits, even though all budget fixtures are disabled.
        Select(source.Id,replacement.Id,addition.Id,overflow.Id);
        var window=await Open();
        await Until(()=>Rows(window).Length==3&&!Apply(window).IsEnabled&&
            Find<TextBlock>(window,"GroupEffectStatus").Text!.Contains(EditorLocalization.Get("LightLimit")),"Light budget not enforced.");
        Find<CheckBox>(window,"GroupEffectLight").IsChecked=false;
        await Until(()=>Rows(window).Length==3&&!Apply(window).IsEnabled&&
            Find<TextBlock>(window,"GroupEffectStatus").Text!.Contains(EditorLocalization.Get("ParticleLimit")),"Particle budget not enforced.");
        await Finish(window,"GroupEffectCancel");Unchanged();

        Select(ids);_fixedObjects.Add(replacement.Id);Select(ids);
        if(GroupEffectMenu.IsEnabled)throw new Exception("Locked group exposed effect copying.");
        _fixedObjects.Remove(replacement.Id);_hiddenObjects.Add(addition.Id);Select(ids);
        window=await Open();
        await Until(()=>Rows(window).Any(r=>r.Id==addition.Id&&r.Blocked=="GroupEffectProtected")&&!Apply(window).IsEnabled,
            "Hidden target allowed effect copying.");
        await Finish(window,"GroupEffectCancel");Unchanged();
        _hiddenObjects.Remove(addition.Id);Select(ids);

        // Independent source effect toggles: disabling particles does not remove any target particle settings.
        window=await Open();
        Find<CheckBox>(window,"GroupEffectParticles").IsChecked=false;
        await Until(()=>Rows(window).Length==2&&Rows(window).All(r=>r.CopyLight&&!r.CopyParticles&&
            r.After.Light==sourceLight&&r.Before.Particles==r.After.Particles)&&Apply(window).IsEnabled,"Selective effect preview wrong.");
        await Finish(window,"GroupEffectCancel");Unchanged();

        // Exact full-copy review has one add and one replacement, both at the actual quotas.
        window=await Open();
        await Until(()=>Rows(window).Length==2&&Rows(window).All(r=>r.After.Light==sourceLight&&r.After.Particles==sourceParticles)&&
            Rows(window).Single(r=>r.Id==addition.Id).Before==new GroupEffectValues(null,null)&&Apply(window).IsEnabled,"Full effect review wrong.");
        await Task.Delay(100);CaptureTestWindow(window,"group-effect-copy");
        _fixedObjects.Add(addition.Id);
        await Finish(window,"GroupEffectApply");Unchanged();
        _fixedObjects.Remove(addition.Id);Select(ids);

        // A linked recipient must be reported and block the whole plan before any writer is invoked.
        var linked=before.Entities.Single(e=>e.Id==addition.Id) with{PrefabInstance=new ForgePrefabInstance{PrefabId=Guid.NewGuid()}};
        var privateScene=before with{Entities=before.Entities.Select(e=>e.Id==linked.Id?linked:e).ToArray()};
        var linkedReview=GroupEffectCopyPlan.Review(privateScene,privateScene.Entities.Where(e=>ids.Contains(e.Id)).ToArray(),
            new(source.Id,true,true),new HashSet<Guid>(),new HashSet<Guid>());
        if(linkedReview.CanApply||!linkedReview.Rows.Any(r=>r.Id==linked.Id&&r.Blocked=="GroupEffectLinked"))
            throw new Exception("Linked target not blocked.");

        window=await Open();
        await Until(()=>Apply(window).IsEnabled&&Rows(window).All(r=>r.CopyLight&&r.CopyParticles),"Full effect preview unavailable.");
        await Finish(window,"GroupEffectApply");
        var after=_currentScene!;
        GroupEffectValues Values(Guid id)=>GroupEffectValues.Read(_currentScene!.Entities.Single(e=>e.Id==id));
        if(Values(addition.Id)!=new GroupEffectValues(sourceLight,sourceParticles)||Values(replacement.Id)!=Values(addition.Id)||
            !SelectedIds().ToHashSet().SetEquals(ids)||!UndoMenu.IsEnabled||!HasChanges||
            !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(sceneBytes)||
            !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(projectBytes))
            throw new Exception("Effect transfer changed scope/history or did not copy exact settings.");
        foreach(var old in before.Entities)
        {
            var next=after.Entities.Single(e=>e.Id==old.Id);
            if(old.Id!=addition.Id&&old.Id!=replacement.Id)
            {if(!ReferenceEquals(old,next))throw new Exception("Untargeted effect object changed.");continue;}
            if((next with{Components=old.Components})!=old||
                !old.Components.Where(c=>c.TypeId!=SceneLighting2D.TypeId&&c.TypeId!=SceneParticleEmitter.TypeId)
                    .SequenceEqual(next.Components.Where(c=>c.TypeId!=SceneLighting2D.TypeId&&c.TypeId!=SceneParticleEmitter.TypeId)))
                throw new Exception("Effect transfer changed independent components or object identity.");
            if(old.Id==replacement.Id&&!old.Components.Select(c=>c.TypeId).SequenceEqual(next.Components.Select(c=>c.TypeId)))
                throw new Exception("Effect replacement changed component order.");
        }
        window=await Open();
        await Until(()=>Rows(window).Length==2&&Rows(window).All(r=>!r.Changed)&&!Apply(window).IsEnabled,"No-op effect copy enabled.");
        await Finish(window,"GroupEffectCancel");
        MoveHistory(false);Unchanged();MoveHistory(true);
        if(!ReferenceEquals(after,_currentScene)||!await SaveCurrentAsync())throw new Exception("Effect redo/save failed.");
        await ShowProjectAsync(_currentProject!);
        if(Values(addition.Id)!=new GroupEffectValues(sourceLight,sourceParticles)||Values(replacement.Id)!=Values(addition.Id)||
            SceneMaterials.Read(_currentScene!.Entities.Single(e=>e.Id==replacement.Id))!=material.Id||
            SceneShadow2D.Read(_currentScene!.Entities.Single(e=>e.Id==replacement.Id))!=new ShadowBox2D(24,62,3,-7))
            throw new Exception("Effect/material/shadow roundtrip failed.");
    }
}
