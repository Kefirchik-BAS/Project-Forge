using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Assign passive decoration and particle visuals to named saved weather states.</summary>
internal sealed class WeatherWindow:Window
{
    private sealed record StateRow(Border Card,TextBox Name,CheckBox[] Visuals,TextBlock Summary);
    internal WeatherWindow(ForgeSceneManifest scene,GraphDocument? source,ProjectSharedKeyReport report,Action<WeatherSettings> validate,WeatherEditShape? existing=null)
    {
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control control)=>new(){Spacing=3,Children={Text(title),control}};
        Title=existing is null?L("Погода и декорации","Weather and decorations"):L("Изменить погоду и декорации","Edit weather and decorations");Name="WeatherWindow";
        Width=940;Height=690;MinWidth=650;MinHeight=470;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var objects=existing is null?WeatherSettings.AvailableObjects(scene,source):WeatherSettings.AvailableObjects(scene,null).Where(e=>existing.Initial.Targets.Contains(e.Id)).ToArray();
        var key=new TextBox{Name="WeatherKey",Text="Environment.Weather",MaxLength=64};
        var count=new ComboBox{Name="WeatherCount",ItemsSource=Enumerable.Range(2,WeatherSettings.MaximumStates-1).ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var automatic=new CheckBox{Name="WeatherAutomatic",Content=L("Автоматическое изменение","Change automatically"),IsChecked=true};
        var random=new CheckBox{Name="WeatherRandom",Content=L("Случайный переход (без повтора)","Random change (no repeat)")};
        var seconds=new TextBox{Name="WeatherSeconds",Text="90",MaxLength=3};
        var cards=new StackPanel{Spacing=8};var rows=new List<StateRow>();
        var names=new[]{L("Ясно","Clear"),L("Дождь","Rain"),L("Туман","Fog"),L("Снег","Snow"),L("Гроза","Storm"),L("Облачно","Cloudy")};
        for(int i=0;i<WeatherSettings.MaximumStates;i++)
        {
            string suffix=i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var name=new TextBox{Name="WeatherName"+suffix,Text=names[i],MaxLength=40};
            var visualList=new StackPanel{Spacing=2};
            var checks=objects.Select(e=>new CheckBox{Name="WeatherVisual"+suffix+e.Id.ToString("N"),
                Content=e.Name+" · "+e.Id.ToString("N")[..8]}).ToArray();
            foreach(var check in checks)visualList.Children.Add(check);
            var summary=Text("");var inner=new StackPanel{Spacing=6,Children={Field(L("Название состояния","State name"),name),
                Text(L("Видимые эффекты и декорации","Visible effects and decorations")),
                new ScrollViewer{MaxHeight=145,Content=visualList},summary}};
            var card=StudioAssetCatalog.Surface(inner);cards.Children.Add(card);rows.Add(new(card,name,checks,summary));
        }
        var status=Text("");status.Name="WeatherStatus";
        var apply=new Button{Name="WeatherCreate",Content=existing is null?L("Создать черновик","Create draft"):L("Создать черновик изменений","Create edit draft")};apply.Classes.Add("primary");
        var cancel=new Button{Name="WeatherCancel",Content=L("Отмена","Cancel")};
        if(existing is not null)
        {
            key.Text=existing.Initial.StateKey;key.IsReadOnly=true;count.SelectedItem=existing.Initial.States.Length;count.IsEnabled=false;
            automatic.IsChecked=existing.Initial.CycleSeconds.HasValue;automatic.IsEnabled=false;random.IsChecked=existing.Initial.RandomOrder;random.IsEnabled=false;
            if(existing.Initial.CycleSeconds is int duration)seconds.Text=duration.ToString(System.Globalization.CultureInfo.InvariantCulture);
            for(int i=0;i<existing.Initial.States.Length;i++)
            {
                rows[i].Name.Text=existing.Initial.States[i].Name;
                for(int j=0;j<objects.Length;j++)rows[i].Visuals[j].IsChecked=existing.Initial.States[i].Visible.Contains(objects[j].Id);
            }
        }
        bool Valid(WeatherSettings values)=>existing is null?values.SourcesAvailable(scene,source,report):existing.Accepts(values)&&existing.SourcesAvailable(scene,report);
        WeatherSettings Settings()
        {
            int n=count.SelectedItem is int size?size:0;
            int? duration=automatic.IsChecked==true?(int.TryParse(seconds.Text,out int value)?value:-1):null;
            return new(key.Text?.Trim()??"",rows.Take(n).Select(r=>new WeatherState(r.Name.Text?.Trim()??"",
                objects.Where((o,index)=>r.Visuals[index].IsChecked==true).Select(o=>o.Id).ToArray())).ToArray(),duration,automatic.IsChecked==true&&random.IsChecked==true);
        }
        void Refresh()
        {
            var settings=Settings();seconds.IsEnabled=automatic.IsChecked==true;random.IsEnabled=existing is null&&automatic.IsChecked==true;
            for(int i=0;i<WeatherSettings.MaximumStates;i++)
            {
                rows[i].Card.IsVisible=i<settings.States.Length;
                rows[i].Summary.Text=L("Выбрано: ","Selected: ")+rows[i].Visuals.Count(c=>c.IsChecked==true);
            }
            apply.IsEnabled=Valid(settings);
            status.Text=apply.IsEnabled?L("Готово: видимость и подпись обновятся при смене состояния. Старые частицы постепенно исчезнут.","Ready: visuals and caption update on state changes. Existing particles fade naturally."):
                L("Нужны разные имена и наборы, 1–16 подходящих объектов в наборах, допустимый ключ и 1–600 секунд для автосмены.","Use distinct names and compositions, 1–16 eligible objects across sets, a valid key and 1–600 seconds for automatic cycling.");
        }
        key.TextChanged+=(_,_)=>Refresh();count.SelectionChanged+=(_,_)=>Refresh();automatic.IsCheckedChanged+=(_,_)=>Refresh();random.IsCheckedChanged+=(_,_)=>Refresh();seconds.TextChanged+=(_,_)=>Refresh();
        foreach(var r in rows){r.Name.TextChanged+=(_,_)=>Refresh();foreach(var c in r.Visuals)c.IsCheckedChanged+=(_,_)=>Refresh();}
        apply.Click+=(_,_)=>{try{var settings=Settings();if(!Valid(settings))return;validate(settings);Close(settings);}catch(Exception e){status.Text=e.Message;}};
        cancel.Click+=(_,_)=>Close(null);
        var settingsGrid=new Grid{ColumnDefinitions=new("2*,*"),ColumnSpacing=7};settingsGrid.Children.Add(Field(L("Общий ключ состояния","Shared state key"),key));
        var nField=Field(L("Число состояний","Number of states"),count);Grid.SetColumn(nField,1);settingsGrid.Children.Add(nField);
        var left=new StackPanel{Spacing=9,Children={Text(L("Выбирайте готовые эффекты и декоративные спрайты сцены. Например, дождь из частиц и мокрые декорации.",
            "Choose existing effects and scenery sprites, such as a rain emitter and wet scenery.")),settingsGrid,automatic,random,Field(L("Длительность состояния, с","State duration, s"),seconds),
            Text(L("Если автосмена выключена, состояния переключаются через существующий общий ключ: 0…число состояний − 1. При случайной автосмене выбирается любое другое состояние с равной вероятностью. Коллизии и игровые объекты не меняются.",
            "If cycling is off, change the existing shared key to 0…state count − 1. Random changes choose any other state with equal probability. Collisions and gameplay objects are unchanged.")),
            Text(L("Подходящие объекты: ","Eligible objects: ")+objects.Length),
            Text(existing is null?"":L("Сохранены ключ, количество состояний, режим и набор управляемых объектов. Каждый прежний объект должен присутствовать хотя бы в одном состоянии.","The key, state count, mode and controlled object set are preserved. Every existing target must remain in at least one state.")),
            Text(L("Нужны отдельные включённые декоративные спрайты или эмиттеры без физики, света, скриптов и родительских связей.","Use separate enabled decorative sprites or emitters with no physics, lights, scripts or hierarchy links."))}};
        var panels=new Grid{ColumnDefinitions=new("2*,3*"),ColumnSpacing=12};panels.Children.Add(new ScrollViewer{Content=left});
        var scroll=new ScrollViewer{Content=cards};Grid.SetColumn(scroll,1);panels.Children.Add(scroll);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        var layout=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto,Auto"),RowSpacing=8};layout.Children.Add(panels);
        Grid.SetRow(status,1);layout.Children.Add(status);Grid.SetRow(buttons,2);layout.Children.Add(buttons);Content=layout;Refresh();
    }
}
