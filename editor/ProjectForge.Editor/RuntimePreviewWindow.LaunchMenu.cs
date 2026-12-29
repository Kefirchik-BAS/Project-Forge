using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    /// <summary>Actual standalone entry: inspect every local slot before native world, graph or packaged behaviour starts.</summary>
    internal static Window OpenStandaloneLaunch(string path,Action<RuntimePreviewWindow> showGame,string? saveRoot=null,bool allowPackagedCSharp=false)
    {
        var (project,catalog)=Task.Run(async()=>
        {
            var service=new ProjectService();
            var manifest=await service.OpenAsync(path);
            var levels=await service.LoadSceneCatalogAsync(manifest);
            ProjectService.ValidateSceneTransitions(levels);
            return (manifest,levels);
        }).GetAwaiter().GetResult();
        var appData=saveRoot??Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        const int autoIndex=CheckpointSaveStore.SlotCount;
        var stores=new CheckpointSaveStore?[autoIndex+1];
        if(Path.IsPathFullyQualified(appData))
        {
            for(int i=0;i<autoIndex;i++)stores[i]=new(appData,project.ProjectId,i+1);
            stores[autoIndex]=CheckpointSaveStore.Autosave(appData,project.ProjectId);
        }

        CheckpointSlotReview? Review(int index)
        {
            try{return stores[index]?.Review();}
            catch(Exception error)when(IsSaveError(error)){return null;}
        }
        CheckpointSlotReview?[] ReviewAll()=>Enumerable.Range(0,stores.Length).Select(Review).ToArray();
        bool Compatible(CheckpointSlotReview? review)
        {
            if(review?.Save is not {} saved)return false;
            try{_=GameCheckpointPersistence.Restore(project.ProjectId,catalog,saved);return true;}
            catch(Exception error)when(IsSaveError(error)){return false;}
        }

        var start=catalog.SingleOrDefault(scene=>scene.SceneId==project.DefaultScene)??throw new InvalidDataException("Missing startup scene.");
        var startBriefing=SceneGameBriefing.Read(start);
        var reviews=ReviewAll();
        bool HasPrior()=>reviews.Any(review=>review is not {Occupied:false});
        // Only an authored startup briefing or existing save invokes the prelaunch chooser.
        if(!HasPrior()&&!startBriefing.HasContent)
            return OpenGame(path,saveRoot,allowPackagedCSharp,expectedProjectId:project.ProjectId,persistPlayerOptions:true,
                briefingReview:GameBriefingReview.Capture(start,null));
        // Keep any nonempty/unreadable autoslot visible by default; otherwise offer a useful manual save.
        int initialSelection=autoIndex;
        if(reviews[autoIndex] is {Occupied:false})
        {
            int compatible=Array.FindIndex(reviews,0,autoIndex,Compatible);
            int occupied=Array.FindIndex(reviews,0,autoIndex,review=>review is not {Occupied:false});
            initialSelection=compatible>=0?compatible:occupied>=0?occupied:autoIndex;
        }

        string L(string key)=>EditorLocalization.Get(key);
        var window=new Window
        {
            Title=ReadGameDisplayName(project.Name)??L("RuntimePreviewWindowTitle"),
            Width=560,Height=390,MinWidth=360,MinHeight=300,WindowStartupLocation=WindowStartupLocation.CenterScreen
        };
        var selector=new ComboBox{Name="GameLaunchSlotChoice",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=Enumerable.Range(1,autoIndex).Select(slot=>EditorLocalization.Format("GameSaveSlot",slot))
                .Append(L("GameAutosaveSlot")).ToArray(),SelectedIndex=initialSelection};
        var heading=new TextBlock{Name="GameLaunchHeading",FontSize=21,FontWeight=FontWeight.Bold};
        var selectLabel=new TextBlock{Text=L("GameLaunchSelectSlot")};
        var startText=new TextBlock{Name="GameLaunchStartBriefing",TextWrapping=TextWrapping.Wrap};
        var continueText=new TextBlock{Name="GameLaunchContinueBriefing",TextWrapping=TextWrapping.Wrap};
        var explanation=new TextBlock{Text=L("GameLaunchHelp"),TextWrapping=TextWrapping.Wrap};
        var summary=new TextBlock{Name="GameLaunchSaveSummary",TextWrapping=TextWrapping.Wrap};
        var autoSummary=new TextBlock{Name="GameLaunchAutoSummary",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="GameLaunchStatus",TextWrapping=TextWrapping.Wrap};
        var proceed=new Button{Name="GameLaunchContinue",Content=L("GameLaunchContinue")};
        var fresh=new Button{Name="GameLaunchNew",Content=L("GameNewSession")};
        var cancel=new Button{Name="GameLaunchCancel",Content=L("Cancel"),IsCancel=true};
        var help=new Button{Name="GameLaunchControlsHelp",Content=L("GameControlsTitle")};
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        foreach(var button in new[]{help,cancel,fresh,proceed}){button.Margin=new Thickness(0,0,8,4);buttons.Children.Add(button);}
        var content=new StackPanel{Spacing=10,Children={heading,startText,selectLabel,selector,summary,autoSummary,continueText,explanation,status}};
        var layout=new DockPanel{Margin=new Thickness(16),LastChildFill=true};
        DockPanel.SetDock(buttons,Dock.Bottom);layout.Children.Add(buttons);layout.Children.Add(new ScrollViewer{Content=content});window.Content=layout;
        bool launching=false,helpOpen=false;
        int Selected()=>selector.SelectedIndex is >=0 and <= autoIndex?selector.SelectedIndex:autoIndex;
        bool AutoAvailable()=>stores[autoIndex] is null||reviews[autoIndex] is not null;
        ForgeSceneManifest? SelectedScene(int index)=>Compatible(reviews[index])&&reviews[index]?.Save is {} saved
            ? catalog.SingleOrDefault(scene=>scene.SceneId==saved.SceneId):null;
        void Refresh()
        {
            int index=Selected();var review=reviews[index];bool prior=HasPrior();
            heading.Text=L(prior?"GameLaunchTitle":"GameBriefingStartTitle");
            fresh.Content=L(prior?"GameNewSession":"GameBriefingStartAction");
            selector.IsVisible=selectLabel.IsVisible=summary.IsVisible=explanation.IsVisible=proceed.IsVisible=prior;
            startText.IsVisible=startBriefing.HasContent;
            startText.Text=EditorLocalization.Format("GameBriefingStartSection",GameControlsWindow.Caption(start.Name))+"\n"+startBriefing.Describe();
            var resumed=SelectedScene(index);var savedBriefing=resumed is null?new SceneGameBriefing():SceneGameBriefing.Read(resumed);
            continueText.IsVisible=prior&&resumed is not null&&resumed.SceneId!=start.SceneId&&savedBriefing.HasContent;
            continueText.Text=resumed is null?"":EditorLocalization.Format("GameBriefingContinueSection",GameControlsWindow.Caption(resumed.Name))+"\n"+savedBriefing.Describe();
            summary.Text=review is not null?DescribeSlot(review,project.ProjectId,catalog,index==autoIndex):L("GameSlotUnavailable");
            autoSummary.IsVisible=prior&&index!=autoIndex&&reviews[autoIndex] is not {Occupied:false};
            autoSummary.Text=reviews[autoIndex] is {} automatic
                ? EditorLocalization.Format("GameLaunchAutoReview",DescribeSlot(automatic,project.ProjectId,catalog,true))
                : EditorLocalization.Format("GameLaunchAutoReview",L("GameSlotUnavailable"));
            bool available=AutoAvailable();
            proceed.IsEnabled=!launching&&!helpOpen&&available&&Compatible(review);
            fresh.IsEnabled=!launching&&!helpOpen&&available;
            selector.IsEnabled=!launching&&!helpOpen;
            cancel.IsEnabled=!launching;
            if(!available)status.Text=L("GameLaunchUnreadable");
        }
        void Launch(bool resume)
        {
            if(launching||helpOpen||(resume?!proceed.IsEnabled:!fresh.IsEnabled))return;
            int index=Selected();bool prior=HasPrior();var resumeScene=resume?SelectedScene(index):null;
            launching=true;Refresh();status.Text="";
            try
            {
                // First-start briefing also proves that no new manual slot appeared while the player was reading.
                if(!prior)
                    for(int i=0;i<autoIndex;i++)
                        if(stores[i] is {} emptyStore&&reviews[i] is {} emptyReview)_=emptyStore.RequireCurrentReview(emptyReview);
                // Starting any world may eventually publish an autosave; recheck it even when a manual slot is selected.
                CheckpointSlotReview? autoCurrent=null;
                if(stores[autoIndex] is {} autoStore)
                    autoCurrent=autoStore.RequireCurrentReview(reviews[autoIndex]??throw new InvalidDataException(L("GameLaunchUnreadable")));
                CheckpointSlotReview? selected=index==autoIndex?autoCurrent:null;
                if(index!=autoIndex&&stores[index] is {} manualStore&&reviews[index] is {} before)
                    selected=manualStore.RequireCurrentReview(before);
                CheckpointSave? initial=resume?selected?.Save??throw new InvalidDataException(L("GameSlotUnreadable")):null;
                var game=OpenGame(path,saveRoot,allowPackagedCSharp,initial,project.ProjectId,persistPlayerOptions:true,
                    briefingReview:GameBriefingReview.Capture(start,resumeScene));
                try{showGame(game);window.Close();}
                catch{game.Close();throw;}
            }
            catch(CheckpointSlotChangedException){reviews=ReviewAll();status.Text=L("GameSlotChanged");}
            catch(Exception error)when(IsSaveError(error))
            {reviews=ReviewAll();status.Text=EditorLocalization.Format("GameLoadFailed",error.Message);}
            finally{launching=false;if(window.IsVisible)Refresh();}
        }
        selector.SelectionChanged+=(_,_)=>{status.Text="";Refresh();};
        help.Click+=async(_,_)=>
        {
            if(launching||helpOpen)return;
            helpOpen=true;help.IsEnabled=false;Refresh();
            try
            {
                // Compile only the authored saved graph catalog for its registered input metadata; no graph is run.
                var graphs=await ProjectService.LoadSceneGraphsAsync(project,catalog);
                if(!window.IsVisible)return;
                var sections=new List<GameControlsWindow.Section>{GameControlsWindow.FromScene(
                    L("GameNewSession")+" · "+GameControlsWindow.Caption(start.Name),start,graphs.GetValueOrDefault(start.SceneId))};
                var selected=reviews[Selected()];
                if(Compatible(selected)&&selected?.Save is {} saved&&saved.SceneId!=start.SceneId&&catalog.SingleOrDefault(scene=>scene.SceneId==saved.SceneId) is {} target)
                    sections.Add(GameControlsWindow.FromScene(L("GameLaunchContinue")+" · "+GameControlsWindow.Caption(target.Name),target,graphs.GetValueOrDefault(target.SceneId)));
                await new GameControlsWindow(sections.ToArray()).ShowDialog(window);
            }
            catch(Exception error)when(IsSaveError(error)||error is ProjectForge.VisualLogic.GraphDiagnosticException){if(window.IsVisible)status.Text=L("GameControlsUnavailable");}
            finally{helpOpen=false;help.IsEnabled=true;if(window.IsVisible)Refresh();}
        };
        proceed.Click+=(_,_)=>Launch(true);
        fresh.Click+=(_,_)=>Launch(false);
        cancel.Click+=(_,_)=>window.Close();
        window.Opened+=(_,_)=>cancel.Focus();
        Refresh();return window;
    }
}
