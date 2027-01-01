using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Media;
using System.Globalization;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private CheckBox[] ZoneFilterControls => [ZoneFilter1,ZoneFilter2,ZoneFilter3,ZoneFilter4,ZoneFilter5,ZoneFilter6,ZoneFilter7,ZoneFilter8];

    /// <summary>Show an independent, nonblocking player zone; leave any solid collider untouched.</summary>
    private void RefreshTriggerZone(ForgeSceneEntity? entity)
    {
        if(ZoneWidthInput is null)return;
        var current=entity is null?null:SceneTriggerZone2D.Read(entity);
        var zone=current??new SceneTriggerZone2D(64,64);
        ZoneWidthInput.Text=zone.Width.ToString("R",CultureInfo.InvariantCulture);
        ZoneHeightInput.Text=zone.Height.ToString("R",CultureInfo.InvariantCulture);
        ZoneOffsetXInput.Text=zone.OffsetX.ToString("R",CultureInfo.InvariantCulture);
        ZoneOffsetYInput.Text=zone.OffsetY.ToString("R",CultureInfo.InvariantCulture);
        ZoneLayerChoice.SelectedIndex=zone.Layer-1;
        var filters=ZoneFilterControls;
        for(int i=0;i<filters.Length;i++)filters[i].IsChecked=(zone.CollidesWith&(1<<i))!=0;
        bool editable=entity is not null&&entity.PrefabInstance is null&&!_fixedObjects.Contains(entity.Id)&&
            !_hiddenObjects.Contains(entity.Id)&&_groupSelection.Length<=1&&SceneBox2D.Read(entity) is not {IsTrigger:true};
        TriggerZoneFields.IsEnabled=editable;
        ZoneRemove.IsEnabled=editable&&current.HasValue;
        ZoneOpenGraph.IsEnabled=entity is not null&&current.HasValue&&_groupSelection.Length<=1;
        ZoneConfigureScript.IsEnabled=ZoneOpenGraph.IsEnabled;
        ZoneFitSprite.IsVisible=ComponentBoundsCandidate(entity);
        bool animated=ZoneFitSprite.IsVisible&&entity is not null&&SceneAnimationLibrary.Read(entity) is not null;
        ZoneFitSprite.Content=EditorLocalization.Get(animated?"SpriteBoundsAnimationFit":"SpriteBoundsFit");
        Avalonia.Controls.ToolTip.SetTip(ZoneFitSprite,EditorLocalization.Get(animated?"SpriteBoundsAnimationHelp":"SpriteBoundsZoneHelp"));
        ZoneFitSprite.IsEnabled=editable&&ZoneFitSprite.IsVisible;
        ZoneStatus.Text=EditorLocalization.Get(entity is not null&&SceneBox2D.Read(entity) is {IsTrigger:true}?
            "TriggerZoneConflict":current.HasValue?"TriggerZoneConfigured":"TriggerZoneNone");
    }

    /// <summary>Use the exact sprite atlas geometry, without changing filters or other component values.</summary>
    private void OnFitTriggerZoneClick(object? sender,RoutedEventArgs args)
    {
        if(!ZoneFitSprite.IsEnabled||!TryTriggerZoneTarget(out var scene,out var entity))return;
        if(!TryComponentSpriteBounds(entity,out var basis))
        {SetStatus(EditorLocalization.Get("SpriteBoundsUnavailable"),warning:true);return;}
        var current=SceneTriggerZone2D.Read(entity)??new SceneTriggerZone2D(64,64);
        CommitTriggerZone(scene,entity,current with{Width=basis.Width,Height=basis.Height,OffsetX=0,OffsetY=0});
    }

    private bool TryTriggerZoneTarget(out ForgeSceneManifest scene,out ForgeSceneEntity entity)
    {
        scene=null!;entity=null!;
        return CanUseSceneSelectionSets()&&!_bindingBusy&&!_importingSprites&&_groupSelection.Length<=1&&!ProtectedSelection()&&
            TryInspectorTransformTarget(true,out scene,out entity,out var identity)&&!_hiddenObjects.Contains(identity.Entity)&&
            entity.PrefabInstance is null&&SceneBox2D.Read(entity) is not {IsTrigger:true};
    }

    /// <summary>Validate the complete scene and save just the detached zone's authored geometry as one history entry.</summary>
    private void CommitTriggerZone(ForgeSceneManifest scene,ForgeSceneEntity entity,SceneTriggerZone2D? value)
    {
        if(!ReferenceEquals(scene,_currentScene)||SceneTriggerZone2D.Read(entity)==value)return;
        try
        {
            var changed=SceneTriggerZone2D.Write(entity,value);
            var entities=scene.Entities.Select(item=>item.Id==entity.Id?changed:item).ToArray();
            SceneTriggerZone2D.ValidateScene(entities);
            ProjectService.ValidateLinkedPrefabScene(entities);
            RememberScene();_currentScene=scene with{Entities=entities};RefreshHierarchy(entity.Id);
            SetStatus(EditorLocalization.Get("TriggerZoneUpdated"));
        }
        catch(InvalidDataException error){SetStatus(error.Message,warning:true);}
    }

    private async void OnTriggerZoneApplyClick(object? sender,RoutedEventArgs args)
    {
        if(!TryTriggerZoneTarget(out var scene,out var entity))return;
        if(sender==ZoneRemove)
        {
            if(_currentProject is not {} project)return;
            try
            {
                var acquired=scene with{SourceRevision=_savedSceneRevision};
                await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
                var source=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
                if(source?.Document.Nodes.Any(n=>(n.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit) &&
                    SceneGraphDraft.ReadId(n,"entity_id")==entity.Id)==true)
                {SetStatus(EditorLocalization.Get("TriggerZoneUsed"),warning:true);return;}
                if(!ReferenceEquals(project,_currentProject)||!TryTriggerZoneTarget(out var current,out var actual)||
                    !ReferenceEquals(current,scene)||!ReferenceEquals(actual,entity))return;
                CommitTriggerZone(scene,entity,null);
            }
            catch(Exception error)when(error is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
            {SetStatus(error.Message,warning:true);}
            return;
        }
        static bool Number(TextBox field,out double value)=>double.TryParse(field.Text?.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&double.IsFinite(value);
        int filter=0;var controls=ZoneFilterControls;
        for(int i=0;i<controls.Length;i++)if(controls[i].IsChecked==true)filter|=1<<i;
        if(!Number(ZoneWidthInput,out double w)||!Number(ZoneHeightInput,out double h)||
            !Number(ZoneOffsetXInput,out double x)||!Number(ZoneOffsetYInput,out double y))
        {SetStatus(EditorLocalization.Get("TriggerZoneInvalid"),warning:true);return;}
        var next=new SceneTriggerZone2D(w,h,x,y,ZoneLayerChoice.SelectedIndex+1,filter);
        if(!next.IsValid){SetStatus(EditorLocalization.Get("TriggerZoneInvalid"),warning:true);return;}
        CommitTriggerZone(scene,entity,next);
    }

    private async void OnTriggerZoneGraphClick(object? sender,RoutedEventArgs args)
    {
        if(_currentScene?.Entities.FirstOrDefault(e=>e.Id==_selectedEntityId) is {} entity&&SceneTriggerZone2D.Read(entity).HasValue)
            await ShowSceneGraphAsync(initialObject:entity.Id);
    }

    /// <summary>Draw a local-axis zone distinct from collider and shadow, with the current object's exact world transform.</summary>
    private void DrawTriggerZoneGuide(ForgeSceneEntity entity,bool active=true)
    {
        if(_hiddenObjects.Contains(entity.Id)||SceneTriggerZone2D.Read(entity) is not {} zone)return;
        var pose=ForgeSceneTransform2D.Read(entity);
        double angle=pose.RotationDegrees*Math.PI/180,cos=Math.Cos(angle),sin=Math.Sin(angle);
        Point Corner(double x,double y)
        {
            x=(x+zone.OffsetX)*pose.ScaleX;y=(y+zone.OffsetY)*pose.ScaleY;
            return new(SceneCanvas.Bounds.Width/2+_cameraOffset.X+(pose.PositionX+x*cos-y*sin)*_cameraZoom,
                SceneCanvas.Bounds.Height/2+_cameraOffset.Y+(pose.PositionY+x*sin+y*cos)*_cameraZoom);
        }
        SceneCanvas.Children.Add(new Polygon{Tag="forge.trigger-zone-guide",
            Points=new Avalonia.Collections.AvaloniaList<Point>(Corner(-zone.Width/2,-zone.Height/2),Corner(zone.Width/2,-zone.Height/2),
                Corner(zone.Width/2,zone.Height/2),Corner(-zone.Width/2,zone.Height/2)),
            Stroke=Brushes.MediumSpringGreen,StrokeThickness=active?2:1,StrokeDashArray=new Avalonia.Collections.AvaloniaList<double>(5,3),
            Fill=new SolidColorBrush(Color.FromArgb(active?(byte)25:(byte)10,60,220,140)),
            Opacity=active?1:.55,IsHitTestVisible=false});
    }
}
