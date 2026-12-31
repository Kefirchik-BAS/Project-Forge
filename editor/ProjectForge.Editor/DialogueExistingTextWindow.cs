using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Isolated editable text draft and exact two-branch playback preview; never writes graph or scene files.</summary>
internal sealed class DialogueExistingTextWindow : Window
{
    internal DialogueExistingTextWindow(DialogueTextShape shape)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("DialogueExistingTitle");Width=1020;Height=730;MinWidth=660;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var original=shape.Initial;
        var fields=new StackPanel{Spacing=8};
        TextBox Input(string name,string label,string value,int limit,bool multiline)
        {
            var box=new TextBox{Name=name,Text=value,MaxLength=limit,AcceptsReturn=multiline,
                TextWrapping=multiline?TextWrapping.Wrap:TextWrapping.NoWrap,MinHeight=multiline?66:34};
            fields.Children.Add(new TextBlock{Text=L(label)+" · "+limit,FontWeight=FontWeight.SemiBold});fields.Children.Add(box);return box;
        }
        var outside=original.Outside is { } outsideText?Input("DialogueExistingOutside","DialogueProximityOutsideLabel",outsideText,DialogueLabCopy.LineLimit,true):null;
        var near=original.Near is { } nearText?Input("DialogueExistingNear","DialogueInteractionNearLabel",nearText,DialogueLabCopy.LineLimit,true):null;
        var welcome=Input("DialogueExistingWelcome","DialogueCopyWelcomeLabel",original.Welcome,DialogueLabCopy.LineLimit,true);
        var left=Input("DialogueExistingLeftChoice","DialogueCopyLeftChoiceLabel",original.LeftChoice,DialogueLabCopy.ChoiceLimit,false);
        var leftLine=Input("DialogueExistingLeftLine","DialogueCopyLeftLineLabel",original.LeftLine,DialogueLabCopy.LineLimit,true);
        var leftEnd=Input("DialogueExistingLeftEnding","DialogueCopyLeftEndingLabel",original.LeftEnding,DialogueLabCopy.LineLimit,true);
        var right=Input("DialogueExistingRightChoice","DialogueCopyRightChoiceLabel",original.RightChoice,DialogueLabCopy.ChoiceLimit,false);
        var rightLine=Input("DialogueExistingRightLine","DialogueCopyRightLineLabel",original.RightLine,DialogueLabCopy.LineLimit,true);
        var rightEnd=Input("DialogueExistingRightEnding","DialogueCopyRightEndingLabel",original.RightEnding,DialogueLabCopy.LineLimit,true);
        var preview=new TextBlock{Name="DialogueExistingPreview",TextWrapping=TextWrapping.Wrap,FontSize=15};
        var differences=new TextBlock{Name="DialogueExistingChanges",TextWrapping=TextWrapping.Wrap,Opacity=.9};
        int phase=original.Outside is null?0:-1;
        var enter=new Button{Name="DialogueTextPreviewEnter",Content=L("RecipeDialogueEnter"),IsVisible=outside is not null};
        var leave=new Button{Name="DialogueTextPreviewLeave",Content=L("RecipeDialogueLeave"),IsVisible=outside is not null};
        var interact=new Button{Name="DialogueTextPreviewInteract",Content=shape.Topology.InteractionKey??L("RecipeDialogueInteract"),IsVisible=near is not null};
        var firstChoice=new TextBlock{MaxWidth=220,TextWrapping=TextWrapping.Wrap};
        var secondChoice=new TextBlock{MaxWidth=220,TextWrapping=TextWrapping.Wrap};
        var chooseLeft=new Button{Name="DialogueTextPreviewLeft",Content=firstChoice};
        var chooseRight=new Button{Name="DialogueTextPreviewRight",Content=secondChoice};
        var advance=new Button{Name="DialogueTextPreviewNext",Content=L("RecipeDialogueNext")};
        var restart=new Button{Name="DialogueTextPreviewRestart",Content=L("RecipeTimedReset")};
        var simulated=new TextBlock{Name="DialogueTextPreviewCaption",FontSize=16,TextWrapping=TextWrapping.Wrap};
        var branchLabels=new TextBlock{Name="DialogueTextPreviewChoices",TextWrapping=TextWrapping.Wrap};
        var simulation=StudioAssetCatalog.Surface(new StackPanel{Spacing=6,Children={
            new TextBlock{Text=L("RecipePreviewOnly"),FontSize=11,TextWrapping=TextWrapping.Wrap},
            new WrapPanel{Children={enter,leave,interact}},simulated,
            new WrapPanel{Children={chooseLeft,chooseRight,advance,restart}},branchLabels}});
        var previewPanel=new StackPanel{Spacing=8,Children={simulation,StudioAssetCatalog.Surface(preview),
            new TextBlock{Text=L("DialogueExistingChangesLabel"),FontWeight=FontWeight.Bold},differences}};
        var body=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=5};
        body.Children.Add(StudioDialog.Section(L("RecipeEditSettings"),new ScrollViewer{Content=fields}));
        StudioDialog.Divider(body,1,0,"DialogueTextDivider");
        var rightScroll=StudioDialog.Section(L("RecipeEditPreview"),new ScrollViewer{Content=previewPanel});Grid.SetColumn(rightScroll,2);body.Children.Add(rightScroll);
        var status=new TextBlock{Name="DialogueExistingStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="DialogueExistingReset",Content=L("DialogueExistingResetLabel")};
        var cancel=new Button{Name="DialogueExistingCancel",Content=L("Cancel")};
        var apply=new Button{Name="DialogueExistingApply",Content=L("DialogueExistingApplyLabel")};
        apply.Classes.Add("primary");
        var buttons=new WrapPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};foreach(var b in new[]{reset,cancel,apply}){b.Margin=new Thickness(0,0,8,4);buttons.Children.Add(b);}
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(StudioAssetCatalog.Surface(new TextBlock{Text=L("DialogueExistingHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.9}));
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=6,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        string Value(TextBox box)=>(box.Text??"").Replace("\r\n","\n");
        DialogueGraphText Draft()=>new(Value(welcome),Value(left),Value(right),Value(leftLine),Value(rightLine),Value(leftEnd),Value(rightEnd),outside is null?null:Value(outside),near is null?null:Value(near));
        void Update()
        {
            var result=Draft();var edits=shape.Changes(result);
            string Text(Guid id)=>shape.Preview(id,result);
            enter.IsEnabled=result.IsValid&&phase==-1;leave.IsEnabled=result.IsValid&&phase!=-1;
            interact.IsEnabled=result.IsValid&&phase==-2;chooseLeft.IsEnabled=chooseRight.IsEnabled=result.IsValid&&phase==0;
            advance.IsEnabled=result.IsValid&&phase is 1 or 2;restart.IsEnabled=result.IsValid&&phase>=0;
            firstChoice.Text=Text(shape.Left.Reset);secondChoice.Text=Text(shape.Right.Reset);
            simulated.Text=!result.IsValid?L("DialogueCopyInvalid"):phase switch{
                -1=>result.Outside??"", -2=>result.Near??"", 1=>Text(shape.Left.Line),2=>Text(shape.Right.Line),
                3=>Text(shape.Left.Ending),4=>Text(shape.Right.Ending),_=>Text(shape.Welcome)};
            branchLabels.Text=phase switch{1 or 3=>Text(shape.Left.Selected)+"  |  "+Text(shape.Right.Other),
                2 or 4=>Text(shape.Left.Other)+"  |  "+Text(shape.Right.Selected),0=>Text(shape.Left.Reset)+"  |  "+Text(shape.Right.Reset),_=>""};
            preview.Text=(shape.Topology.OutsideCaption is Guid prompt?L("DialogueProximityOutsideLabel")+"\n"+Text(prompt)+"\n\n":"")+(shape.Topology.NearCaption is Guid nearPrompt?L("DialogueInteractionNearLabel")+"\n"+Text(nearPrompt)+"\n\n":"")+L("DialogueExistingOpening")+"\n"+Text(shape.Welcome)+"\n"+Text(shape.Left.Reset)+"  |  "+Text(shape.Right.Reset)+
                "\n\n"+L("DialogueExistingPath1")+"\n"+Text(shape.Left.Selected)+"  |  "+Text(shape.Right.Other)+"\n"+Text(shape.Left.Line)+"\n→ "+Text(shape.Left.Ending)+
                "\n\n"+L("DialogueExistingPath2")+"\n"+Text(shape.Left.Other)+"  |  "+Text(shape.Right.Selected)+"\n"+Text(shape.Right.Line)+"\n→ "+Text(shape.Right.Ending);
            differences.Text=edits.Length==0?L("DialogueExistingNoChanges"):string.Join("\n\n",edits.Select(edit=>"− "+edit.Before+"\n+ "+edit.After));
            apply.IsEnabled=result.IsValid&&edits.Length!=0;
            status.Text=!result.IsValid?L("DialogueCopyInvalid"):edits.Length==0?L("DialogueExistingNoChanges"):EditorLocalization.Format("DialogueExistingCount",edits.Length);
        }
        enter.Click+=(_,_)=>{if(enter.IsEnabled)phase=near is null?0:-2;Update();};
        leave.Click+=(_,_)=>{if(leave.IsEnabled)phase=-1;Update();};
        interact.Click+=(_,_)=>{if(interact.IsEnabled)phase=0;Update();};
        chooseLeft.Click+=(_,_)=>{if(chooseLeft.IsEnabled)phase=1;Update();};
        chooseRight.Click+=(_,_)=>{if(chooseRight.IsEnabled)phase=2;Update();};
        advance.Click+=(_,_)=>{if(advance.IsEnabled)phase+=2;Update();};
        restart.Click+=(_,_)=>{if(restart.IsEnabled)phase=0;Update();};
        foreach(var box in new[]{welcome,left,right,leftLine,rightLine,leftEnd,rightEnd})box.TextChanged+=(_,_)=>Update();
        if(outside is not null)outside.TextChanged+=(_,_)=>Update();
        if(near is not null)near.TextChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{if(outside is not null)outside.Text=original.Outside;if(near is not null)near.Text=original.Near;welcome.Text=original.Welcome;left.Text=original.LeftChoice;right.Text=original.RightChoice;leftLine.Text=original.LeftLine;rightLine.Text=original.RightLine;leftEnd.Text=original.LeftEnding;rightEnd.Text=original.RightEnding;Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{var draft=Draft();if(draft.IsValid&&shape.Changes(draft).Length!=0)Close(draft);else Update();};
        Opened+=(_,_)=>welcome.Focus();Update();
    }
}
