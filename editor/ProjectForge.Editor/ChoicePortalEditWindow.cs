using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Show the exact old and new routing of each preserved choice before changing the graph.</summary>
internal sealed class ChoicePortalEditWindow:Window
{
    internal ChoicePortalEditWindow(ChoicePortalEditShape shape,ForgeSceneEntity entity,PortalRepairWindow.Destination[] targets)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("ScriptChoicePortalEditTitle");Width=980;Height=620;MinWidth=660;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var original=shape.Initial;var fields=new StackPanel{Spacing=8};var searches=new List<TextBox>();
        ComboBox Pick(string name,string label,Guid selected)
        {
            var box=new ComboBox{Name=name,ItemsSource=targets,SelectedItem=targets.SingleOrDefault(t=>t.Id==selected),HorizontalAlignment=HorizontalAlignment.Stretch};
            var search=new TextBox{Name=name+"Search",PlaceholderText=L("ArchiveSearchHint"),MaxLength=180};searches.Add(search);
            fields.Children.Add(new TextBlock{Text=L(label),FontWeight=FontWeight.SemiBold});fields.Children.Add(search);fields.Children.Add(box);
            search.TextChanged+=(_,_)=>{
                var current=box.SelectedItem as PortalRepairWindow.Destination;
                string q=search.Text?.Trim()??"";
                box.ItemsSource=targets.Where(t=>t==current||t.ToString().Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();
                box.SelectedItem=current;
            };
            return box;
        }
        var first=Pick("ChoicePortalEditFirst","ScriptChoicePortalFirst",original.FirstScene);
        var second=Pick("ChoicePortalEditSecond","ScriptChoicePortalSecond",original.SecondScene);
        fields.Children.Add(new TextBlock{Text=L("ScriptChoicePortalBlockLabel"),FontWeight=FontWeight.SemiBold});
        var blocked=new TextBox{Name="ChoicePortalEditBlocked",Text=original.BlockMessage,MaxLength=160,TextWrapping=TextWrapping.Wrap,MinHeight=70,AcceptsReturn=true};
        fields.Children.Add(blocked);
        var preview=new TextBlock{Name="ChoicePortalEditPreview",TextWrapping=TextWrapping.Wrap,FontSize=15};
        var changes=new TextBlock{Name="ChoicePortalEditChanges",TextWrapping=TextWrapping.Wrap};
        var option1=new Button{Name="ChoicePortalPreviewFirst",Content="1"};
        var option2=new Button{Name="ChoicePortalPreviewSecond",Content="2"};
        var optionOther=new Button{Name="ChoicePortalPreviewOther",Content=L("RecipePreviewOther")};
        var selectedRoute=new TextBlock{Name="ChoicePortalPreviewRoute",TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold};
        int simulated=1;
        var simulation=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=L("RecipePreviewOnly"),FontSize=11,TextWrapping=TextWrapping.Wrap},
            new WrapPanel{Children={option1,option2,optionOther}},selectedRoute
        }});
        var body=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=5};body.Children.Add(StudioDialog.Section(L("RecipeEditSettings"),new ScrollViewer{Content=fields}));
        StudioDialog.Divider(body,1,0,"ChoicePortalEditDivider");
        var right=StudioDialog.Section(L("RecipeEditPreview"),new ScrollViewer{Content=new StackPanel{Spacing=8,Children={
            simulation,StudioAssetCatalog.Surface(preview),
            new TextBlock{Text=L("ScriptTimedEditChangesLabel"),FontWeight=FontWeight.Bold},changes}}});
        Grid.SetColumn(right,2);body.Children.Add(right);
        var header=new TextBlock{Name="ChoicePortalEditIdentity",Text=EditorLocalization.Format("ScriptChoicePortalEditIdentity",PortalRepairWindow.Destination.Safe(entity.Name),entity.Id.ToString("D"),shape.ChoiceKey),TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="ChoicePortalEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="ChoicePortalEditReset",Content=L("ScriptTimedEditResetLabel")};
        var cancel=new Button{Name="ChoicePortalEditCancel",Content=L("Cancel")};
        var apply=new Button{Name="ChoicePortalEditApply",Content=L("DialogueExistingApplyLabel")};
        apply.Classes.Add("primary");var buttons=new WrapPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};foreach(var b in new[]{reset,cancel,apply}){b.Margin=new Thickness(0,0,8,4);buttons.Children.Add(b);}
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(StudioAssetCatalog.Surface(new StackPanel{Spacing=4,Children={header,new TextBlock{Text=L("ScriptChoicePortalEditHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.9}}}));
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=6,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        var ids=targets.Select(t=>t.Id).ToHashSet();
        ChoicePortalSettings Draft()=>new(shape.ChoiceKey,(first.SelectedItem as PortalRepairWindow.Destination)?.Id??Guid.Empty,
            (second.SelectedItem as PortalRepairWindow.Destination)?.Id??Guid.Empty,blocked.Text??"");
        string Describe(Guid id)=>targets.SingleOrDefault(t=>t.Id==id)?.ToString()??id.ToString("D");
        void Update()
        {
            var draft=Draft();int count=shape.ChangedCount(draft);bool valid=draft.TargetsValid(ids);
            selectedRoute.Text=!valid?L("ScriptChoicePortalInvalid"):simulated switch{1=>L("ScriptChoicePortalFirst")+" → "+Describe(draft.FirstScene),2=>L("ScriptChoicePortalSecond")+" → "+Describe(draft.SecondScene),_=>L("RecipePreviewBlocked")+" · "+draft.BlockMessage};
            preview.Text=valid?EditorLocalization.Format("ScriptChoicePortalPreview",shape.ChoiceKey,Describe(draft.FirstScene),Describe(draft.SecondScene),draft.BlockMessage):L("ScriptChoicePortalInvalid");
            var diff=new List<string>();
            if(draft.FirstScene!=original.FirstScene)diff.Add(L("ScriptChoicePortalFirst")+"\n− "+Describe(original.FirstScene)+"\n+ "+Describe(draft.FirstScene));
            if(draft.SecondScene!=original.SecondScene)diff.Add(L("ScriptChoicePortalSecond")+"\n− "+Describe(original.SecondScene)+"\n+ "+Describe(draft.SecondScene));
            if(draft.BlockMessage!=original.BlockMessage)diff.Add("− "+original.BlockMessage+"\n+ "+draft.BlockMessage);
            changes.Text=count==0?L("ScriptTimedEditNoChanges"):string.Join("\n\n",diff);
            apply.IsEnabled=valid&&count>0;
            status.Text=!valid?L("ScriptChoicePortalInvalid"):count==0?L("ScriptTimedEditNoChanges"):EditorLocalization.Format("ScriptTimedEditCount",count);
        }
        option1.Click+=(_,_)=>{simulated=1;Update();};option2.Click+=(_,_)=>{simulated=2;Update();};optionOther.Click+=(_,_)=>{simulated=0;Update();};
        first.SelectionChanged+=(_,_)=>Update();second.SelectionChanged+=(_,_)=>Update();blocked.TextChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{foreach(var search in searches)search.Text="";first.ItemsSource=targets;second.ItemsSource=targets;first.SelectedItem=targets.SingleOrDefault(t=>t.Id==original.FirstScene);second.SelectedItem=targets.SingleOrDefault(t=>t.Id==original.SecondScene);blocked.Text=original.BlockMessage;Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{var draft=Draft();if(draft.TargetsValid(ids)&&shape.ChangedCount(draft)>0)Close(draft);else Update();};
        Update();
    }
}
