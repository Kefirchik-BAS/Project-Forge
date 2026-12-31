using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Review editable inputs and feedback while all binary puzzle identities stay fixed.</summary>
internal sealed class SwitchPuzzleEditWindow:Window
{
    private sealed record Choice(Guid Id,string Label){public override string ToString()=>Label;}
    internal SwitchPuzzleEditWindow(SwitchPuzzleEditShape shape,ForgeSceneManifest scene,ForgeSceneManifest[] targets)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("GraphSwitchPuzzleEditTitle");Width=960;Height=690;MinWidth=650;MinHeight=420;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var before=shape.Initial;var fields=new StackPanel{Spacing=8};
        void Label(string text)=>fields.Children.Add(new TextBlock{Text=L(text),TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold});
        TextBox Input(string resource,string name,string text,int max)
        {
            Label(resource);var box=new TextBox{Name=name,Text=text,MaxLength=max,TextWrapping=TextWrapping.Wrap};fields.Children.Add(box);return box;
        }
        var key=new ComboBox{Name="SwitchPuzzleEditKey",ItemsSource=shape.FreeKeys,SelectedItem=before.Key,HorizontalAlignment=HorizontalAlignment.Stretch};
        if(shape.KeyNode.HasValue){Label("GraphConsumableKey");fields.Children.Add(key);}
        var buttons=SceneHud.Read(scene).Buttons.Where(b=>shape.FreeButtons.Contains(b.Id)).Select(b=>new Choice(b.Id,PortalRepairWindow.Destination.Safe(b.Text)+" · "+b.Id.ToString("D"))).ToArray();
        var button=new ComboBox{Name="SwitchPuzzleEditButton",ItemsSource=buttons,SelectedItem=buttons.SingleOrDefault(b=>b.Id==before.Button),HorizontalAlignment=HorizontalAlignment.Stretch};
        if(shape.ButtonNode.HasValue){Label("GraphConsumableButton");fields.Children.Add(button);}
        var on=Input("GraphSwitchPuzzleOn","SwitchPuzzleEditOn",before.On,160);
        var off=Input("GraphSwitchPuzzleOff","SwitchPuzzleEditOff",before.Off,160);
        var hint=Input("ScriptObjectiveBlockedText","SwitchPuzzleEditHint",before.Hint,160);
        var success=Input("ScriptObjectiveEditSuccess","SwitchPuzzleEditSuccess",before.Success,280);
        var preview=new TextBlock{Name="SwitchPuzzleEditPreview",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="SwitchPuzzleEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var apply=new Button{Name="SwitchPuzzleEditApply",Content=L("DialogueExistingApplyLabel")};
        var cancel=new Button{Name="SwitchPuzzleEditCancel",Content=L("Cancel")};
        var reset=new Button{Name="SwitchPuzzleEditReset",Content=L("ScriptTimedEditResetLabel")};
        bool active=false;
        var toggle=new Button{Name="SwitchPuzzlePreviewToggle",Content=L("RecipeSwitchToggle")};
        var lamp=new Border{Name="SwitchPuzzlePreviewLamp",Width=34,Height=34,CornerRadius=new CornerRadius(17),BorderThickness=new Thickness(1),BorderBrush=Brushes.Gray};
        var lampLabel=new TextBlock{Name="SwitchPuzzlePreviewState",VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
        var gateResult=new TextBlock{Name="SwitchPuzzlePreviewGate",TextWrapping=TextWrapping.Wrap};
        var simulation=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=L("RecipePreviewOnly"),FontSize=11,TextWrapping=TextWrapping.Wrap},toggle,
            new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={lamp,lampLabel}},gateResult}});
        var content=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=5};
        content.Children.Add(StudioDialog.Section(L("RecipeEditSettings"),new ScrollViewer{Content=fields}));
        StudioDialog.Divider(content,1,0,"SwitchPuzzleDivider");
        var right=StudioDialog.Section(L("RecipeEditPreview"),new ScrollViewer{Content=new StackPanel{Spacing=8,Children={
            simulation,StudioAssetCatalog.Surface(preview)}}});Grid.SetColumn(right,2);content.Children.Add(right);
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(StudioAssetCatalog.Surface(new TextBlock{Text=L("GraphSwitchPuzzleEditHelp"),TextWrapping=TextWrapping.Wrap}));
        apply.Classes.Add("primary");Grid.SetRow(content,1);grid.Children.Add(content);
        var footer=new StackPanel{Spacing=5,Children={status,new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={reset,cancel,apply}}}};
        foreach(var b in new[]{reset,cancel,apply})b.Margin=new Thickness(0,0,8,4);
        Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        string Entity(Guid id)=>PortalRepairWindow.Destination.Safe(scene.Entities.Single(e=>e.Id==id).Name)+" · "+id.ToString("D");
        string Outcome()=>shape.Gate.Destination is Guid id?PortalRepairWindow.Destination.Safe(targets.Single(t=>t.SceneId==id).Name)+" · "+id.ToString("D"):L("GraphSwitchPuzzleWin");
        SwitchPuzzleEditValues Draft()=>new(shape.KeyNode.HasValue?key.SelectedItem as string:null,shape.ButtonNode.HasValue?(button.SelectedItem as Choice)?.Id:null,
            on.Text??"",off.Text??"",hint.Text??"",success.Text??"");
        void Update()
        {
            var values=Draft();bool valid=shape.Accepts(values);apply.IsEnabled=valid&&values!=before;
            toggle.IsEnabled=valid;lamp.Background=active?Brushes.Goldenrod:Brush.Parse("#242B36");
            lampLabel.Text=L(active?"RecipeSwitchOn":"RecipeSwitchOff")+" · "+shape.StateKey+" = "+(active?"1":"0");
            gateResult.Text=!valid?L("GraphSwitchPuzzleEditInvalid"):active?values.On+"\n"+values.Success+"\n"+Outcome():
                values.Off+"\n"+shape.Gate.FailurePrefix(new(1,values.Hint,values.Success))+"0";
            preview.Text=EditorLocalization.Format("GraphSwitchPuzzlePreview",Entity(shape.Station),Entity(shape.Lamp),Entity(shape.Gate.Trigger),shape.StateKey,
                string.Join(" / ",new[]{values.Key,values.Button?.ToString("D")}.OfType<string>()),Outcome(),values.On,values.Off,shape.Gate.FailurePrefix(new(1,values.Hint,values.Success)))+
                "\n\n"+shape.Near(values)+"\n"+values.Success+
                "\n\n"+EditorLocalization.Format("GraphSwitchPuzzleEditInputDiff",before.Key??"—",before.Button?.ToString("D")??"—",values.Key??"—",values.Button?.ToString("D")??"—");
            status.Text=!valid?L("GraphSwitchPuzzleEditInvalid"):values==before?L("ScriptTimedEditNoChanges"):L("GraphSwitchPuzzleEditHelp");
        }
        toggle.Click+=(_,_)=>{active=!active;Update();};
        key.SelectionChanged+=(_,_)=>Update();button.SelectionChanged+=(_,_)=>Update();
        foreach(var box in new[]{on,off,hint,success})box.TextChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{key.SelectedItem=before.Key;button.SelectedItem=buttons.SingleOrDefault(b=>b.Id==before.Button);on.Text=before.On;off.Text=before.Off;hint.Text=before.Hint;success.Text=before.Success;Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{if(apply.IsEnabled&&shape.Accepts(Draft()))Close(Draft());};Update();
    }
}
