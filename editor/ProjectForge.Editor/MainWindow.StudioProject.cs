using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Shared, keyboard-accessible dividers and section surfaces for Studio windows.</summary>
internal static class StudioDialog
{
    internal static GridSplitter Divider(Grid grid,int column,int row,string name)
    {
        var grip=new GridSplitter {Name=name, ResizeDirection=GridResizeDirection.Columns,
            ResizeBehavior=GridResizeBehavior.PreviousAndNext, HorizontalAlignment=HorizontalAlignment.Stretch,
            VerticalAlignment=VerticalAlignment.Stretch};
        ToolTip.SetTip(grip,EditorLocalization.Get("StudioResizeSection"));
        Grid.SetColumn(grip,column); Grid.SetRow(grip,row); grid.Children.Add(grip);
        return grip;
    }

    /// <summary>Keep labels visible above scrollable content.</summary>
    internal static Border Section(string title,Control content)
    {
        var body=new Grid {RowDefinitions=new("Auto,*"),RowSpacing=6};
        body.Children.Add(new TextBlock {Text=title,FontWeight=FontWeight.SemiBold,Foreground=Brush.Parse("#FFC070"),
            TextTrimming=TextTrimming.CharacterEllipsis});
        Grid.SetRow(content,1);body.Children.Add(content);
        return new Border {Child=body,Padding=new Thickness(8),CornerRadius=new CornerRadius(5),
            Background=Brush.Parse("#202732"),BorderBrush=Brush.Parse("#353F4E"),BorderThickness=new Thickness(1)};
    }
}

public partial class MainWindow
{
    private sealed record StudioDestination(int Group,string Key,string Keywords,Action<object?,RoutedEventArgs> Open,Control? Source=null);

    /// <summary>Show real project settings first, with categorized access to existing tools; never invent unsupported runtime defaults.</summary>
    private async void OnStudioProjectClick(object? sender,RoutedEventArgs args)
    {
        if(!_layoutOpen||_currentProject is not {} project||_currentScene is not {} scene||_switching||_saving||_confirming||
            _dragEntityId.HasValue||_runtimeService is not null||_boundPreviewBusy)return;
        string L(string key)=>EditorLocalization.Get(key);
        string[] groups=[L("StudioSettingsGeneral"),L("StudioSettingsGraphics"),L("StudioSettingsInput"),
            L("StudioSettingsPhysics"),L("StudioAudio"),L("StudioRelease"),L("StudioScenes"),L("SessionDefaultsCategory"),L("StudioAll")];
        StudioDestination[] pages=[
            new(0,"StudioProjectName","name project title имя название проект",(_,_)=>{}),
            new(0,"StudioSettingsStartScene","startup start scene default начальная загрузка сцена старт",(_,_)=>{}),
            new(0,"StudioSettingsWindowWidth","window resolution size width окно разрешение размер ширина",(_,_)=>{}),
            new(0,"StudioSettingsWindowHeight","window resolution size height окно разрешение размер высота",(_,_)=>{}),
            new(0,"StudioSettingsWindowMode","window fullscreen mode borderless окно полноэкранный режим экран",(_,_)=>{}),
            new(1,"HudEditor","hud ui интерфейс игрока",OnSceneHudClick,WorkspaceHudTool),
            new(1,"WorkspaceSettings","editor viewport grid редактор панели сетка",OnWorkspaceSettingsClick),
            new(1,"MaterialsTitle","materials appearance материалы спрайты",OnMaterialsClick,WorkspaceMaterialsTool),
            new(2,"ControlMapTitle","input keyboard keys управление клавиши",OnSceneControlMapClick,SceneControlMapButton),
            new(2,"GameBriefingTitle","intro help обучение старт",OnGameBriefingClick,SceneGameBriefingButton),
            new(3,"GroupPhysicsTitle","physics collider mass физика коллайдер масса",OnGroupPhysicsClick,GroupPhysicsMenu),
            new(4,"AudioAssets","sound music звук музыка",OnAudioAssetsClick),
            new(4,"AudioAudit","sound check проверка звуков",OnAudioAuditClick),
            new(5,"ProjectInspect","validation errors диагностика ошибки",OnProjectInspectClick),
            new(5,"ExportGame","exe windows build сборка выпуск",OnExportGame),
            new(5,"GameEndingTitle","ending финал конец",OnGameEndingClick,SceneGameEndingButton),
            new(6,"SceneArchive","scenes сцены архив",OnSceneArchiveClick,SceneArchiveButton),
            new(6,"SceneMapManageLevels","links transitions levels create startup сцены уровни создать старт переходы связи",OnSceneConnectionsClick,SceneConnectionsButton),
            new(6,"SceneEvents","events события триггеры",OnSceneEventsClick),
            new(7,"GameSystemsTitle","игровые системы магазин добыча задания экипировка диалог время weather systems quest shop loot dialogue",OnGameSystemsClick),
            new(7,"ProjectItemsTitle","предметы каталог библиотека инвентарь item library loot inventory",OnProjectItemsClick),
            new(7,"SessionDefaultsTitle","inventory currency startup resources parameters quest defaults инвентарь валюта старт ресурсы параметры задания",OnSessionDefaultsClick)
        ];
        bool Available(StudioDestination item)=>(item.Source?.IsEnabled??true)&&
            (item.Group!=5||(_runtimeService is null&&!_boundPreviewBusy));
        var window=new Window {Name="StudioProjectWindow",Title=L("StudioProject")+" · "+project.Name,
            Width=810,Height=580,MinWidth=590,MinHeight=420,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var root=new Grid {Margin=new Thickness(10),ColumnDefinitions=new("190,6,*"),RowDefinitions=new("Auto,*,Auto"),ColumnSpacing=4,RowSpacing=8};
        root.ColumnDefinitions[0].MinWidth=135;root.ColumnDefinitions[2].MinWidth=275;
        var query=new TextBox {Name="StudioProjectSearch",PlaceholderText=L("StudioSettingsSearchTools"),MaxLength=150};
        Grid.SetColumnSpan(query,3);root.Children.Add(query);
        var categories=new ListBox {Name="StudioProjectCategories",ItemsSource=groups,SelectedIndex=0,Background=Brush.Parse("#171E28"),BorderThickness=new Thickness(0)};
        var nav=StudioDialog.Section(L("StudioSections"),categories);
        Grid.SetRow(nav,1);root.Children.Add(nav);
        StudioDialog.Divider(root,1,1,"StudioProjectDivider");
        var results=new ListBox {Name="StudioProjectResults"};
        var listPanel=StudioDialog.Section(L("StudioSettingsTools"),results);
        Grid.SetColumn(listPanel,2);Grid.SetRow(listPanel,1);root.Children.Add(listPanel);
        var projectName=new TextBox {Name="StudioProjectDisplayName",Text=project.Name,MaxLength=256};
        // Display labels include filenames and use saved UUIDs; damaged or duplicate identity rows are not selectable.
        var startChoices=_sceneRows.Where(row=>row.Id is not null&&row.Id!=Guid.Empty)
            .GroupBy(row=>row.Id).Where(group=>group.Count()==1).Select(group=>group.Single())
            .Select(row=>new SceneChoice(row.File,(row.Name??row.File)+" ("+row.File+")",row.Id)).ToArray();
        var startup=new ComboBox {Name="StudioProjectStartupScene",ItemsSource=startChoices,
            SelectedItem=startChoices.FirstOrDefault(choice=>choice.Id==project.DefaultScene),HorizontalAlignment=HorizontalAlignment.Stretch};
        ToolTip.SetTip(startup,L("SceneSetStartHelp"));
        Avalonia.Automation.AutomationProperties.SetName(projectName,L("StudioProjectName"));
        Avalonia.Automation.AutomationProperties.SetName(startup,L("StudioSettingsStartScene"));
        var authoredWindow=project.GameWindow??new ForgeGameWindowSettings();
        var width=new TextBox {Name="StudioProjectWindowWidth",Text=authoredWindow.Width.ToString(System.Globalization.CultureInfo.InvariantCulture),MaxLength=4};
        var height=new TextBox {Name="StudioProjectWindowHeight",Text=authoredWindow.Height.ToString(System.Globalization.CultureInfo.InvariantCulture),MaxLength=4};
        var mode=new ComboBox {Name="StudioProjectGameWindowMode",ItemsSource=new[]{L("StudioSettingsWindowed"),L("StudioSettingsFullScreen")},
            SelectedIndex=authoredWindow.FullScreen?1:0,HorizontalAlignment=HorizontalAlignment.Stretch};
        Avalonia.Automation.AutomationProperties.SetName(width,L("StudioSettingsWindowWidth"));
        Avalonia.Automation.AutomationProperties.SetName(height,L("StudioSettingsWindowHeight"));
        Avalonia.Automation.AutomationProperties.SetName(mode,L("StudioSettingsWindowMode"));
        var windowStatus=new TextBlock {Text=L("StudioSettingsWindowInvalid"),IsVisible=false,TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#FFA070")};
        var apply=new Button {Name="StudioProjectApplyGeneral",Content=L("ButtonSave"),Margin=new Thickness(0,0,6,0)};
        apply.Classes.Add("primary");
        var note=new TextBlock {Name="StudioProjectGeneralStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#FFC070")};
        static Control Field(string label,Control control)=>new StackPanel {Spacing=3,Children={new TextBlock
            {Text=label,FontSize=12,Foreground=Brush.Parse("#B4C1D3")},control}};
        static Control Value(string value)=>new TextBlock {Text=value,TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#D9E3F1")};
        var widthField=Field(L("StudioSettingsWindowWidth"),width);
        var heightField=Field(L("StudioSettingsWindowHeight"),height);
        var sizeFields=new Grid {ColumnDefinitions=new("*,*"),ColumnSpacing=6,Children={widthField,heightField}};
        Grid.SetColumn(heightField,1);
        var general=new StackPanel {Spacing=8,Children={
            Field(L("StudioProjectName"),projectName),Field(L("StudioSettingsStartScene"),startup),
            sizeFields,Field(L("StudioSettingsWindowMode"),mode),windowStatus,
            new TextBlock {Text=L("StudioSettingsWindowHelp"),FontSize=11,TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#B4C1D3")},
            new TextBlock {Text=L("StudioSettingsGeneralHelp"),FontSize=11,TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#B4C1D3")},
            note,new Expander {Header=L("StudioSettingsAdvanced"),Name="StudioProjectAdvanced",IsExpanded=false,
                HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                Content=new StackPanel {Spacing=7,Children={
                    Field(L("StudioSettingsProjectPath"),Value(project.ProjectFilePath)),
                    Field(L("StudioSettingsProjectId"),Value(project.ProjectId.ToString("D"))),
                    Field(L("StudioSettingsEngine"),Value(project.EngineVersionRange)),
                    Field(L("StudioSettingsScripting"),Value(project.Scripting.Language+" · .NET "+project.Scripting.SdkVersion)),
                    Field(L("StudioSettingsAssets"),Value(string.Join(", ",project.AssetRoots))),
                    Field(L("StudioSettingsProfiles"),Value(string.Join(", ",project.BuildProfiles)))
                }} }
        }};
        var generalPanel=StudioDialog.Section(L("StudioSettingsGeneral"),new ScrollViewer {Content=general});
        generalPanel.Name="StudioProjectGeneral";
        Grid.SetColumn(generalPanel,2);Grid.SetRow(generalPanel,1);root.Children.Add(generalPanel);
        var footer=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right};
        var open=new Button {Content=L("StudioGo"),Name="StudioProjectOpen",Margin=new Thickness(0,0,6,0)};
        open.Classes.Add("primary");
        var close=new Button {Content=L("WorkspaceProfileClose")};
        footer.Children.Add(apply);footer.Children.Add(open);footer.Children.Add(close);
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);root.Children.Add(footer);
        window.Content=root;
        bool busy=false;
        bool GeneralPage()=>categories.SelectedIndex==0&&string.IsNullOrWhiteSpace(query.Text);
        StudioDestination? Selected()=> (results.SelectedItem as ListBoxItem)?.Tag as StudioDestination;
        bool TryWindow(out ForgeGameWindowSettings? settings)
        {
            settings=null;
            if(!int.TryParse(width.Text,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out int w)||
                !int.TryParse(height.Text,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out int h)||
                w is <480 or >7680||h is <320 or >4320||mode.SelectedIndex is <0 or >1)return false;
            var parsed=new ForgeGameWindowSettings {Width=w,Height=h,FullScreen=mode.SelectedIndex==1};
            settings=project.GameWindow is null&&parsed==new ForgeGameWindowSettings()?null:parsed;
            return true;
        }
        string DraftName()=>projectName.Text==project.Name?project.Name:(projectName.Text??"").Trim();
        void RefreshApply()
        {
            bool valid=TryWindow(out var settings);
            windowStatus.IsVisible=!valid;
            apply.IsEnabled=!busy&&valid&&startup.SelectedItem is SceneChoice {Id:not null} choice&&
                !string.IsNullOrWhiteSpace(projectName.Text)&&(DraftName()!=project.Name||choice.Id!=project.DefaultScene||settings!=project.GameWindow);
        }
        /// <summary>Find actual editable settings by identity, not by guessing a field from the search text.</summary>
        bool HasGeneralDraft()
        {
            var savedStart=startChoices.FirstOrDefault(choice=>choice.Id==project.DefaultScene)?.Id;
            return DraftName()!=project.Name || (startup.SelectedItem as SceneChoice)?.Id!=savedStart ||
                !TryWindow(out var settings)||settings!=project.GameWindow;
        }
        bool choosing=false,allowClose=false;
        /// <summary>One reversible review for switching tools, normal dismissal, Escape and the window close button.</summary>
        async Task<bool> ReviewDiscardAsync(bool closing)
        {
            if(choosing||busy)return false;
            choosing=true;
            try
            {
                var review=new Window {Name="StudioProjectDiscardDraft",Title=L("StudioProjectDiscardTitle"),Width=460,Height=192,
                    MinWidth=380,MinHeight=170,WindowStartupLocation=WindowStartupLocation.CenterOwner};
                var content=new StackPanel {Margin=new Thickness(14),Spacing=12};
                content.Children.Add(new TextBlock {Text=L(closing?"StudioProjectDiscardCloseHelp":"StudioProjectDiscardHelp"),TextWrapping=TextWrapping.Wrap});
                var back=new Button {Name="StudioProjectKeepDraft",Content=L("StudioProjectKeepDraft")};
                back.Classes.Add("primary");back.Click+=(_,_)=>review.Close(false);
                var discard=new Button {Name=closing?"StudioProjectDiscardAndClose":"StudioProjectDiscardAndOpen",
                    Content=L(closing?"StudioProjectDiscardAndClose":"StudioProjectDiscardAndOpen")};
                discard.Click+=(_,_)=>review.Close(true);
                content.Children.Add(new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right,Children={back,discard}});
                review.Content=content;review.Opened+=(_,_)=>back.Focus();
                return await review.ShowDialog<bool>(window);
            }
            finally{choosing=false;}
        }
        async Task ChooseAsync()
        {
            if(busy||choosing||GeneralPage()||Selected() is not {} item||!Available(item))return;
            if(item.Group==0)
            {
                categories.SelectedIndex=0;query.Text="";RefreshPages();
                Control field=item.Key switch
                {
                    "StudioSettingsStartScene"=>startup, "StudioSettingsWindowWidth"=>width,
                    "StudioSettingsWindowHeight"=>height, "StudioSettingsWindowMode"=>mode, _=>projectName
                };
                window.UpdateLayout();field.BringIntoView();field.Focus();
                return;
            }
            if(HasGeneralDraft()&&!await ReviewDiscardAsync(false))return;
            if(busy||!ReferenceEquals(Selected(),item)||!Available(item))return;
            allowClose=true;
            window.Close(item);
        }
        // Search all real tools in either language; when cleared, restore the selected category and its editable fields.
        void RefreshPages()
        {
            var words=(query.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            var rows=pages.Where(p=>(words.Length>0||categories.SelectedIndex<=0||categories.SelectedIndex==groups.Length-1||categories.SelectedIndex==p.Group)&&
                words.All(w=>EditorLocalization.DialogContains(p.Key,w)||groups[p.Group].Contains(w,StringComparison.OrdinalIgnoreCase)||
                    p.Keywords.Contains(w,StringComparison.OrdinalIgnoreCase))).Select(p=>{
                var label=new TextBlock {Text=L(p.Key),TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold};
                var sub=new TextBlock {Text=groups[p.Group],FontSize=11,Foreground=Brush.Parse("#B4C1D3")};
                return new ListBoxItem {Tag=p,IsEnabled=Available(p),Content=new StackPanel {Spacing=2,Children={label,sub}}};
            }).ToArray();
            results.ItemsSource=rows.Length==0?new[]{new ListBoxItem {Content=L("RuleNone"),IsEnabled=false}}:rows;
            results.SelectedItem=rows.FirstOrDefault(r=>r.IsEnabled);
            generalPanel.IsVisible=GeneralPage();listPanel.IsVisible=!GeneralPage();open.IsVisible=!GeneralPage();apply.IsVisible=GeneralPage();
            open.IsEnabled=!busy&&!GeneralPage()&&Selected() is not null;
            if(results.SelectedIndex>=0&&listPanel.IsVisible)results.ScrollIntoView(results.SelectedIndex);
            RefreshApply();
        }
        // Save name and start UUID as one revision-checked manifest write, preserving the active scene and its history.
        apply.Click+=async (_,_)=>{
            if(busy||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||
                startup.SelectedItem is not SceneChoice {Id:Guid id} choice||!TryWindow(out var settings))return;
            busy=true;_switching=true;root.IsEnabled=false;note.Text="";
            try
            {
                var updated=await _projectService.UpdateGeneralSettingsAsync(project,projectName.Text??"",choice.File,id,settings);
                project=updated;_currentProject=updated;
                projectName.Text=updated.Name;ProjectNameText.Text=updated.Name;ProjectNameInput.Text=updated.Name;
                window.Title=L("StudioProject")+" · "+updated.Name;
                ShowSceneChoices();
                note.Text=L("StudioSettingsSaved");
                SetStatus(L("StudioSettingsSaved"));
                // Recent projects are supplementary metadata, never a condition for the committed manifest.
                try {_recentProjects.Add(updated.Name,updated.ProjectFilePath,updated.ProjectId);RefreshRecentProjects();}
                catch(Exception error){Log(error.Message);}
            }
            catch(Exception error){note.Text=error.Message;Log(error.Message);}
            finally {busy=false;_switching=false;root.IsEnabled=true;RefreshApply();}
        };
        projectName.TextChanged+=(_,_)=>{note.Text="";RefreshApply();};
        startup.SelectionChanged+=(_,_)=>{note.Text="";RefreshApply();};
        width.TextChanged+=(_,_)=>{note.Text="";RefreshApply();};
        height.TextChanged+=(_,_)=>{note.Text="";RefreshApply();};
        mode.SelectionChanged+=(_,_)=>{note.Text="";RefreshApply();};
        results.SelectionChanged+=(_,_)=>open.IsEnabled=!busy&&!GeneralPage()&&Selected() is not null;
        results.DoubleTapped+=async (_,_)=>await ChooseAsync();open.Click+=async (_,_)=>await ChooseAsync();close.Click+=(_,_)=>{if(!busy)window.Close();};
        categories.SelectionChanged+=(_,_)=>{if(!string.IsNullOrEmpty(query.Text))query.Text="";RefreshPages();};
        query.TextChanged+=(_,_)=>RefreshPages();
        window.Closing+=async (_,e)=>
        {
            if(busy||choosing){e.Cancel=true;return;}
            if(allowClose||!HasGeneralDraft())return;
            // Cancel synchronously before showing the review; only the expressly confirmed close
            // can pass this handler. The draft remains in the same live controls on return.
            e.Cancel=true;
            // Let Avalonia finish processing the cancelled close before opening an owned modal.
            await Task.Yield();
            if(window.IsVisible&&!busy&&await ReviewDiscardAsync(true))
            {
                allowClose=true;
                window.Close();
            }
        };
        window.KeyDown+=async (_,e)=>{
            if(busy)return;
            if(e.Key==Key.Escape){e.Handled=true;if(string.IsNullOrEmpty(query.Text))window.Close();else query.Text="";}
            else if(e.Key==Key.Enter&&(query.IsFocused||results.IsKeyboardFocusWithin)&&!GeneralPage()){e.Handled=true;await ChooseAsync();}
            else if(e.Key==Key.F&&e.KeyModifiers==KeyModifiers.Control){query.Focus();query.SelectAll();e.Handled=true;}
        };
        window.Opened+=(_,_)=>query.Focus();RefreshPages();
        var chosen=await window.ShowDialog<StudioDestination?>(this);
        if(chosen is null||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||
            _switching||_saving||_confirming||!Available(chosen))return;
        chosen.Open(chosen.Source??this,new RoutedEventArgs());
    }
}
