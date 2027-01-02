using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private sealed record EventReviewChoice(bool Save,Guid? Focus=null);

    private static string EventReviewCategory(GraphFunctionPackage.Issue row)=>T(row.Category switch
    {
        "portable"=>"EventReviewPortable","scene"=>"EventReviewScene","dependency"=>"EventReviewDependency",_=>"EventReviewInvalid"
    });

    /// <summary>Explain the exact incompatible property, not merely the failure of the isolated compiler.</summary>
    private string EventReviewReason(GraphFunctionPackage.Issue row,GraphDocument source)
    {
        string reason=T(row.Reason switch
        {
            "Portable"=>"EventReviewPortableHint","NodeUnsupported"=>"EventReviewSceneHint",
            "ExternalVariable"=>"EventReviewExternalHint","FunctionMissing"=>"EventReviewMissingFunction",
            "SharedFlow"=>"EventReviewSharedFlow","MissingNode"=>"EventReviewMissingNode",
            "Compiler"=>"EventReviewCompiler",_=>"EventReviewInvalidHint"
        });
        if(row.TargetId is Guid target)
        {
            var name=source.Variables?.FirstOrDefault(v=>v.Id==target)?.Name??
                _scene.Entities.FirstOrDefault(e=>e.Id==target)?.Name;
            if(name is null)
                foreach(var raw in source.Functions)
                    if(GraphFunction.TryRead(raw,out var f)&&f is not null)
                    {
                        name=f.Id==target?f.Name:f.Inputs.Concat(f.Outputs).FirstOrDefault(p=>p.Id==target)?.Name;
                        if(name is not null)break;
                    }
            reason+="\n"+(name is null?"":name+" · ")+target.ToString("D");
        }
        if(row.Field is { Length:>0 } field)reason+=" · "+field;
        if(row.Detail is { Length:>0 } detail)reason+="\n"+detail;
        return reason;
    }

    /// <summary>Review the complete dependent closure before writing a reusable event. Navigation does not edit the draft.</summary>
    private async Task<GraphFunctionPackage?> ReviewEventPublicationAsync(Window owner,GraphDocument source,GraphFunction fn,
        GraphFunctionPackage.ReviewResult review,Action<Guid> navigate)
    {
        var dialog=new Window{Name="EventPublicationReview",Title=T("EventReviewTitle")+" · "+fn.Name,
            Width=760,Height=580,MinWidth=620,MinHeight=420,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var header=new StackPanel{Spacing=5};
        header.Children.Add(Label(fn.Name,true));
        var state=Label(review.Allowed?T("EventReviewReady"):T("EventReviewBlocked"));
        state.Name="EventReviewStatus";state.Foreground=Brush.Parse(review.Allowed?"#8BD7A5":"#FFA78F");header.Children.Add(state);
        header.Children.Add(Label(EditorLocalization.Format("EventReviewCount",review.Rows.Count(r=>r.Category=="portable"),review.Issues.Length)));
        header.Children.Add(Label(T("EventReviewGuidance")));
        var rows=new StackPanel{Spacing=6};
        foreach(var row in review.Rows.OrderBy(r=>r.Category=="portable"?1:0))
        {
            var caption=row.NodeTypeId is {} type?NodeLabel(type):T("EventReviewInvalid");
            var title=Label(EventReviewCategory(row)+" · "+caption,true);
            title.Foreground=Brush.Parse(row.Category=="portable"?"#B6D8B9":"#FFA78F");
            var text=new StackPanel{Spacing=3};
            text.Children.Add(title);
            if(row.Category!="portable")text.Children.Add(Label(EventReviewReason(row,source)));
            else if(row.NodeId is Guid portableId)text.Children.Add(Label(portableId.ToString("N")[..8]));
            var content=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=10};
            content.Children.Add(text);
            if(row.NodeId is Guid id&&source.Nodes.Any(n=>n.Id==id))
            {
                var go=MakeButton("EventReviewGo",()=>dialog.Close(new EventReviewChoice(false,id)));
                go.Name="EventReviewNode";go.Tag=id;go.VerticalAlignment=VerticalAlignment.Center;
                Grid.SetColumn(go,1);content.Children.Add(go);
            }
            rows.Children.Add(new Border{Background=Brush.Parse("#1C2734"),Padding=new Thickness(10),CornerRadius=new CornerRadius(5),Child=content});
        }
        if(rows.Children.Count==0)rows.Children.Add(Label(T("EventReviewInvalidHint")));
        var save=MakeButton("EventPublish",()=>dialog.Close(new EventReviewChoice(true)));
        save.Name="EventReviewSave";save.IsEnabled=review.Allowed;save.Classes.Add("primary");
        var cancel=MakeButton("ReadySoundCancel",()=>dialog.Close(new EventReviewChoice(false)));
        cancel.Name="EventReviewCancel";
        var bottom=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8};
        bottom.Children.Add(cancel);bottom.Children.Add(save);
        var layout=new Grid{Margin=new Thickness(14),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        layout.Children.Add(header);
        var scroll=new ScrollViewer{Name="EventReviewRows",Content=rows,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        Grid.SetRow(scroll,1);layout.Children.Add(scroll);Grid.SetRow(bottom,2);layout.Children.Add(bottom);
        dialog.Content=layout;
        var choice=await dialog.ShowDialog<EventReviewChoice?>(owner);
        if(!ReferenceEquals(source,_draft.Document))throw new InvalidOperationException(T("GraphVariableDropStale"));
        if(choice?.Focus is Guid idToFocus){navigate(idToFocus);return null;}
        return choice?.Save==true&&review.Allowed?review.Package:null;
    }
}
