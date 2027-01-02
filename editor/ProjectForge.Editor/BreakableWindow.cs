using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input.Platform;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

internal sealed record BreakableEdit(SceneBreakable2D? Settings,bool OpenGraph,bool OpenDestroyedEvent=false);

/// <summary>Explicit object-specific configuration. The public damage key is stable, read-only and copyable.</summary>
internal sealed class BreakableWindow:Window
{
    internal BreakableWindow(ForgeSceneEntity entity,string? unavailable=null,bool hasReaction=false,bool npcHealth=false)
    {
        string L(string ru,string en)=>SceneBreakable2D.L(ru,en);
        Name=npcHealth?"NpcHealthWindow":"BreakableWindow";Title=npcHealth?L("Здоровье NPC","NPC health"):L("Разрушаемый объект","Breakable object");Width=540;Height=485;MinWidth=440;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var current=npcHealth?(SceneNpcHealth2D.Read(entity) is {} h?new SceneBreakable2D(h.MaxHealth):(SceneBreakable2D?)null):SceneBreakable2D.Read(entity);
        var durability=new TextBox{Name="BreakableDurability",Text=(current??SceneBreakable2D.Default).Durability.ToString(CultureInfo.InvariantCulture),MaxLength=7};
        var key=new TextBox{Name="BreakableDamageKey",Text=SceneBreakable2D.DamageKey(entity.Id),IsReadOnly=true};
        var copy=new Button{Name="BreakableCopy",Content=L("Копировать","Copy")};
        var apply=new Button{Name="BreakableApply",Content=L("Применить","Apply")};apply.Classes.Add("primary");
        var graph=new Button{Name="BreakableApplyGraph",Content=L("Применить и открыть граф","Apply and open graph")};
        var reaction=new Button{Name="BreakableApplyEvent",Content=npcHealth?L("Применить и настроить событие поражения","Apply and configure defeat event"):L("Применить и настроить событие разрушения","Apply and configure destruction event")};
        var remove=new Button{Name="BreakableRemove",Content=L("Убрать свойство","Remove property"),IsEnabled=current.HasValue&&!hasReaction};
        if(hasReaction)ToolTip.SetTip(remove,L("Сначала уберите зависимые условия и события в графе.","Remove dependent graph conditions and events first."));
        var cancel=new Button{Name="BreakableCancel",Content=L("Отмена","Cancel")};
        var status=new TextBlock{Name="BreakableStatus",TextWrapping=TextWrapping.Wrap};
        var layout=new StackPanel{Spacing=8,Margin=new Thickness(16)};
        layout.Children.Add(new TextBlock{Text=entity.Name+" · "+entity.Id.ToString("N")[..8],FontWeight=FontWeight.Bold,TextWrapping=TextWrapping.Wrap});
        layout.Children.Add(new TextBlock{Text=npcHealth?L("Максимум здоровья (1–1 000 000)","Maximum health (1–1,000,000)"):L("Прочность (1–1 000 000)","Durability (1–1,000,000)")});
        layout.Children.Add(durability);
        layout.Children.Add(new TextBlock{Text=L("Общий ключ накопленного урона","Shared accumulated damage key")});
        var keyRow=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=6};
        keyRow.Children.Add(key);Grid.SetColumn(copy,1);keyRow.Children.Add(copy);layout.Children.Add(keyRow);
        layout.Children.Add(new TextBlock{Text=npcHealth?L(
            "В графе выберите «Изменить общее число» → «Урон NPC» → +=. При достижении максимума NPC исчезнет, патруль и контакт прекратятся. Поражение сохраняется в контрольной точке. Событие поражения позволяет выдать награду, опыт или запустить квест.",
            "In the graph choose Change shared number → NPC damage → +=. At maximum damage the NPC disappears and patrol/contact stop. Checkpoints retain defeat. A defeat event can grant rewards, XP or start a quest."):L(
            "По умолчанию урон равен нулю. В графе выберите событие и действие «Изменить общее число», затем «Урон · имя объекта» из списка и операцию += (например 25). При достижении прочности объект разрушится, его коллизия отключится. Состояние сохраняется в контрольной точке; ремонт не предусмотрен.",
            "Damage starts at zero by default. In the graph select an event and Change shared number, then Damage · object name from the list and += (for example 25). At the durability threshold the object breaks and its collision is removed. Checkpoints retain the state; repair is not supported."),TextWrapping=TextWrapping.Wrap});
        layout.Children.Add(status);
        var buttons=new Grid{ColumnDefinitions=new("*,*"),RowDefinitions=new("Auto,Auto,Auto"),ColumnSpacing=8,RowSpacing=6};
        foreach(var button in new[]{apply,graph,reaction,remove,cancel})button.HorizontalAlignment=HorizontalAlignment.Stretch;
        buttons.Children.Add(apply);Grid.SetColumn(graph,1);buttons.Children.Add(graph);
        Grid.SetRow(remove,1);buttons.Children.Add(remove);Grid.SetRow(cancel,1);Grid.SetColumn(cancel,1);buttons.Children.Add(cancel);
        Grid.SetRow(reaction,2);Grid.SetColumnSpan(reaction,2);buttons.Children.Add(reaction);
        layout.Children.Add(buttons);
        Content=new ScrollViewer{Content=layout};
        bool TrySettings(out SceneBreakable2D settings)
        {
            settings=default;
            if(!int.TryParse(durability.Text,NumberStyles.None,CultureInfo.InvariantCulture,out int value))return false;
            settings=new(value);return settings.IsValid;
        }
        void Review()
        {
            bool valid=TrySettings(out _);
            apply.IsEnabled=graph.IsEnabled=reaction.IsEnabled=unavailable is null&&valid;
            durability.IsEnabled=unavailable is null;
            status.Text=unavailable??(valid?L("Можно применить. Изменения сцены сохраняются обычной командой «Сохранить».",
                "Ready to apply. Save changes with the ordinary scene Save command."):L("Введите целое число от 1 до 1 000 000.","Enter an integer from 1 to 1,000,000."));
        }
        durability.TextChanged+=(_,_)=>Review();
        copy.Click+=async(_,_)=>
        {
            bool copied=false;
            try{if(Clipboard is {} clipboard){await clipboard.SetTextAsync(key.Text??"");copied=true;}}catch(Exception){}
            if(!copied){key.Focus();key.SelectAll();}
            status.Text=L(copied?"Ключ скопирован.":"Ключ выделен для копирования.",copied?"Key copied.":"Key selected for copying.");
        };
        apply.Click+=(_,_)=>{if(unavailable is null&&TrySettings(out var settings))Close(new BreakableEdit(settings,false));};
        graph.Click+=(_,_)=>{if(unavailable is null&&TrySettings(out var settings))Close(new BreakableEdit(settings,true));};
        reaction.Click+=(_,_)=>{if(unavailable is null&&TrySettings(out var settings))Close(new BreakableEdit(settings,true,true));};
        remove.Click+=(_,_)=>{if(current.HasValue&&!hasReaction)Close(new BreakableEdit(null,false));};
        cancel.Click+=(_,_)=>Close(null);
        Review();
    }
}
