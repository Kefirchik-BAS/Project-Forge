using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _craftingEditButton;

    /// <summary>Expose only recognized existing crafting paths, with exact selection when multiple exist.</summary>
    private void AddCraftingEditButton(WrapPanel toolbar)
    {
        _craftingEditButton=MakeButton("ScriptCraftEditButton",OpenCraftingEdit);
        _craftingEditButton.Name="GraphCraftingEditButton";toolbar.Children.Add(_craftingEditButton);
        ToolTip.SetTip(_craftingEditButton,T("ScriptCraftEditHelp"));
    }

    private void RefreshCraftingEditButton()
    {
        if(_craftingEditButton is not null)_craftingEditButton.IsVisible=_draft.CraftingEdits(_scene).Length>0;
    }

    private async void OpenCraftingEdit()
    {
        if(_saving)return;
        var shapes=_draft.CraftingEdits(_scene);
        var shape=_selected is Guid id?shapes.SingleOrDefault(s=>s.Nodes.Contains(id)):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("ScriptCraftEditChoose");return;}
        var entity=_scene.Entities.SingleOrDefault(e=>e.Id==shape.Trigger);if(entity is null)return;
        try
        {
            var result=await new CraftingEditWindow(shape,entity).ShowDialog<CraftingSettings?>(this);
            if(result is null||!IsVisible||_saving)return;
            TryEdit(()=>{if(!_draft.ApplyCraftingEdit(_scene,shape,result))return;_armed=null;Refresh();_status.Text=T("ScriptCraftEditApplied");});
        }
        catch(InvalidOperationException error){_status.Text=error.Message;}
    }
}

/// <summary>Review the complete new transaction without changing input bindings or resource identities.</summary>
internal sealed class CraftingEditWindow:Window
{
    internal CraftingEditWindow(CraftingEditShape shape,ForgeSceneEntity entity)
    {
        string L(string key)=>EditorLocalization.Get(key);
        string Num(int amount)=>amount.ToString(CultureInfo.InvariantCulture);
        var original=shape.Initial;
        Title=L("ScriptCraftEditButton");Width=980;Height=670;MinWidth=650;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var fields=new StackPanel{Spacing=6};
        TextBox Input(string name,string label,string value,int limit,bool wrap=false)
        {
            var box=new TextBox{Name=name,Text=value,MaxLength=limit,TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap,MinHeight=wrap?54:34};
            fields.Children.Add(new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold});fields.Children.Add(box);return box;
        }
        var first=Input("CraftEditFirst",EditorLocalization.Format("ScriptQuestEditStock",original.FirstKey),Num(original.FirstAmount),7);
        var second=Input("CraftEditSecond",EditorLocalization.Format("ScriptQuestEditStock",original.SecondKey),Num(original.SecondAmount),7);
        var output=Input("CraftEditOutput",EditorLocalization.Format("ScriptQuestEditReward",original.OutputKey),Num(original.OutputAmount),7);
        var success=Input("CraftEditSuccess",L("ScriptCraftSuccessText"),original.SuccessText,160,true);
        var header=new TextBlock{Text=PortalRepairWindow.Destination.Safe(entity.Name)+" · "+entity.Id.ToString("D"),TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.Bold};
        var help=new TextBlock{Text=L("ScriptCraftEditHelp"),TextWrapping=TextWrapping.Wrap};
        var preview=new TextBlock{Name="CraftEditPreview",TextWrapping=TextWrapping.Wrap};
        var changes=new TextBlock{Name="CraftEditChanges",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="CraftEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="CraftEditReset",Content=L("ScriptTimedEditResetLabel")};
        var cancel=new Button{Name="CraftEditCancel",Content=L("Cancel")};
        var apply=new Button{Name="CraftEditApply",Content=L("DialogueExistingApplyLabel")};
        apply.Classes.Add("primary");
        var buttons=new WrapPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};foreach(var b in new[]{reset,cancel,apply}){b.Margin=new Thickness(0,0,8,4);buttons.Children.Add(b);}
        var near=new CheckBox{Name="CraftPreviewNear",Content=L("RecipePortalNear"),IsChecked=true};
        var aStock=new TextBox{Name="CraftPreviewFirst",Text="0",MaxLength=11};
        var bStock=new TextBox{Name="CraftPreviewSecond",Text="0",MaxLength=11};
        var outStock=new TextBox{Name="CraftPreviewOutput",Text="0",MaxLength=11};
        var result=new TextBlock{Name="CraftPreviewResult",TextWrapping=TextWrapping.Wrap};
        var simulation=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=L("RecipePreviewOnly"),FontSize=11,TextWrapping=TextWrapping.Wrap},near,
            new TextBlock{Text=original.FirstKey},aStock,new TextBlock{Text=original.SecondKey},bStock,
            new TextBlock{Text=original.OutputKey},outStock,result}});
        var body=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=5};
        body.Children.Add(StudioDialog.Section(L("RecipeEditSettings"),new ScrollViewer{Content=fields}));
        StudioDialog.Divider(body,1,0,"CraftEditDivider");
        var right=StudioDialog.Section(L("RecipeEditPreview"),new ScrollViewer{Content=new StackPanel{Spacing=8,Children={
            simulation,StudioAssetCatalog.Surface(preview),new TextBlock{Text=L("ScriptTimedEditChangesLabel"),FontWeight=FontWeight.Bold},changes}}});
        Grid.SetColumn(right,2);body.Children.Add(right);
        var grid=new Grid{Margin=new Thickness(14),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};grid.Children.Add(StudioAssetCatalog.Surface(new StackPanel{Spacing=6,Children={header,help}}));
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=5,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        int Read(TextBox box)=>int.TryParse(box.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int amount)?amount:0;
        CraftingSettings Draft()=>original with{FirstAmount=Read(first),SecondAmount=Read(second),OutputAmount=Read(output),SuccessText=success.Text??""};
        void Update()
        {
            var draft=Draft();bool valid=draft.IsValid;
            bool va=int.TryParse(aStock.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int av);
            bool vb=int.TryParse(bStock.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int bv);
            bool vo=int.TryParse(outStock.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int ov);
            result.Text=!valid?L("ScriptCraftEditInvalid"):!va||!vb||!vo?L("RecipePreviewValueInvalid"):
                near.IsChecked!=true?L("ScriptCraftOutside"):av<draft.FirstAmount?draft.Missing(draft.FirstKey,draft.FirstAmount)+av.ToString(CultureInfo.CurrentCulture):
                bv<draft.SecondAmount?draft.Missing(draft.SecondKey,draft.SecondAmount)+bv.ToString(CultureInfo.CurrentCulture):
                (draft.OutputCapacity.HasValue&&ov<0||ov>draft.Capacity-draft.OutputAmount)?L("ScriptQuestRewardFull"):
                draft.SuccessText+"\n"+EditorLocalization.Format("RecipeQuestValue",draft.FirstKey,av,av-draft.FirstAmount)+"\n"+
                EditorLocalization.Format("RecipeQuestValue",draft.SecondKey,bv,bv-draft.SecondAmount)+"\n"+
                EditorLocalization.Format("RecipeQuestValue",draft.OutputKey,ov,ov+draft.OutputAmount);
            string binding=string.Join(" / ",new[]{draft.Key,draft.Button?.ToString("D")}.OfType<string>());
            preview.Text=valid?EditorLocalization.Format("ScriptCraftPreview",binding,draft.FirstKey,draft.FirstAmount,draft.SecondKey,draft.SecondAmount,draft.OutputKey,draft.OutputAmount,draft.SuccessText)
                +"\n"+EditorLocalization.Format("ScriptCraftEditCapacity",draft.Capacity-draft.OutputAmount):L("ScriptCraftEditInvalid");
            var diff=new List<string>();
            void Change(string key,int before,int after){if(before!=after)diff.Add(key+": "+before+" → "+after);}
            Change(draft.FirstKey,original.FirstAmount,draft.FirstAmount);Change(draft.SecondKey,original.SecondAmount,draft.SecondAmount);
            Change(draft.OutputKey,original.OutputAmount,draft.OutputAmount);
            if(draft.SuccessText!=original.SuccessText)diff.Add("− "+original.SuccessText+"\n+ "+draft.SuccessText);
            changes.Text=diff.Count==0?L("ScriptTimedEditNoChanges"):string.Join("\n",diff);
            apply.IsEnabled=valid&&diff.Count>0;
            status.Text=!valid?L("ScriptCraftEditInvalid"):diff.Count==0?L("ScriptTimedEditNoChanges"):EditorLocalization.Format("ScriptTimedEditCount",diff.Count);
        }
        foreach(var field in new[]{aStock,bStock,outStock})field.TextChanged+=(_,_)=>Update();
        near.IsCheckedChanged+=(_,_)=>Update();
        foreach(var field in new[]{first,second,output,success})field.TextChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{first.Text=Num(original.FirstAmount);second.Text=Num(original.SecondAmount);output.Text=Num(original.OutputAmount);success.Text=original.SuccessText;Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{var draft=Draft();if(draft.IsValid&&draft!=original)Close(draft);else Update();};
        Opened+=(_,_)=>first.Focus();Update();
    }
}
