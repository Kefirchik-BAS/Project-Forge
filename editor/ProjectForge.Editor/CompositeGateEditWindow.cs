using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Isolated editable thresholds and feedback for an existing AND/OR gate.</summary>
internal sealed class CompositeGateEditWindow:Window
{
    internal CompositeGateEditWindow(CompositeGateEditShape shape,ForgeSceneEntity entity,ForgeSceneManifest[] targets)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("ScriptCompositeEditTitle");Width=980;Height=690;MinWidth=660;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var original=shape.Initial;var fields=new StackPanel{Spacing=8};
        TextBox Input(string name,string label,string value,int limit,bool wrap)
        {
            var box=new TextBox{Name=name,Text=value,MaxLength=limit,TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap,MinHeight=wrap?54:34};
            fields.Children.Add(new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold});fields.Children.Add(box);return box;
        }
        string Number(int n)=>n.ToString(CultureInfo.InvariantCulture);
        string FirstLabel()=>EditorLocalization.Format("ScriptCompositeEditThreshold",shape.FirstKey);
        string SecondLabel()=>EditorLocalization.Format("ScriptCompositeEditThreshold",shape.SecondKey);
        var first=Input("CompositeEditFirst",FirstLabel(),Number(original.FirstThreshold),7,false);
        var second=Input("CompositeEditSecond",SecondLabel(),Number(original.SecondThreshold),7,false);
        var firstHint=original.FirstHint is {} hint?Input("CompositeEditFirstHint",EditorLocalization.Format("ScriptCompositeEditHintFor",shape.FirstKey),hint,160,true):null;
        var secondHint=Input("CompositeEditSecondHint",EditorLocalization.Format(shape.RequireBoth?"ScriptCompositeEditHintFor":"ScriptCompositeEditAnyHint",shape.SecondKey),original.SecondHint,160,true);
        var success=Input("CompositeEditSuccess",L("ScriptCompositeEditSuccess"),original.SuccessText,300,true);
        var preview=new TextBlock{Name="CompositeEditPreview",TextWrapping=TextWrapping.Wrap,FontSize=15};
        var changes=new TextBlock{Name="CompositeEditChanges",TextWrapping=TextWrapping.Wrap};
        var firstMet=new CheckBox{Name="CompositeEditPreviewFirstMet",Content=EditorLocalization.Format("RecipePreviewMet",shape.FirstKey)};
        var secondMet=new CheckBox{Name="CompositeEditPreviewSecondMet",Content=EditorLocalization.Format("RecipePreviewMet",shape.SecondKey)};
        var simulated=new TextBlock{Name="CompositeEditSimulated",TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold};
        var simulation=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=L("RecipePreviewOnly"),FontSize=11,TextWrapping=TextWrapping.Wrap},firstMet,secondMet,simulated
        }});
        var body=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=5};
        body.Children.Add(StudioDialog.Section(L("RecipeEditSettings"),new ScrollViewer{Content=fields}));
        StudioDialog.Divider(body,1,0,"CompositeEditDivider");
        var right=StudioDialog.Section(L("RecipeEditPreview"),new ScrollViewer{Content=new StackPanel{Spacing=8,Children={
            simulation,StudioAssetCatalog.Surface(preview),
            new TextBlock{Text=L("ScriptTimedEditChangesLabel"),FontWeight=FontWeight.Bold},changes}}});
        Grid.SetColumn(right,2);body.Children.Add(right);
        string outcome=shape.Action==ObjectiveGateAction.Win?L("ScriptObjectiveWin"):L("ScriptObjectiveTransition")+" · "+
            PortalRepairWindow.Destination.Safe(targets.Single(s=>s.SceneId==shape.Destination).Name)+" · "+shape.Destination!.Value.ToString("D");
        var header=new TextBlock{Name="CompositeEditIdentity",Text=EditorLocalization.Format("ScriptCompositeEditIdentity",PortalRepairWindow.Destination.Safe(entity.Name),
            entity.Id.ToString("D"),L(shape.RequireBoth?"ScriptCompositeAll":"ScriptCompositeAny"),outcome),TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="CompositeEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="CompositeEditReset",Content=L("ScriptTimedEditResetLabel")};
        var cancel=new Button{Name="CompositeEditCancel",Content=L("Cancel")};
        var apply=new Button{Name="CompositeEditApply",Content=L("DialogueExistingApplyLabel")};
        apply.Classes.Add("primary");var buttons=new WrapPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};foreach(var b in new[]{reset,cancel,apply}){b.Margin=new Thickness(0,0,8,4);buttons.Children.Add(b);}
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(StudioAssetCatalog.Surface(new StackPanel{Spacing=4,Children={header,new TextBlock{Text=L("ScriptCompositeEditHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.9}}}));
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=6,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        int Read(TextBox box)=>int.TryParse(box.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)?value:0;
        CompositeGateEditValues Draft()=>new(Read(first),Read(second),firstHint is null?null:firstHint.Text??"",secondHint.Text??"",success.Text??"");
        void Update()
        {
            var draft=Draft();int count=shape.ChangedCount(draft);
            string condition=EditorLocalization.Format(shape.RequireBoth?"ScriptCompositeEditAllPreview":"ScriptCompositeEditAnyPreview",
                shape.FirstKey,draft.FirstThreshold,shape.SecondKey,draft.SecondThreshold,outcome,draft.SuccessText);
            if(draft.IsValid)
            {
                if(shape.FirstFailure is {} failure&&draft.FirstHint is {} text)condition+="\n"+failure.Prefix(text,shape.FirstKey,draft.FirstThreshold)+L("ScriptCompositeEditActual");
                condition+="\n"+shape.SecondFailure.Prefix(draft.SecondHint,shape.SecondKey,draft.SecondThreshold)+L("ScriptCompositeEditActual");
            }
            preview.Text=draft.IsValid?condition:L("ScriptCompositeEditInvalid");
            bool a=firstMet.IsChecked==true,b=secondMet.IsChecked==true,pass=shape.RequireBoth?a&&b:a||b;
            simulated.Text=!draft.IsValid?L("ScriptCompositeEditInvalid"):pass?L("RecipePreviewPass")+" · "+outcome+"\n"+draft.SuccessText:
                L("RecipePreviewBlocked")+"\n"+(shape.RequireBoth&&!a?draft.FirstHint??draft.SecondHint:draft.SecondHint);
            simulated.Foreground=Brush.Parse(pass&&draft.IsValid?"#A7E7B5":"#FFC28A");
            var diff=new List<string>();
            void Change(string label,int before,int after){if(before!=after)diff.Add(label+": "+before+" → "+after);}
            void TextChange(string label,string? before,string? after){if(before!=after)diff.Add(label+"\n− "+before+"\n+ "+after);}
            Change(FirstLabel(),original.FirstThreshold,draft.FirstThreshold);Change(SecondLabel(),original.SecondThreshold,draft.SecondThreshold);
            if(shape.RequireBoth)TextChange(shape.FirstKey,original.FirstHint,draft.FirstHint);
            TextChange(shape.SecondKey,original.SecondHint,draft.SecondHint);TextChange(L("ScriptCompositeEditSuccess"),original.SuccessText,draft.SuccessText);
            changes.Text=count==0?L("ScriptTimedEditNoChanges"):string.Join("\n\n",diff);
            apply.IsEnabled=draft.IsValid&&count>0;
            status.Text=!draft.IsValid?L("ScriptCompositeEditInvalid"):count==0?L("ScriptTimedEditNoChanges"):EditorLocalization.Format("ScriptTimedEditCount",count);
        }
        firstMet.IsCheckedChanged+=(_,_)=>Update();secondMet.IsCheckedChanged+=(_,_)=>Update();
        foreach(var box in new[]{first,second,secondHint,success})box.TextChanged+=(_,_)=>Update();
        if(firstHint is not null)firstHint.TextChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{first.Text=Number(original.FirstThreshold);second.Text=Number(original.SecondThreshold);if(firstHint is not null)firstHint.Text=original.FirstHint;
            secondHint.Text=original.SecondHint;success.Text=original.SuccessText;Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{var draft=Draft();if(draft.IsValid&&shape.ChangedCount(draft)>0)Close(draft);else Update();};
        Opened+=(_,_)=>first.Focus();Update();
    }
}
