using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Configure a game contact directly from a selected NPC and verify the actual graph before save.</summary>
internal sealed class EncounterContactWindow:Window
{
    internal EncounterContactWindow(ForgeSceneManifest scene,ForgeSceneEntity npc,GraphDocument? source,Action<EncounterContactSettings> validate,EncounterContactEditShape? existing=null)
    {
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control control)=>new(){Spacing=4,Children={Text(title),control}};
        static TextBox Entry(string name,string text)=>new(){Name=name,Text=text,MaxLength=7};
        static int Int(TextBox box)=>int.TryParse(box.Text,NumberStyles.None,CultureInfo.InvariantCulture,out int value)?value:0;
        var movement=SceneDecorBehaviour.Read(npc)??throw EncounterContactSettings.Unavailable();
        var player=scene.Entities.Single(e=>e.Id==ScenePlayer.Read(scene).Id);
        int minimum=Math.Max(1,(int)Math.Ceiling(movement.StopDistance)),maximum=(int)Math.Floor(movement.DetectionRadius);
        Title=existing is null?L("Игровой контакт NPC","NPC gameplay contact"):L("Изменить игровой контакт NPC","Edit NPC gameplay contact");Name="EncounterContactWindow";Width=600;Height=630;MinWidth=480;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var radius=Entry("EncounterContactRadius",(existing?.Settings.Radius??Math.Min(maximum,minimum+6)).ToString(CultureInfo.InvariantCulture));
        var interval=Entry("EncounterContactInterval",existing is null?"1":(existing.Settings.IntervalTicks/60d).ToString("0.###",CultureInfo.InvariantCulture));
        var damage=Entry("EncounterContactDamage",(existing?.Settings.Damage??10).ToString(CultureInfo.InvariantCulture));
        var filter=EncounterContactSettings.ObstacleFilter(scene,player.Id);
        var obstacles=new CheckBox{Name="EncounterContactObstacles",Content=L("Не применять контакт через физические преграды","Block contact through physical obstacles"),IsChecked=existing?.Settings.CheckObstacles??false,IsEnabled=existing is null&&filter.HasValue};
        var obstacleHint=Text(filter is {} f?L("Луч: от центра игрока к NPC, без зон; только тела, с которыми сталкивается игрок. Слой ","Segment: player centre to NPC, no sensors; bodies matching player collision filter. Layer ")+f.Layer+L(", маска ",", mask ")+f.CollidesWith:L("Для проверки преград нужен динамический сплошной коллайдер игрока с ненулевой маской столкновений. Старый режим расстояния доступен всегда.","Obstacle checks require a dynamic solid player collider with a nonzero collision mask. Distance-only mode is still available."));
        var preview=Text("");preview.Name="EncounterContactPreview";
        var status=Text("");status.Name="EncounterContactStatus";
        var apply=new Button{Name="EncounterContactCreate",Content=existing is null?L("Создать черновик","Create draft"):L("Изменить черновик","Edit draft")};apply.Classes.Add("primary");
        var cancel=new Button{Name="EncounterContactCancel",Content=L("Отмена","Cancel")};cancel.Click+=(_,_)=>Close(null);
        EncounterContactSettings? Settings()
        {
            string raw=interval.Text??"";
            if(!double.TryParse(raw,NumberStyles.AllowDecimalPoint,CultureInfo.CurrentCulture,out double seconds)&&
                !double.TryParse(raw,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out seconds))return null;
            if(!double.IsFinite(seconds)||seconds<.2||seconds>10)return null;
            var s=new EncounterContactSettings(npc.Id,player.Id,Int(radius),(int)Math.Round(seconds*60),Int(damage),movement.ActivationKey,movement.StateKey,obstacles.IsChecked==true);
            return (existing is null?s.SourcesAvailable(scene,source):existing.Accepts(s))?s:null;
        }
        void Refresh()
        {
            var s=Settings();apply.IsEnabled=s is not null&&(existing is null||s!=existing.Settings);
            status.Text=s is null?L("Проверьте радиус, интервал, урон и состояние NPC.","Check radius, interval, damage and NPC state."):
                s.CheckObstacles?L("Готово. Учитываются близость и физические преграды.","Ready. Distance and physical obstacles are checked."):L("Готово. Урон только при фактической близости.","Ready. Damage only within actual distance.");
            preview.Text=s is null?"":L("Радиус: ","Radius: ")+s.Radius+" · "+L("Интервал: ","Interval: ")+(s.IntervalTicks/60d).ToString("0.##",CultureInfo.CurrentCulture)+
                L(" с · Здоровье игрока −"," s · Player health −")+s.Damage+(s.CheckObstacles?L(" · Преграды учитываются"," · Obstacles checked"):L(" · Только расстояние"," · Distance only"));
        }
        foreach(var box in new[]{radius,interval,damage})box.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Refresh();};
        obstacles.PropertyChanged+=(_,e)=>{if(e.Property==CheckBox.IsCheckedProperty)Refresh();};
        apply.Click+=(_,_)=>{try{if(Settings() is {} s&&(existing is null||s!=existing.Settings)){validate(s);Close(s);}}catch(Exception error){status.Text=error.Message;}};
        var content=new StackPanel{Spacing=9,Children={new TextBlock{Text=npc.Name+" → "+player.Name,FontWeight=FontWeight.Bold},
            Text(L("Настраиваемая игровая реакция на приближение: при проверке расстояния от центра NPC до центра игрока уменьшается здоровье. Игровая пауза останавливает таймер.",
                "Configurable game response to proximity: on each distance check from the NPC centre to the player centre, health decreases. Pausing stops the timer.")),
            Field(L("Радиус, от ","Radius, from ")+minimum+L(" до "," to ")+maximum,radius),
            Field(L("Интервал проверки, 0,2–10 секунд","Check interval, 0.2–10 seconds"),interval),
            Field(L("Здоровье за контакт, 1–100","Health per contact, 1–100"),damage),obstacles,obstacleHint,StudioAssetCatalog.Surface(preview),
            Text(L("Без опции преград учитывается только расстояние. Проверка преград не меняет движение NPC. После загрузки интервал начинается заново.","Without obstacle checking only distance matters. Checking obstacles does not change NPC movement. The interval restarts on load.")),
            Text(movement.ActivationKey.Length>0?L("Активность: ","Activation: ")+movement.ActivationKey:L("Активность: всегда включено","Activation: always enabled")),
            Text(movement.StateKey.Length>0?L("Дополнительное условие: NPC приближается (","Extra condition: NPC is approaching (")+movement.StateKey+" = 1)":L("Условие: фактическая близость","Condition: actual proximity"))}};
        if(existing is not null)content.Children.Insert(1,Text(L("Меняются только числа. Условия активности, отношения, преграды, события и ссылки остаются прежними.",
            "Only numeric values change. Activation, relationship, obstacle checks, events and links remain unchanged.")));
        var grid=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto,Auto"),RowSpacing=8,Children={new ScrollViewer{Content=content}}};
        Grid.SetRow(status,1);grid.Children.Add(status);var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetRow(buttons,2);grid.Children.Add(buttons);Content=grid;Refresh();
    }
}
