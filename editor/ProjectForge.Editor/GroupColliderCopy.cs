using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>One reviewed existing collider; only geometry fields may differ between Before and After.</summary>
internal sealed record GroupColliderCopyRow(Guid Id,string Name,SceneBox2D? Before,SceneBox2D? After,string? Blocked)
{
    internal bool Changed=>Blocked is null&&Before.HasValue&&After.HasValue&&Before!=After;
}
internal sealed record GroupColliderCopyReview(Guid Source,SceneBox2D? Shape,GroupColliderCopyRow[] Rows,string? Error)
{
    internal bool CanApply=>Error is null&&Shape.HasValue&&Rows.Any(row=>row.Changed)&&Rows.All(row=>row.Blocked is null);
}
internal sealed record GroupColliderCopySource(Guid Id,string Name)
{
    public override string ToString()=>Name+" · "+Id.ToString("D");
}

/// <summary>Copy a complete local geometry to existing compatible bodies without copying their physical/gameplay configuration.</summary>
internal static class GroupColliderCopyPlan
{
    internal const int Limit=256;
    internal static string? Blocked(ForgeSceneEntity entity,SceneBox2D? shape,IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden)=>
        locked.Contains(entity.Id)||hidden.Contains(entity.Id)?"GroupColliderProtected":
        entity.PrefabInstance is not null?"GroupColliderLinked":
        shape is null?"GroupColliderCopyMissing":shape.Value.IsTrigger?"GroupColliderCopyTrigger":null;

    /// <summary>Return only canonical geometry fields; preserve body kind, layer/filter, dynamics, route and all other settings.</summary>
    internal static SceneBox2D WithGeometry(SceneBox2D target,SceneBox2D source)=>target with
    {Width=source.Width,Height=source.Height,OffsetX=source.OffsetX,OffsetY=source.OffsetY,Mask=source.Mask};

    /// <summary>Re-encode the collider with its existing validated writer and keep serialized component ordering.</summary>
    private static ForgeSceneEntity ReplaceShape(ForgeSceneEntity entity,SceneBox2D shape)
    {
        var written=SceneBox2D.Write(entity,shape);
        if(SceneBox2D.Read(written)!=shape)throw new InvalidDataException(EditorLocalization.Get("GroupColliderCopyInvalid"));
        var collider=written.Components.Single(c=>c.TypeId==SceneBox2D.TypeId);
        return entity with{Components=entity.Components.Select(c=>c.TypeId==SceneBox2D.TypeId?collider:c).ToArray()};
    }

    /// <summary>Preview the exact source and every selected target. A single incompatible target blocks all changes.</summary>
    internal static GroupColliderCopyReview Review(ForgeSceneEntity[] selected,Guid source,
        IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden)
    {
        if(selected.Length is <2 or >Limit||selected.Select(e=>e.Id).Distinct().Count()!=selected.Length||
            selected.SingleOrDefault(e=>e.Id==source) is not { } lead)
            return new(source,null,[],"GroupColliderCopyInvalid");
        var shape=SceneBox2D.Read(lead);
        if(Blocked(lead,shape,locked,hidden) is { } error)return new(source,shape,[],error);
        var rows=new List<GroupColliderCopyRow>();
        foreach(var entity in selected.Where(e=>e.Id!=source))
        {
            var before=SceneBox2D.Read(entity);
            string? blocked=Blocked(entity,before,locked,hidden);
            if(blocked is null&&before!.Value.OneWay&&shape!.Value.Mask is not null)blocked="GroupColliderCopyOneWay";
            SceneBox2D? proposed=null;
            if(blocked is null)
            {
                proposed=WithGeometry(before!.Value,shape!.Value);
                if(proposed!=before)
                {
                    try{_=ReplaceShape(entity,proposed.Value);}
                    catch(InvalidDataException){blocked="GroupColliderCopyInvalid";proposed=null;}
                }
            }
            rows.Add(new(entity.Id,entity.Name,before,proposed,blocked));
        }
        return new(source,shape,rows.ToArray(),null);
    }

    /// <summary>Apply a complete valid review to the still-exact source/target entities only, never creating missing shapes.</summary>
    internal static ForgeSceneManifest Apply(ForgeSceneManifest scene,ForgeSceneEntity[] selected,GroupColliderCopyReview review)
    {
        if(!review.CanApply)return scene;
        if(selected.Any(e=>!scene.Entities.Any(current=>ReferenceEquals(current,e)))||
            SceneBox2D.Read(selected.Single(e=>e.Id==review.Source))!=review.Shape||
            !selected.Where(e=>e.Id!=review.Source).Select(e=>e.Id).ToHashSet().SetEquals(review.Rows.Select(row=>row.Id)))
            throw new InvalidDataException(EditorLocalization.Get("GroupColliderChanged"));
        var changes=review.Rows.Where(row=>row.Changed).ToDictionary(row=>row.Id);
        var entities=scene.Entities.Select(entity=>
        {
            if(!changes.TryGetValue(entity.Id,out var row))return entity;
            if(SceneBox2D.Read(entity)!=row.Before||row.After is not { } shape)
                throw new InvalidDataException(EditorLocalization.Get("GroupColliderChanged"));
            return ReplaceShape(entity,shape);
        }).ToArray();
        ProjectService.ValidateLinkedPrefabScene(entities);
        return scene with{Entities=entities};
    }
}

/// <summary>Exact local geometry review plus a read-only normalized mask drawing for the selected source.</summary>
internal sealed class GroupColliderCopyWindow:Window
{
    private readonly ForgeSceneEntity[] _selected;
    private readonly IReadOnlySet<Guid> _locked,_hidden;
    private readonly ComboBox _sources=new(){Name="GroupColliderCopySource",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly ListBox _rows=new(){Name="GroupColliderCopyRows"};
    private readonly Border _mask=new(){Name="GroupColliderCopyMask",Height=100,Background=new SolidColorBrush(Color.Parse("#191E27"))};
    private readonly TextBlock _summary=new(){Name="GroupColliderCopySummary",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _status=new(){Name="GroupColliderCopyStatus",Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap};
    private readonly Button _apply=new(){Name="GroupColliderCopyApply",Content=T("GroupColliderCopyApply"),IsEnabled=false};
    private GroupColliderCopyReview? _shown;
    private static string T(string key)=>EditorLocalization.Get(key);
    internal GroupColliderCopyWindow(ForgeSceneEntity[] selected,IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden)
    {
        _selected=selected;_locked=locked;_hidden=hidden;
        Title=T("GroupColliderCopyTitle");Width=760;Height=585;MinWidth=530;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        var top=new StackPanel{Spacing=5};
        top.Children.Add(new TextBlock{Text=T("GroupColliderCopyHelp"),TextWrapping=TextWrapping.Wrap});
        _sources.ItemsSource=selected.Where(e=>GroupColliderCopyPlan.Blocked(e,SceneBox2D.Read(e),locked,hidden) is null)
            .Select(e=>new GroupColliderCopySource(e.Id,e.Name)).ToArray();
        top.Children.Add(_sources);
        var preview=new Grid{ColumnDefinitions=new("150,*"),ColumnSpacing=9};
        preview.Children.Add(_mask);
        var label=new StackPanel{Spacing=4,Children={new TextBlock{Text=T("GroupColliderCopyPreview"),FontWeight=FontWeight.SemiBold},_summary,_status}};
        Grid.SetColumn(label,1);preview.Children.Add(label);top.Children.Add(preview);root.Children.Add(top);
        _rows.ItemTemplate=new FuncDataTemplate<GroupColliderCopyRow>((row,_)=>
        {
            var panel=new StackPanel{Spacing=2,Margin=new Thickness(3)};
            if(row is null)return panel;
            panel.Children.Add(new TextBlock{Text=row.Name+" · "+row.Id.ToString("D"),TextWrapping=TextWrapping.Wrap});
            panel.Children.Add(new TextBlock{Text=Geometry(row.Before)+" → "+(row.Blocked is null?Geometry(row.After):T(row.Blocked)),
                TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=row.Blocked is not null?Brushes.Gold:Brushes.White});
            return panel;
        });
        Grid.SetRow(_rows,1);root.Children.Add(_rows);
        var cancel=new Button{Name="GroupColliderCopyCancel",Content=T("Cancel"),IsCancel=true};cancel.Click+=(_,_)=>Close();
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
            Spacing=8,Children={cancel,_apply}};Grid.SetRow(actions,2);root.Children.Add(actions);Content=root;
        _sources.SelectionChanged+=(_,_)=>Refresh();
        _apply.Click+=(_,_)=>{
            if(_sources.SelectedItem is GroupColliderCopySource source&&_shown is {CanApply:true} shown&&shown.Source==source.Id)
            {
                var current=GroupColliderCopyPlan.Review(_selected,source.Id,_locked,_hidden);
                if(current.CanApply&&current.Shape==shown.Shape&&current.Rows.SequenceEqual(shown.Rows))Close(current);
                else Refresh();
            }else Refresh();
        };
        _sources.SelectedIndex=_sources.Items.Count>0?0:-1;Refresh();
    }

    /// <summary>Display dimensions and offsets exactly, with explicit rectangle/mask resolution.</summary>
    private static string Geometry(SceneBox2D? shape)
    {
        if(shape is not { } box)return "—";
        string mask=box.Mask is null?T("GroupColliderCopyRectangle"):
            EditorLocalization.Format("GroupColliderCopyMaskSize",(int)Math.Sqrt(box.Mask.Length));
        return $"{box.Width:G17} × {box.Height:G17}; X {box.OffsetX:G17}, Y {box.OffsetY:G17}; {mask}";
    }

    /// <summary>Draw the real source mask with the shared bounded drawing surface, rather than one visual per cell.</summary>
    private void Refresh()
    {
        _shown=_sources.SelectedItem is GroupColliderCopySource source?GroupColliderCopyPlan.Review(_selected,source.Id,_locked,_hidden):null;
        _rows.ItemsSource=_shown?.Rows??[];
        _mask.Child=null;
        if(_shown?.Shape is { } shape)
        {
            double scale=Math.Min(136/shape.Width,88/shape.Height);
            _mask.Child=new MaskSurface(shape.Mask?.ToCharArray()??new string('1',256).ToCharArray(),draft:false)
            {Width=Math.Max(2,shape.Width*scale),Height=Math.Max(2,shape.Height*scale),
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        }
        _summary.Text=Geometry(_shown?.Shape);
        int count=_shown?.Rows.Count(row=>row.Changed)??0;
        _status.Text=_shown?.Error is { } error?T(error):_shown is null?T("GroupColliderCopyNoSource"):
            _shown.Rows.Any(row=>row.Blocked is not null)?T("GroupColliderCopyBlocked"):
            count==0?T("GroupColliderCopyNoChange"):EditorLocalization.Format("GroupColliderCopyCount",count);
        _apply.IsEnabled=_shown?.CanApply==true;
    }
}

public partial class MainWindow
{
    /// <summary>Enable the group geometry operation alongside separate creation and physics editors.</summary>
    private void RefreshGroupColliderCopyActions(bool group,bool editable,bool hasCollider)
    {
        GroupColliderCopyButton.IsVisible=GroupColliderGeometryButton.IsVisible=group&&hasCollider;
        GroupColliderCopyButton.IsEnabled=GroupColliderCopyMenu.IsEnabled=GroupColliderGeometryButton.IsEnabled=GroupColliderGeometryMenu.IsEnabled=editable&&hasCollider;
    }

    /// <summary>Resize or shift existing collision contours; exact selection and protections must remain unchanged.</summary>
    private async void OnGroupColliderGeometryClick(object? sender,RoutedEventArgs args)
    {
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var project,out var scene,out var selected))return;
        if(selected.Length>GroupColliderCopyPlan.Limit)
        {SetStatus(EditorLocalization.Get("GroupGeometryInvalid"),warning:true);return;}
        var ids=selected.Select(e=>e.Id).ToHashSet();
        var hidden=_hiddenObjects.ToHashSet();var locked=_fixedObjects.ToHashSet();
        Dictionary<Guid,ForgeSceneEntity>? changes;
        _confirming=true;
        try{changes=await new GroupColliderGeometryWindow(selected,hidden).ShowDialog<Dictionary<Guid,ForgeSceneEntity>?>(this);}
        catch(Exception error){ReportError(EditorLocalization.Get("GroupGeometryTitle"),error);return;}
        finally{_confirming=false;}
        if(changes is null||changes.Count==0)return;
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var currentProject,out var currentScene,out var currentSelected)||
            !ReferenceEquals(project,currentProject)||!ReferenceEquals(scene,currentScene)||!ids.SetEquals(currentSelected.Select(e=>e.Id))||
            !hidden.SetEquals(_hiddenObjects)||!locked.SetEquals(_fixedObjects)||changes.Any(pair=>!ids.Contains(pair.Key)||
                pair.Value.Id!=pair.Key||hidden.Contains(pair.Key)))
        {SetStatus(EditorLocalization.Get("GroupColliderChanged"),warning:true);return;}
        var next=scene with{Entities=scene.Entities.Select(e=>changes.TryGetValue(e.Id,out var entity)?entity:e).ToArray()};
        ProjectService.ValidateLinkedPrefabScene(next.Entities);
        RememberScene();_currentScene=next;
        RefreshHierarchy(selectionIds:selected.Select(e=>e.Id).ToArray());
        SetStatus(EditorLocalization.Format("GroupGeometryDone",changes.Count));
    }

    /// <summary>Use the captured selection and scene exactly; no external resource IO, no implicit partial application.</summary>
    private async void OnGroupColliderCopyClick(object? sender,RoutedEventArgs args)
    {
        if(!TryGroupEditTargets(out var project,out var scene,out var selected)||
            _runtimeService is not null||_boundPreviewBusy||_bindingBusy||_hierarchyDrag is not null||_isPanning||
            _placementAsset is not null||_prefabPlacement is not null||_spritePickerMode||_dockPointer is not null||
            _brushStroke is not null||_eraseOperation is not null||_importingSprites)return;
        if(selected.Length>GroupColliderCopyPlan.Limit)
        {SetStatus(TCopy("GroupColliderCopyInvalid"),warning:true);return;}
        var ids=selected.Select(e=>e.Id).ToHashSet();
        var locked=_fixedObjects.ToHashSet();var hidden=_hiddenObjects.ToHashSet();
        bool ScopeValid()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&
            ids.SetEquals(SelectedIds())&&locked.SetEquals(_fixedObjects)&&hidden.SetEquals(_hiddenObjects)&&
            !_saving&&!_switching&&!_dragEntityId.HasValue&&_marquee is null&&_hierarchyDrag is null&&!_isPanning&&
            _placementAsset is null&&_prefabPlacement is null&&!_spritePickerMode&&_dockPointer is null&&
            _brushStroke is null&&_eraseOperation is null&&_runtimeService is null&&!_boundPreviewBusy&&!_bindingBusy&&!_importingSprites;
        _confirming=true;
        try
        {
            var review=await new GroupColliderCopyWindow(selected,locked,hidden).ShowDialog<GroupColliderCopyReview?>(this);
            if(review is null)return;
            if(!ScopeValid()){SetStatus(TCopy("GroupColliderChanged"),warning:true);return;}
            var current=GroupColliderCopyPlan.Review(selected,review.Source,locked,hidden);
            if(!current.CanApply||current.Shape!=review.Shape||!current.Rows.SequenceEqual(review.Rows))
            {SetStatus(TCopy("GroupColliderChanged"),warning:true);return;}
            var next=GroupColliderCopyPlan.Apply(scene,selected,current);
            if(ReferenceEquals(next,scene))return;
            RememberScene();_currentScene=next;RefreshHierarchy(selectionIds:ids.ToArray());
            SetStatus(EditorLocalization.Format("GroupColliderCopyDone",current.Rows.Count(row=>row.Changed)));
        }
        catch(Exception error){ReportError(TCopy("GroupColliderCopyTitle"),error);}
        finally{_confirming=false;}
    }
    private static string TCopy(string key)=>EditorLocalization.Get(key);
}
