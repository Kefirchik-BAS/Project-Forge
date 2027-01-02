using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Configure a persistent progression system and see exact level/point calculations before creating any graph.</summary>
internal sealed class ProgressionWindow:Window
{
    internal ProgressionWindow(ForgeSceneManifest scene,GraphDocument? source,ProjectSharedKeyReport report,Action<ProgressionSettings> validate,ProgressionEditShape? existing=null)
    {
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control control)=>new(){Spacing=3,Children={Text(title),control}};
        static TextBox Entry(string name,string text,int max=48)=>new(){Name=name,Text=text,MaxLength=max};
        static int Number(TextBox field)=>int.TryParse(field.Text,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out int n)?n:-1;
        Title=existing is null?L("Развитие игрока · опыт и характеристики","Player progression · XP and attributes"):L("Изменить развитие игрока","Edit player progression");Name="ProgressionWindow";
        Width=880;Height=690;MinWidth=650;MinHeight=470;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var xp=Entry("ProgressionXp","Progress.XP");
        var known=new ComboBox{Name="ProgressionKnownXp",ItemsSource=report.Rows.Where(r=>r.ItemName is null&&(r.InitialValue is null or >=0)&&CollectibleScriptSettings.IsCounterKey(r.Key)).Select(r=>r.Key).ToArray(),
            PlaceholderText=L("Выбрать существующий ключ опыта","Select an existing XP key"),HorizontalAlignment=HorizontalAlignment.Stretch};
        known.SelectionChanged+=(_,_)=>{if(known.SelectedItem is string key)xp.Text=key;};
        var level=Entry("ProgressionLevel","Progress.Level");var points=Entry("ProgressionPoints","Progress.Points");
        var threshold=Entry("ProgressionThreshold","100",7);var max=Entry("ProgressionMaximum","20",3);var perLevel=Entry("ProgressionPerLevel","1",2);
        var available=existing is null?QuestTurnInSettings.AvailableKeys(scene,source):new[]{existing.Settings.ToggleKey};
        var toggle=new ComboBox{Name="ProgressionToggle",ItemsSource=available,SelectedItem=available.Contains("P")?"P":available.FirstOrDefault(),
            HorizontalAlignment=HorizontalAlignment.Stretch};
        var defaultNames=new[]{L("Мастерство","Mastery"),L("Выносливость","Endurance"),L("Ловкость","Agility"),
            L("Внимание","Awareness"),L("Воля","Willpower"),L("Харизма","Charisma")};
        var defaultKeys=new[]{"Mastery","Endurance","Agility","Awareness","Willpower","Charisma"};
        var count=new ComboBox{Name="ProgressionAttributeCount",ItemsSource=Enumerable.Range(1,ProgressionSettings.MaximumAttributes).ToArray(),
            SelectedItem=2,HorizontalAlignment=HorizontalAlignment.Stretch};
        var names=defaultNames.Select((n,i)=>Entry("ProgressionName"+i,n,32)).ToArray();
        var keys=defaultKeys.Select((k,i)=>Entry("ProgressionAttribute"+i,"Progress."+k)).ToArray();
        var costs=Enumerable.Range(0,ProgressionSettings.MaximumAttributes).Select(i=>Entry("ProgressionCost"+i,"1",2)).ToArray();
        var caps=Enumerable.Range(0,ProgressionSettings.MaximumAttributes).Select(i=>Entry("ProgressionCap"+i,"10",2)).ToArray();
        var minimumLevels=Enumerable.Range(0,ProgressionSettings.MaximumAttributes).Select(i=>Entry("ProgressionMinLevel"+i,"0",3)).ToArray();
        var requiredRanks=Enumerable.Range(0,ProgressionSettings.MaximumAttributes).Select(i=>new ComboBox
            {Name="ProgressionRequiredRank"+i,HorizontalAlignment=HorizontalAlignment.Stretch,ItemsSource=new[]{L("Нет","None")},SelectedIndex=0}).ToArray();
        var rankThresholds=Enumerable.Range(0,ProgressionSettings.MaximumAttributes).Select(i=>Entry("ProgressionRankThreshold"+i,"1",2)).ToArray();
        var cards=new List<Control>();
        var status=Text("");status.Name="ProgressionStatus";var preview=Text("");preview.Name="ProgressionPreview";
        var apply=new Button{Name="ProgressionCreate",Content=existing is null?L("Создать черновик","Create draft"):L("Изменить черновик","Edit draft")};apply.Classes.Add("primary");
        var cancel=new Button{Name="ProgressionCancel",Content=L("Отмена","Cancel")};cancel.Click+=(_,_)=>Close(null);
        var left=new StackPanel{Spacing=8,Children={Text(L("Опыт накапливается в общем параметре. Уровень и свободные очки рассчитываются автоматически по нему и сохранённым рангам.",
            "XP accumulates in a shared value. Level and free points derive automatically from XP and saved ranks.")),
            Field(L("Опыт (общий ключ)","Experience (shared key)"),xp),known,Field(L("Опыт за уровень, 1–1 000 000","XP per level, 1–1,000,000"),threshold),
            Field(L("Максимальный уровень, 2–100","Maximum level, 2–100"),max),Field(L("Очки за уровень, 1–10","Points per level, 1–10"),perLevel),
            Field(L("Ключ уровня","Level key"),level),Field(L("Ключ свободных очков","Free points key"),points),Field(L("Клавиша меню","Menu key"),toggle)}};
        var right=new StackPanel{Spacing=8,Children={new TextBlock{Text=L("Настраиваемые характеристики","Configurable attributes"),FontWeight=FontWeight.Bold},
            Field(L("Число характеристик (1–6)","Number of attributes (1–6)"),count)}};
        for(int i=0;i<ProgressionSettings.MaximumAttributes;i++)
        {
            var pair=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=6};
            pair.Children.Add(Field(L("Стоимость, 1–50","Cost, 1–50"),costs[i]));
            var maximum=Field(L("Предел, 1–50","Cap, 1–50"),caps[i]);Grid.SetColumn(maximum,1);pair.Children.Add(maximum);
            var card=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={new TextBlock{Text=L("Характеристика ","Attribute ")+(i+1),FontWeight=FontWeight.SemiBold},
                Field(L("Название","Name"),names[i]),Field(L("Общий ключ ранга","Shared rank key"),keys[i]),pair,
                Field(L("Минимальный уровень (0 = без требования)","Minimum level (0 = none)"),minimumLevels[i]),
                Field(L("Требуемая предыдущая характеристика","Required earlier attribute"),requiredRanks[i]),
                Field(L("Минимальный ранг (если выбрана характеристика)","Minimum rank (if selected)"),rankThresholds[i])}});
            cards.Add(card);right.Children.Add(card);
        }
        right.Children.Add(StudioAssetCatalog.Surface(preview));right.Children.Add(Text(L("Ранги доступны как условия готовых действий и визуальной логики. Сами по себе они не заменяют здоровье, физику или экипировку.",
            "Ranks are shared conditions for ready actions and visual logic. They do not automatically replace health, physics or equipment.")));
        int Count()=>count.SelectedItem is int size?size:2;
        ProgressionSettings? Settings()
        {
            var s=new ProgressionSettings(xp.Text?.Trim()??"",level.Text?.Trim()??"",points.Text?.Trim()??"",Number(threshold),Number(max),
                Number(perLevel),toggle.SelectedItem as string??"",Enumerable.Range(0,Count()).Select(i=>new ProgressionAttribute(names[i].Text?.Trim()??"",
                    keys[i].Text?.Trim()??"",Number(costs[i]),Number(caps[i]),Number(minimumLevels[i]),
                    requiredRanks[i].SelectedIndex>0?keys[requiredRanks[i].SelectedIndex-1].Text?.Trim()??"":null,
                    requiredRanks[i].SelectedIndex>0?Number(rankThresholds[i]):0)).ToArray());
            return s.IsValid&&(existing is null?s.SourcesAvailable(scene,source,report):existing.Accepts(s)&&ProgressionEdit.SourcesAvailable(existing,report))?s:null;
        }
        bool refreshing=false;
        void Refresh()
        {
            if(refreshing)return;
            refreshing=true;
            try
            {
                for(int i=0;i<cards.Count;i++)
                {
                    cards[i].IsVisible=i<Count();
                    int prior=requiredRanks[i].SelectedIndex;
                    var choices=Enumerable.Range(0,i).Select(j=>(j+1)+". "+(names[j].Text?.Trim()??""))
                        .Prepend(L("Нет","None")).ToArray();
                    if(requiredRanks[i].ItemsSource is not string[] old||!old.SequenceEqual(choices))
                    {
                        requiredRanks[i].ItemsSource=choices;
                        requiredRanks[i].SelectedIndex=prior>=0&&prior<choices.Length?prior:0;
                    }
                    rankThresholds[i].IsEnabled=requiredRanks[i].SelectedIndex>0;
                }
                var s=Settings();apply.IsEnabled=s is not null&&(existing is null||!existing.Matches(s));
                if(s is null){preview.Text=L("Проверьте значения, неповторяющиеся ключи и требования: уровень не выше максимума, ранг не выше предела выбранной характеристики.",
                    "Check values, distinct keys and requirements: level must not exceed the maximum, and rank must not exceed the selected attribute cap.");status.Text=ProgressionAuthoring.Unavailable().Message;return;}
                int next=Math.Min(s.MaxLevel,2),maximum=(s.MaxLevel-1)*s.PointsPerLevel;
                preview.Text=L("Пример: ","Example: ")+s.XpPerLevel+" XP → "+L("уровень ","level ")+next+" · "+s.PointsPerLevel+" "+L("очк.","points")+
                    "\n"+L("Максимум очков до покупки улучшений: ","Total points before upgrades: ")+maximum+
                    "\n"+string.Join("\n",s.Attributes.Select(a=>a.Name+" · "+L("цена ","cost ")+a.Cost+" · "+L("предел ","cap ")+a.Maximum+
                        (a.HasPrerequisite?"\n  "+string.Join("; ",new[]{s.LevelRequirement(a),s.RankRequirement(a)}.OfType<string>()):"")))+
                    (s.Attributes.Any(a=>a.HasPrerequisite)?"\n"+L("* В игре: при недостаточном уровне или ранге выводится точная причина отказа.",
                        "* In game: an unmet level or rank shows the exact reason for refusal."):"");
                status.Text=existing is null?L("Каждое улучшение оплачивается один раз; после загрузки очки пересчитываются без повторной выдачи.",
                    "Each upgrade spends points once; reloading recalculates without duplicate awards."):L("Опыт и купленные ранги сохраняются. Новые цены, порог и уровень пересчитывают свободные очки; ранг выше нового предела блокирует улучшения без удаления ранга.",
                    "XP and purchased ranks are preserved. New costs, threshold and level recalculate free points; a saved rank above its new cap disables upgrades without deleting the rank.");
            }
            finally{refreshing=false;}
        }
        if(existing is {} shape)
        {
            var s=shape.Settings;
            xp.Text=s.ExperienceKey;level.Text=s.LevelKey;points.Text=s.PointsKey;threshold.Text=s.XpPerLevel.ToString();
            max.Text=s.MaxLevel.ToString();perLevel.Text=s.PointsPerLevel.ToString();toggle.SelectedItem=s.ToggleKey;count.SelectedItem=s.Attributes.Length;
            xp.IsReadOnly=level.IsReadOnly=points.IsReadOnly=true;known.IsEnabled=toggle.IsEnabled=count.IsEnabled=false;
            for(int i=0;i<s.Attributes.Length;i++)
            {
                var a=s.Attributes[i];names[i].Text=a.Name;keys[i].Text=a.Key;costs[i].Text=a.Cost.ToString();caps[i].Text=a.Maximum.ToString();
                minimumLevels[i].Text=a.MinimumLevel.ToString();minimumLevels[i].IsEnabled=a.MinimumLevel>0;
                names[i].IsReadOnly=keys[i].IsReadOnly=true;requiredRanks[i].IsEnabled=false;
                requiredRanks[i].ItemsSource=Enumerable.Range(0,i).Select(j=>(j+1)+". "+s.Attributes[j].Name).Prepend(L("Нет","None")).ToArray();
                requiredRanks[i].SelectedIndex=a.RequiredRankKey is null?0:Array.FindIndex(s.Attributes,p=>p.Key==a.RequiredRankKey)+1;
                rankThresholds[i].Text=a.RequiredRank.ToString();
            }
            left.Children.Insert(1,Text(L("Состав, названия, ключи и существующие условия остаются прежними. Изменяются только числа.",
                "Composition, names, keys and existing conditions remain fixed. Only numbers change.")));
        }
        foreach(var field in new[]{xp,level,points,threshold,max,perLevel}.Concat(names).Concat(keys).Concat(costs).Concat(caps).Concat(minimumLevels).Concat(rankThresholds))field.PropertyChanged+=(_,args)=>{if(args.Property==TextBox.TextProperty)Refresh();};
        foreach(var picker in requiredRanks)picker.SelectionChanged+=(_,_)=>Refresh();
        toggle.SelectionChanged+=(_,_)=>Refresh();count.SelectionChanged+=(_,_)=>Refresh();
        apply.Click+=(_,_)=>{try{if(Settings() is {} s&&(existing is null||!existing.Matches(s))){validate(s);Close(s);}}catch(Exception error){status.Text=error.Message;}};
        var grid=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};grid.Children.Add(new ScrollViewer{Content=left});
        var scroll=new ScrollViewer{Content=right};Grid.SetColumn(scroll,1);grid.Children.Add(scroll);
        var root=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto,Auto"),RowSpacing=8,Children={grid}};
        Grid.SetRow(status,1);root.Children.Add(status);var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetRow(buttons,2);root.Children.Add(buttons);Content=root;Refresh();
    }
}
