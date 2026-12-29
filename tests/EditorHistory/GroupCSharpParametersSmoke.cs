using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace ProjectForge.Editor;
public partial class MainWindow
{
    /// <summary>Copy only marked same-class authored values through the actual group editor, no code build/load or source writes.</summary>
    private async Task VerifyGroupCSharpParametersAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control owner,string name) where T:Control=>
            owner.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        var project=await _projectService.CreateAsync(root.FullName,"Group CSharp parameter copy");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        string codePath=Path.Combine(directory,"Scripts","Actor.cs");
        File.WriteAllText(codePath,"using ProjectForge.GameSdk;\nnamespace Game; public sealed class Actor : GameBehaviour, IGraphIntSignalReceiver { public bool ReceiveGraphIntSignal(string signal,int value)=>false; }\n");
        byte[] sourceBytes=File.ReadAllBytes(codePath);
        const string className="Game.Actor";
        SceneCSharpBehaviour Binding(string name,string text,bool bridge=false)
        {
            if(!SceneCSharpBehaviour.TryParseParameters(text,out var values))throw new Exception("Invalid group fixture values.");
            return new(name,values,bridge);
        }
        ForgeSceneEntity Make(string name,SceneCSharpBehaviour? binding,bool enabled=true)=>SceneCSharpBehaviour.Write(
            ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=enabled},new ForgeTransform2D(10,20,30,1,2)),binding);
        var source=Make("Twin",Binding(className,"Speed=37\nspeed=-5\nMode=3"));
        var first=SceneLighting2D.Write(Make("Twin",Binding(className,"Speed=1\nspeed=99\nKeep=9",true)),PointLight2D.Default);
        var second=Make("V1",new SceneCSharpBehaviour(className));
        var wrong=Make("Different case",Binding("Game.actor","Speed=1"));
        var disabled=Make("Disabled",Binding(className,"Speed=1"),false);
        var capacity=Make("Full",Binding(className,string.Join("\n",Enumerable.Range(0,16).Select(i=>"P"+i+"="+i))));
        var missing=Make("Unbound",null);
        var hidden=Make("Hidden",Binding(className,"Speed=0"));
        await _projectService.SaveSceneAsync(project,scene with{Entities=[source,first,second,wrong,disabled,capacity,missing,hidden]});
        var otherScene=await _projectService.CreateSceneAsync(project,"Saved binding reference");
        var remote=Make("Twin",Binding(className,"Speed=88",true));
        var remoteWrong=Make("Twin",Binding("Game.actor","Speed=404"));
        await _projectService.SaveSceneAsync(project,otherScene with{Entities=[remote,remoteWrong]});
        byte[] otherSceneBytes=File.ReadAllBytes(otherScene.SceneFilePath);
        await ShowProjectAsync(project);
        project=_currentProject!;var before=_currentScene!;
        byte[] sceneBytes=File.ReadAllBytes(before.SceneFilePath),projectBytes=File.ReadAllBytes(project.ProjectFilePath);
        var ids=new[]{source.Id,first.Id,second.Id};
        void Select(params Guid[] selection)=>RefreshHierarchy(selectionIds:selection);
        void Unchanged()
        {
            if(!ReferenceEquals(before,_currentScene)||UndoMenu.IsEnabled||HasChanges||_bindingBusy||_boundPreviewBusy||_runtimeService is not null||
                !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(sceneBytes)||
                !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(projectBytes)||!File.ReadAllBytes(codePath).SequenceEqual(sourceBytes))
                throw new Exception("Unapproved group parameter copy changed scene, source or execution state.");
        }
        async Task<GroupParameterCopyWindow> Open()
        {
            await Until(()=>GroupParameterButton.IsVisible&&GroupParameterButton.IsEnabled,"Group parameter tool unavailable.");
            Click(GroupParameterButton);
            await Until(()=>OwnedWindows.OfType<GroupParameterCopyWindow>().Any(w=>w.IsVisible),"Group parameter dialog missing.");
            var dialog=OwnedWindows.OfType<GroupParameterCopyWindow>().Single(w=>w.IsVisible);
            var choices=Find<ComboBox>(dialog,"GroupParameterSource");
            choices.SelectedItem=choices.Items.OfType<GroupParameterSource>().Single(x=>x.Id==source.Id);
            return dialog;
        }
        CheckBox Key(GroupParameterCopyWindow w,string key)=>Find<WrapPanel>(w,"GroupParameterKeys").Children.OfType<CheckBox>().Single(x=>x.Tag as string==key);
        GroupParameterRow[] Rows(GroupParameterCopyWindow w)=>Find<ListBox>(w,"GroupParameterRows").Items.OfType<GroupParameterRow>().ToArray();
        Button Apply(GroupParameterCopyWindow w)=>Find<Button>(w,"GroupParameterApply");
        async Task Finish(GroupParameterCopyWindow w,string button)
        {
            Click(Find<Button>(w,button));await Until(()=>!w.IsVisible&&!_confirming&&!_bindingBusy&&IsEnabled,"Group parameter dialog did not close.");
        }

        async Task<CSharpBindingUsageWindow> OpenUsages(Guid origin)
        {
            Select(origin);
            await Until(()=>FindBoundCSharpUsages.IsEffectivelyVisible&&FindBoundCSharpUsages.IsEnabled,"C# usage action unavailable.");
            Click(FindBoundCSharpUsages);
            await Until(()=>OwnedWindows.OfType<CSharpBindingUsageWindow>().Any(w=>w.IsVisible),"C# usage dialog missing.");
            return OwnedWindows.OfType<CSharpBindingUsageWindow>().Single(w=>w.IsVisible);
        }
        CSharpBindingUsage[] Uses(CSharpBindingUsageWindow w)=>Find<ListBox>(w,"BoundUsageRows").Items.OfType<CSharpBindingUsage>().ToArray();
        async Task<CSharpBindingUsage> FindUsage(CSharpBindingUsageWindow w,Guid id)
        {
            Find<TextBox>(w,"BoundUsageSearch").Text=id.ToString("D");
            await Until(()=>Uses(w) is [var row]&&row.EntityId==id,"C# usage exact UUID search missing.");
            var item=Uses(w).Single();Find<ListBox>(w,"BoundUsageRows").SelectedItem=item;return item;
        }
        async Task FinishUsage(CSharpBindingUsageWindow w,string button)
        {
            Click(Find<Button>(w,button));
            await Until(()=>!w.IsVisible&&!_bindingUsagesBusy&&IsEnabled,"C# usage dialog did not close.");
        }

        // Every incompatible selected recipient blocks the full copy, even with another compatible target.
        foreach(var blocked in new[]{(wrong.Id,"GroupParameterClass"),(disabled.Id,"GroupParameterIneligible"),
            (capacity.Id,"GroupParameterLimit"),(missing.Id,"GroupParameterMissing")})
        {
            Select(source.Id,first.Id,blocked.Item1);
            var w=await Open();Key(w,"Speed").IsChecked=true;
            await Until(()=>Rows(w).Any(r=>r.Id==blocked.Item1&&r.Blocked==blocked.Item2)&&!Apply(w).IsEnabled,
                "Incompatible group target allowed "+blocked.Item2);
            await Finish(w,"GroupParameterCancel");Unchanged();
        }
        Select(ids);_fixedObjects.Add(first.Id);Select(ids);
        if(GroupParameterMenu.IsEnabled)throw new Exception("Locked group parameter command enabled.");
        _fixedObjects.Remove(first.Id);_hiddenObjects.Add(hidden.Id);Select(source.Id,first.Id,hidden.Id);
        var dialog=await Open();Key(dialog,"Speed").IsChecked=true;
        await Until(()=>Rows(dialog).Any(r=>r.Id==hidden.Id&&r.Blocked=="GroupParameterProtected")&&!Apply(dialog).IsEnabled,"Hidden group target was allowed.");
        await Finish(dialog,"GroupParameterCancel");Unchanged();
        _hiddenObjects.Remove(hidden.Id);

        var linked=before.Entities.Single(e=>e.Id==second.Id) with{PrefabInstance=new ForgePrefabInstance{PrefabId=Guid.NewGuid()}};
        var privateScene=before with{Entities=before.Entities.Select(e=>e.Id==linked.Id?linked:e).ToArray()};
        var linkedReview=GroupParameterCopyPlan.Review(privateScene,privateScene.Entities.Where(e=>ids.Contains(e.Id)).ToArray(),
            new(source.Id,["Speed"]),new HashSet<Guid>(),new HashSet<Guid>());
        if(linkedReview.CanApply||!linkedReview.Rows.Any(r=>r.Id==linked.Id&&r.Blocked=="GroupParameterLinked"))
            throw new Exception("Linked target not blocked.");

        Select(ids);dialog=await Open();
        if(Apply(dialog).IsEnabled||Key(dialog,"Speed").IsChecked==true)throw new Exception("Parameter copy opted in automatically.");
        Key(dialog,"Speed").IsChecked=true;Key(dialog,"Mode").IsChecked=true;
        await Until(()=>Rows(dialog).Length==2&&Rows(dialog).All(r=>r.Changed)&&Apply(dialog).IsEnabled&&
            Rows(dialog).Single(r=>r.Id==first.Id).After=="Keep=9, Mode=3, Speed=37, speed=99"&&
            Rows(dialog).Single(r=>r.Id==second.Id).After=="Mode=3, Speed=37","Exact subset preview incorrect.");
        await Task.Delay(100);CaptureTestWindow(dialog,"group-csharp-parameters");
        await Finish(dialog,"GroupParameterCancel");Unchanged();

        dialog=await Open();Key(dialog,"Speed").IsChecked=true;
        await Until(()=>Apply(dialog).IsEnabled,"Parameter review unavailable.");
        Key(dialog,"Speed").IsChecked=false;Click(Apply(dialog));
        await Until(()=>dialog.IsVisible&&!Apply(dialog).IsEnabled,"Cleared markings accepted old transaction.");
        Key(dialog,"Speed").IsChecked=true;await Until(()=>Apply(dialog).IsEnabled,"Parameter review unavailable after clearing.");
        _fixedObjects.Add(second.Id);await Finish(dialog,"GroupParameterApply");Unchanged();
        _fixedObjects.Remove(second.Id);Select(ids);

        dialog=await Open();Key(dialog,"Speed").IsChecked=true;Key(dialog,"Mode").IsChecked=true;
        await Until(()=>Apply(dialog).IsEnabled&&Rows(dialog).Length==2,"Final parameter review unavailable.");
        await Finish(dialog,"GroupParameterApply");
        var after=_currentScene!;
        var expectedA=Binding(className,"Keep=9\nMode=3\nSpeed=37\nspeed=99",true);
        var expectedB=Binding(className,"Mode=3\nSpeed=37");
        void Verify(ForgeSceneManifest actual)
        {
            var a=actual.Entities.Single(e=>e.Id==first.Id);var b=actual.Entities.Single(e=>e.Id==second.Id);
            if(!SceneCSharpBehaviour.Equivalent(SceneCSharpBehaviour.Read(a),expectedA)||
                !SceneCSharpBehaviour.Equivalent(SceneCSharpBehaviour.Read(b),expectedB)||
                a.Components.Single(c=>c.TypeId==SceneCSharpBehaviour.TypeId).SchemaVersion!=3||
                b.Components.Single(c=>c.TypeId==SceneCSharpBehaviour.TypeId).SchemaVersion!=2||
                SceneLighting2D.Read(a)!=PointLight2D.Default)
                throw new Exception("Group parameters, graph bridge or independent component incorrect.");
        }
        Verify(after);
        if(!SelectedIds().ToHashSet().SetEquals(ids)||!UndoMenu.IsEnabled||!HasChanges||
            !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(sceneBytes)||
            !File.ReadAllBytes(codePath).SequenceEqual(sourceBytes))
            throw new Exception("Group parameter transaction changed files or selection.");
        foreach(var old in before.Entities)
        {
            var updated=after.Entities.Single(e=>e.Id==old.Id);
            if(old.Id!=first.Id&&old.Id!=second.Id)
            {if(!ReferenceEquals(old,updated))throw new Exception("Unselected binding changed.");continue;}
            if((updated with{Components=old.Components})!=old||
                !old.Components.Select(c=>c.TypeId).SequenceEqual(updated.Components.Select(c=>c.TypeId))||
                !old.Components.Where(c=>c.TypeId!=SceneCSharpBehaviour.TypeId).SequenceEqual(updated.Components.Where(c=>c.TypeId!=SceneCSharpBehaviour.TypeId)))
                throw new Exception("Parameter copy altered component slots, pose or identity.");
        }
        // Find references combines the live unsaved draft with exact saved references from other scenes.
        var usage=await OpenUsages(source.Id);
        var expectedUsages=new[]{source.Id,first.Id,second.Id,disabled.Id,capacity.Id,hidden.Id,remote.Id};
        if(!Uses(usage).Select(row=>row.EntityId).ToHashSet().SetEquals(expectedUsages)||Uses(usage).Length!=expectedUsages.Length||
            Uses(usage).Any(row=>row.Binding.ClassName!=className)||Uses(usage).Single(row=>row.EntityId==remote.Id).Current)
            throw new Exception("C# usage class casing or exact identities incorrect.");
        var draftUsage=await FindUsage(usage,first.Id);
        if(!draftUsage.Current||!SceneCSharpBehaviour.Equivalent(draftUsage.Binding,expectedA)||!Find<Button>(usage,"BoundUsageGo").IsEnabled||
            !(Find<SelectableTextBlock>(usage,"BoundUsageDetail").Text??"").Contains(first.Id.ToString("D")))
            throw new Exception("C# usage read saved rather than current draft or omitted exact UUID.");
        var disabledUsage=await FindUsage(usage,disabled.Id);
        if(disabledUsage.Enabled||!disabledUsage.Current||!(Find<SelectableTextBlock>(usage,"BoundUsageDetail").Text??"").Contains(EditorLocalization.Get("BoundUsageDisabled")))
            throw new Exception("C# usage omitted disabled authored reference.");
        await FinishUsage(usage,"BoundUsageGo");
        if(_selectedEntityId!=disabled.Id||!ReferenceEquals(after,_currentScene)||!HasChanges)
            throw new Exception("C# usage live navigation modified draft or selected wrong entity.");
        usage=await OpenUsages(source.Id);
        var savedUsage=await FindUsage(usage,remote.Id);
        if(savedUsage.Current||savedUsage.SceneId!=otherScene.SceneId||!SceneCSharpBehaviour.Equivalent(savedUsage.Binding,SceneCSharpBehaviour.Read(remote))||
            Find<Button>(usage,"BoundUsageGo").IsEnabled||!(Find<SelectableTextBlock>(usage,"BoundUsageDetail").Text??"").Contains(EditorLocalization.Get("BoundUsageSaveBeforeGo")))
            throw new Exception("C# usage cross-scene navigation did not require a clean draft.");
        CaptureTestWindow(usage,"csharp-binding-usage-dirty");
        Click(Find<Button>(usage,"BoundUsageGo"));await Task.Delay(50);
        if(!usage.IsVisible||!ReferenceEquals(after,_currentScene)||!HasChanges)throw new Exception("C# usage dirty navigation was accepted.");
        await FinishUsage(usage,"BoundUsageClose");
        if(!ReferenceEquals(after,_currentScene)||!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(sceneBytes)||
            !File.ReadAllBytes(otherScene.SceneFilePath).SequenceEqual(otherSceneBytes)||!File.ReadAllBytes(codePath).SequenceEqual(sourceBytes))
            throw new Exception("C# usage review changed authored files.");
        Select(ids);

        dialog=await Open();Key(dialog,"Speed").IsChecked=true;Key(dialog,"Mode").IsChecked=true;
        await Until(()=>Rows(dialog).Length==2&&Rows(dialog).All(r=>!r.Changed)&&!Apply(dialog).IsEnabled,"No-op group parameter copy enabled.");
        await Finish(dialog,"GroupParameterCancel");
        MoveHistory(false);Unchanged();MoveHistory(true);
        if(!ReferenceEquals(after,_currentScene)||!await SaveCurrentAsync())throw new Exception("Group parameter redo/save failed.");
        await ShowProjectAsync(_currentProject!);Verify(_currentScene!);
        var cleanBefore=_currentScene!;byte[] cleanSceneBytes=File.ReadAllBytes(cleanBefore.SceneFilePath);
        usage=await OpenUsages(first.Id);
        savedUsage=await FindUsage(usage,remote.Id);
        if(!Find<Button>(usage,"BoundUsageGo").IsEnabled||savedUsage.Current||HasChanges)
            throw new Exception("C# usage saved navigation remained disabled after Save.");
        CaptureTestWindow(usage,"csharp-binding-usage-clean");
        await FinishUsage(usage,"BoundUsageGo");
        if(_currentScene?.SceneId!=otherScene.SceneId||_selectedEntityId!=remote.Id||HasChanges||
            !File.ReadAllBytes(cleanBefore.SceneFilePath).SequenceEqual(cleanSceneBytes)||
            !File.ReadAllBytes(otherScene.SceneFilePath).SequenceEqual(otherSceneBytes)||
            !SceneCSharpBehaviour.Equivalent(SceneCSharpBehaviour.Read(_currentScene!.Entities.Single(e=>e.Id==remote.Id)),SceneCSharpBehaviour.Read(remote)))
            throw new Exception("C# usage clean navigation changed files or selected wrong persisted reference.");
        if(!File.ReadAllBytes(codePath).SequenceEqual(sourceBytes)||_runtimeService is not null)
            throw new Exception("Parameter copy modified or loaded source.");
    }
}
