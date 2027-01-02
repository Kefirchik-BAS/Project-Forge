using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Adjust an existing quest without touching graph wiring or resetting its persistent progress.</summary>
internal sealed class ProjectQuestEditWindow:Window
{
    internal ProjectQuestEditWindow(ProjectQuestEditShape shape,Action<QuestEditValues> validate)
    {
        static string L(string ru,string en)=>ProjectQuestAuthoring.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string label,Control input)=>new(){Spacing=4,Children={Text(label),input}};
        Name="ProjectQuestEditWindow";Title=L("Настройка задания","Edit quest");Width=820;Height=690;MinWidth=510;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var title=new TextBox{Name="QuestEditTitle",Text=shape.Title,MaxLength=40};
        var captions=new List<TextBox>();var amounts=new List<NumericUpDown>();var rewards=new List<NumericUpDown>();
        var status=Text("");status.Name="QuestEditStatus";
        var apply=new Button{Name="QuestEditApply",Content=L("Создать черновик изменений","Create edit draft")};apply.Classes.Add("primary");
        var cancel=new Button{Name="QuestEditCancel",Content=L("Отмена","Cancel")};cancel.Click+=(_,_)=>Close(null);
        var body=new StackPanel{Spacing=10,Children={
            Text(L("Сохранённые этапы, условия, зоны, предметы и ссылки останутся на месте. Можно изменить название, текст целей, пороги и величины существующих наград. Это не сбрасывает сохранённый прогресс.","Saved stages, conditions, zones, items and references remain in place. Edit the title, objective text, thresholds and existing reward amounts without resetting progress.")),
            Text(L("Ключ задания: ","Quest key: ")+shape.State),Field(L("Название задания","Quest title"),title)}};
        for(int i=0;i<shape.Goals.Length;i++)
        {
            var g=shape.Goals[i];var caption=new TextBox{Name="QuestEditGoalText"+i,Text=g.Text,MaxLength=280};captions.Add(caption);
            var amount=new NumericUpDown{Name="QuestEditGoalAmount"+i,Minimum=g.Minimum,Maximum=g.Maximum,Value=g.Amount,FormatString="0",IsEnabled=g.Condition.HasValue&&g.FixedTargetLabel is null};amounts.Add(amount);
            var panel=new StackPanel{Spacing=6,Children={new TextBlock{Text=L("Цель ","Objective ")+(i+1),FontWeight=FontWeight.Bold},
                Field(L("Текст на экране","Displayed text"),caption),
                Text(g.FixedTargetLabel??(g.Condition is null?L("Вход в существующую зону","Enter existing zone"):g.Key+(g.Operation=="eq"?" = ":" ≥ ")+g.Amount))}};
            if(g.Condition.HasValue&&g.FixedTargetLabel is null)panel.Children.Add(Field(L("Новое требуемое значение","New required value"),amount));
            body.Children.Add(StudioAssetCatalog.Surface(panel));
        }
        foreach(var (r,i) in shape.Rewards.Select((r,i)=>(r,i)))
        {
            var amount=new NumericUpDown{Name="QuestEditReward"+i,Minimum=1,Maximum=Math.Min(1_000_000,r.Capacity),Value=r.Amount,FormatString="0"};rewards.Add(amount);
            body.Children.Add(StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={Text(r.Name+" · "+r.Key),
                Field(L("Количество награды","Reward amount"),amount)}}));
        }
        if(rewards.Count==0)body.Children.Add(Text(L("Задание без награды.","Quest has no reward.")));
        QuestEditValues? Read()
        {
            if(amounts.Concat(rewards).Any(n=>n.Value is not decimal d||decimal.Truncate(d)!=d))return null;
            var v=new QuestEditValues((title.Text??"").Trim(),captions.Select(c=>(c.Text??"").Trim()).ToArray(),
                amounts.Select(n=>(int)n.Value!.Value).ToArray(),rewards.Select(n=>(int)n.Value!.Value).ToArray());
            return shape.Accepts(v)?v:null;
        }
        void Refresh(){apply.IsEnabled=Read() is not null;status.Text=apply.IsEnabled?
            L("Обновлённые пороги наград проверяются до выдачи.","Updated reward limits are checked before granting."):
            L("Проверьте текст целей и значения.","Check objective text and values.");}
        title.TextChanged+=(_,_)=>Refresh();
        foreach(var c in captions)c.TextChanged+=(_,_)=>Refresh();
        foreach(var n in amounts.Concat(rewards))n.ValueChanged+=(_,_)=>Refresh();
        apply.Click+=(_,_)=>{try{if(Read() is {} v){validate(v);Close(v);}}catch(Exception error){status.Text=error.Message;}};
        var grid=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto,Auto"),RowSpacing=8,Children={new ScrollViewer{Content=body}}};
        Grid.SetRow(status,1);grid.Children.Add(status);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetRow(buttons,2);grid.Children.Add(buttons);Content=grid;Refresh();
    }
}
