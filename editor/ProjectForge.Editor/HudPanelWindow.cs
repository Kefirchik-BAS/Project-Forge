using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Review an exact HUD group and its open/close inputs without changing the source scene or graph.</summary>
internal sealed class HudPanelWindow:Window
{
    private sealed record KeyChoice(string? Key,string Label){public override string ToString()=>Label;}
    private sealed record ButtonChoice(Guid? Id,string Label){public override string ToString()=>Label;}
    private sealed record Row(HudText Element,CheckBox Select,Control Card,string SearchText);

    internal HudPanelWindow(ForgeSceneManifest scene,GraphDocument source,HudPanelSettings? edit=null)
    {
        string L(string key)=>EditorLocalization.Get(key);
        string F(string key,params object[] args)=>EditorLocalization.Format(key,args);
        static TextBlock Caption(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control control)=>new(){Spacing=3,Children={Caption(title),control}};
        string Describe(HudText item)=>PortalRepairWindow.Destination.Safe(item.Text)+" · "+item.Id.ToString("D");
        string Kind(HudText item)=>L(item switch{HudButton=>"HudPanelKindButton",HudMeter=>"HudPanelKindMeter",HudImage=>"HudPanelKindImage",_=>"HudPanelKindText"});

        Name="HudPanelWindow";Title=L(edit is null?"HudPanelTitle":"HudPanelEditTitle");Width=1040;Height=740;MinWidth=720;MinHeight=490;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var hud=SceneHud.Read(scene);
        var eligible=edit is null?HudPanelSettings.AvailableElements(scene,source):
            SceneHud.Elements(scene).Where(e=>edit.Elements.Contains(e.Id)).ToArray();
        var keys=new[]{new KeyChoice(null,L("HudPanelNone"))}.Concat((edit is null?HudPanelSettings.AvailableKeys(scene,source):edit.ToggleKey is string existingKey?[existingKey]:Array.Empty<string>()).Select(k=>new KeyChoice(k,k))).ToArray();
        var buttons=edit is null?HudPanelSettings.AvailableButtons(scene,source):
            hud.Buttons.Where(b=>b.Id==edit.OpenButton||b.Id==edit.CloseButton).ToArray();
        var openChoices=new[]{new ButtonChoice(null,L("HudPanelNone"))}.Concat(buttons.Where(b=>!b.HiddenAtStart).Select(b=>new ButtonChoice(b.Id,Describe(b)))).ToArray();
        var closeChoices=new[]{new ButtonChoice(null,L("HudPanelNone"))}.Concat(buttons.Select(b=>new ButtonChoice(b.Id,Describe(b)))).ToArray();
        var key=new ComboBox{Name="HudPanelKey",ItemsSource=keys,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var open=new ComboBox{Name="HudPanelOpen",ItemsSource=openChoices,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var close=new ComboBox{Name="HudPanelClose",ItemsSource=closeChoices,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var initial=new CheckBox{Name="HudPanelInitial",Content=L("HudPanelInitial"),IsChecked=edit?.InitiallyVisible??false};
        if(edit is not null){key.IsEnabled=false;open.IsEnabled=false;close.IsEnabled=false;}
        var search=new TextBox{Name="HudPanelSearch",PlaceholderText=L("HudPanelSearch"),MaxLength=128};
        var count=Caption("");count.Name="HudPanelCount";
        var list=new StackPanel{Spacing=5};
        var rows=eligible.Select(item=>
        {
            string label=Describe(item);
            var select=new CheckBox{Name="HudPanelElement_"+item.Id.ToString("N"),Content=Caption(Kind(item)+" · "+label),IsChecked=edit is not null,IsEnabled=edit is null};
            var details=Caption(item.HiddenAtStart?L("HudPanelAuthoredHidden"):L("HudPanelAuthoredVisible"));
            details.Margin=new Thickness(25,0,0,0);
            var card=StudioAssetCatalog.Surface(new StackPanel{Spacing=2,Children={select,details}});
            list.Children.Add(card);
            return new Row(item,select,card,label+" "+Kind(item)+" "+item.Id.ToString("N"));
        }).ToArray();

        var preview=new HudPreviewCanvas{ReadValue=_=>0};
        var frame=new Border{Background=Brush.Parse("#161F30"),ClipToBounds=true,MinHeight=240,Child=preview};
        var previewToggle=new Button{Name="HudPanelPreviewToggle",HorizontalAlignment=HorizontalAlignment.Stretch};
        var previewState=Caption("");previewState.Name="HudPanelPreviewState";
        var members=new StackPanel{Name="HudPanelPreviewMembers",Spacing=4};
        var status=Caption("");status.Name="HudPanelStatus";
        var apply=new Button{Name="HudPanelApply",Content=L(edit is null?"HudPanelApply":"HudPanelEditApply")};apply.Classes.Add("primary");
        var cancel=new Button{Name="HudPanelCancel",Content=L("Cancel")};

        var fields=new StackPanel{Spacing=8,Children={Caption(L(edit is null?"HudPanelHelp":"HudPanelEditHelp")),
            Field(L("HudPanelKeyLabel"),key),Field(L("HudPanelOpenLabel"),open),Field(L("HudPanelCloseLabel"),close),
            initial,Caption(L(edit is null?"HudPanelMembersHelp":"HudPanelEditMembers")),search,count,list}};
        var previewBody=new StackPanel{Spacing=8,Children={Caption(L("HudPanelPreviewHelp")),previewToggle,previewState,frame,members}};
        var body=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};
        body.Children.Add(new ScrollViewer{Content=fields});
        var right=new ScrollViewer{Content=StudioAssetCatalog.Surface(previewBody)};Grid.SetColumn(right,1);body.Children.Add(right);
        var footer=new StackPanel{Spacing=6,Children={status,new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}}}};
        var layout=new DockPanel{Margin=new Thickness(14),LastChildFill=true};DockPanel.SetDock(footer,Dock.Bottom);layout.Children.Add(footer);layout.Children.Add(body);Content=layout;

        if(edit is not null)
        {
            key.SelectedItem=keys.Single(k=>k.Key==edit.ToggleKey);
            open.SelectedItem=openChoices.Single(b=>b.Id==edit.OpenButton);
            close.SelectedItem=closeChoices.Single(b=>b.Id==edit.CloseButton);
        }
        bool previewOpen=initial.IsChecked==true;
        HudPanelSettings Values()=>new(rows.Where(r=>r.Select.IsChecked==true).Select(r=>r.Element.Id).ToArray(),
            (key.SelectedItem as KeyChoice)?.Key,(open.SelectedItem as ButtonChoice)?.Id,(close.SelectedItem as ButtonChoice)?.Id,
            initial.IsChecked==true);
        bool Available(HudPanelSettings values)=>values.IsValid&&(edit is null?values.SourcesAvailable(scene,source):
            values.Elements.ToHashSet().SetEquals(edit.Elements)&&values.ToggleKey==edit.ToggleKey&&values.OpenButton==edit.OpenButton&&values.CloseButton==edit.CloseButton);
        void Render()
        {
            var values=Values();var selected=values.Elements.ToHashSet();
            // The real HUD geometry and authored visibility of unrelated elements remain unchanged.
            preview.IsElementVisible=id=>selected.Contains(id)?previewOpen:
                !hud.Texts.Concat(hud.Images).Concat(hud.Meters).Concat(hud.Buttons).Any(item=>item.Id==id&&item.HiddenAtStart);
            preview.IsButtonEnabled=id=>!hud.Buttons.Any(b=>b.Id==id&&b.DisabledAtStart);
            preview.RefreshVisibility();
            previewToggle.Content=L(previewOpen?"HudPanelPreviewClose":"HudPanelPreviewOpen");
            previewToggle.IsEnabled=selected.Count>0;
            previewState.Text=L(previewOpen?"HudPanelPreviewOpened":"HudPanelPreviewClosed");
            members.Children.Clear();
            foreach(var row in rows.Where(r=>selected.Contains(r.Element.Id)))
                members.Children.Add(Caption(Kind(row.Element)+" · "+Describe(row.Element)));
        }
        void Refresh()
        {
            var values=Values();var selected=values.Elements.ToHashSet();
            count.Text=F("HudPanelCount",selected.Count,eligible.Length);
            bool valid=Available(values);
            apply.IsEnabled=valid;
            status.Text=selected.Count is <2 or >HudPanelSettings.MaximumElements?L("HudPanelCountInvalid"):
                values.OpenButton is Guid opener&&selected.Contains(opener)?L("HudPanelOpenerInGroup"):
                values.OpenButton.HasValue&&values.OpenButton==values.CloseButton?L("HudPanelInputsDistinct"):
                values.CloseButton is Guid closer&&buttons.Any(b=>b.Id==closer&&b.HiddenAtStart)&&!selected.Contains(closer)?L("HudPanelHiddenCloser"):
                !valid?L("HudPanelInputsInvalid"):L(edit is null?"HudPanelReady":"HudPanelEditReady");
            Render();
        }
        void Filter()
        {
            string[] words=(search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            foreach(var row in rows)row.Card.IsVisible=words.All(word=>row.SearchText.Contains(word,StringComparison.OrdinalIgnoreCase));
        }
        foreach(var row in rows)row.Select.IsCheckedChanged+=(_,_)=>Refresh();
        foreach(var picker in new[]{key,open,close})picker.SelectionChanged+=(_,_)=>Refresh();
        search.PropertyChanged+=(_,args)=>{if(args.Property==TextBox.TextProperty)Filter();};
        initial.IsCheckedChanged+=(_,_)=>{previewOpen=initial.IsChecked==true;Refresh();};
        previewToggle.Click+=(_,_)=>{previewOpen=!previewOpen;Render();};
        apply.Click+=(_,_)=>{var values=Values();if(Available(values))Close(values);else Refresh();};
        cancel.Click+=(_,_)=>Close(null);
        preview.SetDocument(hud);Filter();Refresh();
    }
}
