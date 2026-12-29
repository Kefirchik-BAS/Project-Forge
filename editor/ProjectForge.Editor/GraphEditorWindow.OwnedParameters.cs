using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Edit one declaration in the graph draft. Cancelling leaves its history untouched.</summary>
    private async Task<Guid?> EditOwnedIntegerAsync(Window owner,ForgeSceneEntity entity,Guid? variableId)
    {
        var current=_draft.Document.Variables.FirstOrDefault(v=>v.Id==variableId);
        var dialog=new Window { Title=T("OwnParameters")+" · "+entity.Name,Width=470,Height=390,
            MinHeight=330,MinWidth=380,WindowStartupLocation=WindowStartupLocation.CenterOwner };
        var body=new StackPanel {Spacing=8,Margin=new Thickness(16)};
        var name=new TextBox { Name="OwnedIntegerLabel", MaxLength=80,PlaceholderText=T("ObjInlineName"),
            Text=current is null?"":SceneGraphDraft.ParameterOwners(_draft.Document)[current.Id].Label };
        var value=new TextBox {Name="OwnedIntegerValue",MaxLength=11,Text=current?.DefaultValue?.ToString()??"0"};
        body.Children.Add(Label(T("OwnName"),true));
        body.Children.Add(name);
        body.Children.Add(Label(T("ObjInlineInitial")));
        body.Children.Add(value);
        body.Children.Add(Label(T("OwnHint")));
        var status=Label(""); status.Foreground=Brush.Parse("#FFC070");
        body.Children.Add(status);
        var buttons=new WrapPanel();
        var apply=MakeButton("OwnApply",()=>{
            if(!int.TryParse(value.Text,out int initial)){status.Text=T("ObjInlineError");return;}
            try { dialog.Close(_draft.SaveObjectParameter(entity.Id,entity.Name,name.Text??"",initial,variableId)); }
            catch(Exception e){ status.Text=e.Message; }
        });
        buttons.Children.Add(apply);
        if(current is not null)
        {
            var remove=MakeButton("OwnRemove",()=>{
                try { _draft.DeleteObjectParameter(entity.Id,current.Id);dialog.Close(Guid.Empty); }
                catch(Exception e){ status.Text=e.Message; }
            });
            buttons.Children.Add(remove);
        }
        buttons.Children.Add(MakeButton("Cancel",()=>dialog.Close()));
        body.Children.Add(buttons);
        dialog.Content=new ScrollViewer {Content=body};
        return await dialog.ShowDialog<Guid?>(owner);
    }
}
