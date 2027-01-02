using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Configure a persistent progression system and see exact level/point calculations before creating any graph.</summary>
internal sealed class ProgressionWindow:Window
{
    internal ProgressionWindow(ForgeSceneManifest scene,GraphDocument? source,ProjectSharedKeyReport report,Action<ProgressionSettings> validate)
    {
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control control)=>new(){Spacing=3,Children={Text(title),control}};
        static TextBox Entry(string name,string text,int max=48)=>new(){Name=name,Text=text,MaxLength=max};
        static int Number(TextBox field)=>int.TryParse(field.Text,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out int n)?n:-1;
        Title=L("Развитие игрока · опыт и характеристики","Player progression · XP and attributes");Name="ProgressionWindow";
        Width=880;Height=690;MinWidth=650;MinHeight=470;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var xp=Entry("ProgressionXp","Progress.XP");
        var known=new ComboBox{Name="ProgressionKnownXp",ItemsSource=report.Rows.Where(r=>r.InitialValue is null or >=0).Select(r=>r.Key).ToArray(),
            PlaceholderText=L("Выбрать существующий ключ опыта","Select an existing XP key"),HorizontalAlignment=HorizontalAlignment.Stretch};
        known.SelectionChanged+=(_,_)=>{if(known.SelectedItem is string key)xp.Text=key;};
        var level=Entry("ProgressionLevel","Progress.Level");var points=Entry("ProgressionPoints","Progress.Points");
        var threshold=Entry("ProgressionThreshold","100",7);var max=Entry("ProgressionMaximum","20",3);var perLevel=Entry("ProgressionPerLevel","1",2);
        var available=QuestTurnInSettings.AvailableKeys(scene,source);
        var toggle=new ComboBox{Name="ProgressionToggle",ItemsSource=available,SelectedItem=available.Contains("P")?"P":available.FirstOrDefault(),
            HorizontalAlignment=HorizontalAlignment.Stretch};
        var names=new[]{Entry("ProgressionName0",L("Мастерство","Mastery"),32),Entry("ProgressionName1",L("Выносливость","Endurance"),32)};
        var keys=new[]{Entry("ProgressionAttribute0","Progress.Mastery"),Entry("ProgressionAttribute1","Progress.Endurance")};
        var costs=new[]{Entry("ProgressionCost0","1",2),Entry("ProgressionCost1","1",2)};
        var caps=new[]{Entry("ProgressionCap0","10",2),Entry("ProgressionCap1","10",2)};
        var status=Text("");status.Name="ProgressionStatus";var preview=Text("");preview.Name="ProgressionPreview";
        var apply=new Button{Name="ProgressionCreate",Content=L("Создать черновик","Create draft")};apply.Classes.Add("primary");
        var cancel=new Button{Name="ProgressionCancel",Content=L("Отмена","Cancel")};cancel.Click+=(_,_)=>Close(null);
        var left=new StackPanel{Spacing=8,Children={Text(L("Опыт накапливается в общем параметре. Уровень и свободные очки рассчитываются автоматически по нему и сохранённым рангам.",
            "XP accumulates in a shared value. Level and free points derive automatically from XP and saved ranks.")),
            Field(L("Опыт (общий ключ)","Experience (shared key)"),xp),known,Field(L("Опыт за уровень, 1–1 000 000","XP per level, 1–1,000,000"),threshold),
            Field(L("Максимальный уровень, 2–100","Maximum level, 2–100"),max),Field(L("Очки за уровень, 1–10","Points per level, 1–10"),perLevel),
            Field(L("Ключ уровня","Level key"),level),Field(L("Ключ свободных очков","Free points key"),points),Field(L("Клавиша меню","Menu key"),toggle)}};
        var right=new StackPanel{Spacing=8,Children={new TextBlock{Text=L("Две настраиваемые характеристики","Two configurable attributes"),FontWeight=FontWeight.Bold}}};
        for(int i=0;i<2;i++)
            right.Children.Add(StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
                Field(L("Название","Name"),names[i]),Field(L("Общий ключ ранга","Shared rank key"),keys[i]),
                Field(L("Стоимость улучшения, 1–50","Upgrade cost, 1–50"),costs[i]),Field(L("Предел ранга, 1–50","Rank cap, 1–50"),caps[i])}}));
        right.Children.Add(StudioAssetCatalog.Surface(preview));right.Children.Add(Text(L("Ранги доступны как условия готовых действий и визуальной логики. Сами по себе они не заменяют здоровье, физику или экипировку.",
            "Ranks are shared conditions for ready actions and visual logic. They do not automatically replace health, physics or equipment.")));
        ProgressionSettings? Settings()
        {
            var s=new ProgressionSettings(xp.Text?.Trim()??"",level.Text?.Trim()??"",points.Text?.Trim()??"",Number(threshold),Number(max),
                Number(perLevel),toggle.SelectedItem as string??"",Enumerable.Range(0,2).Select(i=>new ProgressionAttribute(names[i].Text?.Trim()??"",
                    keys[i].Text?.Trim()??"",Number(costs[i]),Number(caps[i]))).ToArray());
            return s.IsValid&&s.SourcesAvailable(scene,source,report)?s:null;
        }
        void Refresh()
        {
            var s=Settings();apply.IsEnabled=s is not null;
            if(s is null){preview.Text=L("Проверьте значения и неповторяющиеся ключи.","Check values and distinct keys.");status.Text=ProgressionAuthoring.Unavailable().Message;return;}
            int next=Math.Min(s.MaxLevel,2),maximum=(s.MaxLevel-1)*s.PointsPerLevel;
            preview.Text=L("Пример: ","Example: ")+s.XpPerLevel+" XP → "+L("уровень ","level ")+next+" · "+s.PointsPerLevel+" "+L("очк.","points")+
                "\n"+L("Максимум очков до покупки улучшений: ","Total points before upgrades: ")+maximum;
            status.Text=L("Каждое улучшение оплачивается один раз; после загрузки очки пересчитываются без повторной выдачи.",
                "Each upgrade spends points once; reloading recalculates without duplicate awards.");
        }
        foreach(var field in new[]{xp,level,points,threshold,max,perLevel}.Concat(names).Concat(keys).Concat(costs).Concat(caps))field.TextChanged+=(_,_)=>Refresh();
        toggle.SelectionChanged+=(_,_)=>Refresh();
        apply.Click+=(_,_)=>{try{if(Settings() is {} s){validate(s);Close(s);}}catch(Exception error){status.Text=error.Message;}};
        var grid=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};grid.Children.Add(new ScrollViewer{Content=left});
        var scroll=new ScrollViewer{Content=right};Grid.SetColumn(scroll,1);grid.Children.Add(scroll);
        var root=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto,Auto"),RowSpacing=8,Children={grid}};
        Grid.SetRow(status,1);root.Children.Add(status);var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetRow(buttons,2);root.Children.Add(buttons);Content=root;Refresh();
    }
}
