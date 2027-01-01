using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Exercise actual ready-script requirements, exact filters and distinct assignment feasibility without attaching a package.</summary>
    internal async Task VerifyObjectScriptRequirementsForSmoke(ForgeSceneEntity entity,Action<Window,string> capture)
    {
        Guid a=Guid.NewGuid(),b=Guid.NewGuid(),c=Guid.NewGuid();
        if(ObjectScriptRequirements.HasDistinctAssignments([[a,b],[a,b],[a,b]])||
            !ObjectScriptRequirements.HasDistinctAssignments([[a,b],[a,c],[a,c]])||
            ObjectScriptRequirements.HasDistinctAssignments([[a],[]])||!ObjectScriptRequirements.HasDistinctAssignments([]))
            throw new Exception("Distinct binding feasibility did not solve overlapping UUID choices.");

        var snapshot=_draft.Document;
        var pending=PickObjectScriptLibraryAsync(this,entity,readyOnly:true);
        Window? dialog=null;
        static T Field<T>(Window owner,string name) where T:Control=>owner.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        try
        {
            await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptLibraryWindow"),"Requirements catalog missing.");
            dialog=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptLibraryWindow");
            var list=Field<ListBox>(dialog,"ObjectScriptLibraryList");
            var search=Field<TextBox>(dialog,"ObjectScriptLibrarySearch");
            var filter=Field<ComboBox>(dialog,"ObjectScriptLibraryRequirement");
            var compatible=Field<CheckBox>(dialog,"ObjectScriptLibraryCompatible");
            Field<CheckBox>(dialog,"ObjectScriptLibraryGenresOnly").IsChecked=false;
            await Until(()=>list.Items.OfType<ProjectObjectScriptLibrary.Entry>().Any(),"Ready script catalog did not load.");
            filter.SelectedIndex=(int)ObjectScriptRequirementsFilter.AnimationBindings;search.Text="clip-particles";
            bool Exact(string id)=>list.Items.OfType<ProjectObjectScriptLibrary.Entry>().Count()==1&&
                list.SelectedItem is ProjectObjectScriptLibrary.Entry entry&&entry.File==id;
            var requirements=Field<StackPanel>(dialog,"ObjectScriptLibraryRequirements");
            bool HasLine(string name,string text)=>requirements.Children.OfType<TextBlock>().Any(x=>x.Name==name&&x.Text?.Contains(text)==true);
            await Until(()=>Exact("clip-particles")&&requirements.IsVisible&&
                HasLine("ObjectScriptRequirementComponentAnimation",T("ObjScriptRequirementMissing"))&&
                HasLine("ObjectScriptRequirementComponentParticles",T("ObjScriptRequirementMissing"))&&
                HasLine("ObjectScriptRequirementAnimation0",EditorLocalization.Format("ObjScriptRequirementChoices",0))&&
                !Field<Button>(dialog,"ObjectScriptLibraryConfirm").IsEnabled,
                "Animation-slot requirement filter did not select exact ready script and complete preflight.");
            TextBlock Line(string name)=>requirements.Children.OfType<TextBlock>().Single(x=>x.Name==name);
            if(Line("ObjectScriptRequirementComponentAnimation").Text?.Contains(T("ObjScriptRequirementMissing"))!=true||
                Line("ObjectScriptRequirementComponentParticles").Text?.Contains(T("ObjScriptRequirementMissing"))!=true||
                Line("ObjectScriptRequirementAnimation0").Text?.Contains(EditorLocalization.Format("ObjScriptRequirementChoices",0))!=true||
                Line("ObjectScriptRequirementAnimation0").Text?.Contains(T("ObjScriptRequirementNonLoop"))!=true||
                Field<Button>(dialog,"ObjectScriptLibraryConfirm").IsEnabled)
                throw new Exception("Requirements did not expose both missing components and the exact unavailable completion slot.");
            await Until(()=>requirements.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.Name=="ObjectScriptRequirementComponentAnimation"&&
                x.IsEffectivelyVisible&&x.Bounds.Width>0&&x.Bounds.Height>0),"Requirements card did not render.");
            await Task.Delay(150);capture(dialog,"studio-graph-ready-script-requirements");
            compatible.IsChecked=true;
            await Until(()=>!list.Items.OfType<ProjectObjectScriptLibrary.Entry>().Any()&&
                !Field<Button>(dialog,"ObjectScriptLibraryConfirm").IsEnabled,"Compatible filter retained unavailable animation recipe.");
            compatible.IsChecked=false;search.Text="";filter.SelectedIndex=(int)ObjectScriptRequirementsFilter.NoBindings;
            await Until(()=>list.Items.OfType<ProjectObjectScriptLibrary.Entry>().Any()&&list.Items.OfType<ProjectObjectScriptLibrary.Entry>()
                .All(entry=>entry.Package is {} p&&!ObjectScriptRequirements.Read(p).HasBindings),
                "No-bindings filter did not use actual package slots.");
            filter.SelectedIndex=(int)ObjectScriptRequirementsFilter.OtherObject;search.Text="contact-sound";
            await Until(()=>Exact("contact-sound")&&requirements.Children.OfType<TextBlock>().Any(x=>x.Name=="ObjectScriptRequirementPair0"),
                "Counterpart filter did not expose actual pair requirement.");
            if(Line("ObjectScriptRequirementPair0").Text?.Contains(EditorLocalization.Format("ObjScriptRequirementChoices",0))!=true)
                throw new Exception("Contact recipe claimed candidates on a non-collider object.");
            filter.SelectedIndex=(int)ObjectScriptRequirementsFilter.Keyboard;search.Text="visibility-toggle";
            await Until(()=>Exact("visibility-toggle")&&Field<Button>(dialog,"ObjectScriptLibraryConfirm").IsEnabled&&
                requirements.Children.OfType<TextBlock>().Any(x=>x.Name=="ObjectScriptRequirementKey0"),
                "Keyboard requirement filter disabled a valid ready recipe.");
            string keys=EditorLocalization.Format("ObjScriptRequirementKeyFree",NodeLabel(GraphNodeTypes.KeyDown),1,
                _draft.FreeInputKeys(entity.Id,GraphNodeTypes.KeyDown).Length);
            if(Line("ObjectScriptRequirementKey0").Text?.Contains(keys)!=true||!requirements.Children.OfType<TextBlock>()
                .Any(x=>x.Name=="ObjectScriptRequirementQuota"))throw new Exception("Requirements did not report exact free keyboard keys or quotas.");
        }
        finally
        {
            dialog??=OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="ObjectScriptLibraryWindow");
            if(dialog?.IsVisible==true)dialog.Close(null);
            if(await pending is not null)throw new Exception("Read-only requirements review accepted a script.");
        }
        if(!ReferenceEquals(snapshot,_draft.Document))throw new Exception("Requirements preview changed the graph or its history.");
    }
}
