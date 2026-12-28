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
        Title=L("ScriptBranchEditTitle");Width=850;Height=690;MinWidth=540;MinHeight=420;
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
        var body=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};
        body.Children.Add(new ScrollViewer{Content=fields});
        var right=new ScrollViewer{Content=new StackPanel{Spacing=10,Children={
            new TextBlock{Text=L("ScriptBranchEditPreview"),FontWeight=FontWeight.Bold},
            new Border{Background=new SolidColorBrush(Color.Parse("#283345")),CornerRadius=new CornerRadius(8),Padding=new Thickness(10),Child=preview},
            new TextBlock{Text=L("ScriptBranchEditChanges"),FontWeight=FontWeight.Bold},changes}}};
        Grid.SetColumn(right,1);body.Children.Add(right);
        var header=new TextBlock{Name="BranchEditIdentity",Text=EditorLocalization.Format("ScriptBranchEditIdentity",PortalRepairWindow.Destination.Safe(entity.Name),entity.Id.ToString("D"),shape.StateKey),TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="BranchEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="BranchEditReset",Content=L("ScriptBranchEditReset")};
        var cancel=new Button{Name="BranchEditCancel",Content=L("Cancel")};
        var apply=new Button{Name="BranchEditApply",Content=L("DialogueExistingApplyLabel")};
        var buttons=new WrapPanel{Orientation=Orientation.Horizontal};foreach(var b in new[]{reset,cancel,apply}){b.Margin=new Thickness(0,0,8,4);buttons.Children.Add(b);}
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(new StackPanel{Spacing=4,Children={header,new TextBlock{Text=L("ScriptBranchEditHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.9}}});
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=6,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        BranchConversationEdit Draft()=>new(prompt.Text??"",first.Text??"",second.Text??"",outside.Text??"",unknown.Text??"",firstKey?.SelectedItem as string,secondKey?.SelectedItem as string);
        string Bindings(string? key,Guid? button)=>string.Join(" / ",new[]{key,button?.ToString("D")}.OfType<string>());
        void Update()
        {
            var draft=Draft();var edits=shape.Changes(draft);bool valid=shape.Accepts(draft);
            preview.Text=EditorLocalization.Format("ScriptBranchPreview",shape.StateKey,draft.Prompt,Bindings(draft.FirstKey,shape.FirstButton),draft.First,
                Bindings(draft.SecondKey,shape.SecondButton),draft.Second)+"\n\n"+L("ScriptStagesEditOutside")+": "+draft.Outside+"\n"+L("ScriptBranchEditUnknown")+": "+draft.Unknown;
            changes.Text=edits.Length==0?L("DialogueExistingNoChanges"):string.Join("\n\n",edits.Select(edit=>"− "+edit.Before+"\n+ "+edit.After));
            apply.IsEnabled=valid&&edits.Length>0;
            status.Text=!valid?L("ScriptBranchEditInvalid"):edits.Length==0?L("DialogueExistingNoChanges"):EditorLocalization.Format("ScriptBranchEditCount",edits.Length);
        }
        foreach(var box in new[]{prompt,first,second,outside,unknown})box.TextChanged+=(_,_)=>Update();
        if(firstKey is not null)firstKey.SelectionChanged+=(_,_)=>Update();
        if(secondKey is not null)secondKey.SelectionChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{prompt.Text=original.Prompt;first.Text=original.First;second.Text=original.Second;outside.Text=original.Outside;unknown.Text=original.Unknown;
            if(firstKey is not null)firstKey.SelectedItem=original.FirstKey;if(secondKey is not null)secondKey.SelectedItem=original.SecondKey;Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{var draft=Draft();if(shape.Accepts(draft)&&shape.Changes(draft).Length>0)Close(draft);else Update();};
        Opened+=(_,_)=>prompt.Focus();Update();
    }
}
