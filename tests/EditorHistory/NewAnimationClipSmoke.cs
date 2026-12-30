using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using SkiaSharp;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Create the first ordered clip and an independent atlas clip using the actual inspector workflow.</summary>
    private async Task VerifyNewAnimationClipAsync(DirectoryInfo root)
    {
        await VerifyAnimationReuseAsync(root);
        static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent, string name) where T : Control =>
            parent.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 250; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        var project = await _projectService.CreateAsync(root.FullName, "Create named clip");
        var scene = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string a = "Assets/Sprites/anim-a.png", b = "Assets/Sprites/anim-b.png", sheet = "Assets/Sprites/atlas.png";
        void Image(string path, SKColor color)
        {
            using var bitmap = new SKBitmap(32,16); bitmap.Erase(color);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(directory, path), data.ToArray());
        }
        Image(a, SKColors.Blue); Image(b, SKColors.Green); Image(sheet, SKColors.Yellow);
        var entity = ForgeSceneSprite2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Actor" }, a);
        var unrelated = ForgeSceneSprite2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Other" }, b);
        await _projectService.SaveSceneAsync(project, scene with { Entities = [entity, unrelated] });
        await ShowProjectAsync(project);
        RefreshHierarchy(entity.Id);
        var baseline = _currentScene!;
        byte[] source = File.ReadAllBytes(baseline.SceneFilePath);
        byte[] sheetBytes = File.ReadAllBytes(Path.Combine(directory,sheet));
        string[] files = Directory.GetFiles(Path.Combine(directory,"Assets","Sprites")).Order().ToArray();
        SceneAnimationLibrary? Library() => SceneAnimationLibrary.Read(_currentScene!.Entities.Single(e => e.Id == entity.Id));
        async Task<NewAnimationClipWindow> Open()
        {
            var section = this.GetLogicalDescendants().OfType<Expander>().Single(e => e.Tag as string == "HeadingAnimation");
            section.IsExpanded = true;
            // Force the ordinary inspector component-visibility pass after the card is realized.
            // Expanding an Expander alone must never expose an accidentally hidden parent card.
            RefreshParameterMenu(_currentScene!.Entities.Single(e=>e.Id==entity.Id));
            await Until(() => section.GetLogicalParent() is Border { IsVisible:true } &&
                NewAnimationClipButton.IsEnabled && NewAnimationClipButton.IsEffectivelyVisible,
                "New clip inspector action unavailable (parent card, enabled state, or actual visibility).");
            Click(NewAnimationClipButton);
            await Until(() => OwnedWindows.OfType<NewAnimationClipWindow>().Any(w => w.IsVisible), "New clip dialog did not open.");
            return OwnedWindows.OfType<NewAnimationClipWindow>().Single(w => w.IsVisible);
        }
        async Task Add(NewAnimationClipWindow dialog, string query, string[] paths)
        {
            var list = Find<ListBox>(dialog, "NewClipAvailable");
            Find<TextBox>(dialog, "NewClipSearch").Text = query;
            await Until(() => paths.All(path => list.Items.OfType<ProjectResourceEntry>().Any(e => e.RelativePath == path)),
                "Clip source search failed.");
            list.SelectedItems!.Clear();
            foreach (var path in paths) list.SelectedItems.Add(list.Items.OfType<ProjectResourceEntry>().Single(e => e.RelativePath == path));
            Click(Find<Button>(dialog, "NewClipAdd"));
        }
        async Task Review(NewAnimationClipWindow dialog, string expected)
        {
            var review = Find<Button>(dialog,"NewClipReview");
            await Until(() => review.IsEnabled, "Clip review unavailable.");
            Click(review);
            await Until(() => Find<Button>(dialog,"NewClipApply").IsEnabled &&
                Find<SelectableTextBlock>(dialog,"NewClipReport").Text!.Contains(expected), "Clip review not ready.");
        }
        async Task Finish(NewAnimationClipWindow dialog, string button)
        {
            Click(Find<Button>(dialog,button));
            await Until(() => !dialog.IsVisible && !_confirming && IsEnabled, "Clip dialog did not close.");
        }
        void NoWrites() {
            if (!File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(source) ||
                !Directory.GetFiles(Path.Combine(directory,"Assets","Sprites")).Order().SequenceEqual(files))
                throw new Exception("New clip wrote scene or extracted images before save.");
        }
        async Task AtlasSettings(NewAnimationClipWindow dlg)
        {
            Find<TextBox>(dlg,"NewClipName").Text = "Idle";
            Find<ComboBox>(dlg,"NewClipMode").SelectedIndex = 1;
            Find<TextBox>(dlg,"NewClipColumns").Text = "2";
            Find<TextBox>(dlg,"NewClipRows").Text = "2";
            await Add(dlg,"atlas",[sheet]);
        }

        try
        {
            _fixedObjects.Add(entity.Id); RefreshHierarchy(entity.Id);
            if (NewAnimationClipButton.IsEnabled) throw new Exception("New clip ignored a locked object.");
            _fixedObjects.Remove(entity.Id); RefreshHierarchy(entity.Id);
            var dialog = await Open();
            Find<TextBox>(dialog,"NewClipName").Text = "Run";
            Find<TextBox>(dialog,"NewClipFps").Text = "18";
            Find<CheckBox>(dialog,"NewClipLoop").IsChecked = false;
            await Add(dialog,"anim-", [a,b]);
            var basket = Find<ListBox>(dialog,"NewClipBasket");
            basket.SelectedIndex = 1; Click(Find<Button>(dialog,"NewClipUp"));
            await Review(dialog,"1. " + b);
            var report = Find<SelectableTextBlock>(dialog,"NewClipReport").Text!;
            if (!report.Contains("2. " + a)) throw new Exception("New clip ordered basket ignored explicit reorder.");
            // A changed visible request cannot confirm the preceding review.
            Find<TextBox>(dialog,"NewClipFps").Text = "19";
            Click(Find<Button>(dialog,"NewClipApply"));
            if (!dialog.IsVisible) throw new Exception("Stale clip settings accepted.");
            Find<TextBox>(dialog,"NewClipFps").Text = "18";
            await Review(dialog,"1. " + b);
            await Task.Delay(150); CaptureTestWindow(dialog,"new-animation-images-review");
            await Finish(dialog,"NewClipApply");
            var first = _currentScene!;
            var run = Library()!.Default;
            if (run.Name != "Run" || run.Clip.FramesPerSecond != 18 || run.Clip.Loop ||
                !run.Clip.Frames.SequenceEqual(new[]{b,a}) || !HasChanges || !UndoMenu.IsEnabled ||
                !ReferenceEquals(first.Entities.Single(e => e.Id == unrelated.Id),baseline.Entities.Single(e=>e.Id==unrelated.Id)))
                throw new Exception("First new clip did not preserve ordered image sequence or unrelated state.");
            NoWrites(); MoveHistory(false);
            if (!ReferenceEquals(baseline,_currentScene) || UndoMenu.IsEnabled || Library() is not null)
                throw new Exception("First new clip undo was not atomic.");
            MoveHistory(true); if (!ReferenceEquals(first,_currentScene)) throw new Exception("New clip redo lost exact snapshot.");

            dialog = await Open();
            await AtlasSettings(dialog);
            Find<TextBox>(dialog,"NewClipName").Text = "run";
            await Until(() => !Find<Button>(dialog,"NewClipReview").IsEnabled, "Case-insensitive duplicate clip name accepted.");
            Find<TextBox>(dialog,"NewClipName").Text = "Idle";
            await Review(dialog,"4. " + sheet + " [16,8 16×8]");
            Image(sheet,SKColors.Red);
            await Finish(dialog,"NewClipApply");
            if (!ReferenceEquals(first,_currentScene) || StatusText.Text?.Contains(EditorLocalization.Get("NewAnimationClipChanged")) != true)
                throw new Exception("Changed atlas bytes did not invalidate clip creation.");
            File.WriteAllBytes(Path.Combine(directory,sheet),sheetBytes); NoWrites();

            dialog = await Open();
            await AtlasSettings(dialog);
            await Review(dialog,"4. " + sheet + " [16,8 16×8]");
            await Task.Delay(150); CaptureTestWindow(dialog,"new-animation-atlas-review");
            await Finish(dialog,"NewClipApply");
            var second = _currentScene!;
            var library = Library()!;
            var idle = library.Clips.Single(c => c.Name == "Idle");
            if (library.DefaultId != run.Id || library.Clips.Length != 2 || idle.Id == run.Id ||
                !library.Find(run.Id)!.Clip.SameAuthoredClip(run.Clip) || idle.Clip.Frames.Length != 4 ||
                !idle.Clip.Frames.All(p => p == sheet) ||
                !idle.Clip.Regions!.SequenceEqual(new TileSourceRect?[] {new TileSourceRect(0,0,16,8),new TileSourceRect(16,0,16,8),new TileSourceRect(0,8,16,8),new TileSourceRect(16,8,16,8)}) ||
                _animationClipId != idle.Id)
                throw new Exception("Independent atlas clip lost exact regions, selected identity or original default.");
            NoWrites(); MoveHistory(false);
            if (!ReferenceEquals(first,_currentScene)) throw new Exception("Atlas clip undo changed previous clip.");
            MoveHistory(true); if (!ReferenceEquals(second,_currentScene)) throw new Exception("Atlas clip redo not exact.");
            if (!await SaveCurrentAsync()) throw new Exception("New named clip save failed.");
            var reopened = await _projectService.LoadMainSceneAsync(project);
            var persisted = SceneAnimationLibrary.Read(reopened.Entities.Single(e=>e.Id==entity.Id))!;
            if (persisted.DefaultId != run.Id || !persisted.Find(idle.Id)!.Clip.SameAuthoredClip(idle.Clip) ||
                !File.ReadAllBytes(Path.Combine(directory,sheet)).SequenceEqual(sheetBytes))
                throw new Exception("New atlas clip did not persist.");
        }
        finally
        {
            foreach(var dialog in OwnedWindows.OfType<NewAnimationClipWindow>().ToArray())
                if (dialog.IsVisible) dialog.Close();
        }
    }
    /// <summary>Ready animated artwork is exact, selected visually, preserved as a reusable local atlas and appended with one scene Undo.</summary>
    private async Task VerifyReadyAnimationClipAsync(DirectoryInfo root)
    {
        // Both ready asset galleries share the canonical authoring gate, not separate native backend runs.
        await TraceSmokeStageAsync(nameof(VerifyReadyHudArtAsync),()=>VerifyReadyHudArtAsync(root));
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent,string name) where T:Control=>
            parent.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task Until(Func<bool> done,string error)
        {for(int i=0;i<250&&!done();i++)await Task.Delay(20);if(!done())throw new Exception(error);}

        if(ReadyAnimationCatalog.Entries.Count!=12)throw new Exception("Ready animation catalog count");
        var hashes=new HashSet<string>();
        foreach(var entry in ReadyAnimationCatalog.Entries)
        {
            using var png=ReadyAnimationCatalog.EncodeAtlas(entry);using var atlas=SKBitmap.Decode(png);
            if(atlas.Width!=256||atlas.Height!=128||!hashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png.ToArray())))||
                !atlas.Pixels.Any(p=>p.Alpha==0)||!atlas.Pixels.Any(p=>p.Alpha!=0))throw new Exception("Ready animation atlas geometry or transparency");
            for(int frame=0;frame<ReadyAnimationCatalog.Frames;frame++)
            {
                using var f=ReadyAnimationCatalog.EncodeFrame(entry,frame);using var image=SKBitmap.Decode(f);
                if(image.Width!=64||image.Height!=64)throw new Exception("Ready animation frame dimensions");
                for(int y=0;y<64;y++)for(int x=0;x<64;x++)
                    if(image.GetPixel(x,y)!=atlas.GetPixel(frame%4*64+x,frame/4*64+y))
                        throw new Exception("Ready animation preview differs from atlas: "+entry.Id+" frame "+frame);
            }
        }

        var project=await _projectService.CreateAsync(root.FullName,"Ready animation clips");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        string folder=Path.Combine(directory,"Assets","Sprites");
        string basePath=PrototypeShapeAsset.Create(directory,PrototypeShape.Circle);
        var entity=ForgeSceneSprite2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Ready actor"},basePath);
        var other=new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Unaffected"};
        await _projectService.SaveSceneAsync(project,scene with{Entities=[entity,other]});
        await ShowProjectAsync(project);RefreshHierarchy(entity.Id);
        var baseline=_currentScene!;byte[] saved=File.ReadAllBytes(baseline.SceneFilePath);
        string[] initial=Directory.GetFiles(folder).Order().ToArray();
        SceneAnimationLibrary? Library()=>SceneAnimationLibrary.Read(_currentScene!.Entities.Single(e=>e.Id==entity.Id));
        async Task<ReadyAnimationClipWindow> Open()
        {
            var section=this.GetLogicalDescendants().OfType<Expander>().Single(e=>e.Tag as string=="HeadingAnimation");
            section.IsExpanded=true;RefreshParameterMenu(_currentScene!.Entities.Single(e=>e.Id==entity.Id));
            await Until(()=>ReadyAnimationClipButton.IsEnabled&&ReadyAnimationClipButton.IsEffectivelyVisible,"Ready animation inspector action unavailable.");
            Click(ReadyAnimationClipButton);
            await Until(()=>OwnedWindows.OfType<ReadyAnimationClipWindow>().Any(w=>w.IsVisible),"Ready animation window did not open.");
            return OwnedWindows.OfType<ReadyAnimationClipWindow>().Single(w=>w.IsVisible);
        }
        async Task<ReadyAnimationClipWindow> Select(string name,int fps,bool loop)
        {
            var dialog=await Open();Find<TextBox>(dialog,"ReadyAnimationSearch").Text="Portal";
            await Until(()=>Find<ListBox>(dialog,"ReadyAnimationList").Items.Count==1&&Find<Image>(dialog,"ReadyAnimationPreview").Source is not null,
                "Ready animation filter/preview unavailable.");
            Find<TextBox>(dialog,"ReadyAnimationName").Text=name;
            Find<TextBox>(dialog,"ReadyAnimationFps").Text=fps.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Find<CheckBox>(dialog,"ReadyAnimationLoop").IsChecked=loop;
            await Until(()=>Find<Button>(dialog,"ReadyAnimationApply").IsEnabled,"Ready animation settings invalid.");
            return dialog;
        }
        async Task Close(ReadyAnimationClipWindow dialog,string name)
        {
            Click(Find<Button>(dialog,name));await Until(()=>!dialog.IsVisible&&!_confirming,"Ready animation dialog not finished.");
        }
        try
        {
            _fixedObjects.Add(entity.Id);RefreshHierarchy(entity.Id);
            if(ReadyAnimationClipButton.IsEnabled)throw new Exception("Ready animation ignored locked object.");
            _fixedObjects.Remove(entity.Id);RefreshHierarchy(entity.Id);
            var dlg=await Open();
            await Until(()=>Find<ListBox>(dlg,"ReadyAnimationList").Items.Count==12,"Ready animation catalog not visible.");
            await Close(dlg,"ReadyAnimationCancel");
            if(!ReferenceEquals(baseline,_currentScene)||!Directory.GetFiles(folder).Order().SequenceEqual(initial)||UndoMenu.IsEnabled)
                throw new Exception("Ready animation browsing changed scene or files.");
            dlg=await Select("Portal idle",20,true);
            if(!Directory.GetFiles(folder).Order().SequenceEqual(initial))throw new Exception("Ready preview wrote assets.");
            await Close(dlg,"ReadyAnimationApply");
            var first=_currentScene!;var clip=Library()!.Default;
            string atlasPath=clip.Clip.Frames[0];
            if(clip.Name!="Portal idle"||clip.Clip.FramesPerSecond!=20||!clip.Clip.Loop||clip.Clip.Frames.Length!=8||
                clip.Clip.Frames.Any(f=>f!=atlasPath)||!clip.Clip.Regions!.SequenceEqual(Enumerable.Range(0,8).Select(i=>(TileSourceRect?)new TileSourceRect(i%4*64,i/4*64,64,64)))||
                !ReferenceEquals(first.Entities.Single(e=>e.Id==other.Id),baseline.Entities.Single(e=>e.Id==other.Id))||
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved)||Directory.GetFiles(folder).Length!=initial.Length+1)
                throw new Exception("Ready animation did not create an exact independent clip.");
            using var expected=ReadyAnimationCatalog.EncodeAtlas(ReadyAnimationCatalog.Entries.Single(e=>e.Id=="Portal"));
            if(!File.ReadAllBytes(Path.Combine(directory,atlasPath)).SequenceEqual(expected.ToArray()))throw new Exception("Ready animation imported different artwork.");
            MoveHistory(false);
            if(!ReferenceEquals(baseline,_currentScene)||Library() is not null||!File.Exists(Path.Combine(directory,atlasPath)))
                throw new Exception("Ready animation Undo did not preserve its reusable resource.");
            MoveHistory(true);if(!ReferenceEquals(first,_currentScene))throw new Exception("Ready animation Redo changed clip identity.");
            dlg=await Select("Portal alternate",8,false);
            await Close(dlg,"ReadyAnimationApply");
            var second=_currentScene!;var library=Library()!;var alternate=library.Clips.Single(c=>c.Name=="Portal alternate");
            if(library.DefaultId!=clip.Id||library.Clips.Length!=2||alternate.Id==clip.Id||alternate.Clip.Loop||alternate.Clip.FramesPerSecond!=8||
                alternate.Clip.Frames.Any(f=>f!=atlasPath)||Directory.GetFiles(folder).Length!=initial.Length+1||
                !library.Find(clip.Id)!.Clip.SameAuthoredClip(clip.Clip))throw new Exception("Ready atlas duplicate or previous clip changed.");
            MoveHistory(false);if(!ReferenceEquals(first,_currentScene))throw new Exception("Second ready clip Undo not atomic.");
            MoveHistory(true);if(!ReferenceEquals(second,_currentScene)||!await SaveCurrentAsync())throw new Exception("Ready animation save/Redo failed.");
            var reopened=await _projectService.LoadMainSceneAsync(project);
            var persisted=SceneAnimationLibrary.Read(reopened.Entities.Single(e=>e.Id==entity.Id))!;
            if(persisted.DefaultId!=clip.Id||!persisted.Find(alternate.Id)!.Clip.SameAuthoredClip(alternate.Clip))
                throw new Exception("Ready animation did not survive reopen.");
        }
        finally{foreach(var dlg in OwnedWindows.OfType<ReadyAnimationClipWindow>().ToArray())if(dlg.IsVisible)dlg.Close();}
    }

}
