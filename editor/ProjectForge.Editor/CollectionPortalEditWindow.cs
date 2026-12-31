using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Review the finite supply and linked portal together; immutable UUIDs and current progress are visible.</summary>
internal sealed class CollectionPortalEditWindow:Window
{
    internal CollectionPortalEditWindow(CollectionPortalEditShape shape,ForgeSceneManifest scene)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("ScriptCollectionPortalTitle");Width=950;Height=670;MinWidth=650;MinHeight=420;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var before=shape.Initial;var fields=new StackPanel{Spacing=8};
        TextBox Field(string key,string name,string text,int max)
        {
            fields.Children.Add(new TextBlock{Text=L(key),TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold});
            var field=new TextBox{Name=name,Text=text,MaxLength=max,TextWrapping=TextWrapping.Wrap};fields.Children.Add(field);return field;
        }
        var amount=Field("ScriptCollectionPortalAmount","CollectionPortalAmount",before.Amount.ToString(CultureInfo.InvariantCulture),3);
        var required=Field("ScriptLockedPortalRequired","CollectionPortalRequired",before.Required.ToString(CultureInfo.InvariantCulture),7);
        var prefix=Field("ScriptCollectionPortalPrefix","CollectionPortalPrefix",before.Prefix,160);
        var hint=Field("ScriptObjectiveBlockedText","CollectionPortalHint",before.Hint,160);
        var caption=shape.Mission is null?null:Field("ScriptCollectionPortalCaption","CollectionPortalCaption",before.InitialCaption!,300);
        var preview=new TextBlock{Name="CollectionPortalPreview",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="CollectionPortalStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var apply=new Button{Name="CollectionPortalApply",Content=L("DialogueExistingApplyLabel")};
        var cancel=new Button{Name="CollectionPortalCancel",Content=L("Cancel")};
        var reset=new Button{Name="CollectionPortalReset",Content=L("ScriptTimedEditResetLabel")};
        var stock=new TextBox{Name="CollectionPortalPreviewStock",Text="0",MaxLength=11};
        var near=new CheckBox{Name="CollectionPortalPreviewNear",Content=L("RecipePortalNear"),IsChecked=true};
        var simulated=new TextBlock{Name="CollectionPortalPreviewResult",TextWrapping=TextWrapping.Wrap};
        var simulation=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=L("RecipePreviewOnly"),FontSize=11,TextWrapping=TextWrapping.Wrap},near,
            new TextBlock{Text=shape.Portal.CounterKey},stock,simulated}});
        var body=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=5};
        body.Children.Add(StudioDialog.Section(L("RecipeEditSettings"),new ScrollViewer{Content=fields}));
        StudioDialog.Divider(body,1,0,"CollectionPortalDivider");
        var right=StudioDialog.Section(L("RecipeEditPreview"),new ScrollViewer{Content=new StackPanel{Spacing=8,Children={
            simulation,StudioAssetCatalog.Surface(preview)}}});Grid.SetColumn(right,2);body.Children.Add(right);
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(StudioAssetCatalog.Surface(new TextBlock{Text=L("ScriptCollectionPortalHelp"),TextWrapping=TextWrapping.Wrap}));
        apply.Classes.Add("primary");
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=5,Children={status,new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={reset,cancel,apply}}}};
        foreach(var b in new[]{reset,cancel,apply})b.Margin=new Thickness(0,0,8,4);
        Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        int Number(TextBox field)=>int.TryParse(field.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n)?n:0;
        CollectionPortalEditValues Draft()=>new(Number(amount),prefix.Text??"",Number(required),hint.Text??"",caption?.Text);
        void Update()
        {
            var values=Draft();bool valid=shape.Accepts(values);apply.IsEnabled=valid&&values!=before;
            simulated.Text=!valid?L("ScriptCollectionPortalInvalid"):
                !int.TryParse(stock.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int current)?L("RecipePreviewValueInvalid"):
                near.IsChecked!=true?L("RecipePortalOutside"):current>=values.Required?
                EditorLocalization.Format("RecipePortalArrive",shape.Portal.Destination.ToString("D"),current):
                shape.Portal.FailurePrefix(shape.Portal.Initial with{Required=values.Required,BlockMessage=values.Hint})+current.ToString(CultureInfo.CurrentCulture);
            preview.Text=EditorLocalization.Format("ScriptCollectionPortalPreview",shape.Portal.CounterKey,shape.Portal.Trigger,shape.Portal.Destination,
                shape.Entities.Length,shape.Amount,values.Amount,before.Required,values.Required,shape.MaximumRequired(values.Amount))+
                "\n\n"+string.Join("\n",shape.Entities.Select(id=>scene.Entities.Single(e=>e.Id==id).Name+" · "+id.ToString("D")))+
                "\n\n"+shape.Portal.FailurePrefix(shape.Portal.Initial with{Required=values.Required,BlockMessage=values.Hint})+
                (caption is null?"":"\n\n"+before.InitialCaption+" → "+values.InitialCaption);
            status.Text=!valid?L("ScriptCollectionPortalInvalid"):values==before?L("ScriptTimedEditNoChanges"):L("ScriptCollectionPortalHelp");
        }
        stock.TextChanged+=(_,_)=>Update();near.IsCheckedChanged+=(_,_)=>Update();
        foreach(var box in new[]{amount,required,prefix,hint,caption}.OfType<TextBox>())box.TextChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{amount.Text=before.Amount.ToString(CultureInfo.InvariantCulture);required.Text=before.Required.ToString(CultureInfo.InvariantCulture);
            prefix.Text=before.Prefix;hint.Text=before.Hint;if(caption is not null)caption.Text=before.InitialCaption;Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{if(apply.IsEnabled&&shape.Accepts(Draft()))Close(Draft());};Update();
    }
}
