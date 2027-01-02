using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private bool _authoringStageHud;
    private Button? _stageHudEditButton;
    private void AddStageHudButton(WrapPanel toolbar, WrapPanel creation)
    {
        var button=MakeButton("StageHudTitle",OpenStageHud);
        button.Name="GraphStageHudButton";ToolTip.SetTip(button,T("StageHudHelp"));creation.Children.Add(button);
        _stageHudEditButton=MakeButton("StageHudEditTitle",OpenStageHudEdit);
        _stageHudEditButton.Name="GraphStageHudEditButton";ToolTip.SetTip(_stageHudEditButton,T("StageHudEditHelp"));toolbar.Children.Add(_stageHudEditButton);
    }

    private void RefreshStageHudEditButton()
    {
        if(_stageHudEditButton is not null)_stageHudEditButton.IsVisible=_draft.StageHudEdits(_scene).Length!=0;
    }

    private async void OpenStageHud()=>await OpenStageHudCore(null);

    private async void OpenStageHudEdit()
    {
        if(_saving||_closePromptPending||_authoringStageHud)return;
        var edits=_draft.StageHudEdits(_scene);
        var edit=_selected is Guid id?edits.SingleOrDefault(e=>e.Nodes.Contains(id)):null;
        if(edit is null&&edits.Length==1)edit=edits[0];
        if(edit is null){_status.Text=T("StageHudEditChoose");return;}
        await OpenStageHudCore(edit);
    }

    /// <summary>Check exact key, HUD UUID, source snapshot and selected generated function before a single draft update.</summary>
    private async Task OpenStageHudCore(StageHudEdit? edit)
    {
        if(_saving||_closePromptPending||_authoringStageHud)return;
        var snapshot=_draft.Document;if(edit is not null&&!ReferenceEquals(edit.Source,snapshot))return;
        _authoringStageHud=true;
        bool Current()=>IsVisible&&!_saving&&!_closePromptPending&&ReferenceEquals(snapshot,_draft.Document);
        try
        {
            var catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
            var report=await ProjectService.ReadProjectSharedKeysAsync(_project,_scene,snapshot,catalog);
            if(!Current())return;
            var quests=_draft.StagedQuestEdits(_scene);
            var suggested=_selected is Guid selectedId?quests.SingleOrDefault(q=>q.Nodes.Contains(selectedId))?.Initial:null;
            if(edit is not null)
            {
                var same=quests.Where(q=>q.Initial.StateKey==edit.Initial.Key&&q.Initial.Steps.Length+1==edit.Initial.Captions.Length).ToArray();
                suggested=same.Length==1?same[0].Initial:null;
            }
            else if(suggested is null&&quests.Length==1)suggested=quests[0].Initial;
            var options=await new StageHudWindow(_scene,snapshot,report,suggested,edit).ShowDialog<StageHudSettings?>(this);
            if(options is null||!Current())return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var current=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            if(!Current()||current?.Digest!=_digest){_status.Text=T("StageHudUnavailable");return;}
            catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
            report=await ProjectService.ReadProjectSharedKeysAsync(_project,_scene,snapshot,catalog);
            if(!Current())return;
            if(report.Incomplete||!report.Rows.Any(row=>row.Key==options.Key)){_status.Text=T("StageHudUnavailable");return;}
            TryEdit(()=>{
                if(edit is null)_selected=_draft.InsertStageHud(_scene,options);
                else
                {
                    if(!_draft.EditStageHud(_scene,edit,options)){_status.Text=T("StageHudEditNoChange");return;}
                    if(_selected is not Guid selected||!edit.Nodes.Contains(selected))_selected=edit.Entry;
                }
                _armed=null;Refresh();if(_selected is Guid id)FocusNode(id);
                _status.Text=T(edit is null?"StageHudApplied":"StageHudEditApplied");
            });
        }
        catch(Exception error)when(error is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or GraphDiagnosticException or ArgumentException)
        {if(Current())_status.Text=error.Message;}
        finally{_authoringStageHud=false;}
    }
}

/// <summary>Configure a reusable state-dependent caption and preview the real target style for every state.</summary>
internal sealed class StageHudWindow:Window
{
    private sealed record Choice(HudText Text){public override string ToString()=>PortalRepairWindow.Destination.Safe(Text.Text)+" · "+Text.Id.ToString("D");}
    internal StageHudWindow(ForgeSceneManifest scene,GraphDocument source,ProjectSharedKeyReport report,StagedQuestSettings? suggested=null,StageHudEdit? edit=null)
    {
        string L(string key)=>EditorLocalization.Get(key);
        string F(string key,params object[] args)=>EditorLocalization.Format(key,args);
        Title=L(edit is null?"StageHudTitle":"StageHudEditTitle");Name="StageHudWindow";Width=920;Height=690;MinWidth=650;MinHeight=450;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var keys=report.Rows.Where(r=>GraphNodeTypes.IsSessionWatchKey(r.Key)).Select(r=>r.Key).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var targets=(edit is null?StageHudSettings.AvailableTexts(scene,source):
            SceneHud.Read(scene).Texts.Where(t=>t.Id==edit.Initial.Target&&t.Binding is null).ToArray()).Select(t=>new Choice(t)).ToArray();
        var key=new ComboBox{Name="StageHudKey",ItemsSource=keys,SelectedIndex=keys.Length==1?0:-1,HorizontalAlignment=HorizontalAlignment.Stretch};
        var target=new ComboBox{Name="StageHudTarget",ItemsSource=targets,SelectedIndex=targets.Length==1?0:-1,HorizontalAlignment=HorizontalAlignment.Stretch};
        var total=new ComboBox{Name="StageHudCount",ItemsSource=new[]{2,3,4,5,6},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var fields=new StackPanel{Spacing=7};
        if(edit is not null){key.IsEnabled=false;target.IsEnabled=false;total.IsEnabled=false;}
        StackPanel Field(string title,Control control)=>new(){Spacing=3,Children={new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap},control}};
        TextBox Entry(string name,string text)=>new(){Name=name,Text=text,MaxLength=300,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,MinHeight=42};
        var entries=Enumerable.Range(0,7).Select(i=>Entry("StageHudCaption"+i,F("StageHudDefault",i))).ToArray();
        var rows=entries.Select((box,i)=>Field(F("StageHudValue",i),box)).ToArray();
        foreach(var row in rows)fields.Children.Add(row);
        var unknown=Entry("StageHudUnknown",L("StageHudUnknownDefault"));
        var useQuest=new Button{Name="StageHudUseQuest",Content=L("StageHudUseQuest"),IsVisible=suggested is not null};
        var previewValue=new ComboBox{Name="StageHudPreviewValue",HorizontalAlignment=HorizontalAlignment.Stretch};
        var output=new TextBlock{Name="StageHudPreview",TextWrapping=TextWrapping.Wrap};
        var preview=new StackPanel{Spacing=8,Children={new TextBlock{Text=L("RecipePreviewOnly"),TextWrapping=TextWrapping.Wrap},Field(L("StageHudPreviewValue"),previewValue),
            new Border{Background=Brush.Parse("#111720"),Padding=new Thickness(12),CornerRadius=new CornerRadius(5),Child=output}}};
        var status=new TextBlock{Name="StageHudStatus",TextWrapping=TextWrapping.Wrap};
        var apply=new Button{Name="StageHudApply",Content=L(edit is null?"StageHudApply":"StageHudEditApply")};apply.Classes.Add("primary");
        var cancel=new Button{Content=L("Cancel")};
        var left=new StackPanel{Spacing=8,Children={new TextBlock{Text=L(edit is null?"StageHudHelp":"StageHudEditHelp"),TextWrapping=TextWrapping.Wrap},Field(L("StageHudKey"),key),Field(L("StageHudTarget"),target),Field(L("StageHudCount"),total),useQuest,fields,Field(L("StageHudUnknown"),unknown)}};
        var grid=new Grid{ColumnDefinitions=new("*,12,*")};grid.Children.Add(new ScrollViewer{Content=left});var right=new ScrollViewer{Content=StudioAssetCatalog.Surface(preview)};Grid.SetColumn(right,2);grid.Children.Add(right);
        var footer=new StackPanel{Spacing=6,Children={status,new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}}}};
        var dock=new DockPanel{Margin=new Thickness(14),LastChildFill=true};DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);dock.Children.Add(grid);Content=dock;
        int Count()=>total.SelectedItem is int n?n:2;
        StageHudSettings Values()=>new(key.SelectedItem as string??"",(target.SelectedItem as Choice)?.Text.Id??Guid.Empty,entries.Take(Count()+1).Select(e=>e.Text??"").ToArray(),unknown.Text??"");
        void Refresh()
        {
            var values=Values();foreach(var (row,i) in rows.Select((r,i)=>(r,i)))row.IsVisible=i<=Count();
            bool valid=!report.Incomplete&&values.IsValid&&(edit is null||edit.Accepts(values));
            apply.IsEnabled=valid;status.Text=report.Incomplete?L("ScriptMultiDialogueScanIncomplete"):targets.Length==0?L("StageHudNeedsText"):
                keys.Length==0?L("StageHudNeedsKey"):valid?L(edit is null?"StageHudReady":"StageHudEditReady"):L("StageHudUnavailable");
            if(target.SelectedItem is Choice choice){output.FontSize=Math.Clamp(choice.Text.FontSize,12,28);try{output.Foreground=Brush.Parse(choice.Text.Color);}catch(FormatException){output.Foreground=Brushes.White;}}
            output.Text=values.Caption(previewValue.SelectedIndex==Count()+1?-1:Math.Max(0,previewValue.SelectedIndex));
        }
        void UpdateCount()
        {
            previewValue.ItemsSource=Enumerable.Range(0,Count()+1).Select(i=>i.ToString()).Append(L("StageHudUnknown")).ToArray();previewValue.SelectedIndex=0;Refresh();
        }
        total.SelectionChanged+=(_,_)=>UpdateCount();key.SelectionChanged+=(_,_)=>Refresh();target.SelectionChanged+=(_,_)=>Refresh();previewValue.SelectionChanged+=(_,_)=>Refresh();
        useQuest.Click+=(_,_)=>{
            if(suggested is null||!keys.Contains(suggested.StateKey,StringComparer.Ordinal))return;
            key.SelectedItem=suggested.StateKey;total.SelectedItem=suggested.Steps.Length;
            for(int i=0;i<suggested.Steps.Length;i++)entries[i].Text=F("StageHudQuestCaption",i+1,suggested.Steps.Length,suggested.Steps[i].Title);
            entries[suggested.Steps.Length].Text=suggested.CompletionText;Refresh();
        };
        foreach(var box in entries.Append(unknown))box.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Refresh();};
        apply.Click+=(_,_)=>{var values=Values();if(!report.Incomplete&&values.IsValid&&(edit is null||edit.Accepts(values)))Close(values);else Refresh();};cancel.Click+=(_,_)=>Close(null);
        if(edit is not null)
        {
            key.SelectedItem=edit.Initial.Key;total.SelectedItem=edit.Initial.Captions.Length-1;
            for(int i=0;i<edit.Initial.Captions.Length;i++)entries[i].Text=edit.Initial.Captions[i];
            unknown.Text=edit.Initial.Unknown;
        }
        else if(suggested is not null&&keys.Contains(suggested.StateKey,StringComparer.Ordinal))
        {key.SelectedItem=suggested.StateKey;total.SelectedItem=suggested.Steps.Length;}
        UpdateCount();
    }
}
