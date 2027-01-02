using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Set shared resources and flags once per new run, without authoring a resetting Start rule.</summary>
internal sealed class SessionDefaultsWindow : Window
{
    private sealed record Entry(string Key,int? Value,ProjectSharedKeyReference[] References,string Caption);
    internal SessionDefaultsWindow(ForgeProjectManifest project,ProjectSharedKeyReport report)
    {
        string L(string key)=>EditorLocalization.Get(key);
        static string T(string ru,string en)=>ProjectItems.L(ru,en);
        Name="SessionDefaultsWindow";Title=L("SessionDefaultsTitle");Width=850;Height=570;MinWidth=620;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var original=project.SessionDefaults??[];
        var draft=original.ToDictionary(d=>d.Key,d=>d.Value,StringComparer.Ordinal);
        var known=report.Rows.ToDictionary(r=>r.Key,StringComparer.Ordinal);
        var search=new TextBox{Name="SessionDefaultsSearch",PlaceholderText=L("ProjectSharedKeysSearch"),MaxLength=150};
        var list=new ListBox{Name="SessionDefaultsList"};
        var keyInput=new TextBox{Name="SessionDefaultsKey",MaxLength=GraphSessionState.MaxKeyLength};
        var valueInput=new TextBox{Name="SessionDefaultsValue",MaxLength=11,Text="0"};
        var set=new Button{Name="SessionDefaultsSet",Content=L("SessionDefaultsSet")};
        var remove=new Button{Name="SessionDefaultsRemove",Content=L("SessionDefaultsRemove")};
        var create=new Button{Name="SessionDefaultsNew",Content=L("SessionDefaultsNew")};
        var revert=new Button{Name="SessionDefaultsRevert",Content=T("Отменить правку","Revert edit")};
        var save=new Button{Name="SessionDefaultsSave",Content=L("ButtonSave")};save.Classes.Add("primary");
        var cancel=new Button{Name="SessionDefaultsCancel",Content=L("Cancel"),IsCancel=true};
        var count=new TextBlock{Name="SessionDefaultsCount",Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap};
        var notice=new TextBlock{Name="SessionDefaultsNotice",Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap};
        var detail=new TextBlock{Name="SessionDefaultsDetails",TextWrapping=TextWrapping.Wrap};
        var reportStatus=new TextBlock{Text=EditorLocalization.Format(report.Incomplete?"ProjectSharedKeysPartial":"ProjectSharedKeysComplete",report.ScannedScenes,report.TotalScenes,report.UnreadableGraphs),
            Foreground=report.Incomplete?Brushes.Gold:Brushes.LightGray,TextWrapping=TextWrapping.Wrap};
        list.ItemTemplate=new FuncDataTemplate<Entry>((entry,_)=>entry is null?null:new StackPanel{Spacing=3,Margin=new Thickness(3),
            Children={new TextBlock{Text=entry.Caption,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=(entry.Value is int n?EditorLocalization.Format("SessionDefaultValue",n):L("SessionDefaultImplicitZero"))+
                    " · "+EditorLocalization.Format("StudioSharedKeyScenes",entry.References.Length),FontSize=11,TextWrapping=TextWrapping.Wrap}}});
        static Control Field(string title,Control control)=>new StackPanel{Spacing=3,Children={new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap},control}};
        var instructions=new TextBlock{Text=L("SessionDefaultsHelp"),TextWrapping=TextWrapping.Wrap};
        var left=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=5};
        left.Children.Add(search);Grid.SetRow(list,1);left.Children.Add(list);Grid.SetRow(create,2);left.Children.Add(create);
        var details=new StackPanel{Spacing=8,Children={Field(L("GraphSessionKey"),keyInput),Field(L("GraphValue"),valueInput),
            new WrapPanel{Children={set,remove,revert}},notice,detail}};
        var root=new Grid{Margin=new Thickness(12),ColumnDefinitions=new("*,6,1.3*"),RowDefinitions=new("Auto,*,Auto"),ColumnSpacing=5,RowSpacing=10};
        var head=new StackPanel{Spacing=4,Children={instructions,reportStatus}};Grid.SetColumnSpan(head,3);root.Children.Add(head);
        var leftPanel=StudioDialog.Section(L("ProjectSharedKeysTitle"),left);Grid.SetRow(leftPanel,1);root.Children.Add(leftPanel);
        StudioDialog.Divider(root,1,1,"SessionDefaultsDivider");
        var rightPanel=StudioDialog.Section(L("SessionDefaultsEdit"),new ScrollViewer{Content=details});Grid.SetRow(rightPanel,1);Grid.SetColumn(rightPanel,2);root.Children.Add(rightPanel);
        var footer=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=8,Children={count}};
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,save}};Grid.SetColumn(actions,1);footer.Children.Add(actions);
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);root.Children.Add(footer);Content=root;
        bool refreshing=false;
        string? selectedKey=null;
        string loadedKey="",loadedValue="0";
        bool Pending()=>!string.Equals(keyInput.Text??"",loadedKey,StringComparison.Ordinal)||
            !string.Equals(valueInput.Text??"",loadedValue,StringComparison.Ordinal);
        ForgeSessionDefault[] Snapshot()=>draft.OrderBy(d=>d.Key,StringComparer.Ordinal).Select(d=>new ForgeSessionDefault(d.Key,d.Value)).ToArray();
        bool Dirty()=>!Snapshot().SequenceEqual(original.OrderBy(d=>d.Key,StringComparer.Ordinal));
        bool Candidate(out string key,out int value)
        {
            key=keyInput.Text??"";value=0;
            return (selectedKey is null||key==selectedKey)&&CollectibleScriptSettings.IsCounterKey(key)&&int.TryParse(valueInput.Text,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out value)
                &&(draft.ContainsKey(key)||draft.Count<ForgeSessionDefaults.MaxEntries);
        }
        bool Different(string key,int value)=>!draft.TryGetValue(key,out var prior)||prior!=value;
        Entry Row(string key)=>new(key,draft.TryGetValue(key,out int n)?n:null,known.GetValueOrDefault(key)?.References??[],known.GetValueOrDefault(key)?.Caption??key);
        void Review()
        {
            bool valid=Candidate(out var key,out int value),pending=Pending();
            set.IsEnabled=valid&&Different(key,value);
            revert.IsEnabled=pending;
            remove.IsEnabled=!pending&&selectedKey is string selected&&draft.ContainsKey(selected);
            create.IsEnabled=!pending||valid;
            save.IsEnabled=(!pending||valid)&&(Dirty()||pending&&valid&&Different(key,value));
            count.Text=EditorLocalization.Format("SessionDefaultsCount",draft.Count,ForgeSessionDefaults.MaxEntries);
            notice.Text=pending&&!valid?T("Исправьте ввод или отмените правку, чтобы не потерять данные.","Correct the input or revert the edit to avoid losing it."):
                pending&&valid?T("Сохранить можно сразу. При выборе другого параметра это значение останется в черновике.","Save directly. Selecting another parameter keeps this value in the draft."):
                string.IsNullOrEmpty(key)?L("SessionDefaultsChoose"):
                draft.ContainsKey(key)?L("SessionDefaultsStaged"):L("SessionDefaultImplicitZero");
            if(pending&&valid&&selectedKey is null&&(known.ContainsKey(key)||draft.ContainsKey(key)))
                notice.Text+=" "+T("Такой ключ уже существует; изменится его начальное значение.","This key already exists; its initial value will change.");
            if(selectedKey is not null&&list.SelectedItem is null)
                notice.Text+=" "+T("Выбранный параметр скрыт фильтром; его значение доступно справа.","The selected parameter is hidden by the filter; its value remains on the right.");
            var references=known.GetValueOrDefault(key)?.References??[];
            detail.Text=references.Length==0?L("SessionDefaultsNoReferences"):
                string.Join("\n\n",references.Select(r=>PortalRepairWindow.Destination.Safe(r.SceneName)+" ("+r.SceneFile+")\n"+
                    EditorLocalization.Format("SessionKeyCatalogRow",r.Usage.DisplayCaption,r.Usage.GraphReads,r.Usage.GraphWrites,r.Usage.HudReads,r.Usage.BehaviourReads,r.Usage.BehaviourWrites)));
        }
        void Refresh()
        {
            refreshing=true;
            var rows=known.Keys.Union(draft.Keys,StringComparer.Ordinal).Where(k=>(known.GetValueOrDefault(k)?.Caption??k).Contains(search.Text??"",StringComparison.OrdinalIgnoreCase))
                .OrderBy(k=>k,StringComparer.Ordinal).Select(Row).ToArray();
            list.ItemsSource=rows;list.SelectedItem=rows.FirstOrDefault(e=>e.Key==selectedKey);
            refreshing=false;Review();
        }
        void LoadForm(string? key)
        {
            refreshing=true;
            selectedKey=key;loadedKey=key??"";
            loadedValue=(key is not null&&draft.TryGetValue(key,out var value)?value:0).ToString(CultureInfo.InvariantCulture);
            keyInput.IsReadOnly=key is not null;keyInput.Text=loadedKey;valueInput.Text=loadedValue;
            refreshing=false;Refresh();
        }
        // Every persistent write still requires Save. Valid pending fields can move into the local draft,
        // but an incomplete form may never be silently discarded by selection, New or Save.
        bool StagePending()
        {
            if(!Pending())return true;
            if(!Candidate(out var key,out int value))return false;
            draft[key]=value;loadedKey=key;loadedValue=valueInput.Text??"";
            return true;
        }
        list.SelectionChanged+=(_,_)=>{
            if(refreshing||list.SelectedItem is not Entry entry)return;
            if(!StagePending()){Refresh();return;}
            LoadForm(entry.Key);
        };
        search.TextChanged+=(_,_)=>Refresh();
        // Validate synchronously when the text property changes so an immediate Save cannot lose pending text.
        void InputChanged(object? sender,AvaloniaPropertyChangedEventArgs args)
        {
            if(args.Property==TextBox.TextProperty&&!refreshing)Review();
        }
        keyInput.PropertyChanged+=InputChanged;valueInput.PropertyChanged+=InputChanged;
        create.Click+=(_,_)=>{if(!StagePending())return;LoadForm(null);keyInput.Focus();};
        set.Click+=(_,_)=>{if(!Candidate(out var key,out int value))return;draft[key]=value;LoadForm(key);};
        revert.Click+=(_,_)=>LoadForm(selectedKey);
        remove.Click+=(_,_)=>{if(Pending()||selectedKey is not string key||!draft.Remove(key))return;
            LoadForm(known.ContainsKey(key)?key:null);};
        save.Click+=(_,_)=>{Review();if(!save.IsEnabled||!StagePending())return;var rows=Snapshot();ForgeSessionDefaults.Validate(rows);Close(rows);};
        cancel.Click+=(_,_)=>Close(null);
        LoadForm(null);Opened+=(_,_)=>search.Focus();
    }
}

public partial class MainWindow
{
    private bool CanOpenSessionDefaults()=>_layoutOpen&&_currentProject is not null&&_currentScene is not null&&
        !_saving&&!_switching&&!_confirming&&!_dragEntityId.HasValue&&_runtimeService is null&&!_boundPreviewBusy;

    /// <summary>Read known keys from the real project, then save manifest defaults only after explicit confirmation.</summary>
    private async void OnSessionDefaultsClick(object? sender,Avalonia.Interactivity.RoutedEventArgs args)
    {
        if(!CanOpenSessionDefaults()||_currentProject is not {} project||_currentScene is not {} scene)return;
        bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene);
        _switching=true;
        try
        {
            var graph=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
            var report=await ProjectService.ReadProjectSharedKeysAsync(project,scene,graph?.Document,catalog);
            if(!Current())return;
            var rows=await new SessionDefaultsWindow(project,report).ShowDialog<ForgeSessionDefault[]?>(this);
            if(rows is null||!Current())return;
            var updated=await ProjectService.UpdateSessionDefaultsAsync(project,rows);
            if(Current()){_currentProject=updated;SetStatus(EditorLocalization.Get("SessionDefaultsSaved"));}
        }
        catch(Exception error)when(error is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or GraphDiagnosticException or ArgumentException)
        {if(Current()){SetStatus(error.Message);Log(error.Message);}}
        finally{_switching=false;}
    }
}
