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
        Title=L("DialogueExistingTitle");Width=920;Height=690;MinWidth=600;MinHeight=420;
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
        var previewPanel=new StackPanel{Spacing=10,Children={new TextBlock{Text=L("DialogueExistingPreviewLabel"),FontWeight=FontWeight.Bold},
            new Border{Background=new SolidColorBrush(Color.Parse("#283345")),CornerRadius=new CornerRadius(8),Padding=new Thickness(10),Child=preview},
            new TextBlock{Text=L("DialogueExistingChangesLabel"),FontWeight=FontWeight.Bold},differences}};
        var body=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};
        body.Children.Add(new ScrollViewer{Content=fields});var rightScroll=new ScrollViewer{Content=previewPanel};Grid.SetColumn(rightScroll,1);body.Children.Add(rightScroll);
        var status=new TextBlock{Name="DialogueExistingStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="DialogueExistingReset",Content=L("DialogueExistingResetLabel")};
        var cancel=new Button{Name="DialogueExistingCancel",Content=L("Cancel")};
        var apply=new Button{Name="DialogueExistingApply",Content=L("DialogueExistingApplyLabel")};
        var buttons=new WrapPanel{Orientation=Orientation.Horizontal};foreach(var b in new[]{reset,cancel,apply}){b.Margin=new Thickness(0,0,8,4);buttons.Children.Add(b);}
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(new TextBlock{Text=L("DialogueExistingHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.9});
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=6,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        string Value(TextBox box)=>(box.Text??"").Replace("\r\n","\n");
        DialogueGraphText Draft()=>new(Value(welcome),Value(left),Value(right),Value(leftLine),Value(rightLine),Value(leftEnd),Value(rightEnd),outside is null?null:Value(outside),near is null?null:Value(near));
        void Update()
        {
            var result=Draft();var edits=shape.Changes(result);
            string Text(Guid id)=>shape.Preview(id,result);
            preview.Text=(shape.Topology.OutsideCaption is Guid prompt?L("DialogueProximityOutsideLabel")+"\n"+Text(prompt)+"\n\n":"")+(shape.Topology.NearCaption is Guid nearPrompt?L("DialogueInteractionNearLabel")+"\n"+Text(nearPrompt)+"\n\n":"")+L("DialogueExistingOpening")+"\n"+Text(shape.Welcome)+"\n"+Text(shape.Left.Reset)+"  |  "+Text(shape.Right.Reset)+
                "\n\n"+L("DialogueExistingPath1")+"\n"+Text(shape.Left.Selected)+"  |  "+Text(shape.Right.Other)+"\n"+Text(shape.Left.Line)+"\n→ "+Text(shape.Left.Ending)+
                "\n\n"+L("DialogueExistingPath2")+"\n"+Text(shape.Left.Other)+"  |  "+Text(shape.Right.Selected)+"\n"+Text(shape.Right.Line)+"\n→ "+Text(shape.Right.Ending);
            differences.Text=edits.Length==0?L("DialogueExistingNoChanges"):string.Join("\n\n",edits.Select(edit=>"− "+edit.Before+"\n+ "+edit.After));
            apply.IsEnabled=result.IsValid&&edits.Length!=0;
            status.Text=!result.IsValid?L("DialogueCopyInvalid"):edits.Length==0?L("DialogueExistingNoChanges"):EditorLocalization.Format("DialogueExistingCount",edits.Length);
        }
        foreach(var box in new[]{welcome,left,right,leftLine,rightLine,leftEnd,rightEnd})box.TextChanged+=(_,_)=>Update();
        if(outside is not null)outside.TextChanged+=(_,_)=>Update();
        if(near is not null)near.TextChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{if(outside is not null)outside.Text=original.Outside;if(near is not null)near.Text=original.Near;welcome.Text=original.Welcome;left.Text=original.LeftChoice;right.Text=original.RightChoice;leftLine.Text=original.LeftLine;rightLine.Text=original.RightLine;leftEnd.Text=original.LeftEnding;rightEnd.Text=original.RightEnding;Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{var draft=Draft();if(draft.IsValid&&shape.Changes(draft).Length!=0)Close(draft);else Update();};
        Opened+=(_,_)=>welcome.Focus();Update();
    }
}
