using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the actual group naming dialog, atomic validation, exact selection guards and save/undo.</summary>
    private async Task VerifyGroupRenameAsync(DirectoryInfo root)
    {
        await VerifyObjectArrayAsync(root);
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent, string name) where T : Control =>
            parent.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 250; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        var project = await _projectService.CreateAsync(root.FullName, "Group rename");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var a = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Crate A" }, new ForgeTransform2D(10, 11, 12, 1, 2));
        var b = SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
            { Id = Guid.NewGuid(), ParentId = a.Id, Name = "Crate B", Enabled = false }, new ForgeTransform2D(20, 21, 22, 3, 4)), new SceneBox2D(10, 20));
        var other = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "cRaTe_02" };
        var duplicate = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Repeat" };
        var duplicate2 = duplicate with { Id = Guid.NewGuid() };
        await _projectService.SaveSceneAsync(project, scene with { Entities = [a, b, other, duplicate, duplicate2] });
        await ShowProjectAsync(project);
        project = _currentProject!;
        var before = _currentScene!;
        var ids = new[] { b.Id, a.Id };
        void SelectGroup() => RefreshHierarchy(selectionIds: ids);
        SelectGroup();
        byte[] manifest = File.ReadAllBytes(project.ProjectFilePath), saved = File.ReadAllBytes(before.SceneFilePath);
        void Unchanged()
        {
            if (!ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled || HasChanges ||
                !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved) || !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
                throw new Exception("Unconfirmed rename changed scene/history/files.");
        }
        var oversized = before with { Entities = before.Entities.Select(entity => entity.Id == a.Id ? entity with { Name = new string('A', 128) } : entity).ToArray() };
        if (GroupRenamePlan.Review(oversized, ids.ToHashSet(), new(GroupRenameMode.Affixes, "X", "", "", "")).CanApply ||
            GroupRenamePlan.Review(oversized, ids.ToHashSet(), new(GroupRenameMode.Replace, "A", new string('X', 128), "", "")).CanApply)
            throw new Exception("Overlength rename allowed.");
        async Task<GroupRenameWindow> Open()
        {
            if (!GroupRenameButton.IsVisible || !GroupRenameButton.IsEnabled || !GroupRenameMenu.IsEnabled)
                throw new Exception("Group rename entry unavailable.");
            Click(GroupRenameButton);
            await Until(() => OwnedWindows.OfType<GroupRenameWindow>().Any(w => w.IsVisible), "Rename window unavailable.");
            return OwnedWindows.OfType<GroupRenameWindow>().Single(w => w.IsVisible);
        }
        void Text(GroupRenameWindow dialog, string name, string value) => Find<TextBox>(dialog, name).Text = value;
        void Mode(GroupRenameWindow dialog, int mode) => Find<ComboBox>(dialog, "GroupRenameMode").SelectedIndex = mode;
        GroupRenameRow[] Rows(GroupRenameWindow dialog) => Find<ListBox>(dialog, "GroupRenameRows").Items.OfType<GroupRenameRow>().ToArray();
        async Task Ready(GroupRenameWindow dialog, bool enabled)
        {
            await Until(() => Find<Button>(dialog, "GroupRenameApply").IsEnabled == enabled, "Rename applicability not updated.");
        }
        async Task Finish(GroupRenameWindow dialog, string action)
        {
            Click(Find<Button>(dialog, action));
            await Until(() => !dialog.IsVisible && !_confirming && IsEnabled, "Rename dialog did not finish.");
        }
        // Prefix/suffix preview is ordered by scene layers, not the order of selection clicks.
        var window = await Open();
        Text(window, "GroupRenamePrefix", "Temp "); Text(window, "GroupRenameSuffix", " _copy");
        await Ready(window, true);
        await Until(() => Rows(window).Select(row => row.Id).SequenceEqual(new[] { a.Id, b.Id }) &&
            Rows(window).Select(row => row.After).SequenceEqual(new[] { "Temp Crate A _copy", "Temp Crate B _copy" }),
            "Affix preview order or names.");
        await Finish(window, "GroupRenameCancel");
        Unchanged();

        // Literal find is case-sensitive, no-op is disallowed, and a valid rename changes only names.
        window = await Open(); Mode(window, 1);
        Text(window, "GroupRenameFind", "crate"); Text(window, "GroupRenameReplace", "Chest");
        await Task.Delay(60); await Ready(window, false);
        Text(window, "GroupRenameFind", "Crate");
        await Ready(window, true);
        if (!Rows(window).Select(row => row.After).SequenceEqual(new[] { "Chest A", "Chest B" }))
            throw new Exception("Literal replacement did not preserve unmatched text.");
        await Finish(window, "GroupRenameApply");
        if (!_currentScene!.Entities.Take(2).Select(entity => entity.Name).SequenceEqual(new[] { "Chest A", "Chest B" }))
            throw new Exception("Literal rename did not apply.");
        MoveHistory(false); Unchanged(); SelectGroup();

        // A locked member blocks the entire group and cannot be bypassed by the single-object name action.
        _fixedObjects.Add(a.Id); SelectGroup();
        if (GroupRenameButton.IsEnabled || GroupRenameMenu.IsEnabled)
            throw new Exception("Locked group exposed rename.");
        Click(GroupRenameButton);
        await Task.Delay(40);
        if (OwnedWindows.OfType<GroupRenameWindow>().Any(w => w.IsVisible)) throw new Exception("Locked group opened rename.");
        RefreshHierarchy(a.Id);
        if (SelectedObjectNameInput.IsEnabled || ApplyObjectNameButton.IsEnabled) throw new Exception("Locked single object exposed rename.");
        SelectedObjectNameInput.Text = "Bypass";
        Click(ApplyObjectNameButton); Unchanged();
        _fixedObjects.Remove(a.Id); RefreshHierarchy(a.Id);
        Click(ApplyObjectNameButton); Unchanged(); // Same name is not an edit.
        SelectGroup();

        // Existing unrelated duplicate names are legal, but introducing a case-insensitive collision is not.
        window = await Open(); Mode(window, 2);
        Text(window, "GroupRenameNumberPrefix", "Crate_");
        await Task.Delay(60); await Ready(window, false);
        if (!Rows(window).Any(row => row.Error == "GroupRenameCollision"))
            throw new Exception("Case-insensitive collision not explained.");
        Text(window, "GroupRenameNumberPrefix", "Prop_"); Text(window, "GroupRenameStart", "7"); Text(window, "GroupRenamePadding", "3");
        await Ready(window, true);
        // Rapid invalid input then Apply cannot reuse an earlier valid preview.
        Text(window, "GroupRenameStart", "999999"); Click(Find<Button>(window, "GroupRenameApply"));
        await Task.Delay(60);
        if (!window.IsVisible || Find<Button>(window, "GroupRenameApply").IsEnabled)
            throw new Exception("Stale valid numbering approval was accepted.");
        Text(window, "GroupRenameStart", "7"); await Ready(window, true);
        RefreshHierarchy(a.Id); // Simulate an unexpected authoring selection transition while the modal is open.
        await Finish(window, "GroupRenameApply");
        if (StatusText.Text?.Contains(EditorLocalization.Get("GroupRenameStale")) != true)
            throw new Exception("Stale rename selection not reported.");
        Unchanged(); SelectGroup();

        EditorLocalization.Apply("en");
        window = await Open(); Mode(window, 2);
        Text(window, "GroupRenameNumberPrefix", "Prop_"); Text(window, "GroupRenameStart", "7"); Text(window, "GroupRenamePadding", "3");
        await Ready(window, true);
        await Until(() => Rows(window).Select(row => row.After).SequenceEqual(new[] { "Prop_007", "Prop_008" }),
            "Numbered preview does not use scene order.");
        await Task.Delay(100); CaptureTestWindow(window, "group-rename-preview");
        await Finish(window, "GroupRenameApply");
        var after = _currentScene!;
        if (!after.Entities.Select(entity => entity.Id).SequenceEqual(before.Entities.Select(entity => entity.Id)) ||
            !after.Entities.Take(2).Select(entity => entity.Name).SequenceEqual(new[] { "Prop_007", "Prop_008" }) ||
            !SelectedIds().ToHashSet().SetEquals(ids) || !HasChanges || !UndoMenu.IsEnabled)
            throw new Exception("Numbered rename lost identity, selection, layer order or history.");
        for (int i = 0; i < before.Entities.Length; i++)
        {
            if (i < 2)
            {
                if ((after.Entities[i] with { Name = before.Entities[i].Name }) != before.Entities[i])
                    throw new Exception("Rename changed components, links or other authored data.");
            }
            else if (!ReferenceEquals(before.Entities[i], after.Entities[i]))
                throw new Exception("Unselected entity changed.");
        }
        if (!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved) || !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
            throw new Exception("Rename implicitly saved a file.");
        MoveHistory(false); Unchanged();
        MoveHistory(true);
        if (!ReferenceEquals(after, _currentScene)) throw new Exception("Redo lost exact rename snapshot.");
        if (!await SaveCurrentAsync()) throw new Exception("Rename save failed.");
        await ShowProjectAsync(project);
        if (!_currentScene!.Entities.Take(2).Select(entity => entity.Name).SequenceEqual(new[] { "Prop_007", "Prop_008" }) ||
            !_currentScene.Entities.Select(entity => entity.Id).SequenceEqual(before.Entities.Select(entity => entity.Id)) ||
            _currentScene.Entities[1].ParentId != a.Id)
            throw new Exception("Names/UUID/parent failed to round-trip through normal save.");
        EditorLocalization.Apply("ru");
    }
}
