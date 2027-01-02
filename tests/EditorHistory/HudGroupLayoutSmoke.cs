using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the new layout shelf with real selection, preview, cancellation and a single local undo.</summary>
    private async Task VerifyHudReadyLayoutShelfAsync(DirectoryInfo root)
    {
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent,string name) where T:Control=>
            parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static HudText[] Elements(HudDocument doc)=>doc.Texts.Concat(doc.Images).Concat(doc.Meters).Concat(doc.Buttons).ToArray();
        async Task Until(Func<bool> done,string error)
        {for(int i=0;i<200;i++){if(done())return;await Task.Delay(20);}throw new Exception(error);}
        var a=new HudText{Id=Guid.NewGuid(),Text="Очки",Anchor=HudAnchor.TopLeft,OffsetX=70,OffsetY=60,
            Width=100,Height=50,FontSize=16,Color="#FFDD88"};
        var b=new HudButton{Id=Guid.NewGuid(),Text="Инвентарь",Anchor=HudAnchor.TopRight,OffsetX=200,OffsetY=150,
            Width=130,Height=42,FontSize=16,Color="#FFFFFF",Background="#405A78",Rotation=12};
        var c=new HudMeter{Id=Guid.NewGuid(),Text="Здоровье: ",Anchor=HudAnchor.Center,OffsetX=35,OffsetY=-110,
            Width=100,Height=45,FontSize=14,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.Health},
            Minimum=0,Maximum=100,Fill="#397E6D",Background="#263142"};
        var independent=a with{Id=Guid.NewGuid(),Text="Не выбрано",Anchor=HudAnchor.BottomLeft,OffsetX=20,OffsetY=20};
        var original=HudDocument.Empty with{Texts=[a,independent],Buttons=[b],Meters=[c]};
        HashSet<Guid> group=[a.Id,b.Id,c.Id];
        var presets=HudGroupLayoutPresets.Presets();
        if(presets.Length!=12||presets.Select(p=>p.Key).Distinct().Count()!=12)throw new Exception("HUD layout shelf lost presets.");
        var preset=presets.Single(p=>p.Key=="HudArrangeCenterGrid2");
        var expected=HudGroupLayoutPresets.Arrange(original,group,preset,12,0);
        if(expected.Texts[1]!=independent||Elements(expected).Where(x=>group.Contains(x.Id)).Any(x=>x.Anchor!=HudAnchor.Center)||
            HudLayout.InspectSize(expected,540,960).Any(x=>group.Contains(x.ElementId)))
            throw new Exception("HUD preset altered unselected data or clipped portrait geometry.");
        var project=await _projectService.CreateAsync(root.FullName,"HUD ready layouts");
        var scene=SceneHud.Write(await _projectService.LoadMainSceneAsync(project),original);
        await _projectService.SaveSceneAsync(project,scene);
        await ShowProjectAsync(project);
        var baseline=_currentScene!;byte[] source=File.ReadAllBytes(baseline.SceneFilePath);ResetHistory();
        var action=ShowHudEditorAsync();HudEditorWindow? editor=null;Window? shelfWindow=null;
        try
        {
            await Until(()=>(editor=OwnedWindows.OfType<HudEditorWindow>().FirstOrDefault(w=>w.IsVisible)) is not null,
                "HUD layout editor did not open.");
            var hud=editor!;var layer=hud.GetVisualDescendants().OfType<HudManipulationLayer>().Single();
            await Until(()=>layer.Bounds.Width>200&&layer.Bounds.Height>150,"HUD ready layout surface did not measure.");
            var centers=HudLayout.Arrange(original,layer.Bounds.Width,layer.Bounds.Height).Where(p=>group.Contains(p.Element.Id))
                .Select(p=>new Point(p.X+p.Width/2,p.Y+p.Height/2)).ToArray();
            var start=new Point(Math.Max(0,centers.Min(p=>p.X)-5),Math.Max(0,centers.Min(p=>p.Y)-5));
            var end=new Point(Math.Min(layer.Bounds.Width,centers.Max(p=>p.X)+5),Math.Min(layer.Bounds.Height,centers.Max(p=>p.Y)+5));
            var pointer=new Pointer(85,PointerType.Mouse,true);
            Point At(Point point)=>layer.TranslatePoint(point,hud)??throw new Exception("HUD preset marquee position.");
            layer.RaiseEvent(new PointerPressedEventArgs(layer,pointer,hud,At(start),1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.Alt,1));
            layer.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent,layer,pointer,hud,At(end),2,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.Other),KeyModifiers.Alt));
            layer.RaiseEvent(new PointerReleasedEventArgs(layer,pointer,hud,At(end),3,
                new PointerPointProperties(RawInputModifiers.None,PointerUpdateKind.LeftButtonReleased),KeyModifiers.Alt,MouseButton.Left));
            var open=Find<Button>(hud,"HudArrangeOpen");var undo=Find<Button>(hud,"HudGroupLayoutUndo");
            await Until(()=>layer.LayoutSelection().SetEquals(group)&&open.IsEnabled,"HUD preset selection not exact.");
            var prior=layer.Document!();
            async Task<Window> Open()
            {
                Click(open);await Until(()=>(shelfWindow=hud.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="HudArrangeWindow")) is not null,
                    "HUD ready layout shelf did not open.");
                var review=shelfWindow!;Find<TextBox>(review,"HudArrangeSearch").Text="HudArrangeCenterGrid2";
                await Until(()=>Find<ListBox>(review,"HudArrangeList").SelectedItem is HudGroupLayoutPresets.Preset{Key:"HudArrangeCenterGrid2"}&&
                    Find<Button>(review,"HudArrangeConfirm").IsEnabled,"HUD ready layout search or preview was stale.");
                return review;
            }
            var review=await Open();
            var gap=Find<TextBox>(review,"HudArrangeGap");var confirm=Find<Button>(review,"HudArrangeConfirm");
            gap.Text="";if(confirm.IsEnabled)throw new Exception("HUD shelf accepted invalid pending gap.");
            gap.Text="12";if(!confirm.IsEnabled)throw new Exception("HUD shelf did not react to corrected gap.");
            Find<ComboBox>(review,"HudArrangeAspect").SelectedIndex=2;
            var preview=Find<HudPreviewCanvas>(review,"HudArrangePreview");
            var outline=Find<Canvas>(review,"HudArrangeSelectedOutline");
            await Until(()=>preview.Bounds.Width==270&&preview.Bounds.Height==480&&outline.Children.OfType<Border>().Select(v=>v.Tag)
                .OfType<Guid>().ToHashSet().SetEquals(group),"HUD portrait or exact selected outlines missing.");
            if(!ReferenceEquals(prior,layer.Document!()))throw new Exception("HUD preview modified source.");
            CaptureTestWindow(review,"studio-graph-hud-ready-group-layout");
            Click(Find<Button>(review,"HudArrangeCancel"));
            await Until(()=>!review.IsVisible&&open.IsEnabled,"HUD layout cancel did not return.");
            if(!ReferenceEquals(prior,layer.Document!())||undo.IsEnabled)throw new Exception("HUD layout cancel changed draft.");
            review=await Open();Click(Find<Button>(review,"HudArrangeConfirm"));
            await Until(()=>!review.IsVisible&&undo.IsEnabled&&Elements(layer.Document!()).SequenceEqual(Elements(expected)),
                "HUD preset did not stage exact adaptive layout.");
            Click(undo);await Until(()=>ReferenceEquals(layer.Document!(),prior)&&!undo.IsEnabled,"HUD preset Undo did not restore exact draft.");
            if(!ReferenceEquals(baseline,_currentScene)||HasChanges||UndoMenu.IsEnabled||
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(source))throw new Exception("HUD layout wrote scene before ordinary Save.");
        }
        finally{if(shelfWindow?.IsVisible==true)shelfWindow.Close();if(editor?.IsVisible==true)editor.Close();await action;}
    }

    /// <summary>One actual screen-edit path retains typed edits, differing visibility rules and exact selection.</summary>
    private async Task VerifyHudScreenDraftNavigationAsync()
    {
        static T Find<T>(Control owner,string name) where T:Control=>
            owner.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Until(Func<bool> done,string error)
        {for(int i=0;i<180;i++){if(done())return;await Task.Delay(20);}throw new Exception(error);}
        var a=new HudText{Id=Guid.NewGuid(),Text="First",Screen="Market",ShowKey="Market.Open",ShowValue=1,Anchor=HudAnchor.TopLeft,
            Width=180,Height=45,FontSize=17,Color="#FFFFFF",OffsetX=10,OffsetY=10};
        var b=a with{Id=Guid.NewGuid(),Text="Second",ShowKey="Market.Stock",ShowValue=2,OffsetY=80};
        var other=a with{Id=Guid.NewGuid(),Text="Elsewhere",Screen="Inventory",ShowKey=null,ShowValue=0};
        var original=HudDocument.Empty with{Texts=[a,b,other]};
        var host=new HudEditorWindow(original,initialSessionValue:key=>key=="Market.Open"?1:0);
        var task=host.ShowDialog<HudDocument?>(this);
        Window? manager=null;HudEditorWindow? child=null;
        try
        {
            await Until(()=>host.IsVisible&&Find<ListBox>(host,"HudElementList").ItemCount==3,"HUD screen navigation host unavailable.");
            Click(Find<Button>(host,"HudScreensButton"));
            await Until(()=>(manager=host.OwnedWindows.FirstOrDefault(x=>x.IsVisible&&x.Name=="HudScreenManager")) is not null,
                "HUD screen list did not open.");
            var managerWindow=manager!;
            Find<ListBox>(managerWindow,"HudScreenList").SelectedItem="Market";
            if(Find<TextBox>(managerWindow,"HudScreenKey").Text!=""||Find<TextBox>(managerWindow,"HudScreenValue").Text!="")
                throw new Exception("Mixed screen conditions were replaced by the first member.");
            Click(Find<Button>(managerWindow,"HudScreenEdit"));
            await Until(()=>(child=managerWindow.OwnedWindows.OfType<HudEditorWindow>().FirstOrDefault(w=>w.IsVisible)) is not null,
                "HUD isolated screen did not open.");
            var editor=child!;var list=Find<ListBox>(editor,"HudElementList");
            var layer=editor.GetVisualDescendants().OfType<HudManipulationLayer>().Single();
            var preview=editor.GetVisualDescendants().OfType<HudPreviewCanvas>().Single();
            await Until(()=>list.ItemCount==2&&preview.Children.Count==2,"HUD isolated screen included unrelated members.");
            var text=Find<TextBox>(editor,"HudStudioText");
            text.Text="First edited";list.SelectedIndex=1;
            await Until(()=>layer.Selected?.Invoke()==b.Id&&text.Text=="Second","HUD selection and inspector disagree.");
            if(layer.Document!().Texts.Single(x=>x.Id==a.Id).Text!="First edited"||
               Find<TextBlock>(editor,"HudStudioVisibility").Text?.Contains("Market.Stock")!=true)
                throw new Exception("HUD navigation lost draft text or actual condition.");
            var width=Find<TextBox>(editor,"HudStudioWidth");
            width.Text="bad";list.SelectedIndex=0;
            if(list.SelectedIndex!=1||layer.Selected?.Invoke()!=b.Id||width.Text!="bad")
                throw new Exception("Invalid HUD form was silently lost during selection.");
            width.Text=b.Width.ToString(System.Globalization.CultureInfo.InvariantCulture);
            list.SelectedIndex=0;
            var visibility=Find<TextBlock>(editor,"HudStudioVisibility");
            var initial=Find<CheckBox>(editor,"HudInitialPreview");
            var inspector=visibility.GetVisualAncestors().OfType<ScrollViewer>().First();
            bool InViewport(Control control)=>control.TranslatePoint(new Point(0,0),inspector) is Point top&&
                control.TranslatePoint(new Point(control.Bounds.Width,control.Bounds.Height),inspector) is Point bottom&&
                top.Y>=-1&&bottom.Y<=inspector.Bounds.Height+1;
            await Until(()=>visibility.Text?.Contains("Market.Open")==true&&InViewport(visibility)&&InViewport(initial),
                "Selected HUD condition or initial preview is hidden below the inspector fold.");
            initial.IsChecked=true;
            await Until(()=>preview.Children.OfType<Control>().Any(x=>Equals(x.Tag,a.Id)&&x.IsVisible)&&
                preview.Children.OfType<Control>().Any(x=>Equals(x.Tag,b.Id)&&!x.IsVisible),"HUD launch preview ignored actual condition defaults.");
            initial.IsChecked=false;
            await Until(()=>preview.Children.OfType<Control>().Count(x=>x.IsVisible)==2,
                "Leaving launch preview did not restore all editable elements.");
            editor.UpdateLayout();await Task.Delay(100);
            CaptureTestWindow(editor,"studio-graph-hud-screen-conditions");
            // Exercise a single real gesture in the selected screen in this targeted profile.
            var beforeDrag=layer.Document!();
            var placement=HudLayout.Arrange(beforeDrag,layer.Bounds.Width,layer.Bounds.Height).Single(x=>x.Element.Id==a.Id);
            var from=new Point(placement.X+placement.Width/2,placement.Y+placement.Height/2);
            var to=from+new Vector(12,9);var pointer=new Pointer(85,PointerType.Mouse,true);
            Point At(Point point)=>layer.TranslatePoint(point,editor)??throw new Exception("HUD screen gesture position.");
            layer.RaiseEvent(new PointerPressedEventArgs(layer,pointer,editor,At(from),1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.None,1));
            if(pointer.Captured!=layer)throw new Exception("HUD screen gesture did not capture the pointer.");
            layer.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent,layer,pointer,editor,At(to),2,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.Other),KeyModifiers.None));
            layer.RaiseEvent(new PointerReleasedEventArgs(layer,pointer,editor,At(to),3,
                new PointerPointProperties(RawInputModifiers.None,PointerUpdateKind.LeftButtonReleased),KeyModifiers.None,MouseButton.Left));
            var moved=layer.Document!();var undo=Find<Button>(editor,"HudGroupLayoutUndo");var redo=Find<Button>(editor,"HudGroupLayoutRedo");
            if(ReferenceEquals(moved,beforeDrag)||!undo.IsEnabled||moved.Texts.Single(x=>x.Id==b.Id)!=b)
                throw new Exception("HUD screen gesture did not change just the chosen element.");
            Click(undo);
            await Until(()=>ReferenceEquals(layer.Document!(),beforeDrag)&&redo.IsEnabled&&layer.Selected?.Invoke()==a.Id,
                "HUD screen gesture did not restore the exact draft and selection.");
            Click(redo);
            await Until(()=>ReferenceEquals(layer.Document!(),moved)&&undo.IsEnabled&&layer.Selected?.Invoke()==a.Id,
                "HUD screen gesture redo did not restore the exact draft and selection.");
            Click(undo);
            await Until(()=>ReferenceEquals(layer.Document!(),beforeDrag),"HUD screen gesture could not be undone before saving.");
            void Save(Window w)=>Click(w.GetVisualDescendants().OfType<Button>().Single(x=>Equals(x.Content,EditorLocalization.Get("SaveNow"))));
            Save(editor);
            await Until(()=>!managerWindow.IsVisible&&!editor.IsVisible,"HUD screen did not return to parent draft.");
            Save(host);var result=await task;
            if(result is null||result.Texts.Single(x=>x.Id==a.Id)!=a with{Text="First edited"}||
               result.Texts.Single(x=>x.Id==b.Id)!=b||result.Texts.Single(x=>x.Id==other.Id)!=other)
                throw new Exception("HUD screen edit changed another screen, condition or UUID.");
        }
        finally
        {
            if(child?.IsVisible==true)child.Close();
            if(manager?.IsVisible==true)manager.Close();
            if(host.IsVisible)host.Close();await task;
        }
    }

    /// <summary>Check the actual compact HUD workspace and exact anchor guides without repeating the full group-layout suite.</summary>
    private async Task VerifyHudStudioLayoutAsync(DirectoryInfo root)
    {
        await VerifyHudReadyLayoutShelfAsync(root);
        await VerifyHudScreenDraftNavigationAsync();
        static T Find<T>(Control parent, string name) where T : Control =>
            parent.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 180; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        static HudText[] Elements(HudDocument doc) => doc.Texts.Concat(doc.Images).Concat(doc.Meters).Concat(doc.Buttons).ToArray();
        var a = new HudText { Id = Guid.NewGuid(), Text = "Очки", Anchor = HudAnchor.TopLeft,
            OffsetX = 24, OffsetY = 24, Width = 185, Height = 42, FontSize = 17, Color = "#FFDD88" };
        var b = new HudButton { Id = Guid.NewGuid(), Text = "Инвентарь", Anchor = HudAnchor.BottomRight,
            OffsetX = 32, OffsetY = 32, Width = 130, Height = 42, FontSize = 16, Color = "#FFFFFF",
            Background = "#405A78" };
        var c = new HudMeter { Id = Guid.NewGuid(), Text = "Здоровье: ", Anchor = HudAnchor.TopLeft,
            OffsetX = 24, OffsetY = 76, Width = 185, Height = 45, FontSize = 14, Color = "#FFFFFF",
            Binding = new HudBinding { Source = HudValueSource.Health }, Minimum = 0, Maximum = 100,
            Fill = "#397E6D", Background = "#263142" };
        var topRight = a with { Id = Guid.NewGuid(), Text = "Инвентарь", Anchor = HudAnchor.TopRight, OffsetX = 28, OffsetY = 28 };
        var bottomLeft = a with { Id = Guid.NewGuid(), Text = "Цель", Anchor = HudAnchor.BottomLeft, OffsetX = 28, OffsetY = 28, Rotation = 60 };
        var centerText = a with { Id = Guid.NewGuid(), Text = "⊕", Anchor = HudAnchor.Center, OffsetX = 0, OffsetY = 0 };
        var original = HudDocument.Empty with { Texts = [a, topRight, bottomLeft, centerText], Buttons = [b], Meters = [c] };
        var project = await _projectService.CreateAsync(root.FullName, "HUD studio anchor");
        var scene = SceneHud.Write(await _projectService.LoadMainSceneAsync(project), original);
        await _projectService.SaveSceneAsync(project, scene);
        await ShowProjectAsync(project);
        var baseline = _currentScene!;
        byte[] source = File.ReadAllBytes(baseline.SceneFilePath);
        ResetHistory();
        var action = ShowHudEditorAsync();
        HudEditorWindow? dialog = null;
        try
        {
            await Until(() => (dialog = OwnedWindows.OfType<HudEditorWindow>().FirstOrDefault(w => w.IsVisible)) is not null,
                "HUD studio did not open.");
            var editor = dialog!;
            var layer = editor.GetVisualDescendants().OfType<HudManipulationLayer>().Single();
            await Until(() => layer.Bounds.Width > 200 && layer.Bounds.Height > 150, "HUD studio preview did not lay out.");
            // The chosen 6B workspace exposes real anchor, insets and dimensions before lower appearance fields.
            var propertyFields = Find<StackPanel>(editor, "HudStudioFields");
            var list = Find<ListBox>(editor, "HudElementList");
            var snapStep = Find<ComboBox>(editor, "HudStudioSnapStep");
            var snapEnabled = Find<CheckBox>(editor, "HudStudioSnapEnabled");
            var guides = Find<CheckBox>(editor, "HudStudioAnchorGuides");
            var anchor = Find<ComboBox>(editor, "HudStudioAnchor");
            var aspect = Find<ComboBox>(editor, "HudPreviewAspect");
            var directAspects=Find<StackPanel>(editor,"HudStudioAspectQuick");
            var direct=directAspects.Children.OfType<ToggleButton>().ToArray();
            if(direct.Length!=5)throw new Exception("HUD direct format choices omitted a supported aspect.");
            var aspectFooter=Find<Grid>(editor,"HudStudioAspectToolbar");
            var snapToolbar=Find<Grid>(editor,"HudStudioSnapToolbar");
            await Until(()=>aspectFooter.TranslatePoint(new Point(0,0),editor) is Point footerAt&&
                layer.TranslatePoint(new Point(0,layer.Bounds.Height),editor) is Point previewEnd&&
                snapToolbar.TranslatePoint(new Point(0,snapToolbar.Bounds.Height),editor) is Point snapEnd&&
                layer.TranslatePoint(new Point(0,0),editor) is Point previewAt&&
                footerAt.Y>=previewEnd.Y-1&&snapEnd.Y<=previewAt.Y+1,
                "HUD format controls were not below the actual preview or snap controls were not above it.");
            await Until(()=>directAspects.IsEffectivelyVisible&&!aspect.IsEffectivelyVisible&&direct[0].IsChecked==true,
                "HUD roomy canvas did not expose direct aspect choices.");
            double originalWindowWidth = editor.Width, originalBoundsWidth = editor.Bounds.Width;
            void CheckCompactFields()
            {
                foreach (string key in new[] { "HudStudioOffsetX", "HudStudioOffsetY", "HudStudioWidth", "HudStudioHeight", "HudStudioRotation", "HudStudioFontSize" })
                {
                    var field = Find<TextBox>(editor, key);
                    if (!field.IsEffectivelyVisible || !field.IsEnabled || field.Bounds.Width < 30 ||
                        field.TranslatePoint(new Point(0, 0), propertyFields) is not Point origin ||
                        field.TranslatePoint(new Point(field.Bounds.Width, field.Bounds.Height), propertyFields) is not Point end ||
                        origin.X < -1 || end.X > propertyFields.Bounds.Width + 1)
                        throw new Exception("HUD compact geometry field clipped: " + key);
                }
            }
            void CheckQuickActions()
            {
                foreach(string name in new[]{"HudStudioAddText","HudStudioAddButton","HudStudioAddMeter","HudStudioAddImage","HudStudioDuplicate","HudStudioRemove",
                    "HudStudioReadyTemplates","HudAddReadyControls","HudAddReadyArt"})
                    if(Find<Button>(editor,name) is not {IsEffectivelyVisible:true,Bounds.Width:>24})
                        throw new Exception("HUD quick action was hidden or clipped: "+name);
            }
            CheckCompactFields();CheckQuickActions();
            editor.Width = editor.MinWidth;
            await Until(() => editor.Bounds.Width <= editor.MinWidth + 2 && layer.Bounds.Width > 100, "HUD minimum width not arranged.");
            CheckCompactFields();CheckQuickActions();
            await Until(()=>!directAspects.IsEffectivelyVisible&&aspect.IsEffectivelyVisible,
                "HUD narrow canvas did not switch to the compact aspect selector.");
            editor.Width = originalWindowWidth;
            await Until(() => Math.Abs(editor.Bounds.Width - originalBoundsWidth) < 3 && layer.Bounds.Width > 200, "HUD normal width not restored.");
            if (!guides.IsChecked.GetValueOrDefault() || !layer.ShowAnchorGuides || anchor.SelectedIndex != (int)HudAnchor.TopLeft ||
                snapStep.SelectedIndex != 3 || layer.SnapStep != 10)
                throw new Exception("HUD studio default guide, anchor or grid step.");
            foreach (var placement in HudLayout.Arrange(original, layer.Bounds.Width, layer.Bounds.Height))
            {
                var guide = HudManipulationLayer.AnchorGuide(placement, layer.Bounds.Size);
                var model = placement.Element;
                bool right = model.Anchor is HudAnchor.TopRight or HudAnchor.BottomRight;
                bool bottom = model.Anchor is HudAnchor.BottomLeft or HudAnchor.BottomRight;
                bool center = model.Anchor == HudAnchor.Center;
                if (guide.Viewport != new Point(center ? layer.Bounds.Width / 2 : right ? layer.Bounds.Width : 0,
                        center ? layer.Bounds.Height / 2 : bottom ? layer.Bounds.Height : 0) ||
                    guide.Element != new Point(placement.X + (center ? placement.Width / 2 : right ? placement.Width : 0),
                        placement.Y + (center ? placement.Height / 2 : bottom ? placement.Height : 0)))
                    throw new Exception("HUD anchor guide did not use actual measured placement.");
                var badge=HudManipulationLayer.AnchorBadgeBounds(placement,layer.Bounds.Size,new Size(112,24));
                if(badge is not {} bounds||bounds.Left<4||bounds.Top<4||
                    bounds.Right>layer.Bounds.Width-4||bounds.Bottom>layer.Bounds.Height-4||
                    (model.Rotation==0&&bounds.Intersects(new Rect(placement.X,placement.Y,placement.Width,placement.Height))))
                    throw new Exception("HUD anchor badge overlaps its exact selected placement or leaves the preview.");
                string glyph=model.Anchor switch{HudAnchor.TopLeft=>"↖",HudAnchor.TopRight=>"↗",
                    HudAnchor.BottomLeft=>"↙",HudAnchor.BottomRight=>"↘",_=>"⊙"};
                string expected=EditorLocalization.Format("HudStudioAnchorBadge",glyph,
                    model.OffsetX.ToString("0.##",System.Globalization.CultureInfo.CurrentCulture),
                    model.OffsetY.ToString("0.##",System.Globalization.CultureInfo.CurrentCulture));
                if(HudManipulationLayer.AnchorBadgeText(model)!=expected||
                    HudManipulationLayer.AnchorBadgeBounds(placement,new Size(80,20),new Size(112,24)) is not null)
                    throw new Exception("HUD anchor readout omitted the authored insets or failed narrow-preview gating.");
            }
            var signed=centerText with {OffsetX=-32.5,OffsetY=12.25};
            if(HudManipulationLayer.AnchorBadgeText(signed)!=EditorLocalization.Format("HudStudioAnchorBadge","⊙",
                signed.OffsetX.ToString("0.##",System.Globalization.CultureInfo.CurrentCulture),
                signed.OffsetY.ToString("0.##",System.Globalization.CultureInfo.CurrentCulture)))
                throw new Exception("HUD anchor readout lost signed logical offsets.");
            guides.IsChecked = false;
            snapStep.SelectedIndex = 2; snapEnabled.IsChecked = true;
            if (layer.ShowAnchorGuides || layer.SnapStep != 8 || !layer.Snap)
                throw new Exception("HUD guide and snap controls are not connected to actual manipulation.");
            guides.IsChecked = true;
            list.SelectedIndex = Array.FindIndex(Elements(original), item => item.Id == c.Id);
            await Until(() => layer.Selected?.Invoke() == c.Id && Find<StackPanel>(editor, "HudStudioMeterGroup").IsEffectivelyVisible,
                "HUD selected meter settings missing.");
            if (Find<StackPanel>(editor, "HudStudioImageGroup").IsEffectivelyVisible)
                throw new Exception("HUD meter exposed unrelated image settings.");
            var selectedType=Find<TextBlock>(editor,"HudStudioSelection");
            if(!selectedType.Text!.StartsWith(EditorLocalization.Get("HudStudioTypeMeter"),StringComparison.Ordinal)||
                ToolTip.GetTip(selectedType)?.ToString()?.Contains(c.Id.ToString("D"),StringComparison.Ordinal)!=true)
                throw new Exception("HUD inspector did not show the actual selected element type and exact identity.");
            var meterRow=list.GetVisualDescendants().OfType<Grid>()
                .FirstOrDefault(row=>row.Name=="HudStudioElementRow"&&Equals(row.Tag,c.Id)&&row.IsEffectivelyVisible);
            var meterGlyph=meterRow?.GetVisualDescendants().OfType<TextBlock>()
                .FirstOrDefault(glyph=>glyph.Name=="HudStudioRoleGlyph"&&Equals(glyph.Tag,c.Id));
            if(meterRow is null||meterGlyph?.Text!="▰"||
                ToolTip.GetTip(meterRow)?.ToString()?.Contains(c.Id.ToString("D"),StringComparison.Ordinal)!=true||
                !list.GetVisualDescendants().OfType<TextBlock>().Any(glyph=>glyph.Name=="HudStudioRoleGlyph"&&glyph.Text=="T"))
                throw new Exception("HUD layers did not retain exact element identity or actual type icons.");
            await Until(()=>directAspects.IsEffectivelyVisible&&direct.All(b=>b.IsEffectivelyVisible&&b.Bounds.Width>=30),
                "HUD direct aspect buttons did not fit after restoring the window.");
            direct[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(aspect.SelectedIndex!=1||direct[1].IsChecked!=true||direct.Count(b=>b.IsChecked==true)!=1)
                throw new Exception("HUD direct choice did not update the shared aspect index.");
            await Until(() => layer.Bounds.Height > 1 && Math.Abs(layer.Bounds.Width - layer.Bounds.Height * 16d / 9) < 3,
                "HUD studio did not show the actual 16:9 preview.");
            CaptureTestWindow(editor, "hud-studio-anchor");
            // The same real canvas expands, with no draft edit, aspect change or replacement inspector.
            var focus=Find<ToggleButton>(editor,"HudStudioFocusToggle");
            var beforeFocus=layer.Document!();
            double normalWidth=layer.Bounds.Width,normalListWidth=list.Bounds.Width;
            var filter=Find<TextBox>(editor,"HudStudioFind");filter.Text="Здоровье";
            focus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>!list.IsEffectivelyVisible&&!propertyFields.IsEffectivelyVisible&&layer.Bounds.Width>normalWidth+100,
                "HUD focus did not free the side panel space.");
            if(focus.IsChecked!=true||aspect.SelectedIndex!=1||layer.Selected?.Invoke()!=c.Id||
                !ReferenceEquals(beforeFocus,layer.Document!())||Math.Abs(layer.Bounds.Width-layer.Bounds.Height*16d/9)>3)
                throw new Exception("HUD focus changed authored layout, selection or ratio.");
            CaptureTestWindow(editor,"hud-studio-focus");
            focus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>list.IsEffectivelyVisible&&propertyFields.IsEffectivelyVisible&&
                Math.Abs(layer.Bounds.Width-normalWidth)<3&&Math.Abs(list.Bounds.Width-normalListWidth)<3,
                "HUD focus did not restore both panel widths.");
            if(focus.IsChecked==true||filter.Text!="Здоровье"||!ReferenceEquals(beforeFocus,layer.Document!())||layer.Selected?.Invoke()!=c.Id)
                throw new Exception("HUD focus lost the selected element, search or draft.");
            editor.RaiseEvent(new KeyEventArgs {RoutedEvent=InputElement.KeyDownEvent,Key=Key.F11});
            await Until(()=>focus.IsChecked==true&&!list.IsEffectivelyVisible,"HUD F11 did not enter focus.");
            editor.RaiseEvent(new KeyEventArgs {RoutedEvent=InputElement.KeyDownEvent,Key=Key.F,KeyModifiers=KeyModifiers.Control});
            await Until(()=>focus.IsChecked!=true&&filter.IsEffectivelyVisible&&Math.Abs(layer.Bounds.Width-normalWidth)<3,
                "HUD Ctrl+F did not restore the layer search.");
            if(!ReferenceEquals(beforeFocus,layer.Document!())||layer.Selected?.Invoke()!=c.Id||filter.Text!="Здоровье")
                throw new Exception("HUD search from focus changed the selected object or draft.");
            filter.Text="";
            // Configure a real four-control toolbar, inspect actual rendered buttons, and cancel without inserting it.
            var beforeReady=Elements(layer.Document!());
            Find<Button>(editor,"HudAddReadyControls").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Window? ready=null;
            try
            {
                await Until(()=>(ready=editor.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="HudReadyControlsWindow")) is not null,
                    "HUD ready controls did not open.");
                var readyWindow=ready!;
                var templatePicker=Find<ComboBox>(readyWindow,"HudReadyControlsTemplate");
                var shelf=Find<ListBox>(readyWindow,"HudReadyControlsShelf");
                var searchReady=Find<TextBox>(readyWindow,"HudReadyControlsSearch");
                var kindReady=Find<ComboBox>(readyWindow,"HudReadyControlsKind");
                var favoritesOnly=Find<CheckBox>(readyWindow,"HudReadyControlsFavoritesOnly");
                var favorite=Find<Button>(readyWindow,"HudReadyControlsFavorite");
                bool ExactTemplate(string key)=>templatePicker.SelectedItem is ReadyHudControlsCatalog.TemplateRow selected&&selected.Template.NameKey==key&&
                    shelf.SelectedItem is ReadyHudControlsCatalog.TemplateRow shown&&shown.Template.NameKey==key;
                await Until(()=>shelf.Items.OfType<ReadyHudControlsCatalog.TemplateRow>().Count()==26&&templatePicker.Items.Count()==26,
                    "HUD ready shelf did not retain all 26 layouts.");
                searchReady.Text="HudReadyQuests";
                await Until(()=>shelf.Items.Count()==1&&ExactTemplate("HudReadyGameToolsMenu"),"HUD search ignored a caption contained inside the template.");
                searchReady.Text="";
                await Until(()=>shelf.Items.Count()==26,"HUD search reset did not restore the full catalog.");
                kindReady.SelectedIndex=(int)ReadyHudControlsCatalog.ShelfFilter.Danger;
                await Until(()=>shelf.Items.OfType<ReadyHudControlsCatalog.TemplateRow>().Any()&&shelf.Items.Count()<26&&
                    shelf.Items.OfType<ReadyHudControlsCatalog.TemplateRow>().All(row=>row.Template.Buttons.Any(spec=>spec.Kind==ReadyHudControlsCatalog.Role.Danger)),
                    "HUD role filter ignored actual danger buttons.");
                kindReady.SelectedIndex=(int)ReadyHudControlsCatalog.ShelfFilter.All;
                searchReady.Text="HudReadyQuests";
                await Until(()=>shelf.Items.Count()==1&&ExactTemplate("HudReadyGameToolsMenu"),"HUD template selection did not restore a valid shelf item.");
                favorite.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>shelf.Items.Count()==1&&shelf.Items.OfType<ReadyHudControlsCatalog.TemplateRow>().Single().Favorite&&
                    Equals(favorite.Content,"★"),"HUD bookmark did not follow exact template identity.");
                searchReady.Text="";
                await Until(()=>shelf.Items.Count()==26&&ExactTemplate("HudReadyGameToolsMenu"),"HUD bookmark changed the selected template.");
                favoritesOnly.IsChecked=true;
                await Until(()=>shelf.Items.Count()==1&&ExactTemplate("HudReadyGameToolsMenu"),"HUD favorite shelf did not filter by the stable template key.");
                favoritesOnly.IsChecked=false;
                await Until(()=>shelf.Items.Count()==26&&templatePicker.SelectedIndex==25&&ExactTemplate("HudReadyGameToolsMenu"),
                    "HUD favorite reset changed the stable catalog order.");
                var rowPicker=Find<ComboBox>(readyWindow,"HudReadyArrangement");
                rowPicker.SelectedIndex=(int)ReadyHudControlsCatalog.Arrangement.Row;
                var widthField=Find<NumericUpDown>(readyWindow,"HudReadyWidth");
                var confirmReady=Find<Button>(readyWindow,"HudReadyControlsConfirm");
                widthField.Value=480;
                await Until(()=>!confirmReady.IsEnabled,"HUD ready controls enabled an oversized row.");
                widthField.Value=180;
                Find<NumericUpDown>(readyWindow,"HudReadyGap").Value=12;
                var preview=Find<HudPreviewCanvas>(readyWindow,"HudReadyControlsPreview");
                var composition=Find<ListBox>(readyWindow,"HudReadyControlsComposition");
                bool ExactPreview()=>confirmReady.IsEnabled&&preview.Bounds.Width>200&&
                    preview.Children.OfType<Button>().Count()==5&&preview.Children.OfType<Button>().All(v=>v.Bounds.Width>20)&&
                    composition.Items.OfType<ReadyHudControlsCatalog.CompositionRow>().Count()==4&&
                    composition.Items.OfType<ReadyHudControlsCatalog.CompositionRow>().All(row=>row.Button is {Width:180,Height:46});
                await Until(ExactPreview,"HUD ready toolbar was not rendered at its exact reviewed layout.");
                // An invalid raw NumericUpDown.Text can retain its previous Value. It must not confirm an old plan.
                widthField.Text="__invalid_width__";
                confirmReady.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(!readyWindow.IsVisible)throw new Exception("Invalid raw HUD width accepted an earlier plan.");
                await Until(()=>!confirmReady.IsEnabled,"Invalid raw HUD number kept confirmation enabled.");
                widthField.Text="180";
                await Until(ExactPreview,"HUD ready composition did not recover after correcting the raw text.");
                var buttons=preview.Children.OfType<Button>().Where(v=>!Equals(v.Tag,b.Id)).ToArray();
                if(buttons.Length!=4||!buttons.Select(v=>v.Content?.ToString()).SequenceEqual(
                    new[]{"HudReadyInventory","HudReadyMap","HudReadyQuests","HudReadyPause"}.Select(EditorLocalization.Get))||
                    !composition.Items.OfType<ReadyHudControlsCatalog.CompositionRow>().Select(row=>(object?)row.Button?.Id)
                        .SequenceEqual(buttons.Select(button=>button.Tag))||
                    composition.Items.OfType<ReadyHudControlsCatalog.CompositionRow>().Any(row=>row.Role!=ReadyHudControlsCatalog.Role.Normal)||
                    buttons.Zip(buttons.Skip(1)).Any(pair=>Canvas.GetLeft(pair.Second)<=Canvas.GetLeft(pair.First)||
                        Math.Abs(Canvas.GetTop(pair.Second)-Canvas.GetTop(pair.First))>1e-6))
                    throw new Exception("HUD ready toolbar preview lost its configured horizontal order.");
                var format=Find<ComboBox>(readyWindow,"HudReadyPreviewAspect");
                format.SelectedIndex=4;
                await Until(()=>preview.Bounds.Height>150&&Math.Abs(preview.Bounds.Width/preview.Bounds.Height-9d/16)<.03,
                    "HUD ready controls did not fit the real portrait preview.");
                format.SelectedIndex=1;
                await Until(()=>Math.Abs(preview.Bounds.Width/preview.Bounds.Height-16d/9)<.03,
                    "HUD ready controls did not return to the real 16:9 preview.");
                await Until(()=>composition.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.IsEffectivelyVisible&&
                    x.Bounds.Width>0&&x.Bounds.Height>0&&x.Text?.Contains(buttons[0].Tag!.ToString()!,StringComparison.OrdinalIgnoreCase)==true)&&
                    shelf.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.IsEffectivelyVisible&&x.Bounds.Width>0&&x.Bounds.Height>0&&
                        x.Text?.Contains("★ "+EditorLocalization.Get("HudReadyGameToolsMenu"))==true),
                    "HUD exact composition or bookmarked shelf row did not render.");
                await Task.Delay(150);CaptureTestWindow(readyWindow,"hud-ready-configurable-toolbar");
                Find<Button>(readyWindow,"HudReadyControlsCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>!readyWindow.IsVisible,"HUD ready toolbar did not close on cancel.");
                if(!beforeReady.SequenceEqual(Elements(layer.Document!()))||!source.SequenceEqual(File.ReadAllBytes(baseline.SceneFilePath)))
                    throw new Exception("HUD ready toolbar cancellation changed the authored scene.");
                ready=null;
                Find<Button>(editor,"HudAddReadyControls").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>(ready=editor.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="HudReadyControlsWindow")) is not null,
                    "HUD favorite review did not reopen.");
                var again=ready!;
                var againShelf=Find<ListBox>(again,"HudReadyControlsShelf");
                await Until(()=>againShelf.Items.Count()==26,"HUD shelf was not restored after cancellation.");
                Find<CheckBox>(again,"HudReadyControlsFavoritesOnly").IsChecked=true;
                await Until(()=>againShelf.Items.Count()==1&&againShelf.Items.OfType<ReadyHudControlsCatalog.TemplateRow>().Single() is {Favorite:true} row&&
                    row.Template.NameKey=="HudReadyGameToolsMenu","HUD bookmark was lost when the review was cancelled.");
                Find<Button>(again,"HudReadyControlsFavorite").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>againShelf.Items.Count()==0&&!Find<Button>(again,"HudReadyControlsConfirm").IsEnabled,
                    "An empty favorite shelf retained an applicable plan.");
                Find<Button>(again,"HudReadyControlsCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>!again.IsVisible,"HUD bookmark review did not cancel.");
                if(!beforeReady.SequenceEqual(Elements(layer.Document!()))||!source.SequenceEqual(File.ReadAllBytes(baseline.SceneFilePath)))
                    throw new Exception("HUD bookmark changes affected authored data.");
            }
            finally{if(ready?.IsVisible==true)ready.Close(null);}
            // The chosen 6B workspace opens a bounded geometry review and jumps to an exact element and screen aspect.
            var sizeCheck = Find<Button>(editor, "HudStudioCheckSizes");
            var beforeReview = layer.Document!();
            sizeCheck.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Window? sizeDialog = null;
            try
            {
                await Until(() => (sizeDialog = editor.OwnedWindows.FirstOrDefault(w => w.IsVisible && w.Name == "HudStudioSizeAudit")) is not null,
                    "HUD size review did not open.");
                var warnings = Find<ListBox>(sizeDialog!, "HudStudioSizeIssues");
                var warningRows = warnings.Items.Cast<string>().ToArray();
                if (warningRows.Length != 4 || warningRows.Any(row => !row.Contains(bottomLeft.Id.ToString("N")[..8], StringComparison.Ordinal)) ||
                    warningRows.Any(row => !row.Contains(EditorLocalization.Get("HudStudioSizeClip"), StringComparison.Ordinal)))
                    throw new Exception("HUD size review did not show the actual rotated edge at all four ratios.");
                int portraitIndex = Array.FindIndex(warningRows, row => row.StartsWith("9:16", StringComparison.Ordinal));
                if (portraitIndex < 0) throw new Exception("HUD portrait warning missing.");
                warnings.SelectedIndex = portraitIndex;
                CaptureTestWindow(sizeDialog!, "hud-studio-size-audit");
                Find<Button>(sizeDialog!, "HudStudioSizeOpen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(() => !sizeDialog!.IsVisible && layer.Selected?.Invoke() == bottomLeft.Id && aspect.SelectedIndex == 4 && direct[4].IsChecked==true,
                    "HUD size review did not navigate to the correct element and aspect.");
                if (!ReferenceEquals(beforeReview, layer.Document!()))
                    throw new Exception("HUD size review changed the authored document.");
            }
            finally { if (sizeDialog?.IsVisible == true) sizeDialog.Close(null); }
            aspect.SelectedIndex = 1;
            list.SelectedIndex = Array.FindIndex(Elements(original), item => item.Id == c.Id);
            await Until(() => layer.Selected?.Invoke() == c.Id && Math.Abs(layer.Bounds.Width - layer.Bounds.Height * 16d / 9) < 3,
                "HUD size review fixture did not restore the normal preview.");
            var reanchor=Find<Button>(editor,"HudStudioReanchor");
            await Until(()=>reanchor.IsEffectivelyVisible&&reanchor.IsEnabled,"HUD reanchor action is inaccessible.");
            var previous=layer.Document!();
            var previousSize=layer.Bounds.Size;
            var oldPlacement=HudLayout.Arrange(previous,previousSize.Width,previousSize.Height).Single(p=>p.Element.Id==c.Id);
            reanchor.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>reanchor.ContextMenu is {IsOpen:true},"HUD reanchor menu did not open.");
            var anchorMenu=reanchor.ContextMenu!;
            var newAnchor=anchorMenu.Items.OfType<MenuItem>().Single(item=>Equals(item.Tag,HudAnchor.BottomRight));
            anchorMenu.Close();newAnchor.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(()=>layer.Document!().Meters.Single().Anchor==HudAnchor.BottomRight,"HUD anchor did not change.");
            var adjusted=layer.Document!();
            var newPlacement=HudLayout.Arrange(adjusted,previousSize.Width,previousSize.Height).Single(p=>p.Element.Id==c.Id);
            var newMeter=adjusted.Meters.Single();
            if(Math.Abs(oldPlacement.X-newPlacement.X)>1e-7||Math.Abs(oldPlacement.Y-newPlacement.Y)>1e-7||
                oldPlacement.Width!=newPlacement.Width||oldPlacement.Height!=newPlacement.Height||
                newMeter with {Anchor=c.Anchor,OffsetX=c.OffsetX,OffsetY=c.OffsetY}!=c||
                !adjusted.Texts.SequenceEqual(previous.Texts)||!adjusted.Buttons.SequenceEqual(previous.Buttons))
                throw new Exception("HUD reanchor changed the visible position or unrelated authored fields.");
            var undoAnchor=Find<Button>(editor,"HudGroupLayoutUndo");
            await Until(()=>undoAnchor.IsEnabled,"HUD anchor change cannot be undone.");
            undoAnchor.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>ReferenceEquals(previous,layer.Document!()),"HUD anchor undo did not restore the exact draft.");
            if(!ReferenceEquals(baseline,_currentScene)||UndoMenu.IsEnabled||HasChanges)
                throw new Exception("HUD anchor editing applied scene changes before Save.");
            var duplicate=Find<Button>(editor,"HudStudioDuplicate");
            if(!duplicate.IsEnabled)throw new Exception("Selected meter has no copy action.");
            duplicate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>layer.Document!().Meters.Length==2&&layer.Selected?.Invoke()!=c.Id,"Meter copy did not select its new identity.");
            var draft=layer.Document!();
            var copy=draft.Meters.Single(m=>m.Id!=c.Id);
            if(copy!=(c with {Id=copy.Id,OffsetX=40,OffsetY=92})||draft.Meters.Single(m=>m.Id==c.Id)!=c||
                layer.Selected?.Invoke()!=copy.Id)
                throw new Exception("Meter copy did not preserve the exact authored binding, style or source.");
            list.SelectedIndex=Array.FindIndex(Elements(draft),item=>item.Id==b.Id);
            await Until(()=>layer.Selected?.Invoke()==b.Id&&duplicate.IsEnabled,"Button copy fixture could not select the original.");
            duplicate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>layer.Document!().Buttons.Length==2&&layer.Selected?.Invoke()!=b.Id,"Button copy did not select its new identity.");
            draft=layer.Document!();
            var buttonCopy=draft.Buttons.Single(button=>button.Id!=b.Id);
            if(buttonCopy!=(b with {Id=buttonCopy.Id,OffsetX=16,OffsetY=16})||draft.Buttons.Single(button=>button.Id==b.Id)!=b||
                layer.Selected?.Invoke()!=buttonCopy.Id||copy.Id==buttonCopy.Id)
                throw new Exception("Button copy lost its independent UUID, anchor or properties.");
            list.SelectedIndex = Array.FindIndex(Elements(draft), item => item.Id == a.Id);
            await Until(() => layer.Selected?.Invoke() == a.Id && !Find<StackPanel>(editor, "HudStudioMeterGroup").IsEffectivelyVisible,
                "HUD text did not hide irrelevant meter settings.");
            // The same artwork catalog can add and replace, with exact pending geometry and UUID retention.
            Window? art=null;
            async Task<Window> OpenArt(Button command)
            {
                command.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>(art=editor.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="ReadyHudArtWindow")) is not null,
                    "HUD artwork catalog did not open.");
                return art!;
            }
            async Task PickArtwork(Window window,string id,int kind)
            {
                Find<ComboBox>(window,"ReadyHudArtKind").SelectedIndex=kind;
                Find<TextBox>(window,"ReadyHudArtSearch").Text=id;
                await Until(()=>Find<ListBox>(window,"ReadyHudArtList").Items.Count==1&&
                    Find<ListBox>(window,"ReadyHudArtList").SelectedItem is not null&&Equals(Find<TextBlock>(window,"ReadyHudArtSelectedTitle").Tag,id)&&Find<Button>(window,"ReadyHudArtAdd").IsEnabled,
                    "HUD artwork search did not yield the exact available row: "+id);
            }
            try
            {
                var artWindow=await OpenArt(Find<Button>(editor,"HudAddReadyArt"));
                await PickArtwork(artWindow,"Slate",1);
                Find<Button>(artWindow,"ReadyHudArtFavorite").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Find<CheckBox>(artWindow,"ReadyHudArtFavoriteOnly").IsChecked=true;
                await Until(()=>Equals(Find<Button>(artWindow,"ReadyHudArtFavorite").Content,EditorLocalization.Get("PresetRemoveFavorite"))&&
                    Find<ListBox>(artWindow,"ReadyHudArtList").Items.Count==1,"HUD artwork bookmark not applied.");
                Find<Button>(artWindow,"ReadyHudArtAdd").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>!artWindow.IsVisible&&layer.Document!().Images.Length==1,"HUD frame was not staged.");
                var beforeArt=layer.Document!();var frame=beforeArt.Images.Single();
                var widthField=Find<TextBox>(editor,"HudStudioWidth");
                var replace=Find<Button>(editor,"HudReplaceReadyArt");
                await Until(()=>replace.IsEffectivelyVisible&&layer.Selected?.Invoke()==frame.Id,"HUD replacement action missing from image inspector.");
                widthField.Text="147.5";
                artWindow=await OpenArt(replace);
                Find<CheckBox>(artWindow,"ReadyHudArtFavoriteOnly").IsChecked=true;
                await Until(()=>Find<ListBox>(artWindow,"ReadyHudArtList").Items.Count==1&&
                    Equals(Find<Button>(artWindow,"ReadyHudArtFavorite").Content,EditorLocalization.Get("PresetRemoveFavorite")),
                    "HUD artwork favorite disappeared on reopening.");
                Find<CheckBox>(artWindow,"ReadyHudArtFavoriteOnly").IsChecked=false;
                await PickArtwork(artWindow,"Amber",1);
                var artPreview=Find<Border>(artWindow,"ReadyHudArtPreview");
                await Until(()=>artPreview.Child is HudNineSliceImage slice&&Math.Abs(slice.Width/slice.Height-147.5/frame.Height)<1e-8,
                    "HUD artwork preview ignored pending dimensions.");
                Find<Button>(artWindow,"ReadyHudArtCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>!artWindow.IsVisible,"HUD artwork replacement did not cancel.");
                if(!ReferenceEquals(beforeArt,layer.Document!())||widthField.Text!="147.5")
                    throw new Exception("HUD artwork cancellation applied pending geometry or changed the draft.");
                artWindow=await OpenArt(replace);
                var entries=ReadyHudArtCatalog.Entries().Where(e=>!e.IsFrame).ToArray();
                var icon=entries.First(e=>entries.Count(other=>other.Id.Contains(e.Id,StringComparison.OrdinalIgnoreCase)||
                    EditorLocalization.Get(other.NameKey).Contains(e.Id,StringComparison.OrdinalIgnoreCase))==1);
                await PickArtwork(artWindow,icon.Id,2);
                var tintField=Find<TextBox>(artWindow,"ReadyHudArtTint");
                async Task<Window> OpenTintPalette()
                {
                    Find<Button>(artWindow,"ReadyHudArtTintPalette").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Until(()=>artWindow.OwnedWindows.Any(w=>w.IsVisible),"HUD palette did not open.");
                    return artWindow.OwnedWindows.Single(w=>w.IsVisible);
                }
                var originalTint=tintField.Text;
                var tintDialog=await OpenTintPalette();
                Find<TextBox>(tintDialog,"PaletteHex").Text="112233";
                tintDialog.Close();
                await Until(()=>!tintDialog.IsVisible&&artWindow.IsEnabled,"HUD palette did not cancel.");
                if(tintField.Text!=originalTint)throw new Exception("Cancelled palette changed HUD tint.");
                tintDialog=await OpenTintPalette();
                Find<TextBox>(tintDialog,"PaletteHex").Text="42CB8B";
                Find<Button>(tintDialog,"PaletteApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>tintField.Text=="#42CB8B","HUD palette lost the required hash prefix.");
                Find<TextBox>(artWindow,"ReadyHudArtSearch").Text=icon.Id+" "+EditorLocalization.Get(icon.NameKey);
                await Task.Delay(60);
                if(!Equals(Find<TextBlock>(artWindow,"ReadyHudArtSelectedTitle").Tag,icon.Id))
                    throw new Exception("Mixed ID and title search lost the icon.");
                Find<Button>(artWindow,"ReadyHudArtReset").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>Find<ListBox>(artWindow,"ReadyHudArtList").Items.Count==ReadyHudArtCatalog.Entries().Count()&&
                    Equals(Find<TextBlock>(artWindow,"ReadyHudArtSelectedTitle").Tag,icon.Id)&&tintField.Text=="#42CB8B",
                    "HUD filter reset lost selection or tint.");
                await Until(()=>Find<Border>(artWindow,"ReadyHudArtPreview").Child is Image img&&
                    Math.Abs(img.Width/img.Height-147.5/frame.Height)<1e-8&&Equals(Find<Border>(artWindow,"ReadyHudArtPreview").Tag,0x42CB8B)&&Find<Button>(artWindow,"ReadyHudArtAdd").IsEnabled,
                    "HUD replacement icon preview omitted pending dimensions.");
                await Task.Delay(150);CaptureTestWindow(artWindow,"studio-graph-ready-hud-art-replacement");
                Find<Button>(artWindow,"ReadyHudArtAdd").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>!artWindow.IsVisible&&layer.Document!().Images.Single().AssetPath!=frame.AssetPath,
                    "HUD replacement did not stage the selected icon.");
                var afterArt=layer.Document!();var iconImage=afterArt.Images.Single();
                if(iconImage!=(frame with{Width=147.5,AssetPath=iconImage.AssetPath,NineSlice=null,Stretch=false})||
                    !iconImage.AssetPath.StartsWith("Assets/Sprites/"+icon.Stem+"-42CB8B-",StringComparison.Ordinal)||
                    layer.Selected?.Invoke()!=frame.Id||!afterArt.Texts.SequenceEqual(beforeArt.Texts)||
                    !afterArt.Buttons.SequenceEqual(beforeArt.Buttons)||!afterArt.Meters.SequenceEqual(beforeArt.Meters))
                    throw new Exception("HUD art replacement lost identity, geometry, styling, or unrelated elements.");
            }
            finally{if(art?.IsVisible==true)art.Close(null);}
            snapEnabled.IsChecked = false; snapStep.SelectedIndex = 3;
            if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || HasChanges || !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(source))
                throw new Exception("HUD presentation controls modified authored scene or history.");
        }
        finally { if (dialog?.IsVisible == true) dialog.Close(null); await action; }
        if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || HasChanges || !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(source))
            throw new Exception("Cancelling HUD studio modified authored scene.");
        // Apply one real copy as a normal scene-history edit; the cancelled draft above must not leak.
        // The real current graph owns the original button. Removing it must fail within the same draft,
        // not close the editor and discard the unrelated duplicate.
        var buttonGraph=SceneGraphDraft.Create("HUD button reference",[],sceneButtons:new HashSet<Guid>{b.Id});
        Guid entry=buttonGraph.AddNode(GraphNodeTypes.UiClick,0,200);
        buttonGraph.SetProperties(entry,"",b.Id,0);
        buttonGraph.Connect(entry,"out",buttonGraph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id);
        var savedButtonGraph=await ProjectService.SaveSceneGraphAsync(project,baseline,buttonGraph.Document,null);
        dialog=null;
        var saveAction=ShowHudEditorAsync();
        try
        {
            await Until(()=>(dialog=OwnedWindows.OfType<HudEditorWindow>().FirstOrDefault(w=>w.IsVisible)) is not null,
                "HUD duplicate save did not reopen.");
            var editor=dialog!;
            var list=Find<ListBox>(editor,"HudElementList");
            var layer=editor.GetVisualDescendants().OfType<HudManipulationLayer>().Single();
            list.SelectedIndex=Array.FindIndex(Elements(original),item=>item.Id==b.Id);
            var duplicate=Find<Button>(editor,"HudStudioDuplicate");
            await Until(()=>layer.Selected?.Invoke()==b.Id&&duplicate.IsEnabled,"HUD duplicate save fixture was not ready.");
            duplicate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>layer.Document!().Buttons.Length==2,"HUD duplicate was not staged.");
            var copiedDraft=layer.Document!();
            list.SelectedIndex=Array.FindIndex(Elements(copiedDraft),item=>item.Id==b.Id);
            var remove=Find<Button>(editor,"HudStudioRemove");
            remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>layer.Document!().Buttons.Length==1&&layer.Document!().Buttons.All(button=>button.Id!=b.Id),
                "Referenced button removal was not staged.");
            var rejectedDraft=layer.Document!();var selectedAfterDeletion=layer.Selected?.Invoke();
            var save=editor.GetVisualDescendants().OfType<Button>().Single(button=>Equals(button.Content,EditorLocalization.Get("SaveNow")));
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>editor.IsVisible&&save.IsEnabled&&Find<TextBlock>(editor,"HudDraftStatus").Text==EditorLocalization.Get("HudElementInUse"),
                "Rejected HUD save closed the editor or failed to explain the reference.");
            if(!ReferenceEquals(rejectedDraft,layer.Document!())||layer.Selected?.Invoke()!=selectedAfterDeletion||
                !ReferenceEquals(baseline,_currentScene)||UndoMenu.IsEnabled||HasChanges||!File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(source)||
                !(await ProjectService.ReadSceneGraphSourceAsync(project,baseline))!.Bytes.SequenceEqual(savedButtonGraph.Bytes))
                throw new Exception("Rejected HUD save lost other draft edits, selection, scene or graph.");
            await Task.Delay(100);CaptureTestWindow(editor,"studio-graph-hud-save-reference-refusal");
            var undoDelete=Find<Button>(editor,"HudGroupLayoutUndo");
            if(!undoDelete.IsEnabled)throw new Exception("Referenced HUD deletion could not be undone.");
            undoDelete.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>ReferenceEquals(layer.Document!(),copiedDraft),"Undo after rejected HUD save lost the unrelated copy.");
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>!editor.IsVisible,"HUD duplicate draft was not saved.");
            await saveAction;
            var savedHud=SceneHud.Read(_currentScene!);
            if(savedHud.Buttons.Length!=2||savedHud.Meters.Length!=1||savedHud.Buttons.Single(button=>button.Id==b.Id)!=b||
                !UndoMenu.IsEnabled||!HasChanges||!File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(source))
                throw new Exception("HUD duplicate save did not use ordinary one-command history or leaked the cancelled draft.");
            MoveHistory(false);
            if(!ReferenceEquals(baseline,_currentScene)||UndoMenu.IsEnabled||HasChanges)
                throw new Exception("One Undo did not restore the original HUD.");
        }
        finally {if(dialog?.IsVisible==true)dialog.Close(null);await saveAction;}
    }

    /// <summary>Exercise the ordinary HUD modal, marquee selection, geometry commands and whole-scene history.</summary>
    private async Task VerifyHudGroupLayoutAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent, string name) where T : Control =>
            parent.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 250; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        var a = new HudText { Id = Guid.NewGuid(), Text = "Left", Anchor = HudAnchor.TopLeft,
            OffsetX = 70, OffsetY = 60, Width = 100, Height = 50, FontSize = 16, Color = "#FFDD88" };
        var b = new HudButton { Id = Guid.NewGuid(), Text = "Right", Anchor = HudAnchor.TopRight,
            OffsetX = 200, OffsetY = 150, Width = 130, Height = 42, FontSize = 16, Color = "#FFFFFF",
            Background = "#405A78", Rotation = 12 };
        var c = new HudMeter { Id = Guid.NewGuid(), Text = "Meter: ", Anchor = HudAnchor.Center,
            OffsetX = 35, OffsetY = -110, Width = 100, Height = 45, FontSize = 14, Color = "#FFFFFF",
            Binding = new HudBinding { Source = HudValueSource.Health }, Minimum = 0, Maximum = 100,
            Fill = "#397E6D", Background = "#263142" };
        var independent = a with { Id = Guid.NewGuid(), Text = "Unrelated", Anchor = HudAnchor.BottomLeft,
            OffsetX = 20, OffsetY = 20 };
        var original = HudDocument.Empty with { Texts = [a, independent], Buttons = [b], Meters = [c] };
        // Ready button layouts are ordinary independent HUD elements with collision and capacity checks.
        var menuTemplate=ReadyHudControlsCatalog.Templates().Single(t=>t.NameKey=="HudReadyMainMenu");
        var frameKeys=ReadyHudArtCatalog.Entries().Where(e=>e.IsFrame).Select(e=>e.NameKey).ToHashSet();
        var themes=ReadyHudControlsCatalog.Themes();
        if(themes.Length!=8||themes.Select(t=>t.NameKey).Distinct().Count()!=8||themes.Any(t=>!frameKeys.Contains(t.NameKey)))
            throw new Exception("HUD button themes do not have matching frame artwork.");
        var amberTheme=ReadyHudControlsCatalog.Themes().Single(t=>t.NameKey=="HudArtAmber");
        var menu=ReadyHudControlsCatalog.Create(HudDocument.Empty,menuTemplate,amberTheme,HudAnchor.Center);
        if(menu.Overlap||menu.Added.Length!=4||menu.Added.Distinct().Count()!=4||
            !menu.Candidate.Buttons.Select(v=>v.Id).SequenceEqual(menu.Added)||
            menu.Candidate.Buttons[0].Background!=amberTheme.Primary||menu.Candidate.Buttons[0].Color!=amberTheme.PrimaryText||
            menu.Candidate.Buttons[3].Background!=amberTheme.Danger)
            throw new Exception("Ready HUD menu lost exact independent styled controls.");
        if(!ReadyHudControlsCatalog.Create(menu.Candidate,menuTemplate,amberTheme,HudAnchor.Center).Overlap)
            throw new Exception("Ready HUD menu accepted overlapping buttons.");
        var movedMenu=ReadyHudControlsCatalog.Create(menu.Candidate,menuTemplate,amberTheme,HudAnchor.TopLeft);
        if(movedMenu.Overlap||movedMenu.Candidate.Buttons.Length!=8||
            !movedMenu.Candidate.Buttons.Take(4).SequenceEqual(menu.Candidate.Buttons)||
            movedMenu.Added.Intersect(menu.Added).Any())
            throw new Exception("Ready HUD menu altered existing buttons.");
        var allTemplates=ReadyHudControlsCatalog.Templates();
        var fittingOne=allTemplates.Where(template=>ReadyHudControlsCatalog.Matches(template,"",ReadyHudControlsCatalog.ShelfFilter.All,1,true)).ToArray();
        if(fittingOne.Length!=allTemplates.Count(template=>template.Buttons.Length==1)||fittingOne.Length==0||
            fittingOne.Any(template=>template.Buttons.Length!=1)||
            !allTemplates.Any(template=>ReadyHudControlsCatalog.Matches(template,"HudReadyQuests",ReadyHudControlsCatalog.ShelfFilter.Groups,4,true)&&
                template.NameKey=="HudReadyGameToolsMenu"))
            throw new Exception("Ready HUD shelf quota or actual button-caption matching is incorrect.");
        if(allTemplates.Length!=26||allTemplates.Select(t=>t.NameKey).Distinct().Count()!=26||
            allTemplates.Any(t=>t.Buttons.Length is <1 or >4))
            throw new Exception("HUD ready sets lost unique names or valid button counts.");
        var horizontal=new ReadyHudControlsCatalog.Layout(ReadyHudControlsCatalog.Arrangement.Row,180,48,12,24,18);
        var grid=new ReadyHudControlsCatalog.Layout(ReadyHudControlsCatalog.Arrangement.Grid2,200,50,16,24,19);
        foreach(var hudAnchor in Enum.GetValues<HudAnchor>())
        {
            var row=ReadyHudControlsCatalog.Create(HudDocument.Empty,menuTemplate,amberTheme,hudAnchor,horizontal);
            var matrix=ReadyHudControlsCatalog.Create(HudDocument.Empty,menuTemplate,amberTheme,hudAnchor,grid);
            var rowBoxes=HudLayout.Arrange(row.Candidate,960,540);
            var boxes=HudLayout.Arrange(matrix.Candidate,960,540);
            if(row.Overlap||matrix.Overlap||rowBoxes.Zip(rowBoxes.Skip(1)).Any(pair=>pair.Second.X-pair.First.X!=192||pair.Second.Y!=pair.First.Y)||
                boxes[1].X-boxes[0].X!=216||boxes[2].Y-boxes[0].Y!=66||boxes[2].X!=boxes[0].X||
                matrix.Candidate.Buttons.Any(v=>v.Width!=200||v.Height!=50||v.FontSize!=19))
                throw new Exception("Ready HUD row/grid did not preserve reading order, configured dimensions or exact gaps.");
        }
        foreach(var template in allTemplates)
            if(ReadyHudControlsCatalog.Create(HudDocument.Empty,template,amberTheme,HudAnchor.Center,grid).Overlap)
                throw new Exception("Ready HUD template failed the valid grid: "+template.NameKey);
        try{ReadyHudControlsCatalog.Create(HudDocument.Empty,menuTemplate,amberTheme,HudAnchor.Center,horizontal with{Width=480});
            throw new Exception("Ready HUD accepted a row wider than the reference canvas.");}
        catch(InvalidDataException){}
        var full=HudDocument.Empty with {Buttons=Enumerable.Range(0,HudLayout.MaxButtons).Select(i=>b with{Id=Guid.NewGuid()}).ToArray()};
        try{ReadyHudControlsCatalog.Create(full,menuTemplate,amberTheme,HudAnchor.Center);throw new Exception("Ready HUD accepted a full button catalog.");}
        catch(InvalidDataException){}
        HashSet<Guid> group = [a.Id, b.Id, c.Id];
        static HudText[] Elements(HudDocument doc) => doc.Texts.Concat(doc.Images).Concat(doc.Meters).Concat(doc.Buttons).ToArray();
        // Dimension modes use only the exact leading UUID, preserving anchors, insets and all subtype data.
        var widths = HudGroupLayout.Arrange(original, new HashSet<Guid> { a.Id, b.Id }, HudGroupLayout.Mode.MatchWidth, 960, 540, a.Id);
        if (widths.Buttons.Single() != (b with { Width = a.Width }) ||
            !ReferenceEquals(widths.Meters.Single(), c) || !ReferenceEquals(widths.Texts[1], independent))
            throw new Exception("HUD match lead width changed unrelated geometry");
        var heights = HudGroupLayout.Arrange(original, group, HudGroupLayout.Mode.MatchHeight, 960, 540, b.Id);
        if (heights.Texts[0] != (a with { Height = b.Height }) || heights.Meters.Single() != (c with { Height = b.Height }) ||
            !ReferenceEquals(heights.Buttons.Single(), b))
            throw new Exception("HUD match lead height lost subtype fields or leading identity");
        try
        {
            HudGroupLayout.Arrange(original, group, HudGroupLayout.Mode.MatchSize, 960, 540, independent.Id);
            throw new Exception("HUD accepted lead outside selection");
        }
        catch (InvalidOperationException) { }
        var edge = original with { Texts = [a with { Width = 200 }, independent], Buttons = [b with { Width = 100, OffsetX = 850 }] };
        try
        {
            HudGroupLayout.Arrange(edge, group, HudGroupLayout.Mode.MatchWidth, 960, 540, a.Id);
            throw new Exception("HUD resized a group beyond the existing anchor inset");
        }
        catch (InvalidOperationException) { }
        // Pure geometry: mixed anchors and derived data survive, deterministic equal gaps, no-op and rejection.
        var left = HudGroupLayout.Arrange(original, group, HudGroupLayout.Mode.Left, 960, 540);
        if (HudLayout.Arrange(left, 960, 540).Where(p => group.Contains(p.Element.Id)).Any(p => p.X != 70) ||
            !ReferenceEquals(left, HudGroupLayout.Arrange(left, group, HudGroupLayout.Mode.Left, 960, 540)))
            throw new Exception("HUD left alignment or exact no-op failed");
        var spread = HudGroupLayout.Arrange(original, group, HudGroupLayout.Mode.HorizontalGap, 960, 540);
        var placements = HudLayout.Arrange(spread, 960, 540).Where(p => group.Contains(p.Element.Id)).OrderBy(p => p.X).ToArray();
        if (Math.Abs(placements[1].X - placements[0].X - placements[0].Width -
            (placements[2].X - placements[1].X - placements[1].Width)) > 1e-7)
            throw new Exception("HUD equal gaps differ");
        var overlap = original with { Texts = [a with { Width = 700 }, independent],
            Buttons = [b with { Width = 700, OffsetX = 0 }], Meters = [c with { Width = 700 }] };
        try
        {
            HudGroupLayout.Arrange(overlap, group, HudGroupLayout.Mode.HorizontalGap, 960, 540);
            throw new Exception("HUD accepted negative gaps");
        }
        catch (InvalidOperationException) { }
        try
        {
            HudGroupLayout.Arrange(original, new HashSet<Guid> { a.Id, b.Id }, HudGroupLayout.Mode.HorizontalGap, 960, 540);
            throw new Exception("HUD accepted two-element distribution");
        }
        catch (InvalidOperationException) { }
        // A wide viewport can place opposite anchors beyond the representable logical inset.
        try
        {
            HudGroupLayout.Arrange(original, new HashSet<Guid> { a.Id, b.Id }, HudGroupLayout.Mode.Left, 2500, 540);
            throw new Exception("HUD silently clipped an unrepresentable anchor");
        }
        catch (InvalidOperationException) { }

        var project = await _projectService.CreateAsync(root.FullName, "HUD group layout");
        const string imageAsset = "Assets/Sprites/group-translation-icon.png";
        var imagePath = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, imageAsset);
        Directory.CreateDirectory(Path.GetDirectoryName(imagePath)!);
        File.WriteAllBytes(imagePath, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAYAAABytg0kAAAAFUlEQVR4nGP8////fwYGBgYmBigAAD34BADaOyqcAAAAAElFTkSuQmCC"));
        var image = new HudImage { Id = Guid.NewGuid(), Text = "Icon", Anchor = HudAnchor.BottomRight,
            OffsetX = 50, OffsetY = 20, Width = 60, Height = 35, FontSize = 14, Color = "#FFFFFF",
            AssetPath = imageAsset, Rotation = 12 };
        original = original with { Images = [image] };
        var scene = SceneHud.Write(await _projectService.LoadMainSceneAsync(project), original);
        await _projectService.SaveSceneAsync(project, scene);
        await ShowProjectAsync(project);
        var baseline = _currentScene!;
        byte[] source = File.ReadAllBytes(baseline.SceneFilePath);
        ResetHistory();
        var action = ShowHudEditorAsync();
        HudEditorWindow? dialog = null;
        try
        {
            await Until(() => (dialog = OwnedWindows.OfType<HudEditorWindow>().FirstOrDefault(w => w.IsVisible)) is not null,
                "HUD group editor did not open");
            var editor = dialog!;
            var layer = editor.GetVisualDescendants().OfType<HudManipulationLayer>().Single();
            var preview = editor.GetVisualDescendants().OfType<HudPreviewCanvas>().Single();
            await Until(() => layer.Bounds.Width > 200 && layer.Bounds.Height > 150 && preview.Children.Count == 5,
                "HUD preview did not lay out");
            var modes = Find<ComboBox>(editor, "HudGroupLayoutMode");
            var apply = Find<Button>(editor, "HudGroupLayoutApply");
            var undo = Find<Button>(editor, "HudGroupLayoutUndo");
            var contextualCommands=Find<WrapPanel>(editor,"HudStudioGroupCommands");
            if(apply.IsEnabled||undo.IsEnabled||contextualCommands.Opacity!=0||contextualCommands.IsHitTestVisible)
                throw new Exception("HUD group command active or visible without a group");

            // The format selector changes actual preview and handle geometry, never HUD data or selection.
            var aspect=Find<ComboBox>(editor,"HudPreviewAspect");
            var outline=Find<Border>(editor,"HudPreviewAspectOutline");
            var autoBounds=layer.Bounds.Size;
            var leadBefore=layer.Selected?.Invoke();
            bool ExactGeometry()
            {
                var layout=HudLayout.Arrange(original,layer.Bounds.Width,layer.Bounds.Height);
                return preview.Bounds.Size==layer.Bounds.Size&&layout.All(place=>
                    preview.Children.OfType<Control>().SingleOrDefault(control=>Equals(control.Tag,place.Element.Id)) is {} control&&
                    Math.Abs(Canvas.GetLeft(control)-place.X)<1e-6&&Math.Abs(Canvas.GetTop(control)-place.Y)<1e-6&&
                    Math.Abs(control.Width-place.Width)<1e-6&&Math.Abs(control.Height-place.Height)<1e-6);
            }
            async Task CheckAspect(int index,double ratio,string screenshot)
            {
                aspect.SelectedIndex=index;
                await Until(()=>outline.IsEffectivelyVisible&&!outline.IsHitTestVisible&&layer.Bounds.Height>1&&Math.Abs(layer.Bounds.Width-layer.Bounds.Height*ratio)<3&&ExactGeometry(),
                    "HUD actual preview did not match selected format and authored anchors.");
                if(layer.Selected?.Invoke()!=leadBefore||layer.LayoutSelection().Count!=0||
                    !ReferenceEquals(baseline,_currentScene)||UndoMenu.IsEnabled||HasChanges||!File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(source))
                    throw new Exception("HUD aspect changed authored scene, history, file or selection.");
                await Task.Delay(100);CaptureTestWindow(editor,screenshot);
            }
            await CheckAspect(4,9d/16,"hud-preview-portrait");
            await CheckAspect(3,21d/9,"hud-preview-wide");
            aspect.SelectedIndex=0;
            await Until(()=>!outline.IsVisible&&Math.Abs(layer.Bounds.Width-autoBounds.Width)<2&&Math.Abs(layer.Bounds.Height-autoBounds.Height)<2&&ExactGeometry(),
                "HUD Auto did not restore the original actual preview bounds.");

            var current = HudLayout.Arrange(original, layer.Bounds.Width, layer.Bounds.Height);
            var targets = current.Where(p => group.Contains(p.Element.Id)).ToArray();
            Point Center(HudPlacement p) => new(p.X + p.Width/2, p.Y + p.Height/2);
            var centers = targets.Select(Center).ToArray();
            var start = new Point(Math.Max(0, centers.Min(p => p.X) - 5), Math.Max(0, centers.Min(p => p.Y) - 5));
            var end = new Point(Math.Min(layer.Bounds.Width, centers.Max(p => p.X) + 5), Math.Min(layer.Bounds.Height, centers.Max(p => p.Y) + 5));
            var pointer = new Pointer(83, PointerType.Mouse, true);
            Point At(Point point) => layer.TranslatePoint(point, editor) ?? throw new Exception("HUD marquee position");
            layer.RaiseEvent(new PointerPressedEventArgs(layer, pointer, editor, At(start), 1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.Alt, 1));
            var quick=Find<StackPanel>(editor,"HudStudioAspectQuick").Children.OfType<ToggleButton>().ToArray();
            if(aspect.IsEnabled||quick.Any(b=>b.IsEnabled))throw new Exception("HUD aspect selectors remained available during an active gesture.");
            quick[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(aspect.SelectedIndex!=0||quick[0].IsChecked!=true)throw new Exception("Direct HUD aspect changed captured gesture geometry.");
            aspect.SelectedIndex=1;
            if(aspect.SelectedIndex!=0)throw new Exception("HUD aspect selection changed captured gesture geometry.");
            layer.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, layer, pointer, editor, At(end), 2,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other), KeyModifiers.Alt));
            layer.RaiseEvent(new PointerReleasedEventArgs(layer, pointer, editor, At(end), 3,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.Alt, MouseButton.Left));
            await Until(()=>layer.LayoutSelection().SetEquals(group)&&apply.IsEnabled&&aspect.IsEnabled&&
                contextualCommands.Opacity==1&&contextualCommands.IsHitTestVisible,"HUD real marquee did not reveal the exact group commands");
            if(Math.Abs(layer.Bounds.Width-autoBounds.Width)>2||Math.Abs(layer.Bounds.Height-autoBounds.Height)>2)
                throw new Exception("Revealing HUD group actions shifted the actual preview geometry.");
            // The new group launch state is explicit, undoable and visible only in the launch preview.
            modes.SelectedIndex=11;
            Click(apply);
            var initialPreview=Find<CheckBox>(editor,"HudInitialPreview");
            initialPreview.IsChecked=true;
            await Until(()=>group.All(id=>preview.Children.OfType<Control>().Any(c=>Equals(c.Tag,id)&&!c.IsVisible))&&
                preview.Children.OfType<Control>().Any(c=>Equals(c.Tag,independent.Id)&&c.IsVisible),"HUD launch preview ignored group defaults");
            initialPreview.IsChecked=false;
            await Until(()=>layer.IsVisible&&layer.Bounds.Width>200&&preview.Children.OfType<Control>().All(c=>c.IsVisible),
                "HUD launch preview did not restore passive authoring");
            if(!undo.IsEnabled)throw new Exception("HUD initial group edit was not undoable");
            Click(undo);
            initialPreview.IsChecked=true;
            await Until(()=>preview.Children.OfType<Control>().All(c=>c.IsVisible),"HUD initial group Undo left hidden controls");
            initialPreview.IsChecked=false;
            await Until(()=>layer.IsVisible&&layer.Bounds.Width>200&&layer.LayoutSelection().SetEquals(group),"HUD initial preview changed selection");
            modes.SelectedIndex = 0;
            Click(apply);
            Control FindElement(Guid id) => preview.Children.OfType<Control>().Single(x => x.Tag is Guid tag && tag == id);
            await Until(() => undo.IsEnabled && group.All(id => Math.Abs(Canvas.GetLeft(FindElement(id)) -
                Canvas.GetLeft(FindElement(a.Id))) < 1e-6), "HUD preview did not align mixed anchors");
            CaptureTestWindow(editor, "hud-group-alignment");
            // A repeated no-op must not consume the local undo snapshot.
            Click(apply);
            if (!undo.IsEnabled) throw new Exception("HUD no-op lost layout undo");
            Click(undo);
            await Until(() => !undo.IsEnabled && current.All(p => Math.Abs(Canvas.GetLeft(FindElement(p.Element.Id)) - p.X) < 1e-6),
                "HUD local undo failed to restore exact layout");
            modes.SelectedIndex = 3;
            Click(apply);
            await Until(() => undo.IsEnabled && group.All(id => Math.Abs(Canvas.GetTop(FindElement(id)) -
                Canvas.GetTop(FindElement(a.Id))) < 1e-6), "HUD vertical alignment did not fit current mixed anchors");
            await Task.Delay(100);
            if (group.Any(id => Math.Abs(Canvas.GetTop(FindElement(id)) - Canvas.GetTop(FindElement(a.Id))) >= 1e-6))
                throw new Exception("HUD status resized preview and broke vertical alignment");
            Click(undo);
            await Until(() => !undo.IsEnabled && current.All(p => Math.Abs(Canvas.GetTop(FindElement(p.Element.Id)) - p.Y) < 1e-6),
                "HUD local undo failed to restore vertical layout");
            // Match both dimensions of the amber-handle lead, not another same-size target.
            modes.SelectedIndex = 10;
            if (!apply.IsEnabled || modes.SelectedItem?.ToString() != EditorLocalization.Get("HudGroupModeMatchSize"))
                throw new Exception("HUD group size command not accessible");
            Click(apply);
            await Until(() => undo.IsEnabled && group.All(id => Math.Abs(FindElement(id).Width - FindElement(a.Id).Width) < 1e-6 &&
                Math.Abs(FindElement(id).Height - FindElement(a.Id).Height) < 1e-6), "HUD preview did not match lead size");
            await Task.Delay(150);
            CaptureTestWindow(editor, "hud-group-match-size");
            Click(apply);
            if (!undo.IsEnabled) throw new Exception("HUD size no-op lost undo");
            Click(undo);
            await Until(() => !undo.IsEnabled && current.All(p => Math.Abs(FindElement(p.Element.Id).Width - p.Width) < 1e-6 &&
                Math.Abs(FindElement(p.Element.Id).Height - p.Height) < 1e-6 &&
                Math.Abs(Canvas.GetLeft(FindElement(p.Element.Id)) - p.X) < 1e-6 &&
                Math.Abs(Canvas.GetTop(FindElement(p.Element.Id)) - p.Y) < 1e-6), "HUD size undo did not restore exact geometry");
            modes.SelectedIndex = 6;
            Click(apply);
            await Until(() => undo.IsEnabled, "HUD equal gaps did not apply");
            var positions = group.Select(id => FindElement(id)).OrderBy(Canvas.GetLeft).ToArray();
            if (Math.Abs(Canvas.GetLeft(positions[1]) - Canvas.GetLeft(positions[0]) - positions[0].Width -
                (Canvas.GetLeft(positions[2]) - Canvas.GetLeft(positions[1]) - positions[1].Width)) > 1e-6)
                throw new Exception("HUD preview equal gaps differ");
            CaptureTestWindow(editor, "hud-group-distribution");
            // A real icon drag selects the image from the existing group, moves only its offsets
            // and keeps the cache-owned image until the modal Save.
            // Select the icon explicitly before dragging. Selecting a different property form
            // may clear the old group status and lay out the preview; measure the settled drag,
            // not the preceding selection/Apply transaction or another element's handles.
            var iconList = editor.GetVisualDescendants().OfType<ListBox>()
                .Single(list => list.Items.Cast<object>().Any(item => item.ToString()?.Contains(image.Text, StringComparison.Ordinal) == true));
            iconList.SelectedIndex = iconList.Items.Cast<object>().ToList().FindIndex(item =>
                item.ToString()?.Contains(image.Text, StringComparison.Ordinal) == true);
            await Until(() => layer.LayoutSelection().Count == 0 && FindElement(image.Id) is Image { Source: not null },
                "HUD real icon selection did not settle");
            Point IconCenter(Control control) => new(Canvas.GetLeft(control) + control.Width / 2, Canvas.GetTop(control) + control.Height / 2);
            var selectedCenter = IconCenter(FindElement(image.Id));
            layer.RaiseEvent(new PointerPressedEventArgs(layer, pointer, editor, At(selectedCenter), 4,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
            layer.RaiseEvent(new PointerReleasedEventArgs(layer, pointer, editor, At(selectedCenter), 5,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
            await Task.Delay(100);
            editor.UpdateLayout();
            var beforeDrag=layer.Document!();
            var iconStart = IconCenter(FindElement(image.Id));
            var iconEnd = iconStart + new Vector(-9, -6);
            layer.RaiseEvent(new PointerPressedEventArgs(layer, pointer, editor, At(iconStart), 6,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None, 1));
            if (pointer.Captured != layer) throw new Exception("HUD icon drag did not capture pointer");
            var icon = (Image)FindElement(image.Id);
            var iconSource = icon.Source ?? throw new Exception("HUD group icon source");
            layer.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, layer, pointer, editor, At(iconEnd), 7,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other), KeyModifiers.None));
            layer.RaiseEvent(new PointerReleasedEventArgs(layer, pointer, editor, At(iconEnd), 8,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
            var actualIcon = (Image)FindElement(image.Id);
            var actualCenter = IconCenter(actualIcon);
            // This stable, offset-only gesture is eligible. A fractional preview scale
            // must not round-trip the authored size and force a needless redraw.
            if (!ReferenceEquals(actualIcon, icon) || !ReferenceEquals(actualIcon.Source, iconSource) ||
                Math.Abs(actualCenter.X - iconEnd.X) > 1e-6 || Math.Abs(actualCenter.Y - iconEnd.Y) > 1e-6)
                throw new Exception($"HUD real icon drag lost control/source/geometry: control={ReferenceEquals(actualIcon, icon)} source={ReferenceEquals(actualIcon.Source, iconSource)} position={actualCenter} expected={iconEnd}");
            var afterDrag=layer.Document!();var redo=Find<Button>(editor,"HudGroupLayoutRedo");
            if(!undo.IsEnabled)throw new Exception("HUD mouse drag did not create an exact undo.");
            Click(undo);
            await Until(()=>ReferenceEquals(layer.Document!(),beforeDrag)&&redo.IsEnabled&&layer.Selected?.Invoke()==image.Id,
                "HUD mouse drag undo lost exact snapshot or selected element.");
            Click(redo);
            await Until(()=>ReferenceEquals(layer.Document!(),afterDrag)&&undo.IsEnabled&&layer.Selected?.Invoke()==image.Id,
                "HUD mouse drag redo lost exact snapshot or selected element.");
            if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || HasChanges ||
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(source))
                throw new Exception("HUD draft wrote or committed before Save");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(x => x.Content?.ToString() == EditorLocalization.Get("SaveNow")));
            await Until(() => !editor.IsVisible && action.IsCompleted, "HUD group Save did not finish");
            await action;
            var saved = _currentScene!;
            var result = SceneHud.Read(saved);
            foreach (var old in Elements(original))
            {
                var actual = Elements(result).Single(x => x.Id == old.Id);
                if (group.Contains(old.Id) || old.Id == image.Id ? actual with { OffsetX = old.OffsetX, OffsetY = old.OffsetY } != old : actual != old)
                    throw new Exception("HUD group layout changed non-position data or unrelated element");
            }
            if (result.Images.Single().OffsetX == image.OffsetX || result.Images.Single().OffsetY == image.OffsetY)
                throw new Exception("HUD image drag was not authored by modal Save");
            if (!UndoMenu.IsEnabled || !HasChanges || !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(source))
                throw new Exception("HUD save was not a single unsaved scene history action");
            MoveHistory(false);
            if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || HasChanges)
                throw new Exception("HUD scene undo was not atomic");
            MoveHistory(true);
            if (!ReferenceEquals(saved, _currentScene)) throw new Exception("HUD scene redo changed snapshot");
            MoveHistory(false);
        }
        finally
        {
            if (dialog?.IsVisible == true) dialog.Close(null);
            await action;
        }
    }
}
