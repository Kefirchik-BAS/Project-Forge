using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;
using SkiaSharp;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Reuse passive HUD rows across actual saved scenes through the ordinary HUD modal; no graph or asset writes.</summary>
    private async Task VerifyHudReuseAsync(DirectoryInfo root)
    {
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent,string name) where T:Control =>
            parent.GetVisualDescendants().OfType<T>().Single(item=>item.Name==name);
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        var project=await _projectService.CreateAsync(root.FullName,"HUD reuse");
        var target=await _projectService.LoadMainSceneAsync(project);
        var source=await _projectService.CreateSceneAsync(project,"Other HUD");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string asset="Assets/Sprites/reuse-hud.png";
        string imagePath=Path.Combine(directory,asset);
        using(var bitmap=new SKBitmap(32,32))
        {
            bitmap.Erase(SKColors.CornflowerBlue);using var image=SKImage.FromBitmap(bitmap);
            using var png=image.Encode(SKEncodedImageFormat.Png,100);File.WriteAllBytes(imagePath,png.ToArray());
        }
        byte[] imageBytes=File.ReadAllBytes(imagePath);
        const string alternateAsset="Assets/Sprites/Reuse-HUD.png";
        string alternatePath=Path.Combine(directory,alternateAsset);
        // Probe the actual filesystem, not the OS name. Linux normally supports two distinct files;
        // Windows case-insensitive volumes must never overwrite the existing fixture.
        bool caseDistinct=!File.Exists(alternatePath);
        byte[]? alternateBytes=null;
        if(caseDistinct)
        {
            using var bitmap=new SKBitmap(32,32);bitmap.Erase(SKColors.OrangeRed);
            using var image=SKImage.FromBitmap(bitmap);using var png=image.Encode(SKEncodedImageFormat.Png,100);
            File.WriteAllBytes(alternatePath,png.ToArray());alternateBytes=File.ReadAllBytes(alternatePath);
        }
        var existingButton=new HudButton{Id=Guid.NewGuid(),Text="Keep target",Anchor=HudAnchor.BottomRight,
            OffsetX=24,OffsetY=24,Width=150,Height=46,FontSize=18,Color="#FFFFFF",Background="#293A58"};
        var existingText=new HudText{Id=Guid.NewGuid(),Text="Target HUD",Anchor=HudAnchor.TopLeft,
            OffsetX=12,OffsetY=12,Width=180,Height=40,FontSize=18,Color="#FFFFFF"};
        var label=new HudText{Id=Guid.NewGuid(),Text="Source title",Anchor=HudAnchor.TopRight,
            OffsetX=30,OffsetY=20,Width=220,Height=42,FontSize=26,Color="#A6E5FF",Rotation=5};
        var meter=new HudMeter{Id=Guid.NewGuid(),Text="Stock: ",Anchor=HudAnchor.BottomLeft,
            OffsetX=30,OffsetY=24,Width=180,Height=42,FontSize=18,Color="#FFFFFF",Background="#203344",Fill="#21CD85",
            Minimum=0,Maximum=8,Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey="Shared.Stock"}};
        var picture=new HudImage{Id=Guid.NewGuid(),Text="Frame",Anchor=HudAnchor.Center,
            OffsetX=0,OffsetY=-10,Width=160,Height=100,FontSize=16,Color="#FFFFFF",AssetPath=asset,NineSlice=new HudNineSlice(4,4,4,4)};
        var alternate=picture with{Id=Guid.NewGuid(),Text="Case-distinct PNG",AssetPath=alternateAsset,
            OffsetX=180,OffsetY=-10,Width=100,Height=100,NineSlice=null};
        var sourceButton=existingButton with{Id=Guid.NewGuid(),Text="Local button"};
        var graph=SceneGraphDraft.Create("HUD source",[],sceneButtons:new HashSet<Guid>{sourceButton.Id});
        var variable=graph.AddVariable("Local only",0);
        // An actual remote scene writes the literal key consumed by HUD Stock.
        var start=graph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var continuation=graph.Document.Connections.Single(e=>e.FromNodeId==start).ToNodeId;
        var remoteWriter=graph.AddNode(GraphNodeTypes.CommandSessionInt,340,160);
        graph.SetProperties(remoteWriter,"Shared.Stock",null,3,sessionOperation:"set");
        graph.Connect(start,"out",remoteWriter);graph.Connect(remoteWriter,"out",continuation);
        var graphLabel=label with{Id=Guid.NewGuid(),Text="Graph local",Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=variable}};
        var original=HudDocument.Empty with{Texts=[existingText],Buttons=[existingButton]};
        var sourceHud=HudDocument.Empty with{Texts=[label,graphLabel],Images=caseDistinct?[picture,alternate]:[picture],Meters=[meter],Buttons=[sourceButton]};
        int expectedSelected=caseDistinct?4:3,expectedRows=caseDistinct?6:5,expectedTotal=2+expectedSelected;
        bool AlternateUnchanged()=>!caseDistinct||File.ReadAllBytes(alternatePath).SequenceEqual(alternateBytes!);
        var full=original with{Texts=Enumerable.Range(0,HudLayout.MaxTexts)
            .Select(index=>existingText with{Id=Guid.NewGuid(),Text="Full "+index}).ToArray()};
        bool refused=false;
        try { _=HudReusePlan.Append(full,sourceHud,new HashSet<Guid>{label.Id,picture.Id}); }
        catch(InvalidDataException){refused=true;}
        if(!refused||full.Texts.Length!=HudLayout.MaxTexts||full.Images.Length!=0)
            throw new Exception("HUD reuse did not reject the entire selection at the text cap.");
        await _projectService.SaveSceneAsync(project,SceneHud.Write(target,original));
        await _projectService.SaveSceneAsync(project,SceneHud.Write(source,sourceHud));
        await ProjectService.SaveSceneGraphAsync(project,source,graph.Document,null);
        var graphBefore=await ProjectService.ReadSceneGraphSourceAsync(project,source)??throw new Exception("HUD reuse source graph missing.");
        await ShowProjectAsync(project);
        project=_currentProject!;var baseline=_currentScene!;
        byte[] targetBytes=File.ReadAllBytes(baseline.SceneFilePath);
        byte[] sourceBytes=File.ReadAllBytes(source.SceneFilePath);
        void Unchanged()
        {
            if(!ReferenceEquals(baseline,_currentScene)||UndoMenu.IsEnabled||HasChanges||
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(targetBytes)||
                !File.ReadAllBytes(source.SceneFilePath).SequenceEqual(sourceBytes)||
                !File.ReadAllBytes(imagePath).SequenceEqual(imageBytes)||!AlternateUnchanged())
                throw new Exception("Unconfirmed HUD import changed scene or source bytes.");
        }

        // The same exact producer is available in the existing project-wide reference browser.
        // Narrowing the visible results must never change the selected key or navigation site.
        var keyCatalog=await _projectService.LoadSceneCatalogAsync(project,baseline);
        var keyReport=await ProjectService.ReadProjectSharedKeysAsync(project,baseline,null,keyCatalog);
        var shared= new ProjectSharedKeysWindow(keyReport,"Shared.Stock",baseline.SceneId,acrossScenes:true);
        var sharedTask=shared.ShowDialog<ProjectSharedKeyNavigation?>(this);
        try
        {
            await Until(()=>shared.IsVisible,"Shared values browser did not open.");
            var keyRows=Find<ListBox>(shared,"ProjectSharedKeysList");
            var keySearch=Find<TextBox>(shared,"ProjectSharedKeysSearch");
            var keySites=Find<ComboBox>(shared,"ProjectSharedKeysLocalSites");
            var keyJump=Find<Button>(shared,"ProjectSharedKeysJump");
            bool ExactSite()=>keyRows.SelectedItem is ProjectSharedKeyRow row&&row.Key=="Shared.Stock"&&keyJump.IsEnabled&&
                keySites.SelectedItem?.ToString()?.Contains(remoteWriter.ToString("D"))==true;
            await Until(ExactSite,"Exact remote producer was not offered.");
            keySearch.Text="Other HUD";await Until(ExactSite,"Matching search changed the remote source.");
            keySearch.Text="__missing_source__";await Until(()=>keyRows.SelectedItem is null&&!keyJump.IsEnabled,"Hidden remote source remained actionable.");
            keySearch.Text="";await Until(ExactSite,"Clearing search lost the exact remote producer.");
            shared.UpdateLayout();await Task.Delay(80);CaptureTestWindow(shared,"shared-values-restored-source");
            Click(keyJump);
            var destination=await sharedTask;
            if(destination is null||destination.Key!="Shared.Stock"||destination.SceneId!=source.SceneId||
                destination.NodeId!=remoteWriter||destination.SavedGraphDigest!=graphBefore.Digest)
                throw new Exception("Restored shared source returned the wrong navigation identity.");
            Unchanged();
        }
        finally{if(shared.IsVisible)shared.Close();}

        async Task<(Task Task,HudEditorWindow Editor)> OpenEditor()
        {
            var task=ShowHudEditorAsync();
            await Until(()=>OwnedWindows.OfType<HudEditorWindow>().Any(window=>window.IsVisible),"HUD editor unavailable.");
            return(task,OwnedWindows.OfType<HudEditorWindow>().Single(window=>window.IsVisible));
        }
        int openAttempt=0;
        async Task<HudReuseWindow> OpenReuse(HudEditorWindow editor)
        {
            int attempt=++openAttempt;
            var open=Find<Button>(editor,"HudReuseOpen");
            // Closing the previous child modal hides it before the async owner continuation
            // clears its busy guard. Wait for the real entry button to be usable, not just
            // the old child to become invisible, before simulating another click.
            await Until(()=>editor.IsVisible&&editor.IsEnabled&&open.IsEffectivelyVisible&&open.IsEnabled,
                $"HUD reuse owner did not become ready for attempt {attempt}.");
            Click(open);
            try
            {
                await Until(()=>editor.OwnedWindows.OfType<HudReuseWindow>().Any(window=>window.IsVisible),
                    $"HUD reuse chooser unavailable on attempt {attempt}.");
            }
            catch(Exception error)
            {
                var field=typeof(HudEditorWindow).GetField("_status",
                    System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                throw new Exception($"{error.Message} Owner enabled={editor.IsEnabled}; button enabled={open.IsEnabled}; status={(field?.GetValue(editor) as TextBlock)?.Text}",error);
            }
            var window=editor.OwnedWindows.OfType<HudReuseWindow>().Single(window=>window.IsVisible);
            var choices=Find<ComboBox>(window,"HudReuseScenes");
            choices.SelectedItem=choices.Items.OfType<HudReuseScene>().Single(row=>row.Id==source.SceneId);
            await Until(()=>Find<Button>(window,"HudReuseLoad").IsEnabled,"Exact HUD source was not selectable.");
            Click(Find<Button>(window,"HudReuseLoad"));
            await Until(()=>window.GetVisualDescendants().OfType<CheckBox>().Count(row=>row.Tag is Guid)==expectedRows&&
                Find<Button>(window,"HudReuseAll").IsEnabled,"Saved source HUD rows unavailable.");
            return window;
        }
        CheckBox Row(HudReuseWindow chooser,Guid id)=>Find<CheckBox>(chooser,"HudReuseRow"+id.ToString("N"));
        void Choose(HudReuseWindow chooser)
        {
            if(Row(chooser,graphLabel.Id).IsEnabled||Row(chooser,sourceButton.Id).IsEnabled||
                !Row(chooser,label.Id).IsEnabled||!Row(chooser,meter.Id).IsEnabled||!Row(chooser,picture.Id).IsEnabled||
                caseDistinct&&!Row(chooser,alternate.Id).IsEnabled)
                throw new Exception("HUD reuse offered nonportable graph/button or excluded passive element.");
            Click(Find<Button>(chooser,"HudReuseAll"));
        }
        Button Action(Window editor,string key)=>editor.GetVisualDescendants().OfType<Button>()
            .Single(button=>Equals(button.Content,EditorLocalization.Get(key)));

        // The target scene can bind directly to a producer in another saved scene, without typing its key.
        var (editing,hud)=await OpenEditor();
        async Task<HudGameDataWindow> OpenData()
        {
            var open=Find<Button>(hud,"HudDataOpen");
            await Until(()=>hud.IsEnabled&&open.IsEnabled,"HUD data command unavailable.");
            Click(open);await Until(()=>hud.OwnedWindows.OfType<HudGameDataWindow>().Any(w=>w.IsVisible),"HUD data sources did not open.");
            var dialog=hud.OwnedWindows.OfType<HudGameDataWindow>().Single(w=>w.IsVisible);
            var rows=Find<ListBox>(dialog,"HudDataSources");
            rows.SelectedItem=rows.Items.OfType<HudGameDataSources.Row>().Single(r=>r.Binding.SessionKey=="Shared.Stock");
            Find<ComboBox>(dialog,"HudDataMode").SelectedIndex=1;
            Find<TextBox>(dialog,"HudDataMaximum").Text="8";
            var caption=Find<TextBox>(dialog,"HudDataCaption");caption.Text="Запас деталей: ";
            var search=Find<TextBox>(dialog,"HudDataSearch");var filter=Find<ComboBox>(dialog,"HudDataFilter");
            var apply=Find<Button>(dialog,"HudDataApply");
            bool ExactSource()=>rows.SelectedItem is HudGameDataSources.Row row&&row.Binding.SessionKey=="Shared.Stock"&&
                caption.Text=="Запас деталей: "&&Find<TextBox>(dialog,"HudDataMaximum").Text=="8"&&apply.IsEnabled;
            search.Text="Shared.Stock";await Until(ExactSource,"Matching HUD search changed the configured source or draft");
            filter.SelectedIndex=1;await Until(()=>rows.SelectedItem is null&&!apply.IsEnabled,"Hidden HUD source remained actionable");
            filter.SelectedIndex=0;await Until(ExactSource,"Restoring HUD filter lost binding or configured draft");
            search.Text="__no_matching_source__";await Until(()=>rows.SelectedItem is null&&!apply.IsEnabled,"Hidden HUD search could still apply");
            search.Text="";await Until(ExactSource,"Clearing HUD search did not restore the authored caption and range");
            await Until(()=>Find<Button>(dialog,"HudDataApply").IsEnabled&&
                Find<SelectableTextBlock>(dialog,"HudDataSourceDetail").Text?.Contains(remoteWriter.ToString("D"))==true,
                "Actual remote producer, exact binding or meter range was not available.");
            return dialog;
        }
        var layer=hud.GetVisualDescendants().OfType<HudManipulationLayer>().Single();
        var originalDraft=layer.Document!();
        var data=await OpenData();
        string sourceGraphPath=Path.Combine(directory,ProjectService.SceneGraphRelative(source.SceneId));
        try
        {
            graph.SetProperties(remoteWriter,"Shared.Stock",null,4,sessionOperation:"set");
            File.WriteAllBytes(sourceGraphPath,GraphJson.Serialize(graph.Document));
            Click(Find<Button>(data,"HudDataApply"));
            await Until(()=>!data.IsVisible&&Find<Button>(hud,"HudDataOpen").IsEnabled,"Stale data review did not return.");
            if(!ReferenceEquals(originalDraft,layer.Document!())||Find<Button>(hud,"HudDataUndo").IsEnabled)
                throw new Exception("Stale remote producer committed a HUD binding.");
        }
        finally{File.WriteAllBytes(sourceGraphPath,graphBefore.Bytes);if(data.IsVisible)data.Close();}
        data=await OpenData();
        // Capture after the actual conditional range controls and canvas have completed layout.
        await Until(()=>Find<TextBox>(data,"HudDataMinimum").IsEffectivelyVisible&&
            Find<TextBox>(data,"HudDataMinimum").Bounds.Height>0&&
            Find<HudPreviewCanvas>(data,"HudDataPreview").Children.Count>0,"HUD meter controls/preview did not render.");
        await Task.Delay(120);
        CaptureTestWindow(data,"hud-game-data-meter");
        Click(Find<Button>(data,"HudDataApply"));
        await Until(()=>!data.IsVisible&&layer.Document!().Meters.Length==1&&Find<Button>(hud,"HudDataUndo").IsEnabled,
            "Reviewed remote meter did not stage one exact HUD edit.");
        var gameMeter=layer.Document!().Meters.Single();
        if(gameMeter.Binding!=new HudBinding{Source=HudValueSource.SessionInt,SessionKey="Shared.Stock"}||
            gameMeter.Minimum!=0||gameMeter.Maximum!=8||gameMeter.Text!="Запас деталей: "||!layer.Document!().Texts.SequenceEqual(original.Texts)||
            !layer.Document!().Buttons.SequenceEqual(original.Buttons))throw new Exception("HUD data binding changed unrelated fields.");
        Click(Action(hud,"SaveNow"));await editing;
        if(!SceneHud.Read(_currentScene!).Meters.SequenceEqual([gameMeter])||!UndoMenu.IsEnabled||
            !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(targetBytes))throw new Exception("HUD data did not use ordinary scene history.");
        MoveHistory(false);Unchanged();
        if((await ProjectService.ReadSceneGraphSourceAsync(project,source))?.Digest!=graphBefore.Digest)
            throw new Exception("HUD data editing touched remote producer.");
        (editing,hud)=await OpenEditor();
        var chooser=await OpenReuse(hud);
        Choose(chooser);
        Click(Find<Button>(chooser,"HudReuseCancel"));
        await Until(()=>!chooser.IsVisible,"Cancelling HUD reuse did not close its chooser.");
        Unchanged();

        chooser=await OpenReuse(hud);
        Choose(chooser);
        // A visible row can become corrupt. Reject the whole append, then retry with the exact original asset restored.
        File.WriteAllBytes(imagePath,[0,1,2,3]);
        Click(Find<Button>(chooser,"HudReuseApply"));
        await Until(()=>chooser.IsVisible&&Find<Button>(chooser,"HudReuseApply").IsEnabled&&
            Find<TextBlock>(chooser,"HudReuseStatus").Text?.StartsWith(EditorLocalization.Get("HudReuseImageInvalid"),StringComparison.Ordinal)==true,
            "Corrupt HUD image validation did not refuse the full append.");
        File.WriteAllBytes(imagePath,imageBytes);
        Unchanged();
        // Source scene revision must match the one reviewed, even if it still has exactly the same HUD IDs.
        var changedLabel=label with{Text="Revised source"};
        await _projectService.SaveSceneAsync(project,SceneHud.Write(source,sourceHud with{Texts=[changedLabel,graphLabel]}));
        sourceBytes=File.ReadAllBytes(source.SceneFilePath);
        Click(Find<Button>(chooser,"HudReuseApply"));
        await Until(()=>chooser.IsVisible&&Find<TextBlock>(chooser,"HudReuseStatus").Text==EditorLocalization.Get("HudReuseChanged"),
            "Stale HUD source was not rejected.");
        Unchanged();
        Click(Find<Button>(chooser,"HudReuseLoad"));
        await Until(()=>Find<Button>(chooser,"HudReuseAll").IsEnabled&&!Find<Button>(chooser,"HudReuseApply").IsEnabled,
            "HUD source reload did not reset the reviewed selection.");
        Choose(chooser);
        await Task.Delay(120);CaptureTestWindow(chooser,"hud-reuse-preview");
        if(caseDistinct)
        {
            // The real chooser preview shares the HUD editor cache. Both actual PNGs must decode separately
            // and keep their original pixels, despite case-insensitive equality of their path spellings.
            var cache=(ProjectBitmapCache)typeof(HudEditorWindow).GetField("_imageCache",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(hud)!;
            await Until(()=>cache.FindCached(asset) is not null&&cache.FindCached(alternateAsset) is not null,
                "The actual HUD preview did not decode both source images.");
            var lower=cache.FindCached(asset);var upper=cache.FindCached(alternateAsset);
            static SKColor Pixel(Avalonia.Media.Imaging.Bitmap bitmap)
            {
                using var stream=new MemoryStream();bitmap.Save(stream,new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                using var decoded=SKBitmap.Decode(stream.ToArray());return decoded.GetPixel(16,16);
            }
            if(lower is null||upper is null||ReferenceEquals(lower,upper)||Pixel(lower)!=SKColors.CornflowerBlue||Pixel(upper)!=SKColors.OrangeRed)
                throw new Exception("HUD preview cache aliased case-distinct authored PNG pixels.");
        }
        Click(Find<Button>(chooser,"HudReuseApply"));
        await Until(()=>!chooser.IsVisible&&Find<ListBox>(hud,"HudElementList").ItemCount==expectedTotal,"Reviewed HUD elements did not append to private draft.");
        Unchanged();
        Click(Action(hud,"Cancel"));await editing;Unchanged();

        (editing,hud)=await OpenEditor();chooser=await OpenReuse(hud);Choose(chooser);
        Click(Find<Button>(chooser,"HudReuseApply"));
        await Until(()=>!chooser.IsVisible&&Find<ListBox>(hud,"HudElementList").ItemCount==expectedTotal,"Second reviewed HUD append failed.");
        Click(Action(hud,"SaveNow"));await editing;
        var authored=_currentScene!;var result=SceneHud.Read(authored);
        var sourceIds=HudReusePlan.Elements(sourceHud).Select(item=>item.Id).ToHashSet();
        var added=HudReusePlan.Elements(result).Where(item=>item.Id!=existingText.Id&&item.Id!=existingButton.Id).ToArray();
        if(result.Texts.Length!=2||result.Images.Length!=(caseDistinct?2:1)||result.Meters.Length!=1||
            !result.Buttons.SequenceEqual([existingButton])||result.Texts[0]!=existingText||
            added.Length!=expectedSelected||added.Any(item=>sourceIds.Contains(item.Id))||
            (result.Texts[1] with{Id=changedLabel.Id})!=changedLabel||
            (result.Images[0] with{Id=picture.Id})!=picture||
            caseDistinct&&(result.Images[1] with{Id=alternate.Id})!=alternate||
            (result.Meters[0] with{Id=meter.Id})!=meter||
            !HasChanges||!UndoMenu.IsEnabled||!File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(targetBytes)||
            !File.ReadAllBytes(source.SceneFilePath).SequenceEqual(sourceBytes)||
            !File.ReadAllBytes(imagePath).SequenceEqual(imageBytes)||!AlternateUnchanged())
            throw new Exception("HUD reuse changed existing elements, bindings, geometry, image bytes, IDs or saved prematurely.");
        MoveHistory(false);Unchanged();
        MoveHistory(true);
        if(!ReferenceEquals(authored,_currentScene)||!await SaveCurrentAsync())throw new Exception("HUD reuse redo/save failed.");
        await ShowProjectAsync(_currentProject!);
        var reopened=SceneHud.Read(_currentScene);
        if(!HudReusePlan.Elements(reopened).SequenceEqual(HudReusePlan.Elements(result))||
            !File.ReadAllBytes(source.SceneFilePath).SequenceEqual(sourceBytes)||
            !File.ReadAllBytes(imagePath).SequenceEqual(imageBytes)||!AlternateUnchanged()||
            (await ProjectService.ReadSceneGraphSourceAsync(project,source))?.Digest!=graphBefore.Digest)
            throw new Exception("HUD reuse roundtrip or source graph preservation failed.");
    }
}
