using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Configure a reusable game-only interaction with exact authored object identities and optional item cost.</summary>
internal sealed class PlayerObjectActionWindow:Window
{
    private sealed record Choice<T>(T Value,string Caption){public override string ToString()=>Caption;}
    internal PlayerObjectActionWindow(ForgeSceneManifest scene,GraphDocument? source,IReadOnlyList<ForgeItemDefinition> items,
        Action<PlayerObjectActionSettings> validate,PlayerObjectActionSettings? existing=null)
    {
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control control)=>new(){Spacing=4,Children={Text(title),control}};
        static ComboBox Combo(string name,System.Collections.IEnumerable choices)=>new(){Name=name,ItemsSource=choices,HorizontalAlignment=HorizontalAlignment.Stretch,MaxDropDownHeight=280};
        static NumericUpDown Number(string name,decimal value,decimal max)=>new(){Name=name,Minimum=1,Maximum=max,Value=value,Increment=1,FormatString="0",HorizontalAlignment=HorizontalAlignment.Stretch};
        static int Value(NumericUpDown n)=>n.Value is decimal v&&v==decimal.Truncate(v)&&v is >=1 and <=1_000_000?(int)v:0;
        var player=scene.Entities.Single(e=>e.Id==ScenePlayer.Read(scene).Id);
        var all=PlayerObjectActionSettings.EligibleTargets(scene).OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(e=>e.Id).ToArray();
        string Label(ForgeSceneEntity e)=>e.Name+" · "+(SceneNpcHealth2D.Read(e) is {} h?L("здоровье ","health ")+h.MaxHealth:
            L("прочность ","durability ")+SceneBreakable2D.Read(e)!.Value.Durability)+" · "+e.Id.ToString("N")[..8];
        var selected=existing?.Targets.Select(id=>all.Single(e=>e.Id==id)).Select(e=>new Choice<Guid>(e.Id,Label(e))).ToList()??new List<Choice<Guid>>();
        bool editing=existing is not null;
        var picker=Combo("PlayerActionTarget",all.Select(e=>new Choice<Guid>(e.Id,Label(e))).ToArray());
        var add=new Button{Name="PlayerActionAdd",Content=L("Добавить цель","Add target")};
        var chosen=new ListBox{Name="PlayerActionTargets",MinHeight=134,MaxHeight=220};
        var up=new Button{Name="PlayerActionUp",Content="↑",MinWidth=34};
        var down=new Button{Name="PlayerActionDown",Content="↓",MinWidth=34};
        var remove=new Button{Name="PlayerActionRemove",Content=L("Убрать","Remove")};
        ToolTip.SetTip(up,L("Более высокий приоритет","Higher priority"));
        ToolTip.SetTip(down,L("Более низкий приоритет","Lower priority"));
        var freeKeys=QuestTurnInSettings.AvailableKeys(scene,source);
        if(existing?.Key is string bound&&!freeKeys.Contains(bound,StringComparer.Ordinal))freeKeys=[bound,..freeKeys];
        var keys=new[]{new Choice<string?>(null,L("Без клавиши","No key"))}.Concat(freeKeys.Select(k=>new Choice<string?>(k,k))).ToArray();
        var key=Combo("PlayerActionKey",keys);
        key.SelectedItem=editing?keys.Single(k=>k.Value==existing!.Key):keys.FirstOrDefault(k=>k.Value=="F")??keys.FirstOrDefault(k=>k.Value is not null)??keys[0];
        key.IsEnabled=!editing;
        var availableButtons=PlayerObjectActionSettings.AvailableButtons(scene,source);
        if(existing?.Button is Guid boundButton&&!availableButtons.Any(b=>b.Id==boundButton))
            availableButtons=[SceneHud.Read(scene).Buttons.Single(b=>b.Id==boundButton),..availableButtons];
        var buttons=new[]{new Choice<Guid?>(null,L("Без кнопки HUD","No HUD button"))}.Concat(availableButtons
            .Select(b=>new Choice<Guid?>(b.Id,b.Text+" · "+b.Id.ToString("N")[..8]))).ToArray();
        var button=Combo("PlayerActionButton",buttons);button.SelectedIndex=0;
        if(editing)button.SelectedItem=buttons.Single(b=>b.Value==existing!.Button);
        else if(keys.Length==1&&buttons.Length>1)button.SelectedIndex=1;
        button.IsEnabled=!editing;
        var radius=Number("PlayerActionRadius",existing?.Radius??80,500);
        var damage=Number("PlayerActionDamage",existing?.Damage??10,1_000_000);
        var costs=new[]{new Choice<ForgeItemDefinition?>(null,L("Без расхода","No item cost"))}.Concat(items
            .OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(x=>x.Id).Select(x=>new Choice<ForgeItemDefinition?>(x,x.ToString()))).ToArray();
        var item=Combo("PlayerActionCostItem",costs);item.SelectedItem=costs.Single(c=>c.Value==existing?.CostItem);item.IsEnabled=!editing;
        var amount=Number("PlayerActionCostAmount",Math.Max(1,existing?.Cost??1),1_000_000);
        var summary=Text("");summary.Name="PlayerActionSummary";
        var status=Text("");status.Name="PlayerActionStatus";
        var apply=new Button{Name="PlayerActionCreate",Content=editing?L("Применить к черновику","Apply to draft"):L("Создать черновик","Create draft")};apply.Classes.Add("primary");
        var cancel=new Button{Content=L("Отмена","Cancel")};cancel.Click+=(_,_)=>Close(null);
        Title=editing?L("Настройка действия игрока","Edit player action"):L("Действие игрока по объектам","Player action on objects");Name="PlayerObjectActionWindow";
        Width=820;Height=690;MinWidth=680;MinHeight=510;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        PlayerObjectActionSettings Settings()
        {
            var cost=(item.SelectedItem as Choice<ForgeItemDefinition?>)?.Value;
            return new(player.Id,selected.Select(x=>x.Value).ToArray(),Value(radius),Value(damage),
                (key.SelectedItem as Choice<string?>)?.Value,(button.SelectedItem as Choice<Guid?>)?.Value,cost,cost is null?0:Value(amount));
        }
        bool Valid(PlayerObjectActionSettings s)=>editing?s.IsValid&&s.Player==existing!.Player&&s.Targets.SequenceEqual(existing.Targets)&&
            s.Key==existing.Key&&s.Button==existing.Button&&s.CostItem==existing.CostItem:s.SourcesAvailable(scene,source,items);
        void Refresh()
        {
            int index=chosen.SelectedIndex;
            up.IsEnabled=!editing&&index>0;down.IsEnabled=!editing&&index>=0&&index<selected.Count-1;remove.IsEnabled=!editing&&index>=0;
            add.IsEnabled=!editing&&selected.Count<8&&picker.SelectedItem is Choice<Guid> c&&!selected.Any(x=>x.Value==c.Value);
            var s=Settings();amount.IsEnabled=s.CostItem is not null;
            bool valid=Valid(s);
            apply.IsEnabled=valid;
            status.Text=valid?L("Готово: проверим весь граф до применения.","Ready: validate the whole graph before applying."):
                L("Выберите от 1 до 8 целей, свободный ввод и допустимые значения.","Choose 1–8 targets, a free input and valid values.");
            summary.Text=L("Первый доступный объект по списку · радиус ","First available object in list · radius ")+s.Radius+
                L(" · воздействие "," · effect ")+s.Damage+(s.CostItem is {} cost?L(" · расход "," · cost ")+cost.Name+" × "+s.Cost:L(" · без расхода"," · no cost"));
        }
        void Rebind(Guid? focus)
        {
            chosen.ItemsSource=selected.ToArray();
            chosen.SelectedIndex=focus.HasValue?selected.FindIndex(x=>x.Value==focus):selected.Count-1;
            var options=all.Where(e=>!selected.Any(x=>x.Value==e.Id)).Select(e=>new Choice<Guid>(e.Id,Label(e))).ToArray();
            picker.ItemsSource=options;picker.SelectedIndex=options.Length>0?0:-1;picker.IsEnabled=!editing;Refresh();
        }
        add.Click+=(_,_)=>{if(picker.SelectedItem is Choice<Guid> next&&selected.Count<8&&!selected.Any(x=>x.Value==next.Value)){selected.Add(next);Rebind(next.Value);}};
        remove.Click+=(_,_)=>{int i=chosen.SelectedIndex;if(i>=0&&i<selected.Count){selected.RemoveAt(i);Rebind(null);}};
        void Shift(int d){int i=chosen.SelectedIndex,j=i+d;if(i<0||j<0||i>=selected.Count||j>=selected.Count)return;
            var entry=selected[i];(selected[i],selected[j])=(selected[j],selected[i]);Rebind(entry.Value);}
        up.Click+=(_,_)=>Shift(-1);down.Click+=(_,_)=>Shift(1);
        chosen.SelectionChanged+=(_,_)=>Refresh();
        foreach(var c in new[]{picker,key,button,item})c.SelectionChanged+=(_,_)=>Refresh();
        foreach(var n in new[]{radius,damage,amount})n.PropertyChanged+=(_,e)=>{if(e.Property==NumericUpDown.ValueProperty)Refresh();};
        apply.Click+=(_,_)=>{try{var s=Settings();if(!Valid(s))throw PlayerObjectActionSettings.Unavailable();validate(s);Close(s);}
            catch(Exception e)when(e is InvalidOperationException or InvalidDataException or ArgumentException or GraphDiagnosticException){status.Text=e.Message;}};
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close(null);}};
        var targets=new StackPanel{Spacing=8,Children={Text(L("1 · Цели в порядке приоритета","1 · Targets in priority order")),
            Text(editing?L("Цели, порядок, ввод и предмет сохранены. Для изменения структуры откройте граф.","Targets, priority, input and item are preserved. Open the graph to change structure."):
                L("Выберите NPC со здоровьем или объект с прочностью. Если первая цель недоступна, проверяется следующая.",
                "Choose an NPC with health or an object with durability. If the first target is unavailable, the next is checked.")),
            picker,add,chosen,new StackPanel{Orientation=Orientation.Horizontal,Spacing=6,Children={up,down,remove}},
            Text(L("Учитываются фактические центры объектов и расстояние. Стены отдельно не проверяются. Это игровая логика, не физический снаряд.",
                "Uses actual object centres and distance. Walls are not checked separately. This is game logic, not a physical projectile."))}};
        var config=new StackPanel{Spacing=8,Children={Text(L("2 · Ввод и параметры","2 · Input and parameters")),
            Field(L("Клавиша","Key"),key),Field(L("Существующая кнопка HUD","Existing HUD button"),button),
            Field(L("Радиус, ед. сцены (1–500)","Radius, scene units (1–500)"),radius),
            Field(L("Очки здоровья / прочности","Health / durability points"),damage),
            Field(L("Необязательный предмет из каталога","Optional catalogue item"),item),
            Field(L("Количество за успешное воздействие","Quantity per successful action"),amount),
            Text(L("Расход только при подходящей живой цели. При пустом запасе ничего не изменится.","Cost applies only to an eligible living target. Empty stock leaves everything unchanged."))}};
        var columns=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=16,Children={targets,config}};Grid.SetColumn(config,1);
        var header=new StackPanel{Spacing=4,Children={new TextBlock{Text=L("Настройте действие для своего персонажа","Configure an action for your character"),FontSize=20,FontWeight=FontWeight.SemiBold},
            Text(L("Игрок: ","Player: ")+player.Name)}};
        var root=new Grid{Margin=new Thickness(14),RowDefinitions=new("Auto,*,Auto,Auto,Auto"),RowSpacing=10,Children={header}};
        var scroll=new ScrollViewer{Content=columns};Grid.SetRow(scroll,1);root.Children.Add(scroll);
        var preview=StudioAssetCatalog.Surface(summary);Grid.SetRow(preview,2);root.Children.Add(preview);
        Grid.SetRow(status,3);root.Children.Add(status);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetRow(footer,4);root.Children.Add(footer);Content=root;
        Rebind(null);
    }
}
