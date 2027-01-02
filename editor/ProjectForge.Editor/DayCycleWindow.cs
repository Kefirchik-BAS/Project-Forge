using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Four independently timed phases with exact lighting percentages and an editable saved phase key.</summary>
internal sealed class DayCycleWindow : Window
{
    private sealed record PhaseRow(TextBox Ambient,TextBox Seconds,TextBox Light,Border Sample,TextBlock Summary);
    internal DayCycleWindow(ForgeSceneManifest scene,GraphDocument? source,ProjectSharedKeyReport report,Action<DayCycleSettings> validate,DayCycleEditShape? existing=null)
    {
        static string L(string ru,string en)=>DayCycleAuthoring.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control control)=>new(){Spacing=3,Children={Text(title),control}};
        static int Number(TextBox field)=>int.TryParse(field.Text,System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,out int value)?value:-1;
        Title=existing is null?L("Цикл суток · освещение сцены","Day cycle · scene lighting"):L("Изменить цикл суток","Edit day cycle");Name="DayCycleWindow";
        Width=980;Height=690;MinWidth=760;MinHeight=475;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var key=new TextBox{Name="DayCycleKey",Text=existing?.Initial.PhaseKey??"Environment.DayPhase",MaxLength=64,IsEnabled=existing is null};
        var persistSeconds=new CheckBox{Name="DayCyclePersistSeconds",Content=L("Сохранять оставшиеся секунды фазы","Persist remaining phase seconds"),IsChecked=existing?.Initial.RemainingKey is not null,IsEnabled=existing is null};
        var remainingKey=new TextBox{Name="DayCycleRemainingKey",Text=existing?.Initial.RemainingKey??"Environment.DaySeconds",MaxLength=48,IsEnabled=false};
        var rows=new List<PhaseRow>();var cards=new StackPanel{Spacing=8};
        var defaults=existing?.Initial.Phases??new[]{new DayCyclePhase(65,30,50),new DayCyclePhase(100,120,0),new DayCyclePhase(48,30,75),new DayCyclePhase(18,90,100)};
        var lights=ProjectService.GraphLights(scene).ToHashSet();
        var lightChoices=scene.Entities.Where(e=>lights.Contains(e.Id)).OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase)
            .Select(e=>(e.Id, Check:new CheckBox{Content=e.Name+" · "+e.Id.ToString("N")[..8],Name="DayCycleLight"+e.Id.ToString("N"),IsEnabled=existing is null,IsChecked=existing?.Initial.Lights.Contains(e.Id)==true})).ToArray();
        var lightList=new StackPanel{Spacing=3};foreach(var light in lightChoices)lightList.Children.Add(light.Check);
        for(int i=0;i<4;i++)
        {
            string suffix=i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            TextBox Box(string name,int value,int max)=>new(){Name=name+suffix,Text=value.ToString(System.Globalization.CultureInfo.InvariantCulture),MaxLength=max};
            var ambient=Box("DayAmbient",defaults[i].AmbientPercent,3);var seconds=Box("DaySeconds",defaults[i].DurationSeconds,4);var light=Box("DayIntensity",defaults[i].LightPercent,3);light.IsEnabled=existing is null||existing.Initial.Lights.Length!=0;
            var sample=new Border{Width=42,Height=42,CornerRadius=new CornerRadius(4),VerticalAlignment=VerticalAlignment.Center};
            var summary=Text("");var cells=new Grid{ColumnDefinitions=new("*,*,*"),ColumnSpacing=7};
            cells.Children.Add(Field(L("Фоновый свет, %","Ambient, %"),ambient));
            var time=Field(L("Длительность, с","Duration, s"),seconds);Grid.SetColumn(time,1);cells.Children.Add(time);
            var intensity=Field(L("Фонари, %","Point lights, %"),light);Grid.SetColumn(intensity,2);cells.Children.Add(intensity);
            var inner=new StackPanel{Spacing=5,Children={new TextBlock{Text=DayCycleAuthoring.PhaseName(i),FontWeight=FontWeight.SemiBold},cells,summary}};
            var grid=new Grid{ColumnDefinitions=new("48,*"),ColumnSpacing=9};grid.Children.Add(sample);Grid.SetColumn(inner,1);grid.Children.Add(inner);
            cards.Children.Add(StudioAssetCatalog.Surface(grid));rows.Add(new(ambient,seconds,light,sample,summary));
        }
        var status=Text("");status.Name="DayCycleStatus";var apply=new Button{Name="DayCycleCreate",Content=existing is null?L("Создать черновик","Create draft"):L("Изменить черновик","Update draft")};apply.Classes.Add("primary");
        var cancel=new Button{Name="DayCycleCancel",Content=L("Отмена","Cancel")};
        DayCycleSettings Settings()=>new(key.Text?.Trim()??"",rows.Select(r=>new DayCyclePhase(Number(r.Ambient),Number(r.Seconds),Number(r.Light))).ToArray(),
            existing?.Initial.Lights??lightChoices.Where(l=>l.Check.IsChecked==true).Select(l=>l.Id).ToArray(),persistSeconds.IsChecked==true?remainingKey.Text?.Trim()??"":null);
        bool Valid(DayCycleSettings settings)=>existing is null?settings.SourcesAvailable(scene,source,report):existing.Accepts(settings);
        void Refresh()
        {
            var settings=Settings();remainingKey.IsEnabled=existing is null&&persistSeconds.IsChecked==true;
            for(int i=0;i<4;i++)
            {
                var val=settings.Phases[i];byte g=(byte)Math.Clamp(val.AmbientPercent*255/100,0,255);rows[i].Sample.Background=new SolidColorBrush(Color.FromRgb(g,g,g));
                rows[i].Summary.Text=val.IsValid?L("Свет ", "Light ")+val.AmbientPercent+"% · "+val.DurationSeconds+L(" с"," s"):"";
            }
            apply.IsEnabled=Valid(settings);
            status.Text=apply.IsEnabled?(settings.RemainingKey is null?L("Готово: фазы повторяются по кругу. При загрузке сохранённой фазы её отсчёт начинается заново.","Ready: phases repeat in order. Loading the saved phase restarts its duration."):
                L("Готово: контрольная точка хранит оставшиеся целые секунды. Доли секунды не сохраняются.","Ready: checkpoints retain whole remaining seconds. Fractions of a second are not saved.")):
                existing is null?L("Нужны разные свободные ключи, 1–3600 секунд на фазу, 0–100% света и не более четырёх незанятых источников.","Use distinct unused keys, 1–3600 seconds per phase, 0–100% lighting, and at most four unclaimed lights."):
                L("Укажите 1–3600 секунд и 0–100% яркости в каждой фазе.","Use 1–3600 seconds and 0–100% brightness in each phase.");
        }
        key.TextChanged+=(_,_)=>Refresh();persistSeconds.IsCheckedChanged+=(_,_)=>Refresh();remainingKey.TextChanged+=(_,_)=>Refresh();
        foreach(var r in rows){r.Ambient.TextChanged+=(_,_)=>Refresh();r.Seconds.TextChanged+=(_,_)=>Refresh();r.Light.TextChanged+=(_,_)=>Refresh();}
        foreach(var l in lightChoices)l.Check.IsCheckedChanged+=(_,_)=>Refresh();
        apply.Click+=(_,_)=>{try{var settings=Settings();if(!Valid(settings))return;validate(settings);Close(settings);}catch(Exception e){status.Text=e.Message;}};
        cancel.Click+=(_,_)=>Close(null);
        var left=new StackPanel{Spacing=8,Children={Field(L("Ключ сохранения фазы","Saved phase key"),key),persistSeconds,
            Field(L("Отдельный ключ оставшихся секунд","Separate remaining seconds key"),remainingKey),cards}};
        var right=new StackPanel{Spacing=10,Children={
            Text(L("Настройте утро, день, вечер и ночь: освещение меняется автоматически по игровому времени. Граф сцены не заменяется.",
                "Configure morning, day, evening and night: lighting changes automatically with game time. Existing scene logic is retained.")),
            Field(L("Фонари, яркость которых регулирует цикл (до 4)","Point lights controlled by the cycle (up to 4)"),
                lightChoices.Length==0?Text(L("Нет источников света. Фоновый свет всё равно будет меняться.","No point lights. Ambient light will still change.")):lightList),
            Text(L("Образец слева показывает уровень фоновой яркости, не окончательный вид сцены. Пауза останавливает игровое время.","The left swatch shows ambient brightness, not the final scene. Pausing stops game time.")),
            Text(existing is null?"":L("Ключи и фонари сохраняются; можно менять длительность и яркость фаз. Сохранённый остаток больше новой длительности будет приведён к новой длительности при загрузке.","Keys and target lights stay fixed. Edit phase duration and brightness. A saved remainder larger than the new duration is reset to the new duration on load."))
        }};
        var panels=new Grid{ColumnDefinitions=new("3*,2*"),ColumnSpacing=12};panels.Children.Add(new ScrollViewer{Content=left});
        var rightScroll=new ScrollViewer{Content=right};Grid.SetColumn(rightScroll,1);panels.Children.Add(rightScroll);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        var layout=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto,Auto"),RowSpacing=8};
        layout.Children.Add(panels);Grid.SetRow(status,1);layout.Children.Add(status);Grid.SetRow(buttons,2);layout.Children.Add(buttons);Content=layout;Refresh();
    }
}
