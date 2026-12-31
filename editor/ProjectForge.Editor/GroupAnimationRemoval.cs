using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Remove animation libraries while explicitly choosing the remaining static visual.</summary>
internal enum GroupAnimationRemovalMode { KeepBase, FreezeInitial }
internal sealed record GroupAnimationRemovalRow(Guid Id,string Name,int Clips,int Frames,string ClipDetails,
    string? BasePath,TileSourceRect? BaseRegion,string? InitialPath,TileSourceRect? InitialRegion,
    string? ResultPath,TileSourceRect? ResultRegion,string? Digest,PixelSize? Pixels,string? Blocked)
{
    internal bool Remove=>Clips>0&&Blocked is null;
}
internal sealed record GroupAnimationRemovalReview(GroupAnimationRemovalMode Mode,GroupAnimationRemovalRow[] Rows,ForgeSceneManifest Scene)
{
    internal bool CanApply=>Rows.Any(row=>row.Remove)&&Rows.All(row=>row.Blocked is null);
}

/// <summary>Exact library deletion preview with bounded validation of the static image that will remain.</summary>
internal static class GroupAnimationRemovalPlan
{
    internal static async Task<GroupAnimationRemovalReview> InspectAsync(string root,ForgeSceneManifest scene,ForgeSceneEntity[] selected,
        GroupAnimationRemovalMode mode,IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden,GroupComponentRemovalGuard guard,CancellationToken token)
    {
        if(!Enum.IsDefined(mode)||selected.Length is <2 or >GroupAnimationCopyPlan.Limit||
            selected.Select(e=>e.Id).Distinct().Count()!=selected.Length)
            throw new InvalidDataException(EditorLocalization.Get("GroupAnimationLimit"));
        var actual=scene.Entities.ToDictionary(e=>e.Id);
        if(selected.Any(e=>!actual.TryGetValue(e.Id,out var current)||!ReferenceEquals(e,current)))
            throw new InvalidDataException(EditorLocalization.Get("GroupAnimationChanged"));
        var images=new Dictionary<string,(string Digest,PixelSize Size)?>(StringComparer.Ordinal);
        long total=0;var rows=new List<GroupAnimationRemovalRow>();var replacements=new Dictionary<Guid,ForgeSceneEntity>();
        foreach(var entity in selected)
        {
            token.ThrowIfCancellationRequested();
            var library=SceneAnimationLibrary.Read(entity);
            string? basePath=ForgeSceneSprite2D.ReadAssetPath(entity);var baseRegion=SceneSpriteRegion.Read(entity);
            if(library is null)
            {rows.Add(new(entity.Id,entity.Name,0,0,"",basePath,baseRegion,null,null,basePath,baseRegion,null,null,null));continue;}
            var initial=library.Default.Clip;string target=mode==GroupAnimationRemovalMode.FreezeInitial?initial.Initial:basePath??"";
            var region=mode==GroupAnimationRemovalMode.FreezeInitial?initial.InitialRegion:baseRegion;
            string detail=string.Join("\n",library.Clips.Select(clip=>clip.Name+" · "+clip.Id.ToString("D")+" · "+clip.Clip.Frames.Length));
            string? blocked=locked.Contains(entity.Id)||hidden.Contains(entity.Id)?"GroupAnimationRemoveProtected":
                entity.PrefabInstance is not null?"GroupAnimationRemoveLinked":
                SceneDecorBehaviour.Read(entity) is not null?"GroupAnimationRemoveBehaviour":
                !guard.Known?"GroupAnimationRemoveGraphUnavailable":
                guard.References.Contains(entity.Id)||SceneCSharpBehaviour.Read(entity) is not null||
                library.Clips.Any(clip=>(clip.Id!=SceneAnimationLibrary.LegacyId&&guard.References.Contains(clip.Id))||
                    clip.Clip.Markers?.Any(marker=>marker is not null&&guard.References.Contains(marker.Id))==true)?"GroupAnimationRemoveReferenced":
                !ForgeSceneSprite2D.IsValidAssetPath(target)?"GroupAnimationRemoveSprite":null;
            (string Digest,PixelSize Size)? image=null;
            if(blocked is null)
            {
                if(!images.TryGetValue(target,out image))
                {
                    if(images.Count>=32)throw new InvalidDataException(EditorLocalization.Get("GroupAnimationRemoveAssetLimit"));
                    try
                    {
                        var data=await SceneSpriteSwap.ReadTargetAsync(root,new(ProjectResourceKind.Sprite,Path.GetFileName(target),target));
                        total+=data.Bytes.Length;image=(data.Digest,data.Size);
                    }
                    catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
                    {image=null;}
                    if(total>64L*1024*1024)throw new InvalidDataException(EditorLocalization.Get("GroupAnimationRemoveAssetLimit"));
                    images.Add(target,image);
                }
                if(image is not {} valid||region is {} crop&&!crop.Fits(valid.Size))blocked="GroupAnimationRemoveSprite";
            }
            if(blocked is null)
            {
                var next=SceneSpriteAnimation.Remove(entity);
                if(mode==GroupAnimationRemovalMode.FreezeInitial)
                {
                    if(basePath!=target)next=ForgeSceneSprite2D.Write(next,target);
                    if(SceneSpriteRegion.Read(next)!=region)next=SceneSpriteRegion.Write(next,region);
                }
                replacements.Add(entity.Id,next);
            }
            rows.Add(new(entity.Id,entity.Name,library.Clips.Length,library.Clips.Sum(clip=>clip.Clip.Frames.Length),detail,
                basePath,baseRegion,initial.Initial,initial.InitialRegion,target,region,image?.Digest,image?.Size,blocked));
        }
        token.ThrowIfCancellationRequested();
        var result=rows.ToArray();
        if(result.Any(row=>row.Blocked is not null)||replacements.Count==0)return new(mode,result,scene);
        var all=scene.Entities.Select(e=>replacements.TryGetValue(e.Id,out var next)?next:e).ToArray();
        ProjectService.ValidateLinkedPrefabScene(all);
        return new(mode,result,scene with{Entities=all});
    }
}

/// <summary>Explicit full-library removal, with exact object review and the verified remaining image.</summary>
internal sealed class GroupAnimationRemovalWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal GroupAnimationRemovalWindow(string root,Func<GroupAnimationRemovalMode,CancellationToken,Task<GroupAnimationRemovalReview>> inspect)
    {
        Title=T("GroupAnimationRemoveTitle");Width=960;Height=690;MinWidth=700;MinHeight=470;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var mode=new ComboBox{Name="GroupAnimationRemoveMode",ItemsSource=new[]{T("GroupAnimationRemoveKeep"),T("GroupAnimationRemoveFreeze")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var search=new TextBox{Name="GroupAnimationRemoveSearch",MaxLength=180,PlaceholderText=T("StudioIdentitySearchHint")};
        var filter=new ComboBox{Name="GroupAnimationRemoveFilter",ItemsSource=new[]{T("GroupColliderAll"),T("GroupAnimationRemoveEligible"),T("GroupColliderBlocked"),T("GroupAnimationRemoveMissing")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var list=new ListBox{Name="GroupAnimationRemoveRows"};var shown=new TextBlock{Name="GroupAnimationRemoveShown",FontSize=11};
        var report=new TextBlock{Name="GroupAnimationRemoveReport",TextWrapping=TextWrapping.Wrap};
        var details=new SelectableTextBlock{Name="GroupAnimationRemoveDetails",TextWrapping=TextWrapping.Wrap};
        var image=new Image{Name="GroupAnimationRemoveImage",Stretch=Stretch.Uniform,MinHeight=90,MaxHeight=220};
        var checker=new TransparencySample{IsVisible=false};
        var imagePanel=new Grid{MinHeight=90,MaxHeight=220,Children={checker,image}};
        var imageState=new TextBlock{Name="GroupAnimationRemoveImageState",TextWrapping=TextWrapping.Wrap,FontSize=11};
        var verify=new Button{Name="GroupAnimationRemoveReview",Content=T("GroupAnimationRemoveReview")};
        var apply=new Button{Name="GroupAnimationRemoveApply",Content=T("GroupAnimationRemoveApply"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Name="GroupAnimationRemoveCancel",Content=T("Cancel"),IsCancel=true};
        var stop=new CancellationTokenSource();bool busy=false,closed=false,filtering=false;GroupAnimationRemovalReview? current=null;
        Bitmap? bitmap=null;int previewVersion=0;
        string State(GroupAnimationRemovalRow row)=>row.Blocked is {} error?T(error):row.Remove?T("GroupAnimationRemoveEligible"):T("GroupAnimationRemoveMissing");
        string Asset(string? path,TileSourceRect? crop)=>path is null?T("GroupAnimationRemoveMissingSprite"):path+(crop is {} r?$" [{r.X},{r.Y} {r.Width}×{r.Height}]":"");
        list.ItemTemplate=new FuncDataTemplate<GroupAnimationRemovalRow>((row,_)=>
        {
            if(row is null)return null;var status=new TextBlock{Text=State(row),TextWrapping=TextWrapping.Wrap,FontSize=11};
            if(row.Blocked is not null)status.Foreground=Brushes.Gold;
            return new StackPanel{Spacing=3,Margin=new Thickness(3),Children={
                new TextBlock{Text=row.Name+" · "+row.Id,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold},
                new TextBlock{Text=EditorLocalization.Format("GroupAnimationRemoveClips",row.Clips,row.Frames),FontSize=11},status}};
        });
        void ClearImage(){previewVersion++;image.Source=null;checker.IsVisible=false;bitmap?.Dispose();bitmap=null;imageState.Text="";}
        async Task PreviewAsync()
        {
            ClearImage();int revision=previewVersion;var row=list.SelectedItem as GroupAnimationRemovalRow;
            if(row?.ResultPath is not {} path||row.Digest is not {} digest)return;
            imageState.Text=T("ResourceLoading");
            try
            {
                var data=await SceneSpriteSwap.ReadTargetAsync(root,new(ProjectResourceKind.Sprite,Path.GetFileName(path),path));
                if(closed||revision!=previewVersion)return;
                if(data.Digest!=digest||data.Size!=row.Pixels){imageState.Text=T("GroupAnimationChanged");apply.IsEnabled=false;return;}
                var decoded=SpriteImageValidation.DecodeBoundedBitmap(data.Bytes);
                if(closed||revision!=previewVersion){decoded.Dispose();return;}
                bitmap=decoded;image.Source=SceneSpriteRegion.Image(decoded,row.ResultRegion);checker.IsVisible=true;
                imageState.Text=Asset(path,row.ResultRegion)+" · "+T("GroupAnimationRemoveTransparency");
            }
            catch(Exception){if(!closed&&revision==previewVersion){imageState.Text=T("GroupAnimationRemoveSprite");apply.IsEnabled=false;}}
        }
        void Select()
        {
            var row=list.SelectedItem as GroupAnimationRemovalRow;
            details.Text=row is null?"":State(row)+"\n"+EditorLocalization.Format("GroupAnimationRemoveBase",Asset(row.BasePath,row.BaseRegion))+
                "\n"+EditorLocalization.Format("GroupAnimationRemoveInitial",Asset(row.InitialPath,row.InitialRegion))+
                "\n"+EditorLocalization.Format("GroupAnimationRemoveResult",Asset(row.ResultPath,row.ResultRegion))+
                "\n\n"+row.ClipDetails;
            _=PreviewAsync();
        }
        void Filter()
        {
            string query=search.Text?.Trim()??"";Guid? old=(list.SelectedItem as GroupAnimationRemovalRow)?.Id;
            var all=current?.Rows??[];
            var rows=all.Where(r=>(r.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||r.Id.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase))&&
                (filter.SelectedIndex switch{1=>r.Remove,2=>r.Blocked is not null,3=>r.Clips==0,_=>true})).ToArray();
            filtering=true;try{list.ItemsSource=rows;list.SelectedItem=rows.FirstOrDefault(r=>r.Id==old)??rows.FirstOrDefault();}finally{filtering=false;}
            shown.Text=EditorLocalization.Format("GroupColliderShown",rows.Length,all.Length);Select();
        }
        void Invalidate()
        {
            current=null;apply.IsEnabled=false;ClearImage();report.Text=T("GroupAnimationRemoveReviewFirst");Filter();
        }
        async Task ReviewAsync()
        {
            if(busy||closed||mode.SelectedIndex is <0 or >1)return;
            busy=true;mode.IsEnabled=verify.IsEnabled=false;Invalidate();report.Text=T("ResourceLoading");
            var request=(GroupAnimationRemovalMode)mode.SelectedIndex;
            try
            {
                var review=await inspect(request,stop.Token);
                if(closed||mode.SelectedIndex!=(int)request)return;
                current=review;report.Text=EditorLocalization.Format("GroupAnimationRemoveCount",review.Rows.Count(r=>r.Remove),
                    review.Rows.Where(r=>r.Remove).Sum(r=>r.Clips),review.Rows.Count(r=>r.Blocked is not null));
                if(review.Rows.Any(r=>r.Blocked is not null))report.Text+=" · "+T("GroupColliderRemoveBlockedHelp");
                apply.IsEnabled=review.CanApply;Filter();
            }
            catch(Exception error){if(!closed)report.Text=error.Message;}
            finally{busy=false;if(!closed){mode.IsEnabled=verify.IsEnabled=true;}}
        }
        mode.SelectionChanged+=(_,_)=>Invalidate();search.TextChanged+=(_,_)=>Filter();filter.SelectionChanged+=(_,_)=>Filter();list.SelectionChanged+=(_,_)=>{if(!filtering)Select();};
        verify.Click+=async(_,_)=>await ReviewAsync();Opened+=async(_,_)=>await ReviewAsync();
        cancel.Click+=(_,_)=>Close(null);apply.Click+=(_,_)=>{if(!busy&&current is {CanApply:true} approved&&(int)approved.Mode==mode.SelectedIndex)Close(approved);};
        Closed+=(_,_)=>{closed=true;stop.Cancel();ClearImage();};
        var header=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=T("GroupAnimationRemoveHelp"),TextWrapping=TextWrapping.Wrap},mode,report}});
        var left=new Grid{RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=5,Children={search}};
        Grid.SetRow(filter,1);left.Children.Add(filter);Grid.SetRow(list,2);left.Children.Add(list);Grid.SetRow(shown,3);left.Children.Add(shown);
        var right=new Grid{RowDefinitions=new("*,Auto,*"),RowSpacing=6,Children={imagePanel}};
        Grid.SetRow(imageState,1);right.Children.Add(imageState);var scroll=new ScrollViewer{Content=details};Grid.SetRow(scroll,2);right.Children.Add(scroll);
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("1.2*,6,*"),RowSpacing=8,ColumnSpacing=6};
        Grid.SetColumnSpan(header,3);grid.Children.Add(header);var leftSection=StudioDialog.Section(T("GroupColliderResults"),left);
        Grid.SetRow(leftSection,1);grid.Children.Add(leftSection);StudioDialog.Divider(grid,1,1,"GroupAnimationRemoveDivider");
        var rightSection=StudioDialog.Section(T("GroupAnimationRemoveRemaining"),right);Grid.SetColumn(rightSection,2);Grid.SetRow(rightSection,1);grid.Children.Add(rightSection);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,verify,apply}};
        Grid.SetColumnSpan(footer,3);Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;Invalidate();
    }

    /// <summary>Show alpha transparently over a neutral grid, including a completely transparent atlas crop.</summary>
    private sealed class TransparencySample:Control
    {
        private static readonly IBrush Dark=Brush.Parse("#222936"),Light=Brush.Parse("#303948");
        public override void Render(DrawingContext context)
        {
            base.Render(context);const double step=16;
            for(int y=0;y*step<Bounds.Height;y++)
                for(int x=0;x*step<Bounds.Width;x++)
                    context.DrawRectangle((x+y)%2==0?Dark:Light,null,new Rect(x*step,y*step,
                        Math.Min(step,Bounds.Width-x*step),Math.Min(step,Bounds.Height-y*step)));
        }
    }

}
