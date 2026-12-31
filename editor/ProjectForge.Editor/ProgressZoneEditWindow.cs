using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Isolated editable cap, rate, interval and feedback, with exact safe-add preview.</summary>
internal sealed class ProgressZoneEditWindow:Window
{
    internal ProgressZoneEditWindow(ProgressZoneEditShape shape,ForgeSceneEntity entity)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("ScriptProgressEditTitle");Width=980;Height=690;MinWidth=650;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var original=shape.Initial;var fields=new StackPanel{Spacing=8};
        TextBox Input(string name,string label,string value,int limit,bool wrap)
        {
            var box=new TextBox{Name=name,Text=value,MaxLength=limit,TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap,MinHeight=wrap?44:34};
            fields.Children.Add(new TextBlock{Text=label,FontWeight=FontWeight.SemiBold});fields.Children.Add(box);return box;
        }
        string Number(int n)=>n.ToString(CultureInfo.InvariantCulture);
        var target=Input("ProgressEditTarget",L("ScriptProgressTarget"),Number(original.Target),7,false);
        var gain=Input("ProgressEditGain",L("ScriptProgressGain"),Number(original.Gain),7,false);
        var interval=Input("ProgressEditInterval",L("ScriptProgressInterval"),Number(original.IntervalTicks),4,false);
        var enter=Input("ProgressEditEnter",L("ScriptProgressEnter"),original.EnterText,160,true);
        var already=Input("ProgressEditAlready",L("ScriptProgressEditAlready"),original.AlreadyText,160,true);
        var complete=Input("ProgressEditComplete",L("ScriptProgressComplete"),original.CompleteText,160,true);
        var preview=new TextBlock{Name="ProgressEditPreview",TextWrapping=TextWrapping.Wrap,FontSize=15};
        var changes=new TextBlock{Name="ProgressEditChanges",TextWrapping=TextWrapping.Wrap};
        var stock=new TextBox{Name="ProgressEditPreviewStock",Text="0",MaxLength=11};
        var inside=new CheckBox{Name="ProgressEditPreviewInside",Content=L("RecipeProgressInside"),IsChecked=true};
        var step=new Button{Name="ProgressEditPreviewStep",Content=L("RecipeProgressStep")};
        var simulated=new TextBlock{Name="ProgressEditSimulation",TextWrapping=TextWrapping.Wrap};
        var simulation=StudioAssetCatalog.Surface(new StackPanel{Spacing=6,Children={
            new TextBlock{Text=L("RecipePreviewOnly"),FontSize=11,TextWrapping=TextWrapping.Wrap},inside,
            new TextBlock{Text=shape.CounterKey},stock,step,simulated}});
        var body=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=5};
        body.Children.Add(StudioDialog.Section(L("RecipeEditSettings"),new ScrollViewer{Content=fields}));
        StudioDialog.Divider(body,1,0,"ProgressEditDivider");
        var right=StudioDialog.Section(L("RecipeEditPreview"),new ScrollViewer{Content=new StackPanel{Spacing=8,Children={
            simulation,StudioAssetCatalog.Surface(preview),new TextBlock{Text=L("ScriptTimedEditChangesLabel"),FontWeight=FontWeight.Bold},changes}}});
        Grid.SetColumn(right,2);body.Children.Add(right);
        var header=new TextBlock{Name="ProgressEditIdentity",Text=EditorLocalization.Format("ScriptProgressEditIdentity",PortalRepairWindow.Destination.Safe(entity.Name),
            entity.Id.ToString("D"),shape.CounterKey),TextWrapping=TextWrapping.Wrap};
        var help=new TextBlock{Text=L("ScriptProgressEditHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.9};
        var other=new TextBlock{Name="ProgressEditOtherWriters",IsVisible=shape.OtherWrites>0,Text=EditorLocalization.Format("ScriptProgressEditOtherWriters",shape.OtherWrites),
            TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var status=new TextBlock{Name="ProgressEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="ProgressEditReset",Content=L("ScriptTimedEditResetLabel")};
        var cancel=new Button{Name="ProgressEditCancel",Content=L("Cancel")};
        var apply=new Button{Name="ProgressEditApply",Content=L("DialogueExistingApplyLabel")};
        apply.Classes.Add("primary");
        var buttons=new WrapPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};foreach(var b in new[]{reset,cancel,apply}){b.Margin=new Thickness(0,0,8,4);buttons.Children.Add(b);}
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(StudioAssetCatalog.Surface(new StackPanel{Spacing=4,Children={header,help,other}}));
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=6,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        int Read(TextBox box)=>int.TryParse(box.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)?value:0;
        ProgressZoneEditValues Draft()=>new(Read(target),Read(gain),Read(interval),enter.Text??"",already.Text??"",complete.Text??"");
        // Model one due global tick only; entering or leaving the zone does not change the stored value.
        int NextValue(ProgressZoneEditValues draft,int value)=>inside.IsChecked!=true||value>=draft.Target?value:
            value<=draft.Target-draft.Gain?value+draft.Gain:draft.Target;
        void Update()
        {
            var draft=Draft();int count=shape.ChangedCount(draft);
            preview.Text=draft.IsValid?EditorLocalization.Format("ScriptProgressEditPreview",draft.Target,draft.Gain,draft.IntervalTicks,
                (draft.IntervalTicks/60d).ToString("0.##",CultureInfo.CurrentCulture),draft.Target-draft.Gain,draft.EnterText,draft.AlreadyText,draft.CompleteText):L("ScriptProgressEditInvalid");
            bool currentValid=int.TryParse(stock.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int current);
            step.IsEnabled=draft.IsValid&&currentValid&&inside.IsChecked==true&&current<draft.Target;
            int next=draft.IsValid&&currentValid?NextValue(draft,current):current;
            simulated.Text=!draft.IsValid?L("ScriptProgressEditInvalid"):!currentValid?L("RecipePreviewValueInvalid"):
                EditorLocalization.Format("RecipeProgressValue",current,next)+"\n"+
                (inside.IsChecked!=true?L("RecipePortalOutside"):current>=draft.Target?draft.AlreadyText:next>=draft.Target?draft.CompleteText:draft.EnterText);
            var diff=new List<string>();
            void Change(string label,int before,int after){if(before!=after)diff.Add(L(label)+": "+before+" → "+after);}
            void TextChange(string label,string before,string after){if(before!=after)diff.Add(L(label)+"\n− "+before+"\n+ "+after);}
            Change("ScriptProgressTarget",original.Target,draft.Target);Change("ScriptProgressGain",original.Gain,draft.Gain);
            Change("ScriptProgressInterval",original.IntervalTicks,draft.IntervalTicks);
            TextChange("ScriptProgressEnter",original.EnterText,draft.EnterText);TextChange("ScriptProgressEditAlready",original.AlreadyText,draft.AlreadyText);
            TextChange("ScriptProgressComplete",original.CompleteText,draft.CompleteText);
            changes.Text=count==0?L("ScriptTimedEditNoChanges"):string.Join("\n\n",diff);
            apply.IsEnabled=draft.IsValid&&count>0;
            status.Text=!draft.IsValid?L("ScriptProgressEditInvalid"):count==0?L("ScriptTimedEditNoChanges"):EditorLocalization.Format("ScriptTimedEditCount",count);
        }
        stock.TextChanged+=(_,_)=>Update();inside.IsCheckedChanged+=(_,_)=>Update();
        step.Click+=(_,_)=>{var draft=Draft();if(draft.IsValid&&int.TryParse(stock.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int current))
            stock.Text=Number(NextValue(draft,current));Update();};
        foreach(var box in new[]{target,gain,interval,enter,already,complete})box.TextChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{target.Text=Number(original.Target);gain.Text=Number(original.Gain);interval.Text=Number(original.IntervalTicks);
            enter.Text=original.EnterText;already.Text=original.AlreadyText;complete.Text=original.CompleteText;Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{var draft=Draft();if(draft.IsValid&&shape.ChangedCount(draft)>0)Close(draft);else Update();};
        Opened+=(_,_)=>target.Focus();Update();
    }
}
