using Avalonia.Controls;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class HudEditorWindow
{
    private Button? _dataOpen,_dataUndo;
    private HudDocument? _dataBefore,_dataAfter;
    private bool _dataBusy;

    /// <summary>Expose actual game data in the primary ready-tools area, independent of the selected object.</summary>
    private void AddGameDataSourceTools(Grid toolbar)
    {
        if(_reuseContext is null)return;
        _dataOpen=Button("HudDataTitle",async()=>await PickGameDataAsync());_dataOpen.Name="HudDataOpen";
        _dataUndo=Button("HudDataUndo",UndoGameData);_dataUndo.Name="HudDataUndo";_dataUndo.IsEnabled=false;
        _dataOpen.FontSize=_dataUndo.FontSize=12;
        ToolTip.SetTip(_dataOpen,T("HudDataHelp"));
        Grid.SetRow(_dataOpen,2);Grid.SetRow(_dataUndo,2);Grid.SetColumn(_dataUndo,1);
        toolbar.Children.Add(_dataOpen);toolbar.Children.Add(_dataUndo);
    }
    private void RefreshGameDataTools()
    {
        if(_dataOpen is not null)_dataOpen.IsEnabled=!_dataBusy&&!_manipulation.GestureActive;
        if(_dataUndo is not null)_dataUndo.IsEnabled=!_dataBusy&&!_manipulation.GestureActive&&_dataBefore is not null&&ReferenceEquals(_dataAfter,_draft);
    }

    /// <summary>Read the real saved graph/catalog and stage a single reviewed HUD edit, with no change on cancellation.</summary>
    private async Task PickGameDataAsync()
    {
        if(_dataBusy||_manipulation.GestureActive||_reuseContext is not {} context||!context.Current())return;
        int index=_list.SelectedIndex;var before=_draft;var source=before;
        if(index>=0)
        {
            if(!TryReadSelection(index,out var pending,out var elements))return;
            if(!Items.SequenceEqual(elements))source=pending;
        }
        HudText? target=index>=0?HudGameDataSources.Elements(source)[index]:null;
        bool Current()=>IsVisible&&ReferenceEquals(before,_draft)&&context.Current()&&!_manipulation.GestureActive&&_list.SelectedIndex==index;
        _dataBusy=true;RefreshGameDataTools();
        try
        {
            var graph=await ProjectService.ReadSceneGraphSourceAsync(context.Project,context.Target);
            if(!Current())return;
            bool sameGraph=graph?.Document is {} document&&_sessionGraph is not null&&
                GraphJson.Serialize(document).SequenceEqual(GraphJson.Serialize(_sessionGraph))||graph is null&&_sessionGraph is null;
            if(!sameGraph){_status.Text=T("HudDataChanged");return;}
            var prospective=SceneHud.Write(context.Target,source);
            var catalog=await context.Service.LoadSceneCatalogAsync(context.Project,prospective);
            var report=await ProjectService.ReadProjectSharedKeysAsync(context.Project,prospective,graph?.Document,catalog);
            if(!Current())return;
            var rows=HudGameDataSources.Rows(graph?.Document,context.Target.Entities,report);
            bool canRebind=target is {} selectedTarget&&selectedTarget is not HudImage and not HudButton&&
                (selectedTarget is HudMeter||graph?.Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&
                    SceneGraphDraft.ReadId(n,"element_id")==selectedTarget.Id)!=true);
            var result=await new HudGameDataWindow(source,rows,report,target,canRebind,_preview.ReadImage,_preview.ReadValue)
                .ShowDialog<HudGameDataWindow.Result?>(this);
            if(result is null||!Current())return;
            // Do not accept a disappeared local UUID, stale graph source or changed remote producer.
            var latestGraph=await ProjectService.ReadSceneGraphSourceAsync(context.Project,context.Target);
            if(!Current()||latestGraph?.Digest!=graph?.Digest){_status.Text=T("HudDataChanged");return;}
            if(result.Request.Source.Binding.Source==HudValueSource.SessionInt)
            {
                var remote=result.Request.Source.References.Where(r=>r.SceneId!=context.Target.SceneId).ToArray();
                if(remote.Length>0)
                {
                    var latest=await context.Service.LoadSceneCatalogAsync(context.Project,prospective);
                    foreach(var reference in remote)
                    {
                        var old=catalog.SingleOrDefault(scene=>scene.SceneId==reference.SceneId);
                        var current=latest.SingleOrDefault(scene=>scene.SceneId==reference.SceneId);
                        if(old is null||current is null||old.SourceRevision is null||current.SourceRevision!=old.SourceRevision)
                        {_status.Text=T("HudDataChanged");return;}
                        if(reference.SavedGraphDigest is not null)
                        {
                            var producer=await ProjectService.ReadSceneGraphSourceAsync(context.Project,current);
                            if(producer?.Digest!=reference.SavedGraphDigest){_status.Text=T("HudDataChanged");return;}
                        }
                        else if(reference.Usage.GraphReads>0||reference.Usage.GraphWrites>0)
                        {_status.Text=T("HudDataChanged");return;}
                        if(!Current())return;
                    }
                }
            }
            latestGraph=await ProjectService.ReadSceneGraphSourceAsync(context.Project,context.Target);
            if(latestGraph?.Digest!=graph?.Digest||!Current()||index>=0&&(!TryReadSelection(index,out _,out var live)||!live.SequenceEqual(HudGameDataSources.Elements(source))))
            {_status.Text=T("HudDataChanged");return;}
            SceneHud.ValidateBindings(SceneHud.Write(context.Target,result.Candidate),latestGraph?.Document);
            _dataBefore=source;_dataAfter=result.Candidate;_draft=result.Candidate;
            Refresh(Array.FindIndex(Items,item=>item.Id==result.Selection));_status.Text=T("HudDataAdded");
        }
        catch(Exception error)when(error is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException or
            System.Text.Json.JsonException or ArgumentException or GraphDiagnosticException)
        {if(IsVisible)_status.Text=error.Message;}
        finally{_dataBusy=false;RefreshGameDataTools();}
    }

    /// <summary>Only the last exact data edit may be undone locally; never erase subsequent form edits.</summary>
    private void UndoGameData()
    {
        if(_dataUndo?.IsEnabled!=true||_manipulation.GestureActive||!Apply()||_dataBefore is null||!ReferenceEquals(_dataAfter,_draft))return;
        _draft=_dataBefore;_dataBefore=_dataAfter=null;Refresh(_list.SelectedIndex);_status.Text=T("HudDataUndone");
    }
}
