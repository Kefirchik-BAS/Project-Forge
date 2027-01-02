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
    internal EncounterContactWindow(ForgeSceneManifest scene,ForgeSceneEntity npc,GraphDocument? source,Action<EncounterContactSettings> validate)
    {
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control control)=>new(){Spacing=4,Children={Text(title),control}};
        static TextBox Entry(string name,string text)=>new(){Name=name,Text=text,MaxLength=7};
        static int Int(TextBox box)=>int.TryParse(box.Text,NumberStyles.None,CultureInfo.InvariantCulture,out int value)?value:0;
        var movement=SceneDecorBehaviour.Read(npc)??throw EncounterContactSettings.Unavailable();
        var player=scene.Entities.Single(e=>e.Id==ScenePlayer.Read(scene).Id);
        int minimum=Math.Max(1,(int)Math.Ceiling(movement.StopDistance)),maximum=(int)Math.Floor(movement.DetectionRadius);
        Title=L("Игровой контакт NPC","NPC gameplay contact");Name="EncounterContactWindow";Width=600;Height=520;MinWidth=480;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var radius=Entry("EncounterContactRadius",Math.Min(maximum,minimum+6).ToString(CultureInfo.InvariantCulture));
        var interval=Entry("EncounterContactInterval","1");
        var damage=Entry("EncounterContactDamage","10");
        var preview=Text("");preview.Name="EncounterContactPreview";
        var status=Text("");status.Name="EncounterContactStatus";
        var apply=new Button{Name="EncounterContactCreate",Content=L("Создать черновик","Create draft")};apply.Classes.Add("primary");
        var cancel=new Button{Name="EncounterContactCancel",Content=L("Отмена","Cancel")};cancel.Click+=(_,_)=>Close(null);
        EncounterContactSettings? Settings()
        {
            string raw=interval.Text??"";
            if(!double.TryParse(raw,NumberStyles.AllowDecimalPoint,CultureInfo.CurrentCulture,out double seconds)&&
                !double.TryParse(raw,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out seconds))return null;
            if(!double.IsFinite(seconds)||seconds<.2||seconds>10)return null;
            var s=new EncounterContactSettings(npc.Id,player.Id,Int(radius),(int)Math.Round(seconds*60),Int(damage),movement.ActivationKey,movement.StateKey);
            return s.SourcesAvailable(scene,source)?s:null;
        }
        void Refresh()
        {
            var s=Settings();apply.IsEnabled=s is not null;
            status.Text=s is null?L("Проверьте радиус, интервал, урон и состояние NPC.","Check radius, interval, damage and NPC state."):
                L("Готово. Урон только при фактической близости.","Ready. Damage only within actual distance.");
            preview.Text=s is null?"":L("Радиус: ","Radius: ")+s.Radius+" · "+L("Интервал: ","Interval: ")+(s.IntervalTicks/60d).ToString("0.##",CultureInfo.CurrentCulture)+
                L(" с · Здоровье игрока −"," s · Player health −")+s.Damage;
        }
        foreach(var box in new[]{radius,interval,damage})box.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Refresh();};
        apply.Click+=(_,_)=>{try{if(Settings() is {} s){validate(s);Close(s);}}catch(Exception error){status.Text=error.Message;}};
        var content=new StackPanel{Spacing=9,Children={new TextBlock{Text=npc.Name+" → "+player.Name,FontWeight=FontWeight.Bold},
            Text(L("Настраиваемая игровая реакция на приближение: при проверке расстояния от центра NPC до центра игрока уменьшается здоровье. Игровая пауза останавливает таймер.",
                "Configurable game response to proximity: on each distance check from the NPC centre to the player centre, health decreases. Pausing stops the timer.")),
            Field(L("Радиус, от ","Radius, from ")+minimum+L(" до "," to ")+maximum,radius),
            Field(L("Интервал проверки, 0,2–10 секунд","Check interval, 0.2–10 seconds"),interval),
            Field(L("Здоровье за контакт, 1–100","Health per contact, 1–100"),damage),StudioAssetCatalog.Surface(preview),
            Text(L("Это проверка расстояния, а не физическое столкновение. Стены и обзор не учитываются. При новом запуске интервал отсчитывается заново.",
                "This checks distance, not physical collision. Walls and visibility are not checked. On a new game load, the interval starts again.")),
            Text(movement.ActivationKey.Length>0?L("Активность: ","Activation: ")+movement.ActivationKey:L("Активность: всегда включено","Activation: always enabled")),
            Text(movement.StateKey.Length>0?L("Дополнительное условие: NPC приближается (","Extra condition: NPC is approaching (")+movement.StateKey+" = 1)":L("Условие: фактическая близость","Condition: actual proximity"))}};
        var grid=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto,Auto"),RowSpacing=8,Children={new ScrollViewer{Content=content}}};
        Grid.SetRow(status,1);grid.Children.Add(status);var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetRow(buttons,2);grid.Children.Add(buttons);Content=grid;Refresh();
    }
}
