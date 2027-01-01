using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using SkiaSharp;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Actual group inspector review, fitted/manual boxes, protected and existing components, exact history.</summary>
    private async Task VerifyGroupColliderAsync(DirectoryInfo root,bool includeRelated=true)
    {
        if(includeRelated)
        {
            await VerifyGroupColliderCopyAsync(root);
            await VerifyGroupEffectCopyAsync(root);
        }
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent, string name) where T : Control =>
            parent.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 250; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }

        var project = await _projectService.CreateAsync(root.FullName, "Group collider creation");
        var scene = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string asset = "Assets/Sprites/group-collider.png", alternate = "Assets/Sprites/group-collider-alt.png";
        void Image(string path, SKColor color)
        {
            using var bitmap = new SKBitmap(32, 16);
            bitmap.Erase(color);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(directory, path), data.ToArray());
        }
        Image(asset, SKColors.Blue); Image(alternate, SKColors.Green);
        var pose = new ForgeTransform2D(18, -25, 30, 2, 0.75);
        ForgeSceneEntity Make(string name) => ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name }, pose);
        ForgeSceneEntity Sprite(string name) => ForgeSceneSprite2D.Write(Make(name), asset);
        var whole = Sprite("Whole");
        var crop = SceneSpriteRegion.Write(Sprite("Atlas"), new TileSourceRect(8, 4, 8, 8));
        var plain = Make("Plain");
        var animated = new SceneSpriteAnimation([asset, alternate], 8, true).Write(Sprite("Animated"));
        var oldTrigger = new SceneBox2D(30,14,OffsetX:5,OffsetY:-2,Layer:2,CollidesWith:7,IsTrigger:true,TriggerAction:6);
        var existing = SceneBox2D.Write(Sprite("Existing trigger"), oldTrigger);
        var dynamicBox=new SceneBox2D(10,11,OffsetX:-3,Layer:3,CollidesWith:9,Dynamic:true,Friction:.7,
            LinearDamping:.2,InitialVelocityX:4,InitialAngularVelocity:1);
        // Collider remains between sprite and crop components, exercising exact slot retention.
        var dynamic=SceneSpriteRegion.Write(SceneBox2D.Write(Sprite("Existing dynamic"),dynamicBox),new TileSourceRect(8,4,8,8));
        var masked=SceneBox2D.Write(Sprite("Masked"),new SceneBox2D(31,18,"1"+new string('0',1023)));
        var hidden = Sprite("Hidden"); var locked = Sprite("Locked"); var unrelated = Sprite("Unrelated");
        string prefab = await _projectService.CreatePrefabAsync(project, "Collider linked", Sprite("Linked"));
        var linked = await _projectService.InstantiateLinkedPrefabAsync(project, prefab);
        await _projectService.SaveSceneAsync(project, scene with { Entities = [whole, crop, plain, animated, existing, dynamic, hidden, locked, unrelated, linked, masked] });
        await ShowProjectAsync(project);
        var before = _currentScene!;
        _hiddenObjects.Add(hidden.Id); _fixedObjects.Add(locked.Id);
        byte[] imageBytes = File.ReadAllBytes(Path.Combine(directory, asset));
        byte[] sceneBytes = File.ReadAllBytes(before.SceneFilePath);
        byte[] manifestBytes = File.ReadAllBytes(project.ProjectFilePath);
        void Unchanged()
        {
            if (!ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled || HasChanges)
                throw new Exception("Unconfirmed group collider creation changed authoring history.");
        }
        void NoWrites()
        {
            if (!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(sceneBytes) ||
                !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifestBytes) ||
                !File.ReadAllBytes(Path.Combine(directory, asset)).SequenceEqual(imageBytes))
                throw new Exception("Group collider creation wrote files.");
        }
        async Task<GroupColliderWindow> Open()
        {
            Click(GroupColliderButton);
            await Until(() => OwnedWindows.OfType<GroupColliderWindow>().Any(w => w.IsVisible), "Group collider window did not open.");
            return OwnedWindows.OfType<GroupColliderWindow>().Single(w => w.IsVisible);
        }
        async Task Review(GroupColliderWindow dialog, bool enabled, string expected)
        {
            var review = Find<Button>(dialog, "GroupColliderReview");
            await Until(() => review.IsEnabled, "Group collider review unavailable.");
            Click(review);
            await Until(() => review.IsEnabled && Find<Button>(dialog, "GroupColliderApply").IsEnabled == enabled &&
                Find<SelectableTextBlock>(dialog, "GroupColliderReport").Text!.Contains(expected), "Collider review did not show expected result.");
        }
        string Report(GroupColliderWindow dialog) => Find<SelectableTextBlock>(dialog, "GroupColliderReport").Text!;
        async Task Finish(GroupColliderWindow dialog, string button)
        {
            Click(Find<Button>(dialog, button));
            await Until(() => !dialog.IsVisible && !_confirming && IsEnabled, "Group collider dialog did not close.");
        }
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(e => e.Id == id);
        SceneBox2D? Box(Guid id) => SceneBox2D.Read(Entity(id));
        try
        {
            // Ready motion profiles use the real inspector draft, retain geometry/filtering and use ordinary history.
            RefreshHierarchy(dynamic.Id);
            var prior=Box(dynamic.Id)!.Value;
            async Task<BodyMotionPresetWindow> OpenProfile()
            {
                Click(ReadyBodyProfileButton);
                await Until(()=>OwnedWindows.OfType<BodyMotionPresetWindow>().Any(w=>w.IsVisible),"Body profile window did not open.");
                return OwnedWindows.OfType<BodyMotionPresetWindow>().Single(w=>w.IsVisible);
            }
            var profile=await OpenProfile();
            var profileList=Find<ListBox>(profile,"BodyProfileList");
            if(profileList.Items.Count!=BodyMotionPresets.All.Count||!profileList.Items.OfType<BodyMotionPresets.Entry>().ToHashSet().SetEquals(BodyMotionPresets.All))throw new Exception("Ready body profile catalog is incomplete.");
            var choice=BodyMotionPresets.All.Single(e=>e.Id=="topdown-player");
            profileList.SelectedItem=choice;
            await Until(()=>Find<TextBlock>(profile,"BodyProfileDetails").Text?.Contains(choice.Description)==true,"Body profile details did not update.");
            Click(Find<Button>(profile,"BodyProfileCancel"));
            await Until(()=>!profile.IsVisible&&IsEnabled,"Body profile cancel did not close.");
            if(BodyGravityInput.Text!="1"||BodyLockInput.IsChecked==true)throw new Exception("Cancel changed body draft.");
            Unchanged();
            profile=await OpenProfile();Find<ListBox>(profile,"BodyProfileList").SelectedItem=choice;
            Click(Find<Button>(profile,"BodyProfileChoose"));
            await Until(()=>!profile.IsVisible&&BodyGravityInput.Text=="0"&&BodyLockInput.IsChecked==true,"Body profile did not fill draft.");
            Unchanged();NoWrites();
            Click(ColliderApply);
            await Until(()=>!ReferenceEquals(before,_currentScene),"Body profile ordinary apply did not commit.");
            var expected=prior with { Density=choice.Density,Friction=choice.Friction,Bounce=choice.Bounce,Gravity=choice.Gravity,
                LinearDamping=choice.LinearDamping,AngularDamping=choice.AngularDamping,FixedRotation=choice.FixedRotation,
                Platformer=choice.Platformer,JumpSpeed=choice.JumpSpeed,InitialVelocityX=0,InitialVelocityY=0,InitialAngularVelocity=0 };
            if(Box(dynamic.Id)!=expected)throw new Exception("Ready body profile altered geometry or lost settings.");
            MoveHistory(false);Unchanged();NoWrites();

            RefreshHierarchy(selectionIds: [whole.Id, locked.Id]);
            if (GroupColliderButton.IsEnabled || GroupColliderMenu.IsEnabled)
                throw new Exception("Group collider action ignored locked selection.");
            RefreshHierarchy(selectionIds: [whole.Id, hidden.Id, linked.Id]);
            var dialog = await Open();
            await Review(dialog, false, EditorLocalization.Get("GroupColliderProtected"));
            if (!Report(dialog).Contains(EditorLocalization.Get("GroupColliderLinked")))
                throw new Exception("Hidden/linked group blocker not explained.");
            await Finish(dialog, "GroupColliderCancel"); Unchanged(); NoWrites();

            RefreshHierarchy(selectionIds: [whole.Id, crop.Id, plain.Id, animated.Id, existing.Id, dynamic.Id]);
            dialog = await Open();
            await Review(dialog, false, EditorLocalization.Get("GroupColliderSpriteMissing"));
            if (!Report(dialog).Contains(EditorLocalization.Get("GroupColliderAnimated")) ||
                !Report(dialog).Contains(EditorLocalization.Get("GroupColliderExisting")))
                throw new Exception("Inappropriate auto-fit/existing shape was not explained.");
            Find<ComboBox>(dialog, "GroupColliderMode").SelectedIndex = 1;
            Find<TextBox>(dialog, "GroupColliderWidth").Text = "48,5";
            Find<TextBox>(dialog, "GroupColliderHeight").Text = "23";
            Find<ComboBox>(dialog, "GroupColliderLayer").SelectedIndex = 2;
            await Review(dialog, true, EditorLocalization.Format("GroupColliderReviewCounts", 4, 2, 0));
            Find<TextBox>(dialog, "GroupColliderHeight").Text = "24";
            Click(Find<Button>(dialog, "GroupColliderApply"));
            if (!dialog.IsVisible) throw new Exception("Changed manual size confirmed stale review.");
            await Finish(dialog, "GroupColliderCancel"); Unchanged(); NoWrites();

            RefreshHierarchy(selectionIds: [whole.Id, crop.Id, existing.Id, dynamic.Id]);
            var selection = SelectedIds();
            dialog = await Open(); Find<ComboBox>(dialog, "GroupColliderLayer").SelectedIndex = 3;
            await Review(dialog, true, EditorLocalization.Format("GroupColliderReviewCounts", 2, 2, 0));
            string report = Report(dialog);
            if (!report.Contains(whole.Id.ToString("D")) || !report.Contains(crop.Id.ToString("D")) ||
                !report.Contains(EditorLocalization.Format("GroupColliderDimensions", 128, 64, 4)) ||
                !report.Contains(EditorLocalization.Format("GroupColliderDimensions", 64, 64, 4)))
                throw new Exception("Fit did not use each exact source/atlas dimension.");
            await Task.Delay(100); CaptureTestWindow(dialog, "group-collider-fit-review");
            Image(asset, SKColors.Yellow);
            await Finish(dialog, "GroupColliderApply");
            if (StatusText.Text?.Contains(EditorLocalization.Get("GroupColliderChanged")) != true)
                throw new Exception("External sprite byte change did not invalidate fitted collider.");
            Unchanged(); File.WriteAllBytes(Path.Combine(directory, asset), imageBytes); NoWrites();

            dialog = await Open(); Find<ComboBox>(dialog, "GroupColliderLayer").SelectedIndex = 3;
            await Review(dialog, true, EditorLocalization.Format("GroupColliderReviewCounts", 2, 2, 0));
            await Finish(dialog, "GroupColliderApply");
            var fitted = _currentScene!;
            if (Box(whole.Id) != new SceneBox2D(128, 64, Layer: 4) || Box(crop.Id) != new SceneBox2D(64, 64, Layer: 4) ||
                !ReferenceEquals(Entity(existing.Id), before.Entities.Single(e => e.Id == existing.Id)) ||
                !ReferenceEquals(Entity(dynamic.Id), before.Entities.Single(e => e.Id == dynamic.Id)) ||
                !ReferenceEquals(Entity(unrelated.Id), before.Entities.Single(e => e.Id == unrelated.Id)) ||
                !Entity(crop.Id).Components.Where(c => c.TypeId != SceneBox2D.TypeId)
                    .SequenceEqual(before.Entities.Single(e => e.Id == crop.Id).Components) ||
                !SelectedIds().SequenceEqual(selection) || !HasChanges || !UndoMenu.IsEnabled || !GroupColliderButton.IsVisible)
                throw new Exception("Fit changed non-target fields/objects or failed to expose completed group for refitting.");
            NoWrites(); MoveHistory(false); Unchanged(); MoveHistory(true);
            if (!ReferenceEquals(fitted, _currentScene)) throw new Exception("Fitted collider redo changed snapshot.");
            MoveHistory(false);

            // A group of existing rectangles opens directly in individual refit mode. Masked shapes are never replaced.
            RefreshHierarchy(selectionIds:[existing.Id,masked.Id]);
            dialog=await Open();
            if(Find<ComboBox>(dialog,"GroupColliderScope").SelectedIndex!=(int)GroupColliderScope.Existing||
                Find<ComboBox>(dialog,"GroupColliderMode").IsEnabled||Find<ComboBox>(dialog,"GroupColliderLayer").IsEnabled)
                throw new Exception("Existing-only group did not open with safe default refit scope.");
            await Review(dialog,false,EditorLocalization.Get("GroupColliderRefitMask"));
            await Finish(dialog,"GroupColliderCancel");Unchanged();NoWrites();

            RefreshHierarchy(selectionIds:[existing.Id,dynamic.Id,whole.Id]);
            dialog=await Open();
            var scope=Find<ComboBox>(dialog,"GroupColliderScope");
            scope.SelectedIndex=(int)GroupColliderScope.Existing;
            await Review(dialog,true,EditorLocalization.Format("GroupColliderRefitCounts",0,2,1,0));
            if(!Report(dialog).Contains(EditorLocalization.Get("GroupColliderRefitSkipped"))||
                !Report(dialog).Contains(EditorLocalization.Format("GroupColliderRefitGeometry",30,14,5,-2,128,64,2,7)))
                throw new Exception("The refit review did not describe exact old geometry and unchanged filter.");
            scope.SelectedIndex=(int)GroupColliderScope.Both;
            Click(Find<Button>(dialog,"GroupColliderApply"));
            if(!dialog.IsVisible)throw new Exception("Changed scope accepted an old review.");
            await Review(dialog,true,EditorLocalization.Format("GroupColliderRefitCounts",1,2,0,0));
            var rows=Find<ListBox>(dialog,"GroupColliderRows");
            rows.SelectedItem=rows.Items.OfType<GroupColliderRow>().Single(r=>r.Id==existing.Id);
            await Until(()=>rows.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.Text?.Contains(existing.Id.ToString("D"))==true),
                "Refit review row did not render.");
            await Task.Delay(150);CaptureTestWindow(dialog,"studio-group-dashboard-group-collider-refit-review");
            Image(asset,SKColors.Yellow);
            await Finish(dialog,"GroupColliderApply");
            if(StatusText.Text?.Contains(EditorLocalization.Get("GroupColliderChanged"))!=true)
                throw new Exception("Changed source bytes did not invalidate an existing refit.");
            Unchanged();File.WriteAllBytes(Path.Combine(directory,asset),imageBytes);NoWrites();

            dialog=await Open();Find<ComboBox>(dialog,"GroupColliderScope").SelectedIndex=(int)GroupColliderScope.Both;
            Find<ComboBox>(dialog,"GroupColliderLayer").SelectedIndex=5;
            await Review(dialog,true,EditorLocalization.Format("GroupColliderRefitCounts",1,2,0,0));
            await Finish(dialog,"GroupColliderApply");
            var refitted=_currentScene!;
            var oldDynamic=before.Entities.Single(e=>e.Id==dynamic.Id);
            var newDynamic=Entity(dynamic.Id);
            var oldCollider=oldDynamic.Components.Single(c=>c.TypeId==SceneBox2D.TypeId);
            var newCollider=newDynamic.Components.Single(c=>c.TypeId==SceneBox2D.TypeId);
            if(Box(existing.Id)!=(oldTrigger with{Width=128,Height=64,OffsetX=0,OffsetY=0})||
                Box(dynamic.Id)!=(dynamicBox with{Width=64,Height=64,OffsetX=0,OffsetY=0})||
                Box(whole.Id)!=new SceneBox2D(128,64,Layer:6)||
                oldCollider.SchemaVersion!=newCollider.SchemaVersion||
                !newDynamic.Components.Select(c=>c.TypeId).SequenceEqual(oldDynamic.Components.Select(c=>c.TypeId))||
                !newDynamic.Components.Where(c=>c.TypeId!=SceneBox2D.TypeId).SequenceEqual(oldDynamic.Components.Where(c=>c.TypeId!=SceneBox2D.TypeId))||
                !ReferenceEquals(Entity(masked.Id),before.Entities.Single(e=>e.Id==masked.Id))||!UndoMenu.IsEnabled)
                throw new Exception("Refit did not preserve existing collider schema, other properties/slots or unrelated objects.");
            NoWrites();MoveHistory(false);Unchanged();MoveHistory(true);
            if(!ReferenceEquals(refitted,_currentScene))throw new Exception("Refit redo changed snapshot.");
            MoveHistory(false);

            EditorLocalization.Apply("en");
            RefreshHierarchy(selectionIds: [plain.Id, animated.Id, existing.Id]);
            dialog = await Open();
            Find<ComboBox>(dialog, "GroupColliderMode").SelectedIndex = 1;
            Find<TextBox>(dialog, "GroupColliderWidth").Text = "31.5";
            Find<TextBox>(dialog, "GroupColliderHeight").Text = "22.25";
            Find<ComboBox>(dialog, "GroupColliderLayer").SelectedIndex = 4;
            await Review(dialog, true, EditorLocalization.Format("GroupColliderDimensions", 31.5, 22.25, 5));
            // Reproduce a delayed TextChanged for the unchanged raw manual dimensions.
            Find<TextBox>(dialog, "GroupColliderHeight").RaiseEvent(new TextChangedEventArgs(TextBox.TextChangedEvent));
            await Task.Delay(100);
            if (!Find<Button>(dialog, "GroupColliderApply").IsEnabled ||
                !Report(dialog).Contains(EditorLocalization.Format("GroupColliderDimensions", 31.5, 22.25, 5)))
                throw new Exception("Unchanged delayed input notification cleared the valid manual review.");
            CaptureTestWindow(dialog, "group-collider-manual-review-en");
            await Finish(dialog, "GroupColliderApply");
            var manual = _currentScene!;
            if (Box(plain.Id) != new SceneBox2D(31.5, 22.25, Layer: 5) ||
                Box(animated.Id) != new SceneBox2D(31.5, 22.25, Layer: 5) ||
                !Entity(animated.Id).Components.Where(c => c.TypeId != SceneBox2D.TypeId)
                    .SequenceEqual(before.Entities.Single(e => e.Id == animated.Id).Components) ||
                Box(existing.Id) != oldTrigger || Box(whole.Id) is not null || !UndoMenu.IsEnabled || !HasChanges)
                throw new Exception("Manual collider creation changed animation, existing trigger or unrelated object.");
            NoWrites(); MoveHistory(false); Unchanged(); MoveHistory(true);
            if (!ReferenceEquals(manual, _currentScene)) throw new Exception("Manual collider redo changed snapshot.");
            MoveHistory(false);
            // Real group-zone entry, same static/atlas sources, exact existing filter and offset preservation.
            var oldZone=new SceneTriggerZone2D(12,14,OffsetX:-5,OffsetY:7,Layer:3,CollidesWith:9);
            RememberScene();_currentScene=before with{Entities=before.Entities.Select(e=>e.Id==dynamic.Id?SceneTriggerZone2D.Write(e,oldZone):e).ToArray()};
            var zoneBefore=_currentScene!;
            async Task<GroupTriggerZoneWindow> OpenZone(Guid[] ids)
            {
                RefreshHierarchy(selectionIds:ids);GroupPhysicsExpander.IsExpanded=true;
                Click(GroupZoneButton);
                await Until(()=>OwnedWindows.OfType<GroupTriggerZoneWindow>().Any(w=>w.IsVisible),"Group zone window did not open.");
                return OwnedWindows.OfType<GroupTriggerZoneWindow>().Single(w=>w.IsVisible);
            }
            async Task ReviewZone(GroupTriggerZoneWindow modal,int count)
            {
                Click(Find<Button>(modal,"GroupZoneReview"));
                await Until(()=>Find<ListBox>(modal,"GroupZoneRows").Items.Count==count&&Find<Button>(modal,"GroupZoneReview").IsEnabled,"Group zone review not ready.");
            }
            var zoneModal=await OpenZone([whole.Id,dynamic.Id,existing.Id]);
            try
            {
                Find<ComboBox>(zoneModal,"GroupZoneScope").SelectedIndex=(int)GroupColliderScope.Both;
                await ReviewZone(zoneModal,3);
                if(Find<Button>(zoneModal,"GroupZoneApply").IsEnabled||Find<ListBox>(zoneModal,"GroupZoneRows").Items.OfType<GroupTriggerZoneRow>().Single(r=>r.Id==existing.Id).Blocked!="TriggerZoneConflict")
                    throw new Exception("Group zone accepted legacy sensor or partial write.");
                Click(Find<Button>(zoneModal,"GroupZoneCancel"));await Until(()=>!zoneModal.IsVisible&&!_confirming,"Blocked group zone did not close.");
            }
            finally{if(zoneModal.IsVisible)zoneModal.Close();}
            if(!ReferenceEquals(zoneBefore,_currentScene))throw new Exception("Blocked group zone changed scene draft.");
            zoneModal=await OpenZone([whole.Id,dynamic.Id]);
            try
            {
                Find<ComboBox>(zoneModal,"GroupZoneScope").SelectedIndex=(int)GroupColliderScope.Both;
                Find<ComboBox>(zoneModal,"GroupZoneLayer").SelectedIndex=4;
                Find<TextBox>(zoneModal,"GroupZoneOffsetX").Text="4";Find<TextBox>(zoneModal,"GroupZoneOffsetY").Text="-3";
                Find<CheckBox>(zoneModal,"GroupZoneFilter2").IsChecked=false;
                await ReviewZone(zoneModal,2);
                if(!Find<Button>(zoneModal,"GroupZoneApply").IsEnabled)throw new Exception("Valid group zone review was blocked.");
                var reviewed=Find<ListBox>(zoneModal,"GroupZoneRows").Items.OfType<GroupTriggerZoneRow>().ToArray();
                if(reviewed.Single(r=>r.Id==whole.Id).After!=new SceneTriggerZone2D(128,64,4,-3,5,253)||
                    reviewed.Single(r=>r.Id==dynamic.Id).After!=(oldZone with{Width=64,Height=64}))throw new Exception("Exact zone preview dimensions, mask or offset differ.");
                CaptureTestWindow(zoneModal,"group-trigger-zone-review");
                Click(Find<Button>(zoneModal,"GroupZoneApply"));await Until(()=>!zoneModal.IsVisible&&!_confirming,"Reviewed group zone did not finish.");
            }
            finally{if(zoneModal.IsVisible)zoneModal.Close();}
            var zonesApplied=_currentScene!;
            var updatedZoneOwner=zonesApplied.Entities.Single(e=>e.Id==dynamic.Id);
            if(SceneTriggerZone2D.Read(zonesApplied.Entities.Single(e=>e.Id==whole.Id))!=new SceneTriggerZone2D(128,64,4,-3,5,253)||
                SceneTriggerZone2D.Read(updatedZoneOwner)!=(oldZone with{Width=64,Height=64})||SceneBox2D.Read(updatedZoneOwner)!=dynamicBox||
                !updatedZoneOwner.Components.Where(c=>c.TypeId!=SceneTriggerZone2D.TypeId).SequenceEqual(zoneBefore.Entities.Single(e=>e.Id==dynamic.Id).Components.Where(c=>c.TypeId!=SceneTriggerZone2D.TypeId)))
                throw new Exception("Group zone changed collider or unrelated component.");
            NoWrites();MoveHistory(false);
            if(!ReferenceEquals(zoneBefore,_currentScene))throw new Exception("Group zone did not use one Undo.");
            MoveHistory(true);if(!ReferenceEquals(zonesApplied,_currentScene))throw new Exception("Group zone Redo changed exact snapshot.");
            MoveHistory(false);MoveHistory(false);Unchanged();NoWrites();
            // Scene-wide budget blocks every reviewed creation, including disabled/unselected owners.
            var full=before with{Entities=[..before.Entities,..Enumerable.Range(0,SceneTriggerZone2D.Limit).Select(i=>SceneTriggerZone2D.Write(Make("Budget "+i),SceneTriggerZone2D.Default))]};
            var tooMany=await GroupTriggerZonePlan.InspectAsync(directory,full,[full.Entities.Single(e=>e.Id==whole.Id),full.Entities.Single(e=>e.Id==crop.Id)],
                new(GroupColliderScope.Missing,GroupTriggerZoneSizeMode.Fixed,64,64,0,0,1,255),new HashSet<Guid>(),new HashSet<Guid>(),CancellationToken.None);
            if(tooMany.CanApply||tooMany.Error!="TriggerZoneLimit"||!ReferenceEquals(full,GroupTriggerZonePlan.Apply(full,tooMany)))
                throw new Exception("Zone budget permitted partial group creation.");

        }
        finally { EditorLocalization.Apply("ru"); }
    }
}
