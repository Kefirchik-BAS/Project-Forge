using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Preview the exact read-only requirement, current/free input and destination before modifying the graph.</summary>
internal sealed class LockedPortalEditWindow:Window
{
    internal LockedPortalEditWindow(LockedPortalEditShape shape,ForgeSceneEntity entity,PortalRepairWindow.Destination[] targets)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("ScriptLockedPortalEditTitle");Width=980;Height=660;MinWidth=650;MinHeight=420;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var before=shape.Initial;var fields=new StackPanel{Spacing=8};
        void Label(string resource)=>fields.Children.Add(new TextBlock{Text=L(resource),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap});
        Label("ScriptLockedPortalRequired");var required=new TextBox{Name="LockedPortalEditRequired",Text=before.Required.ToString(CultureInfo.InvariantCulture),MaxLength=7};fields.Children.Add(required);
        Label("ScriptObjectiveBlockedText");var hint=new TextBox{Name="LockedPortalEditHint",Text=before.BlockMessage,MaxLength=160,TextWrapping=TextWrapping.Wrap,MinHeight=54};fields.Children.Add(hint);
        Label("ScriptLockedPortalEditDestination");var destination=new ComboBox{Name="LockedPortalEditDestination",ItemsSource=targets,SelectedItem=targets.SingleOrDefault(t=>t.Id==before.Destination),HorizontalAlignment=HorizontalAlignment.Stretch};fields.Children.Add(destination);
        var key=new ComboBox{Name="LockedPortalEditKey",ItemsSource=shape.FreeKeys,SelectedItem=before.Key,HorizontalAlignment=HorizontalAlignment.Stretch};
        if(shape.KeyNode.HasValue){Label("ScriptLockedPortalEditKey");fields.Children.Add(key);}
        var preview=new TextBlock{Name="LockedPortalEditPreview",TextWrapping=TextWrapping.Wrap,FontSize=15};
        var changes=new TextBlock{Name="LockedPortalEditChanges",TextWrapping=TextWrapping.Wrap};
        var stock=new TextBox{Name="LockedPortalPreviewStock",Text="0",MaxLength=11};
        var near=new CheckBox{Name="LockedPortalPreviewNear",Content=L("RecipePortalNear"),IsChecked=true};
        var simulated=new TextBlock{Name="LockedPortalPreviewResult",TextWrapping=TextWrapping.Wrap};
        var simulation=StudioAssetCatalog.Surface(new StackPanel{Spacing=6,Children={
            new TextBlock{Text=L("RecipePreviewOnly"),FontSize=11,TextWrapping=TextWrapping.Wrap},near,
            new TextBlock{Text=shape.CounterKey},stock,simulated}});
        var body=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=5};
        body.Children.Add(StudioDialog.Section(L("RecipeEditSettings"),new ScrollViewer{Content=fields}));
        StudioDialog.Divider(body,1,0,"LockedPortalEditDivider");
        var right=StudioDialog.Section(L("RecipeEditPreview"),new ScrollViewer{Content=new StackPanel{Spacing=8,Children={
            simulation,StudioAssetCatalog.Surface(preview),new TextBlock{Text=L("ScriptBranchEditChanges"),FontWeight=FontWeight.Bold},changes}}});
        Grid.SetColumn(right,2);body.Children.Add(right);
        var status=new TextBlock{Name="LockedPortalEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="LockedPortalEditReset",Content=L("ScriptTimedEditResetLabel")};var cancel=new Button{Name="LockedPortalEditCancel",Content=L("Cancel")};
        var apply=new Button{Name="LockedPortalEditApply",Content=L("DialogueExistingApplyLabel")};
        apply.Classes.Add("primary");
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={reset,cancel,apply}};foreach(var b in new[]{reset,cancel,apply})b.Margin=new Thickness(0,0,8,4);
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(StudioAssetCatalog.Surface(new StackPanel{Spacing=4,Children={new TextBlock{Text=EditorLocalization.Format("ScriptLockedPortalEditIdentity",PortalRepairWindow.Destination.Safe(entity.Name),entity.Id.ToString("D"),shape.CounterKey,shape.Button?.ToString("D")??L("GraphCollectionDeliveryNone")),TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=L("ScriptLockedPortalEditHelp"),TextWrapping=TextWrapping.Wrap}}}));
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=5,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        var ids=targets.Select(t=>t.Id).ToHashSet();
        LockedPortalSettings Draft()=>new(shape.CounterKey,int.TryParse(required.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n)?n:0,hint.Text??"",
            shape.KeyNode.HasValue?key.SelectedItem as string:null,shape.Button,(destination.SelectedItem as PortalRepairWindow.Destination)?.Id??Guid.Empty);
        string Describe(Guid id)=>targets.SingleOrDefault(t=>t.Id==id)?.ToString()??id.ToString("D");
        void Update()
        {
            var values=Draft();bool valid=shape.Accepts(values,ids);int count=shape.ChangedCount(values);
            preview.Text=valid?EditorLocalization.Format("ScriptLockedPortalPreview",string.Join(" / ",new[]{values.Key,shape.Button?.ToString("D")}.OfType<string>()),values.CounterKey,
                values.Required,Describe(values.Destination),values.BlockMessage)+"\n"+shape.NearPrompt(values)+"\n"+shape.FailurePrefix(values)+L("ScriptCompositeEditActual"):L("ScriptLockedPortalInvalid");
            bool stockValid=int.TryParse(stock.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int current);
            simulated.Text=!valid?L("ScriptLockedPortalInvalid"):!stockValid?L("RecipePreviewValueInvalid"):
                near.IsChecked!=true?L("RecipePortalOutside"):current>=values.Required?
                EditorLocalization.Format("RecipePortalArrive",Describe(values.Destination),current):
                shape.FailurePrefix(values)+current.ToString(CultureInfo.CurrentCulture);
            var diff=new List<string>();
            if(values.Required!=before.Required)diff.Add(before.Required+" → "+values.Required);
            if(values.BlockMessage!=before.BlockMessage)diff.Add("− "+before.BlockMessage+"\n+ "+values.BlockMessage);
            if(values.Key!=before.Key)diff.Add(before.Key+" → "+values.Key);
            if(values.Destination!=before.Destination)diff.Add("− "+Describe(before.Destination)+"\n+ "+Describe(values.Destination));
            changes.Text=count==0?L("ScriptTimedEditNoChanges"):string.Join("\n\n",diff);
            apply.IsEnabled=valid&&count>0;status.Text=!valid?L("ScriptLockedPortalInvalid"):count==0?L("ScriptTimedEditNoChanges"):EditorLocalization.Format("ScriptTimedEditCount",count);
        }
        stock.TextChanged+=(_,_)=>Update();near.IsCheckedChanged+=(_,_)=>Update();
        required.TextChanged+=(_,_)=>Update();hint.TextChanged+=(_,_)=>Update();destination.SelectionChanged+=(_,_)=>Update();key.SelectionChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{required.Text=before.Required.ToString(CultureInfo.InvariantCulture);hint.Text=before.BlockMessage;key.SelectedItem=before.Key;destination.SelectedItem=targets.SingleOrDefault(t=>t.Id==before.Destination);Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{if(apply.IsEnabled&&shape.Accepts(Draft(),ids))Close(Draft());else Update();};Update();
    }
}
