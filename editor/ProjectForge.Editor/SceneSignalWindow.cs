using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Connect existing authored input sources to a named scene-local receiver without manually wiring cards.</summary>
internal sealed class SceneSignalWindow:Window
{
    private sealed record Choice<T>(T Value,string Caption){public override string ToString()=>Caption;}
    internal SceneSignalWindow(ForgeSceneManifest scene,GraphDocument? source,Action<SceneSignalSettings> validate,SceneSignalInput? requiredInput=null)
    {
        static string L(string ru,string en)=>SceneSignalAuthoring.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static ComboBox Combo(string name,System.Collections.IEnumerable rows)=>new(){Name=name,ItemsSource=rows,
            HorizontalAlignment=HorizontalAlignment.Stretch,MaxDropDownHeight=300};
        static StackPanel Field(string title,Control control)=>new(){Spacing=4,Children={Text(title),control}};
        Name="SceneSignalWindow";Title=L("Сигналы сцены","Scene signals");Width=870;Height=690;MinWidth=650;MinHeight=470;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var receivers=SceneSignalAuthoring.Receivers(source);
        var receiverChoices=new[]{new Choice<GraphEvent?>(null,L("Создать новый сигнал","Create new signal"))}.Concat(receivers
            .Select(e=>new Choice<GraphEvent?>(e,e.Name+" · "+e.EntryNodeId.ToString("N")[..8]))).ToArray();
        var receiver=Combo("SceneSignalReceiverChoice",receiverChoices);receiver.SelectedIndex=0;
        var name=new TextBox{Name="SceneSignalName",MaxLength=GraphNodeTypes.MaxUserEventNameLength};
        var action=Combo("SceneSignalAction",Array.Empty<Choice<SceneSignalAction>>());
        var message=new TextBox{Name="SceneSignalMessage",MaxLength=300,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=68};
        var allTargets=SceneSignalAuthoring.AvailableTargets(scene).Select(e=>new Choice<Guid>(e.Id,e.Name+" · "+e.Id.ToString("N")[..8])).ToArray();
        var selectedTargets=new List<Choice<Guid>>();
        var targetPicker=Combo("SceneSignalTarget",allTargets);
        var targets=new ListBox{Name="SceneSignalTargets",MinHeight=80,MaxHeight=145};
        var targetAdd=new Button{Name="SceneSignalTargetAdd",Content=L("Добавить объект","Add object")};
        var targetRemove=new Button{Name="SceneSignalTargetRemove",Content=L("Убрать","Remove")};
        var targetPanel=new StackPanel{Spacing=5,Children={Text(L("Точные визуальные объекты","Exact visual objects")),targetPicker,
            new WrapPanel{Children={targetAdd,targetRemove}},targets}};
        var allInputs=SceneSignalAuthoring.AvailableInputs(scene,source);
        var selectedInputs=new List<SceneSignalInputChoice>();
        if(requiredInput is not null)selectedInputs.Add(allInputs.Single(c=>c.Input==requiredInput));
        var inputPicker=Combo("SceneSignalInput",allInputs);
        var inputAdd=new Button{Name="SceneSignalInputAdd",Content=L("Подключить источник","Connect source")};
        var inputRemove=new Button{Name="SceneSignalInputRemove",Content=L("Убрать","Remove")};
        var inputs=new ListBox{Name="SceneSignalInputs",MinHeight=110,MaxHeight=185};
        var linked=Text("");linked.Name="SceneSignalLinked";
        var hint=Text("");
        var preview=Text("");preview.Name="SceneSignalPreview";
        var status=Text("");status.Name="SceneSignalStatus";status.Foreground=Brushes.Gold;
        var apply=new Button{Name="SceneSignalApply",Content=L("Создать черновик","Create draft")};apply.Classes.Add("primary");
        var cancel=new Button{Name="SceneSignalCancel",Content=L("Отмена","Cancel"),IsCancel=true};
        bool loading=false;
        GraphEvent? SelectedReceiver()=>(receiver.SelectedItem as Choice<GraphEvent?>)?.Value;
        SceneSignalReceiver? current=null;
        SceneSignalAction SelectedAction()=>(action.SelectedItem as Choice<SceneSignalAction>)?.Value??SceneSignalAction.Keep;
        Choice<SceneSignalAction> ActionChoice(SceneSignalAction value)=>new(value,value switch
        {
            SceneSignalAction.Keep=>L("Сохранить прежнее действие","Keep existing action"),
            SceneSignalAction.Show=>L("Показать декорации","Show decorations"),
            SceneSignalAction.Hide=>L("Скрыть декорации","Hide decorations"),
            _=>L("Показать сообщение","Show message")
        });
        string NewName()
        {
            string label=L("Сигнал","Signal");
            for(int i=1;i<=GraphCompiler.MaxEvents+1;i++)
            {
                string candidate=label+" "+i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if(!receivers.Any(e=>string.Equals(e.Name,candidate,StringComparison.OrdinalIgnoreCase)))return candidate;
            }
            return "";
        }

        SceneSignalSettings Read()
        {
            var entry=SelectedReceiver();var selected=SelectedAction();
            return new(entry?.EntryNodeId,selected==SceneSignalAction.Keep?entry?.Name??"":(name.Text??"").Trim(),selected,
                selected is SceneSignalAction.Show or SceneSignalAction.Hide?selectedTargets.Select(t=>t.Value).ToArray():[],
                selected==SceneSignalAction.Message?message.Text??"":"",
                selectedInputs.Select(i=>i.Input).ToArray());
        }
        void Refresh()
        {
            if(loading)return;
            var entry=SelectedReceiver();var selected=SelectedAction();var settings=Read();Guid receiverId=entry?.EntryNodeId??Guid.Empty;
            int targetLimit=current?.Targets.Length??SceneSignalSettings.MaximumTargets;
            name.IsReadOnly=selected==SceneSignalAction.Keep;message.IsVisible=selected==SceneSignalAction.Message;
            targetPanel.IsVisible=selected is SceneSignalAction.Show or SceneSignalAction.Hide;
            targetAdd.IsEnabled=targetPanel.IsVisible&&selectedTargets.Count<targetLimit&&targetPicker.SelectedItem is Choice<Guid>;
            targetRemove.IsEnabled=targets.SelectedIndex>=0;
            inputAdd.IsEnabled=selectedInputs.Count<SceneSignalSettings.MaximumInputs&&inputPicker.SelectedItem is SceneSignalInputChoice;
            inputRemove.IsEnabled=inputs.SelectedIndex>=0&&selectedInputs[inputs.SelectedIndex].Input!=requiredInput;
            bool valid=settings.SourcesAvailable(scene,source)&&(requiredInput is null||settings.Inputs.Contains(requiredInput));apply.IsEnabled=valid;
            linked.Text=entry is null?L("Новый сигнал · источники будут подключены к одному получателю.","New signal · inputs will share one receiver."):
                L("Уже подключённых отправителей: ","Existing senders: ")+(source?.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.EmitUserEvent&&
                    SceneGraphDraft.ReadId(n,"event_id")==receiverId)??0)+" · "+receiverId.ToString("N")[..8];
            hint.Text=entry is not null&&current is null?
                L("Произвольный получатель: его действие остаётся неизменным. Для редактирования откройте граф.","Custom receiver: its actions stay unchanged. Open the graph to edit them."):
                current is not null?L("UUID и ссылки сохраняются. Можно менять текст или видимость/цели без изменения числа узлов.","IDs and links are retained. Edit text or visibility/targets without changing the number of nodes."):
                L("Видимость только независимых декораций, без изменения коллайдеров.","Visibility of independent decorations only, without changing colliders.");
            var from=selectedInputs.Count==0?L("Нет новых источников","No new inputs"):string.Join(" + ",selectedInputs.Select(c=>c.Label));
            var to=selected switch
            {
                SceneSignalAction.Keep=>L("Прежнее действие","Existing action"),
                SceneSignalAction.Message=>settings.Message,
                _=>ActionChoice(selected).Caption+" · "+string.Join(", ",selectedTargets.Select(c=>c.Caption))
            };
            preview.Text=from+" → "+settings.Name+" → "+to;
            status.Text=valid?L("Готово: будет проверен весь граф. Изменения пока не записаны.","Ready: the complete graph will be checked. Nothing is saved yet."):
                L("Выберите допустимое имя, действие, цели и свободные источники. Для правки готового сигнала можно не добавлять источники.",
                    "Choose a valid name, action, targets and free inputs. Existing canonical actions may be edited without adding inputs.");
        }
        void RebindTargets()
        {
            targets.ItemsSource=selectedTargets.ToArray();targets.SelectedIndex=selectedTargets.Count-1;
            var choices=allTargets.Where(t=>!selectedTargets.Any(s=>s.Value==t.Value)).ToArray();
            targetPicker.ItemsSource=choices;targetPicker.SelectedIndex=choices.Length>0?0:-1;
        }
        void RebindInputs()
        {
            inputs.ItemsSource=selectedInputs.ToArray();inputs.SelectedIndex=selectedInputs.Count-1;
            var choices=allInputs.Where(i=>!selectedInputs.Any(s=>s.Input==i.Input)).ToArray();
            inputPicker.ItemsSource=choices;inputPicker.SelectedIndex=choices.Length>0?0:-1;
        }
        void LoadReceiver()
        {
            loading=true;
            try
            {
                var entry=SelectedReceiver();current=entry is null?null:SceneSignalAuthoring.Recognize(scene,source,entry.EntryNodeId);
                name.Text=entry?.Name??NewName();
                message.Text=current?.Message??L("Сигнал получен","Signal received");
                if(string.IsNullOrEmpty(message.Text))message.Text=L("Сигнал получен","Signal received");
                selectedTargets.Clear();
                if(current is {} old)
                    foreach(Guid id in old.Targets)selectedTargets.Add(allTargets.Single(t=>t.Value==id));
                SceneSignalAction[] options=entry is null?
                    (allTargets.Length==0?[SceneSignalAction.Message]:[SceneSignalAction.Show,SceneSignalAction.Hide,SceneSignalAction.Message]):
                    current is null?[SceneSignalAction.Keep]:current.Action==SceneSignalAction.Message?
                        [SceneSignalAction.Keep,SceneSignalAction.Message]:
                        [SceneSignalAction.Keep,SceneSignalAction.Show,SceneSignalAction.Hide];
                action.ItemsSource=options.Select(ActionChoice).ToArray();action.SelectedIndex=0;
                RebindTargets();
            }
            finally{loading=false;}
            Refresh();
        }
        receiver.SelectionChanged+=(_,_)=>LoadReceiver();action.SelectionChanged+=(_,_)=>Refresh();
        foreach(var box in new[]{name,message})box.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Refresh();};
        targetPicker.SelectionChanged+=(_,_)=>Refresh();targets.SelectionChanged+=(_,_)=>Refresh();
        inputPicker.SelectionChanged+=(_,_)=>Refresh();inputs.SelectionChanged+=(_,_)=>Refresh();
        targetAdd.Click+=(_,_)=>{if(targetPicker.SelectedItem is Choice<Guid> t&&selectedTargets.Count<(current?.Targets.Length??SceneSignalSettings.MaximumTargets)&&
            !selectedTargets.Any(x=>x.Value==t.Value)){loading=true;selectedTargets.Add(t);RebindTargets();loading=false;Refresh();}};
        targetRemove.Click+=(_,_)=>{int i=targets.SelectedIndex;if(i>=0&&i<selectedTargets.Count)
            {loading=true;selectedTargets.RemoveAt(i);RebindTargets();loading=false;Refresh();}};
        inputAdd.Click+=(_,_)=>{if(inputPicker.SelectedItem is SceneSignalInputChoice input&&selectedInputs.Count<SceneSignalSettings.MaximumInputs&&
            !selectedInputs.Any(x=>x.Input==input.Input)){loading=true;selectedInputs.Add(input);RebindInputs();loading=false;Refresh();}};
        inputRemove.Click+=(_,_)=>{int i=inputs.SelectedIndex;if(i>=0&&i<selectedInputs.Count&&selectedInputs[i].Input!=requiredInput)
            {loading=true;selectedInputs.RemoveAt(i);RebindInputs();loading=false;Refresh();}};
        cancel.Click+=(_,_)=>Close(null);
        apply.Click+=(_,_)=>{try{var s=Read();if(!s.SourcesAvailable(scene,source))throw SceneSignalAuthoring.Unavailable();validate(s);Close(s);}
            catch(Exception e)when(e is InvalidOperationException or InvalidDataException or ArgumentException or GraphDiagnosticException){status.Text=e.Message;}};
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close(null);}};
        var config=new StackPanel{Spacing=7,Children={Text(L("1 · Получатель","1 · Receiver")),Field(L("Выберите сигнал","Choose signal"),receiver),
            linked,Field(L("Имя сигнала","Signal name"),name),Field(L("Действие получателя","Receiver action"),action),message,targetPanel,hint}};
        var routes=new StackPanel{Spacing=7,Children={Text(L("2 · Источники","2 · Inputs")),
            new TextBlock{IsVisible=requiredInput is not null,TextWrapping=TextWrapping.Wrap,Text=L("Источник выбранного объекта закреплён. Можно добавить другие свободные события.","The selected object input is fixed. Other free inputs may be added.")},Text(L("До четырёх свободных источников подключаются к одному получателю. Уже занятые входы не заменяются.",
            "Up to four free inputs connect to one receiver. Existing inputs are not replaced.")),inputPicker,
            new WrapPanel{Children={inputAdd,inputRemove}},inputs,Text(L("Вход и выход из зоны независимы. Сигнал действует только на текущей сцене.",
                "Zone entry and exit are independent. Signals apply only within the active scene."))}};
        var columns=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=16,Children={config,routes}};Grid.SetColumn(routes,1);
        var heading=new StackPanel{Spacing=4,Children={new TextBlock{Text=L("Соедините событие и действие","Connect an event to an action"),FontSize=20,FontWeight=FontWeight.SemiBold},
            Text(L("Сигнал можно вызывать из разных источников без повторного создания действия.","A signal can be emitted by different inputs without duplicating its action."))}};
        var layout=new Grid{Margin=new Thickness(14),RowDefinitions=new("Auto,*,Auto,Auto,Auto"),RowSpacing=10,Children={heading}};
        var scroll=new ScrollViewer{Content=columns};Grid.SetRow(scroll,1);layout.Children.Add(scroll);
        var sample=StudioAssetCatalog.Surface(preview);Grid.SetRow(sample,2);layout.Children.Add(sample);
        Grid.SetRow(status,3);layout.Children.Add(status);
        var footer=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}};
        Grid.SetRow(footer,4);layout.Children.Add(footer);Content=layout;
        loading=true;RebindInputs();loading=false;LoadReceiver();
    }
}
