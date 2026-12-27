using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Read a chosen graph only, select a self-contained function and copy it into free canvas space.</summary>
    private async Task ImportProjectFunctionAsync()
    {
        var selection=await SelectProjectFunctionAsync();
        if(selection is not { } selected)return;
        var package=selected.Package;
        TryEdit(()=>
        {
            double left=package.Nodes.Min(n=>n.Position.X),top=package.Nodes.Min(n=>n.Position.Y);
            double width=package.Nodes.Max(n=>n.Position.X+NodeWidth(n.NodeTypeId))-left;
            double height=package.Nodes.Max(n=>n.Position.Y+Math.Max(260,NodeHeight(n.NodeTypeId)))-top;
            double callHeight=selected.AddCall?Math.Max(260,NodeHeight(GraphNodeTypes.CallFunction))+40:0;
            var position=FindFreePosition(_scroll.Offset.X/_zoom-_originX+30,_scroll.Offset.Y/_zoom-_originY+30,
                selected.AddCall?Math.Max(width,NodeWidth(GraphNodeTypes.CallFunction)):width,height+callHeight);
            GraphPosition? callPosition=selected.AddCall?new GraphPosition {X=position.X,Y=position.Y+height+40}:null;
            _selected=_draft.ImportFunctionPackage(package,position.X,position.Y,callPosition);
            _armed=null;Refresh();FocusNode(_selected.Value);
        });
    }

    private sealed record FunctionLibrarySelection(GraphFunctionPackage Package,bool AddCall);

    /// <summary>Explicitly load a saved scene snapshot; validation previews only dependency counts and never executes functions.</summary>
    private async Task<FunctionLibrarySelection?> SelectProjectFunctionAsync()
    {
        var dialog=new Window {Name="GraphFunctionLibraryDialog",Title=T("GraphFunctionLibrary"),Width=560,Height=440,
            MinWidth=460,MinHeight=375,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var body=new StackPanel{Margin=new Thickness(14),Spacing=8};
        dialog.Content=new ScrollViewer{Content=body};
        var sources=new[]{new Choice(_scene.SceneId,T("GraphFunctionLibraryCurrent")),new Choice(Guid.Empty,T("GraphFunctionLibraryBuiltIn"))}.Concat(_targets.Select(s=>new Choice(s.SceneId,s.Name))).ToArray();
        var sourcePicker=new ComboBox{Name="GraphFunctionLibrarySource",ItemsSource=sources,SelectedIndex=_draft.Document.Functions.Length==0?1:0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var load=new Button{Name="GraphFunctionLibraryLoad",Content=T("GraphFunctionLibraryLoad")};
        var search=new TextBox{Name="GraphFunctionLibrarySearch",MaxLength=128,PlaceholderText=T("GraphFunctionLibrarySearch")};
        var functions=new ComboBox{Name="GraphFunctionLibraryPicker",HorizontalAlignment=HorizontalAlignment.Stretch};
        var info=Label("");info.Name="GraphFunctionLibraryInfo";
        var import=new Button{Name="GraphFunctionLibraryImport",Content=T("GraphFunctionLibraryImport"),IsEnabled=false,HorizontalAlignment=HorizontalAlignment.Right};
        var importCall=new Button{Name="GraphFunctionLibraryImportCall",Content=T("GraphFunctionLibraryImportCall"),IsEnabled=false};
        var test=new Button{Name="GraphFunctionLibraryTest",Content=T("GraphFunctionTest"),IsEnabled=false};
        GraphDocument? snapshot=null;
        GraphFunctionPackage? selected=null;
        bool loading=false;
        void Preview()
        {
            selected=null;import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;
            if(snapshot is null||functions.SelectedItem is not Choice function)return;
            try
            {
                selected=GraphFunctionPackage.Capture(snapshot,function.Id);
                info.Text=EditorLocalization.Format("GraphFunctionLibraryInfo",selected.Functions.Length,selected.Nodes.Length,
                    selected.Root.Inputs.Length,selected.Root.Outputs.Length);
                if(!string.IsNullOrWhiteSpace(selected.Root.Description))info.Text+="\n"+selected.Root.Description;
                import.IsEnabled=true;test.IsEnabled=true;
                importCall.IsEnabled=_draft.Document.Functions.Length+selected.Functions.Length<=GraphFunction.MaxFunctions&&
                    _draft.Document.Nodes.Length+selected.Nodes.Length+1<=GraphCompiler.MaxNodes&&
                    _draft.Document.Connections.Length+selected.Connections.Length<=GraphCompiler.MaxNodes*2;
            }
            catch(GraphDiagnosticException error){info.Text=T("GraphFunctionPortableScope")+" · "+error.Code;}
            catch(Exception error){info.Text=error.Message;}
        }
        void Filter(Guid? previous=null)
        {
            selected=null;import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;
            if(snapshot is null)return;
            var declarations=SceneGraphDraft.SupportedFunctions(snapshot.Functions)
                ?snapshot.Functions.Select(raw=>GraphFunction.TryRead(raw,out var f)?f!:throw new InvalidDataException()).ToArray():[];
            var terms=(search.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            var items=declarations.Where(f=>terms.All(term=>FunctionMatchesTerm(f,term))).Select(f=>new Choice(f.Id,f.Name)).ToArray();
            functions.ItemsSource=items;
            functions.SelectedItem=items.FirstOrDefault(c=>c.Id==previous)??items.FirstOrDefault();
            if(items.Length==0)info.Text=T(declarations.Length==0?"GraphFunctionLibraryEmpty":"GraphFunctionLibraryNoMatches");
            else Preview();
        }
        void Show(GraphDocument? document)
        {
            snapshot=document;selected=null;import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;
            if(document is null){functions.ItemsSource=Array.Empty<Choice>();info.Text=T("GraphFunctionLibraryEmpty");return;}
            Filter();
        }
        functions.SelectionChanged+=(_,_)=>Preview();
        search.PropertyChanged+=(_,change)=>
        {if(change.Property==TextBox.TextProperty&&!loading)Filter((functions.SelectedItem as Choice)?.Id);};
        sourcePicker.SelectionChanged+=(_,_)=>
        {
            snapshot=null;selected=null;functions.ItemsSource=Array.Empty<Choice>();import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;
            info.Text="";load.IsEnabled=!loading;
        };
        load.Click+=async(_,_)=>
        {
            if(loading||sourcePicker.SelectedItem is not Choice source)return;
            loading=true;load.IsEnabled=false;sourcePicker.IsEnabled=false;functions.ItemsSource=Array.Empty<Choice>();
            selected=null;import.IsEnabled=false;importCall.IsEnabled=false;test.IsEnabled=false;info.Text=T("GraphFunctionLibraryLoading");
            try
            {
                GraphDocument? document=source.Id==_scene.SceneId?_draft.Document:source.Id==Guid.Empty?GraphFunctionRecipeCatalog.Create():
                    (await ProjectService.ReadSceneGraphSourceAsync(_project,_targets.Single(s=>s.SceneId==source.Id)))?.Document;
                if(dialog.IsVisible)Show(document);
            }
            catch(Exception error){if(dialog.IsVisible)info.Text=error.Message;}
            finally{loading=false;load.IsEnabled=true;sourcePicker.IsEnabled=true;}
        };
        import.Click+=(_,_)=>{if(selected is not null)dialog.Close(new FunctionLibrarySelection(selected,false));};
        importCall.Click+=(_,_)=>{if(selected is not null&&importCall.IsEnabled)dialog.Close(new FunctionLibrarySelection(selected,true));};
        test.Click+=async(_,_)=>{if(selected is { } package)await ShowFunctionTestAsync(dialog,()=>package);};
        body.Children.Add(Label(T("GraphFunctionLibraryHelp")));body.Children.Add(Label(T("GraphFunctionLibrarySource")));
        body.Children.Add(sourcePicker);body.Children.Add(load);body.Children.Add(Label(T("GraphFunctionLibraryChoose")));
        body.Children.Add(search);body.Children.Add(functions);body.Children.Add(info);body.Children.Add(test);body.Children.Add(import);body.Children.Add(importCall);
        if(sourcePicker.SelectedIndex==1)Show(GraphFunctionRecipeCatalog.Create());else Show(_draft.Document);
        return await dialog.ShowDialog<FunctionLibrarySelection?>(this);
    }
}
