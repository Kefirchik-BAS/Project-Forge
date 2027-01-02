using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ProjectForge.VisualLogic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Portable editable source. One-based destinations allow convergence and repeat visits, zero ends the conversation.</summary>
internal sealed class DialoguePlan
{
    public string Key {get;set;}="E";
    public string ReplyKeys {get;set;}="123456789";
    public string Condition {get;set;}="";
    public string Comparison {get;set;}="eq";
    public int Required {get;set;}=1;
    public List<Page> Pages {get;set;}=[new()];
    internal static bool CheckComparison(string? operation)=>operation is "eq" or "ne" or "ge" or "gt" or "le" or "lt";
    internal static bool Evaluate(string operation,int left,int right)=>operation switch
    {"eq"=>left==right,"ne"=>left!=right,"ge"=>left>=right,"gt"=>left>right,"le"=>left<=right,"lt"=>left<right,_=>throw new InvalidOperationException(EditorLocalization.Get("DialogueInvalid"))};
    internal static string ComparisonSymbol(string operation)=>operation switch
    {"eq"=>"=","ne"=>"≠","ge"=>"≥","gt"=>">","le"=>"≤","lt"=>"<",_=>throw new InvalidOperationException(EditorLocalization.Get("DialogueInvalid"))};
    internal static string AnswerLabel(Answer answer)=>DialogueGateText.Label(answer);
    internal sealed class ReplyRequirement
    {
        public string Key {get;set;}="";
        public string Operation {get;set;}="ge";
        public int Value {get;set;}=1;
        [JsonIgnore] internal string Caption=>Key+" "+ComparisonSymbol(Operation)+" "+Value.ToString(CultureInfo.InvariantCulture);
    }
    internal sealed class Page
    {
        public string Speaker {get;set;}="";
        public string Line {get;set;}="";
        public List<Answer> Answers {get;set;}=[new()];
        public string Caption(string keys)=>(Speaker.Length>0?Speaker+" · ":"")+Line+"\n"+
            string.Join("\n",Answers.Select((a,i)=>keys[i]+". "+AnswerLabel(a)));
    }
    internal sealed class Answer
    {
        public string Text {get;set;}="→";
        public int Next {get;set;}
        public List<Effect> Actions {get;set;}=[];
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public ReplyRequirement? Requirement {get;set;}
    }
    internal sealed class Effect
    {
        public string Key {get;set;}="";
        public string Operation {get;set;}="set";
        public int Amount {get;set;}=1;
    }

    /// <summary>Bound imported documents before constructing controls. Partial drafts may still be saved.</summary>
    internal void Check(bool draft=false)
    {
        if(!CheckComparison(Comparison)||Pages.Count is <1 or >24 || ReplyKeys.Length>9 || Key.Length>8 || Condition.Length>48 ||
           !draft && (!GraphInputKeys.IsSupported(Key)||ReplyKeys.Length<Pages.Max(p=>p.Answers.Count)||ReplyKeys.Length>9||ReplyKeys.Distinct().Count()!=ReplyKeys.Length||ReplyKeys.Any(c=>!GraphInputKeys.IsSupported(c.ToString()))||ReplyKeys.Take(Pages.Max(p=>p.Answers.Count)).Any(c=>c.ToString()==Key)||Condition.Length>0&&!GraphSessionState.IsValidKey(Condition)))
            throw new InvalidOperationException(EditorLocalization.Get("DialogueInvalid"));
        foreach(var p in Pages)
        {
            if(p.Answers.Count is <1 or >9 || p.Speaker.Length>64 || p.Line.Length>300 ||
               !draft&&(string.IsNullOrWhiteSpace(p.Line)||p.Caption(ReplyKeys).Length>300))
                throw new InvalidOperationException(EditorLocalization.Get("DialogueInvalid"));
            foreach(var a in p.Answers)
            {
                if(a.Text.Length>120||!draft&&string.IsNullOrWhiteSpace(a.Text)||a.Next<0||a.Next>Pages.Count||a.Actions.Count>6||
                   a.Actions.Any(e=>e.Key.Length>48||!draft&&!GraphSessionState.IsValidKey(e.Key)||e.Operation is not ("add" or "set" or "subtract"))||a.Requirement is {} requirement&&(requirement.Key is null||!CheckComparison(requirement.Operation)||(!draft||requirement.Key.Length!=0)&&!GraphSessionState.IsValidKey(requirement.Key)))
                    throw new InvalidOperationException(EditorLocalization.Get("DialogueInvalid"));
            }
        }
    }
}

internal sealed class DialogueBoardWindow : Window
{
    private DialoguePlan _plan=new();
    private readonly Action<DialoguePlan>? _apply;
    private readonly ForgeProjectManifest? _project;
    private readonly bool _objectInteraction;
    private readonly ObjectDialogueEditShape? _existing;
    private readonly string[] _sharedKeys;
    private readonly QuestJournalEntry[] _quests;
    private readonly Dictionary<string,string> _valueLabels;
    private readonly bool _namedValues;
    private sealed record ConditionChoice(string Key,string Label,string? Operation=null,int? Threshold=null)
    {public override string ToString()=>Label;}
    private string _assetName="";
    private ProjectDialogueLibrary.Entry? _selectedAsset;
    private sealed record SaveChoice(string Name,bool Update);
    private sealed record DestinationChoice(int Number,string Label,string Detail)
    {
        public override string ToString()=>Label;
    }

    /// <summary>Show real authored text rather than requiring the user to remember a block number.</summary>
    private static DestinationChoice Destination(DialoguePlan plan,int number)
    {
        if(number==0)return new(0,L("Конец","End"),L("Завершить диалог после этого ответа.","Finish the dialogue after this reply."));
        var page=plan.Pages[number-1];
        string Short(string value)
        {
            string compact=string.Join(" ",value.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));
            return compact.Length<=26?compact:compact[..23]+"…";
        }
        string speaker=Short(page.Speaker),line=Short(page.Line);
        string label="→ "+number+" · "+(line.Length>0?line:speaker.Length>0?speaker:L("Без текста","No text"));
        string detail=L("Реплика ","Line ")+number+(number==1?L(" (начало)"," (start)"):"")+
            (page.Speaker.Length>0?" · "+page.Speaker:"")+"\n"+(page.Line.Length>0?page.Line:L("Текст ещё не задан.","Text not yet entered."));
        return new(number,label,detail);
    }
    private bool _libraryBusy;
    private readonly Canvas _board=new();
    private readonly TextBlock _status=new(){TextWrapping=TextWrapping.Wrap};
    private readonly WrapPanel _bar=new(){Orientation=Orientation.Horizontal};
    private readonly ScrollViewer _scroll=new(){HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto};
    private static string L(string ru,string en)=>EditorLocalization.Get("DialogueBoard")=="Dialogues…"?en:ru;

    /// <summary>Keep editing and file operations separate from graph insertion.</summary>
    internal DialogueBoardWindow(Action<DialoguePlan>? apply, DialoguePlan? source=null, ForgeProjectManifest? project=null, bool objectInteraction=false, IReadOnlyList<string>? sharedKeys=null,ObjectDialogueEditShape? existing=null,IReadOnlyList<QuestJournalEntry>? quests=null,IReadOnlyList<ProjectSharedKeyRow>? sharedRows=null)
    {
        _apply=apply;_project=project;_objectInteraction=objectInteraction;_existing=existing;
        _sharedKeys=(sharedKeys??Array.Empty<string>()).Where(GraphSessionState.IsValidKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        _quests=(quests??Array.Empty<QuestJournalEntry>()).Where(q=>_sharedKeys.Contains(q.State,StringComparer.Ordinal)).ToArray();
        _valueLabels=BuildValueLabels(sharedRows??Array.Empty<ProjectSharedKeyRow>());
        _namedValues=_quests.Length>0||_valueLabels.Any(p=>p.Key!=p.Value);
        if(source!=null)_plan=ProjectDialogueLibrary.Copy(source);
        Name="DialogueBoardWindow";Title=_existing is not null?L("Редактирование диалога объекта","Edit object dialogue"):_objectInteraction&&_apply is null?EditorLocalization.Get("ProjectDialogueTitle"):EditorLocalization.Get("DialogueBoard");Width=1240;Height=740;MinWidth=740;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{RowDefinitions=new("Auto,*,Auto"),Margin=new Thickness(10),RowSpacing=8};
        _scroll.Content=_board;Grid.SetRow(_scroll,1);Grid.SetRow(_status,2);
        grid.Children.Add(_bar);
        grid.Children.Add(_scroll);grid.Children.Add(_status);Content=grid;
        _status.Text=_existing is not null?L("Измените реплики, ответы, переходы и существующие действия. Количество блоков и элементов сохраняется, все UUID остаются прежними. Изменения попадут в черновик графа.","Edit lines, replies, destinations and existing effects. Keep the existing block/control counts and all UUIDs. Edits go to the graph draft."):_objectInteraction&&_apply is null?L("Создайте реплики и ответы, затем сохраните диалог в проект. Его можно открыть из редактора любого персонажа. Сцена и граф не изменятся.","Create lines and replies, then save the dialogue to the project. Open it later from any character editor. The scene and graph stay unchanged."):_objectInteraction?L("Начало с блока 1. Взаимодействие и ответы через HUD. Выберите готовые параметры проекта из списков.","Starts at block 1. Interaction and replies use the HUD. Choose existing project values from the lists."):L("Начало с блока 1. Ответы по умолчанию 1–9. Пустое условие — всегда. До 300 знаков на блок с ответами.",
            "Starts at block 1. Press 1–9 to reply. Blank condition means always. Up to 300 characters per block including answers.");
        if(_existing?.ShopSignalKey is string signal)_status.Text+="\n"+L("Сигнал открытия магазина защищён: ","Protected shop-opening signal: ")+signal+
            L(". Завершающий ответ и его увеличение сохранены; остальные реплики и действия можно менять.",
                ". The final answer and its increase are retained; other lines and effects remain editable.");
        RenderBoard();
    }

    private Button Cmd(string label,Action run)
    {
        var b=new Button{Content=label,Padding=new Thickness(7,4)};
        b.Click+=(_,_)=>{try{run();}catch(Exception ex){_status.Text=ex.Message;}};
        return b;
    }
    private static TextBox Field(string text,string hint,int width,int max,Action<string> edit)
    {
        var box=new TextBox{Text=text,PlaceholderText=hint,Width=width,MaxLength=max,HorizontalAlignment=HorizontalAlignment.Left};
        ToolTip.SetTip(box,hint);box.PropertyChanged+=(_,args)=>{if(args.Property==TextBox.TextProperty)edit(box.Text??"");};return box;
    }
    private static NumericUpDown Number(int value,Action<int> change)
    {
        var input=new NumericUpDown{Minimum=int.MinValue,Maximum=int.MaxValue,Value=value,Width=110,FormatString="0"};
        input.ValueChanged+=(_,_)=>{if(input.Value is decimal v)change((int)v);};return input;
    }

    private static ComboBox ComparisonPicker(string name,string current,Action<string> edit)
    {
        string[] options=["eq","ne","ge","gt","le","lt"];
        var select=new ComboBox{Name=name,Width=62,ItemsSource=options.Select(DialoguePlan.ComparisonSymbol).ToArray(),SelectedIndex=Array.IndexOf(options,current)};
        select.SelectionChanged+=(_,_)=>{if(select.SelectedIndex>=0)edit(options[select.SelectedIndex]);};return select;
    }

    /// <summary>Rebuild only on structural edits. Arrow endpoints follow each individual response row.</summary>
    private void RenderBoard()
    {
        _bar.Children.Clear();_board.Children.Clear();
        if(_project!=null&&_existing is null)
        {
            var open=Cmd(L("Диалоги проекта…","Project dialogues…"),async()=>await ProjectLibraryAsync(false));open.Name="DialogueLibraryOpen";_bar.Children.Add(open);
            var save=Cmd(L("Сохранить в проект…","Save to project…"),async()=>await ProjectLibraryAsync(true));save.Name="DialogueLibrarySave";_bar.Children.Add(save);
        }
        if(_existing is null)
        {
            _bar.Children.Add(Cmd(L("Импорт JSON…","Import JSON…"),async()=>await FileAsync(false)));
            _bar.Children.Add(Cmd(L("Экспорт JSON…","Export JSON…"),async()=>await FileAsync(true)));
        }
        if(!_objectInteraction)
        {
            _bar.Children.Add(new TextBlock{Text=L("Старт","Start"),VerticalAlignment=VerticalAlignment.Center});
            _bar.Children.Add(Field(_plan.Key,L("Клавиша","Key"),70,8,s=>_plan.Key=s.Trim().Length==1?s.Trim().ToUpperInvariant():s.Trim()));
            _bar.Children.Add(new TextBlock{Text=L("Ответы","Replies"),VerticalAlignment=VerticalAlignment.Center});
            _bar.Children.Add(Field(_plan.ReplyKeys,L("Клавиши ответов по порядку","Reply keys in order"),108,9,s=>_plan.ReplyKeys=s.Trim().ToUpperInvariant()));
        }
        else _bar.Children.Add(new TextBlock{Text=L("Ответы — кнопки HUD","Replies — HUD buttons"),VerticalAlignment=VerticalAlignment.Center});
        if(_existing is null||_existing.Condition.HasValue)
        {
            _bar.Children.Add(new TextBlock{Text=L("Если","If"),VerticalAlignment=VerticalAlignment.Center});
            var comparison=ComparisonPicker("DialogueStartComparison",_plan.Comparison,v=>_plan.Comparison=v);
            var required=Number(_plan.Required,v=>_plan.Required=v);required.Name="DialogueStartRequired";
            Control condition=_objectInteraction?ConditionKeyField(_plan.Condition,_plan.Comparison,_plan.Required,_existing is null,165,v=>_plan.Condition=v,comparison,required):
                Field(_plan.Condition,L("Если ключ сессии","If session key"),165,48,v=>_plan.Condition=v.Trim());
            condition.Name="DialogueStartCondition";_bar.Children.Add(condition);_bar.Children.Add(comparison);_bar.Children.Add(required);
        }
        else _bar.Children.Add(new TextBlock{Text=L("Без условия начала","No start condition"),VerticalAlignment=VerticalAlignment.Center});
        if(_existing is null)_bar.Children.Add(Cmd(L("+ Реплика","+ Line"),()=>Append(null)));
        var preview=Cmd(L("Проверить","Preview"),async()=>await PreviewAsync());preview.Name="DialogueBoardPreviewOpen";_bar.Children.Add(preview);
        if(_apply!=null)
        {
            var insert=Cmd(_existing is not null?L("Изменить черновик","Update draft"):_objectInteraction?L("Создать черновик","Create draft"):L("Добавить в граф","Insert into graph"),()=>{var plan=CheckedPlan();_apply(plan);Close(plan);});
            insert.Name="DialogueBoardApply";insert.Classes.Add("primary");_bar.Children.Add(insert);
        }
        foreach(var control in _bar.Children)control.Margin=new Thickness(0,0,6,5);
        var links=new List<(int From,int To,Control Row)>();
        var cards=new List<Border>();
        var targets=new List<(ComboBox Picker,DialoguePlan.Answer Answer,int Offset,bool Protected)>();
        bool refreshingDestinations=false;
        void UpdateDestinationTooltip(ComboBox picker,DialoguePlan.Answer answer,bool isProtected)
        {
            string detail=Destination(_plan,answer.Next).Detail;
            ToolTip.SetTip(picker,isProtected?L("Конец диалога открывает магазин; переход защищён.","The dialogue ending opens the shop; its destination is protected.")+"\n"+detail:
                L("Куда перейти после ответа","Destination after this reply")+"\n"+detail);
        }
        DestinationChoice[] Choices(int offset)=>Enumerable.Range(offset,_plan.Pages.Count+1-offset).Select(n=>Destination(_plan,n)).ToArray();
        void RefreshDestinations()
        {
            // Editing a line or speaker does not rebuild the board or alter any selected destination.
            refreshingDestinations=true;
            try
            {
                var withEnd=Choices(0);var withoutEnd=Choices(1);
                foreach(var (picker,answer,offset,isProtected) in targets)
                {
                    var choices=offset==0?withEnd:withoutEnd;
                    if(picker.ItemsSource is not DestinationChoice[] old||!old.SequenceEqual(choices))
                    {
                        picker.ItemsSource=choices;
                        picker.SelectedIndex=answer.Next-offset;
                    }
                    UpdateDestinationTooltip(picker,answer,isProtected);
                }
            }
            finally{refreshingDestinations=false;}
        }
        foreach(var p in _plan.Pages)
        {
            int index=cards.Count;
            var body=new StackPanel{Spacing=5};
            var header=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};
            header.Children.Add(new TextBlock{Text="◆ "+(index+1)+(index==0?L(" · Начало"," · Start"):""),Foreground=Brushes.Gold,VerticalAlignment=VerticalAlignment.Center});
            header.Children.Add(Field(p.Speaker,L("Кто говорит","Speaker"),index==0?230:245,64,s=>{p.Speaker=s;RefreshDestinations();}));
            if(index>0&&_existing is null)header.Children.Add(Cmd("×",()=>{
                if(_plan.Pages.SelectMany(x=>x.Answers).Any(a=>a.Next==index+1))
                {_status.Text=L("Сначала перенаправьте входящие ответы.","Redirect incoming answers first.");return;}
                _plan.Pages.RemoveAt(index);foreach(var a in _plan.Pages.SelectMany(x=>x.Answers))if(a.Next>index+1)a.Next--;RenderBoard();
            }));
            body.Children.Add(header);
            var line=Field(p.Line,L("Реплика","Line"),352,300,s=>{p.Line=s;RefreshDestinations();});
            line.Name="DialogueLine"+index;line.AcceptsReturn=true;line.TextWrapping=TextWrapping.Wrap;line.Height=76;body.Children.Add(line);
            foreach(var a in p.Answers)
            {
                var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4};
                row.Children.Add(new TextBlock{Text=(p.Answers.IndexOf(a)+1)+".",Foreground=Brushes.MediumAquamarine,VerticalAlignment=VerticalAlignment.Center});
                row.Children.Add(Field(a.Text,L("Ответ","Reply"),240,120,s=>a.Text=s));
                bool canEnd=_existing is null||_existing.Close.HasValue;
                int offset=canEnd?0:1;
                int answerIndex=p.Answers.IndexOf(a);
                bool protectedAnswer=_existing?.ProtectedShopEffects?.Any(e=>e.Page==index&&e.Answer==answerIndex)==true;
                var target=new ComboBox{Name="DialogueReplyDestination"+index+"_"+answerIndex,HorizontalAlignment=HorizontalAlignment.Stretch,ItemsSource=Choices(offset),
                    SelectedIndex=a.Next-offset,IsEnabled=!protectedAnswer};
                target.ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<DestinationChoice>((choice,_)=>{
                    if(choice is null)return null;
                    var text=new TextBlock{Text=choice.Label,TextTrimming=TextTrimming.CharacterEllipsis};
                    ToolTip.SetTip(text,choice.Detail);return text;
                });
                targets.Add((target,a,offset,protectedAnswer));UpdateDestinationTooltip(target,a,protectedAnswer);
                target.SelectionChanged+=(_,_)=>{
                    if(!refreshingDestinations&&target.SelectedItem is DestinationChoice destination&&a.Next!=destination.Number)
                    {a.Next=destination.Number;RenderBoard();}
                };
                if(_existing is null)
                {
                    var add=Cmd("+ ↗",()=>Append(a));ToolTip.SetTip(add,L("Новая связанная реплика","New linked line"));row.Children.Add(add);
                    if(p.Answers.Count>1)row.Children.Add(Cmd("×",()=>{p.Answers.Remove(a);RenderBoard();}));
                }
                // Keep the destination readable on its own row; the actual graph wire originates here.
                body.Children.Add(row);
                var destinationRow=new Grid{ColumnDefinitions=new("Auto,*"),ColumnSpacing=6};
                destinationRow.Children.Add(new TextBlock{Text=L("Переход","Go to"),FontSize=11,VerticalAlignment=VerticalAlignment.Center});
                Grid.SetColumn(target,1);destinationRow.Children.Add(target);body.Children.Add(destinationRow);
                if(a.Next>0)links.Add((index,a.Next-1,target));
                string suffix=index.ToString(CultureInfo.InvariantCulture)+"_"+answerIndex.ToString(CultureInfo.InvariantCulture);
                if(a.Requirement is {} requirement)
                {
                    var gate=new StackPanel{Spacing=3};
                    gate.Children.Add(new TextBlock{Text=protectedAnswer?L("🔒 Условие ответа, связанного с магазином","🔒 Shop-linked reply condition"):L("Ответ доступен, если…","Reply available if…"),FontSize=11,TextWrapping=TextWrapping.Wrap});
                    Panel fields=_objectInteraction&&NamedValues?new WrapPanel{Orientation=Orientation.Horizontal,IsEnabled=!protectedAnswer}:
                        new StackPanel{Orientation=Orientation.Horizontal,Spacing=4,IsEnabled=!protectedAnswer};
                    var comparison=ComparisonPicker("DialogueReplyRequirementOperation"+suffix,requirement.Operation,v=>requirement.Operation=v);
                    var amount=Number(requirement.Value,v=>requirement.Value=v);amount.Name="DialogueReplyRequirementValue"+suffix;
                    Control gateKey=_objectInteraction?ConditionKeyField(requirement.Key,requirement.Operation,requirement.Value,false,133,v=>requirement.Key=v,comparison,amount):
                        Field(requirement.Key,L("Ключ условия","Condition key"),133,48,v=>requirement.Key=v.Trim());
                    gateKey.Name="DialogueReplyRequirementKey"+suffix;fields.Children.Add(gateKey);
                    fields.Children.Add(comparison);fields.Children.Add(amount);
                    if(_existing is null&&!protectedAnswer){var removeGate=Cmd("×",()=>{a.Requirement=null;RenderBoard();});removeGate.Name="DialogueReplyRequirementRemove"+suffix;ToolTip.SetTip(removeGate,L("Убрать условие ответа","Remove reply condition"));fields.Children.Add(removeGate);}
                    gate.Children.Add(fields);body.Children.Add(gate);
                }
                else if(_existing is null&&!protectedAnswer)
                {
                    var addGate=Cmd(L("+ Условие ответа","+ Reply condition"),()=>{a.Requirement=new();RenderBoard();});addGate.Name="DialogueReplyRequirementAdd"+suffix;body.Children.Add(addGate);
                }
                foreach(var effect in a.Actions)
                {
                    int effectIndex=a.Actions.IndexOf(effect);
                    bool protectedEffect=_existing?.ProtectedShopEffects?.Any(e=>e.Page==index&&e.Answer==answerIndex&&e.Effect==effectIndex)==true;
                    if(protectedEffect)body.Children.Add(new TextBlock{Text=L("🔒 Сигнал магазина: ","🔒 Shop signal: ")+effect.Key,
                        TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold});
                    Panel action=_objectInteraction&&NamedValues?new WrapPanel{Orientation=Orientation.Horizontal,IsEnabled=!protectedEffect}:
                        new StackPanel{Orientation=Orientation.Horizontal,Spacing=4,IsEnabled=!protectedEffect};
                    Control effectKey=_objectInteraction?SharedKeyField(effect.Key,false,133,v=>effect.Key=v):Field(effect.Key,L("Ключ сессии","Session key"),133,48,v=>effect.Key=v.Trim());
                    effectKey.Name="DialogueReplyEffectKey"+index+"_"+answerIndex+"_"+effectIndex;
                    action.Children.Add(effectKey);
                    string[] ops=["set","add","subtract"];
                    var op=new ComboBox{ItemsSource=new[]{"=","+","−"},SelectedIndex=Array.IndexOf(ops,effect.Operation),Width=58};
                    op.SelectionChanged+=(_,_)=>{if(op.SelectedIndex>=0)effect.Operation=ops[op.SelectedIndex];};
                    action.Children.Add(op);action.Children.Add(Number(effect.Amount,v=>effect.Amount=v));
                    if(_existing is null)action.Children.Add(Cmd("×",()=>{a.Actions.Remove(effect);RenderBoard();}));body.Children.Add(action);
                }
                if(_existing is null&&a.Actions.Count<6)body.Children.Add(Cmd(L("+ Действие","+ Action"),()=>{a.Actions.Add(new());RenderBoard();}));
            }
            if(_existing is null&&p.Answers.Count<9)body.Children.Add(Cmd(L("+ Ответ","+ Reply"),()=>{p.Answers.Add(new());RenderBoard();}));
            var card=new Border{Child=body,Padding=new Thickness(10),Width=398,Background=Brush.Parse("#222936"),
                BorderBrush=Brush.Parse(p.Answers.Count>1?"#56CFA7":"#E5AE54"),BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(8)};
            cards.Add(card);_board.Children.Add(card);
        }
        ArrangeBoard(cards,links);
    }

    /// <summary>Reuse the project catalogue's exact titles; never guess a title for an unnamed key.</summary>
    private Dictionary<string,string> BuildValueLabels(IReadOnlyList<ProjectSharedKeyRow> rows)
    {
        var named=rows.Where(r=>_sharedKeys.Contains(r.Key,StringComparer.Ordinal)).ToDictionary(r=>r.Key,StringComparer.Ordinal);
        var items=(_project is {} p?ProjectItems.List(p):[]).ToDictionary(i=>i.QuantityKey,i=>i.Name,StringComparer.Ordinal);
        var labels=_sharedKeys.ToDictionary(k=>k,k=>named.GetValueOrDefault(k)?.FriendlyCaption??
            items.GetValueOrDefault(k)??k,StringComparer.Ordinal);
        // Prefer a distinct scene name for duplicate object captions; use the exact key only if still ambiguous.
        foreach(var group in labels.GroupBy(pair=>pair.Value,StringComparer.CurrentCultureIgnoreCase).Where(g=>g.Count()>1).ToArray())
        foreach(var pair in group)
        {
            if(named.GetValueOrDefault(pair.Key) is {} row&&row.ItemName is null&&row.FriendlyCaption is string title)
            {
                var scenes=row.References.Where(r=>r.Usage.Caption==title).Select(r=>r.SceneName)
                    .Distinct(StringComparer.CurrentCultureIgnoreCase).ToArray();
                if(scenes.Length==1)labels[pair.Key]=pair.Value+" · "+scenes[0];
            }
        }
        foreach(var group in labels.GroupBy(pair=>pair.Value,StringComparer.CurrentCultureIgnoreCase).Where(g=>g.Count()>1).ToArray())
        foreach(var pair in group)
            if(pair.Value!=pair.Key)labels[pair.Key]=pair.Value+" · "+pair.Key;
        return labels;
    }

    private string QuestName(QuestJournalEntry entry)
    {
        string label=entry.Title+" · "+entry.SceneName;
        if(_quests.Count(q=>string.Equals(q.Title,entry.Title,StringComparison.CurrentCultureIgnoreCase)&&
            string.Equals(q.SceneName,entry.SceneName,StringComparison.CurrentCultureIgnoreCase))>1)
            label+=" · "+entry.Entry.ToString("N")[..8];
        return label;
    }

    private string ValueName(string key)
    {
        var quest=_quests.SingleOrDefault(q=>q.State==key);
        return quest is not null?L("Этап задания: ","Quest stage: ")+QuestName(quest):_valueLabels.GetValueOrDefault(key)??key;
    }

    private string ConditionName(string key,string operation,int value)
    {
        var quest=_quests.SingleOrDefault(q=>q.State==key);
        if(quest is not null&&value==quest.Goals.Length+1&&operation is "eq" or "ne")
            return (operation=="eq"?L("Задание завершено: ","Quest complete: "):L("Задание не завершено: ","Quest not complete: "))+QuestName(quest);
        return ValueName(key)+" "+DialoguePlan.ComparisonSymbol(operation)+" "+value.ToString(CultureInfo.InvariantCulture);
    }

    private IEnumerable<string> OrderedKeys(string current)=>_sharedKeys.OrderBy(ValueName,StringComparer.CurrentCultureIgnoreCase)
        .ThenBy(k=>k,StringComparer.Ordinal).Concat(current.Length>0&&!_sharedKeys.Contains(current,StringComparer.Ordinal)?new[]{current}:Array.Empty<string>());
    private string SelectionLabel(string key)=>ValueName(key)+(_sharedKeys.Contains(key,StringComparer.Ordinal)?"":
        " · "+L("нет в проекте","missing in project"));
    private bool NamedValues=>_namedValues;

    /// <summary>Use an existing quest's real terminal state without asking the author for its internal value.</summary>
    private Control ConditionKeyField(string current,string operation,int threshold,bool optional,int width,Action<string> edit,ComboBox comparison,NumericUpDown amount)
    {
        if(_quests.Length==0)return SharedKeyField(current,optional,width,edit);
        var values=OrderedKeys(current);
        var choices=new List<ConditionChoice>{new("",optional?L("Всегда","Always"):L("Выберите параметр","Choose a value"))};
        foreach(var quest in _quests)
        {
            choices.Add(new(quest.State,L("Задание завершено: ","Quest complete: ")+QuestName(quest),"eq",quest.Goals.Length+1));
            choices.Add(new(quest.State,L("Задание не завершено: ","Quest not complete: ")+QuestName(quest),"ne",quest.Goals.Length+1));
        }
        foreach(string value in values)choices.Add(new(value,SelectionLabel(value)));
        var selected=choices.FirstOrDefault(c=>c.Key==current&&c.Operation==operation&&c.Threshold==threshold)??
            choices.Single(c=>c.Key==current&&c.Operation is null);
        var select=new ComboBox{Width=width<150?352:260,ItemsSource=choices.ToArray(),SelectedItem=selected,MaxDropDownHeight=420};
        select.ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<ConditionChoice>((choice,_)=>{
            if(choice is null)return null;
            var text=new TextBlock{Text=choice.Label,TextWrapping=TextWrapping.Wrap};ToolTip.SetTip(text,ChoiceDetail(choice));return text;
        });
        void Show(ConditionChoice choice,bool explicitSelection)
        {
            bool preset=choice.Operation is not null;
            comparison.IsEnabled=amount.IsEnabled=!preset;
            ToolTip.SetTip(select,ChoiceDetail(choice));
            if(!explicitSelection)return;
            edit(choice.Key);
            if(preset)
            {
                comparison.SelectedIndex=choice.Operation=="eq"?0:1;
                amount.Value=choice.Threshold!.Value;
            }
        }
        Show(selected,false);
        select.SelectionChanged+=(_,_)=>{if(select.SelectedItem is ConditionChoice choice)Show(choice,true);};
        return select;
    }

    private static string ChoiceDetail(ConditionChoice choice)=>choice.Key.Length==0||choice.Key==choice.Label?
        choice.Label:choice.Label+"\n"+choice.Key;

    private Control SharedKeyField(string current,bool optional,int width,Action<string> edit)
    {
        var choices=new[]{new ConditionChoice("",optional?L("Всегда","Always"):L("Выберите параметр","Choose a value"))}
            .Concat(OrderedKeys(current).Select(key=>new ConditionChoice(key,SelectionLabel(key)))).ToArray();
        var selected=choices.Single(c=>c.Key==current);
        var select=new ComboBox{Width=NamedValues?(width<150?352:260):width,ItemsSource=choices,SelectedItem=selected,MaxDropDownHeight=420};
        select.ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<ConditionChoice>((choice,_)=>{
            if(choice is null)return null;
            var text=new TextBlock{Text=choice.Label,TextWrapping=TextWrapping.Wrap};ToolTip.SetTip(text,ChoiceDetail(choice));return text;
        });
        ToolTip.SetTip(select,ChoiceDetail(selected));
        select.SelectionChanged+=(_,_)=>{if(select.SelectedItem is ConditionChoice choice)
            {ToolTip.SetTip(select,ChoiceDetail(choice));edit(choice.Key);}};
        return select;
    }
    private DialoguePlan CheckedPlan()
    {
        var copy=ProjectDialogueLibrary.Copy(_plan);
        if(_objectInteraction)
        {
            copy.Key="E";copy.ReplyKeys="123456789";
            if(copy.Condition.Length>0&&!_sharedKeys.Contains(copy.Condition,StringComparer.Ordinal)||copy.Pages.SelectMany(p=>p.Answers).SelectMany(a=>a.Actions).Any(e=>!_sharedKeys.Contains(e.Key,StringComparer.Ordinal))||copy.Pages.SelectMany(p=>p.Answers).Any(a=>a.Requirement is {} requirement&&!_sharedKeys.Contains(requirement.Key,StringComparer.Ordinal)))
                throw new InvalidOperationException(L("Выберите существующие параметры проекта для условия и действий.","Choose existing project values for the condition and effects."));
        }
        copy.Check();
        if(_existing is not null&&!_existing.PreservesShopSignal(copy))throw new InvalidOperationException(L(
            "Нельзя менять защищённое увеличение сигнала магазина, его ключ или завершение ответа, либо добавлять другие записи этого сигнала.",
            "The protected shop signal increase, its key and final answer must remain unchanged; no additional writers of that signal are allowed."));
        if(_existing is not null&&!_existing.Accepts(copy))throw new InvalidOperationException(L("Сохраните существующие блоки, число ответов, действий и условие завершения.","Keep the existing blocks, reply/effect counts and ending condition."));
        return copy;
    }
    /// <summary>Save and load exact detached named snapshots; no graph or scene is changed.</summary>
    private async Task ProjectLibraryAsync(bool save)
    {
        if(_project is null||_libraryBusy)return;_libraryBusy=true;
        try
        {
            if(save)
            {
                var dialog=new Window{Title=L("Сохранить диалог в проект","Save project dialogue"),Width=540,Height=285,WindowStartupLocation=WindowStartupLocation.CenterOwner};
                var name=new TextBox{Name="DialogueLibraryName",Text=_assetName,MaxLength=80,PlaceholderText=L("Название диалога","Dialogue name")};
                var accept=new Button{Name="DialogueLibrarySaveApply",Content=L("Сохранить новую копию","Save new copy")};accept.Classes.Add("primary");
                accept.Click+=(_,_)=>{if(!string.IsNullOrWhiteSpace(name.Text))dialog.Close(new SaveChoice(name.Text.Trim(),false));};
                var cancel=new Button{Content=L("Отмена","Cancel")};cancel.Click+=(_,_)=>dialog.Close(null);
                var options=new WrapPanel{Children={accept}};
                var previous=_apply is null?_selectedAsset:null;
                if(previous is not null)
                {
                    var update=new Button{Name="DialogueLibraryUpdateApply",Content=L("Обновить выбранный","Update selected")};
                    update.Click+=(_,_)=>{if(!string.IsNullOrWhiteSpace(name.Text))dialog.Close(new SaveChoice(name.Text.Trim(),true));};
                    options.Children.Add(update);
                }
                options.Children.Add(cancel);
                string explanation=previous is null?L("Диалог сохраняется отдельно. Старые копии и уже созданные графы не изменятся.","The dialogue is saved separately. Older copies and existing graphs will not change."):
                    L("Обновить источник «","Update source “")+previous.Name+L("» или создать независимую копию. Уже созданные графы не изменятся.","” or create an independent copy. Existing graphs will not change.");
                dialog.Content=new StackPanel{Spacing=10,Margin=new Thickness(16),Children={new TextBlock{Text=explanation,TextWrapping=TextWrapping.Wrap},name,options}};
                var chosen=await dialog.ShowDialog<SaveChoice?>(this);if(chosen is null)return;
                var entry=chosen.Update&&previous is not null?await ProjectDialogueLibrary.UpdateAsync(_project,previous,chosen.Name,_plan):await ProjectDialogueLibrary.SaveNewAsync(_project,chosen.Name,_plan);
                _selectedAsset=entry;_assetName=entry.Name;_status.Text=L("Сохранено в проекте: ","Saved in project: ")+entry.Name+" · "+entry.Id.ToString("N")[..8];
            }
            else
            {
                var listing=await ProjectDialogueLibrary.ReadCatalogAsync(_project);
                var dialog=new Window{Title=L("Диалоги проекта","Project dialogues"),Width=550,Height=480,WindowStartupLocation=WindowStartupLocation.CenterOwner};
                var search=new TextBox{Name="DialogueLibrarySearch",PlaceholderText=L("Название или UUID","Name or UUID")};
                var list=new ListBox{Name="DialogueLibraryList",ItemsSource=listing.Entries,Height=285};
                var open=new Button{Name="DialogueLibraryOpenApply",Content=L("Открыть вместо текущего черновика","Replace current draft"),IsEnabled=false};open.Classes.Add("primary");
                list.SelectionChanged+=(_,_)=>open.IsEnabled=list.SelectedItem is ProjectDialogueLibrary.Entry;
                search.TextChanged+=(_,_)=>{string q=(search.Text??"").Trim();list.ItemsSource=listing.Entries.Where(r=>r.Name.Contains(q,StringComparison.CurrentCultureIgnoreCase)||r.Id.ToString("N").Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();list.SelectedItem=null;};
                open.Click+=(_,_)=>{if(list.SelectedItem is ProjectDialogueLibrary.Entry row)dialog.Close(row);};
                var cancel=new Button{Content=L("Отмена","Cancel")};cancel.Click+=(_,_)=>dialog.Close(null);
                dialog.Content=new StackPanel{Margin=new Thickness(16),Spacing=8,Children={search,new TextBlock{Text=L("Найдено: ","Found: ")+listing.Entries.Length+L(" · пропущено: "," · skipped: ")+listing.Skipped+(listing.Incomplete?L(" · список ограничен"," · list limited"):"")},list,new WrapPanel{Children={open,cancel}}}};
                var selected=await dialog.ShowDialog<ProjectDialogueLibrary.Entry?>(this);if(selected is null)return;
                var loaded=await ProjectDialogueLibrary.ReadSelectedAsync(_project,selected);
                _plan=loaded.Plan;_selectedAsset=selected;_assetName=loaded.Name;RenderBoard();_status.Text=L("Открыта копия: ","Opened a copy: ")+loaded.Name;
            }
        }
        catch(Exception e){_status.Text=e.Message;}
        finally{_libraryBusy=false;}
    }
    /// <summary>Walk replies with a private copy of the consequences, without touching the live scene.</summary>
    /// <summary>Rehearse with detached project defaults and user-editable sample values.</summary>
    private async Task PreviewAsync()
    {
        try
        {
            var plan=CheckedPlan();
            var dialog=new Window{Name="DialogueBoardPreview",Title=Title,Width=590,Height=560,MinWidth=440,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var panel=new StackPanel{Spacing=8,Margin=new Thickness(10)};
            var status=new TextBlock{Name="DialoguePreviewStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
            var keys=(plan.Condition.Length==0?Enumerable.Empty<string>():new[]{plan.Condition})
                .Concat(plan.Pages.SelectMany(p=>p.Answers).Where(a=>a.Requirement is not null).Select(a=>a.Requirement!.Key))
                .Concat(plan.Pages.SelectMany(p=>p.Answers).SelectMany(a=>a.Actions).Select(e=>e.Key))
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            var initial=(_project is {} project?ForgeSessionDefaults.CreateSession(project):null)??new GraphSessionState();
            var state=initial.Clone();
            bool StartAllowed()=>plan.Condition.Length==0||DialoguePlan.Evaluate(plan.Comparison,state.Read(plan.Condition),plan.Required);
            int current=StartAllowed()?1:-1;
            var keyChoice=new ComboBox{Name="DialoguePreviewKey",ItemsSource=keys,SelectedIndex=keys.Length>0?0:-1,HorizontalAlignment=HorizontalAlignment.Stretch};
            keyChoice.ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<string>((key,_)=>{
                if(key is null)return null;
                var text=new TextBlock{Text=ValueName(key),TextWrapping=TextWrapping.Wrap};ToolTip.SetTip(text,key);return text;
            });
            var sample=Number(0,_=>{});sample.Name="DialoguePreviewValue";
            Button ActionButton(string name,string label,Action action)
            {
                var button=new Button{Name=name,Content=label,HorizontalAlignment=HorizontalAlignment.Stretch};
                button.Click+=(_,_)=>{try{action();}catch(Exception error){status.Text=error.Message;}};return button;
            }
            void UpdateSample(){sample.Value=keyChoice.SelectedItem is string key?state.Read(key):0;}
            var apply=ActionButton("DialoguePreviewSetValue",L("Применить пробное значение","Set sample value"),()=>{
                if(keyChoice.SelectedItem is not string key||sample.Value is not decimal number||number!=decimal.Truncate(number)||number<int.MinValue||number>int.MaxValue||!state.TryWrite(key,(int)number))
                    throw new InvalidOperationException(L("Недопустимое пробное значение.","Invalid sample value."));
                Render();
            });
            var reset=ActionButton("DialoguePreviewReset",L("Сначала с исходными значениями","Restart with initial values"),()=>{state=initial.Clone();current=StartAllowed()?1:-1;Render();});
            var header=new StackPanel{Spacing=5,Children={new TextBlock{Text=L("Пробный запуск: игровые данные не изменяются.","Rehearsal: game data never changes."),TextWrapping=TextWrapping.Wrap},keyChoice,new WrapPanel{Children={sample,apply}},reset,status}};
            keyChoice.IsVisible=sample.IsVisible=apply.IsVisible=keys.Length>0;keyChoice.SelectionChanged+=(_,_)=>UpdateSample();
            var dock=new DockPanel{Margin=new Thickness(12),LastChildFill=true};DockPanel.SetDock(header,Dock.Top);dock.Children.Add(header);dock.Children.Add(new ScrollViewer{Content=panel});dialog.Content=dock;
            void Render()
            {
                panel.Children.Clear();status.Text="";UpdateSample();
                if(current<0)
                {
                    bool allowed=StartAllowed();
                    panel.Children.Add(new TextBlock{Text=(allowed?L("Начало доступно: ","Start available: "):L("Начало заблокировано: ","Start blocked: "))+ConditionName(plan.Condition,plan.Comparison,plan.Required)+L(" · сейчас "," · current ")+state.Read(plan.Condition),TextWrapping=TextWrapping.Wrap});
                    var start=ActionButton("DialoguePreviewStart",L("Начать диалог","Start dialogue"),()=>{if(StartAllowed()){current=1;Render();}});start.IsEnabled=allowed;panel.Children.Add(start);
                }
                else if(current>0)
                {
                    var p=plan.Pages[current-1];panel.Children.Add(new TextBlock{Text=L("Реплика ","Line ")+current+(current==1?L(" · начало"," · start"):"")+(p.Speaker.Length>0?" · "+p.Speaker:""),Foreground=Brushes.Gold});panel.Children.Add(new TextBlock{Text=p.Line,TextWrapping=TextWrapping.Wrap});
                    for(int i=0;i<p.Answers.Count;i++)
                    {
                        var answer=p.Answers[i];var req=answer.Requirement;
                        bool allowed=req is null||DialoguePlan.Evaluate(req.Operation,state.Read(req.Key),req.Value);
                        var reply=ActionButton("DialoguePreviewReply"+i.ToString(CultureInfo.InvariantCulture),DialoguePlan.AnswerLabel(answer),()=>{
                            if(answer.Requirement is {} gate&&!DialoguePlan.Evaluate(gate.Operation,state.Read(gate.Key),gate.Value)){status.Text="Требуется / Requires: "+ConditionName(gate.Key,gate.Operation,gate.Value);return;}
                            var proposed=state.Clone();
                            foreach(var effect in answer.Actions)
                            {
                                int v=proposed.Read(effect.Key),next=effect.Operation switch{"set"=>effect.Amount,"add"=>checked(v+effect.Amount),"subtract"=>checked(v-effect.Amount),_=>throw new InvalidOperationException(EditorLocalization.Get("DialogueInvalid"))};
                                if(!proposed.TryWrite(effect.Key,next))throw new InvalidOperationException(L("Достигнут предел общих параметров; ответ не применён.","Shared-value limit reached; reply not applied."));
                            }
                            state=proposed;current=answer.Next;Render();
                        });
                        // This is an author rehearsal: disclose the exact route and prescribed operations, without changing game data.
                        var destination=Destination(plan,answer.Next);
                        string effects=string.Join("; ",answer.Actions.Select(effect=>ValueName(effect.Key)+" · "+(effect.Operation switch
                        {
                            "set"=>L("установить","set"),"add"=>L("прибавить","add"),"subtract"=>L("вычесть","subtract"),_=>effect.Operation
                        })+" "+effect.Amount.ToString(CultureInfo.InvariantCulture)));
                        reply.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                        reply.Content=new StackPanel{Spacing=3,Children={
                            new TextBlock{Text=DialoguePlan.AnswerLabel(answer),TextWrapping=TextWrapping.Wrap},
                            new TextBlock{Name="DialoguePreviewOutcome"+i.ToString(CultureInfo.InvariantCulture),Text=destination.Label+
                                (effects.Length>0?"\n"+effects:""),FontSize=12,Opacity=.8,TextWrapping=TextWrapping.Wrap}}};
                        ToolTip.SetTip(reply,destination.Detail+(effects.Length>0?"\n"+effects:""));
                        panel.Children.Add(reply);
                        if(req is not null)panel.Children.Add(new TextBlock{Text=(allowed?L("✓ Условие выполнено: ","✓ Requirement met: "):"Требуется / Requires: ")+ConditionName(req.Key,req.Operation,req.Value)+L(" · сейчас "," · current ")+state.Read(req.Key),TextWrapping=TextWrapping.Wrap,Foreground=allowed?Brushes.MediumAquamarine:Brushes.Gold});
                    }
                }
                else panel.Children.Add(new TextBlock{Text=L("Диалог завершён.","Dialogue ended.")});
                panel.Children.Add(new TextBlock{Text=L("Пробные значения: начальные параметры проекта, остальные — 0. Измените любое значение выше.","Sample values: project initial values, others start at 0. Change any value above."),Opacity=.7,TextWrapping=TextWrapping.Wrap});
                foreach(var pair in state.Inspect().Where(pair=>keys.Contains(pair.Key,StringComparer.Ordinal)).Take(20))panel.Children.Add(new TextBlock{Text=ValueName(pair.Key)+" = "+pair.Value.ToString(CultureInfo.InvariantCulture)});
            }
            Render();await dialog.ShowDialog(this);
        }
        catch(Exception ex){_status.Text=ex.Message;}
    }

    private void Append(DialoguePlan.Answer? answer)
    {
        if(_plan.Pages.Count>=24){_status.Text=L("До 24 блоков","Up to 24 blocks");return;}
        _plan.Pages.Add(new());if(answer!=null)answer.Next=_plan.Pages.Count;
        RenderBoard();var card=_board.Children.OfType<Border>().Last();
        Avalonia.Threading.Dispatcher.UIThread.Post(()=>card.BringIntoView(),Avalonia.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Lay out branches by depth and draw connections behind the cards.</summary>
    private void ArrangeBoard(List<Border> cards,List<(int From,int To,Control Row)> links)
    {
        int[] depth=Enumerable.Repeat(-1,cards.Count).ToArray();depth[0]=0;
        var queue=new Queue<int>();queue.Enqueue(0);
        while(queue.TryDequeue(out int from))
            foreach(var link in links.Where(x=>x.From==from&&depth[x.To]<0))
            {depth[link.To]=depth[from]+1;queue.Enqueue(link.To);}
        var heights=new double[cards.Count];
        for(int i=0;i<cards.Count;i++)
        {
            int column=Math.Max(0,depth[i]);var c=cards[i];c.Measure(new Size(398,double.PositiveInfinity));
            Canvas.SetLeft(c,32+column*500);Canvas.SetTop(c,30+heights[column]);heights[column]+=c.DesiredSize.Height+42;
        }
        _board.Width=500*(depth.Max()+1);_board.Height=heights.Max()+70;
        Avalonia.Threading.Dispatcher.UIThread.Post(()=>{
            if(!_board.Children.Contains(cards[0]))return;
            foreach(var (src,dst,row) in links)
            {
                var left=cards[src];var right=cards[dst];
                double x=Canvas.GetLeft(left)+398,y=row.TranslatePoint(new Point(0,row.Bounds.Height/2),_board)?.Y??Canvas.GetTop(left)+100;
                double u=Canvas.GetLeft(right),v=Canvas.GetTop(right)+26;
                var path=new Avalonia.Controls.Shapes.Polyline{Stroke=Brushes.MediumAquamarine,StrokeThickness=2,IsHitTestVisible=false};
                double mid=x+28+src%5*6;
                path.Points.Add(new Point(x,y));path.Points.Add(new Point(mid,y));
                if(u<x){path.Points.Add(new Point(mid,v-40));path.Points.Add(new Point(u-16,v-40));path.Points.Add(new Point(u-16,v));}
                else path.Points.Add(new Point(mid,v));
                path.Points.Add(new Point(u,v));path.Points.Add(new Point(u-7,v-5));path.Points.Add(new Point(u,v));path.Points.Add(new Point(u-7,v+5));
                _board.Children.Insert(0,path);
            }
        },Avalonia.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Use explicit user-selected files, independent of the graph and project save cycle.</summary>
    private async Task FileAsync(bool save)
    {
        try
        {
            if(save)
            {
                ProjectDialogueLibrary.ValidatePlan(_plan);
                var file=await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions{Title=Title??"",SuggestedFileName="dialogue.forge-dialogue.json"});
                if(file==null)return;
                byte[] data=JsonSerializer.SerializeToUtf8Bytes(_plan);
                await using var stream=await file.OpenWriteAsync();stream.SetLength(0);await stream.WriteAsync(data);
            }
            else
            {
                var files=await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{Title=Title??"",AllowMultiple=false});
                if(files.Count==0)return;
                await using var stream=await files[0].OpenReadAsync();
                var loaded=ProjectDialogueLibrary.ParseLegacy(await ProjectDialogueLibrary.ReadBoundedAsync(stream));
                _plan=loaded;_selectedAsset=null;_assetName="";RenderBoard();
            }
            _status.Text=EditorLocalization.Get("DialogueBoard")+" ✓";
        }
        catch(Exception ex){_status.Text=ex.Message;}
    }
}
