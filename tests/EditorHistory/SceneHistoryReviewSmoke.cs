using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the actual scene timeline menu, exact snapshots/selection and ordinary saved/redo-branch semantics.</summary>
    private async Task VerifySceneHistoryReviewAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent,string name) where T:Control=>
            parent.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        var project=await _projectService.CreateAsync(root.FullName,"Scene history review");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var a=new ForgeSceneEntity{Id=Guid.NewGuid(),Name="A"};
        var b=new ForgeSceneEntity{Id=Guid.NewGuid(),Name="B"};
        var c=new ForgeSceneEntity{Id=Guid.NewGuid(),Name="C"};
        await _projectService.SaveSceneAsync(project,scene with{Entities=[a,b]});
        await ShowProjectAsync(project);
        var baseline=_currentScene!;
        var aa=baseline.Entities.Single(e=>e.Id==a.Id) with{Name="A renamed"};
        var bb=baseline.Entities.Single(e=>e.Id==b.Id);
        RefreshHierarchy(a.Id);
        RememberScene();_currentScene=baseline with{Entities=[aa,bb,c]};var first=_currentScene;
        RefreshHierarchy(c.Id);
        RememberScene();_currentScene=first with{Entities=[c,aa]};var second=_currentScene;
        RefreshHierarchy(a.Id);
        if(!await SaveCurrentAsync())throw new Exception("History fixture save failed.");
        byte[] saved=File.ReadAllBytes(second.SceneFilePath);
        RememberScene();_currentScene=ProjectService.RenameScene(SceneMovementKeys.Write(second,"IJKL"),"Third edit");
        var third=_currentScene;RefreshHierarchy(c.Id);

        void Bytes()
        {
            if(!saved.SequenceEqual(File.ReadAllBytes(baseline.SceneFilePath)))
                throw new Exception("History review implicitly rewrote saved scene.");
        }
        void State(ForgeSceneManifest expected,Guid selected,bool dirty)
        {
            if(!ReferenceEquals(expected,_currentScene)||!SelectedIds().SequenceEqual([selected])||HasChanges!=dirty)
                throw new Exception("History jump lost exact scene, selection or saved marker.");
            Bytes();
        }
        async Task<SceneHistoryReviewWindow> Open()
        {
            SceneHistoryReviewMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(()=>OwnedWindows.OfType<SceneHistoryReviewWindow>().Any(w=>w.IsVisible),"Scene history did not open.");
            return OwnedWindows.OfType<SceneHistoryReviewWindow>().Single(w=>w.IsVisible);
        }
        SceneHistoryRow[] Rows(SceneHistoryReviewWindow window)=>Find<ListBox>(window,"SceneHistoryRows").Items.OfType<SceneHistoryRow>().ToArray();
        async Task Finish(SceneHistoryReviewWindow window,string button)
        {
            Click(Find<Button>(window,button));
            await Until(()=>!window.IsVisible&&!_confirming&&IsEnabled,"Scene history did not close.");
        }
        async Task Select(SceneHistoryReviewWindow window,int index)
        {
            Find<ListBox>(window,"SceneHistoryRows").SelectedItem=Rows(window).Single(row=>row.Index==index);
            await Until(()=>Find<Button>(window,"SceneHistoryMove").IsEnabled,"History destination unavailable.");
        }
        var window=await Open();var rows=Rows(window);
        if(rows.Length!=4||rows[0].Delta is not null||rows[0].Relative!=-3||
            rows[1].Delta is not {Added:1,Removed:0,Changed:1,OrderChanged:false}||
            rows[2].Delta is not {Added:0,Removed:1,Changed:0,OrderChanged:true}||!rows[2].Saved||
            rows[3].Delta is not {Added:0,Removed:0,Changed:0,NameChanged:true,SettingsChanged:true}||
            !rows[3].Current||rows[3].Saved||Find<Button>(window,"SceneHistoryMove").IsEnabled)
            throw new Exception("History rows invented/missed differences or saved/current markers.");
        await Task.Delay(120);CaptureTestWindow(window,"scene-history-review");
        await Select(window,0);await Finish(window,"SceneHistoryCancel");State(third,c.Id,true);

        window=await Open();await Select(window,0);await Finish(window,"SceneHistoryMove");
        State(baseline,a.Id,true);
        if(UndoMenu.IsEnabled||!RedoMenu.IsEnabled)throw new Exception("Multi-step undo did not preserve redo.");
        window=await Open();rows=Rows(window);
        if(!rows[0].Current||rows[2].Relative!=2||!rows[2].Saved)throw new Exception("Redo timeline reversed or lost saved marker.");
        await Select(window,2);await Finish(window,"SceneHistoryMove");State(second,a.Id,false);
        MoveHistory(true);State(third,c.Id,true);MoveHistory(false);State(second,a.Id,false);

        window=await Open();await Select(window,1);await Finish(window,"SceneHistoryMove");State(first,c.Id,true);
        RememberScene();_currentScene=first with{Entities=[aa,bb]};var branch=_currentScene;RefreshHierarchy(a.Id);
        if(RedoMenu.IsEnabled)throw new Exception("New edit did not discard old redo branch.");
        window=await Open();rows=Rows(window);
        if(rows.Length!=3||rows.Any(r=>r.Saved)||!rows[2].Current||
            rows[2].Delta is not {Added:0,Removed:1,Changed:0})
            throw new Exception("History branch retained abandoned snapshots or false saved marker.");
        await Select(window,0);
        RefreshHierarchy(b.Id); // Deliberately change selection after review.
        await Finish(window,"SceneHistoryMove");State(branch,b.Id,true);
        if(StatusText.Text?.Contains(EditorLocalization.Get("SceneHistoryChanged"))!=true)
            throw new Exception("Stale selection review was not refused.");
        window=await Open();await Select(window,0);
        _history.Record((branch,SelectedIds()));UpdateHistoryMenu(); // Same scene, different history revision.
        await Finish(window,"SceneHistoryMove");State(branch,b.Id,true);
        if(StatusText.Text?.Contains(EditorLocalization.Get("SceneHistoryChanged"))!=true)
            throw new Exception("Stale history revision was not refused.");
    }
}
