using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _storageTransferEditButton;

    /// <summary>Show the bounded editor only for an exact existing storage station.</summary>
    private void AddStorageTransferEditButton(WrapPanel toolbar)
    {
        _storageTransferEditButton=MakeButton("ScriptStorageEditButton",OpenStorageTransferEdit);
        _storageTransferEditButton.Name="GraphStorageTransferEditButton";toolbar.Children.Add(_storageTransferEditButton);
        ToolTip.SetTip(_storageTransferEditButton,T("ScriptStorageEditHelp"));
    }

    private void RefreshStorageTransferEditButton()
    {
        if(_storageTransferEditButton is not null)_storageTransferEditButton.IsVisible=_draft.StorageTransferEdits(_scene).Length>0;
    }

    private async void OpenStorageTransferEdit()
    {
        if(_saving)return;
        var shapes=_draft.StorageTransferEdits(_scene);
        var shape=_selected is Guid id?shapes.SingleOrDefault(s=>s.Nodes.Contains(id)):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("ScriptStorageEditChoose");return;}
        var entity=_scene.Entities.SingleOrDefault(e=>e.Id==shape.Trigger);if(entity is null)return;
        try
        {
            var result=await new StorageTransferEditWindow(shape,entity).ShowDialog<StorageTransferSettings?>(this);
            if(result is null||!IsVisible||_saving)return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var fresh=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            if(!IsVisible||_saving||fresh?.Digest!=_digest){_status.Text=T("ScriptStorageEditUnsupported");return;}
            TryEdit(()=>{if(!_draft.ApplyStorageTransferEdit(_scene,shape,result))return;_armed=null;Refresh();_status.Text=T("ScriptStorageEditApplied");});
        }
        catch(Exception error){_status.Text=error.Message;}
    }
}

/// <summary>Review amount and optional limits for both directions without changing any input or key binding.</summary>
internal sealed class StorageTransferEditWindow:Window
{
    internal StorageTransferEditWindow(StorageTransferEditShape shape,ForgeSceneEntity entity)
    {
        string L(string key)=>EditorLocalization.Get(key);
        string Num(int? n)=>n?.ToString(CultureInfo.InvariantCulture)??"";
        string Limit(int? n)=>n.HasValue?Num(n):L("ScriptStorageUnlimited");
        var original=shape.Initial;
        Title=L("ScriptStorageEditButton");Width=760;Height=520;MinWidth=520;MinHeight=400;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var fields=new StackPanel{Spacing=8};
        TextBox Input(string name,string label,int? value,bool optional=false)
        {
            var box=new TextBox{Name=name,Text=Num(value),MaxLength=7,PlaceholderText=optional?L("ScriptStorageUnlimited"):""};
            fields.Children.Add(new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold});fields.Children.Add(box);return box;
        }
        var amount=Input("StorageEditAmount",L("ScriptStorageAmount"),original.Amount);
        var carryCap=Input("StorageEditCarryCap",EditorLocalization.Format("ScriptStorageEditCap",original.CarryKey),original.CarryCapacity,true);
        var storedCap=Input("StorageEditStoredCap",EditorLocalization.Format("ScriptStorageEditCap",original.StoredKey),original.StoredCapacity,true);
        var header=new TextBlock{Text=PortalRepairWindow.Destination.Safe(entity.Name)+" · "+entity.Id.ToString("D"),TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.Bold};
        var help=new TextBlock{Text=L("ScriptStorageEditHelp"),TextWrapping=TextWrapping.Wrap};
        var preview=new TextBlock{Name="StorageEditPreview",TextWrapping=TextWrapping.Wrap};
        var changes=new TextBlock{Name="StorageEditChanges",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="StorageEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="StorageEditReset",Content=L("ScriptTimedEditResetLabel")};
        var cancel=new Button{Name="StorageEditCancel",Content=L("Cancel")};
        var apply=new Button{Name="StorageEditApply",Content=L("DialogueExistingApplyLabel")};
        var buttons=new WrapPanel{Orientation=Orientation.Horizontal};foreach(var b in new[]{reset,cancel,apply}){b.Margin=new Thickness(0,0,8,4);buttons.Children.Add(b);}
        var body=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};body.Children.Add(new ScrollViewer{Content=fields});
        var right=new ScrollViewer{Content=new StackPanel{Spacing=8,Children={
            new TextBlock{Text=L("ScriptQuestEditPreviewLabel"),FontWeight=FontWeight.Bold},
            new Border{Background=new SolidColorBrush(Color.Parse("#283345")),CornerRadius=new CornerRadius(8),Padding=new Thickness(10),Child=preview},
            new TextBlock{Text=L("ScriptTimedEditChangesLabel"),FontWeight=FontWeight.Bold},changes}}};
        Grid.SetColumn(right,1);body.Children.Add(right);
        var grid=new Grid{Margin=new Thickness(14),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(new StackPanel{Spacing=6,Children={header,help}});Grid.SetRow(body,1);grid.Children.Add(body);
        var footer=new StackPanel{Spacing=5,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        int? Read(TextBox box)=>string.IsNullOrWhiteSpace(box.Text)?null:int.TryParse(box.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n)?n:0;
        StorageTransferSettings Draft()=>original with{Amount=Read(amount)??0,CarryCapacity=Read(carryCap),StoredCapacity=Read(storedCap)};
        void Update()
        {
            var draft=Draft();bool valid=draft.IsValid;
            preview.Text=valid?EditorLocalization.Format("ScriptStoragePreview",draft.Amount,draft.CarryKey,draft.StoredKey,draft.Input(true,true),draft.Input(false,true),
                draft.Limit(true)-draft.Amount,draft.Limit(false)-draft.Amount):L("ScriptStorageEditInvalid");
            var diff=new List<string>();
            void Change(string label,string before,string after){if(before!=after)diff.Add(label+": "+before+" → "+after);}
            Change(L("ScriptStorageAmount"),Num(original.Amount),Num(draft.Amount));
            Change(draft.CarryKey,Limit(original.CarryCapacity),Limit(draft.CarryCapacity));
            Change(draft.StoredKey,Limit(original.StoredCapacity),Limit(draft.StoredCapacity));
            changes.Text=diff.Count==0?L("ScriptTimedEditNoChanges"):string.Join("\n",diff);
            apply.IsEnabled=valid&&diff.Count>0;
            status.Text=!valid?L("ScriptStorageEditInvalid"):diff.Count==0?L("ScriptTimedEditNoChanges"):EditorLocalization.Format("ScriptTimedEditCount",diff.Count);
        }
        foreach(var field in new[]{amount,carryCap,storedCap})field.TextChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{amount.Text=Num(original.Amount);carryCap.Text=Num(original.CarryCapacity);storedCap.Text=Num(original.StoredCapacity);Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{var draft=Draft();if(draft.IsValid&&draft!=original)Close(draft);else Update();};
        Opened+=(_,_)=>amount.Focus();Update();
    }
}
