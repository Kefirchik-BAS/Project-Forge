using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Exact local collider and its eligibility; a filtered-out row still belongs to the reviewed scope.</summary>
internal sealed record GroupColliderRemovalRow(Guid Id,string Name,SceneBox2D? Shape,string? Blocked)
{
    internal bool Remove=>Shape.HasValue&&Blocked is null;
}

internal sealed record GroupColliderRemovalReview(GroupColliderRemovalRow[] Rows,ForgeSceneManifest Scene)
{
    internal bool CanApply=>Rows.Any(row=>row.Remove)&&Rows.All(row=>row.Blocked is null);
}

/// <summary>Delete only explicit collider components, never silently retire constraints or change player/graph ownership.</summary>
internal static class GroupColliderRemovalPlan
{
    internal static GroupColliderRemovalReview Review(ForgeSceneManifest scene,ForgeSceneEntity[] selected,
        IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden,GroupComponentRemovalGuard guard)
    {
        if(selected.Length is <2 or >GroupColliderPlan.Limit||selected.Select(e=>e.Id).Distinct().Count()!=selected.Length)
            throw new InvalidDataException(EditorLocalization.Get("GroupColliderInvalid"));
        var byId=scene.Entities.ToDictionary(e=>e.Id);
        if(selected.Any(e=>!byId.TryGetValue(e.Id,out var current)||!ReferenceEquals(e,current)))
            throw new InvalidDataException(EditorLocalization.Get("GroupColliderChanged"));
        var jointBodies=new HashSet<Guid>();
        foreach(var entity in scene.Entities)
            if(SceneDistanceJoint2D.Read(entity) is {} joint){jointBodies.Add(entity.Id);jointBodies.Add(joint.Target);}
        Guid? player=ScenePlayer.Read(scene).Id;
        var rows=selected.Select(entity=>
        {
            var shape=SceneBox2D.Read(entity);
            if(shape is null)return new GroupColliderRemovalRow(entity.Id,entity.Name,null,null);
            string? blocked=locked.Contains(entity.Id)||hidden.Contains(entity.Id)?"GroupColliderProtected":
                entity.PrefabInstance is not null?"GroupColliderLinked":
                entity.Id==player?"GroupColliderRemovePlayer":
                jointBodies.Contains(entity.Id)?"GroupColliderRemoveJoint":
                SceneDecorBehaviour.Read(entity) is not null?"GroupColliderRemoveBehaviour":
                !guard.Known?"GroupColliderRemoveGraphUnavailable":
                guard.References.Contains(entity.Id)||SceneCSharpBehaviour.Read(entity) is not null?"GroupColliderRemoveReferenced":null;
            return new GroupColliderRemovalRow(entity.Id,entity.Name,shape,blocked);
        }).ToArray();
        if(rows.Any(row=>row.Blocked is not null)||!rows.Any(row=>row.Remove))return new(rows,scene);
        var ids=rows.Where(row=>row.Remove).Select(row=>row.Id).ToHashSet();
        var updated=scene.Entities.Select(entity=>ids.Contains(entity.Id)?SceneBox2D.Write(entity,null):entity).ToArray();
        // Existing constraints must still be valid: do not use Prune, which would retire them.
        SceneDistanceJoint2D.ValidateScene(updated);
        ProjectService.ValidateLinkedPrefabScene(updated);
        return new(rows,scene with{Entities=updated});
    }
}

/// <summary>Explicit, reversible bulk deletion review with exact identity search, local geometry and all-target summary.</summary>
internal sealed class GroupColliderRemovalWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal GroupColliderRemovalWindow(GroupColliderRemovalReview review)
    {
        Title=T("GroupColliderRemoveTitle");Width=930;Height=625;MinWidth=680;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var search=new TextBox{Name="GroupColliderRemoveSearch",MaxLength=180,PlaceholderText=T("StudioIdentitySearchHint")};
        var filter=new ComboBox{Name="GroupColliderRemoveFilter",HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=0,
            ItemsSource=new[]{T("GroupColliderAll"),T("GroupColliderRemoveEligible"),T("GroupColliderBlocked"),T("GroupColliderRemoveMissing")}};
        var list=new ListBox{Name="GroupColliderRemoveRows"};
        var shown=new TextBlock{Name="GroupColliderRemoveShown",FontSize=11,Opacity=.8};
        var details=new TextBlock{Name="GroupColliderRemoveDetails",TextWrapping=TextWrapping.Wrap};
        var preview=new RemovalSample{Name="GroupColliderRemovePreview",MinHeight=110};
        string State(GroupColliderRemovalRow row)=>row.Blocked is {} error?T(error):row.Remove?T("GroupColliderRemoveEligible"):T("GroupColliderRemoveMissing");
        string Kind(SceneBox2D box)=>T(box.IsTrigger?"GroupColliderRemoveTrigger":box.Dynamic?"GroupColliderRemoveDynamic":
            box.Moving?"GroupColliderRemoveMoving":box.OneWay?"GroupColliderRemoveOneWay":"GroupColliderRemoveStatic");
        list.ItemTemplate=new FuncDataTemplate<GroupColliderRemovalRow>((row,_)=>
        {
            if(row is null)return null;
            var status=new TextBlock{Text=State(row),TextWrapping=TextWrapping.Wrap,FontSize=12};
            if(row.Blocked is not null)status.Foreground=Brushes.Gold;
            return new StackPanel{Spacing=3,Margin=new Thickness(4),Children={
                new TextBlock{Text=row.Name+" · "+row.Id.ToString("D"),TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold},status}};
        });
        void Select()
        {
            var row=list.SelectedItem as GroupColliderRemovalRow;
            preview.Shape=row?.Shape;preview.Eligible=row?.Remove==true;
            details.Text=row is null?T("GroupColliderRemoveSelect"):
                row.Shape is {} box?State(row)+"\n"+Kind(box)+"\n"+EditorLocalization.Format("GroupColliderDimensions",box.Width,box.Height,box.Layer)+
                    "\n"+EditorLocalization.Format("GroupColliderRemoveOffset",box.OffsetX,box.OffsetY,box.CollidesWith)+
                    "\n"+(box.Mask is {} mask?EditorLocalization.Format("GroupColliderRemoveMask",(int)Math.Sqrt(mask.Length)):T("GroupColliderRemoveRectangle")):State(row);
        }
        void Filter()
        {
            string query=search.Text?.Trim()??"";Guid? old=(list.SelectedItem as GroupColliderRemovalRow)?.Id;
            var rows=review.Rows.Where(row=>(row.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||row.Id.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase))&&
                (filter.SelectedIndex switch{1=>row.Remove,2=>row.Blocked is not null,3=>!row.Shape.HasValue,_=>true})).ToArray();
            list.ItemsSource=rows;list.SelectedItem=rows.FirstOrDefault(row=>row.Id==old)??rows.FirstOrDefault();
            shown.Text=EditorLocalization.Format("GroupColliderShown",rows.Length,review.Rows.Length);Select();
        }
        search.TextChanged+=(_,_)=>Filter();filter.SelectionChanged+=(_,_)=>Filter();list.SelectionChanged+=(_,_)=>Select();
        var header=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=EditorLocalization.Format("GroupColliderRemoveCount",review.Rows.Count(row=>row.Remove),review.Rows.Count(row=>row.Blocked is not null),
                review.Rows.Count(row=>!row.Shape.HasValue)),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=T("GroupColliderRemoveHelp"),TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=T("GroupColliderRemoveBlockedHelp"),TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold,IsVisible=review.Rows.Any(row=>row.Blocked is not null)}}});
        var left=new Grid{RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=5,Children={search}};
        Grid.SetRow(filter,1);left.Children.Add(filter);Grid.SetRow(list,2);left.Children.Add(list);Grid.SetRow(shown,3);left.Children.Add(shown);
        var right=new Grid{RowDefinitions=new("*,Auto"),RowSpacing=6,Children={preview}};
        Grid.SetRow(details,1);right.Children.Add(details);
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("1.2*,6,*"),RowSpacing=8,ColumnSpacing=6};
        Grid.SetColumnSpan(header,3);grid.Children.Add(header);
        var listSection=StudioDialog.Section(T("GroupColliderResults"),left);Grid.SetRow(listSection,1);grid.Children.Add(listSection);
        StudioDialog.Divider(grid,1,1,"GroupColliderRemoveDivider");
        var detailSection=StudioDialog.Section(T("GroupColliderRemoveGeometry"),right);Grid.SetColumn(detailSection,2);Grid.SetRow(detailSection,1);grid.Children.Add(detailSection);
        var cancel=new Button{Name="GroupColliderRemoveCancel",Content=T("Cancel"),IsCancel=true};
        var apply=new Button{Name="GroupColliderRemoveApply",Content=T("GroupColliderRemoveApply"),IsEnabled=review.CanApply};apply.Classes.Add("primary");
        cancel.Click+=(_,_)=>Close(null);apply.Click+=(_,_)=>{if(review.CanApply)Close(review);};
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetColumnSpan(footer,3);Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;Filter();
    }

    /// <summary>Render the exact local mask inside its own dimensions, not a reconstruction of world collision.</summary>
    private sealed class RemovalSample:Control
    {
        private SceneBox2D? _shape;private bool _eligible;
        internal SceneBox2D? Shape{get=>_shape;set{_shape=value;InvalidateVisual();}}
        internal bool Eligible{get=>_eligible;set{_eligible=value;InvalidateVisual();}}
        public override void Render(DrawingContext context)
        {
            base.Render(context);context.DrawRectangle(Brush.Parse("#171C25"),null,new Rect(Bounds.Size));
            if(_shape is not {} box||Bounds.Width<24||Bounds.Height<24)return;
            double scale=Math.Min((Bounds.Width-24)/box.Width,(Bounds.Height-24)/box.Height);
            double w=box.Width*scale,h=box.Height*scale;
            var rect=new Rect((Bounds.Width-w)/2,(Bounds.Height-h)/2,w,h);
            var fill=Brush.Parse(_eligible?"#55E6B25B":"#555C6570");var stroke=new Pen(_eligible?Brushes.Goldenrod:Brushes.Gray,1.5);
            if(box.Mask is {} mask)
            {
                int side=(int)Math.Sqrt(mask.Length);double dx=w/side,dy=h/side;
                for(int y=0;y<side;y++)for(int x=0;x<side;)
                {
                    if(mask[y*side+x]!='1'){x++;continue;}
                    int start=x;while(x<side&&mask[y*side+x]=='1')x++;
                    context.DrawRectangle(fill,null,new Rect(rect.X+start*dx,rect.Y+y*dy,(x-start)*dx,dy));
                }
                context.DrawRectangle(null,stroke,rect);
            }
            else context.DrawRectangle(fill,stroke,rect);
            if(_eligible)
            {
                var pen=new Pen(Brushes.Goldenrod,2);
                context.DrawLine(pen,rect.TopLeft,rect.BottomRight);context.DrawLine(pen,rect.BottomLeft,rect.TopRight);
            }
        }
    }
}
