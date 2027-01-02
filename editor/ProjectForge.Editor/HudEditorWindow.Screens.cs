using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class HudEditorWindow
{
    /// <summary>Edit an isolated subset with the normal HUD tools. Only merge a validated result into the parent draft.</summary>
    private async Task ManageScreensAsync(GraphVariable[]? variables)
    {
        if(!Apply())return;
        string L(string ru,string en)=>T("HudScreens")=="HUD screens…"?en:ru;
        var dialog=new Window{Name="HudScreenManager",Title=T("HudScreens"),Width=620,Height=550,MinWidth=480,MinHeight=420,
            WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var names=Items.Select(x=>x.Screen).OfType<string>().Distinct().ToArray();
        var list=new ListBox{Name="HudScreenList",ItemsSource=names,Height=120};
        var name=new TextBox{PlaceholderText=L("Имя экрана","Screen name"),MaxLength=60};
        var key=new TextBox{Name="HudScreenKey",PlaceholderText=L("Ключ сессии, пусто — всегда","Session key, blank for always"),MaxLength=48};
        var value=new TextBox{Name="HudScreenValue",Text="1",Width=96};
        bool loadingCondition=false, conditionEdited=false;
        key.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty&&!loadingCondition)conditionEdited=true;};
        value.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty&&!loadingCondition)conditionEdited=true;};
        var mode=new ComboBox{Name="HudScreenTemplate",HorizontalAlignment=HorizontalAlignment.Stretch,ItemsSource=new[]{L("Пустой","Empty"),L("Главное меню","Main menu"),L("Инвентарь","Inventory"),L("Игровой HUD","In-game HUD")},SelectedIndex=0};
        var focusBatch=new ComboBox{Name="HudScreenFocusPolicy",ItemsSource=FocusPolicyLabels(),SelectedIndex=-1,HorizontalAlignment=HorizontalAlignment.Stretch};
        var applyFocusBatch=new Button{Name="HudScreenFocusApply",Content=L("Применить режим ко всему экрану","Apply policy to whole screen"),IsEnabled=false};
        ToolTip.SetTip(applyFocusBatch,L("Меняет только режим фокуса элементов группы; имя, видимость и привязки остаются прежними. Кнопки открытия панели лучше настроить отдельно.","Changes only the focus policy of the group; name, visibility and bindings stay unchanged. Set panel-opening buttons separately."));
        void RefreshFocusBatch()
        {
            var policies=Items.Where(x=>list.SelectedItem is string group&&x.Screen==group).Select(x=>x.FocusPolicy).Distinct().ToArray();
            focusBatch.SelectedIndex=policies.Length==1?(int)policies[0]:-1;
            focusBatch.IsEnabled=list.SelectedItem is string;applyFocusBatch.IsEnabled=focusBatch.IsEnabled&&focusBatch.SelectedIndex>=0;
        }
        ToolTip.SetTip(mode,L("Выберите заготовку для нового экрана","Choose a template for a new screen"));
        ToolTip.SetTip(key,L("Например UI.Open. Измените ключ действием диалога или графа.","For example UI.Open. Change it with a dialogue or graph action."));
        var note=new TextBlock{Name="HudScreenConditionSummary",Text=L("Для показа из графа или диалога задайте ключ, например UI.Open, и нужное значение.","To show from a graph or dialogue, set a key such as UI.Open and a matching value."),TextWrapping=Avalonia.Media.TextWrapping.Wrap};
        var panel=new StackPanel{Spacing=8,Margin=new Thickness(16)};
        panel.Children.Add(new TextBlock{Text=L("Экраны · выберите для правки или создайте новый","Screens · select to edit or create a new one")});
        panel.Children.Add(list);panel.Children.Add(mode);panel.Children.Add(name);
        panel.Children.Add(new TextBlock{Text=L("Показать, когда значение ключа равно числу","Show when the session key equals this number")});
        var rule=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=6};
        Grid.SetColumn(value,1);rule.Children.Add(key);rule.Children.Add(value);panel.Children.Add(rule);
        panel.Children.Add(new TextBlock{Text=L("Фокус всех элементов выбранного экрана","Focus of all elements in selected screen")});
        panel.Children.Add(focusBatch);panel.Children.Add(applyFocusBatch);
        panel.Children.Add(new TextBlock{Text=L("Выберите режим явно, если элементы экрана имеют разные настройки.","Choose a policy explicitly when screen elements have different settings."),TextWrapping=Avalonia.Media.TextWrapping.Wrap});
        var buttons=new WrapPanel();panel.Children.Add(buttons);panel.Children.Add(note);
        dialog.Content=new ScrollViewer{Content=panel};
        list.SelectionChanged+=(_,_)=>{
            if(list.SelectedItem is not string title)return;
            var members=Items.Where(x=>x.Screen==title).ToArray();
            var rules=members.Select(x=>(x.ShowKey,x.ShowValue)).Distinct().ToArray();
            name.Text=title;
            loadingCondition=true;
            try
            {
                key.Text=rules.Length==1?rules[0].ShowKey??"":"";
                value.Text=rules.Length==1?rules[0].ShowValue.ToString(System.Globalization.CultureInfo.InvariantCulture):"";
            }
            finally{loadingCondition=false;conditionEdited=false;}
            note.Text=rules.Length==1
                ? $"{members.Length} · "+HudVisibilityCaption(members[0])
                : L("У элементов разные условия показа. Оставьте поля пустыми, чтобы сохранить их; заполните условие только для явной замены всех.",
                    "Members have different show conditions. Leave the fields blank to preserve them; enter a condition only to replace all explicitly.");
        };
        mode.SelectionChanged+=(_,_)=>{
            list.SelectedIndex=-1;name.Text=mode.SelectedIndex>0?mode.SelectedItem?.ToString():"";key.Text="";value.Text="1";
        };
        list.SelectionChanged+=(_,_)=>RefreshFocusBatch();
        focusBatch.SelectionChanged+=(_,_)=>applyFocusBatch.IsEnabled=list.SelectedItem is string&&focusBatch.SelectedIndex>=0;
        applyFocusBatch.Click+=(_,_)=>
        {
            try
            {
                if(list.SelectedItem is not string group||!Enum.IsDefined((HudFocusPolicy)focusBatch.SelectedIndex))return;
                var selectedPolicy=(HudFocusPolicy)focusBatch.SelectedIndex;
                var changed=Items.Select(x=>x.Screen==group?x with{FocusPolicy=selectedPolicy}:x).ToArray();
                if(Items.SequenceEqual(changed)){note.Text=L("Режим уже применён.","Policy already applied.");return;}
                var candidate=WithItems(changed);HudLayout.Validate(candidate);
                CommitFocusChange(candidate,Array.FindIndex(changed,x=>x.Screen==group));dialog.Close();
            }
            catch(Exception error){note.Text=error.Message;}
        };
        void Command(string caption,Action run)
        {
            var b=new Button{Content=caption,Margin=new Thickness(0,0,6,6)};
            if(caption==L("Редактировать отдельно","Edit separately"))b.Name="HudScreenEdit";
            if(caption==L("Разгруппировать","Ungroup"))
                ToolTip.SetTip(b,L("Удаляет группу и её условие показа. Модальные элементы станут независимыми; другие режимы сохраняются.","Removes group and its show condition. Modal members become independent; other policies stay unchanged."));
            b.Click+=(_,_)=>run();buttons.Children.Add(b);
        }
        Command(L("+ Новый","+ New"),()=>{list.SelectedIndex=-1;mode.SelectedIndex=0;name.Text="";key.Text="";name.Focus();});
        Command(L("Редактировать отдельно","Edit separately"),async()=>{
            try
            {
                string title=name.Text?.Trim()??"",condition=key.Text?.Trim()??"";
                var old=list.SelectedItem as string;
                bool replaceCondition=old is null||conditionEdited;
                int number=0;
                if(title.Length==0||names.Any(n=>n==title&&n!=old)||
                    replaceCondition&&condition.Length>0&&(!GraphSessionState.IsValidKey(condition)||!int.TryParse(value.Text,out number)))
                {note.Text=L("Проверьте имя, ключ и целое число.","Check name, key and integer.");return;}
                var subset=Items.Where(x=>old!=null&&x.Screen==old).ToList();
                if(old is null)
                {
                    if(mode.SelectedIndex==1)
                        foreach(var caption in new[]{L("Играть","Play"),L("Настройки","Settings"),L("Выход","Exit")})
                            subset.Add(new HudButton{Id=Guid.NewGuid(),Text=caption,Anchor=HudAnchor.Center,OffsetX=0,OffsetY=-64+64*subset.Count,
                                Width=240,Height=52,FontSize=21,Color="#FFFFFF",Background="#354457"});
                    else if(mode.SelectedIndex>1)
                        subset.Add(new HudText{Id=Guid.NewGuid(),Text=mode.SelectedIndex==2?L("Предметы · ","Items · "):L("Здоровье · ","Health · "),
                            Binding=mode.SelectedIndex==2?new HudBinding{Source=HudValueSource.SessionInt,SessionKey="Inventory.Count"}:new HudBinding{Source=HudValueSource.Health},
                            Anchor=HudAnchor.TopLeft,OffsetX=24,OffsetY=24,Width=280,Height=50,FontSize=21,Color="#FFFFFF"});
                }
                // Keep each existing item's exact rule unless the user explicitly changes the screen condition.
                var previousRules=subset.Select(x=>(x.ShowKey,x.ShowValue)).Distinct().ToArray();
                var shared=replaceCondition?(condition.Length==0?null:condition,condition.Length==0?0:number):
                    previousRules.Length==1?previousRules[0]:(null,0);
                var existingIds=subset.Select(x=>x.Id).ToHashSet();
                var initial=WithItems(subset.Select(x=>replaceCondition
                    ?x with{Screen=title,ShowKey=shared.Item1,ShowValue=shared.Item2}:x with{Screen=title}));
                var editor=new HudEditorWindow(initial,variables,_projectDirectory,sessionGraph:_sessionGraph,
                    sessionEntities:_sessionEntities,isolatedScreen:true,screenGroup:title,initialSessionValue:_initialSessionValue){Title=title};
                if(await editor.ShowDialog<HudDocument?>(dialog) is not {} result)return;
                var edited=result.Texts.Concat(result.Images).Concat(result.Meters).Concat(result.Buttons)
                    .Select(x=>replaceCondition||!existingIds.Contains(x.Id)
                        ?x with{Screen=title,ShowKey=shared.Item1,ShowValue=shared.Item2}:x with{Screen=title}).ToArray();
                var merged=WithItems(Items.Where(x=>old is null||x.Screen!=old).Concat(edited));
                HudLayout.Validate(merged);
                int index=Array.FindIndex(merged.Texts.Concat(merged.Images).Concat(merged.Meters).Concat(merged.Buttons).ToArray(),x=>x.Screen==title);
                CommitFocusChange(merged,index);dialog.Close();
            }
            catch(Exception error){note.Text=error.Message;}
        });
        Command(L("Разгруппировать","Ungroup"),()=>{
            if(list.SelectedItem is not string old)return;
            var candidate=WithItems(Items.Select(x=>x.Screen==old?x with{Screen=null,ShowKey=null,ShowValue=0,FocusPolicy=x.FocusPolicy==HudFocusPolicy.ModalPanelMember?HudFocusPolicy.Independent:x.FocusPolicy}:x));
            HudLayout.Validate(candidate);CommitFocusChange(candidate,0);dialog.Close();
        });
        if(names.Length>0)list.SelectedIndex=0;
        RefreshFocusBatch();
        await dialog.ShowDialog(this);
    }
}
