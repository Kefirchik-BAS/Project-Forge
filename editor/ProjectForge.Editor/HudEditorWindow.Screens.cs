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
        var list=new ListBox{ItemsSource=names,Height=120};
        var name=new TextBox{PlaceholderText=L("Имя экрана","Screen name"),MaxLength=60};
        var key=new TextBox{Name="HudScreenKey",PlaceholderText=L("Ключ сессии, пусто — всегда","Session key, blank for always"),MaxLength=48};
        var value=new TextBox{Text="1",Width=96};
        var mode=new ComboBox{Name="HudScreenTemplate",HorizontalAlignment=HorizontalAlignment.Stretch,ItemsSource=new[]{L("Пустой","Empty"),L("Главное меню","Main menu"),L("Инвентарь","Inventory"),L("Игровой HUD","In-game HUD")},SelectedIndex=0};
        ToolTip.SetTip(mode,L("Выберите заготовку для нового экрана","Choose a template for a new screen"));
        ToolTip.SetTip(key,L("Например UI.Open. Измените ключ действием диалога или графа.","For example UI.Open. Change it with a dialogue or graph action."));
        var note=new TextBlock{Text=L("Для показа из графа или диалога задайте ключ, например UI.Open, и нужное значение.","To show from a graph or dialogue, set a key such as UI.Open and a matching value."),TextWrapping=Avalonia.Media.TextWrapping.Wrap};
        var panel=new StackPanel{Spacing=8,Margin=new Thickness(16)};
        panel.Children.Add(new TextBlock{Text=L("Экраны · выберите для правки или создайте новый","Screens · select to edit or create a new one")});
        panel.Children.Add(list);panel.Children.Add(mode);panel.Children.Add(name);
        panel.Children.Add(new TextBlock{Text=L("Показать, когда значение ключа равно числу","Show when the session key equals this number")});
        var rule=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=6};
        Grid.SetColumn(value,1);rule.Children.Add(key);rule.Children.Add(value);panel.Children.Add(rule);
        var buttons=new WrapPanel();panel.Children.Add(buttons);panel.Children.Add(note);
        dialog.Content=new ScrollViewer{Content=panel};
        list.SelectionChanged+=(_,_)=>{
            if(list.SelectedItem is not string title)return;
            var first=Items.First(x=>x.Screen==title);
            name.Text=title;key.Text=first.ShowKey??"";value.Text=first.ShowValue.ToString();
            note.Text=L("Пункты меню работают как кнопки HUD в графе логики.","Menu items use HUD button events in the graph.");
        };
        mode.SelectionChanged+=(_,_)=>{
            list.SelectedIndex=-1;name.Text=mode.SelectedIndex>0?mode.SelectedItem?.ToString():"";key.Text="";value.Text="1";
        };
        void Command(string caption,Action run)
        {
            var b=new Button{Content=caption,Margin=new Thickness(0,0,6,6)};
            if(caption==L("Редактировать отдельно","Edit separately"))b.Name="HudScreenEdit";
            b.Click+=(_,_)=>run();buttons.Children.Add(b);
        }
        Command(L("+ Новый","+ New"),()=>{list.SelectedIndex=-1;mode.SelectedIndex=0;name.Text="";key.Text="";name.Focus();});
        Command(L("Редактировать отдельно","Edit separately"),async()=>{
            try
            {
                string title=name.Text?.Trim()??"",condition=key.Text?.Trim()??"";
                if(title.Length==0||names.Any(n=>n==title&&n!=list.SelectedItem as string)||
                    condition.Length>0&&!GraphSessionState.IsValidKey(condition)||!int.TryParse(value.Text,out int number))
                {note.Text=L("Проверьте имя, ключ и целое число.","Check name, key and integer.");return;}
                var old=list.SelectedItem as string;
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
                var editor=new HudEditorWindow(WithItems(subset),variables,_projectDirectory,sessionGraph:_sessionGraph,
                    sessionEntities:_sessionEntities,isolatedScreen:true){Title=title};
                if(await editor.ShowDialog<HudDocument?>(dialog) is not {} result)return;
                var edited=result.Texts.Concat(result.Images).Concat(result.Meters).Concat(result.Buttons)
                    .Select(x=>x with{Screen=title,ShowKey=condition.Length==0?null:condition,ShowValue=condition.Length==0?0:number}).ToArray();
                var merged=WithItems(Items.Where(x=>old is null||x.Screen!=old).Concat(edited));
                HudLayout.Validate(merged);_draft=merged;
                Refresh(Array.FindIndex(Items,x=>x.Screen==title));dialog.Close();
            }
            catch(Exception error){note.Text=error.Message;}
        });
        Command(L("Разгруппировать","Ungroup"),()=>{
            if(list.SelectedItem is not string old)return;
            _draft=WithItems(Items.Select(x=>x.Screen==old?x with{Screen=null,ShowKey=null,ShowValue=0}:x));
            Refresh(0);dialog.Close();
        });
        if(names.Length>0)list.SelectedIndex=0;
        await dialog.ShowDialog(this);
    }
}
