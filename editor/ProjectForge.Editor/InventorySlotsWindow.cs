using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>The miniature and digest come from the same bounded, fully decoded source bytes.</summary>
internal sealed record InventorySlotIconReview(Bitmap Preview,string Digest):IDisposable
{
    public void Dispose()=>Preview.Dispose();
    internal static async Task<InventorySlotIconReview?> ReadAsync(string root,string path)
    {
        try
        {
            var data=await SceneSpriteSwap.ReadTargetAsync(root,new(ProjectResourceKind.Sprite,Path.GetFileName(path),path));
            return new(SpriteBatchVisualReview.DecodeThumbnail(data.Bytes,data.Size),data.Digest);
        }
        catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException)
        {return null;}
    }
}

/// <summary>Review ordinary HUD item slots and their exact existing quantity keys before authoring anything.</summary>
internal sealed class InventorySlotsWindow:Window
{
    private sealed record Choice(string Value,string Label){public override string ToString()=>Label;}
    private sealed record Row(Control Card,TextBox Name,ComboBox Key,ComboBox Icon,ComboBox Effect,TextBox Cost,TextBox Healing);

    internal InventorySlotsWindow(ForgeSceneManifest scene,GraphDocument? source,ProjectSharedKeyReport report,
        string[] icons,Func<string,Task<InventorySlotIconReview?>> readIcon)
    {
        string L(string key)=>EditorLocalization.Get(key);
        string F(string key,params object[] args)=>EditorLocalization.Format(key,args);
        static TextBlock Caption(string s)=>new(){Text=s,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control control)=>new(){Spacing=3,Children={Caption(title),control}};
        static ComboBox Pick(string name,object[] options,int selected=-1)=>new(){Name=name,ItemsSource=options,SelectedIndex=selected,HorizontalAlignment=HorizontalAlignment.Stretch};
        static TextBox Entry(string name,string text,int max)=>new(){Name=name,Text=text,MaxLength=max,MinHeight=32};
        static int Number(TextBox field)=>int.TryParse(field.Text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out int value)?value:-1;
        Name="InventorySlotsWindow";Title=L("InventorySlotsTitle");Width=1060;Height=740;MinWidth=740;MinHeight=500;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var hud=SceneHud.Read(scene);
        var known=report.Rows.Where(r=>CollectibleScriptSettings.IsCounterKey(r.Key)).Select(r=>new Choice(r.Key,
            r.Key+(r.InitialValue is int value?" · "+F("InventorySlotInitial",value):""))).OrderBy(r=>r.Value,StringComparer.Ordinal).ToArray();
        var assets=icons.Where(ProjectForge.GameUI.HudLayout.IsAssetPath).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(path=>new Choice(path,Path.GetFileName(path)+" · "+path)).ToArray();
        var assetSet=assets.Select(a=>a.Value).ToHashSet(StringComparer.Ordinal);
        string screenName=L("InventorySlotsDefault");
        for(int i=2;SceneHud.Elements(scene).Any(e=>e.Screen==screenName);i++)screenName=L("InventorySlotsDefault")+" "+i;
        var screen=Entry("InventorySlotsScreen",screenName,60);
        var count=Pick("InventorySlotsCount",[2,3],0);
        string[] keys=QuestTurnInSettings.AvailableKeys(scene,source);
        var key=Pick("InventorySlotsToggle",keys.Cast<object>().ToArray(),Array.IndexOf(keys,"I"));
        if(key.SelectedIndex<0&&keys.Length>0)key.SelectedIndex=0;
        var cards=new StackPanel{Spacing=8};var rows=new List<Row>();
        for(int i=0;i<3;i++)
        {
            string suffix=i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var name=Entry("InventorySlotName"+suffix,F("InventorySlotDefaultName",i+1),40);
            var quantity=Pick("InventorySlotKey"+suffix,known,known.Length>i?i:-1);
            var icon=Pick("InventorySlotIcon"+suffix,assets);
            var effect=Pick("InventorySlotEffect"+suffix,[L("InventorySlotNone"),L("InventorySlotConsume"),L("InventorySlotHeal")],0);
            var cost=Entry("InventorySlotCost"+suffix,"1",7);var healing=Entry("InventorySlotHealing"+suffix,"25",3);
            var card=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={new TextBlock{Text=F("InventorySlotNumber",i+1),FontWeight=FontWeight.Bold},
                Field(L("InventorySlotName"),name),Field(L("InventorySlotKey"),quantity),Field(L("InventorySlotIcon"),icon),
                Field(L("InventorySlotEffect"),effect),Field(L("InventorySlotCost"),cost),Field(L("InventorySlotHealing"),healing)}});
            rows.Add(new(card,name,quantity,icon,effect,cost,healing));cards.Children.Add(card);
        }
        // Thumbnails are owned only by this window, capped and decoded serially even during rapid selection.
        var iconReviews=new Dictionary<string,Task<InventorySlotIconReview?>>(StringComparer.Ordinal);
        var decodeGate=new SemaphoreSlim(1);bool closed=false;long generation=0;
        async Task<InventorySlotIconReview?> Load(string path)
        {
            await decodeGate.WaitAsync();
            try
            {
                if(closed)return null;
                var review=await readIcon(path);
                if(closed){review?.Dispose();return null;}
                return review;
            }
            finally{decodeGate.Release();}
        }
        Task<InventorySlotIconReview?> GetReview(string path)
        {
            if(!iconReviews.TryGetValue(path,out var task))iconReviews[path]=task=Load(path);
            return task;
        }
        var preview=new HudPreviewCanvas{ReadImage=path=>iconReviews.TryGetValue(path,out var task)&&task.IsCompletedSuccessfully?task.Result?.Preview:null,ReadValue=b=>b.Source==ProjectForge.GameUI.HudValueSource.SessionInt?
            report.Rows.FirstOrDefault(r=>r.Key==b.SessionKey)?.InitialValue??0:null};
        var frame=new Border{Background=Brush.Parse("#161F30"),ClipToBounds=true,MinHeight=320,Child=preview};
        var detail=Caption("");detail.Name="InventorySlotsPreviewDetails";
        var status=Caption("");status.Name="InventorySlotsStatus";
        var apply=new Button{Name="InventorySlotsApply",Content=L("InventorySlotsApply")};apply.Classes.Add("primary");
        var cancel=new Button{Name="InventorySlotsCancel",Content=L("Cancel")};
        var settings=new StackPanel{Spacing=8,Children={Caption(L("InventorySlotsHelp")),Field(L("InventorySlotsScreen"),screen),
            Field(L("InventorySlotsCount"),count),Field(L("InventorySlotsToggle"),key),cards}};
        var previewBody=new StackPanel{Spacing=8,Children={Caption(L("InventorySlotsPreviewHelp")),frame,detail}};
        var grid=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};grid.Children.Add(new ScrollViewer{Content=settings});
        var right=new ScrollViewer{Content=StudioAssetCatalog.Surface(previewBody)};Grid.SetColumn(right,1);grid.Children.Add(right);
        var footer=new StackPanel{Spacing=6,Children={status,new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}}}};
        var dock=new DockPanel{Margin=new Thickness(14),LastChildFill=true};DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);dock.Children.Add(grid);Content=dock;
        int Count()=>count.SelectedItem is int n?n:2;
        InventorySlotsSettings Values()=>new(screen.Text?.Trim()??"",key.SelectedItem as string??"",
            rows.Take(Count()).Select(r=>
            {
                var action=(InventorySlotAction)r.Effect.SelectedIndex;
                return new InventorySlotSpec(r.Name.Text?.Trim()??"",(r.Key.SelectedItem as Choice)?.Value??"",
                    (r.Icon.SelectedItem as Choice)?.Value??"",action,action==InventorySlotAction.None?0:Number(r.Cost),
                    action==InventorySlotAction.Heal?Number(r.Healing):0);
            }).ToArray());
        InventorySlotsPlan? candidate=null;
        async void Refresh()
        {
            long request=++generation;
            foreach(var (row,index) in rows.Select((r,i)=>(r,i)))
            {row.Card.IsVisible=index<Count();row.Cost.IsEnabled=row.Effect.SelectedIndex>0;row.Healing.IsEnabled=row.Effect.SelectedIndex==2;}
            var values=Values();candidate=null;apply.IsEnabled=false;
            preview.ClearDocument();detail.Text="";
            bool available=values.SourcesAvailable(scene,source,report,assetSet),invalidIcons=false;
            if(available)
            {
                status.Text=L("InventorySlotsCheckingIcons");
                var paths=values.Slots.Select(s=>s.Icon).Distinct(StringComparer.Ordinal).ToArray();
                // Bound retained thumbnails; an in-flight review is shared, never disposed until complete.
                foreach(var obsolete in iconReviews.Where(pair=>pair.Value.IsCompleted&&!paths.Contains(pair.Key,StringComparer.Ordinal)).
                    Take(Math.Max(0,iconReviews.Count-24)).ToArray())
                {
                    if(obsolete.Value.IsCompletedSuccessfully)obsolete.Value.Result?.Dispose();
                    iconReviews.Remove(obsolete.Key);
                }
                var digests=new Dictionary<string,string>(StringComparer.Ordinal);
                foreach(string path in paths)
                {
                    InventorySlotIconReview? review=null;
                    try{review=await GetReview(path);}catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException){}
                    if(closed||request!=generation)return;
                    if(review is null){invalidIcons=true;break;}
                    digests.Add(path,review.Digest);
                }
                if(!invalidIcons)
                    try{candidate=InventorySlotsPlan.Create(hud,values) with{IconDigests=digests};}catch(InvalidOperationException){}catch(InvalidDataException){}
            }
            if(closed||request!=generation)return;
            apply.IsEnabled=candidate is not null;
            status.Text=candidate is not null?L("InventorySlotsReady"):invalidIcons?L("InventorySlotsInvalidIcons"):report.Incomplete?L("ScriptMultiDialogueScanIncomplete"):
                known.Length<2?L("InventorySlotsNeedsKeys"):assets.Length==0?L("InventorySlotsNeedsIcons"):L("InventorySlotsUnavailable");
            var selected=candidate?.Elements.ToHashSet()??[];
            preview.IsElementVisible=id=>selected.Contains(id);
            preview.SetDocument(candidate?.Hud??hud);preview.RefreshVisibility();
            detail.Text=candidate is null?"":string.Join("\n",values.Slots.Select(s=>s.Description));
        }
        Closed+=(_,_)=>
        {
            closed=true;generation++;preview.ClearDocument();
            foreach(var task in iconReviews.Values)
                if(task.IsCompletedSuccessfully)task.Result?.Dispose();
            iconReviews.Clear();
        };
        foreach(var field in rows.SelectMany(r=>new[]{r.Name,r.Cost,r.Healing}).Append(screen))
            field.PropertyChanged+=(_,args)=>{if(args.Property==TextBox.TextProperty)Refresh();};
        foreach(var picker in rows.SelectMany(r=>new[]{r.Key,r.Icon,r.Effect}).Concat(new[]{key,count}))
            picker.SelectionChanged+=(_,_)=>Refresh();
        apply.Click+=(_,_)=>{if(candidate is not null&&candidate.Settings.SourcesAvailable(scene,source,report,assetSet))Close(candidate);else Refresh();};
        cancel.Click+=(_,_)=>Close(null);Refresh();
    }
}
