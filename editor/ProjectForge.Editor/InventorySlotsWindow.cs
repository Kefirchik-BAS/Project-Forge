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
    private sealed record Row(Control Card,ComboBox Item,Control Manual,TextBlock Linked,TextBox Name,ComboBox Key,ComboBox Icon,ComboBox Effect,TextBox Cost,TextBox Healing,Control SharedFields,ComboBox EffectKey,TextBox EffectAmount);

    internal InventorySlotsWindow(ForgeSceneManifest scene,GraphDocument? source,ProjectSharedKeyReport report,
        string[] icons,Func<string,Task<InventorySlotIconReview?>> readIcon,ForgeItemDefinition[]? projectItems=null)
    {
        string L(string key)=>EditorLocalization.Get(key);
        string F(string key,params object[] args)=>EditorLocalization.Format(key,args);
        static TextBlock Caption(string s)=>new(){Text=s,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control control)=>new(){Spacing=3,Children={Caption(title),control}};
        static ComboBox Pick(string name,object[] options,int selected=-1)=>new(){Name=name,ItemsSource=options,SelectedIndex=selected,HorizontalAlignment=HorizontalAlignment.Stretch};
        static TextBox Entry(string name,string text,int max)=>new(){Name=name,Text=text,MaxLength=max,MinHeight=32};
        static int Number(TextBox field)=>int.TryParse(field.Text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out int value)?value:-1;
        Name="InventorySlotsWindow";Title=L("InventorySlotsTitle");Width=1180;Height=740;MinWidth=740;MinHeight=500;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var hud=SceneHud.Read(scene);
        var known=report.Rows.Where(r=>CollectibleScriptSettings.IsCounterKey(r.Key)).Select(r=>new Choice(r.Key,
            r.Caption+(r.InitialValue is int value?" · "+F("InventorySlotInitial",value):""))).OrderBy(r=>r.Value,StringComparer.Ordinal).ToArray();
        var effectKeys=report.Rows.Where(r=>CollectibleScriptSettings.IsCounterKey(r.Key)&&r.ItemName is null)
            .Select(r=>new Choice(r.Key,r.Caption)).OrderBy(r=>r.Value,StringComparer.Ordinal).ToArray();
        var assets=icons.Where(ProjectForge.GameUI.HudLayout.IsAssetPath).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(path=>new Choice(path,Path.GetFileName(path)+" · "+path)).ToArray();
        var assetSet=assets.Select(a=>a.Value).ToHashSet(StringComparer.Ordinal);
        string screenName=L("InventorySlotsDefault");
        for(int i=2;SceneHud.Elements(scene).Any(e=>e.Screen==screenName);i++)screenName=L("InventorySlotsDefault")+" "+i;
        var screen=Entry("InventorySlotsScreen",screenName,60);
        int maximum=Math.Min(InventorySlotsSettings.MaximumSlots,Math.Min(known.Length,
            Math.Min(ProjectForge.GameUI.HudLayout.MaxTexts-hud.Texts.Length-1,
                Math.Min(ProjectForge.GameUI.HudLayout.MaxImages-hud.Images.Length,ProjectForge.GameUI.HudLayout.MaxButtons-hud.Buttons.Length-2))));
        var count=Pick("InventorySlotsCount",Enumerable.Range(2,Math.Max(0,maximum-1)).Cast<object>().ToArray(),maximum>=2?0:-1);
        string[] keys=QuestTurnInSettings.AvailableKeys(scene,source);
        var key=Pick("InventorySlotsToggle",keys.Cast<object>().ToArray(),Array.IndexOf(keys,"I"));
        if(key.SelectedIndex<0&&keys.Length>0)key.SelectedIndex=0;
        var cards=new StackPanel{Spacing=8};var rows=new List<Row>();
        var itemChoices=ProjectItems.Choices(projectItems??[]);
        for(int i=0;i<InventorySlotsSettings.MaximumSlots;i++)
        {
            string suffix=i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var item=Pick("InventorySlotItem"+suffix,itemChoices,0);item.IsVisible=itemChoices.Length>1;
            var name=Entry("InventorySlotName"+suffix,F("InventorySlotDefaultName",i+1),40);
            var quantity=Pick("InventorySlotKey"+suffix,known,known.Length>i?i:-1);
            var icon=Pick("InventorySlotIcon"+suffix,assets);
            var effect=Pick("InventorySlotEffect"+suffix,[L("InventorySlotNone"),L("InventorySlotConsume"),L("InventorySlotHeal"),InventorySlotEffectText.Mode],0);
            var cost=Entry("InventorySlotCost"+suffix,"1",7);var healing=Entry("InventorySlotHealing"+suffix,"25",3);
            var target=Pick("InventorySlotEffectKey"+suffix,effectKeys,effectKeys.Length>0?0:-1);
            var increase=Entry("InventorySlotEffectAmount"+suffix,"1",7);
            var sharedFields=new StackPanel{Spacing=5,Children={Field(InventorySlotEffectText.Key,target),Field(InventorySlotEffectText.Amount,increase)},IsVisible=false};
            var manual=new StackPanel{Spacing=5,Children={Field(L("InventorySlotName"),name),Field(L("InventorySlotKey"),quantity),Field(L("InventorySlotIcon"),icon),
                Field(L("InventorySlotEffect"),effect),Field(L("InventorySlotCost"),cost),Field(L("InventorySlotHealing"),healing),sharedFields}};
            var linked=new TextBlock{TextWrapping=TextWrapping.Wrap,IsVisible=false};
            var card=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={new TextBlock{Text=F("InventorySlotNumber",i+1),FontWeight=FontWeight.Bold},
                item,linked,manual}});
            rows.Add(new(card,item,manual,linked,name,quantity,icon,effect,cost,healing,sharedFields,target,increase));cards.Children.Add(card);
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
        InventorySlotsPreviewSession? rehearsal=null;
        int Initial(string quantityKey)=>report.Rows.FirstOrDefault(r=>r.Key==quantityKey)?.InitialValue??0;
        var preview=new HudPreviewCanvas{Name="InventorySlotsPreviewCanvas",ReadImage=path=>iconReviews.TryGetValue(path,out var task)&&task.IsCompletedSuccessfully?task.Result?.Preview:null,ReadValue=b=>b.Source==ProjectForge.GameUI.HudValueSource.SessionInt&&b.SessionKey is string quantityKey?
            rehearsal?.ReadQuantity(quantityKey)??Initial(quantityKey):null};
        InventorySlotsPlan? candidate=null;
        // Fit the actual authored inventory footprint, not an arbitrary zoom. All buttons, labels and
        // icons must remain inside the rehearsal frame, including at the narrowest supported width.
        var crop=new Canvas{Name="InventorySlotsPreviewFrame",ClipToBounds=true,Children={preview}};
        void FitPreview()
        {
            const double rw=ProjectForge.GameUI.HudLayout.ReferenceWidth,rh=ProjectForge.GameUI.HudLayout.ReferenceHeight;
            double left=0,top=0,right=rw,bottom=rh;
            if(candidate is {} plan)
            {
                var ids=plan.Elements.ToHashSet();
                var placements=ProjectForge.GameUI.HudLayout.Arrange(plan.Hud,rw,rh).Where(p=>ids.Contains(p.Element.Id)).ToArray();
                if(placements.Length>0)
                {
                    left=placements.Min(p=>p.X);top=placements.Min(p=>p.Y);
                    right=placements.Max(p=>p.X+p.Width);bottom=placements.Max(p=>p.Y+p.Height);
                }
            }
            double scale=Math.Max(1/rh,Math.Min(Math.Max(1,crop.Bounds.Width-20)/(right-left),Math.Max(1,crop.Bounds.Height-20)/(bottom-top)));
            preview.Width=rw*scale;preview.Height=rh*scale;
            Canvas.SetLeft(preview,(crop.Bounds.Width-(right-left)*scale)/2-left*scale);
            Canvas.SetTop(preview,(crop.Bounds.Height-(bottom-top)*scale)/2-top*scale);
        }
        crop.SizeChanged+=(_,_)=>FitPreview();
        var frame=new Border{Background=Brush.Parse("#161F30"),ClipToBounds=true,Height=335,Child=crop};
        var detail=Caption("");detail.Name="InventorySlotsPreviewDetails";
        var status=Caption("");status.Name="InventorySlotsStatus";
        var apply=new Button{Name="InventorySlotsApply",Content=L("InventorySlotsApply")};apply.Classes.Add("primary");
        var cancel=new Button{Name="InventorySlotsCancel",Content=L("Cancel")};
        var introduction=Caption(ProjectItems.L("Совет: создайте предметы один раз в Настройки проекта → Игровое состояние → Библиотека предметов, затем выбирайте их здесь.","Tip: define items once in Project settings → Game state → Item library, then select them here."));
        introduction.IsVisible=itemChoices.Length==1;
        var capacity=Caption(ProjectItems.L("Свободная ёмкость HUD: ","Available HUD capacity: ")+Math.Max(0,maximum)+" / "+InventorySlotsSettings.MaximumSlots);
        var bulk=new Button{Name="InventorySlotsBulk",Content=ProjectItems.L("Добавить предметы из библиотеки","Add items from library"),IsVisible=itemChoices.Length>1};
        var settings=new StackPanel{Spacing=8,Children={Caption(L("InventorySlotsHelp")),introduction,Field(L("InventorySlotsScreen"),screen),
            Field(L("InventorySlotsCount"),count),Field(L("InventorySlotsToggle"),key),capacity,bulk,cards}};
        var previewStock=Pick("InventorySlotsPreviewStock",[L("InventorySlotsPreviewInitial"),L("InventorySlotsPreviewEnough"),L("InventorySlotsPreviewEmpty")],0);
        var previewHealth=Pick("InventorySlotsPreviewHealth",["40 / 100","100 / 100","0 / 100"],0);
        var previewRun=new Button{Name="InventorySlotsPreviewRun",Content=L("InventorySlotsPreviewRun"),IsEnabled=false};
        var previewToggle=new Button{Name="InventorySlotsPreviewToggle",Content=L("InventorySlotsPreviewToggle"),IsEnabled=false};
        var previewStatus=Caption(L("InventorySlotsPreviewInactive"));previewStatus.Name="InventorySlotsPreviewStatus";
        var rehearsalControls=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=8};
        rehearsalControls.Children.Add(Field(L("InventorySlotsPreviewStock"),previewStock));
        var healthField=Field(L("InventorySlotsPreviewHealth"),previewHealth);Grid.SetColumn(healthField,1);rehearsalControls.Children.Add(healthField);
        var previewBody=new StackPanel{Spacing=8,Children={Caption(L("InventorySlotsPreviewHelp")),rehearsalControls,
            new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={previewRun,previewToggle}},previewStatus,frame,detail}};
        var grid=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};grid.Children.Add(new ScrollViewer{Content=settings});
        var right=new ScrollViewer{Content=StudioAssetCatalog.Surface(previewBody)};Grid.SetColumn(right,1);grid.Children.Add(right);
        var footer=new StackPanel{Spacing=6,Children={status,new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}}}};
        var dock=new DockPanel{Margin=new Thickness(14),LastChildFill=true};DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);dock.Children.Add(grid);Content=dock;
        bool batching=false;
        int Count()=>count.SelectedItem is int n?n:2;
        InventorySlotsSettings Values()=>new(screen.Text?.Trim()??"",key.SelectedItem as string??"",
            rows.Take(Count()).Select(r=>
            {
                if(r.Item.SelectedItem is ProjectItems.Choice{Item:{ } item})return item.Slot();
                var action=(InventorySlotAction)r.Effect.SelectedIndex;
                return new InventorySlotSpec(r.Name.Text?.Trim()??"",(r.Key.SelectedItem as Choice)?.Value??"",
                    (r.Icon.SelectedItem as Choice)?.Value??"",action,action==InventorySlotAction.None?0:Number(r.Cost),
                    action==InventorySlotAction.Heal?Number(r.Healing):0,
                    action==InventorySlotAction.GrantShared?(r.EffectKey.SelectedItem as Choice)?.Value:null,
                    action==InventorySlotAction.GrantShared?Number(r.EffectAmount):0);
            }).ToArray());
        bool Pristine(int i)
        {
            var r=rows[i];
            return r.Item.SelectedItem is ProjectItems.Choice {Item:null}&&r.Name.Text==F("InventorySlotDefaultName",i+1)&&
                r.Key.SelectedIndex==(known.Length>i?i:-1)&&r.Icon.SelectedIndex<0&&r.Effect.SelectedIndex==0&&
                r.Cost.Text=="1"&&r.Healing.Text=="25"&&r.EffectAmount.Text=="1"&&
                r.EffectKey.SelectedIndex==(effectKeys.Length>0?0:-1);
        }
        int[] FreeRows()
        {
            if(maximum<2)return [];
            int visible=Math.Min(Count(),maximum);
            var available=Enumerable.Range(0,visible).Where(Pristine).ToList();
            for(int i=visible;i<maximum&&Pristine(i);i++)available.Add(i);
            return available.ToArray();
        }
        InventorySlotSpec[] Configured()=>Values().Slots.Where((_,i)=>!Pristine(i)).ToArray();
        bool PairCompatible(IEnumerable<InventorySlotSpec> specs)
        {
            var slots=specs.ToArray();var keys=slots.Select(s=>s.Key).Where(k=>k.Length>0).ToArray();
            return keys.Distinct(StringComparer.Ordinal).Count()==keys.Length&&
                slots.All(s=>s.EffectKey is null||!keys.Contains(s.EffectKey,StringComparer.Ordinal));
        }
        ProjectItems.Choice[] BulkChoices()
        {
            if(report.Incomplete)return [];
            var configured=Configured();
            return itemChoices.Where(c=>c.Item is {} item&&item.Valid&&known.Any(k=>k.Value==item.QuantityKey)&&assetSet.Contains(item.Icon)&&
                (item.EffectKey is null||effectKeys.Any(k=>k.Value==item.EffectKey))&&PairCompatible(configured.Append(item.Slot()))).ToArray();
        }
        async Task FillCatalogueAsync()
        {
            var free=FreeRows();var offered=BulkChoices();if(free.Length==0||offered.Length==0)return;
            var dialog=new Window{Name="InventorySlotsBulkWindow",Title=ProjectItems.L("Предметы из библиотеки","Items from library"),Width=620,Height=550,MinWidth=440,MinHeight=360,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var hint=Caption(ProjectItems.L("Будут заполнены только пустые стопки. Настроенные стопки останутся без изменений.","Only blank stacks will be filled. Configured stacks stay unchanged."));
            var search=new TextBox{Name="InventorySlotsBulkSearch",PlaceholderText=ProjectItems.L("Название или ключ","Name or key")};
            var list=new StackPanel{Spacing=5};var statusText=Caption("");
            var accept=new Button{Name="InventorySlotsBulkApply",Content=ProjectItems.L("Добавить выбранные","Add selected"),IsEnabled=false};accept.Classes.Add("primary");
            var cancelBulk=new Button{Name="InventorySlotsBulkCancel",Content=L("Cancel")};
            var checks=offered.Select(c=>{
                var item=c.Item!;var choice=new CheckBox{Name="InventoryBulk_"+item.Id.ToString("N"),
                    Content=Caption(item.Name+" · "+item.QuantityKey+" · "+ProjectItems.L("Лимит: ","Capacity: ")+(item.Capacity?.ToString()??"∞")+"\n"+item.Slot().Description)};
                list.Children.Add(choice);return (Choice:c,Check:choice);}).ToArray();
            ProjectItems.Choice[] Selected()=>checks.Where(c=>c.Check.IsChecked==true).Select(c=>c.Choice).ToArray();
            void Update()
            {
                var chosen=Selected();var filter=search.Text?.Trim()??"";
                foreach(var c in checks)
                {
                    var item=c.Choice.Item!;
                    c.Check.IsVisible=item.Name.Contains(filter,StringComparison.CurrentCultureIgnoreCase)||item.QuantityKey.Contains(filter,StringComparison.OrdinalIgnoreCase);
                }
                accept.IsEnabled=chosen.Length>=1&&chosen.Length<=free.Length&&PairCompatible(Configured().Concat(chosen.Select(c=>c.Item!.Slot())));
                statusText.Text=ProjectItems.L("Выбрано / свободно: ","Selected / free: ")+chosen.Length+" / "+free.Length+(chosen.Length>0&&!accept.IsEnabled?ProjectItems.L(" · несовместимые ключи или слишком много"," · incompatible keys or too many"):"");
            }
            foreach(var c in checks)c.Check.PropertyChanged+=(_,args)=>{if(args.Property==CheckBox.IsCheckedProperty)Update();};
            search.PropertyChanged+=(_,args)=>{if(args.Property==TextBox.TextProperty)Update();};
            accept.Click+=(_,_)=>{Update();if(accept.IsEnabled)dialog.Close(Selected());};cancelBulk.Click+=(_,_)=>dialog.Close(null);
            var head=new StackPanel{Spacing=6,Children={hint,search}};
            var footerBulk=new StackPanel{Spacing=6,Children={statusText,new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancelBulk,accept}}}};
            var panel=new DockPanel{Margin=new Thickness(14),LastChildFill=true};DockPanel.SetDock(head,Dock.Top);panel.Children.Add(head);
            DockPanel.SetDock(footerBulk,Dock.Bottom);panel.Children.Add(footerBulk);panel.Children.Add(new ScrollViewer{Content=list});dialog.Content=panel;Update();
            var selected=await dialog.ShowDialog<ProjectItems.Choice[]?>(this);
            var currentOffers=BulkChoices();
            if(closed||selected is null||selected.Length<1||selected.Length>free.Length||!free.SequenceEqual(FreeRows())||selected.Any(c=>!currentOffers.Contains(c))||!PairCompatible(Configured().Concat(selected.Select(c=>c.Item!.Slot()))))return;
            batching=true;
            try
            {
                int nextCount=Math.Max(Count(),free[selected.Length-1]+1);
                for(int i=0;i<selected.Length;i++)rows[free[i]].Item.SelectedItem=selected[i];
                count.SelectedItem=nextCount;
            }
            finally{batching=false;}
            Refresh();
        }
        // The rehearsal is recreated only on explicit request; form edits always discard it.
        void ShowRehearsal()
        {
            if(rehearsal is not {} run)return;
            preview.IsElementVisible=run.IsVisible;
            preview.SetDocument(run.VisualDocument);
            preview.RefreshValues();preview.RefreshVisibility();
            previewStatus.Text=F(run.IsOpen?"InventorySlotsPreviewOpen":"InventorySlotsPreviewClosed",run.Health);
            if(candidate is {} plan)
            {
                var effects=plan.Slots.Select(s=>s.Spec.EffectKey).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
                if(effects.Length>0)previewStatus.Text+="\n"+string.Join(" · ",effects.Select(k=>k+": "+run.ReadQuantity(k)));
            }
        }
        void StopRehearsal()
        {
            rehearsal=null;preview.Activated=null;previewToggle.IsEnabled=false;
            previewStatus.Text=L("InventorySlotsPreviewInactive");
        }
        void RehearsalFailed()
        {
            StopRehearsal();previewStatus.Text=L("InventorySlotsPreviewUnavailable");
            preview.ClearDocument();
            if(candidate is not {} valid)return;
            var ids=valid.Elements.ToHashSet();preview.IsElementVisible=ids.Contains;preview.SetDocument(valid.Hud);preview.RefreshVisibility();
        }
        previewRun.Click+=(_,_)=>
        {
            if(candidate is not {} valid)return;
            try
            {
                int health=previewHealth.SelectedIndex switch{1=>100,2=>0,_=>40};
                int Stock(string quantityKey)=>!valid.Slots.Any(s=>s.Spec.Key==quantityKey)?Initial(quantityKey):previewStock.SelectedIndex switch
                {
                    1=>Math.Max(1,2*valid.Slots.Single(s=>s.Spec.Key==quantityKey).Spec.Cost),
                    2=>0,_=>Initial(quantityKey)
                };
                rehearsal=InventorySlotsPreviewSession.Create(scene,valid,Stock,health);
                rehearsal.Toggle();
                preview.ClearDocument();preview.Activated=id=>
                {
                    if(rehearsal is not {} active)return;
                    try{if(active.Click(id))ShowRehearsal();}
                    catch(InvalidOperationException){RehearsalFailed();}
                };
                previewToggle.IsEnabled=true;ShowRehearsal();
            }
            catch(Exception error) when(error is InvalidOperationException or InvalidDataException or ArgumentException)
            {RehearsalFailed();}
        };
        previewToggle.Click+=(_,_)=>
        {
            if(rehearsal is not {} active)return;
            try{active.Toggle();ShowRehearsal();}
            catch(InvalidOperationException){RehearsalFailed();}
        };
        async void Refresh()
        {
            if(batching)return;
            bulk.IsEnabled=FreeRows().Length>0&&BulkChoices().Length>0;
            long request=++generation;
            foreach(var (row,index) in rows.Select((r,i)=>(r,i)))
            {
                bool manual=row.Item.SelectedItem is not ProjectItems.Choice{Item:not null};
                row.Card.IsVisible=index<Count();row.Manual.IsVisible=manual;row.Linked.IsVisible=!manual;
                row.Linked.Text=row.Item.SelectedItem is ProjectItems.Choice{Item:{ } linked}?linked.Slot().Description+" · "+Path.GetFileName(linked.Icon):"";
                row.Name.IsEnabled=manual;row.Key.IsEnabled=manual;row.Icon.IsEnabled=manual;row.Effect.IsEnabled=manual;
                row.Cost.IsEnabled=manual&&row.Effect.SelectedIndex>0;row.Healing.IsEnabled=manual&&row.Effect.SelectedIndex==2;
                row.SharedFields.IsVisible=manual&&row.Effect.SelectedIndex==(int)InventorySlotAction.GrantShared;
            }
            var values=Values();candidate=null;apply.IsEnabled=false;previewRun.IsEnabled=false;
            StopRehearsal();preview.ClearDocument();detail.Text="";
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
            apply.IsEnabled=candidate is not null;previewRun.IsEnabled=candidate is not null;
            status.Text=candidate is not null?L("InventorySlotsReady"):invalidIcons?L("InventorySlotsInvalidIcons"):report.Incomplete?L("ScriptMultiDialogueScanIncomplete"):
                known.Length<2?L("InventorySlotsNeedsKeys"):assets.Length==0?L("InventorySlotsNeedsIcons"):L("InventorySlotsUnavailable");
            var selected=candidate?.Elements.ToHashSet()??[];
            preview.IsElementVisible=id=>selected.Contains(id);
            preview.SetDocument(candidate?.Hud??hud);FitPreview();preview.RefreshVisibility();
            detail.Text=candidate is null?"":string.Join("\n",values.Slots.Select(s=>s.Description));
        }
        Closed+=(_,_)=>
        {
            closed=true;generation++;StopRehearsal();preview.ClearDocument();
            foreach(var task in iconReviews.Values)
                if(task.IsCompletedSuccessfully)task.Result?.Dispose();
            iconReviews.Clear();
        };
        foreach(var row in rows)row.Item.SelectionChanged+=(_,_)=>
        {
            if(row.Item.SelectedItem is ProjectItems.Choice{Item:{ } item})
            {
                var spec=item.Slot();row.Name.Text=spec.Name;row.Key.SelectedItem=known.FirstOrDefault(k=>k.Value==spec.Key);
                row.Icon.SelectedItem=assets.FirstOrDefault(a=>a.Value==spec.Icon);row.Effect.SelectedIndex=(int)spec.Action;
                row.Cost.Text=spec.Cost.ToString(System.Globalization.CultureInfo.InvariantCulture);row.Healing.Text=spec.Healing.ToString(System.Globalization.CultureInfo.InvariantCulture);
                row.EffectKey.SelectedItem=effectKeys.FirstOrDefault(e=>e.Value==spec.EffectKey);
                row.EffectAmount.Text=spec.EffectAmount.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            Refresh();
        };
        foreach(var field in rows.SelectMany(r=>new[]{r.Name,r.Cost,r.Healing,r.EffectAmount}).Append(screen))
            field.PropertyChanged+=(_,args)=>{if(args.Property==TextBox.TextProperty)Refresh();};
        foreach(var picker in rows.SelectMany(r=>new[]{r.Key,r.Icon,r.Effect,r.EffectKey}).Concat(new[]{key,count}))
            picker.SelectionChanged+=(_,_)=>Refresh();
        bulk.Click+=async(_,_)=>
        {
            try{await FillCatalogueAsync();}
            catch(Exception error) when(error is InvalidOperationException or InvalidDataException or ArgumentException){status.Text=error.Message;}
        };
        apply.Click+=(_,_)=>{if(candidate is not null&&candidate.Settings.SourcesAvailable(scene,source,report,assetSet))Close(candidate);else Refresh();};
        cancel.Click+=(_,_)=>Close(null);Refresh();
    }
}
