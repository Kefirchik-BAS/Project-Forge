using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the actual group preview and one undoable creation of a disabled organizational parent.</summary>
    private async Task VerifyHierarchyGroupingAsync(DirectoryInfo root)
    {
        await VerifyLeftRailModesAsync(root);
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control owner, string name) where T : Control =>
            owner.GetLogicalDescendants().OfType<T>().Single(item => item.Name == name);
        async Task Until(Func<bool> done, string message)
        {
            for (int i = 0; i < 250; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(message);
        }
        var project = await _projectService.CreateAsync(root.FullName, "Hierarchy groups");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var parent = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Parent" };
        var other = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Other parent" };
        var a = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "A", ParentId = parent.Id },
            new ForgeTransform2D(10, -20, 15, 1, 2));
        var b = SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "B", ParentId = parent.Id },
            new ForgeTransform2D(30, 40, 35, 3, 4)), new SceneBox2D(12, 24));
        var child = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Child", ParentId = a.Id };
        var lockedChild = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Child of B", ParentId = b.Id };
        var collision = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Existing", ParentId = parent.Id };
        var unrelated = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Unrelated", ParentId = other.Id };
        await _projectService.SaveSceneAsync(project, scene with { Entities = [parent, a, child, collision, b, lockedChild, other, unrelated] });
        await ShowProjectAsync(project);
        var initialTreeMode = HierarchyTreeToggle.IsChecked;
        project = _currentProject!;
        var before = _currentScene!;
        var selection = new[] { b.Id, child.Id, a.Id };
        void SelectGroup() => RefreshHierarchy(selectionIds: selection);
        SelectGroup();
        byte[] manifest = File.ReadAllBytes(project.ProjectFilePath), saved = File.ReadAllBytes(before.SceneFilePath);
        void Unchanged()
        {
            if (!ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled || HasChanges ||
                !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved) || !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
                throw new Exception("Unconfirmed hierarchy grouping changed authored data.");
        }
        async Task<HierarchyGroupingWindow> Open(Action entry)
        {
            if (!HierarchyGroupButton.IsEnabled || !HierarchyGroupMenu.IsEnabled)
                throw new Exception("Hierarchy group command unavailable.");
            entry();
            await Until(() => OwnedWindows.OfType<HierarchyGroupingWindow>().Any(w => w.IsVisible), "Group preview unavailable.");
            return OwnedWindows.OfType<HierarchyGroupingWindow>().Single(w => w.IsVisible);
        }
        async Task Finish(HierarchyGroupingWindow window, string name)
        {
            Click(Find<Button>(window, name));
            await Until(() => !window.IsVisible && !_confirming && IsEnabled, "Grouping preview did not close.");
        }

        // Mixed parents and a locked unselected descendant must not open the preview.
        RefreshHierarchy(selectionIds: [a.Id, unrelated.Id]); Click(HierarchyGroupButton);
        await Task.Delay(40);
        if (OwnedWindows.OfType<HierarchyGroupingWindow>().Any(w => w.IsVisible)) throw new Exception("Mixed parent group allowed.");
        Unchanged(); SelectGroup();
        _fixedObjects.Add(lockedChild.Id); Click(HierarchyGroupButton);
        await Task.Delay(40);
        if (OwnedWindows.OfType<HierarchyGroupingWindow>().Any(w => w.IsVisible)) throw new Exception("Locked descendant group allowed.");
        _fixedObjects.Remove(lockedChild.Id);
        _fixedObjects.Add(parent.Id); Click(HierarchyGroupButton);
        await Task.Delay(40);
        if (OwnedWindows.OfType<HierarchyGroupingWindow>().Any(w => w.IsVisible)) throw new Exception("Locked common parent group allowed.");
        _fixedObjects.Remove(parent.Id); Unchanged(); SelectGroup();

        // Depth validation includes unselected descendants of selected roots.
        var chain = new List<ForgeSceneEntity> { new() { Id = Guid.NewGuid(), Name = "Deep root" } };
        for (int i = 1; i <= SceneHierarchy2D.MaxDepth; i++)
            chain.Add(new ForgeSceneEntity { Id = Guid.NewGuid(), ParentId = chain[^1].Id, Name = "Level " + i });
        var sibling = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Sibling" };
        chain.Add(sibling);
        if (HierarchyGroupingPlan.Prepare(chain.ToArray(), new HashSet<Guid> { chain[0].Id, sibling.Id },
            new HashSet<Guid>(), out var error) is not null || error != "HierarchyGroupDepth")
            throw new Exception("Depth limit ignored.");

        var preview = await Open(() => Click(HierarchyGroupButton));
        var rows = Find<ListBox>(preview, "HierarchyGroupRoots").Items.OfType<ForgeSceneEntity>().ToArray();
        if (rows.Length != 2 || rows[0].Id != a.Id || rows[1].Id != b.Id)
            throw new Exception("Grouping did not keep only selected branch roots.");
        var input = Find<TextBox>(preview, "HierarchyGroupName");
        input.Text = "eXiStInG";
        Click(Find<Button>(preview, "HierarchyGroupApply"));
        await Until(() => !Find<Button>(preview, "HierarchyGroupApply").IsEnabled, "Sibling collision allowed.");
        if (!preview.IsVisible) throw new Exception("Delayed duplicate-name input was accepted.");
        input.Text = " ";
        await Task.Delay(40);
        if (Find<Button>(preview, "HierarchyGroupApply").IsEnabled) throw new Exception("Empty group name accepted.");
        input.Text = "Crate group";
        await Until(() => Find<Button>(preview, "HierarchyGroupApply").IsEnabled, "Valid group name rejected.");
        await Task.Delay(100); CaptureTestWindow(preview, "hierarchy-group-preview");
        await Finish(preview, "HierarchyGroupCancel"); Unchanged();

        // Rechecking exact selection after the modal prevents changes to stale branch sets.
        preview = await Open(() => HierarchyGroupMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)));
        Find<TextBox>(preview, "HierarchyGroupName").Text = "No group";
        RefreshHierarchy(a.Id);
        await Finish(preview, "HierarchyGroupApply"); Unchanged(); SelectGroup();

        preview = await Open(() => FilterPalette(PaletteCommands(), "hierarchy group new parent siblings").Single().Execute());
        Find<TextBox>(preview, "HierarchyGroupName").Text = "Crate group";
        _fixedObjects.Add(lockedChild.Id);
        await Finish(preview, "HierarchyGroupApply");
        _fixedObjects.Remove(lockedChild.Id); Unchanged(); SelectGroup();

        try
        {
            preview = await Open(() => Click(HierarchyGroupButton));
            Find<TextBox>(preview, "HierarchyGroupName").Text = "Crate group";
            await Finish(preview, "HierarchyGroupApply");
            var grouped = _currentScene!;
            var group = grouped.Entities.Single(entity => before.Entities.All(old => old.Id != entity.Id));
            if (group.Name != "Crate group" || group.ParentId != parent.Id || group.Enabled || group.PrefabInstance is not null ||
                group.Components.Length != 1 || ForgeSceneTransform2D.Read(group) != new ForgeTransform2D(20, 10, 0, 1, 1) ||
                !grouped.Entities.Where(entity => entity.Id != group.Id).Select(entity => entity.Id).SequenceEqual(before.Entities.Select(e => e.Id)) ||
                _selectedEntityId != group.Id || HierarchyTreeToggle.IsChecked != true || !UndoMenu.IsEnabled || RedoMenu.IsEnabled)
                throw new Exception("Group parent, order, pose or selected tree visibility incorrect.");
            foreach (var old in before.Entities)
            {
                var next = grouped.Entities.Single(entity => entity.Id == old.Id);
                var expected = old.Id == a.Id || old.Id == b.Id ? old with { ParentId = group.Id } : old;
                if (next != expected) throw new Exception("Grouping modified an existing component, identity or descendant.");
            }
            if (!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved) || !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
                throw new Exception("Grouping wrote before normal Save.");
            MoveHistory(false); Unchanged();
            if (!SelectedIds().ToHashSet().SetEquals(selection)) throw new Exception("Grouping Undo did not restore original selection.");
            MoveHistory(true);
            if (!ReferenceEquals(grouped, _currentScene) || _selectedEntityId != group.Id || !UndoMenu.IsEnabled || RedoMenu.IsEnabled)
                throw new Exception("Grouping Redo did not restore exact parent UUID and selection.");
            if (!await SaveCurrentAsync()) throw new Exception("Group save failed.");
            var reopened = await _projectService.LoadMainSceneAsync(_currentProject!);
            if (reopened.Entities.Single(entity => entity.Id == group.Id).Enabled ||
                reopened.Entities.Single(entity => entity.Id == a.Id).ParentId != group.Id ||
                reopened.Entities.Single(entity => entity.Id == child.Id).ParentId != a.Id)
                throw new Exception("Grouping did not survive ordinary save/reopen.");
        }
        finally
        {
            // Grouping deliberately opens tree view. Restore the caller's presentation for the next fixture.
            HierarchyTreeToggle.IsChecked = initialTreeMode;
        }
    }
}
