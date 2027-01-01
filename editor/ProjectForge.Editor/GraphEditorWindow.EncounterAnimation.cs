using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private bool _authoringEncounterAnimation;

    private void AddEncounterAnimationButton(WrapPanel toolbar)
    {
        var button=MakeButton("EncounterAnimationTitle",OpenEncounterAnimation);
        button.Name="GraphEncounterAnimationButton";
        ToolTip.SetTip(button,T("EncounterAnimationHelp"));toolbar.Children.Add(button);
    }

    /// <summary>Bind only the exact existing NPC and known sole project state writer; recheck source revisions before one graph edit.</summary>
    private async void OpenEncounterAnimation()
    {
        if(_saving||_closePromptPending||_authoringEncounterAnimation)return;
        _authoringEncounterAnimation=true;
        var snapshot=_draft.Document;
        bool Current()=>IsVisible&&!_saving&&!_closePromptPending&&ReferenceEquals(snapshot,_draft.Document);
        try
        {
            var catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
            var report=await ProjectService.ReadProjectSharedKeysAsync(_project,_scene,snapshot,catalog);
            if(!Current())return;
            var dialog=new EncounterAnimationWindow(_project,_scene,snapshot,report);
            var options=await dialog.ShowDialog<EncounterAnimationSettings?>(this);
            if(options is null||!Current())return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var current=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            if(!Current()||current?.Digest!=_digest){_status.Text=T("EncounterAnimationUnavailable");return;}
            catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
            report=await ProjectService.ReadProjectSharedKeysAsync(_project,_scene,snapshot,catalog);
            if(!Current())return;
            if(!options.SourcesAvailable(_scene,snapshot)||!EncounterAnimationWindow.ProjectKeyAvailable(report,_scene.SceneId,options.EntityId,options.StateKey))
            {_status.Text=T(report.Incomplete?"ScriptMultiDialogueScanIncomplete":"EncounterAnimationKeyConflict");return;}
            TryEdit(()=>{
                _selected=_draft.InsertEncounterAnimation(_scene,options);
                _armed=null;Refresh();if(_selected is Guid id)FocusNode(id);
                _status.Text=T("EncounterAnimationApplied");
            });
        }
        catch(Exception error)when(error is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or GraphDiagnosticException or ArgumentException)
        {if(Current())_status.Text=error.Message;}
        finally{_authoringEncounterAnimation=false;}
    }
}

/// <summary>Configure exact existing animations, with actual first-frame previews for every state and no scene mutation.</summary>
internal sealed class EncounterAnimationWindow:Window
{
    private sealed record EntityChoice(ForgeSceneEntity Entity)
    {
        public override string ToString()=>PortalRepairWindow.Destination.Safe(Entity.Name)+" · "+Entity.Id.ToString("N")[..8];
    }
    private sealed record ClipChoice(NamedSpriteClip Clip)
    {
        public override string ToString()=>PortalRepairWindow.Destination.Safe(Clip.Name)+" · "+Clip.Id.ToString("N")[..8];
    }

    /// <summary>Use exact authored sites; an incomplete or ambiguous known writer catalogue cannot authorize a binding.</summary>
    internal static bool ProjectKeyAvailable(ProjectSharedKeyReport report,Guid scene,Guid entity,string key)
    {
        if(report.Incomplete||!GraphNodeTypes.IsSessionWatchKey(key))return false;
        var row=report.Rows.SingleOrDefault(r=>r.Key==key);
        if(row is null||row.References.Sum(r=>r.Usage.BehaviourWrites)!=1||row.References.Sum(r=>r.Usage.GraphWrites)!=0)return false;
        var owner=row.References.SingleOrDefault(r=>r.SceneId==scene&&r.Usage.BehaviourWrites==1);
        if(owner is null||owner.SitesTruncated)return false;
        var sites=(owner.Sites??[]).Where(s=>s.Writes).ToArray();
        return sites.Length==1&&sites[0].Id==entity&&sites[0].Kind=="SharedKeySiteBehaviour"&&sites[0].Key==key;
    }

    internal EncounterAnimationWindow(ForgeProjectManifest project,ForgeSceneManifest scene,GraphDocument source,ProjectSharedKeyReport report)
    {
        string L(string key)=>EditorLocalization.Get(key);
        string F(string key,params object[] args)=>EditorLocalization.Format(key,args);
        Title=L("EncounterAnimationTitle");Name="EncounterAnimationWindow";Width=870;Height=690;MinWidth=650;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var cache=new ProjectBitmapCache(Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!,33554432,exactPathIdentity:true);
        var candidates=EncounterAnimationSettings.AvailableEntities(scene,source);
        var available=candidates.Where(e=>SceneDecorBehaviour.Read(e) is {} settings&&ProjectKeyAvailable(report,scene.SceneId,e.Id,settings.StateKey))
            .Select(e=>new EntityChoice(e)).OrderBy(e=>e.Entity.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(e=>e.Entity.Id).ToArray();
        var entity=new ComboBox{Name="EncounterAnimationNpc",ItemsSource=available,HorizontalAlignment=HorizontalAlignment.Stretch};
        var stateKey=new TextBlock{Name="EncounterAnimationKey",TextWrapping=TextWrapping.Wrap};
        var combos=Enumerable.Range(0,4).Select(i=>new ComboBox{Name="EncounterAnimationClip"+i,HorizontalAlignment=HorizontalAlignment.Stretch}).ToArray();
        string[] labels=[L("EncounterAnimationPatrol"),L("EncounterAnimationApproach"),L("EncounterAnimationReturn"),L("EncounterAnimationPause")];
        StackPanel Field(string title,Control control)=>new(){Spacing=3,Children={new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap},control}};
        var selection=new StackPanel{Spacing=10,Children={new TextBlock{Text=L("EncounterAnimationHelp"),TextWrapping=TextWrapping.Wrap},Field(L("EncounterAnimationNpc"),entity),stateKey}};
        for(int i=0;i<4;i++)selection.Children.Add(Field(labels[i],combos[i]));
        selection.Children.Add(new TextBlock{Text=L("EncounterAnimationLimits"),TextWrapping=TextWrapping.Wrap,Opacity=.8});
        var states=new StackPanel{Spacing=8,Children={new TextBlock{Text=L("EncounterAnimationPreview"),TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold}}};
        var previews=Enumerable.Range(0,5).Select(i=>new Image{Name="EncounterAnimationImage"+i,Width=58,Height=58,Stretch=Stretch.Uniform}).ToArray();
        var descriptions=Enumerable.Range(0,5).Select(i=>new TextBlock{Name="EncounterAnimationDescription"+i,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center}).ToArray();
        for(int i=0;i<5;i++)
        {
            var row=new Grid{ColumnDefinitions=new("64,*"),ColumnSpacing=7};row.Children.Add(new Border{Background=Brush.Parse("#111720"),CornerRadius=new CornerRadius(4),Child=previews[i]});
            Grid.SetColumn(descriptions[i],1);row.Children.Add(descriptions[i]);states.Children.Add(StudioAssetCatalog.Surface(row));
        }
        var status=new TextBlock{Name="EncounterAnimationStatus",TextWrapping=TextWrapping.Wrap};
        var apply=new Button{Name="EncounterAnimationApply",Content=L("EncounterAnimationApply")};apply.Classes.Add("primary");
        var cancel=new Button{Content=L("Cancel")};
        var footer=new StackPanel{Spacing=5,Children={status,new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}}}};
        var grid=new Grid{ColumnDefinitions=new("*,12,*")};grid.Children.Add(new ScrollViewer{Content=selection});
        var right=new ScrollViewer{Content=states};Grid.SetColumn(right,2);grid.Children.Add(right);
        var dock=new DockPanel{Margin=new Thickness(14),LastChildFill=true};DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);dock.Children.Add(grid);Content=dock;
        ForgeSceneEntity? Selected()=> (entity.SelectedItem as EntityChoice)?.Entity;
        EncounterAnimationSettings Values()=>new(Selected()?.Id??Guid.Empty,Selected() is {} e?SceneDecorBehaviour.Read(e)?.StateKey??"":"",combos.Select(c=>(c.SelectedItem as ClipChoice)?.Clip.Id??Guid.Empty).ToArray());
        void Preview(int index,NamedSpriteClip? clip)
        {
            previews[index].Source=null;
            string title=index<4?labels[index]:L("EncounterAnimationUnknown");
            if(clip is null){descriptions[index].Text=title+"\n"+L(index==4?"EncounterAnimationKeepClip":"EncounterAnimationChooseClip");return;}
            var frame=clip.Clip.FrameAt(clip.Clip.Reverse?clip.Clip.Frames.Length-1:0);
            var bitmap=cache.Get(frame.Path);
            if(bitmap is not null&&SceneSpriteRegion.Pixels(bitmap,frame.Region) is not null)previews[index].Source=SceneSpriteRegion.Image(bitmap,frame.Region);
            descriptions[index].Text=title+"\n"+F("EncounterAnimationClipInfo",PortalRepairWindow.Destination.Safe(clip.Name),clip.Clip.Frames.Length,clip.Clip.FramesPerSecond)+
                "\n"+L(clip.Clip.Loop?"EncounterAnimationLoop":"EncounterAnimationHold")+(previews[index].Source is null?" · "+L("EncounterAnimationPreviewMissing"):"");
            ToolTip.SetTip(descriptions[index],clip.Id.ToString("D")+"\n"+frame.Path);
        }
        bool Ready(EncounterAnimationSettings v)=>v.IsValid&&v.SourcesAvailable(scene,source)&&ProjectKeyAvailable(report,scene.SceneId,v.EntityId,v.StateKey);
        void Refresh()
        {
            var values=Values();var selected=Selected();
            stateKey.Text=F("EncounterAnimationKey",values.StateKey.Length==0?"—":values.StateKey);
            ToolTip.SetTip(entity,selected?.Id.ToString("D"));
            for(int i=0;i<4;i++)Preview(i,(combos[i].SelectedItem as ClipChoice)?.Clip);
            Preview(4,selected is null?null:SceneAnimationLibrary.Read(selected)?.Find(EncounterAnimationSettings.FallbackClip(selected)));
            apply.IsEnabled=Ready(values);
            status.Text=report.Incomplete?L("ScriptMultiDialogueScanIncomplete"):candidates.Length==0?L("EncounterAnimationNeedsNpc"):
                available.Length==0?L("EncounterAnimationKeyConflict"):apply.IsEnabled?L("EncounterAnimationReady"):L("EncounterAnimationUnavailable");
        }
        void UpdateEntity()
        {
            var clips=Selected() is {} e?EncounterAnimationSettings.AvailableClips(e).Select(c=>new ClipChoice(c)).ToArray():[];
            foreach(var combo in combos){combo.ItemsSource=clips;combo.SelectedIndex=clips.Length==1?0:-1;combo.IsEnabled=clips.Length>0;}
            Refresh();
        }
        entity.SelectionChanged+=(_,_)=>UpdateEntity();foreach(var combo in combos)combo.SelectionChanged+=(_,_)=>Refresh();
        apply.Click+=(_,_)=>{var values=Values();if(Ready(values))Close(values);else Refresh();};cancel.Click+=(_,_)=>Close(null);
        Closed+=(_,_)=>{foreach(var preview in previews)preview.Source=null;cache.Dispose();};
        entity.SelectedIndex=available.Length==1?0:-1;UpdateEntity();
    }
}
