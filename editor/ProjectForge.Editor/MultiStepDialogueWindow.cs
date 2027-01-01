using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Author a bounded branching conversation independently of scene files and the current graph draft.</summary>
internal sealed class MultiStepDialogueWindow : Window
{
    private sealed record IdChoice(Guid Id,string Caption){public override string ToString()=>Caption;}
    private sealed record KeyChoice(string? Key,string Caption){public override string ToString()=>Caption;}
    private sealed record StageChoice(int Id,string Caption){public override string ToString()=>Caption;}
    private sealed record StageFields(int Id,Control Card,TextBox Text,ComboBox Mode,TextBox First,
        ComboBox FirstDestination,TextBox Second,ComboBox SecondDestination,StackPanel FirstPanel,StackPanel SecondPanel);

    private static string L(string key)=>EditorLocalization.Get(key);
    private static string F(string key,params object[] args)=>EditorLocalization.Format(key,args);
    private static Control Field(string title,Control control)=>new StackPanel{Spacing=3,Children={
        new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap},control}};
    private static TextBlock Caption(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
    private static ComboBox Picker(string name,object[] items,int selected=-1)=>new(){Name=name,ItemsSource=items,SelectedIndex=selected,HorizontalAlignment=HorizontalAlignment.Stretch};
    private static TextBox Entry(string name,string text,int length,bool wrap=false)=>new(){Name=name,Text=text,MaxLength=length,
        TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap,AcceptsReturn=wrap,MinHeight=wrap?48:32};
    private static Guid GetId(ComboBox box)=>(box.SelectedItem as IdChoice)?.Id??Guid.Empty;
    private static int GetStage(ComboBox box)=>(box.SelectedItem as StageChoice)?.Id??-1;

    /// <summary>Reject known writes in saved scenes and incompatible project defaults; read-only references are allowed.</summary>
    internal static bool KeyAvailable(ProjectSharedKeyReport report,string key,Guid? editingScene=null,int expectedWriters=0)
    {
        if(report.Incomplete||!CollectibleScriptSettings.IsCounterKey(key))return false;
        var row=report.Rows.SingleOrDefault(r=>r.Key==key);
        if(editingScene is not Guid owner)
            return row is null||(row.InitialValue is null or 0)&&row.References.All(r=>r.Usage.GraphWrites==0&&r.Usage.BehaviourWrites==0);
        // The recognized shape proves the current scene's writer IDs; this checks other scene and behaviour writers.
        return expectedWriters>0&&row is not null&&(row.InitialValue is null or 0)&&
            row.References.Count(r=>r.SceneId==owner)==1&&row.References.All(r=>r.Usage.BehaviourWrites==0&&
                r.Usage.GraphWrites==(r.SceneId==owner?expectedWriters:0));
    }

    internal MultiStepDialogueWindow(ForgeSceneManifest scene,GraphDocument source,ProjectSharedKeyReport report,MultiStepDialogueEditShape? edit=null)
    {
        if(edit is not null&&!ReferenceEquals(edit.Source,source))throw new InvalidOperationException(L("ScriptMultiDialogueEditUnsupported"));
        Name="MultiStepDialogueWindow";Title=L(edit is null?"ScriptMultiDialogueTitle":"ScriptMultiDialogueEditTitle");Width=1050;Height=740;MinWidth=720;MinHeight=480;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var availableSource=edit is null?source:source with{Nodes=source.Nodes.Where(node=>!edit.Nodes.Contains(node.Id)).ToArray()};
        var zones=MultiStepDialogueSettings.AvailableTriggers(scene,availableSource)
            .Select(e=>new IdChoice(e.Id,PortalRepairWindow.Destination.Safe(e.Name)+" · "+e.Id.ToString("D"))).ToArray();
        var texts=MultiStepDialogueSettings.AvailableTexts(scene,availableSource)
            .Select(e=>new IdChoice(e.Id,PortalRepairWindow.Destination.Safe(e.Text)+" · "+e.Id.ToString("D"))).ToArray();
        var choices=MultiStepDialogueSettings.AvailableButtons(scene,availableSource)
            .Select(e=>new IdChoice(e.Id,PortalRepairWindow.Destination.Safe(e.Text)+" · "+e.Id.ToString("D"))).ToArray();
        var keys=new[]{new KeyChoice(null,L("ScriptMultiDialogueNoKey"))}.Concat(MultiStepDialogueSettings.AvailableKeys(scene,availableSource)
            .Select(k=>new KeyChoice(k,k))).ToArray();
        var zone=Picker("MultiDialogueZone",zones,zones.Length==1?0:-1);
        var text=Picker("MultiDialogueText",texts,texts.Length==1?0:-1);
        var firstButton=Picker("MultiDialogueFirstButton",choices);
        var secondButton=Picker("MultiDialogueSecondButton",choices);
        var firstKey=Picker("MultiDialogueFirstKey",keys,0);
        var secondKey=Picker("MultiDialogueSecondKey",keys,0);
        var state=Entry("MultiDialogueStateKey","Dialogue.Progress",GraphSessionState.MaxKeyLength);
        var count=Picker("MultiDialogueStageCount",Enumerable.Range(2,5).Cast<object>().ToArray(),1);
        var previewStage=Picker("MultiDialoguePreviewStage",[]);
        var fields=new List<StageFields>();
        var stageList=new StackPanel{Spacing=8};
        var modes=new[]{L("ScriptMultiDialogueTerminal"),L("ScriptMultiDialogueOneChoice"),L("ScriptMultiDialogueTwoChoices")};
        for(int i=0;i<6;i++)
        {
            var number=i;var prompt=Entry("MultiDialogueText"+number,L(number==0?"ScriptMultiDialogueOpening":"ScriptMultiDialogueEnding"),300,true);
            var mode=Picker("MultiDialogueMode"+number,modes,number==0?2:0);
            var first=Entry("MultiDialogueFirst"+number,L("ScriptMultiDialogueContinue"),edit is null?160:300);
            var second=Entry("MultiDialogueSecond"+number,L("ScriptMultiDialogueOther"),edit is null?160:300);
            var firstDestination=Picker("MultiDialogueFirstDestination"+number,[]);
            var secondDestination=Picker("MultiDialogueSecondDestination"+number,[]);
            var firstPanel=new StackPanel{Spacing=4,Children={Field(L("ScriptMultiDialogueChoice1"),first),
                Field(L("ScriptMultiDialogueDestination"),firstDestination)}};
            var secondPanel=new StackPanel{Spacing=4,Children={Field(L("ScriptMultiDialogueChoice2"),second),
                Field(L("ScriptMultiDialogueDestination"),secondDestination)}};
            var card=new StackPanel{Spacing=6,Children={new TextBlock{Text=F(number==0?"ScriptMultiDialogueFirstStage":"ScriptMultiDialogueStage",number),
                FontWeight=FontWeight.Bold},Field(L("ScriptMultiDialogueLine"),prompt),Field(L("ScriptMultiDialogueOptions"),mode),firstPanel,secondPanel}};
            var surface=StudioAssetCatalog.Surface(card);
            fields.Add(new(number,surface,prompt,mode,first,firstDestination,second,secondDestination,firstPanel,secondPanel));
            stageList.Children.Add(surface);
        }
        var previewLine=new TextBlock{Name="MultiDialoguePreviewLine",TextWrapping=TextWrapping.Wrap,FontSize=17,FontWeight=FontWeight.SemiBold};
        var previewChoice1=new Button{Name="MultiDialoguePreviewChoice1",HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Left};
        var previewChoice2=new Button{Name="MultiDialoguePreviewChoice2",HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Left};
        var previewReset=new Button{Name="MultiDialoguePreviewReset",Content=L("ScriptMultiDialoguePreviewReset")};
        var previewState=new TextBlock{Name="MultiDialoguePreviewState",TextWrapping=TextWrapping.Wrap,Opacity=.8};
        var route=new SelectableTextBlock{Name="MultiDialogueRoute",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="MultiDialogueStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var apply=new Button{Name="MultiDialogueApply",Content=L("DialogueExistingApplyLabel"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Name="MultiDialogueCancel",Content=L("Cancel"),IsCancel=true};
        var setup=new StackPanel{Spacing=7,Children={
            Field(L("ScriptMultiDialogueZone"),zone),Field(L("ScriptMultiDialogueHudText"),text),
            Field(L("ScriptMultiDialogueButton1"),firstButton),Field(L("ScriptMultiDialogueButton2"),secondButton),
            Field(L("ScriptMultiDialogueKey1"),firstKey),Field(L("ScriptMultiDialogueKey2"),secondKey),
            Field(L("ScriptMultiDialogueStateKey"),state),Field(L("ScriptMultiDialogueStageCount"),count),
            new TextBlock{Text=L(edit is null?"ScriptMultiDialogueStageHelp":"ScriptMultiDialogueEditFixed"),TextWrapping=TextWrapping.Wrap,Opacity=.8},stageList}};
        var preview=new StackPanel{Spacing=8,Children={Caption(L("ScriptMultiDialoguePreviewHelp")),previewStage,
            StudioAssetCatalog.Surface(new StackPanel{Spacing=7,Children={previewState,previewLine,previewChoice1,previewChoice2,previewReset}}),
            new TextBlock{Text=L("ScriptMultiDialogueRoute"),FontWeight=FontWeight.Bold},StudioAssetCatalog.Surface(route)}};
        var body=new Grid{ColumnDefinitions=new("1.2*,6,*"),ColumnSpacing=5};
        body.Children.Add(StudioDialog.Section(L("RecipeEditSettings"),new ScrollViewer{Content=setup}));
        StudioDialog.Divider(body,1,0,"MultiDialogueDivider");
        var right=StudioDialog.Section(L("RecipeEditPreview"),new ScrollViewer{Content=preview});Grid.SetColumn(right,2);body.Children.Add(right);
        var footer=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=10,Children={status}};
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}};Grid.SetColumn(buttons,1);footer.Children.Add(buttons);
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8,
            Children={StudioAssetCatalog.Surface(Caption(L(edit is null?"ScriptMultiDialogueHelp":"ScriptMultiDialogueEditHelp")))}};
        Grid.SetRow(body,1);root.Children.Add(body);Grid.SetRow(footer,2);root.Children.Add(footer);Content=root;
        bool updating=false;
        int StageCount()=>count.SelectedItem is int n?n:3;
        MultiStepDialogueStage[] ReadStages()=>fields.Take(StageCount()).Select(row=>
        {
            List<MultiStepDialogueChoice> options=[];
            if(row.Mode.SelectedIndex>=1)options.Add(new(row.First.Text??"",GetStage(row.FirstDestination)));
            if(row.Mode.SelectedIndex>=2)options.Add(new(row.Second.Text??"",GetStage(row.SecondDestination)));
            return new MultiStepDialogueStage(row.Id,row.Text.Text??"",options.ToArray());
        }).ToArray();
        MultiStepDialogueSettings Draft()=>new(GetId(zone),GetId(text),GetId(firstButton),GetId(secondButton),state.Text??"",ReadStages(),
            (firstKey.SelectedItem as KeyChoice)?.Key,(secondKey.SelectedItem as KeyChoice)?.Key);
        bool InputsPresent()=>zones.Length>0&&texts.Length>0&&choices.Length>=2;
        bool KeyAllowed(string key)=>KeyAvailable(report,key,edit is null?null:scene.SceneId,edit?.Stages.Sum(stage=>stage.Destinations.Length)??0);
        bool CanApply(MultiStepDialogueSettings options)=>InputsPresent()&&options.SourcesAvailable(scene,availableSource)&&
            (edit is null||edit.Accepts(options))&&KeyAllowed(options.StateKey);
        void Review()
        {
            if(updating)return;
            var options=Draft();bool valid=CanApply(options);apply.IsEnabled=valid;
            status.Text=!InputsPresent()?L("ScriptMultiDialogueMissingSources"):report.Incomplete?L("ScriptMultiDialogueScanIncomplete"):
                !KeyAllowed(options.StateKey)?L("ScriptMultiDialogueKeyUnavailable"):
                !valid?L("ScriptMultiDialogueInvalid"):L(edit is null?"ScriptMultiDialogueReady":"ScriptMultiDialogueEditReady");
            foreach(var row in fields){row.FirstPanel.IsVisible=row.Mode.SelectedIndex>=1;row.SecondPanel.IsVisible=row.Mode.SelectedIndex>=2;}
            route.Text=string.Join("\n\n",options.Stages.Select(stage=>F("ScriptMultiDialogueStage",stage.Id)+" · "+
                (stage.Choices.Length==0?L("ScriptMultiDialogueTerminal"):string.Join("\n",stage.Choices.Select(choice=>choice.Text+" → "+(choice.Destination>=0?F("ScriptMultiDialogueStage",choice.Destination):"—"))))));
            var active=options.Stages.SingleOrDefault(row=>row.Id==GetStage(previewStage));
            previewState.Text=active is null?"":options.StateKey+" = "+active.Id;
            previewLine.Text=active?.Text??"";
            previewChoice1.IsVisible=active is not null&&active.Choices.Length>0;
            previewChoice2.IsVisible=active is not null&&active.Choices.Length>1;
            previewChoice1.Content=active?.Choices.ElementAtOrDefault(0)?.Text??"";
            previewChoice2.Content=active?.Choices.ElementAtOrDefault(1)?.Text??"";
            previewChoice1.IsEnabled=active?.Choices.ElementAtOrDefault(0) is {} c1&&c1.Destination>=0&&c1.Destination<StageCount();
            previewChoice2.IsEnabled=active?.Choices.ElementAtOrDefault(1) is {} c2&&c2.Destination>=0&&c2.Destination<StageCount();
        }
        void ResizeStages(bool initial=false)
        {
            updating=true;
            var all=Enumerable.Range(0,StageCount()).Select(id=>new StageChoice(id,F("ScriptMultiDialogueStage",id))).ToArray();
            foreach(var row in fields)
            {
                var old1=GetStage(row.FirstDestination);var old2=GetStage(row.SecondDestination);
                row.Card.IsVisible=row.Id<StageCount();
                var available=all.Where(x=>x.Id!=row.Id).ToArray();
                row.FirstDestination.ItemsSource=available;row.SecondDestination.ItemsSource=available;
                row.FirstDestination.SelectedItem=available.FirstOrDefault(x=>x.Id==(initial&&row.Id==0?1:old1));
                row.SecondDestination.SelectedItem=available.FirstOrDefault(x=>x.Id==(initial&&row.Id==0?2:old2));
            }
            int old=GetStage(previewStage);previewStage.ItemsSource=all;previewStage.SelectedItem=all.FirstOrDefault(x=>x.Id==old)??all[0];
            updating=false;Review();
        }
        void PreviewMove(int index)
        {
            var active=ReadStages().SingleOrDefault(stage=>stage.Id==GetStage(previewStage));
            if(active is not null&&active.Choices.ElementAtOrDefault(index) is {} choice)
                previewStage.SelectedItem=(previewStage.ItemsSource as IEnumerable<StageChoice>)?.FirstOrDefault(x=>x.Id==choice.Destination);
        }
        if(edit is not null)
        {
            var initial=edit.Initial;
            zone.SelectedItem=zones.SingleOrDefault(item=>item.Id==initial.TriggerId);
            text.SelectedItem=texts.SingleOrDefault(item=>item.Id==initial.TextId);
            firstButton.SelectedItem=choices.SingleOrDefault(item=>item.Id==initial.FirstButton);
            secondButton.SelectedItem=choices.SingleOrDefault(item=>item.Id==initial.SecondButton);
            firstKey.SelectedItem=keys.SingleOrDefault(item=>item.Key==initial.FirstKey);
            secondKey.SelectedItem=keys.SingleOrDefault(item=>item.Key==initial.SecondKey);
            state.Text=initial.StateKey;count.SelectedItem=initial.Stages.Length;
            foreach(var picker in new[]{zone,text,firstButton,secondButton,firstKey,secondKey,count})picker.IsEnabled=false;
            state.IsReadOnly=true;
            foreach(var stage in initial.Stages)
            {
                var row=fields.Single(field=>field.Id==stage.Id);
                row.Text.Text=stage.Text;row.Mode.SelectedIndex=stage.Choices.Length;row.Mode.IsEnabled=false;
                if(stage.Choices.Length>0)row.First.Text=stage.Choices[0].Text;
                if(stage.Choices.Length>1)row.Second.Text=stage.Choices[1].Text;
            }
        }
        void TextChanged(object? sender,AvaloniaPropertyChangedEventArgs args){if(args.Property==TextBox.TextProperty)Review();}
        foreach(var picker in new[]{zone,text,firstButton,secondButton,firstKey,secondKey,previewStage})picker.SelectionChanged+=(_,_)=>Review();
        count.SelectionChanged+=(_,_)=>ResizeStages();
        state.PropertyChanged+=TextChanged;
        foreach(var row in fields)
        {
            row.Mode.SelectionChanged+=(_,_)=>Review();row.Text.PropertyChanged+=TextChanged;
            row.First.PropertyChanged+=TextChanged;row.Second.PropertyChanged+=TextChanged;
            row.FirstDestination.SelectionChanged+=(_,_)=>Review();row.SecondDestination.SelectionChanged+=(_,_)=>Review();
        }
        previewChoice1.Click+=(_,_)=>PreviewMove(0);previewChoice2.Click+=(_,_)=>PreviewMove(1);previewReset.Click+=(_,_)=>previewStage.SelectedIndex=0;
        cancel.Click+=(_,_)=>Close(null);apply.Click+=(_,_)=>{var draft=Draft();if(CanApply(draft))Close(draft);else Review();};
        ResizeStages(edit is null);
        if(edit is not null)
        {
            updating=true;
            foreach(var stage in edit.Initial.Stages)
            {
                var row=fields.Single(field=>field.Id==stage.Id);
                if(stage.Choices.Length>0)row.FirstDestination.SelectedItem=row.FirstDestination.Items.Cast<StageChoice>()
                    .SingleOrDefault(item=>item.Id==stage.Choices[0].Destination);
                if(stage.Choices.Length>1)row.SecondDestination.SelectedItem=row.SecondDestination.Items.Cast<StageChoice>()
                    .SingleOrDefault(item=>item.Id==stage.Choices[1].Destination);
            }
            updating=false;Review();
        }
    }
}
