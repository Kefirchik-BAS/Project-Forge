using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private long _ownedParameterRequest;
    private readonly record struct InspectorRuleTarget(string ProjectFile,Guid Scene,Guid Owner);
    private InspectorRuleTarget? _inspectorRuleTarget;
    private string? _inspectorRuleSignature,_inspectorRuleDigest;

    /// <summary>Clear the count and shortcuts synchronously when the selected authored object is no longer exact.</summary>
    private void ResetInspectorOwnedRules()
    {
        _inspectorRuleTarget=null;_inspectorRuleSignature=_inspectorRuleDigest=null;
        if(InspectorOwnedRuleBadge is null||InspectorOwnedRuleShortcuts is null)return;
        InspectorOwnedRuleBadge.IsVisible=InspectorOwnedRuleShortcuts.IsVisible=false;
        InspectorOwnedRuleCount.Text="";
        InspectorOwnedRuleShortcuts.Children.Clear();
        ToolTip.SetTip(InspectorObjectScripts,EditorLocalization.Get("InspectorObjectScriptsHelp"));
    }

    /// <summary>Use the shared saved-graph read and explicit ownership metadata; linked actions are not attached scripts.</summary>
    private void RefreshInspectorOwnedRules(InspectorRuleTarget target,SceneGraphSource? source)
    {
        if(InspectorOwnedRuleBadge is null||InspectorOwnedRuleShortcuts is null||_inspectorRuleTarget!=target)return;
        try
        {
            GraphNode[] entries=[];
            Dictionary<Guid,string>? notes=null;
            if(source is {} graph)
            {
                var owners=SceneGraphDraft.ObjectRuleOwners(graph.Document);
                var owned=owners.Where(pair=>pair.Value==target.Owner).Select(pair=>pair.Key).ToHashSet();
                if(owned.Count>0)
                {
                    entries=graph.Document.Nodes.Where(node=>owned.Contains(node.Id)).ToArray();
                    if(entries.Length!=owned.Count||entries.Select(node=>node.Id).Distinct().Count()!=owned.Count||
                        entries.Any(node=>!SceneGraphDraft.IsEvent(node.NodeTypeId)))
                        throw new InvalidDataException(EditorLocalization.Get("ObjScriptOwnerInvalid"));
                    notes=GraphNodeNotes.Read(graph.Document);
                }
            }
            // Avoid rebuilding the sticky row on transform/search refreshes of the same selected graph revision.
            string? digest=entries.Length>0?source!.Digest:null;
            string signature=(digest??"empty")+"|"+EditorLocalization.Get("InspectorOwnedRuleCountHelp");
            if(signature==_inspectorRuleSignature)return;
            _inspectorRuleSignature=signature;_inspectorRuleDigest=digest;
            InspectorOwnedRuleCount.Text=entries.Length.ToString(System.Globalization.CultureInfo.CurrentCulture);
            InspectorOwnedRuleBadge.IsVisible=true;
            ToolTip.SetTip(InspectorObjectScripts,EditorLocalization.Format("InspectorOwnedRuleCountHelp",entries.Length)+
                "\n"+EditorLocalization.Get("InspectorObjectScriptsHelp"));
            InspectorOwnedRuleShortcuts.Children.Clear();
            // Use the authored event name when there is no note, and show short identities only
            // when otherwise identical labels would make the direct shortcuts ambiguous.
            var eventNames=source?.Document.Events.ToLookup(item=>item.EntryNodeId);
            var captions=entries.Select(entry=>
            {
                string type=GraphEditorWindow.NodeLabel(entry.NodeTypeId);
                string? title=notes?.GetValueOrDefault(entry.Id);
                if(string.IsNullOrWhiteSpace(title))title=eventNames?[entry.Id].FirstOrDefault()?.Name;
                string fullName=string.IsNullOrWhiteSpace(title)?type:title;
                return (Entry:entry,Type:type,FullName:fullName,Caption:GraphNodeNotes.Preview(fullName,48));
            }).ToArray();
            var duplicates=captions.GroupBy(item=>item.Caption,StringComparer.OrdinalIgnoreCase)
                .Where(group=>group.Count()>1).Select(group=>group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach(var item in captions.Take(2))
            {
                var entry=item.Entry;
                string type=item.Type, fullName=item.FullName;
                string caption=duplicates.Contains(item.Caption)?item.Caption+" ["+entry.Id.ToString("N")[..8]+"]":item.Caption;
                var row=new Button {Name="InspectorOwnedRuleShortcut",Tag=entry.Id,FontSize=11,Padding=new Thickness(5,2),
                    HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                    Content=new TextBlock {Text="⚡ "+caption,TextTrimming=TextTrimming.CharacterEllipsis}};
                ToolTip.SetTip(row,fullName+" · "+type+"\n"+entry.Id.ToString("D"));
                Avalonia.Automation.AutomationProperties.SetName(row,fullName+" · "+type);
                Guid id=entry.Id;
                row.Click+=async(_,_)=>
                {
                    // Verify the exact selected object and digest again in ShowSceneGraphAsync before opening the node.
                    if(_hierarchyDrag is not null||digest is null||_inspectorRuleTarget!=target||_inspectorRuleDigest!=digest||
                        !TryInspectorHeaderTarget(out var scene,out var owner)||owner.Id!=target.Owner||
                        scene.SceneId!=target.Scene||_currentProject?.ProjectFilePath!=target.ProjectFile)return;
                    await ShowSceneGraphAsync(initialNode:id,expectedDigest:digest);
                };
                InspectorOwnedRuleShortcuts.Children.Add(row);
            }
            InspectorOwnedRuleShortcuts.IsVisible=InspectorOwnedRuleShortcuts.Children.Count>0;
        }
        catch(InvalidDataException)
        {
            // Unknown ownership metadata does not mean zero scripts. Leave the ordinary navigator available.
            ResetInspectorOwnedRules();
        }
    }

    /// <summary>Coalesce rapid selection changes and ignore results from obsolete scene reads.</summary>
    private async void RefreshOwnedParameters()
    {
        long request=++_ownedParameterRequest;
        if(OwnedParameterInspector is null || OwnedParameterRows is null)return;
        OwnedParameterInspector.IsVisible=false;
        OwnedParameterRows.Children.Clear();
        if(_currentProject is not {} project || _currentScene is not {} scene ||
            _selectedEntityId is not Guid owner || _groupSelection.Length>1)
        {ResetInspectorOwnedRules();return;}
        var target=new InspectorRuleTarget(project.ProjectFilePath,scene.SceneId,owner);
        if(_inspectorRuleTarget!=target){ResetInspectorOwnedRules();_inspectorRuleTarget=target;}
        bool Current()=>request==_ownedParameterRequest && ReferenceEquals(project,_currentProject) &&
            ReferenceEquals(scene,_currentScene) && _selectedEntityId==owner && _groupSelection.Length<=1;
        try
        {
            await Task.Delay(130);
            if(!Current())return;
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(!Current())return;
            RefreshInspectorOwnedRules(target,source);
            if(source is null||InspectorFavoritesOnly.IsChecked==true)return;
            var owners=SceneGraphDraft.ParameterOwners(source.Document);
            var heading=EditorLocalization.Get("OwnParameters");
            var terms=(InspectorSearch.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries);
            foreach(var variable in source.Document.Variables)
            {
                if(!owners.TryGetValue(variable.Id,out var binding)||binding.Entity!=owner ||
                    !terms.All(t=>(heading+" "+binding.Label).Contains(t,StringComparison.OrdinalIgnoreCase)))continue;
                string display=variable.DefaultValue?.ToString()??"0";
                if(binding.Toggle && display is "0" or "1")
                    display=EditorLocalization.Get(display=="1"?"OwnEnabled":"OwnDisabled");
                else if(SceneGraphDraft.IsColorParameter(source.Document,variable.Id,binding)&&int.TryParse(display,out int rgb))
                    display="#"+rgb.ToString("X6");
                else if(!binding.Toggle && binding.Minimum is int low && binding.Maximum is int high)
                    display+="   ["+low+" … "+high+"]";
                var row=new Button {HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Left,
                    Content=new TextBlock {Text=binding.Label+"   ·   "+display,TextWrapping=TextWrapping.Wrap},
                    IsEnabled=!_fixedObjects.Contains(owner)};
                ToolTip.SetTip(row,EditorLocalization.Get("OwnOpenSaved"));
                row.Click+=async (_,_)=>{
                    if(Current() && !_fixedObjects.Contains(owner))
                        await ShowSceneGraphAsync(initialObject:owner,initialParameter:variable.Id);
                };
                OwnedParameterRows.Children.Add(row);
            }
            if(OwnedParameterRows.Children.Count==0)return;
            OwnedParameterInspector.Header=heading+"   ·   "+OwnedParameterRows.Children.Count;
            OwnedParameterInspector.IsVisible=true;
            InspectorSearchStatus.IsVisible=false;
        }
        catch(Exception error)
        {
            if(Current()){ResetInspectorOwnedRules();System.Diagnostics.Debug.WriteLine(error.Message);}
        }
    }
}
