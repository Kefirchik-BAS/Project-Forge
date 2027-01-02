using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Create an ordered game objective chain from actual scene zones, item definitions and shared data.</summary>
internal sealed class ProjectQuestWindow:Window
{
    private sealed record Placement(int Id,string Label){public override string ToString()=>Label;}
    private sealed record KeyChoice(string Key,string Label,int? ExactValue=null){public override string ToString()=>Label;}
    private sealed record ItemChoice(ForgeItemDefinition Item){public override string ToString()=>Item.Name+" · "+Path.GetFileName(Item.Icon)+" · "+Item.Id.ToString("N")[..6];}
    private sealed record ZoneChoice(Guid Id,string Label){public override string ToString()=>Label;}
    private sealed record Row(Border Card,TextBox Title,ComboBox Kind,ComboBox Key,ComboBox Item,ComboBox Zone,ComboBox Defeat,ComboBox Compare,TextBox Count,StackPanel KeyPanel,StackPanel ItemPanel,StackPanel ZonePanel,StackPanel DefeatPanel,TextBlock Summary)
    {
        internal string? AutoTitle { get; set; }
    }
    internal ProjectQuestWindow(ForgeSceneManifest scene,GraphDocument? source,ProjectSharedKeyReport report,IReadOnlyList<ForgeItemDefinition> items,
        Action<ProjectQuestSettings> validate)
    {
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control control)=>new(){Spacing=3,Children={Text(title),control}};
        static ComboBox Pick(string name,object[] options,int index=0)=>new(){Name=name,ItemsSource=options,SelectedIndex=options.Length>index?index:-1,HorizontalAlignment=HorizontalAlignment.Stretch};
        static int Number(TextBox field)=>int.TryParse(field.Text,System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture,out int value)?value:int.MinValue;
        Title=L("Создать цепочку задания","Create quest chain");Name="ProjectQuestWindow";Width=1040;Height=740;MinWidth=740;MinHeight=520;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var rawKeys=report.Rows.Where(r=>!r.Key.StartsWith(ProjectQuestSettings.AcceptedPrefix,StringComparison.OrdinalIgnoreCase)&&CollectibleScriptSettings.IsCounterKey(r.Key))
            .OrderBy(r=>r.ItemName??r.Key,StringComparer.CurrentCultureIgnoreCase).Select(r=>new KeyChoice(r.Key,r.Caption)).ToArray();
        var answerKeys=ProjectQuestAuthoring.DialogueAnswers(scene,source,report).Select(r=>new KeyChoice(r.Key,r.Label,r.Value)).ToArray();
        var keys=answerKeys.Concat(rawKeys).ToArray();
        var defeatKeys=SceneSessionKeyCatalog.DestructionEvents(scene).Select(r=>new KeyChoice(r.Key,r.Caption??r.Key,1)).ToArray();
        var choices=items.OrderBy(i=>i.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(i=>i.Id).Select(x=>new ItemChoice(x)).ToArray();
        var used=source?.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit or GraphNodeTypes.SensorEnter or GraphNodeTypes.SensorExit)
            .Select(n=>SceneGraphDraft.ReadId(n,"entity_id")).OfType<Guid>().ToHashSet()??[];
        var triggers=ProjectService.GraphColliderTargets(scene).Triggers;
        var zones=scene.Entities.Where(e=>e.Enabled&&e.Id!=ScenePlayer.Read(scene).Id&&triggers.Contains(e.Id)&&!used.Contains(e.Id)&&e.PrefabInstance is null&&QuestTurnInSettings.CanAttach(scene,e,source))
            .OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).Select(e=>new ZoneChoice(e.Id,e.Name+" · "+e.Id.ToString("N")[..8])).ToArray();
        // Propose a fresh public key; the user may override, and the complete project census still validates it.
        string root="Quest.Progress",fresh=root;for(int i=2;report.Rows.Any(r=>r.Key==fresh);i++)fresh=root+i;
        var state=new TextBox{Name="QuestStateKey",Text=fresh,MaxLength=64};
        var titleInput=new TextBox{Name="QuestTitle",Text=L("Новое задание","New quest"),MaxLength=40};
        var placements=new[]{
            new Placement(0,L("Справа · сверху","Right · top")),new Placement(1,L("Справа · посередине","Right · middle")),
            new Placement(2,L("Справа · снизу","Right · bottom")),new Placement(3,L("Слева · сверху","Left · top")),
            new Placement(4,L("Слева · посередине","Left · middle")),new Placement(5,L("Слева · снизу","Left · bottom"))}
            .Where(p=>ProjectQuestAuthoring.PositionAvailable(scene,p.Id)).ToArray();
        var position=Pick("QuestHudPosition",placements,0);
        var count=Pick("QuestGoalCount",Enumerable.Range(1,ProjectQuestSettings.MaximumGoals).Cast<object>().ToArray(),1);var reward=Pick("QuestReward",new object[]{L("Без предмета","No item")}.Concat(choices).ToArray(),choices.Length);
        var rewardAmount=new TextBox{Name="QuestRewardAmount",Text="1",MaxLength=7};
        var extraRewards=new List<(ComboBox Item,TextBox Amount)>();
        var extraPanel=new StackPanel{Spacing=5};
        for(int i=1;i<ProjectQuestSettings.MaximumItemRewards;i++)
        {
            var choice=Pick("QuestExtraReward"+i,new object[]{L("Без предмета","No item")}.Concat(choices).ToArray());
            var quantity=new TextBox{Name="QuestExtraRewardAmount"+i,Text="1",MaxLength=7,IsEnabled=false};
            extraRewards.Add((choice,quantity));
            extraPanel.Children.Add(StudioAssetCatalog.Surface(new StackPanel{Spacing=4,Children={
                Field(L("Предмет награды ","Reward item ")+(i+1),choice),Field(L("Количество","Amount"),quantity)}}));
        }
        var extraExpander=new Expander{Name="QuestExtraRewards",Header=L("Дополнительные предметы награды (до 4 всего)","Additional reward items (up to 4 total)"),Content=extraPanel,IsExpanded=false};
        string? experienceKey=ProgressionAuthoring.ExperienceKey(scene,source);
        if(experienceKey is not null&&items.Any(i=>i.QuantityKey==experienceKey))experienceKey=null;
        var xpAmount=new TextBox{Name="QuestExperienceAmount",Text="0",MaxLength=7,IsEnabled=experienceKey is not null};
        var parameterKeys=report.Rows.Where(r=>r.ItemName is null&&r.Key!=experienceKey&&!r.Key.StartsWith(ProjectQuestSettings.AcceptedPrefix,StringComparison.OrdinalIgnoreCase)&&CollectibleScriptSettings.IsCounterKey(r.Key))
            .OrderBy(r=>r.Caption,StringComparer.CurrentCultureIgnoreCase).Select(r=>new KeyChoice(r.Key,r.Caption)).ToArray();
        var parameterReward=Pick("QuestParameterReward",new object[]{L("Без параметра","No parameter")}.Concat(parameterKeys).ToArray());
        var parameterAmount=new TextBox{Name="QuestParameterRewardAmount",Text="1",MaxLength=7,IsEnabled=false};
        var acceptanceKeys=report.Rows.Where(r=>r.ItemName is null&&!r.Key.StartsWith(ProjectQuestSettings.AcceptedPrefix,StringComparison.OrdinalIgnoreCase)&&CollectibleScriptSettings.IsCounterKey(r.Key))
            .OrderBy(r=>r.Caption,StringComparer.CurrentCultureIgnoreCase).Select(r=>new KeyChoice(r.Key,r.Caption)).ToArray();
        var acceptance=Pick("QuestAcceptanceKey",new object[]{L("Сразу при запуске","Immediately on start")}.Concat(answerKeys).Concat(acceptanceKeys).ToArray());
        var acceptedValue=new TextBox{Name="QuestAcceptanceValue",Text="1",MaxLength=11,IsEnabled=false};
        var cards=new StackPanel{Spacing=8};var rows=new List<Row>();
        var status=Text("");status.Name="QuestStatus";
        var apply=new Button{Name="QuestCreate",Content=L("Создать черновик","Create draft")};apply.Classes.Add("primary");
        var cancel=new Button{Name="QuestCancel",Content=L("Отмена","Cancel")};
        var preview=new StackPanel{Spacing=8};var rewardPreview=Text("");rewardPreview.Name="QuestRewardPreview";
        var acceptancePreview=Text("");acceptancePreview.Name="QuestAcceptancePreview";
        for(int i=0;i<ProjectQuestSettings.MaximumGoals;i++)
        {
            string suffix=i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var title=new TextBox{Name="QuestGoalTitle"+suffix,Text=L("Цель ","Objective ")+(i+1),MaxLength=80};
            var kind=Pick("QuestGoalKind"+suffix,[L("Результат действия или диалога","Action or dialogue result"),L("Иметь предметы","Own items"),L("Войти в зону","Enter zone"),L("Победить NPC / разрушить объект","Defeat NPC / destroy object")],keys.Length>0?0:choices.Length>0?1:zones.Length>0?2:3);
            var key=Pick("QuestGoalKey"+suffix,keys,Math.Min(i,Math.Max(0,keys.Length-1)));
            var item=Pick("QuestGoalItem"+suffix,choices,Math.Min(i,Math.Max(0,choices.Length-1)));
            var zone=Pick("QuestGoalZone"+suffix,zones,Math.Min(i,Math.Max(0,zones.Length-1)));
            var defeat=Pick("QuestGoalDefeat"+suffix,defeatKeys,Math.Min(i,Math.Max(0,defeatKeys.Length-1)));
            var compare=Pick("QuestGoalCompare"+suffix,[L("Не меньше","At least"),L("Равно","Equals")],0);
            var amount=new TextBox{Name="QuestGoalAmount"+suffix,Text="1",MaxLength=11};
            var keyPanel=Field(L("Ответ NPC или общий результат","NPC reply or shared result"),key);keyPanel.Children.Add(Field(L("Сравнение","Compare"),compare));
            var itemPanel=Field(L("Предмет из библиотеки","Item from library"),item);var zonePanel=Field(L("Свободная зона сцены","Unused scene zone"),zone);
            var defeatPanel=Field(L("NPC или разрушаемый объект этой сцены","NPC or breakable object in this scene"),defeat);
            defeatPanel.Children.Add(Text(defeatKeys.Length==0?L("Сначала настройте здоровье NPC или прочность объекта.","Configure NPC health or object durability first."):
                L("Засчитывается фактическое сохранённое поражение/разрушение, в том числе если оно произошло до активного этапа.","Actual saved defeat/destruction counts, including if it occurred before this objective became active.")));
            var amountPanel=Field(L("Значение / количество","Value / quantity"),amount);
            var detail=new StackPanel{Spacing=5,Children={keyPanel,itemPanel,zonePanel,defeatPanel,amountPanel}};
            kind.SelectionChanged+=(_,_)=>amountPanel.IsVisible=kind.SelectedIndex is 0 or 1;
            var card=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={new TextBlock{Text=L("Этап ","Stage ")+(i+1),FontWeight=FontWeight.Bold},Field(L("Название цели","Objective title"),title),Field(L("Когда выполнена","Complete when"),kind),detail}});
            var summary=Text("");summary.Name="QuestPreview"+suffix;preview.Children.Add(StudioAssetCatalog.Surface(summary));cards.Children.Add(card);
            rows.Add(new(card,title,kind,key,item,zone,defeat,compare,amount,keyPanel,itemPanel,zonePanel,defeatPanel,summary));amountPanel.IsVisible=kind.SelectedIndex is 0 or 1;
        }
        ProjectQuestSettings? Settings()
        {
            if(position.SelectedItem is not Placement placement||count.SelectedItem is not int n||reward.SelectedItem is null||reward.SelectedItem is ItemChoice&&Number(rewardAmount)<1)return null;
            var goals=new List<QuestGoal>();
            foreach(var r in rows.Take(n))
            {
                string title=r.Title.Text?.Trim()??"";int amount=Number(r.Count);
                if(r.Kind.SelectedIndex is 0 or 1&&amount==int.MinValue)return null;
                switch(r.Kind.SelectedIndex)
                {
                    case 0 when r.Key.SelectedItem is KeyChoice k:goals.Add(new(title,k.Key,k.ExactValue??amount,Exact:k.ExactValue.HasValue||r.Compare.SelectedIndex==1));break;
                    case 1 when r.Item.SelectedItem is ItemChoice item:goals.Add(new(title,item.Item.QuantityKey,amount,item.Item));break;
                    case 2 when r.Zone.SelectedItem is ZoneChoice zone:goals.Add(new(title,null,0,TriggerId:zone.Id));break;
                    case 3 when r.Defeat.SelectedItem is KeyChoice target:goals.Add(new(title,target.Key,1,Exact:true));break;
                    default:return null;
                }
            }
            int xp=Number(xpAmount);if(xp<0||xp>0&&experienceKey is null)return null;
            var additional=new List<QuestItemReward>();
            foreach(var row in extraRewards)
            {
                if(row.Item.SelectedItem is ItemChoice choice)
                {
                    if(Number(row.Amount)<1)return null;
                    additional.Add(new(choice.Item,Number(row.Amount)));
                }
            }
            var parameter=parameterReward.SelectedItem as KeyChoice;
            if(parameter is not null&&Number(parameterAmount)<1)return null;
            var accept=acceptance.SelectedItem as KeyChoice;
            int acceptValue=accept?.ExactValue??Number(acceptedValue);
            if(accept is not null&&(acceptValue==int.MinValue||acceptValue==0))return null;
            var questTitle=titleInput.Text?.Trim();
            var result=new ProjectQuestSettings(state.Text?.Trim()??"",goals.ToArray(),(reward.SelectedItem as ItemChoice)?.Item,reward.SelectedItem is ItemChoice?Number(rewardAmount):0,xp>0?experienceKey:null,xp,
                string.IsNullOrEmpty(questTitle)?null:questTitle,placement.Id,additional.ToArray(),parameter?.Key,parameter is null?0:Number(parameterAmount),accept?.Key,accept is null?0:acceptValue);
            return result.IsValid&&result.SourcesAvailable(scene,source,report,items)?result:null;
        }
        bool refreshing=false;
        void Refresh()
        {
            if(refreshing)return;refreshing=true;
            try
            {
            int n=count.SelectedItem is int size?size:2;
            for(int i=0;i<rows.Count;i++)
            {
                var r=rows[i];r.Card.IsVisible=i<n;preview.Children[i].IsVisible=i<n;r.KeyPanel.IsVisible=r.Kind.SelectedIndex==0;
                r.ItemPanel.IsVisible=r.Kind.SelectedIndex==1;r.ZonePanel.IsVisible=r.Kind.SelectedIndex==2;r.DefeatPanel.IsVisible=r.Kind.SelectedIndex==3;
                if(i>=n)continue;
                // Give a newly selected object a useful default title; never overwrite a custom title.
                string defaultTitle=L("Цель ","Objective ")+(i+1);
                if(r.Kind.SelectedIndex==3&&r.Defeat.SelectedItem is KeyChoice targetChoice&&
                    GraphNodeTypes.TryGetDestructionEventTarget(targetChoice.Key,out Guid targetId)&&
                    scene.Entities.SingleOrDefault(e=>e.Id==targetId) is {} targetEntity&&
                    (r.Title.Text==defaultTitle||r.Title.Text==r.AutoTitle||string.IsNullOrWhiteSpace(r.Title.Text)))
                {
                    string caption=(SceneNpcHealth2D.Read(targetEntity).HasValue?L("Победить: ","Defeat: "):L("Разрушить: ","Destroy: "))+targetEntity.Name;
                    r.AutoTitle=new string(caption.Where(ch=>!char.IsControl(ch)).Take(80).ToArray()).Trim();
                    if(r.Title.Text!=r.AutoTitle)r.Title.Text=r.AutoTitle;
                }
                else if(r.Kind.SelectedIndex!=3&&r.AutoTitle is not null&&r.Title.Text==r.AutoTitle)
                {r.AutoTitle=null;r.Title.Text=defaultTitle;}
                int? direct=r.Kind.SelectedIndex==0?(r.Key.SelectedItem as KeyChoice)?.ExactValue:null;
                if(direct is int result)
                {
                    r.Compare.SelectedIndex=1;r.Count.Text=result.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
                r.Compare.IsEnabled=!direct.HasValue&&r.Kind.SelectedIndex!=3;r.Count.IsEnabled=!direct.HasValue&&r.Kind.SelectedIndex!=3;
                string detail=r.Kind.SelectedIndex switch
                {
                    0=>r.Key.SelectedItem is KeyChoice k?k.ExactValue.HasValue?k.Label:k.Label+" "+(r.Compare.SelectedIndex==1?"=":"≥")+" "+r.Count.Text:L("Выберите результат","Choose result"),
                    1=>r.Item.SelectedItem is ItemChoice item?item.Item.Name+" × "+r.Count.Text:L("Выберите предмет","Choose item"),
                    2=>r.Zone.SelectedItem is ZoneChoice z?L("Войти в: ","Enter: ")+z.Label:L("Выберите зону","Choose zone"),
                    3=>r.Defeat.SelectedItem is KeyChoice target?target.Label:L("Выберите объект","Choose object"),
                    _=>""
                };
                r.Summary.Text=(i+1)+". "+r.Title.Text+"\n"+detail;
            }
            rewardAmount.IsEnabled=reward.SelectedItem is ItemChoice;
            if(acceptance.SelectedItem is KeyChoice {ExactValue:int replyValue})acceptedValue.Text=replyValue.ToString(System.Globalization.CultureInfo.InvariantCulture);
            acceptedValue.IsEnabled=acceptance.SelectedItem is KeyChoice {ExactValue:null};
            string itemReward=reward.SelectedItem is ItemChoice choice?choice.Item.Name+" × "+rewardAmount.Text:"";
            string xpReward=Number(xpAmount)>0?xpAmount.Text+" XP":"";
            foreach(var row in extraRewards)row.Amount.IsEnabled=row.Item.SelectedItem is ItemChoice;
            parameterAmount.IsEnabled=parameterReward.SelectedItem is KeyChoice;
            string parameterText=parameterReward.SelectedItem is KeyChoice parameter?parameter.Label+" + "+parameterAmount.Text:"";
            string[] rewards=new[]{itemReward}.Concat(extraRewards.Where(r=>r.Item.SelectedItem is ItemChoice)
                .Select(r=>((ItemChoice)r.Item.SelectedItem!).Item.Name+" × "+r.Amount.Text)).Append(xpReward).Append(parameterText).Where(x=>x.Length>0).ToArray();
            rewardPreview.Text=rewards.Length>0?L("Награда: ","Reward: ")+string.Join(" + ",rewards):L("Без награды · завершение автоматически","No reward · completes automatically");
            acceptancePreview.Text=acceptance.SelectedItem is KeyChoice accepted?
                L("Принять: ","Accept: ")+accepted.Label+(accepted.ExactValue.HasValue?"":" = "+acceptedValue.Text):L("Принять сразу при запуске","Accept immediately on start");
            var settings=Settings();apply.IsEnabled=settings is not null;
            status.Text=placements.Length==0?L("Все места заданий заняты. Переместите существующее задание в редакторе интерфейса.","All quest positions are occupied. Move an existing quest in the UI editor."):settings is not null?L("Готово. Цепочка выполняется по порядку, награда один раз.","Ready. Objectives advance in order, reward once."):
                L("Проверьте цели, неповторяющиеся зоны, отдельный ключ состояния и награду.","Review objectives, distinct zones, separate state key and reward.");
            }
            finally{refreshing=false;}
        }
        void Changed(object? sender,EventArgs args)=>Refresh();
        state.TextChanged+=Changed;count.SelectionChanged+=Changed;position.SelectionChanged+=Changed;titleInput.TextChanged+=Changed;reward.SelectionChanged+=Changed;rewardAmount.TextChanged+=Changed;xpAmount.TextChanged+=Changed;
        acceptance.SelectionChanged+=Changed;acceptedValue.TextChanged+=Changed;
        parameterReward.SelectionChanged+=Changed;parameterAmount.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Refresh();};
        foreach(var r in extraRewards){r.Item.SelectionChanged+=Changed;r.Amount.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Refresh();};}
        foreach(var r in rows){r.Title.TextChanged+=Changed;r.Kind.SelectionChanged+=Changed;r.Key.SelectionChanged+=Changed;r.Item.SelectionChanged+=Changed;r.Zone.SelectionChanged+=Changed;r.Defeat.SelectionChanged+=Changed;r.Compare.SelectionChanged+=Changed;r.Count.TextChanged+=Changed;}
        apply.Click+=(_,_)=>{try{var settings=Settings();if(settings is null)return;validate(settings);Close(settings);}catch(Exception e){status.Text=e.Message;}};
        cancel.Click+=(_,_)=>Close(null);
        var left=new StackPanel{Spacing=9,Children={Text(L("Цели выполняются последовательно. Выберите готовый результат диалога/действия, количество предметов, вход в зону или поражение/разрушение выбранного объекта; ничего вручную связывать в графе не нужно.","Objectives advance in order. Select an existing action/dialogue result, owned items, zone entry or defeat/destruction of a selected object; no manual graph wiring required.")),Field(L("Название задания","Quest name"),titleInput),
            new Expander{Name="QuestAcceptance",Header=L("Когда принять задание","When to accept quest"),IsExpanded=false,
                Content=new StackPanel{Spacing=5,Children={Field(L("Начало задания","Quest activation"),acceptance),Field(L("Значение результата (не 0)","Result value (nonzero)"),acceptedValue),
                    Text(L("Выберите готовый ответ NPC или общий параметр. Для однозначного ответа значение подставляется автоматически. Связь использует сохранённый результат; при изменении эффекта диалога проверьте условие задания. После принятия задание остаётся активным.","Choose an existing NPC reply or shared value. An unambiguous reply supplies its value automatically. The link uses the saved result; review the condition if you change the dialogue effect. Once accepted the quest stays active."))}}},
            Field(L("Число целей","Number of objectives"),count),cards}};
        var right=new StackPanel{Spacing=9,Children={new TextBlock{Text=L("Отображение и награда","Display and reward"),FontWeight=FontWeight.Bold},Field(L("Положение задания на экране","Quest HUD position"),position),
            Text(L("Занятые другими заданиями места исключены. Остальные элементы HUD можно переставить в редакторе интерфейса.","Positions occupied by other quests are excluded. Other HUD elements can be moved in the UI editor.")),Field(L("Предмет награды (необязательно)","Reward item (optional)"),reward),Field(L("Количество награды","Reward amount"),rewardAmount),extraExpander,
            Field(experienceKey is null?L("Опыт (сначала настройте развитие)","XP (configure progression first)"):L("Дополнительный опыт · ","Bonus XP · ")+experienceKey,xpAmount),
            Field(L("Деньги или другой параметр (необязательно)","Money or another parameter (optional)"),parameterReward),
            Field(L("Прибавить к параметру","Increase parameter by"),parameterAmount),rewardPreview,
            new Expander{Header=L("Дополнительно · ключ прогресса","Advanced · progression key"),Content=Field(L("Ключ сохранения прогресса","Saved progression key"),state),IsExpanded=false},
            new TextBlock{Text=L("План задания","Quest plan"),FontWeight=FontWeight.Bold},acceptancePreview,preview,
            Text(L("Предметы целей не расходуются. Предметы, опыт и деньги выдаются одновременно и однократно; если места хотя бы для одного нет, награду можно забрать позже. Вход в зону засчитывается только на соответствующем этапе. Контрольная точка сохраняет прогресс.","Objective items are not spent. Items, XP and money are granted together once; if any item has no room, claim the reward later. The checkpoint preserves the quest state."))}};
        var content=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};content.Children.Add(new ScrollViewer{Content=left});var rightScroll=new ScrollViewer{Content=right};Grid.SetColumn(rightScroll,1);content.Children.Add(rightScroll);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        var layout=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto,Auto"),RowSpacing=8};layout.Children.Add(content);Grid.SetRow(status,1);layout.Children.Add(status);Grid.SetRow(buttons,2);layout.Children.Add(buttons);Content=layout;
        Refresh();
    }
}
