using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ProjectForge.VisualLogic;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Portable editable source. One-based destinations allow convergence and repeat visits, zero ends the conversation.</summary>
internal sealed class DialoguePlan
{
    public string Key {get;set;}="E";
    public string ReplyKeys {get;set;}="123456789";
    public string Condition {get;set;}="";
    public int Required {get;set;}=1;
    public List<Page> Pages {get;set;}=[new()];
    internal sealed class Page
    {
        public string Speaker {get;set;}="";
        public string Line {get;set;}="";
        public List<Answer> Answers {get;set;}=[new()];
        public string Caption(string keys)=>(Speaker.Length>0?Speaker+" · ":"")+Line+"\n"+
            string.Join("\n",Answers.Select((a,i)=>keys[i]+". "+a.Text));
    }
    internal sealed class Answer
    {
        public string Text {get;set;}="→";
        public int Next {get;set;}
        public List<Effect> Actions {get;set;}=[];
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
        if(Pages.Count is <1 or >24 || ReplyKeys.Length>9 || Key.Length>8 || Condition.Length>48 ||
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
                   a.Actions.Any(e=>e.Key.Length>48||!draft&&!GraphSessionState.IsValidKey(e.Key)||e.Operation is not ("add" or "set" or "subtract")))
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
    private string _assetName="";
    private ProjectDialogueLibrary.Entry? _selectedAsset;
    private sealed record SaveChoice(string Name,bool Update);
    private bool _libraryBusy;
    private readonly Canvas _board=new();
    private readonly TextBlock _status=new(){TextWrapping=TextWrapping.Wrap};
    private readonly WrapPanel _bar=new(){Orientation=Orientation.Horizontal};
    private readonly ScrollViewer _scroll=new(){HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto};
    private static string L(string ru,string en)=>EditorLocalization.Get("DialogueBoard")=="Dialogues…"?en:ru;

    /// <summary>Keep editing and file operations separate from graph insertion.</summary>
    internal DialogueBoardWindow(Action<DialoguePlan>? apply, DialoguePlan? source=null, ForgeProjectManifest? project=null, bool objectInteraction=false, IReadOnlyList<string>? sharedKeys=null,ObjectDialogueEditShape? existing=null)
    {
        _apply=apply;_project=project;_objectInteraction=objectInteraction;_existing=existing;
        _sharedKeys=(sharedKeys??Array.Empty<string>()).Where(GraphSessionState.IsValidKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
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
        ToolTip.SetTip(box,hint);box.TextChanged+=(_,_)=>edit(box.Text??"");return box;
    }
    private static NumericUpDown Number(int value,Action<int> change)
    {
        var input=new NumericUpDown{Minimum=int.MinValue,Maximum=int.MaxValue,Value=value,Width=110,FormatString="0"};
        input.ValueChanged+=(_,_)=>{if(input.Value is decimal v)change((int)v);};return input;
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
            _bar.Children.Add(_objectInteraction?SharedKeyField(_plan.Condition,_existing is null,165,v=>_plan.Condition=v):Field(_plan.Condition,L("Если ключ сессии","If session key"),165,48,v=>_plan.Condition=v.Trim()));
            _bar.Children.Add(new TextBlock{Text="=",VerticalAlignment=VerticalAlignment.Center});
            _bar.Children.Add(Number(_plan.Required,v=>_plan.Required=v));
        }
        else _bar.Children.Add(new TextBlock{Text=L("Без условия начала","No start condition"),VerticalAlignment=VerticalAlignment.Center});
        if(_existing is null)_bar.Children.Add(Cmd(L("+ Реплика","+ Line"),()=>Append(null)));
        _bar.Children.Add(Cmd(L("Проверить","Preview"),async()=>await PreviewAsync()));
        if(_apply!=null)
        {
            var insert=Cmd(_existing is not null?L("Изменить черновик","Update draft"):_objectInteraction?L("Создать черновик","Create draft"):L("Добавить в граф","Insert into graph"),()=>{var plan=CheckedPlan();_apply(plan);Close(plan);});
            insert.Name="DialogueBoardApply";insert.Classes.Add("primary");_bar.Children.Add(insert);
        }
        foreach(var control in _bar.Children)control.Margin=new Thickness(0,0,6,5);
        var links=new List<(int From,int To,Control Row)>();
        var cards=new List<Border>();
        foreach(var p in _plan.Pages)
        {
            int index=cards.Count;
            var body=new StackPanel{Spacing=5};
            var header=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};
            header.Children.Add(new TextBlock{Text="◆ "+(index+1),Foreground=Brushes.Gold,VerticalAlignment=VerticalAlignment.Center});
            header.Children.Add(Field(p.Speaker,L("Кто говорит","Speaker"),245,64,s=>p.Speaker=s));
            if(index>0&&_existing is null)header.Children.Add(Cmd("×",()=>{
                if(_plan.Pages.SelectMany(x=>x.Answers).Any(a=>a.Next==index+1))
                {_status.Text=L("Сначала перенаправьте входящие ответы.","Redirect incoming answers first.");return;}
                _plan.Pages.RemoveAt(index);foreach(var a in _plan.Pages.SelectMany(x=>x.Answers))if(a.Next>index+1)a.Next--;RenderBoard();
            }));
            body.Children.Add(header);
            var line=Field(p.Line,L("Реплика","Line"),352,300,s=>p.Line=s);
            line.Name="DialogueLine"+index;line.AcceptsReturn=true;line.TextWrapping=TextWrapping.Wrap;line.Height=76;body.Children.Add(line);
            foreach(var a in p.Answers)
            {
                var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4};
                row.Children.Add(new TextBlock{Text=(p.Answers.IndexOf(a)+1)+".",Foreground=Brushes.MediumAquamarine,VerticalAlignment=VerticalAlignment.Center});
                row.Children.Add(Field(a.Text,L("Ответ","Reply"),158,120,s=>a.Text=s));
                bool canEnd=_existing is null||_existing.Close.HasValue;
                int offset=canEnd?0:1;
                var destinations=(canEnd?new[]{L("Конец","End")}:Array.Empty<string>()).Concat(_plan.Pages.Select((_,i)=>"→ "+(i+1))).ToArray();
                int answerIndex=p.Answers.IndexOf(a);
                bool protectedAnswer=_existing?.ProtectedShopEffects?.Any(e=>e.Page==index&&e.Answer==answerIndex)==true;
                var target=new ComboBox{Width=92,ItemsSource=destinations,SelectedIndex=a.Next-offset,IsEnabled=!protectedAnswer};
                ToolTip.SetTip(target,protectedAnswer?L("Конец диалога открывает магазин; переход защищён.","The dialogue ending opens the shop; its destination is protected."):
                    L("Куда перейти после ответа","Destination after this reply"));
                target.SelectionChanged+=(_,_)=>{if(target.SelectedIndex>=0&&a.Next!=target.SelectedIndex+offset){a.Next=target.SelectedIndex+offset;RenderBoard();}};
                row.Children.Add(target);
                if(_existing is null)
                {
                    var add=Cmd("+ ↗",()=>Append(a));ToolTip.SetTip(add,L("Новая связанная реплика","New linked line"));row.Children.Add(add);
                    if(p.Answers.Count>1)row.Children.Add(Cmd("×",()=>{p.Answers.Remove(a);RenderBoard();}));
                }
                body.Children.Add(row);if(a.Next>0)links.Add((index,a.Next-1,row));
                foreach(var effect in a.Actions)
                {
                    int effectIndex=a.Actions.IndexOf(effect);
                    bool protectedEffect=_existing?.ProtectedShopEffects?.Any(e=>e.Page==index&&e.Answer==answerIndex&&e.Effect==effectIndex)==true;
                    if(protectedEffect)body.Children.Add(new TextBlock{Text=L("🔒 Сигнал магазина: ","🔒 Shop signal: ")+effect.Key,
                        TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold});
                    var action=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4,IsEnabled=!protectedEffect};
                    action.Children.Add(_objectInteraction?SharedKeyField(effect.Key,false,133,v=>effect.Key=v):Field(effect.Key,L("Ключ сессии","Session key"),133,48,v=>effect.Key=v.Trim()));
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

    private Control SharedKeyField(string current,bool optional,int width,Action<string> edit)
    {
        var values=new[]{""}.Concat(_sharedKeys).Concat(current.Length>0&&!_sharedKeys.Contains(current,StringComparer.Ordinal)?new[]{current}:Array.Empty<string>()).ToArray();
        var items=(_project is {} p?ProjectItems.List(p):[]).ToDictionary(i=>i.QuantityKey,i=>i.Name,StringComparer.Ordinal);
        string[] labels=values.Select(v=>v.Length==0?(optional?L("Всегда","Always"):L("Выберите параметр","Choose a value")):_sharedKeys.Contains(v,StringComparer.Ordinal)?
            (items.TryGetValue(v,out var name)?name+" · "+v:v):v+" · "+L("нет в проекте","missing in project")).ToArray();
        var select=new ComboBox{Width=width,ItemsSource=labels,SelectedIndex=Array.IndexOf(values,current)};
        select.SelectionChanged+=(_,_)=>{if(select.SelectedIndex>=0)edit(values[select.SelectedIndex]);};
        ToolTip.SetTip(select,L("Параметр проекта","Project value"));return select;
    }
    private DialoguePlan CheckedPlan()
    {
        var copy=ProjectDialogueLibrary.Copy(_plan);
        if(_objectInteraction)
        {
            copy.Key="E";copy.ReplyKeys="123456789";
            if(copy.Condition.Length>0&&!_sharedKeys.Contains(copy.Condition,StringComparer.Ordinal)||copy.Pages.SelectMany(p=>p.Answers).SelectMany(a=>a.Actions).Any(e=>!_sharedKeys.Contains(e.Key,StringComparer.Ordinal)))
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
    private async Task PreviewAsync()
    {
        try
        {
            var plan=CheckedPlan();
            var dialog=new Window{Title=Title,Width=500,Height=440,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var panel=new StackPanel{Spacing=10,Margin=new Thickness(18)};
            dialog.Content=new ScrollViewer{Content=panel};
            var state=new Dictionary<string,int>();
            if(plan.Condition.Length!=0)state[plan.Condition]=plan.Required;
            void ShowPage(int id)
            {
                panel.Children.Clear();
                if(id>0)
                {
                    var p=plan.Pages[id-1];
                    panel.Children.Add(new TextBlock{Text=p.Speaker,Foreground=Brushes.Gold});
                    panel.Children.Add(new TextBlock{Text=p.Line,TextWrapping=TextWrapping.Wrap});
                    foreach(var answer in p.Answers)
                        panel.Children.Add(Cmd(answer.Text,()=>{
                            var copy=new Dictionary<string,int>(state);
                            foreach(var effect in answer.Actions)
                            {
                                int v=copy.GetValueOrDefault(effect.Key);
                                copy[effect.Key]=effect.Operation switch{"set"=>effect.Amount,"add"=>checked(v+effect.Amount),_=>checked(v-effect.Amount)};
                            }
                            state=copy;ShowPage(answer.Next);
                        }));
                }
                else panel.Children.Add(Cmd(L("Сначала","Restart"),()=>{state.Clear();if(plan.Condition.Length!=0)state[plan.Condition]=plan.Required;ShowPage(1);}));
                panel.Children.Add(new TextBlock{Text=L("Пробные значения · остальные равны нулю","Preview values · others start at zero"),Opacity=0.7});
                foreach(var pair in state)panel.Children.Add(new TextBlock{Text=pair.Key+" = "+pair.Value});
            }
            ShowPage(1);await dialog.ShowDialog(this);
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
