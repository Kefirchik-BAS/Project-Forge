using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Isolated re-edit window for an exact existing single-decision recipe.</summary>
internal sealed class BranchConversationEditWindow:Window
{
    internal BranchConversationEditWindow(BranchConversationEditShape shape,ForgeSceneEntity entity)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("ScriptBranchEditTitle");Width=980;Height=690;MinWidth=660;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var original=shape.Initial;var fields=new StackPanel{Spacing=8};
        TextBox Input(string name,string label,string value)
        {
            var box=new TextBox{Name=name,Text=value,MaxLength=160,TextWrapping=TextWrapping.Wrap,MinHeight=44};
            fields.Children.Add(new TextBlock{Text=L(label),FontWeight=FontWeight.SemiBold});fields.Children.Add(box);return box;
        }
        ComboBox? KeyInput(string name,string? key,Guid? button)
        {
            fields.Children.Add(new TextBlock{Text=L("GraphConsumableKey"),FontWeight=FontWeight.SemiBold});
            ComboBox? box=null;
            if(key is null)fields.Children.Add(new TextBlock{Text=L("GraphConsumableNoKey"),Opacity=.8});
            else
            {
                box=new ComboBox{Name=name,ItemsSource=shape.FreeKeys,SelectedItem=key,HorizontalAlignment=HorizontalAlignment.Stretch};
                fields.Children.Add(box);
            }
            fields.Children.Add(new TextBlock{Text=L("GraphConsumableButton")+": "+(button?.ToString("D")??L("GraphConsumableNoButton")),TextWrapping=TextWrapping.Wrap,Opacity=.8});
            return box;
        }
        var prompt=Input("BranchEditPrompt","ScriptBranchPromptLabel",original.Prompt);
        var first=Input("BranchEditFirst","ScriptBranchFirst",original.First);
        var firstKey=KeyInput("BranchEditKey1",original.FirstKey,shape.FirstButton);
        var second=Input("BranchEditSecond","ScriptBranchSecond",original.Second);
        var secondKey=KeyInput("BranchEditKey2",original.SecondKey,shape.SecondButton);
        var outside=Input("BranchEditOutside","ScriptStagesEditOutside",original.Outside);
        var unknown=Input("BranchEditUnknown","ScriptBranchEditUnknown",original.Unknown);
        var preview=new TextBlock{Name="BranchEditPreview",TextWrapping=TextWrapping.Wrap,FontSize=15};
        var changes=new TextBlock{Name="BranchEditChanges",TextWrapping=TextWrapping.Wrap};
        var playerPrompt=new TextBlock{Name="BranchEditPlayerPrompt",TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold};
        var firstChoice=new Button{Name="BranchEditPreviewFirst",HorizontalAlignment=HorizontalAlignment.Stretch};
        var secondChoice=new Button{Name="BranchEditPreviewSecond",HorizontalAlignment=HorizontalAlignment.Stretch};
        var outsideChoice=new Button{Name="BranchEditPreviewOutside",Content=L("ScriptStagesEditOutside"),HorizontalAlignment=HorizontalAlignment.Stretch};
        var unknownChoice=new Button{Name="BranchEditPreviewUnknown",Content=L("ScriptBranchEditUnknown"),HorizontalAlignment=HorizontalAlignment.Stretch};
        var response=new TextBlock{Name="BranchEditPlayerResponse",TextWrapping=TextWrapping.Wrap};
        int selectedChoice=-1;
        var simulation=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            playerPrompt,firstChoice,secondChoice,
            new WrapPanel{Children={outsideChoice,unknownChoice}},response
        }});
        var body=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=5};
        body.Children.Add(StudioDialog.Section(L("RecipeEditSettings"),new ScrollViewer{Content=fields}));
        StudioDialog.Divider(body,1,0,"BranchEditDivider");
        var right=StudioDialog.Section(L("RecipeEditPreview"),new ScrollViewer{Content=new StackPanel{Spacing=8,Children={
            new TextBlock{Text=L("RecipePreviewOnly"),TextWrapping=TextWrapping.Wrap,FontSize=11},
            simulation,StudioAssetCatalog.Surface(preview),
            new TextBlock{Text=L("ScriptBranchEditChanges"),FontWeight=FontWeight.Bold},changes}}});
        Grid.SetColumn(right,2);body.Children.Add(right);
        var header=new TextBlock{Name="BranchEditIdentity",Text=EditorLocalization.Format("ScriptBranchEditIdentity",PortalRepairWindow.Destination.Safe(entity.Name),entity.Id.ToString("D"),shape.StateKey),TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="BranchEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="BranchEditReset",Content=L("ScriptBranchEditReset")};
        var cancel=new Button{Name="BranchEditCancel",Content=L("Cancel")};
        var apply=new Button{Name="BranchEditApply",Content=L("DialogueExistingApplyLabel")};
        apply.Classes.Add("primary");var buttons=new WrapPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};foreach(var b in new[]{reset,cancel,apply}){b.Margin=new Thickness(0,0,8,4);buttons.Children.Add(b);}
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(StudioAssetCatalog.Surface(new StackPanel{Spacing=4,Children={header,new TextBlock{Text=L("ScriptBranchEditHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.9}}}));
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=6,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        BranchConversationEdit Draft()=>new(prompt.Text??"",first.Text??"",second.Text??"",outside.Text??"",unknown.Text??"",firstKey?.SelectedItem as string,secondKey?.SelectedItem as string);
        string Bindings(string? key,Guid? button)=>string.Join(" / ",new[]{key,button?.ToString("D")}.OfType<string>());
        void Update()
        {
            var draft=Draft();var edits=shape.Changes(draft);bool valid=shape.Accepts(draft);
            playerPrompt.Text=draft.Prompt;
            firstChoice.Content=new TextBlock{Text=L("ScriptBranchFirst")+" · "+Bindings(draft.FirstKey,shape.FirstButton),TextWrapping=TextWrapping.Wrap};
            secondChoice.Content=new TextBlock{Text=L("ScriptBranchSecond")+" · "+Bindings(draft.SecondKey,shape.SecondButton),TextWrapping=TextWrapping.Wrap};
            response.Text=selectedChoice switch{0=>draft.First,1=>draft.Second,2=>draft.Outside,3=>draft.Unknown,_=>L("RecipePreviewChoose")};
            preview.Text=EditorLocalization.Format("ScriptBranchPreview",shape.StateKey,draft.Prompt,Bindings(draft.FirstKey,shape.FirstButton),draft.First,
                Bindings(draft.SecondKey,shape.SecondButton),draft.Second)+"\n\n"+L("ScriptStagesEditOutside")+": "+draft.Outside+"\n"+L("ScriptBranchEditUnknown")+": "+draft.Unknown;
            changes.Text=edits.Length==0?L("DialogueExistingNoChanges"):string.Join("\n\n",edits.Select(edit=>"− "+edit.Before+"\n+ "+edit.After));
            apply.IsEnabled=valid&&edits.Length>0;
            status.Text=!valid?L("ScriptBranchEditInvalid"):edits.Length==0?L("DialogueExistingNoChanges"):EditorLocalization.Format("ScriptBranchEditCount",edits.Length);
        }
        firstChoice.Click+=(_,_)=>{selectedChoice=0;Update();};secondChoice.Click+=(_,_)=>{selectedChoice=1;Update();};
        outsideChoice.Click+=(_,_)=>{selectedChoice=2;Update();};unknownChoice.Click+=(_,_)=>{selectedChoice=3;Update();};
        foreach(var box in new[]{prompt,first,second,outside,unknown})box.TextChanged+=(_,_)=>Update();
        if(firstKey is not null)firstKey.SelectionChanged+=(_,_)=>Update();
        if(secondKey is not null)secondKey.SelectionChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{prompt.Text=original.Prompt;first.Text=original.First;second.Text=original.Second;outside.Text=original.Outside;unknown.Text=original.Unknown;
            if(firstKey is not null)firstKey.SelectedItem=original.FirstKey;if(secondKey is not null)secondKey.SelectedItem=original.SecondKey;Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{var draft=Draft();if(shape.Accepts(draft)&&shape.Changes(draft).Length>0)Close(draft);else Update();};
        Opened+=(_,_)=>prompt.Focus();Update();
    }
}
