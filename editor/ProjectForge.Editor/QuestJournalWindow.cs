using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Select actual quest references; rehearse display states without touching the game.</summary>
internal sealed class QuestJournalWindow:Window
{
    private sealed record KeyChoice(string? Key,string Label){public override string ToString()=>Label;}
    private sealed record Sample(int State,int Accepted,string Label){public override string ToString()=>Label;}
    internal QuestJournalWindow(QuestJournalEntry[] entries,string[] availableKeys,IReadOnlySet<HudQuestReference>? selected=null,string? existingKey=null,int maximum=6)
    {
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        Name="QuestJournalWindow";Title=L("Журнал заданий","Quest journal");Width=850;Height=620;MinWidth=650;MinHeight=450;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var choices=new[]{new KeyChoice(null,L("Только кнопка открытия","Open button only"))}.Concat(availableKeys.Concat(existingKey is string savedKey?new[]{savedKey}:Array.Empty<string>()).Where(GraphInputKeys.IsSupported).Distinct(StringComparer.Ordinal).Select(k=>new KeyChoice(k,k))).ToArray();
        int preferred=Array.FindIndex(choices,c=>c.Key==(selected is null?"J":existingKey));
        var toggle=new ComboBox{Name="QuestJournalToggle",ItemsSource=choices,SelectedIndex=preferred>=0?preferred:0,IsEnabled=selected is null,HorizontalAlignment=HorizontalAlignment.Stretch};
        var list=new StackPanel{Spacing=6};
        var checks=entries.Select((entry,i)=>{
            var title=Text(entry.Title);title.FontWeight=FontWeight.Bold;
            var info=Text(entry.SceneName+" · "+L("Целей: ","Objectives: ")+entry.Goals.Length+(entry.RequiresAcceptance?L(" · требуется принятие"," · requires acceptance"):L(" · активируется сразу"," · active immediately")));info.FontSize=12;info.Opacity=.8;
            var check=new CheckBox{Name="QuestJournalSelect"+i,Tag=entry,IsChecked=selected is null?i<maximum:selected.Contains(entry.Reference),Content=new StackPanel{Spacing=2,Children={title,info}},HorizontalAlignment=HorizontalAlignment.Stretch};
            list.Children.Add(StudioAssetCatalog.Surface(check));return (Entry:entry,Check:check);
        }).ToArray();
        var count=Text("");count.Name="QuestJournalCount";
        var previewEntry=new ComboBox{Name="QuestJournalPreviewEntry",HorizontalAlignment=HorizontalAlignment.Stretch};
        var previewState=new ComboBox{Name="QuestJournalPreviewState",HorizontalAlignment=HorizontalAlignment.Stretch};
        var preview=Text("");preview.Name="QuestJournalPreview";preview.FontWeight=FontWeight.Bold;
        var apply=new Button{Name="QuestJournalApply",Content=selected is null?L("Создать черновик","Create draft"):L("Изменить состав","Edit selection")};apply.Classes.Add("primary");
        var cancel=new Button{Content=L("Отмена","Cancel")};
        bool refreshing=false;
        QuestJournalEntry[] Selected()=>checks.Where(c=>c.Check.IsChecked==true).Select(c=>c.Entry).ToArray();
        void Preview()
        {
            if(previewEntry.SelectedItem is not QuestJournalEntry entry||previewState.SelectedItem is not Sample sample){preview.Text="";return;}
            var display=QuestJournalCatalog.Format(new ProjectForge.GameUI.HudText{Id=Guid.NewGuid(),Text="",Anchor=ProjectForge.GameUI.HudAnchor.Center,
                OffsetX=0,OffsetY=0,Width=740,Height=60,FontSize=17,Color="#FFFFFF"},entry);
            preview.Text=ProjectForge.GameUI.HudLayout.DisplayText(display,sample.State,sample.Accepted);
        }
        void LoadSamples()
        {
            if(previewEntry.SelectedItem is not QuestJournalEntry entry){previewState.ItemsSource=Array.Empty<Sample>();previewState.SelectedIndex=-1;Preview();return;}
            var samples=new List<Sample>();if(entry.RequiresAcceptance)samples.Add(new(0,0,L("Не принято","Not accepted")));
            for(int i=0;i<entry.Goals.Length;i++)samples.Add(new(i,1,L("Активно · цель ","Active · objective ")+(i+1)));
            samples.Add(new(entry.Goals.Length,1,L("Ждёт награды","Awaiting reward")));
            samples.Add(new(entry.Goals.Length+1,1,L("Выполнено","Completed")));
            samples.Add(new(-1,1,L("Неизвестный этап","Unknown stage")));
            previewState.ItemsSource=samples.ToArray();previewState.SelectedIndex=0;Preview();
        }
        void Refresh()
        {
            if(refreshing)return;refreshing=true;
            try
            {
                var chosen=Selected();var previous=previewEntry.SelectedItem as QuestJournalEntry;
                foreach(var c in checks)c.Check.IsEnabled=c.Check.IsChecked==true||chosen.Length<maximum;
                count.Text=L("Выбрано: ","Selected: ")+chosen.Length+" / "+maximum;
                apply.IsEnabled=chosen.Length>=1&&chosen.Length<=maximum&&toggle.SelectedItem is KeyChoice;
                previewEntry.ItemsSource=chosen;int index=Array.FindIndex(chosen,e=>e==previous);previewEntry.SelectedIndex=index>=0?index:chosen.Length>0?0:-1;LoadSamples();
            }
            finally{refreshing=false;}
        }
        foreach(var c in checks)c.Check.PropertyChanged+=(_,args)=>{if(args.Property==CheckBox.IsCheckedProperty)Refresh();};
        toggle.SelectionChanged+=(_,_)=>Refresh();previewEntry.SelectionChanged+=(_,_)=>{if(!refreshing)LoadSamples();};previewState.SelectionChanged+=(_,_)=>Preview();
        apply.Click+=(_,_)=>{var chosen=Selected();if(chosen.Length>=1&&chosen.Length<=maximum&&toggle.SelectedItem is KeyChoice key)Close(new QuestJournalChoice(chosen,key.Key));};cancel.Click+=(_,_)=>Close(null);
        var left=new StackPanel{Spacing=7,Children={Text(L("Задания проекта","Project quests")),list,Text(L("Клавиша открытия (необязательно)","Open shortcut (optional)")),toggle}};
        var example=new StackPanel{Spacing=6,Children={Text(L("Пример представления — состояние не записывается","Presentation sample — no state is written")),previewEntry,previewState,StudioAssetCatalog.Surface(preview),Text(L("Награду получают в исходном задании. В другой сцене журнал показывает последний сохранённый этап; задача обновится при выполнении её исходного графа. Журнал ничего не изменяет.","Claim rewards at the original quest. In another scene the journal shows the last committed stage; the source graph advances it when it runs. The journal changes nothing."))}};
        var grid=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};grid.Children.Add(new ScrollViewer{Content=left});var right=new ScrollViewer{Content=example};Grid.SetColumn(right,1);grid.Children.Add(right);
        var header=Text(selected is null?L("Выберите до шести настоящих заданий любых сцен. Ссылки сохраняются независимо от названий.","Choose up to six actual quests from any scene. References survive title edits."):
            L("Измените состав. Оставленные задания сохраняют свои ID; свободные строки используются повторно.","Edit selection. Retained quests keep their IDs; vacant rows are reused.")+
            (selected.Any(r=>!entries.Any(e=>e.Reference==r))?" "+L("Есть недоступные ссылки; они будут удалены из журнала при подтверждении.","Some references are unavailable; they will be removed from the journal on confirmation."):""));
        var footer=new StackPanel{Spacing=4,Children={count,new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}}}};
        var dock=new DockPanel{Margin=new Thickness(14),LastChildFill=true};DockPanel.SetDock(header,Dock.Top);dock.Children.Add(header);DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);dock.Children.Add(grid);Content=dock;Refresh();
    }
}
