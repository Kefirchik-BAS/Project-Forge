using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    /// <summary>Actual standalone entry: inspect the old autoslot before any native world, graph or packaged behaviour starts.</summary>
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
        CheckpointSaveStore? store=Path.IsPathFullyQualified(appData)?CheckpointSaveStore.Autosave(appData,project.ProjectId):null;
        CheckpointSlotReview? Review()
        {
            try{return store?.Review();}
            catch(Exception error)when(IsSaveError(error)){return null;}
        }

        var reviewed=Review();
        // Preserve the usual immediate first launch. A known unreadable slot is not treated as empty.
        if(reviewed is {Occupied:false})
            return OpenGame(path,saveRoot,allowPackagedCSharp,expectedProjectId:project.ProjectId,persistPlayerOptions:true);

        string L(string key)=>EditorLocalization.Get(key);
        var window=new Window
        {
            Title=ReadGameDisplayName(project.Name)??L("RuntimePreviewWindowTitle"),
            Width=560,Height=330,MinWidth=360,MinHeight=260,WindowStartupLocation=WindowStartupLocation.CenterScreen
        };
        var summary=new TextBlock{Name="GameLaunchSaveSummary",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="GameLaunchStatus",TextWrapping=TextWrapping.Wrap};
        var proceed=new Button{Name="GameLaunchContinue",Content=L("GameLaunchContinue")};
        var fresh=new Button{Name="GameLaunchNew",Content=L("GameNewSession")};
        var cancel=new Button{Name="GameLaunchCancel",Content=L("Cancel"),IsCancel=true};
        var help=new Button{Name="GameLaunchControlsHelp",Content=L("GameControlsTitle")};
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        foreach(var button in new[]{help,cancel,fresh,proceed}){button.Margin=new Thickness(0,0,8,4);buttons.Children.Add(button);}
        var content=new StackPanel{Spacing=10,Children={
            new TextBlock{Text=L("GameLaunchTitle"),FontSize=21,FontWeight=FontWeight.Bold},
            summary,new TextBlock{Text=L("GameLaunchHelp"),TextWrapping=TextWrapping.Wrap},status}};
        var layout=new DockPanel{Margin=new Thickness(16),LastChildFill=true};
        DockPanel.SetDock(buttons,Dock.Bottom);layout.Children.Add(buttons);layout.Children.Add(new ScrollViewer{Content=content});window.Content=layout;
        bool launching=false,helpOpen=false;
        void Refresh()
        {
            summary.Text=reviewed is {} review?DescribeSlot(review,project.ProjectId,catalog,true):L("GameSlotUnavailable");
            bool compatible=false;
            if(reviewed?.Save is {} save)
            {
                try{_=GameCheckpointPersistence.Restore(project.ProjectId,catalog,save);compatible=true;}
                catch(Exception error)when(IsSaveError(error)){}
            }
            proceed.IsEnabled=!launching&&compatible;
            fresh.IsEnabled=!launching&&(reviewed is not null||store is null);
            cancel.IsEnabled=!launching;
            if(reviewed is null&&store is not null)
                status.Text=L("GameLaunchUnreadable");
        }
        void Launch(bool resume)
        {
            if(launching||helpOpen||(resume?!proceed.IsEnabled:!fresh.IsEnabled))return;
            launching=true;Refresh();status.Text="";
            try
            {
                CheckpointSave? initial=null;
                if(reviewed is {} before&&store is not null)
                {
                    var current=store.RequireCurrentReview(before);
                    if(resume)initial=current.Save??throw new InvalidDataException(L("GameSlotUnreadable"));
                }
                else if(store is not null)
                    throw new InvalidDataException(L("GameLaunchUnreadable"));
                var game=OpenGame(path,saveRoot,allowPackagedCSharp,initial,project.ProjectId,persistPlayerOptions:true);
                try{showGame(game);window.Close();}
                catch{game.Close();throw;}
            }
            catch(CheckpointSlotChangedException){reviewed=Review();status.Text=L("GameSlotChanged");}
            catch(Exception error)when(IsSaveError(error))
            { reviewed=Review();status.Text=EditorLocalization.Format("GameLoadFailed",error.Message); }
            finally{launching=false;if(window.IsVisible)Refresh();}
        }
        help.Click+=async(_,_)=>
        {
            if(launching||helpOpen)return;
            helpOpen=true;help.IsEnabled=false;
            try
            {
                // Compile only the authored saved graph catalog for its registered input metadata; no graph is run.
                var graphs=await ProjectService.LoadSceneGraphsAsync(project,catalog);
                if(!window.IsVisible)return;
                var start=catalog.SingleOrDefault(scene=>scene.SceneId==project.DefaultScene)??throw new InvalidDataException("Missing startup scene.");
                var sections=new List<GameControlsWindow.Section>{GameControlsWindow.FromScene(
                    L("GameNewSession")+" · "+GameControlsWindow.Caption(start.Name),start,graphs.GetValueOrDefault(start.SceneId))};
                if(reviewed?.Save is {} saved&&proceed.IsEnabled&&saved.SceneId!=start.SceneId&&catalog.SingleOrDefault(scene=>scene.SceneId==saved.SceneId) is {} target)
                    sections.Add(GameControlsWindow.FromScene(L("GameLaunchContinue")+" · "+GameControlsWindow.Caption(target.Name),target,graphs.GetValueOrDefault(target.SceneId)));
                await new GameControlsWindow(sections.ToArray()).ShowDialog(window);
            }
            catch(Exception error)when(IsSaveError(error)||error is ProjectForge.VisualLogic.GraphDiagnosticException){if(window.IsVisible)status.Text=L("GameControlsUnavailable");}
            finally{helpOpen=false;help.IsEnabled=true;}
        };
        proceed.Click+=(_,_)=>Launch(true);
        fresh.Click+=(_,_)=>Launch(false);
        cancel.Click+=(_,_)=>window.Close();
        window.Opened+=(_,_)=>cancel.Focus();
        Refresh();return window;
    }
}
