using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private long _ownedParameterRequest;

    /// <summary>Coalesce rapid selection changes and ignore results from obsolete scene reads.</summary>
    private async void RefreshOwnedParameters()
    {
        long request=++_ownedParameterRequest;
        if(OwnedParameterInspector is null || OwnedParameterRows is null)return;
        OwnedParameterInspector.IsVisible=false;
        OwnedParameterRows.Children.Clear();
        if(_currentProject is not {} project || _currentScene is not {} scene ||
            _selectedEntityId is not Guid owner || _groupSelection.Length>1 ||
            InspectorFavoritesOnly.IsChecked==true)return;
        bool Current()=>request==_ownedParameterRequest && ReferenceEquals(project,_currentProject) &&
            ReferenceEquals(scene,_currentScene) && _selectedEntityId==owner;
        try
        {
            await Task.Delay(130);
            if(!Current())return;
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(!Current()||source is null)return;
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
            if(Current()) System.Diagnostics.Debug.WriteLine(error.Message);
        }
    }
}
