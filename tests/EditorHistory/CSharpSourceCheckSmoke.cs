using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Actual workspace code editor: exact byte acquisition, no-op save, preserved BOM and inactive draft conflict.</summary>
    private async Task VerifyCSharpExactSourceSaveAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 250; ++i) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        byte[] Bytes(string text, bool bom) =>
            (bom ? new byte[] { 0xef, 0xbb, 0xbf } : Array.Empty<byte>()).Concat(System.Text.Encoding.UTF8.GetBytes(text)).ToArray();
        var project = await _projectService.CreateAsync(root.FullName, "Exact CSharp Source Save");
        string directory = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Scripts");
        string a = Path.Combine(directory, "A.cs"), b = Path.Combine(directory, "B.cs"), invalid = Path.Combine(directory, "Invalid.cs");
        string original = "class A {}\r\n// исходник", second = "class B {}";
        byte[] originalBom = Bytes(original, true), invalidBytes = [0x63, 0x6c, 0x61, 0x73, 0x73, 0x20, 0xff];
        File.WriteAllBytes(a, originalBom); File.WriteAllBytes(b, Bytes(second, false)); File.WriteAllBytes(invalid, invalidBytes);
        await ShowProjectAsync(project);
        ProjectCodeWindow? window = null;
        Button? discard = null;
        try
        {
            async Task<ProjectCodeWindow> OpenWindow()
            {
                Click(WorkspaceCodeTool);
                await Until(() => OwnedWindows.OfType<ProjectCodeWindow>().Any(w => w.IsVisible), "Actual C# editor tool did not open.");
                return OwnedWindows.OfType<ProjectCodeWindow>().Single(w => w.IsVisible);
            }
            window = await OpenWindow();
            var files = Find<ComboBox>(window, "CodeFiles");
            var source = Find<TextBox>(window, "CodeSource");
            var status = Find<TextBlock>(window, "CodeStatus");
            Button Action(string key) => window!.GetVisualDescendants().OfType<Button>().Single(x => Equals(x.Content, EditorLocalization.Get(key)));
            var open = Action("CodeOpen"); var save = Action("ButtonSave"); discard = Action("CodeDiscard");
            void Open(string name) { files.SelectedItem = name; Click(open); }
            void Expect(string key)
            {
                if (status.Text != EditorLocalization.Get(key))
                    throw new Exception("C# save status mismatch: " + key + " / " + status.Text);
            }
            Open("A.cs");
            if (source.Text != original) throw new Exception("Valid UTF-8 BOM source was not opened as text.");
            // A clean Ctrl+S/Save must not touch the exact original bytes or timestamp.
            File.SetLastWriteTimeUtc(a, DateTime.UtcNow.AddDays(-1));
            var time = File.GetLastWriteTimeUtc(a);
            Click(save); Expect("CodeUnchanged");
            if (!File.ReadAllBytes(a).SequenceEqual(originalBom) || File.GetLastWriteTimeUtc(a) != time)
                throw new Exception("Clean source save rewrote the original bytes or timestamp.");

            // Keep the acquired revision and BOM in an inactive draft while a different file is open.
            string draft = original + "\n// retained draft";
            source.Text = draft;
            Open("B.cs");
            if (source.Text != second) throw new Exception("Switch did not open the second source.");
            byte[] external = Bytes(original, false); // same decoded text, different source bytes
            File.WriteAllBytes(a, external);
            Open("A.cs");
            if (source.Text != draft) throw new Exception("Switch lost the inactive source draft.");
            Click(save);
            await Task.Delay(150);
            Expect("CodeChanged");
            if (source.Text != draft || !File.ReadAllBytes(a).SequenceEqual(external) ||
                Directory.EnumerateFiles(directory, "*.tmp").Any())
                throw new Exception("BOM-only external revision was overwritten or the inactive draft was lost.");
            CaptureTestWindow(window, "csharp-source-conflict-ru");
            window.Close();
            if (!window.IsVisible) throw new Exception("Conflicted source draft was silently closed.");
            Click(discard); Open("A.cs");
            string edited = original + "\n// saved without BOM";
            source.Text = edited; Click(save);
            Expect("CodeSaved");
            if (!File.ReadAllBytes(a).SequenceEqual(Bytes(edited, false)))
                throw new Exception("Dirty save did not preserve the acquired no-BOM encoding.");

            // Clean save also refuses a byte-only change; explicit reopen acquires the new revision.
            File.WriteAllBytes(a, Bytes(edited, true));
            Click(save); Expect("CodeChanged");
            if (!File.ReadAllBytes(a).SequenceEqual(Bytes(edited, true)))
                throw new Exception("Clean stale save rewrote externally changed bytes.");
            Open("A.cs");
            string bomEdited = edited + "\n// saved with BOM";
            source.Text = bomEdited; Click(save); Expect("CodeSaved");
            if (!File.ReadAllBytes(a).SequenceEqual(Bytes(bomEdited, true)))
                throw new Exception("Dirty save removed the UTF-8 BOM.");
            // Repeated Save uses the newly published exact revision, with no unnecessary rewrite.
            time = File.GetLastWriteTimeUtc(a);
            Click(save); Expect("CodeUnchanged");
            if (File.GetLastWriteTimeUtc(a) != time) throw new Exception("Repeated source save was not a no-op.");

            Open("Invalid.cs"); Expect("CodeInvalidUtf8");
            if (source.Text != bomEdited || !File.ReadAllBytes(invalid).SequenceEqual(invalidBytes) ||
                window.Title?.Contains("A.cs", StringComparison.Ordinal) != true)
                throw new Exception("Invalid UTF-8 replaced the active source or was altered.");
            window.Close();
            await Until(() => !window!.IsVisible && IsEnabled, "Clean code editor did not close.");
            window = null; discard = null;

            // Reopen the ordinary tool in English and check a rapid edit/save and external replacement.
            EditorLocalization.Apply("en");
            window = await OpenWindow();
            files = Find<ComboBox>(window, "CodeFiles"); source = Find<TextBox>(window, "CodeSource"); status = Find<TextBlock>(window, "CodeStatus");
            open = Action("CodeOpen"); save = Action("ButtonSave"); discard = Action("CodeDiscard");
            Open("A.cs");
            if (source.Text != bomEdited) throw new Exception("Reopened source did not retain the saved text.");
            File.WriteAllBytes(a, Bytes(bomEdited, false));
            source.Text = bomEdited + "\n// conflicted English edit";
            Click(save); await Task.Delay(150); Expect("CodeChanged");
            if (!File.ReadAllBytes(a).SequenceEqual(Bytes(bomEdited, false)) ||
                !source.Text!.Contains("conflicted English edit", StringComparison.Ordinal))
                throw new Exception("Rapid conflicting Save overwrote bytes or draft.");
            CaptureTestWindow(window, "csharp-source-conflict-en");
            Click(discard); Open("A.cs");
            if (source.Text != bomEdited) throw new Exception("Explicit reacquisition did not restore the newer source.");
            // A redirected source with identical bytes is still not the acquired writable path.
            string backup = a + ".original";
            string outside = Path.Combine(root.FullName, "source-save-external.txt");
            byte[] outsideBytes = Bytes(bomEdited, false);
            File.WriteAllBytes(outside, outsideBytes);
            File.Move(a, backup);
            bool linked = false;
            try
            {
                try { File.CreateSymbolicLink(a, outside); linked = true; }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { }
                if (linked)
                {
                    source.Text = bomEdited + "\n// redirected attempt";
                    Click(save); await Task.Delay(150); Expect("CodeChanged");
                    if (!File.ReadAllBytes(outside).SequenceEqual(outsideBytes) ||
                        !source.Text!.Contains("redirected attempt", StringComparison.Ordinal))
                        throw new Exception("Redirected source save wrote outside the project or lost its draft.");
                    Click(discard);
                }
            }
            finally
            {
                if (linked) File.Delete(a);
                File.Move(backup, a);
                File.Delete(outside);
            }
            Open("A.cs");
            window.Close();
            await Until(() => !window!.IsVisible && IsEnabled, "Reopened code editor did not close.");
            window = null; discard = null;
            if (!File.ReadAllBytes(b).SequenceEqual(Bytes(second, false)) || !File.ReadAllBytes(invalid).SequenceEqual(invalidBytes) ||
                Directory.GetFiles(directory).Length != 3)
                throw new Exception("Source save changed unrelated files or left a staged artifact.");
        }
        finally
        {
            if (window is { IsVisible: true })
            {
                for (int attempt = 0; attempt < 3 && window.IsVisible; ++attempt)
                {
                    if (discard is not null) Click(discard);
                    window.Close();
                }
            }
            EditorLocalization.Apply("ru");
            if (_currentProject?.ProjectId == project.ProjectId)
            {
                OnCloseProjectClick(this, new RoutedEventArgs());
                await Until(() => _currentProject is null && WelcomePanel.IsVisible &&
                    StatusText.Text == EditorLocalization.Translate("Project closed."), "Source-save fixture did not return to launcher.");
            }
        }
    }

    /// <summary>Create each editable recipe through the actual code editor; check compiler metadata without executing.</summary>
    private async Task VerifyCSharpStarterTemplatesAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "CSharp starter templates");
        string directory = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Scripts");
        var originalScene = await _projectService.LoadMainSceneAsync(project);
        var window = new ProjectCodeWindow(project);
        window.Show();
        try
        {
            await Task.Delay(150);
            T Find<T>(string name) where T:Control => window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
            var picker = Find<ComboBox>("CodeNewTemplate");
            var name = Find<TextBox>("CodeNewFileName");
            var source = Find<TextBox>("CodeSource");
            var create = window.GetVisualDescendants().OfType<Button>().Single(x=>Equals(x.Content,EditorLocalization.Get("CodeNew")));
            if(picker.ItemCount != 3 || picker.SelectedIndex != 0) throw new Exception("Missing localized starter recipe choices");
            string[] names = ["EmptyRecipe", "SpinRecipe", "BridgeRecipe"];
            for(int i=0;i<names.Length;i++)
            {
                picker.SelectedIndex=i; name.Text=names[i];
                create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
                string expected=CSharpSourceTemplates.Create(names[i],(CSharpSourceTemplates.Kind)i);
                if(source.Text!=expected || File.ReadAllText(Path.Combine(directory,names[i]+".cs"))!=expected)
                    throw new Exception("Wrong persisted editable recipe: "+names[i]);
            }
            // File creation must not overwrite an existing source or publish a scene/behaviour binding.
            picker.SelectedIndex=0; name.Text=names[1];
            create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(File.ReadAllText(Path.Combine(directory,names[1]+".cs"))!=CSharpSourceTemplates.Create(names[1],CSharpSourceTemplates.Kind.Rotate2D) ||
                Directory.GetFiles(directory,"*.cs").Length!=3 ||
                !System.Text.Json.JsonSerializer.Serialize(originalScene).Equals(System.Text.Json.JsonSerializer.Serialize(await _projectService.LoadMainSceneAsync(project)),StringComparison.Ordinal))
                throw new Exception("Recipe creation replaced a file or modified the scene");
            CaptureTestWindow(window,"csharp-starter-recipes");
            var checkedSources=await CSharpSourceCheck.CheckAsync(ProjectService.ReadSavedCSharpSources(project),CancellationToken.None);
            if(checkedSources.Status!=CSharpCheckStatus.Success || checkedSources.TrialAssembly is not null ||
                checkedSources.Behaviours is not { Complete:true } catalog ||
                !catalog.Names.ToHashSet(StringComparer.Ordinal).SetEquals(names.Select(n=>"Game."+n)))
                throw new Exception("Starter recipe compiler/metadata: "+checkedSources.Status+" "+checkedSources.Diagnostics);
        }
        finally { if(window.IsVisible) window.Close(); }
    }

    /// <summary>Search and navigate the actual visible draft without changing its bytes or selection on invalid input.</summary>
    private async Task VerifyCSharpSourceFindAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "CSharp source find");
        string path = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Scripts", "Search.cs");
        string original = "// Needle needle NEEDLE\nclass Search {}\n";
        File.WriteAllText(path, original);
        var window = new ProjectCodeWindow(project);
        window.Show();
        try
        {
            await Task.Delay(150);
            T Find<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
            void Click(string name) => Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var source = Find<TextBox>("CodeSource");
            var query = Find<TextBox>("CodeFindText");
            var matchCase = Find<CheckBox>("CodeFindCase");
            var status = Find<TextBlock>("CodeFindResult");
            var files = Find<ComboBox>("CodeFiles");
            files.SelectedItem = "Search.cs";
            window.GetVisualDescendants().OfType<Button>().Single(x => Equals(x.Content, EditorLocalization.Get("CodeOpen")))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(70);
            if (source.Text != original) throw new Exception("Search fixture not opened");
            string draft = original + "// needle unsaved";
            source.Text = draft;
            source.CaretIndex = source.SelectionStart = source.SelectionEnd = 0;
            query.Text = "needle";
            await Task.Delay(70);
            void Selection(int start, string message)
            {
                if (Math.Min(source.SelectionStart, source.SelectionEnd) != start ||
                    Math.Max(source.SelectionStart, source.SelectionEnd) != start + 6 ||
                    status.Text != EditorLocalization.Get(message))
                    throw new Exception($"Search selection mismatch: {source.SelectionStart}/{source.SelectionEnd} / {status.Text}; expected {start} {message}");
            }
            int first = draft.IndexOf("Needle", StringComparison.Ordinal), second = draft.IndexOf("needle", StringComparison.Ordinal),
                third = draft.IndexOf("NEEDLE", StringComparison.Ordinal), last = draft.LastIndexOf("needle", StringComparison.Ordinal);
            Click("CodeFindNext"); Selection(first, "CodeFindFound");
            Click("CodeFindNext"); Selection(second, "CodeFindFound");
            Click("CodeFindNext"); Selection(third, "CodeFindFound");
            Click("CodeFindNext"); Selection(last, "CodeFindFound");
            Click("CodeFindNext"); Selection(first, "CodeFindWrapped");
            Click("CodeFindPrevious"); Selection(last, "CodeFindWrapped");
            matchCase.IsChecked = true;
            Click("CodeFindPrevious"); Selection(second, "CodeFindFound");
            query.Text = "not present"; await Task.Delay(40);
            Click("CodeFindNext");
            if (status.Text != EditorLocalization.Get("CodeFindMissing") ||
                Math.Min(source.SelectionStart, source.SelectionEnd) != second)
                throw new Exception("Missing search changed selection");
            query.Text = ""; await Task.Delay(40); Click("CodeFindNext");
            if (!string.IsNullOrEmpty(status.Text) || source.Text != draft || File.ReadAllText(path) != original)
                throw new Exception("Finding edited or saved a source draft");
            CaptureTestWindow(window, "csharp-source-find");
            var position = Find<TextBox>("CodeGotoText");
            var positionResult = Find<TextBlock>("CodeGotoResult");
            draft = "// A😀\r\nclass Search {}\n";
            source.Text = draft; await Task.Delay(50);
            position.Text = "2:7"; await Task.Delay(40); Click("CodeGotoLine");
            int offset = draft.IndexOf("Search", StringComparison.Ordinal);
            if (source.CaretIndex != offset || source.SelectionStart != offset || source.SelectionEnd != offset)
                throw new Exception("Go-to did not use physical line and column of unsaved CRLF draft");
            position.Text = "2:100"; await Task.Delay(40); Click("CodeGotoLine");
            if (positionResult.Text != EditorLocalization.Get("CodeGotoInvalid") || source.CaretIndex != offset)
                throw new Exception("Out of range position changed the caret");
            position.Text = "3"; await Task.Delay(40); Click("CodeGotoLine");
            if (source.CaretIndex != draft.Length || source.Text != draft || File.ReadAllText(path) != original)
                throw new Exception("Go-to trailing empty physical line failed or edited source");
            position.Text = "1:7"; await Task.Delay(40); Click("CodeGotoLine");
            if (source.CaretIndex != 6 || source.Text != draft)
                throw new Exception("UTF-16 column navigation failed");
            CaptureTestWindow(window, "csharp-source-goto");
            // Explicit reviewed literal replacement is one undoable edit of the current draft, never a save.
            if (CSharpSourceReplace.Prepare(new string('x', 2048), "x", new string('y', 256), true) is not null ||
                CSharpSourceReplace.Prepare("value", "", "x", true) is not null ||
                CSharpSourceReplace.Prepare("aaaa", "aa", "", true) is not { Count: 2, Preview: "" })
                throw new Exception("Literal replacement did not enforce limits or non-overlap");
            string replaceDraft = "// Needle needle NEEDLE\r\nclass Search {}\n// needle unsaved";
            source.Text = replaceDraft; await Task.Delay(60);
            query.Text = "needle"; matchCase.IsChecked = false;
            async Task<CSharpSourceReplaceWindow> OpenReplace()
            {
                Click("CodeReplaceOpen");
                for (int attempt = 0; attempt < 100; ++attempt)
                {
                    if (window.OwnedWindows.OfType<CSharpSourceReplaceWindow>().FirstOrDefault(w => w.IsVisible) is { } opened)
                        return opened;
                    await Task.Delay(20);
                }
                throw new Exception("Replacement review did not open");
            }
            T In<T>(CSharpSourceReplaceWindow dialog, string name) where T : Control =>
                dialog.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
            void Press(CSharpSourceReplaceWindow dialog, string name) => In<Button>(dialog, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var review = await OpenReplace();
            var value = In<TextBox>(review, "CodeReplaceValue");
            value.Text = "target"; await Task.Delay(50);
            Press(review, "CodeReplaceReview");
            string expectedReplacement = replaceDraft.Replace("needle", "target", StringComparison.OrdinalIgnoreCase);
            if (In<TextBox>(review, "CodeReplacePreview").Text != expectedReplacement || !In<Button>(review, "CodeReplaceApply").IsEnabled)
                throw new Exception("Replacement preview does not match the actual draft");
            value.Text = "changed";
            Press(review, "CodeReplaceApply"); // a deferred text notification cannot approve a different result.
            if (!review.IsVisible || source.Text != replaceDraft)
                throw new Exception("Stale replacement preview was applied");
            Press(review, "CodeReplaceCancel"); await Task.Delay(100);
            if (source.Text != replaceDraft || File.ReadAllText(path) != original)
                throw new Exception("Cancel changed source");
            review = await OpenReplace();
            In<TextBox>(review, "CodeReplaceValue").Text = "target"; await Task.Delay(50);
            Press(review, "CodeReplaceReview"); await Task.Delay(50);
            CaptureTestWindow(review, "csharp-source-replace-review");
            Press(review, "CodeReplaceApply"); await Task.Delay(100);
            if (source.Text != expectedReplacement || File.ReadAllText(path) != original)
                throw new Exception("Replacement did not modify only the visible draft");
            source.Undo(); await Task.Delay(40);
            if (source.Text != replaceDraft) throw new Exception("Replacement was not one undo action");
            source.Redo(); await Task.Delay(40);
            if (source.Text != expectedReplacement || File.ReadAllText(path) != original)
                throw new Exception("Replacement redo changed persisted source or lost draft");
            window.GetVisualDescendants().OfType<Button>().Single(x => Equals(x.Content, EditorLocalization.Get("CodeDiscard")))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        finally
        {
            if (window.IsVisible)
            {
                window.GetVisualDescendants().OfType<Button>().Single(x => Equals(x.Content, EditorLocalization.Get("CodeDiscard")))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.Close();
            }
        }
    }

    /// <summary>Search saved and unsaved sources with real controls, exact position navigation and stale refusal.</summary>
    private async Task VerifyCSharpProjectSearchAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "CSharp project search");
        string dir = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Scripts");
        string a = Path.Combine(dir, "A.cs"), b = Path.Combine(dir, "B.cs"), c = Path.Combine(dir, "C.cs");
        string savedA = "// A saved\r\n", savedB = "// B saved\n", savedC = "// exact Needle\r\n";
        File.WriteAllText(a, savedA); File.WriteAllText(b, savedB); File.WriteAllText(c, savedC);
        var window = new ProjectCodeWindow(project, "A.cs"); window.Show();
        T Find<T>(Window w, string name) where T : Control => w.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        void Click(Window w, string name) => Find<Button>(w, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Action(string key) => window.GetVisualDescendants().OfType<Button>().Single(x => Equals(x.Content, EditorLocalization.Get(key)));
        var source = Find<TextBox>(window, "CodeSource"); var files = Find<ComboBox>(window, "CodeFiles");
        void Open(string name) { files.SelectedItem = name; Action("CodeOpen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
        async Task<CSharpProjectSearchWindow> Search()
        {
            Click(window, "CodeProjectSearchOpen");
            for (int i = 0; i < 100; ++i)
            {
                if (window.OwnedWindows.OfType<CSharpProjectSearchWindow>().FirstOrDefault(w => w.IsVisible) is { } dialog)
                {
                    Find<TextBox>(dialog, "CodeProjectQuery").Text = "needle"; await Task.Delay(50);
                    Click(dialog, "CodeProjectSearchRun"); await Task.Delay(50); return dialog;
                }
                await Task.Delay(20);
            }
            throw new Exception("Project search dialog missing");
        }
        CSharpProjectMatch[] Rows(Window dialog) => Find<ListBox>(dialog, "CodeProjectMatches").Items.OfType<CSharpProjectMatch>().ToArray();
        void Choose(Window dialog, string name)
        {
            Find<ListBox>(dialog, "CodeProjectMatches").SelectedItem = Rows(dialog).Single(x => x.Source.Name == name);
            Click(dialog, "CodeProjectOpen");
        }
        try
        {
            // Bound result rows and use exact physical CRLF/UTF-16 positions without changing source snapshots.
            var bounded = CSharpProjectSearchWindow.Find([new("A.cs", new string('x', 513))], "x", true);
            if (!bounded.Truncated || bounded.Matches.Length != 512 || bounded.Matches[^1].Offset != 511)
                throw new Exception("Project search results not bounded");
            await Task.Delay(100);
            string draftA = "// untouched\r\n// 😀 Needle draft A", draftB = "// needle draft B";
            source.Text = draftA; Open("B.cs"); source.Text = draftB; await Task.Delay(50);
            var dialog = await Search(); var rows = Rows(dialog);
            if (rows.Length != 3 || rows[0].Source.Name != "A.cs" || rows[0].Source.Text != draftA ||
                rows[0].Line != 2 || rows[0].Column != 7 || rows[1].Source.Text != draftB || rows[2].Source.Text != savedC)
                throw new Exception("Project search did not use active/inactive drafts and saved sources");
            CaptureTestWindow(dialog, "csharp-project-search"); Choose(dialog, "A.cs"); await Task.Delay(90);
            if (source.Text != draftA || source.SelectionStart != draftA.IndexOf("Needle", StringComparison.Ordinal) ||
                source.SelectionEnd - source.SelectionStart != 6 || File.ReadAllText(a) != savedA || File.ReadAllText(b) != savedB)
                throw new Exception("Project search navigation changed saved sources or lost inactive draft");
            dialog = await Search(); File.WriteAllText(c, "// external changed\n"); Choose(dialog, "C.cs"); await Task.Delay(80);
            if (source.Text != draftA || files.SelectedItem as string != "A.cs" ||
                Find<TextBlock>(window, "CodeFindResult").Text != EditorLocalization.Get("CodeProjectSearchStale"))
                throw new Exception("Stale source navigation replaced active draft");
            dialog = await Search();
            if (Rows(dialog).Length != 2) throw new Exception("Changed external source remained in results");
            var input = Find<TextBox>(dialog, "CodeProjectQuery"); Find<ListBox>(dialog, "CodeProjectMatches").SelectedItem = Rows(dialog).Single(x => x.Source.Name == "B.cs");
            input.Text = "different"; Click(dialog, "CodeProjectOpen");
            if (!dialog.IsVisible || source.Text != draftA) throw new Exception("Deferred changed query accepted stale match");
            Click(dialog, "CodeProjectCancel"); await Task.Delay(60);
            dialog = await Search(); Choose(dialog, "B.cs"); await Task.Delay(60);
            if (source.Text != draftB || File.ReadAllText(b) != savedB) throw new Exception("The second inactive draft was lost");
            string d = Path.Combine(dir, "D.cs"); File.WriteAllText(d, "// needle new file");
            dialog = await Search(); File.WriteAllText(d, "// changed after query"); Choose(dialog, "D.cs"); await Task.Delay(60);
            if (source.Text != draftB || files.Items.OfType<string>().Contains("D.cs") || files.SelectedItem as string != "B.cs")
                throw new Exception("A stale new source changed the file selector or active draft");
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.OfType<CSharpProjectSearchWindow>().ToArray()) if (dialog.IsVisible) dialog.Close();
            if (window.IsVisible)
            {
                for (int i = 0; i < 4 && window.IsVisible; i++)
                { Action("CodeDiscard").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); window.Close(); await Task.Delay(30); }
            }
        }
    }

    /// <summary>Actual line tools preserve separators, work with a selected range, and undo each command atomically.</summary>
    private async Task VerifyCSharpLineEditAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "CSharp line edit");
        string path = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Scripts", "Lines.cs");
        string original = "  first😀\r\n\tsecond\nthird\r\nfourth";
        File.WriteAllText(path, original);
        var window = new ProjectCodeWindow(project, "Lines.cs"); window.Show();
        try
        {
            await Task.Delay(100);
            var source = window.GetVisualDescendants().OfType<TextBox>().Single(x => x.Name == "CodeSource");
            var menu = window.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "CodeLineEditMenu");
            void Invoke(string name)
            {
                var flyout = (MenuFlyout)menu.Flyout!;
                flyout.ShowAt(menu);
                flyout.Items.OfType<MenuItem>().Single(x => x.Name == name).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                flyout.Hide();
            }
            int third = original.IndexOf("third", StringComparison.Ordinal);
            var position = window.GetVisualDescendants().OfType<TextBlock>().Single(x => x.Name == "CodeViewPosition");
            source.CaretIndex = source.SelectionStart = source.SelectionEnd = third + 2;
            await Task.Delay(30);
            if (position.Text != EditorLocalization.Format("CodeViewPosition", 3, 3, 4, 0))
                throw new Exception("Physical source position miscounted mixed line endings");
            source.SelectionStart = third; source.SelectionEnd = third + 2;
            await Task.Delay(30);
            if (position.Text != EditorLocalization.Format("CodeViewPosition", 3, source.CaretIndex - third + 1, 4, 2))
                throw new Exception("Selection status miscounted UTF-16 units");
            double originalFont = source.FontSize;
            window.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "CodeViewZoomIn").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (source.FontSize != originalFont + 1) throw new Exception("Source font increase unavailable");
            window.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "CodeViewZoomReset").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var wrap = window.GetVisualDescendants().OfType<CheckBox>().Single(x => x.Name == "CodeViewWrap");
            wrap.IsChecked = true;
            if (source.TextWrapping != Avalonia.Media.TextWrapping.Wrap) throw new Exception("Source wrapping unavailable");
            wrap.IsChecked = false;
            if (source.FontSize != originalFont || source.TextWrapping != Avalonia.Media.TextWrapping.NoWrap || source.Text != original ||
                File.ReadAllText(path) != original) throw new Exception("View preferences modified source");
            source.Focus(); source.SelectionStart = 0; source.SelectionEnd = third;
            Invoke("CodeLineComment"); await Task.Delay(50);
            string commented = "  // first😀\r\n\t// second\nthird\r\nfourth";
            if (source.Text != commented || File.ReadAllText(path) != original)
                throw new Exception($"Comment selected lines changed the next line, separators or source file: text={source.Text?.Replace("\r", "<CR>").Replace("\n", "<LF>")}; selection {source.SelectionStart}/{source.SelectionEnd}; expected {commented.Replace("\r", "<CR>").Replace("\n", "<LF>")}; disk={File.ReadAllText(path) == original}");
            source.Undo(); await Task.Delay(30);
            if (source.Text != original) throw new Exception("Comment was not one Undo");
            source.Redo(); await Task.Delay(30);
            if (source.Text != commented) throw new Exception("Comment Redo failed");
            source.SelectionStart = 0; source.SelectionEnd = commented.IndexOf("third", StringComparison.Ordinal);
            Invoke("CodeLineComment"); await Task.Delay(30);
            if (source.Text != original) throw new Exception("Toggle comment did not restore original lines");
            source.SelectionStart = 0; source.SelectionEnd = third;
            Invoke("CodeLineIndent"); await Task.Delay(30);
            string indented = "      first😀\r\n    \tsecond\nthird\r\nfourth";
            if (source.Text != indented) throw new Exception("Indent touched the next line or separators");
            source.SelectionStart = 0; source.SelectionEnd = indented.IndexOf("third", StringComparison.Ordinal);
            Invoke("CodeLineOutdent"); await Task.Delay(30);
            if (source.Text != original || File.ReadAllText(path) != original) throw new Exception("Outdent changed unrelated source");
            source.CaretIndex = source.SelectionStart = source.SelectionEnd = original.Length;
            Invoke("CodeLineComment"); await Task.Delay(30);
            if (source.Text != original[..^6] + "// fourth" || source.SelectionStart != source.SelectionEnd || source.CaretIndex != source.Text.Length)
                throw new Exception("Single current-line edit lost caret or text");
            source.Undo(); await Task.Delay(30);
            if (source.Text != original) throw new Exception("Current-line comment Undo failed");
            if (CSharpSourceLineEdit.Prepare(new string('a', CSharpSourceCheck.MaxSourceBytes), 0, 0, CSharpSourceLineEdit.Action.Indent) is not null ||
                CSharpSourceLineEdit.Prepare("", 0, 0, CSharpSourceLineEdit.Action.ToggleComment) is not null)
                throw new Exception("Line tools failed source limit or no-op guard");
            CaptureTestWindow(window, "csharp-line-tools");
        }
        finally
        {
            if (window.IsVisible)
            {
                window.GetVisualDescendants().OfType<Button>().Single(x => Equals(x.Content, EditorLocalization.Get("CodeDiscard")))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); window.Close();
            }
        }
    }

    /// <summary>The draft overview compares actual acquired text and pending buffers, and resumes without writing a file.</summary>
    private async Task VerifyCSharpDraftReviewAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "CSharp draft review");
        string dir = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Scripts");
        string a = Path.Combine(dir, "A.cs"), b = Path.Combine(dir, "B.cs");
        string savedA = "// A saved\r\n", savedB = "// B saved\n";
        File.WriteAllText(a, savedA); File.WriteAllText(b, savedB);
        var window = new ProjectCodeWindow(project, "A.cs"); window.Show();
        T Find<T>(Window w, string name) where T : Control => w.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        void Click(Window w, string name) => Find<Button>(w, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Action(string key) => window.GetVisualDescendants().OfType<Button>().Single(x => Equals(x.Content, EditorLocalization.Get(key)));
        var source = Find<TextBox>(window, "CodeSource"); var files = Find<ComboBox>(window, "CodeFiles");
        try
        {
            await Task.Delay(100); string draftA = savedA + "// unsaved A", draftB = savedB + "// unsaved B";
            source.Text = draftA; files.SelectedItem = "B.cs"; Action("CodeOpen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); source.Text = draftB; await Task.Delay(50);
            Click(window, "CodeDraftReviewOpen"); CSharpDraftsWindow? dialog = null;
            for (int i = 0; i < 100 && dialog is null; i++) { dialog = window.OwnedWindows.OfType<CSharpDraftsWindow>().FirstOrDefault(w => w.IsVisible); if (dialog is null) await Task.Delay(20); }
            if (dialog is null) throw new Exception("Draft overview did not open");
            var list = Find<ListBox>(dialog, "CodeDraftsList"); var rows = list.Items.OfType<CSharpDraftReview>().ToArray();
            if (rows.Length != 2 || rows[0].Name != "B.cs" || !rows[0].Active || rows[1].Name != "A.cs" || rows[1].Active)
                throw new Exception("Draft overview did not identify exact active and inactive buffers");
            list.SelectedItem = rows[1]; await Task.Delay(40);
            if (Find<TextBox>(dialog, "CodeDraftOriginal").Text != savedA || Find<TextBox>(dialog, "CodeDraftPending").Text != draftA)
                throw new Exception("Draft comparison did not show exact acquired and pending text");
            CaptureTestWindow(dialog, "csharp-draft-review");
            File.WriteAllText(a, "// external changed\n"); Click(dialog, "CodeDraftResume"); await Task.Delay(80);
            if (source.Text != draftA || File.ReadAllText(b) != savedB) throw new Exception("Draft review did not resume exact private buffer");
            Action("ButtonSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(50);
            if (File.ReadAllText(a) != "// external changed\n" || source.Text != draftA || Find<TextBlock>(window, "CodeStatus").Text != EditorLocalization.Get("CodeChanged"))
                throw new Exception("Draft navigation bypassed external revision protection");
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.OfType<CSharpDraftsWindow>().ToArray()) if (dialog.IsVisible) dialog.Close();
            for (int i = 0; i < 4 && window.IsVisible; i++) { Action("CodeDiscard").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); window.Close(); await Task.Delay(30); }
        }
    }

    /// <summary>Exercise the actual local compiler and active/inactive buffers without running user code.</summary>
    private async Task VerifyCSharpSourceCheckAsync(DirectoryInfo root)
    {
        await TraceAuthoringSmokeStageAsync(nameof(VerifyCSharpSourceFindAsync), () => VerifyCSharpSourceFindAsync(root));
        await TraceAuthoringSmokeStageAsync(nameof(VerifyCSharpProjectSearchAsync), () => VerifyCSharpProjectSearchAsync(root));
        await TraceAuthoringSmokeStageAsync(nameof(VerifyCSharpLineEditAsync), () => VerifyCSharpLineEditAsync(root));
        await TraceAuthoringSmokeStageAsync(nameof(VerifyCSharpDraftReviewAsync), () => VerifyCSharpDraftReviewAsync(root));
        await TraceAuthoringSmokeStageAsync(nameof(VerifyCSharpExactSourceSaveAsync), () => VerifyCSharpExactSourceSaveAsync(root));
        await TraceAuthoringSmokeStageAsync(nameof(VerifyCSharpStarterTemplatesAsync), () => VerifyCSharpStarterTemplatesAsync(root));
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 600; ++i) { if (done()) return; await Task.Delay(50); }
            throw new Exception(error);
        }

        // The clickable list accepts only exact checked filenames/positions and keeps mapped/raw
        // diagnostics non-navigable. UTF-16 offsets include CRLF, LF and surrogate pairs.
        var positionFixture = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["A.cs"] = "one\r\ntwo\n😀x\n"
        };
        var locationFixture = CSharpDiagnosticNavigation.Read("""
            A.cs(2,2): error CS1525: token
            A.cs(2,2): error CS1525: token
            A.cs(3,3): warning CS0168: unused
            A.cs(2,9): error CS1525: out of line
            A.cs(999,1): error CS1525: out of file
            ../A.cs(1,1): error CS1525: outside
            B.cs(1,1): error CS1525: unchecked
            A.cs(0,1): error CS1525: invalid
            """, positionFixture);
        if (locationFixture.Length != 2 || locationFixture[0].Offset != 6 || locationFixture[1].Offset != 11 ||
            CSharpDiagnosticNavigation.Read("A.cs(1,1): error CS1525: mapped",
                new Dictionary<string, string> { ["A.cs"] = "#line 1 \"A.cs\"\nclass A {}" }).Length != 0 ||
            CSharpDiagnosticNavigation.Read(string.Join("\n", Enumerable.Range(1, 150)
                .Select(i => $"A.cs(1,1): error CS1525: {i}")), positionFixture).Length != CSharpDiagnosticNavigation.MaxLocations)
            throw new Exception("Compiler diagnostic locations accepted invalid, external, mapped or unbounded positions.");
        string marker = Path.Combine(root.FullName, "compiler-must-not-run.marker");
        var project = await _projectService.CreateAsync(root.FullName, "CSharp Check");
        string directory = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Scripts")).FullName;
        string valid = """
            using ProjectForge.GameSdk;
            namespace Game;
            public abstract class BaseBehaviour : GameBehaviour {}
            public sealed class CheckedBehaviour : BaseBehaviour { protected override void OnStart() { Helper.Run(); } }
            public sealed class SecondBehaviour : GameBehaviour {}
            internal sealed class InternalBehaviour : GameBehaviour {}
            public abstract class AbstractBehaviour : GameBehaviour {}
            public sealed class GenericBehaviour<T> : GameBehaviour {}
            public sealed class NoDefaultBehaviour : GameBehaviour { public NoDefaultBehaviour(int value) {} }
            public sealed class PrivateDefaultBehaviour : GameBehaviour { private PrivateDefaultBehaviour() {} }
            public class Outer { public sealed class NestedBehaviour : GameBehaviour {} }
            public class NotBehaviour {}
            """;
        string helper = "using System.Runtime.CompilerServices;\nnamespace Game { public static class Helper { public static void Run() {} " +
            "[ModuleInitializer] public static void Init() { System.IO.File.WriteAllText(" + System.Text.Json.JsonSerializer.Serialize(marker) + ", \"unexpected\"); } } } " +
            "namespace Other { public sealed class CheckedBehaviour : ProjectForge.GameSdk.GameBehaviour {} }";
        string mainFile = Path.Combine(directory, "CheckedBehaviour.cs"), helperFile = Path.Combine(directory, "Helper.cs");
        File.WriteAllText(mainFile, valid); File.WriteAllText(helperFile, helper);
        if (CSharpSourceCheck.FindCompiler([Path.Combine(root.FullName, "no-sdk")]) is not null ||
            CSharpSourceCheck.ValidSources([new("../Escape.cs", "class Escape {}")]) ||
            CSharpSourceCheck.ValidSources([new("A.cs", ""), new("a.cs", "")]) ||
            CSharpSourceCheck.ValidSources([new("Large.cs", new string('x', CSharpSourceCheck.MaxSourceBytes + 1))]))
            throw new Exception("Compiler source bounds or SDK detection failed.");
        using (var cancellation = new CancellationTokenSource())
        {
            cancellation.Cancel();
            if ((await CSharpSourceCheck.CheckAsync([new("A.cs", "")], cancellation.Token)).Status != CSharpCheckStatus.Cancelled)
                throw new Exception("Cancelled C# check was not cancelled.");
        }

        var window = new ProjectCodeWindow(project, "CheckedBehaviour.cs");
        var task = window.ShowDialog(this);
        try
        {
            var files = Find<ComboBox>(window, "CodeFiles");
            var source = Find<TextBox>(window, "CodeSource");
            var check = Find<Button>(window, "CodeCheckButton");
            var diagnostics = Find<TextBox>(window, "CodeCheckDiagnostics");
            var locations = Find<ComboBox>(window, "CodeDiagnosticLocations");
            var jump = Find<Button>(window, "CodeDiagnosticGo");
            var open = window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, EditorLocalization.Get("CodeOpen")));
            async Task Check(string expected)
            {
                Click(check);
                for (int i = 0; i < 600; ++i)
                {
                    if (check.IsEnabled && diagnostics.Text?.Contains(expected, StringComparison.Ordinal) == true) return;
                    await Task.Delay(50);
                }
                throw new Exception("Actual compiler did not report " + expected + ": " + diagnostics.Text);
            }
            await Check(EditorLocalization.Get("CodeCheckPass"));
            string[] ExpectedNames = ["Game.CheckedBehaviour", "Game.SecondBehaviour", "Other.CheckedBehaviour"];
            void CheckCatalogue()
            {
                string text = diagnostics.Text ?? "";
                string[] listed = text.Split('\n').Where(line => line.StartsWith("Game.", StringComparison.Ordinal) || line.StartsWith("Other.", StringComparison.Ordinal)).ToArray();
                if (!listed.SequenceEqual(ExpectedNames) || !text.Contains(EditorLocalization.Format("CodeCheckBehaviours", ExpectedNames.Length), StringComparison.Ordinal))
                    throw new Exception("Compiler metadata catalogue returned wrong behaviour candidates: " + text);
            }
            CheckCatalogue();
            if (File.Exists(marker) || Directory.GetFiles(directory).Length != 2)
                throw new Exception("Compiler executed code or wrote a project artifact.");
            // The currently edited file and a staged background buffer are checked without saving either.
            files.SelectedItem = "Helper.cs"; Click(open);
            string badHelper = "namespace Game;\r\npublic static class Helper { public static void Run() { int x = ; } }";
            source.Text = badHelper;
            files.SelectedItem = "CheckedBehaviour.cs"; Click(open);
            string unsavedMain = valid + "\n// retained active draft";
            source.Text = unsavedMain;
            await Check(EditorLocalization.Get("CodeCheckError"));
            if (diagnostics.Text?.Contains("Helper.cs") != true || diagnostics.Text.Contains("CS") != true ||
                diagnostics.Text.Contains("Game.CheckedBehaviour", StringComparison.Ordinal) ||
                File.ReadAllText(mainFile) != valid || File.ReadAllText(helperFile) != helper)
                throw new Exception("Compiler ignored the background draft or changed saved source.");
            var helperLocation = locations.Items.OfType<CSharpDiagnosticLocation>()
                .Single(x => x.FileName == "Helper.cs" && x.Code == "CS1525");
            locations.SelectedItem = helperLocation;
            if (!jump.IsEnabled || helperLocation.Line != 2 ||
                helperLocation.Offset != badHelper.IndexOf(';', badHelper.IndexOf('=')))
                throw new Exception("Actual compiler diagnostic position did not match the inactive buffer.");
            Click(jump);
            if (!Equals(files.SelectedItem, "Helper.cs") || source.Text != badHelper ||
                source.CaretIndex != helperLocation.Offset || File.ReadAllText(helperFile) != helper ||
                File.ReadAllText(mainFile) != valid)
                throw new Exception("Diagnostic jump did not preserve the checked draft/source files.");
            CaptureTestWindow(window, "csharp-diagnostic-navigation");
            source.Text = helper;
            await Until(() => !jump.IsEnabled && diagnostics.Text?.Contains(EditorLocalization.Get("CodeCheckStale")) == true,
                "Editing did not disable stale navigation.");
            Click(jump);
            if (source.Text != helper) throw new Exception("Stale diagnostic jump changed the source.");
            files.SelectedItem = "CheckedBehaviour.cs"; Click(open);
            if (source.Text != unsavedMain) throw new Exception("Diagnostic jump lost the active draft.");
            source.Text = valid + "\n#error editor_check_fixture";
            await Until(() => diagnostics.Text?.Contains(EditorLocalization.Get("CodeCheckStale")) == true, "Prior compiler result did not become historical after editing.");
            await Check(EditorLocalization.Get("CodeCheckError"));
            if (diagnostics.Text?.Contains("editor_check_fixture") != true || File.ReadAllText(mainFile) != valid)
                throw new Exception("Compiler ignored the active unsaved buffer.");
            var mainLocation = locations.Items.OfType<CSharpDiagnosticLocation>().First(x => x.FileName == "CheckedBehaviour.cs");
            locations.SelectedItem = mainLocation;
            if (!jump.IsEnabled) throw new Exception("Fresh active-buffer error is not navigable.");
            int caretBefore = source.CaretIndex;
            File.WriteAllText(helperFile, helper + "\n// external modification");
            try
            {
                Click(jump);
                if (jump.IsEnabled || source.CaretIndex != caretBefore || source.Text != valid + "\n#error editor_check_fixture" ||
                    diagnostics.Text?.Contains(EditorLocalization.Get("CodeCheckStale")) != true)
                    throw new Exception("External source revision did not invalidate navigation.");
            }
            finally { File.WriteAllText(helperFile, helper); }
            source.Text = valid;
            await Check(EditorLocalization.Get("CodeCheckPass"));
            CheckCatalogue();
            await Task.Delay(150);
            if (diagnostics.Text?.Contains(EditorLocalization.Get("CodeCheckStale")) == true)
                throw new Exception("Fresh compiler result falsely reports a stale snapshot.");
            if (File.Exists(marker) || Directory.GetFiles(directory).Length != 2)
                throw new Exception("Successful recheck executed source or created output in the project.");
            CaptureTestWindow(window, "csharp-source-check");
            // Metadata inspection is bounded and deterministic; a compiled plain class is not a behaviour.
            var noCandidates = await CSharpSourceCheck.CheckAsync([new("Plain.cs", "public class Plain {}")], CancellationToken.None);
            if (noCandidates.Status != CSharpCheckStatus.Success || noCandidates.TrialAssembly is not null || noCandidates.Behaviours is not { Complete: true, Names.Length: 0 })
                throw new Exception("Plain C# was incorrectly catalogued as bindable.");
            var crowded = "using ProjectForge.GameSdk; namespace Lots; " + string.Join("\n", Enumerable.Range(0, CSharpBehaviourCatalog.MaxNames + 2).Reverse()
                .Select(i => $"public class B{i:D3} : GameBehaviour {{}}"));
            var crowdedResult = await CSharpSourceCheck.CheckAsync([new("Lots.cs", crowded)], CancellationToken.None);
            if (crowdedResult.Status != CSharpCheckStatus.Success || crowdedResult.Behaviours is not { Complete: false } bounded ||
                !bounded.Names.SequenceEqual(Enumerable.Range(0, CSharpBehaviourCatalog.MaxNames).Select(i => $"Lots.B{i:D3}")))
                throw new Exception("Metadata catalogue limit or deterministic sorting failed.");
        }
        finally
        {
            if (window.IsVisible)
            {
                // Both drafts have been restored; close normally. In a failed smoke, report the failure
                // without waiting on the editor's ordinary unsaved-draft confirmation.
                window.Close();
            }
            if (!window.IsVisible) await task;
        }
        await VerifyCSharpBehaviourTrialAsync(root);
        await VerifyCSharpBindingInspectorAsync(root);
        await VerifyCSharpBoundPreviewAsync(root);
        await VerifyCSharpExportDiagnosticsAsync(root);
        // Canonical automatic Windows CI runs this identical consent/compile/play fixture again with the
        // real published runtime and mandatory Game.exe marker. Keep it here for manual and specialist runs.
        if (Environment.GetEnvironmentVariable("FORGE_TEST_PACKAGED_EXPORT_FOLLOWS") == "1")
        {
            Console.WriteLine("[Проверка окна] Сквозной C# экспорт: выполнит обязательная проверка настоящего пакета");
            Console.Out.Flush();
        }
        else await VerifyCSharpExportAsync(root);
    }


    /// <summary>Real inspector assignment, draft status and exact/fallback source navigation without executing code.</summary>
    private async Task VerifyCSharpBindingInspectorAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        async Task<T> Open<T>(Button button) where T : Window
        {
            Click(button);
            for (int i = 0; i < 500; i++)
            {
                if (OwnedWindows.OfType<T>().SingleOrDefault(w => w.IsVisible) is { } window) return window;
                await Task.Delay(20);
            }
            throw new Exception("Binding UX dialog did not open: " + StatusText.Text);
        }
        async Task Closed(Window window)
        {
            window.Close();
            for (int i = 0; i < 250 && (window.IsVisible || _bindingBusy); i++) await Task.Delay(20);
            if (window.IsVisible || _bindingBusy) throw new Exception("Binding UX dialog did not close.");
        }

        var project = await _projectService.CreateAsync(root.FullName, "Binding inspector UX");
        string directory = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Scripts")).FullName;
        string marker = Path.Combine(root.FullName, "binding-inspector-must-not-run.marker");
        string file = Path.Combine(directory, "DifferentFile.cs");
        string code = """
            using ProjectForge.GameSdk;
            namespace Game;
            public sealed class BoundMover : GameBehaviour
            {
                protected override void OnStart() { System.IO.File.WriteAllText(MARKER, "unexpected"); }
            }
            """.Replace("MARKER", System.Text.Json.JsonSerializer.Serialize(marker), StringComparison.Ordinal);
        File.WriteAllText(file, code);
        string other = Path.Combine(directory, "Other.cs");
        File.WriteAllText(other, "namespace Game; public sealed class Other {}");
        var sources = ProjectService.ReadSavedCSharpSources(project);
        if (CSharpBindingSourceNavigation.Resolve("Game.BoundMover", sources)?.Name != "DifferentFile.cs" ||
            CSharpBindingSourceNavigation.Resolve("Game.BoundMover", [new("BoundMover.cs", "namespace Other; public class BoundMover {}")]) is not null ||
            CSharpBindingSourceNavigation.Resolve("Game.BoundMover", [new("A.cs", "// namespace Game; class BoundMover {}")]) is not null ||
            CSharpBindingSourceNavigation.Resolve("Game.BoundMover", [new("A.cs", "namespace Game; public partial class BoundMover {}")]) is not null ||
            CSharpBindingSourceNavigation.Resolve("Game.BoundMover", [new("A.cs", "#if X\nnamespace Game; class BoundMover {}\n#endif")]) is not null ||
            CSharpBindingSourceNavigation.Resolve("Game.BoundMover", [new("A.cs", "namespace Game; class Parent { class BoundMover {} }")]) is not null)
            throw new Exception("Source navigation guessed a declaration or trusted the filename.");

        // A serialized Windows path contains a literal backslash-U, not eight hex digits.
        // Exercise the same source regardless of the operating system running the smoke.
        string windowsSource = code.Replace(System.Text.Json.JsonSerializer.Serialize(marker),
            System.Text.Json.JsonSerializer.Serialize(@"C:\Users\Local\binding.marker"), StringComparison.Ordinal);
        if (CSharpBindingSourceNavigation.Resolve("Game.BoundMover", [new("DifferentFile.cs", windowsSource)])?.Name != "DifferentFile.cs" ||
            CSharpBindingSourceNavigation.Resolve("Game.BoundMover",
                [new("DifferentFile.cs", windowsSource), new("B.cs", @"namespace Game; public class BoundM\u006Fver {}")]) is not null ||
            CSharpBindingSourceNavigation.Resolve("Game.BoundMover",
                [new("DifferentFile.cs", windowsSource), new("B.cs", @"namespace Game; public class BoundM\U0000006Fver {}")]) is not null)
            throw new Exception("Source navigation confused a Windows path with an escaped identifier or missed a competing Unicode declaration.");

        await ShowProjectAsync(project);
        if (CSharpBindingPanel.IsVisible) throw new Exception("No selection presented a binding.");
        OnAddObjectClick(this, new RoutedEventArgs());
        Guid id = _selectedEntityId!.Value;
        if (!await SaveCurrentAsync()) throw new Exception("Binding UX fixture save failed.");
        if (!CSharpBindingPanel.IsVisible || CSharpBindingClass.Text != EditorLocalization.Get("BoundInspectorNone") ||
            !AttachCSharpScript.IsEnabled || OpenBoundCSharpSource.IsVisible)
            throw new Exception("Unbound inspector state incorrect.");
        var picker = await Open<CSharpBindingWindow>(AttachCSharpScript);
        var classSearch=Find<TextBox>(picker,"BoundClassSearch");
        var classPicker=Find<ComboBox>(picker,"BoundClassPicker");
        var assign=Find<Button>(picker,"BoundApply");
        classSearch.Text="not-a-checked-class";
        await Task.Delay(40);
        if(classPicker.Items.Count!=0 || classPicker.SelectedItem is not null || assign.IsEnabled)
            throw new Exception("Class filter retained a nonmatching choice.");
        classSearch.Text="game mover";
        await Task.Delay(40);
        if(!classPicker.Items.OfType<string>().SequenceEqual(new[]{"Game.BoundMover"}) || classPicker.SelectedItem is not null || assign.IsEnabled)
            throw new Exception("Class filter silently selected or mismatched a checked name.");
        classPicker.SelectedItem="Game.BoundMover";
        classSearch.Text="Game";
        await Task.Delay(40);
        if(classPicker.SelectedItem as string!="Game.BoundMover" || !assign.IsEnabled ||
           Find<SelectableTextBlock>(picker,"BoundClassDetail").Text?.Contains("Game.BoundMover")!=true || File.Exists(marker))
            throw new Exception("Class filter lost exact selection or executed source.");
        await Task.Delay(40);
        Click(Find<Button>(picker, "BoundApply"));
        for (int i = 0; i < 250 && _bindingBusy; i++) await Task.Delay(20);
        if (_bindingBusy || CSharpBindingClass.Text != "Game.BoundMover" ||
            CSharpBindingState.Text?.Contains(EditorLocalization.Get("BoundInspectorDraft")) != true ||
            !OpenBoundCSharpSource.IsEnabled || !HasChanges || File.Exists(marker))
            throw new Exception("Inspector failed to display the actual authored draft.");
        var draft = _currentScene!;
        if (!ToggleCSharpGraphBridge.IsEnabled) throw new Exception("Opt-in graph bridge unavailable.");
        Click(ToggleCSharpGraphBridge);
        if (SceneCSharpBehaviour.Read(_currentScene!.Entities.Single()) is not { GraphBridge: true } || File.Exists(marker))
            throw new Exception("Bridge opt-in did not author an explicit value or executed source.");
        MoveHistory(false);
        if (!ReferenceEquals(draft, _currentScene) || SceneCSharpBehaviour.Read(_currentScene!.Entities.Single()) is not { GraphBridge: false })
            throw new Exception("Bridge opt-in undo did not restore old version.");
        CaptureEditorView("csharp-binding-inspector");
        MoveHistory(false);
        if (CSharpBindingClass.Text != EditorLocalization.Get("BoundInspectorNone") || OpenBoundCSharpSource.IsVisible || HasChanges)
            throw new Exception("Binding inspector did not follow Undo.");
        MoveHistory(true);
        if (CSharpBindingClass.Text != "Game.BoundMover" || !ReferenceEquals(draft, _currentScene) || !HasChanges)
            throw new Exception("Binding inspector did not follow Redo.");

        // Navigation does not compile or save the dirty scene; exact declaration filename may differ from class.
        var codeWindow = await Open<ProjectCodeWindow>(OpenBoundCSharpSource);
        if (Find<ComboBox>(codeWindow, "CodeFiles").SelectedItem as string != "DifferentFile.cs" ||
            Find<TextBox>(codeWindow, "CodeSource").Text != code)
            throw new Exception("Binding source navigation did not open the exact declaration.");
        await Closed(codeWindow);
        if (!ReferenceEquals(draft, _currentScene) || !HasChanges || File.Exists(marker))
            throw new Exception("Source navigation changed scene draft or executed code.");

        // A competing occurrence cannot be guessed; show the list with no pre-opened buffer.
        File.WriteAllText(other, "// BoundMover may be referenced or declared elsewhere");
        codeWindow = await Open<ProjectCodeWindow>(OpenBoundCSharpSource);
        if (Find<ComboBox>(codeWindow, "CodeFiles").SelectedIndex != -1 ||
            !string.IsNullOrEmpty(Find<TextBox>(codeWindow, "CodeSource").Text))
            throw new Exception("Ambiguous binding source was guessed.");
        await Closed(codeWindow);
        File.WriteAllText(other, "namespace Game; public sealed class Other {}");

        if (!await SaveCurrentAsync() || CSharpBindingState.Text?.Contains(EditorLocalization.Get("BoundInspectorSaved")) != true)
            throw new Exception("Binding inspector did not refresh after checked save.");
        OnViewStateClick(LockButton, new RoutedEventArgs());
        if (AttachCSharpScript.IsEnabled || !OpenBoundCSharpSource.IsEnabled ||
            CSharpBindingState.Text?.Contains(EditorLocalization.Get("BoundInspectorLocked")) != true)
            throw new Exception("Locked binding did not preserve protected state and read-only navigation.");
        OnViewStateClick(LockButton, new RoutedEventArgs());
        RememberScene();
        _currentScene = _currentScene! with { Entities = _currentScene!.Entities.Select(e => e.Id == id ? e with { Enabled = false } : e).ToArray() };
        RefreshHierarchy(id);
        if (CSharpBindingClass.Text != "Game.BoundMover" || CSharpBindingState.Text?.Contains(EditorLocalization.Get("BoundEligible")) != true ||
            !AttachCSharpScript.IsEnabled)
            throw new Exception("Ineligible bound object hid the removal route.");
        MoveHistory(false);
        EditorLocalization.Apply("en"); RefreshHierarchy(id);
        if (CSharpBindingState.Text?.Contains("Binding saved in scene.") != true ||
            OpenBoundCSharpSource.Content?.ToString() != "Open C# source…")
            throw new Exception("Binding inspector English localization missing.");
        EditorLocalization.Apply("ru"); RefreshHierarchy(id);
        RefreshHierarchy();
        if (CSharpBindingPanel.IsVisible || OpenBoundCSharpSource.IsEnabled)
            throw new Exception("Cleared selection retained a stale binding inspector.");
        if (File.Exists(marker) || File.ReadAllText(file) != code || HasChanges)
            throw new Exception("Binding inspector changed source or ran code.");
        // The same reviewed class picker can now add a metadata-only binding to the entire free group.
        OnAddObjectClick(this,new RoutedEventArgs()); Guid firstFree=_selectedEntityId!.Value;
        OnAddObjectClick(this,new RoutedEventArgs()); Guid secondFree=_selectedEntityId!.Value;
        if(!await SaveCurrentAsync())throw new Exception("Group binding fixture save failed.");
        var groupBefore=_currentScene!;
        byte[] groupSceneBytes=File.ReadAllBytes(groupBefore.SceneFilePath);
        var groupIds=new[]{firstFree,secondFree};
        RefreshHierarchy(selectionIds:[id,firstFree]);
        if(GroupBindingButton.IsEnabled||GroupBindingMenu.IsEnabled)throw new Exception("Group binding could replace a saved class.");
        RefreshHierarchy(selectionIds:groupIds);
        _fixedObjects.Add(firstFree);RefreshHierarchy(selectionIds:groupIds);
        if(GroupBindingButton.IsEnabled||GroupBindingMenu.IsEnabled)throw new Exception("Group binding enabled for locked selection.");
        _fixedObjects.Remove(firstFree);RefreshHierarchy(selectionIds:groupIds);
        _hiddenObjects.Add(firstFree);RefreshHierarchy(selectionIds:groupIds);
        if(GroupBindingButton.IsEnabled||GroupBindingMenu.IsEnabled)throw new Exception("Group binding enabled for hidden selection.");
        _hiddenObjects.Remove(firstFree);RefreshHierarchy(selectionIds:groupIds);
        if(!GroupBindingButton.IsEnabled||!GroupBindingMenu.IsEnabled)throw new Exception("Group class assignment unavailable.");
        picker=await Open<CSharpBindingWindow>(GroupBindingButton);
        var targets=Find<TextBox>(picker,"GroupBindingTargets");
        if(groupIds.Any(target=>!targets.Text!.Contains(target.ToString("D")))||
           targets.Text!.Contains(id.ToString("D"))||Find<Button>(picker,"BoundApply").IsEnabled)
            throw new Exception("Group assignment omitted identity or chose a class without review.");
        Find<ComboBox>(picker,"BoundClassPicker").SelectedItem="Game.BoundMover";
        File.WriteAllText(other,"namespace Game; public sealed class Changed {}");
        Click(Find<Button>(picker,"BoundApply"));
        for(int i=0;i<250&&_bindingBusy;i++)await Task.Delay(20);
        if(_bindingBusy||!ReferenceEquals(groupBefore,_currentScene)||HasChanges||File.Exists(marker))
            throw new Exception("Group class assignment accepted changed sources.");
        File.WriteAllText(other,"namespace Game; public sealed class Other {}");
        picker=await Open<CSharpBindingWindow>(GroupBindingButton);
        Find<TextBox>(picker,"BoundClassSearch").Text="BoundMover";
        await Task.Delay(40);
        Find<ComboBox>(picker,"BoundClassPicker").SelectedItem="Game.BoundMover";
        await Task.Delay(40);
        CaptureTestWindow(picker,"csharp-group-binding-picker");
        Click(Find<Button>(picker,"BoundApply"));
        for(int i=0;i<250&&_bindingBusy;i++)await Task.Delay(20);
        var groupAfter=_currentScene!;
        if(_bindingBusy||!HasChanges||!SelectedIds().ToHashSet().SetEquals(groupIds)||
           !groupIds.All(target=>SceneCSharpBehaviour.Read(groupAfter.Entities.Single(e=>e.Id==target)) is
                {ClassName:"Game.BoundMover",Parameters:null,GraphBridge:false})||
           !ReferenceEquals(groupBefore.Entities.Single(e=>e.Id==id),groupAfter.Entities.Single(e=>e.Id==id))||
           !File.ReadAllBytes(groupBefore.SceneFilePath).SequenceEqual(groupSceneBytes)||File.Exists(marker))
            throw new Exception("Group class assignment was not one complete metadata-only edit.");
        MoveHistory(false);
        if(!ReferenceEquals(groupBefore,_currentScene)||HasChanges)throw new Exception("Group assignment undo did not restore all targets.");
        MoveHistory(true);
        if(!ReferenceEquals(groupAfter,_currentScene)||!await SaveCurrentAsync())throw new Exception("Group assignment redo/save failed.");
        await ShowProjectAsync(_currentProject!);
        if(!groupIds.All(target=>SceneCSharpBehaviour.Read(_currentScene!.Entities.Single(e=>e.Id==target)) is
                {ClassName:"Game.BoundMover",Parameters:null,GraphBridge:false})||File.Exists(marker)||
            File.ReadAllText(file)!=code||HasChanges)
            throw new Exception("Group binding failed persistence or executed source.");
        Console.WriteLine("C# binding inspector: actual assignment, group add-only, undo/redo, draft/saved/locked/ineligible, exact/fallback source, RU/EN and no execution PASS.");
    }

    /// <summary>Prove the trial requires explicit approval, executes only in a real subprocess,
    /// shares actual graph state, and never modifies normal scene/source files.</summary>
    private async Task VerifyCSharpBehaviourTrialAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string reason)
        {
            for (int attempt = 0; attempt < 600; attempt++) { if (done()) return; await Task.Delay(50); }
            throw new Exception(reason);
        }

        EditorLocalization.Apply("ru");
        var project = await _projectService.CreateAsync(root.FullName, "CSharp Trial");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var target = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Испытатель" },
            new ForgeTransform2D(10, 20, 0, 1, 1));
        SceneCSharpBehaviour.TryParseParameters("Increment=2", out var trialParams);
        var disabled = target with { Id = Guid.NewGuid(), Name = "Disabled", Enabled = false };
        var body = SceneBox2D.Write(target with { Id = Guid.NewGuid(), Name = "Physical" }, new SceneBox2D(4,4));
        target = SceneCSharpBehaviour.Write(target, new("Game.TrialBehaviour", trialParams));
        scene = scene with { Entities = [target, disabled, body] };
        await _projectService.SaveSceneAsync(project, scene);
        // Visual graph increments the same shared key each fixed tick. C# independently reads and
        // changes it by two. Starting value 5 is authored by the graph; OnCreate sets it to 8.
        var draft = SceneGraphDraft.Create("Trial shared graph", []);
        Guid count = draft.AddVariable("Count", 5);
        var start = draft.Document.Nodes.Single(n => n.NodeTypeId == ProjectForge.VisualLogic.GraphNodeTypes.Start).Id;
        var message = draft.Document.Nodes.Single(n => n.NodeTypeId == ProjectForge.VisualLogic.GraphNodeTypes.Message).Id;
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == ProjectForge.VisualLogic.GraphNodeTypes.End).Id;
        var store = draft.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.StoreSessionInt, 350, 50);
        draft.SetProperties(store, "Trial.Score", count, 0);
        draft.Connect(start, "out", store); draft.Connect(store, "out", message);
        var timer = draft.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.Timer, 0, 500);
        draft.SetProperties(timer, "", null, 1, repeat: true);
        var load = draft.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.LoadSessionInt, 300, 500);
        draft.SetProperties(load, "Trial.Score", count, 0);
        var add = draft.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.AddInt, 600, 500);
        draft.SetProperties(add, "", count, 1);
        var write = draft.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.StoreSessionInt, 900, 500);
        draft.SetProperties(write, "Trial.Score", count, 0);
        draft.Connect(timer, "out", load); draft.Connect(load, "out", add); draft.Connect(add, "out", write); draft.Connect(write, "out", end);
        await ProjectService.SaveSceneGraphAsync(project, scene, draft.Document, null);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        string sourcePath = Path.Combine(directory, "Scripts", "Trial.cs");
        string markerPath = Path.Combine(root.FullName, "explicit-trial-marker.txt");
        string sourceText = """
            using ProjectForge.GameSdk;
            using System.Runtime.CompilerServices;
            namespace Game;
            public static class TrialMarker
            {
                [ModuleInitializer]
                public static void Mark() => System.IO.File.WriteAllText(MARKER_PATH, System.Environment.ProcessId.ToString());
            }
            public sealed class TrialBehaviour : GameBehaviour
            {
                protected override void OnCreate()
                {
                    if (!World.TryReadSessionInt("Trial.Score", out int value) || value != 5 ||
                        !World.TryWriteSessionInt("Trial.Score", 8))
                        throw new System.Exception("graph Start did not run");
                }
                protected override void OnFixedUpdate(float dt)
                {
                    if (!TryReadIntParameter("Increment", out int increment) || increment != 2 ||
                        !World.TryReadSessionInt("Trial.Score", out int value) ||
                        !World.TryWriteSessionInt("Trial.Score", value + increment))
                        throw new System.Exception("session unavailable");
                    var pose = Entity.Get<Transform2D>();
                    if (!Entity.TrySet(pose with { X = pose.X + 1 }))
                        throw new System.Exception("native transform unavailable");
                }
            }
            public sealed class FaultProbe : GameBehaviour
            {
                protected override void OnStart() => throw new System.Exception("trial callback fixture");
            }
            public sealed class SlowProbe : GameBehaviour
            {
                protected override void OnStart()
                {
                    while (true) System.Threading.Thread.Sleep(20);
                }
            }
            """.Replace("MARKER_PATH", System.Text.Json.JsonSerializer.Serialize(markerPath), StringComparison.Ordinal);
        File.WriteAllText(sourcePath, sourceText);
        var selection = await CSharpTrialScene.LoadAsync(project.ProjectFilePath);
        if (selection.Targets.Select(entity => entity.Id).Single() != target.Id)
            throw new Exception("Trial allowed disabled or physics-owned targets.");
        var savedManifest = File.ReadAllBytes(project.ProjectFilePath);
        var savedScene = File.ReadAllBytes(selection.Scene.SceneFilePath);
        var graphPath = Path.Combine(directory, ProjectService.SceneGraphRelative(scene.SceneId));
        var savedGraph = File.ReadAllBytes(graphPath);
        var code = new ProjectCodeWindow(project, "Trial.cs");
        var codeTask = code.ShowDialog(this);
        CSharpTrialWindow? dialog = null;
        try
        {
            async Task<CSharpTrialWindow> OpenTrial()
            {
                Click(Find<Button>(code, "CodeTrialButton"));
                await Until(() => Avalonia.Application.Current!.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop &&
                    desktop.Windows.OfType<CSharpTrialWindow>().Any(w => w.IsVisible), "Trial preparation failed to open the consent window.");
                if (Avalonia.Application.Current?.ApplicationLifetime is not Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
                    throw new Exception("Classic desktop lifetime unavailable.");
                return desktop.Windows.OfType<CSharpTrialWindow>().Single(w => w.IsVisible);
            }
            dialog = await OpenTrial();
            var types = Find<ComboBox>(dialog, "TrialTypes");
            var objects = Find<ComboBox>(dialog, "TrialObjects");
            types.SelectedItem = "Game.TrialBehaviour"; objects.SelectedIndex = 0;
            if (Find<Button>(dialog, "TrialRun").IsEnabled || File.Exists(markerPath))
                throw new Exception("Preparing the trial executed code or bypassed opt-in.");
            CaptureTestWindow(dialog, "csharp-trial-consent");
            Click(Find<Button>(dialog, "TrialClose"));
            await Until(() => Find<Button>(code, "CodeTrialButton").IsEnabled, "Cancelled trial did not return to editor.");
            if (File.Exists(markerPath)) throw new Exception("Cancelling the trial executed source.");

            dialog = await OpenTrial();
            Find<ComboBox>(dialog, "TrialTypes").SelectedItem = "Game.TrialBehaviour";
            Find<ComboBox>(dialog, "TrialObjects").SelectedIndex = 0;
            Find<CheckBox>(dialog, "TrialTrust").IsChecked = true;
            string externalSource = Path.Combine(directory, "Scripts", "External.cs");
            try
            {
                File.WriteAllText(externalSource, "namespace Game; public sealed class External {}");
                Click(Find<Button>(dialog, "TrialRun"));
                if (!Find<TextBox>(dialog, "TrialResult").Text!.Contains(EditorLocalization.Get("TrialStale"), StringComparison.Ordinal) ||
                    File.Exists(markerPath))
                    throw new Exception("A stale source review proceeded to execution.");
            }
            finally { File.Delete(externalSource); }
            Click(Find<Button>(dialog, "TrialClose"));
            await Until(() => Find<Button>(code, "CodeTrialButton").IsEnabled, "Stale trial did not return to editor.");

            dialog = await OpenTrial();
            Find<ComboBox>(dialog, "TrialTypes").SelectedItem = "Game.TrialBehaviour";
            Find<ComboBox>(dialog, "TrialObjects").SelectedIndex = 0;
            Find<CheckBox>(dialog, "TrialTrust").IsChecked = true;
            var run = Find<Button>(dialog, "TrialRun");
            if (!run.IsEnabled) throw new Exception("Explicit class, object and trust did not enable trial.");
            Click(run);
            var resultText = Find<TextBox>(dialog, "TrialResult");
            await Until(() => Equals(Find<Button>(dialog, "TrialClose").Content, EditorLocalization.Get("TrialClose")),
                "Trial worker did not finish: " + resultText.Text);
            string result = resultText.Text ?? "";
            if (!result.Contains(EditorLocalization.Get("TrialSuccess"), StringComparison.Ordinal) ||
                !result.Contains("Trial.Score: 5 → 188", StringComparison.Ordinal) ||
                !result.Contains("X=70, Y=20", StringComparison.Ordinal) ||
                !File.Exists(markerPath) || File.ReadAllText(markerPath) == Environment.ProcessId.ToString())
                throw new Exception("Trial did not execute actual graph, SDK and native world in a child: " + result);
            if (run.IsEnabled) throw new Exception("One-use approval was reusable.");
            CaptureTestWindow(dialog, "csharp-trial-result");
            Click(Find<Button>(dialog, "TrialClose"));
            await Until(() => Find<Button>(code, "CodeTrialButton").IsEnabled, "Trial did not return to code editor.");
        }
        finally
        {
            if (dialog?.IsVisible == true) dialog.Close();
            if (code.IsVisible) code.Close();
            if (!code.IsVisible) await codeTask;
        }
        if (!savedManifest.SequenceEqual(File.ReadAllBytes(project.ProjectFilePath)) ||
            !savedScene.SequenceEqual(File.ReadAllBytes(selection.Scene.SceneFilePath)) ||
            !savedGraph.SequenceEqual(File.ReadAllBytes(graphPath)) || File.ReadAllText(sourcePath) != sourceText ||
            Directory.GetFiles(Path.Combine(directory, "Scripts"), "*.dll", SearchOption.AllDirectories).Length != 0)
            throw new Exception("Trial changed project sources, scene, graph, manifest or persisted compiled code.");

        // Test a rejected stale reviewed scene before module initialization, and isolated callback faults.
        var prepared = await CSharpSourceCheck.CheckAsync([new("Trial.cs", sourceText)], CancellationToken.None, prepareTrial: true);
        if (prepared.TrialAssembly is not { } assembly || prepared.Behaviours is not { Complete: true })
            throw new Exception("Trial preparation did not retain the checked artifact.");
        File.Delete(markerPath);
        var oldRequest = CSharpBehaviourTrial.CreateRequest(selection, target.Id, "Game.TrialBehaviour", assembly);
        await _projectService.SaveSceneAsync(project, selection.Scene with { Name = "Externally changed" });
        var rejected = await CSharpBehaviourTrial.RunAsync(oldRequest, assembly, CancellationToken.None);
        if (rejected.Status != CSharpTrialStatus.Rejected || File.Exists(markerPath))
            throw new Exception("Stale scene approval executed code: " + rejected.Status);
        File.WriteAllBytes(selection.Scene.SceneFilePath, savedScene);
        var faultRequest = CSharpBehaviourTrial.CreateRequest(selection, target.Id, "Game.FaultProbe", assembly);
        var fault = await CSharpBehaviourTrial.RunAsync(faultRequest, assembly, CancellationToken.None);
        if (fault.Status != CSharpTrialStatus.Faulted || fault.Diagnostics?.Any(d => d.Contains("trial callback fixture")) != true)
            throw new Exception("Worker failed to isolate an actual callback fault: " + CSharpTrialWindow.Format(fault));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel(); File.Delete(markerPath);
        var cancelResult = await CSharpBehaviourTrial.RunAsync(oldRequest, assembly, cancelled.Token);
        if (cancelResult.Status != CSharpTrialStatus.Cancelled || File.Exists(markerPath))
            throw new Exception("Cancelled worker ran code.");
        var tampered = assembly.ToArray(); tampered[0] ^= 1;
        if ((await CSharpBehaviourTrial.RunAsync(oldRequest, tampered, CancellationToken.None)).Status != CSharpTrialStatus.Rejected ||
            File.Exists(markerPath))
            throw new Exception("A modified exact trial artifact was accepted.");
        var slowRequest = CSharpBehaviourTrial.CreateRequest(selection, target.Id, "Game.SlowProbe", assembly);
        using var activeCancel = new CancellationTokenSource();
        var slowTrial = CSharpBehaviourTrial.RunAsync(slowRequest, assembly, activeCancel.Token);
        try
        {
            bool SlowMarkerWritten()
            {
                try { return int.TryParse(File.ReadAllText(markerPath), out int pid) && pid != Environment.ProcessId; }
                catch (IOException) { return false; }
            }
            await Until(SlowMarkerWritten, "Slow trial did not begin execution.");
            activeCancel.Cancel();
            if ((await slowTrial.WaitAsync(TimeSpan.FromSeconds(5))).Status != CSharpTrialStatus.Cancelled)
                throw new Exception("Active worker cancellation failed.");
            if (!int.TryParse(File.ReadAllText(markerPath), out int workerId) || workerId == Environment.ProcessId)
                throw new Exception("Active cancellation marker did not identify a separate child.");
            try
            {
                using var worker = System.Diagnostics.Process.GetProcessById(workerId);
                if (!worker.HasExited) throw new Exception("Cancelled worker is still running.");
            }
            catch (ArgumentException) { }
        }
        finally { activeCancel.Cancel(); await slowTrial; }
        Console.WriteLine("C# explicit trial: consent, actual child/native 60 ticks, graph-to-C# shared state, callback isolation, stale scene, digest rejection, active cancellation PASS");
    }
    /// <summary>Real authoring, exact saved catalogue, one-use approval, and the same playable window across scene transitions.</summary>
    private async Task VerifyCSharpBoundPreviewAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string reason)
        {
            for (int attempt = 0; attempt < 300; attempt++) { if (done()) return; await Task.Delay(50); }
            throw new Exception(reason);
        }
        static IReadOnlyList<Window> Windows() => Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.Windows.ToArray() : throw new InvalidOperationException("Desktop lifetime required.");
        static T Dialog<T>() where T : Window => Windows().OfType<T>().Single(window => window.IsVisible);
        static bool Visible<T>() where T : Window => Windows().OfType<T>().Any(window => window.IsVisible);

        EditorLocalization.Apply("ru");
        var project = await _projectService.CreateAsync(root.FullName, "CSharp Bound");
        var first = await _projectService.LoadMainSceneAsync(project);
        var second = await _projectService.CreateSceneAsync(project, "Следующая сцена C#");
        var firstObject = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Первый объект" }, new ForgeTransform2D(10,20,0,1,1));
        SceneCSharpBehaviour.TryParseParameters("Target=7", out var targetParams);
        var secondObject = SceneCSharpBehaviour.Write(firstObject with { Id = Guid.NewGuid(), Name = "Второй объект" }, new("Game.SecondBound", targetParams, GraphBridge: true));
        first = first with { Entities = [firstObject] };
        second = second with { Entities = [secondObject] };
        await _projectService.SaveSceneAsync(project, first);
        await _projectService.SaveSceneAsync(project, second);
        var graph = SceneGraphDraft.Create("Bound C# transition", [], [second.SceneId]);
        var timer = graph.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.Timer, 0, 400);
        graph.SetProperties(timer, "", null, 24, repeat: false);
        var travel = graph.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.ChangeScene, 300, 400);
        graph.SetProperties(travel, "", second.SceneId, 0);
        graph.Connect(timer, "out", travel);
        graph.Connect(travel, "out", graph.Document.Nodes.Single(n => n.NodeTypeId == ProjectForge.VisualLogic.GraphNodeTypes.Message).Id);
        await ProjectService.SaveSceneGraphAsync(project, first, graph.Document, null);
        var bridgeGraph = SceneGraphDraft.Create("User bridge in destination", [], sceneEntities: ProjectService.GraphEntities(second),
            behaviourKinds: ProjectService.GraphBehaviourKinds(second));
        Guid ack = bridgeGraph.AddVariable("Ack",0);
        Guid command = bridgeGraph.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.SendBehaviourInt,280,40);
        bridgeGraph.SetProperties(command, ProjectForge.GameSdk.GraphIntEndpointCatalog.UserCommand, secondObject.Id,123);
        var secondStart = bridgeGraph.Document.Nodes.Single(n => n.NodeTypeId == ProjectForge.VisualLogic.GraphNodeTypes.Start).Id;
        var secondMessage = bridgeGraph.Document.Nodes.Single(n => n.NodeTypeId == ProjectForge.VisualLogic.GraphNodeTypes.Message).Id;
        bridgeGraph.Connect(secondStart,"out",command);
        bridgeGraph.Connect(command,"out",secondMessage);
        Guid receipt = bridgeGraph.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.BehaviourIntEvent,0,400);
        bridgeGraph.SetProperties(receipt,ProjectForge.GameSdk.GraphIntEndpointCatalog.UserEvent,secondObject.Id,0,otherEntity:ack);
        Guid storeAck = bridgeGraph.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.StoreSessionInt,280,400);
        bridgeGraph.SetProperties(storeAck,"Bound.Ack",ack,0);
        var endAck = bridgeGraph.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.End,560,400);
        bridgeGraph.Connect(receipt,"out",storeAck); bridgeGraph.Connect(storeAck,"out",endAck);
        await ProjectService.SaveSceneGraphAsync(project, second, bridgeGraph.Document, null);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        string source = Path.Combine(directory, "Scripts", "Bound.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        string firstMarker = Path.Combine(root.FullName, "bound-first.marker"), secondMarker = Path.Combine(root.FullName, "bound-second.marker");
        string code = """
            using ProjectForge.GameSdk;
            namespace Game;
            public sealed class FirstBound : GameBehaviour
            {
                protected override void OnStart()
                {
                    if (!World.TryWriteSessionInt("Bound.Score", 7)) throw new System.Exception("session unavailable");
                    System.IO.File.WriteAllText(FIRST, System.Environment.ProcessId.ToString());
                }
            }
            public sealed class SecondBound : GameBehaviour, IGraphIntSignalReceiver
            {
                private int requested;
                private bool written;
                public bool ReceiveGraphIntSignal(string signal, int value)
                {
                    if (signal != GraphIntEndpointCatalog.UserCommand) return false;
                    requested = value;
                    return TryEmitGraphIntEvent(GraphIntEndpointCatalog.UserEvent, value);
                }
                protected override void OnFixedUpdate(float seconds)
                {
                    if (written || requested != 123 || !World.TryReadSessionInt("Bound.Ack", out var ack) || ack != 123) return;
                    if (!TryReadIntParameter("Target", out int target) || target != 7 ||
                        !World.TryReadSessionInt("Bound.Score", out var score) || score != target) throw new System.Exception("lost shared session or per-object input");
                    System.IO.File.WriteAllText(SECOND, score.ToString()); written=true;
                }
            }
            """.Replace("FIRST", System.Text.Json.JsonSerializer.Serialize(firstMarker), StringComparison.Ordinal)
            .Replace("SECOND", System.Text.Json.JsonSerializer.Serialize(secondMarker), StringComparison.Ordinal);
        File.WriteAllText(source, code);
        var sources = ProjectService.ReadSavedCSharpSources(project);
        string sourceDigest = ProjectService.CSharpSourceDigest(sources);
        if (sourceDigest == ProjectService.CSharpSourceDigest([new("Bound.cs", code + " ")]) ||
            ProjectService.CSharpSourceDigest([new("A.cs", "a"), new("B.cs", "b")]) != ProjectService.CSharpSourceDigest([new("B.cs", "b"), new("A.cs", "a")]) ||
            SceneCSharpBehaviour.IsValidName("../Game.Type") || SceneCSharpBehaviour.IsValidName("Game..Type"))
            throw new Exception("C# binding identity/digest validation failed.");
        await ShowProjectAsync(project);
        if (!await SwitchSceneAsync(() => _projectService.LoadSceneAsync(project, Path.GetFileName(second.SceneFilePath))))
            throw new Exception("Unable to open bridge guard scene.");
        RefreshHierarchy(secondObject.Id);
        var guarded = _currentScene;
        Click(ToggleCSharpGraphBridge);
        await Until(() => !_bindingBusy, "Bridge guard did not finish.");
        if (!ReferenceEquals(guarded, _currentScene) || HasChanges ||
            SceneCSharpBehaviour.Read(_currentScene!.Entities.Single()) is not { GraphBridge: true } ||
            StatusText.Text != EditorLocalization.Get("BoundGraphBridgeReferenced"))
            throw new Exception("Referenced bridge was removed or graph guard did not report blocked edit.");
        if (!await SwitchSceneAsync(() => _projectService.LoadSceneAsync(project, Path.GetFileName(first.SceneFilePath))))
            throw new Exception("Unable to return to source scene.");
        RefreshHierarchy(firstObject.Id);
        Click(AttachCSharpScript);
        await Until(() => Visible<CSharpBindingWindow>(), "C# binding picker did not open.");
        var picker = Dialog<CSharpBindingWindow>();
        Find<ComboBox>(picker, "BoundClassPicker").SelectedItem = "Game.FirstBound";
        if (!Find<Button>(picker, "BoundApply").IsEnabled || File.Exists(firstMarker)) throw new Exception("Binding preparation executed or lost class.");
        CaptureTestWindow(picker, "csharp-binding-picker");
        Click(Find<Button>(picker, "BoundApply"));
        await Until(() => !_bindingBusy, "C# binding did not apply.");
        if (!HasChanges || SceneCSharpBehaviour.Read(_currentScene!.Entities.Single())?.ClassName != "Game.FirstBound" || File.Exists(firstMarker))
            throw new Exception("C# class assignment was not undoable authoring.");
        MoveHistory(false);
        if (SceneCSharpBehaviour.Read(_currentScene!.Entities.Single()) is not null || HasChanges) throw new Exception("C# binding undo failed.");
        MoveHistory(true);
        StartCurrentPreview(null);
        if (Visible<CSharpBoundConsentWindow>() || !HasChanges || File.Exists(firstMarker)) throw new Exception("Unsaved bindings started a preview.");
        if (!await SaveCurrentAsync()) throw new Exception("C# binding save failed.");
        var saved = await _projectService.LoadMainSceneAsync(_currentProject!);
        if (SceneCSharpBehaviour.Read(saved.Entities.Single())?.ClassName != "Game.FirstBound") throw new Exception("C# binding did not round-trip.");
        // Exact project-local field is copied with a fresh entity ID and never stores approval.
        var copied = CopyObjects(saved.Entities).Single();
        if (copied.Id == firstObject.Id || SceneCSharpBehaviour.Read(copied)?.ClassName != "Game.FirstBound")
            throw new Exception("C# binding copy lost class identity.");
        var reviewed = await CSharpBoundProject.LoadAsync(project.ProjectFilePath);
        if (reviewed.Bindings.Length != 2 || reviewed.Bindings.Any(b => b.EntityId == Guid.Empty) ||
            reviewed.Bindings.Single(b => b.EntityId == secondObject.Id).Authored.GraphBridge != true)
            throw new Exception("Saved catalogue did not include both bindings and the exact bridge.");
        var preflight = await ProjectService.InspectGameExportAsync(root.FullName, _currentProject!, saved, false);
        if (preflight.CanExport || preflight.Issues.Count(i => i.Code == "EXPORT_CSHARP_BINDINGS") != 2)
            throw new Exception("Ordinary export silently omitted C# bindings.");
        bool ordinaryRejected = false;
        try { var ordinary = RuntimePreviewWindow.OpenGame(project.ProjectFilePath); ordinary.Close(); }
        catch (InvalidDataException) { ordinaryRejected = true; }
        if (!ordinaryRejected || File.Exists(firstMarker)) throw new Exception("Ordinary game path opened bound source without consent.");

        var originals = Directory.GetFiles(directory, "*", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);
        // F5 must always show explicit unchecked approval. Cancel, then independently stale the reviewed sources.
        StartCurrentPreview(null);
        await Until(() => Visible<CSharpBoundConsentWindow>(), "Bound F5 did not request consent: " + StatusText.Text);
        var consent = Dialog<CSharpBoundConsentWindow>();
        if (Find<Button>(consent, "BoundRun").IsEnabled || File.Exists(firstMarker)) throw new Exception("Bound F5 skipped approval.");
        CaptureTestWindow(consent, "csharp-bound-consent");
        Click(Find<Button>(consent, "BoundClose"));
        await Until(() => !_boundPreviewBusy, "Cancelled bound F5 did not close.");
        StartCurrentPreview(null);
        await Until(() => Visible<CSharpBoundConsentWindow>(), "Second bound consent did not open.");
        consent = Dialog<CSharpBoundConsentWindow>();
        Find<CheckBox>(consent, "BoundTrust").IsChecked = true;
        File.WriteAllText(source, code + " ");
        try
        {
            Click(Find<Button>(consent, "BoundRun"));
            if (Find<TextBox>(consent, "BoundResult").Text != EditorLocalization.Get("BoundStale") || File.Exists(firstMarker))
                throw new Exception("Changed C# sources were executed after review.");
        }
        finally { File.WriteAllText(source, code); }
        Click(Find<Button>(consent, "BoundClose"));
        await Until(() => !_boundPreviewBusy, "Stale bound F5 did not close.");

        if (OperatingSystem.IsWindows())
        {
            // Real apphost and real playable window in Windows CI: only the test build has automatic close.
            string? old = Environment.GetEnvironmentVariable("FORGE_TEST_CSHARP_BOUND_CHILD");
            Environment.SetEnvironmentVariable("FORGE_TEST_CSHARP_BOUND_CHILD", "1");
            try
            {
                StartCurrentPreview(null);
                await Until(() => Visible<CSharpBoundConsentWindow>(), "Final bound consent did not open.");
                consent = Dialog<CSharpBoundConsentWindow>();
                Find<CheckBox>(consent, "BoundTrust").IsChecked = true;
                Click(Find<Button>(consent, "BoundRun"));
                await Until(() => Equals(Find<Button>(consent, "BoundClose").Content, EditorLocalization.Get("TrialClose")), "Bound apphost did not exit.");
                if (Find<TextBox>(consent, "BoundResult").Text?.Contains(EditorLocalization.Get("BoundClosed"), StringComparison.Ordinal) != true ||
                    !File.Exists(firstMarker) || File.ReadAllText(firstMarker) == Environment.ProcessId.ToString())
                    throw new Exception("Bound apphost did not execute in a distinct process: " + Find<TextBox>(consent, "BoundResult").Text);
                Click(Find<Button>(consent, "BoundClose"));
                await Until(() => !_boundPreviewBusy, "Completed bound F5 did not close.");
            }
            finally { Environment.SetEnvironmentVariable("FORGE_TEST_CSHARP_BOUND_CHILD", old); }
        }
        else
        {
            // Linux headless uses the exact same child window/validation path in the test lifetime;
            // Windows CI above separately proves the real external apphost and consent path.
            var result = await CSharpSourceCheck.CheckAsync(sources, CancellationToken.None, prepareTrial: true);
            var artifact = result.TrialAssembly ?? throw new Exception("Bound preview artifact absent.");
            var request = CSharpBoundGame.CreateRequest(reviewed, first.SceneId, sourceDigest, artifact);
            using var temp = new TemporaryBoundRequest(request, artifact);
            var game = CSharpBoundGame.OpenWindow(temp.Path, temp.Digest);
            try
            {
                game.Show();
                await Until(() => File.Exists(secondMarker), "Bound playable window did not transition and attach C# in the destination.");
                if (game.GameSceneIdForTest!=second.SceneId ||
                    game.Title!=EditorLocalization.Get("BoundPreviewTitle")+" · "+reviewed.Project.Name)
                    throw new Exception("C# bound game did not reach second scene or lost diagnostic title.");
                CaptureTestWindow(game, "csharp-bound-game");
            }
            finally { game.Close(); }
        }
        if (!File.Exists(firstMarker) || !File.Exists(secondMarker) || File.ReadAllText(secondMarker) != "7" ||
            originals.Any(pair => !pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))) ||
            Directory.GetFiles(directory, "*.dll", SearchOption.AllDirectories).Length != 0)
            throw new Exception("Bound runtime did not preserve session or changed project sources.");
        Console.WriteLine("C# bound preview: authoring/undo/save/copy, explicit F5 consent and staleness, exact real game transition + shared state, export block PASS");
    }

    /// <summary>Real export compiler errors, privacy-safe diagnostics, explicit editor navigation and blocked snapshots.</summary>
    private async Task VerifyCSharpExportDiagnosticsAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string reason)
        {
            for (int attempt = 0; attempt < 700; attempt++) { if (done()) return; await Task.Delay(50); }
            throw new Exception(reason);
        }

        // Every non-success compiler status remains distinct without trusting exception messages.
        var statuses = new Dictionary<CSharpCheckStatus, string>
        {
            [CSharpCheckStatus.SdkMissing] = "EXPORT_CSHARP_SDK",
            [CSharpCheckStatus.NoSources] = "EXPORT_CSHARP_NO_SOURCES",
            [CSharpCheckStatus.InvalidSources] = "EXPORT_CSHARP_INVALID_SOURCES",
            [CSharpCheckStatus.Cancelled] = "EXPORT_CSHARP_CANCELLED",
            [CSharpCheckStatus.TimedOut] = "EXPORT_CSHARP_TIMEOUT",
            [CSharpCheckStatus.Unavailable] = "EXPORT_CSHARP_UNAVAILABLE"
        };
        foreach (var (status, code) in statuses)
            if (CSharpExportDiagnostics.ForCheck(new(status, @"C:\private\unsafe-path.txt"), []).Issues.Single() is not
                { Code: var actual, Location: "Scripts/" } || actual != code)
                throw new Exception("Compiler failure status was lost or exposed an external path.");
        var lines = string.Join("\n", Enumerable.Repeat("x", 160));
        var diagnosticFixture = CSharpExportDiagnostics.ForCheck(new(CSharpCheckStatus.CompilerError,
            @"C:\private\External.cs(1,1): error CS1525: unsafe" + "\n" +
            string.Join("\n", Enumerable.Range(1, 150).Select(i => $"Saved.cs({i},1): error CS1525: private message"))),
            [new("Saved.cs", lines)]).Issues;
        if (diagnosticFixture.Length != CSharpExportDiagnostics.MaxLocations + 1 ||
            diagnosticFixture[0].CodeTarget is not null ||
            diagnosticFixture.Skip(1).Any(issue => issue.Code != "CS1525" || !issue.Location.StartsWith("Scripts/Saved.cs(", StringComparison.Ordinal) ||
                issue.CodeTarget is not { FileName: "Saved.cs", Column: 1 } target ||
                target.SourceDigest != ProjectService.CSharpSourceDigest([new("Saved.cs", lines)])) ||
            diagnosticFixture.Any(issue => issue.Location.Contains("private", StringComparison.OrdinalIgnoreCase)))
            throw new Exception("Compiler locations were not bounded or restricted to exact saved files.");

        string runtime = Directory.CreateDirectory(Path.Combine(root.FullName, "CSharpDiagnosticsRuntime")).FullName;
        Directory.CreateDirectory(Path.Combine(runtime, "Engine")); Directory.CreateDirectory(Path.Combine(runtime, "Editor"));
        File.WriteAllText(Path.Combine(runtime, "Project Forge.exe"), "launcher fixture");
        File.WriteAllText(Path.Combine(runtime, "Engine/forge_abi.dll"), "ABI fixture");
        WriteRuntimeFixtureManifest(runtime);
        var project = await _projectService.CreateAsync(root.FullName, "CSharp export diagnostics");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var actor = SceneCSharpBehaviour.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
        { Id = Guid.NewGuid(), Name = "Diagnostic actor" }, new ForgeTransform2D(0, 0, 0, 1, 1)), new("Game.Expected"));
        await _projectService.SaveSceneAsync(project, scene with { Entities = [actor] });
        project = await _projectService.OpenAsync(project.ProjectFilePath);
        scene = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        string scripts = Directory.CreateDirectory(Path.Combine(directory, "Scripts")).FullName;
        string file = Path.Combine(scripts, "Broken.cs");
        string marker = Path.Combine(root.FullName, "export-diagnostics-must-not-run.marker");
        string valid = "using ProjectForge.GameSdk;\nnamespace Game;\npublic sealed class Expected : GameBehaviour { protected override void OnStart() { " +
            "System.IO.File.WriteAllText(" + System.Text.Json.JsonSerializer.Serialize(marker) + ", \"unexpected\"); } }";
        const string privateToken = "PRIVATE_COMPILER_MESSAGE_TOKEN";
        string broken = valid + "\n#error " + privateToken + @" C:\outside\Secret.cs";
        async Task<GameExportReadiness> Scan() => await ProjectService.InspectGameExportAsync(runtime, project, scene, true, prepareCSharp: true);
        void Blocked(GameExportReadiness report, string code, bool openCode)
        {
            if (report.CanExport || report.CSharpPlan is not null || report.CanOpenCSharpEditor != openCode ||
                !report.Issues.Any(issue => issue.Code == code) || File.Exists(marker))
                throw new Exception("Missing typed C# export blocker: " + code);
        }
        Blocked(await Scan(), "EXPORT_CSHARP_NO_SOURCES", true);
        File.WriteAllText(file, broken);
        byte[] sourceBytes = File.ReadAllBytes(file), sceneBytes = File.ReadAllBytes(scene.SceneFilePath), projectBytes = File.ReadAllBytes(project.ProjectFilePath);
        var failure = await Scan();
        Blocked(failure, "EXPORT_CSHARP_COMPILE", true);
        if (!failure.HasProjectIssues || failure.HasInspectionIssues)
            throw new Exception("Compiler-only error suggested an unrelated project inspection.");
        var location = failure.Issues.FirstOrDefault(issue => issue.Code == "CS1029")?.CodeTarget ??
            throw new Exception("Real export compiler location did not carry exact navigation identity.");
        if (location.FileName != "Broken.cs" || location.Line != 4 ||
            !CSharpDiagnosticNavigation.TryGetOffset(broken, location.Line, location.Column, out int expectedOffset) ||
            location.Offset != expectedOffset || location.SourceDigest != ProjectService.CSharpSourceDigest([new("Broken.cs", broken)]))
            throw new Exception("Export location did not bind the exact checked compiler text.");
        if (!failure.Issues.Any(issue => issue.Code == "CS1029" && issue.Location.StartsWith("Scripts/Broken.cs(4,", StringComparison.Ordinal)) ||
            failure.Issues.Any(issue => issue.Location.Contains(privateToken) || issue.Location.Contains("Secret.cs") ||
                issue.Explanation.Contains(privateToken)))
            throw new Exception("Real compiler code or safe source line was missing, or diagnostic text escaped.");

        EditorLocalization.Apply("ru");
        await ShowProjectAsync(project);
        OnExportGame(this, new RoutedEventArgs());
        await Until(() => OwnedWindows.OfType<GameExportReadinessWindow>().Any(window => window.IsVisible),
            "Actual export dialog did not open.");
        var dialog = OwnedWindows.OfType<GameExportReadinessWindow>().Single(window => window.IsVisible);
        try
        {
            await Until(() => Find<Button>(dialog, "ExportReadinessCode").IsEnabled, "C# repair action not available.");
            var report = Find<TextBox>(dialog, "ExportReadinessReport").Text ?? "";
            if (!report.Contains("CS1029") || !report.Contains("Scripts/Broken.cs(4,") ||
                !report.Contains(EditorLocalization.Get("BoundExportCompilerErrors")) ||
                report.Contains(privateToken) || report.Contains("Secret.cs") || report.Contains(directory) ||
                Find<Button>(dialog, "ExportReadinessContinue").IsEnabled || Find<CheckBox>(dialog, "ExportCSharpTrust").IsVisible ||
                Find<Button>(dialog, "ExportReadinessInspect").IsEnabled || Find<Button>(dialog, "ExportReadinessInspect").IsVisible)
                throw new Exception("Blocked C# export displayed incorrect or unsafe details, or offered consent.");
            var positions = Find<ComboBox>(dialog, "ExportReadinessLocations");
            var jump = Find<Button>(dialog, "ExportReadinessGoCode");
            if (!positions.IsEffectivelyVisible || positions.SelectedIndex != -1 || jump.IsEnabled ||
                positions.Items.Count != failure.Issues.Count(issue => issue.CodeTarget is not null))
                throw new Exception("Export location selector inferred a choice or omitted safe positions.");
            Click(Find<Button>(dialog, "ExportReadinessContinue"));
            Click(jump);
            if (!dialog.IsVisible) throw new Exception("Blocked export continued or jumped without explicit choice.");
            positions.SelectedItem = positions.Items.Cast<object>().First(item => item.ToString()!.Contains("CS1029", StringComparison.Ordinal));
            await Until(() => jump.IsEnabled, "Explicit compiler location not enabled.");
            await Task.Delay(150);
            CaptureTestWindow(dialog, "csharp-export-diagnostics");
            dialog.Width = dialog.MinWidth; dialog.Height = dialog.MinHeight;
            await Task.Delay(80);
            var repair = Find<Button>(dialog, "ExportReadinessCode");
            bool InView(Control control) => control.IsEffectivelyVisible && control.Bounds.Width > 0 &&
                control.TranslatePoint(default, dialog) is Point position && position.Y >= 0 &&
                position.Y + control.Bounds.Height <= dialog.Bounds.Height + .5 &&
                position.X >= 0 && position.X + control.Bounds.Width <= dialog.Bounds.Width + .5;
            if (!InView(repair) || !InView(jump) || !InView(positions))
                throw new Exception("Compact export diagnostic action was clipped.");
            CaptureTestWindow(dialog, "csharp-export-diagnostics-small");
            Click(jump);
            await Until(() => !dialog.IsVisible && OwnedWindows.OfType<ProjectCodeWindow>().Any(window => window.IsVisible),
                "C# repair shortcut did not open the editor.");
            var codeWindow = OwnedWindows.OfType<ProjectCodeWindow>().Single(window => window.IsVisible);
            try
            {
                await Until(() => Find<TextBox>(codeWindow, "CodeSource").CaretIndex == location.Offset,
                    "Exact compiler location did not position the caret.");
                var source = Find<TextBox>(codeWindow, "CodeSource");
                if (Find<ComboBox>(codeWindow, "CodeFiles").SelectedItem as string != location.FileName ||
                    source.Text != broken || source.SelectionStart != location.Offset || source.SelectionEnd != location.Offset ||
                    !codeWindow.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text ==
                        EditorLocalization.Format("CodeDiagnosticAt", location.FileName, location.Line, location.Column)))
                    throw new Exception("Exact export diagnostic navigation opened the wrong source or position.");
                await Task.Delay(150); CaptureTestWindow(codeWindow, "csharp-export-diagnostic-line");
            }
            finally { codeWindow.Close(); }
        }
        finally { if (dialog.IsVisible) dialog.Close(); }
        // Re-run the actual export entry; insert a different source after inspection. The old
        // physical target file is unchanged, but the complete compiler snapshot is now stale.
        string additional = Path.Combine(scripts, "AddedAfterCheck.cs");
        const string addedText = "namespace Game; public sealed class AddedAfterCheck {}";
        OnExportGame(this, new RoutedEventArgs());
        await Until(() => OwnedWindows.OfType<GameExportReadinessWindow>().Any(window => window.IsVisible),
            "Actual stale export dialog did not open.");
        var staleDialog = OwnedWindows.OfType<GameExportReadinessWindow>().Single(window => window.IsVisible);
        try
        {
            var positions = Find<ComboBox>(staleDialog, "ExportReadinessLocations");
            var jump = Find<Button>(staleDialog, "ExportReadinessGoCode");
            await Until(() => Find<Button>(staleDialog, "ExportReadinessCode").IsEnabled, "Stale fixture check unavailable.");
            positions.SelectedItem = positions.Items.Cast<object>().First(item => item.ToString()!.Contains("CS1029", StringComparison.Ordinal));
            await Until(() => jump.IsEnabled, "Stale fixture compiler position unavailable.");
            File.WriteAllText(additional, addedText);
            Click(jump);
            await Until(() => !staleDialog.IsVisible && OwnedWindows.OfType<ProjectCodeWindow>().Any(window => window.IsVisible),
                "Stale diagnostic did not leave export for the safe code list.");
            var staleCode = OwnedWindows.OfType<ProjectCodeWindow>().Single(window => window.IsVisible);
            try
            {
                await Task.Delay(150); // The cleared buffer's deferred TextChanged must not erase the stale notice.
                if (Find<ComboBox>(staleCode, "CodeFiles").SelectedIndex != -1 ||
                    !string.IsNullOrEmpty(Find<TextBox>(staleCode, "CodeSource").Text) ||
                    !staleCode.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == EditorLocalization.Get("BoundExportLocationStale")) ||
                    File.ReadAllText(additional) != addedText)
                    throw new Exception("Changed complete source snapshot navigated or modified files.");
            }
            finally { staleCode.Close(); }
        }
        finally { if (staleDialog.IsVisible) staleDialog.Close(); if (File.Exists(additional)) File.Delete(additional); }

        // Opening the generic list is still independent of any selected physical compiler position.
        var generic = new GameExportReadinessWindow(_ => Task.FromResult(failure), false);
        var genericResult = generic.ShowDialog<GameExportReadinessDecision?>(this);
        await Until(() => Find<Button>(generic, "ExportReadinessCode").IsEnabled, "Generic repair action unavailable.");
        Find<ComboBox>(generic, "ExportReadinessLocations").SelectedIndex = 0;
        Click(Find<Button>(generic, "ExportReadinessCode"));
        if (await genericResult is not { OpenCSharpEditor: true, CodeLocation: null })
            throw new Exception("Generic repair unexpectedly chose a physical position.");
        var listWindow = new ProjectCodeWindow(project, listNotice: "BoundExportCodeList");
        var listResult = listWindow.ShowDialog(this);
        try
        {
            if (Find<ComboBox>(listWindow, "CodeFiles").SelectedIndex != -1 ||
                !string.IsNullOrEmpty(Find<TextBox>(listWindow, "CodeSource").Text) ||
                !listWindow.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == EditorLocalization.Get("BoundExportCodeList")))
                throw new Exception("Generic repair guessed a file or position.");
        }
        finally { listWindow.Close(); await listResult; }
        if (!File.ReadAllBytes(file).SequenceEqual(sourceBytes) || !File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(sceneBytes) ||
            !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(projectBytes) || File.Exists(marker))
            throw new Exception("Export diagnostic action changed or ran saved material.");

        EditorLocalization.Apply("en");
        var english = new GameExportReadinessWindow(_ => Task.FromResult(failure), false);
        var choice = english.ShowDialog<GameExportReadinessDecision?>(this);
        try
        {
            await Until(() => Find<Button>(english, "ExportReadinessCode").IsEnabled, "English C# repair action missing.");
            if (Find<Button>(english, "ExportReadinessCode").Content as string != EditorLocalization.Get("BoundExportOpenCode") ||
                Find<Button>(english, "ExportReadinessGoCode").Content as string != "Go to C# line…" ||
                Find<ComboBox>(english, "ExportReadinessLocations").PlaceholderText != "Choose a C# diagnostic position" ||
                Find<TextBox>(english, "ExportReadinessReport").Text?.Contains(EditorLocalization.Get("BoundExportCompilerErrors")) != true)
                throw new Exception("C# export diagnostics were not localized.");
            Click(Find<Button>(english, "ExportReadinessCancel"));
            if (await choice is not null) throw new Exception("Cancel authorized export.");
        }
        finally { if (english.IsVisible) english.Close(); await choice; EditorLocalization.Apply("ru"); }

        // Mapped positions must never be treated as project files, even if the compiler prints them.
        File.WriteAllText(file, valid + "\n#line 300 \"C:/outside/Secret.cs\"\n#error " + privateToken);
        var mapped = await Scan();
        Blocked(mapped, "EXPORT_CSHARP_MAPPED", true);
        if (mapped.Issues.Any(issue => issue.Code.StartsWith("CS", StringComparison.Ordinal) ||
            issue.Location.Contains("Secret.cs") || issue.CodeTarget is not null))
            throw new Exception("Mapped compiler path exposed or became a location.");
        var mappedDialog = new GameExportReadinessWindow(_ => Task.FromResult(mapped), false);
        var mappedChoice = mappedDialog.ShowDialog<GameExportReadinessDecision?>(this);
        try
        {
            await Until(() => Find<Button>(mappedDialog, "ExportReadinessCode").IsEnabled, "Mapped generic action unavailable.");
            if (Find<ComboBox>(mappedDialog, "ExportReadinessLocations").IsEffectivelyVisible ||
                Find<Button>(mappedDialog, "ExportReadinessGoCode").IsEnabled)
                throw new Exception("Mapped code position was offered for navigation.");
            Click(Find<Button>(mappedDialog, "ExportReadinessGoCode"));
            if (!mappedDialog.IsVisible) throw new Exception("Mapped diagnostic navigated without an exact position.");
        }
        finally { if (mappedDialog.IsVisible) mappedDialog.Close(); await mappedChoice; }
        File.WriteAllText(file, valid.Replace("class Expected", "class Other", StringComparison.Ordinal));
        var missing = await Scan();
        Blocked(missing, "EXPORT_CSHARP_CLASS", true);
        if (!missing.Issues.Any(issue => issue.Code == "EXPORT_CSHARP_CLASS" && issue.Location.Contains("Game.Expected") &&
            issue.Location.Contains(actor.Id.ToString("D"))))
            throw new Exception("Missing assigned class did not identify its scene entity.");
        string graph = Path.Combine(directory, ProjectService.SceneGraphRelative(scene.SceneId));
        Directory.CreateDirectory(Path.GetDirectoryName(graph)!);
        var graphSource = MessageGraph("Export diagnostic graph");
        var startNodeForDiagnostic = graphSource.Nodes.Single(node => node.NodeTypeId == ProjectForge.VisualLogic.GraphNodeTypes.Start);
        var invalidGraph = graphSource with { Connections = graphSource.Connections.Where(edge => edge.FromNodeId != startNodeForDiagnostic.Id).ToArray() };
        File.WriteAllBytes(graph, ProjectForge.VisualLogic.GraphJson.Serialize(invalidGraph));
        var badGraph = await Scan();
        Blocked(badGraph, "EXPORT_CSHARP_SAVED_CATALOG", false);
        if (!badGraph.HasInspectionIssues || !badGraph.Issues.Any(issue => issue.Code == "GRAPH_CONNECTION"))
            throw new Exception("C# preparation hid independent project/graph errors.");
        File.Delete(graph);
        File.WriteAllText(file, valid);
        var stale = await ProjectService.InspectGameExportAsync(runtime, project, scene with { Name = "Unsaved" }, true, prepareCSharp: true);
        Blocked(stale, "EXPORT_CSHARP_SAVE_FIRST", false);
        var bridgeActor = SceneCSharpBehaviour.Write(actor, new("Game.Expected", GraphBridge: true));
        await _projectService.SaveSceneAsync(project, scene with { Entities = [bridgeActor] });
        project = await _projectService.OpenAsync(project.ProjectFilePath);
        scene = await _projectService.LoadMainSceneAsync(project);
        Blocked(await Scan(), "EXPORT_CSHARP_GRAPH_BRIDGE", true);

        await _projectService.SaveSceneAsync(project, scene with { Entities = [actor with { Enabled = false }] });
        project = await _projectService.OpenAsync(project.ProjectFilePath);
        scene = await _projectService.LoadMainSceneAsync(project);
        var ineligible = await Scan();
        Blocked(ineligible, "EXPORT_CSHARP_TARGET", false);
        if (!ineligible.Issues.Any(issue => issue.Code == "EXPORT_CSHARP_TARGET" && issue.Location.Contains(actor.Id.ToString("D"))))
            throw new Exception("Ineligible binding did not identify its scene entity.");
        try
        {
            await ProjectService.InspectGameExportAsync(runtime, project, scene, true, new CancellationToken(true), prepareCSharp: true);
            throw new Exception("Cancelled export check was not cancelled.");
        }
        catch (OperationCanceledException) { }
        if (File.Exists(marker) || File.ReadAllText(file) != valid)
            throw new Exception("Failed compiler/export checks ran or altered the source.");
        Console.WriteLine("C# export diagnostic compiler codes, exact source navigation and stale fallback, mapped/missing/ineligible sources, RU/EN and actual editor shortcut PASS");
    }

    /// <summary>Freeze saved C# into a game package, reject stale and changed bytes, and play without project sources.</summary>
    private async Task VerifyCSharpExportAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string reason)
        {
            for (int attempt = 0; attempt < 400; attempt++) { if (done()) return; await Task.Delay(50); }
            throw new Exception(reason);
        }

        EditorLocalization.Apply("ru");
        var template = Path.GetFullPath("samples/2D-Demo");
        var templateBytes = Directory.EnumerateFiles(template, "*", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "CSharp Export", template, userCSharpLab: true);
        var active = await _projectService.LoadMainSceneAsync(project);
        SceneCSharpBehaviour.TryParseParameters("Expected=37", out var exportedParams);
        var entity = SceneCSharpBehaviour.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
        { Id = Guid.NewGuid(), Name = "Compiled actor" }, new ForgeTransform2D(1000,1000,0,1,1)), new("Game.Exported", exportedParams));
        if (active.Name != EditorLocalization.Get("TemplateUserCSharpLab") ||
            active.Entities.SingleOrDefault() is not { } rotor || SceneCSharpBehaviour.Read(rotor) is not { ClassName: "Game.UserRotor", GraphBridge: true } ||
            !ProjectTemplateCatalog.Describe("TemplateUserCSharpLabOption", active.Name, true).Matches("local C# SDK") ||
            templateBytes.Any(pair => !pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("User C# template lacks the editable rotor or modified the bundled example.");
        var reverse = SceneHud.Read(active).Buttons.Single(button => button.Text == EditorLocalization.Get("SessionLabCounterclockwise")).Id;
        var stop = SceneHud.Read(active).Buttons.Single(button => button.Text == EditorLocalization.Get("SessionLabStop")).Id;
        SceneCSharpBehaviour.TryParseParameters("SpeedLimit=45", out var rotorParams);
        var editedRotor = SceneCSharpBehaviour.Write(rotor, SceneCSharpBehaviour.Read(rotor)!.Value with { Parameters = rotorParams });
        active = active with { Entities = [editedRotor, entity] };
        await _projectService.SaveSceneAsync(project, active);
        project = await _projectService.OpenAsync(project.ProjectFilePath);
        active = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        string source = Path.Combine(Directory.CreateDirectory(Path.Combine(directory, "Scripts")).FullName, "Exported.cs");
        string userSource = Path.Combine(directory, "Scripts", "UserRotor.cs"), userCode = File.ReadAllText(userSource);
        if (!userCode.Contains("class UserRotor", StringComparison.Ordinal)) throw new Exception("Generated source missing.");
        string? publishedRuntime = Environment.GetEnvironmentVariable("FORGE_TEST_CSHARP_EXPORT_ONLY") == "1"
            ? Environment.GetEnvironmentVariable("FORGE_TEST_PACKAGED_ROOT") : null;
        string? publishedOutput = publishedRuntime is null ? null : Environment.GetEnvironmentVariable("FORGE_TEST_EDIT_EXPORT_PARENT");
        string output = Directory.CreateDirectory(publishedOutput ?? Path.Combine(root.FullName, "CompiledExportOutput")).FullName;
        string runtimeMarker = Path.Combine(output, "compiled-export.marker");
        string code = """
            using ProjectForge.GameSdk;
            namespace Game;
            public sealed class Exported : GameBehaviour
            {
                protected override void OnStart()
                {
                    if (TryReadIntParameter("Expected", out int value) && value == 37 && !TryReadIntParameter("SpeedLimit", out _))
                        System.IO.File.WriteAllText(MARKER, "actual standalone C#");
                }
            }
            """.Replace("MARKER", System.Text.Json.JsonSerializer.Serialize(runtimeMarker), StringComparison.Ordinal);
        File.WriteAllText(source, code);
        string runtime = publishedRuntime ?? Directory.CreateDirectory(Path.Combine(root.FullName, "CompiledExportRuntime")).FullName;
        if (publishedRuntime is null)
        {
            Directory.CreateDirectory(Path.Combine(runtime, "Engine"));
            Directory.CreateDirectory(Path.Combine(runtime, "Editor"));
            File.WriteAllText(Path.Combine(runtime, "Project Forge.exe"), "launcher fixture");
            File.WriteAllText(Path.Combine(runtime, "Engine", "forge_abi.dll"), "ABI fixture");
            File.WriteAllText(Path.Combine(runtime, "Editor", "notice.txt"), "notice fixture");
            WriteRuntimeFixtureManifest(runtime, "notice.txt");
        }
        var originalBytes = Directory.GetFiles(directory, "*", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);
        var report = await ProjectService.InspectGameExportAsync(runtime, project, active, true, prepareCSharp: true);
        if (!report.CanExport || report.CSharpPlan is null || File.Exists(runtimeMarker))
            throw new Exception("C# package preflight failed: " + string.Join(", ", report.Issues.Select(issue => issue.Code)));
        var dialog = new GameExportReadinessWindow(_ => Task.FromResult(report), false);
        var selection = dialog.ShowDialog<GameExportReadinessDecision?>(this);
        await Until(() => Find<CheckBox>(dialog, "ExportCSharpTrust").IsVisible, "C# export review not visible.");
        if (Find<TextBox>(dialog, "ExportReadinessReport").Text is not { } reviewText ||
            !reviewText.Contains("SpeedLimit=45", StringComparison.Ordinal) || !reviewText.Contains("Expected=37", StringComparison.Ordinal) || !reviewText.Contains(EditorLocalization.Get("BoundGraphBridgeOn"), StringComparison.Ordinal))
            throw new Exception("Exact authored parameters were absent from the consent review.");
        if (Find<Button>(dialog, "ExportReadinessContinue").IsEnabled || File.Exists(runtimeMarker))
            throw new Exception("C# export consent was not required.");
        CaptureTestWindow(dialog, "csharp-export-consent");
        Find<CheckBox>(dialog, "ExportCSharpTrust").IsChecked = true;
        await Until(() => Find<Button>(dialog, "ExportReadinessContinue").IsEnabled, "C# export approval not enabled.");
        Click(Find<Button>(dialog, "ExportReadinessContinue"));
        var decision = await selection ?? throw new Exception("C# export decision missing.");
        if (decision.Entry != active.SceneId || decision.CSharpPlan is null) throw new Exception("Wrong C# export plan.");
        File.WriteAllText(source, code + " ");
        try
        {
            bool refused = false;
            try { await ProjectService.ExportGameAsync(runtime, output, project, active, active.SceneId, decision.CSharpPlan); }
            catch (InvalidDataException) { refused = true; }
            if (!refused || Directory.EnumerateFileSystemEntries(output).Any()) throw new Exception("Stale reviewed C# export published files.");
        }
        finally { File.WriteAllText(source, code); }
        var exe = await ProjectService.ExportGameAsync(runtime, output, project, active, decision.Entry, decision.CSharpPlan);
        var gameFolder = Path.GetDirectoryName(exe)!;
        var data = Path.Combine(gameFolder, "Data");
        string packaged = Path.Combine(data, "Project.forgeproj"), dll = Path.Combine(data, CSharpExportPackage.Folder, CSharpExportPackage.AssemblyFile);
        var bytes = File.ReadAllBytes(dll);
        if (File.Exists(runtimeMarker) || Directory.GetFiles(data, "*.cs", SearchOption.AllDirectories).Length != 0 ||
            CSharpBehaviourTrial.Digest(bytes) != decision.CSharpPlan.AssemblyDigest ||
            originalBytes.Any(pair => !pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Export executed C#, copied source, or changed the project.");
        // The actual compiled-game loader rejects a corrupt DLL before code can run, then opens the real window.
        var damaged = bytes.ToArray(); damaged[^1] ^= 0x80; File.WriteAllBytes(dll, damaged);
        bool invalid = false;
        try { CSharpExportPackage.Open(packaged, Path.Combine(output, "save")).Close(); }
        catch (InvalidDataException) { invalid = true; }
        if (!invalid || File.Exists(runtimeMarker)) throw new Exception("Changed packed DLL was loaded.");
        File.WriteAllBytes(dll, bytes);
        File.Delete(source); File.Delete(userSource); // The exported game must not read the authoring project or compiler.
        try
        {
            var game = CSharpExportPackage.Open(packaged, Path.Combine(output, "save"));
            try
            {
                game.Show();
                await Until(() => File.Exists(runtimeMarker), "Exported behaviour did not run.");
                if (File.ReadAllText(runtimeMarker) != "actual standalone C#") throw new Exception("Wrong packed behaviour output.");
                string L(string key) => EditorLocalization.Get(key);
                int HudNumber(string key)
                {
                    string prefix = L(key);
                    string? content = game.GetVisualDescendants().OfType<TextBlock>()
                        .Select(control => control.Text).FirstOrDefault(text => text?.StartsWith(prefix, StringComparison.Ordinal) == true);
                    return content is not null && int.TryParse(content[prefix.Length..], out int number) ? number : int.MinValue;
                }
                game.Width = 640; game.Height = 420;
                await Until(() => HudNumber("UserCSharpDesiredSpeed") == 90 && HudNumber("UserCSharpObservedSpeed") == 45 &&
                    HudNumber("UserCSharpAngle") is > 0 and < 360, "Template graph did not drive actual C# and return an angle.");
                Click(game.GetVisualDescendants().OfType<Button>().Single(button => button.Tag is Guid id && id == reverse));
                await Until(() => HudNumber("UserCSharpDesiredSpeed") == -90 && HudNumber("UserCSharpObservedSpeed") == -45,
                    "Reverse button did not make the compiled script acknowledge the graph command.");
                int reverseAngle = HudNumber("UserCSharpAngle");
                await Until(() => HudNumber("UserCSharpAngle") is >= 0 and < 360 &&
                    (reverseAngle - HudNumber("UserCSharpAngle") + 360) % 360 is >= 8 and < 90,
                    "Reverse command did not rotate the actual native pose backwards.");
                Click(game.GetVisualDescendants().OfType<Button>().Single(button => button.Tag is Guid id && id == stop));
                await Until(() => HudNumber("UserCSharpObservedSpeed") == 0, "Compiled rotor did not acknowledge the stop.");
                await Task.Delay(250);
                int stoppedAngle = HudNumber("UserCSharpAngle");
                await Task.Delay(250);
                if (stoppedAngle is < 0 or >= 360 || stoppedAngle != HudNumber("UserCSharpAngle"))
                    throw new Exception("Compiled rotor did not stop.");
                void Press(Key key)
                {
                    game.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });
                    game.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyUpEvent, Key = key });
                }
                Press(Key.D1);
                await Until(() => HudNumber("UserCSharpDesiredSpeed") == 90 && HudNumber("UserCSharpObservedSpeed") == 45,
                    "Graph key 1 did not resume the compiled rotor.");
                Press(Key.D3);
                await Until(() => HudNumber("UserCSharpDesiredSpeed") == 0 && HudNumber("UserCSharpObservedSpeed") == 0,
                    "Graph key 3 did not stop the compiled rotor.");
                CaptureTestWindow(game, "csharp-export-game");
            }
            finally { game.Close(); }
        }
        finally { File.WriteAllText(source, code); File.WriteAllText(userSource, userCode); }
        if (publishedRuntime is not null) File.Delete(runtimeMarker); // The packaged Game.exe must create a new marker in CI.
        Console.WriteLine("C# compiled export: real consent, stale refusal, exact assembly, no source or code execution during export, corrupt rejection and actual graph/C# rotor forward/reverse/stop PASS");
    }

    /// <summary>Both approved entry points keep the healthy native world and graph alive when a user constructor or callback throws.</summary>
    private async Task VerifyCSharpConstructionFaultAsync(DirectoryInfo root)
    {
        EditorLocalization.Apply("ru");
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Constructor isolation", Path.GetFullPath("samples/2D-Demo"), userCSharpLab: true);
        var scene = await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Fault(string name, bool bridge, double x) => SceneCSharpBehaviour.Write(
            ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name }, new ForgeTransform2D(x, 1000, 0, 1, 1)),
            new("Game." + name, GraphBridge: bridge));
        var constructor = Fault("BrokenConstructor", true, 1000);
        var callback = Fault("BrokenCallback", false, 1100);
        // Both faulty instances precede the healthy rotor, so an attachment/dispatch abort cannot pass.
        scene = scene with { Entities = [constructor, callback, ..scene.Entities] };
        await _projectService.SaveSceneAsync(project, scene);
        project = await _projectService.OpenAsync(project.ProjectFilePath);
        scene = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        string source = Path.Combine(directory, "Scripts", "Faults.cs");
        File.WriteAllText(source, """
            using System;
            using ProjectForge.GameSdk;
            namespace Game;
            public sealed class BrokenConstructor : GameBehaviour, IGraphIntSignalReceiver
            {
                public BrokenConstructor() { throw new InvalidOperationException("constructor fixture"); }
                public bool ReceiveGraphIntSignal(string name,int value) => throw new Exception("unreachable receiver");
            }
            public sealed class BrokenCallback : GameBehaviour
            {
                protected override void OnStart() { throw new InvalidOperationException("callback fixture"); }
            }
            """);
        var original = Directory.GetFiles(directory, "*", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);
        var plan = await CSharpExportPlan.PrepareAsync(project, scene, CancellationToken.None);
        var request = CSharpBoundGame.CreateRequest(plan.Reviewed, scene.SceneId, plan.SourceDigest, plan.Assembly);
        using var temp = new TemporaryBoundRequest(request, plan.Assembly);
        string runtime = Directory.CreateDirectory(Path.Combine(root.FullName, "ConstructorRuntime")).FullName;
        Directory.CreateDirectory(Path.Combine(runtime, "Engine")); Directory.CreateDirectory(Path.Combine(runtime, "Editor"));
        File.WriteAllText(Path.Combine(runtime, "Project Forge.exe"), "launcher fixture");
        File.WriteAllText(Path.Combine(runtime, "Engine", "forge_abi.dll"), "ABI fixture");
        File.WriteAllText(Path.Combine(runtime, "Editor", "notice.txt"), "notice fixture");
        WriteRuntimeFixtureManifest(runtime, "notice.txt");
        string output = Directory.CreateDirectory(Path.Combine(root.FullName, "ConstructorExport")).FullName;
        string exe = await ProjectService.ExportGameAsync(runtime, output, project, scene, scene.SceneId, plan);
        string packaged = Path.Combine(Path.GetDirectoryName(exe)!, "Data", "Project.forgeproj");
        string speedPrefix = EditorLocalization.Get("UserCSharpObservedSpeed"), anglePrefix = EditorLocalization.Get("UserCSharpAngle");
        foreach (bool preview in new[] { true, false })
        {
            var stderr = Console.Error;
            using var log = new StringWriter();
            Console.SetError(log);
            RuntimePreviewWindow? game = null;
            try
            {
                game = preview ? CSharpBoundGame.OpenWindow(temp.Path, temp.Digest) : CSharpExportPackage.Open(packaged, Path.Combine(output, "save"));
                game.Show();
                TextBlock Warning() => game.GetVisualDescendants().OfType<TextBlock>().Single(control => control.Name == "UserBehaviourStatus");
                int HudNumber(string prefix)
                {
                    string? content = game.GetVisualDescendants().OfType<TextBlock>().Select(control => control.Text)
                        .FirstOrDefault(text => text?.StartsWith(prefix, StringComparison.Ordinal) == true);
                    return content is not null && int.TryParse(content[prefix.Length..], out int number) ? number : int.MinValue;
                }
                for (int attempt = 0; attempt < 400 && (HudNumber(speedPrefix) != 90 || HudNumber(anglePrefix) <= 0); ++attempt) await Task.Delay(25);
                if (HudNumber(speedPrefix) != 90 || HudNumber(anglePrefix) <= 0 || !Warning().IsVisible || Warning().Text != EditorLocalization.Get("BoundCallbackFault"))
                    throw new Exception("A broken constructor/callback stopped the healthy graph or hid the runtime warning.");
                // Later paints and a language change may not clear the warning, and the next callback is not blocked.
                await Task.Delay(200);
                if (!Warning().IsVisible || HudNumber(speedPrefix) != 90) throw new Exception("Healthy rendering or persistent warning was lost.");
                EditorLocalization.Apply("en"); game.ApplyLanguage();
                if (Warning().Text != EditorLocalization.Get("BoundCallbackFault") || !Warning().IsVisible)
                    throw new Exception("Fault warning did not survive language change.");
                EditorLocalization.Apply("ru"); game.ApplyLanguage();
                var text = log.ToString();
                if (!text.Contains($"Game.BrokenConstructor [{constructor.Id:D}] Constructor:", StringComparison.Ordinal) || !text.Contains("constructor fixture", StringComparison.Ordinal) ||
                    !text.Contains($"Game.BrokenCallback [{callback.Id:D}] OnStart:", StringComparison.Ordinal) || !text.Contains("callback fixture", StringComparison.Ordinal) ||
                    text.Contains("unreachable receiver", StringComparison.Ordinal))
                    throw new Exception("Exact isolated fault diagnostics were missing: " + text);
            }
            finally { game?.Close(); Console.SetError(stderr); EditorLocalization.Apply("ru"); }
        }
        if (original.Any(pair => !pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Faulty runtime changed authoring files.");
        Console.WriteLine("C# constructor and OnStart fault isolation, exact identities, persistent RU/EN warning, healthy graph and standalone/preview PASS");
    }

    /// <summary>Make the exact worker request in a private temporary directory for the headless child-window fixture.</summary>
    private sealed class TemporaryBoundRequest : IDisposable
    {
        private readonly string _directory = Directory.CreateTempSubdirectory(CSharpBoundGame.Prefix).FullName;
        internal string Path { get; }
        internal string Digest { get; }
        internal TemporaryBoundRequest(CSharpBoundRequest request, byte[] artifact)
        {
            Path = System.IO.Path.Combine(_directory, "request.json");
            var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(request);
            Digest = CSharpBehaviourTrial.Digest(bytes);
            File.WriteAllBytes(Path, bytes);
            File.WriteAllBytes(System.IO.Path.Combine(_directory, "behaviour.dll"), artifact);
        }
        public void Dispose() => Directory.Delete(_directory, true);
    }

}

public partial class MainWindow
{
    /// <summary>Exercise user bridge command and event authoring in the real graph window, without compiling or executing user code.</summary>
    private async Task VerifyUserCSharpBridgeAuthoringAsync(DirectoryInfo root)
    {
        string L(string key)=>EditorLocalization.Get(key);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"User bridge graph authoring",Path.GetFullPath("samples/2D-Demo"),userCSharpLab:true);
        var scene=await _projectService.LoadMainSceneAsync(project);var rotor=scene.Entities.Single();
        var binding=SceneCSharpBehaviour.Read(rotor)??throw new Exception("User rotor binding missing");
        if(!binding.GraphBridge)throw new Exception("User rotor has not opted into the bridge");
        // Force two indistinguishable old 8-digit labels while preserving the original graph identity.
        var identity=Guid.Parse(rotor.Id.ToString("D")[..8]+"-1234-4abc-8def-0123456789ab");
        if(identity==rotor.Id)identity=Guid.Parse(rotor.Id.ToString("D")[..8]+"-1234-4abc-8def-0123456789ac");
        var second=ForgeSceneTransform2D.Write(rotor with{Id=identity},new ForgeTransform2D(140,0,0,1,1));
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        var builtin=new SceneDecorBehaviour("session_rotate",0,0,SpeedKey:"Builtin.Speed",AngleKey:"Builtin.Angle").Write(Object("Встроенный ротор",260));
        var ordinary=Object("Обычный объект",320);
        var disabled=SceneCSharpBehaviour.Write(Object("Выключенный C#",380) with{Enabled=false},binding);
        var unopted=SceneCSharpBehaviour.Write(Object("C# без моста",440),binding with{GraphBridge=false});
        var physical=SceneBox2D.Write(SceneCSharpBehaviour.Write(Object("Физический C#",500),binding),new SceneBox2D(12,12));
        scene=scene with{Entities=[rotor,second,builtin,ordinary,disabled,unopted,physical]};
        await _projectService.SaveSceneAsync(project,scene);
        var original=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("User rotor graph missing");
        var eligible=ProjectService.GraphBehaviourKinds(scene);
        if(eligible.Count!=3||eligible[rotor.Id]!=ProjectForge.GameSdk.GraphIntEndpointCatalog.UserBridge||eligible[second.Id]!=ProjectForge.GameSdk.GraphIntEndpointCatalog.UserBridge||
            eligible[builtin.Id]!=ProjectForge.GameSdk.GraphIntEndpointCatalog.SessionRotation)
            throw new Exception("User authoring catalogue mixed eligible and incompatible object kinds");
        var observed=original.Document.Variables.Single(v=>v.Name=="MeasuredSpeed");
        var angle=original.Document.Variables.Single(v=>v.Name=="MeasuredAngle");
        var draft=new SceneGraphDraft(original.Document,ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene),
            sceneButtons:ProjectService.GraphButtons(scene),hudElements:ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene),behaviourKinds:eligible);
        // Reserve one built-in event so the GUI must hide its duplicate when editing the user event.
        var builtEvent=draft.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.BehaviourIntEvent,40,2100);
        draft.SetProperties(builtEvent,ProjectForge.GameSdk.GraphIntEndpointCatalog.RotationSpeedChanged,builtin.Id,0,otherEntity:observed.Id);
        draft.Connect(builtEvent,"out",draft.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.End,320,2100));
        var authored=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,original.Digest);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("User C# fixture graph missing");
        var command=source.Document.Nodes.First(n=>n.NodeTypeId==ProjectForge.VisualLogic.GraphNodeTypes.SendBehaviourInt&&SceneGraphDraft.ReadValue(n,"value")=="90");
        var stop=source.Document.Nodes.Single(n=>n.NodeTypeId==ProjectForge.VisualLogic.GraphNodeTypes.SendBehaviourInt&&SceneGraphDraft.ReadValue(n,"value")=="0");
        var receive=source.Document.Nodes.Single(n=>n.NodeTypeId==ProjectForge.VisualLogic.GraphNodeTypes.BehaviourIntEvent&&SceneGraphDraft.ReadValue(n,"signal")==ProjectForge.GameSdk.GraphIntEndpointCatalog.UserEvent);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        byte[] sourceBytes=File.ReadAllBytes(Path.Combine(directory,"Scripts","UserRotor.cs")),sceneBytes=File.ReadAllBytes(scene.SceneFilePath);
        await ShowProjectAsync(project);scene=_currentScene??throw new Exception("User graph editor scene not opened");
        var dialog=new GraphEditorWindow(project,scene,source,initialNode:command.Id);
        var opened=dialog.ShowDialog<bool>(this);
        T Find<T>(string name)where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        Button Action(string resource)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        void Click(string resource)=>Action(resource).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<200&&!ready();i++)await Task.Delay(20);if(!ready())throw new Exception(error);}
        void SelectEntity(string picker,Guid id)
        {
            var combo=Find<ComboBox>(picker);
            combo.SelectedItem=combo.Items.Cast<object>().Single(x=>x.ToString()?.Contains(id.ToString("D"),StringComparison.Ordinal)==true);
        }
        bool IsSelected(string picker,Guid id)=>Find<ComboBox>(picker).SelectedItem?.ToString()?.Contains(id.ToString("D"),StringComparison.Ordinal)==true;
        bool EndpointLabels(string picker,params string[] resources)=>Find<ComboBox>(picker).Items.Cast<object>().Select(x=>x.ToString()).SequenceEqual(resources.Select(L));
        bool TipContains(Control control,string value)=>ToolTip.GetTip(control) is string tip&&tip.Contains(value,StringComparison.Ordinal);
        async Task Reveal(string targetPicker,string endpointPicker,string capture)
        {
            Action("GraphApply").BringIntoView();await Task.Delay(80);dialog.UpdateLayout();
            // The real right-hand inspector is scrollable; confirm the two controls are actually arranged in-view.
            bool InView(Control c)=>c.IsEffectivelyVisible&&c.TranslatePoint(default,dialog) is Point point&&
                point.Y>=0&&point.Y+c.Bounds.Height<=dialog.Bounds.Height-35&&point.X>=0&&point.X+c.Bounds.Width<=dialog.Bounds.Width+.5;
            if(!InView(Find<ComboBox>(targetPicker))||!InView(Find<ComboBox>(endpointPicker)))
            {
                Find<ComboBox>(targetPicker).BringIntoView();await Task.Delay(80);dialog.UpdateLayout();
                Find<ComboBox>(endpointPicker).BringIntoView();await Task.Delay(80);dialog.UpdateLayout();
            }
            if(!InView(Find<ComboBox>(targetPicker))||!InView(Find<ComboBox>(endpointPicker)))
                throw new Exception("User bridge target/endpoint cannot be brought into visible inspector");
            CaptureTestWindow(dialog,capture);
        }
        async Task SelectNode(Guid id,string expectedControl)
        {
            Find<TextBox>("FindGraphNodeText").Text=id.ToString("D");await Task.Delay(60);Click("GraphFindGo");
            await Until(()=>dialog.GetVisualDescendants().OfType<Control>().Any(c=>c.Name==expectedControl&&c.IsVisible),"User bridge exact node navigation missing");
            await Task.Delay(60);
        }
        try
        {
            await Until(()=>dialog.GetVisualDescendants().OfType<ComboBox>().Any(c=>c.Name=="GraphSignalTarget"&&c.IsVisible),"User command initial inspector missing");
            var targets=Find<ComboBox>("GraphSignalTarget");
            if(targets.Items.Count!=3||targets.Items.Cast<object>().Select(x=>x.ToString()).Distinct(StringComparer.Ordinal).Count()!=3||
                !IsSelected("GraphSignalTarget",rotor.Id)||!TipContains(targets,rotor.Id.ToString("D"))||
                !EndpointLabels("GraphSignalEndpoint","GraphUserIntCommand")||!TipContains(Find<ComboBox>("GraphSignalEndpoint"),ProjectForge.GameSdk.GraphIntEndpointCatalog.UserCommand))
                throw new Exception("User command picker omitted full UUID, eligible kind, or endpoint identity");
            var card=dialog.GetVisualDescendants().OfType<Border>().Single(c=>c.Tag is Guid id&&id==command.Id);
            if(!TipContains(card,rotor.Id.ToString("D"))||!TipContains(card,ProjectForge.GameSdk.GraphIntEndpointCatalog.UserCommand))throw new Exception("User command card lacks exact target/endpoint tooltip");
            targets.SelectedIndex=-1;Click("GraphApply");await Task.Delay(60);
            if(Action("GraphUndo").IsEnabled||!dialog.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.Text==L("GraphSignalUnavailable")))
                throw new Exception("Missing command target was accepted or not explained");
            SelectEntity("GraphSignalTarget",builtin.Id);
            // Wait for the dependent picker rather than assuming an inspector refresh fits in one fixed delay.
            await Until(()=>IsSelected("GraphSignalTarget",builtin.Id)&&EndpointLabels("GraphSignalEndpoint","GraphSignalAngle","GraphSignalSpeed"),
                "Built-in command endpoints mixed with user bridge");
            Find<ComboBox>("GraphSignalEndpoint").SelectedIndex=1;Click("GraphApply");await Task.Delay(80);
            if(!IsSelected("GraphSignalTarget",builtin.Id)||Find<ComboBox>("GraphSignalEndpoint").SelectedIndex!=1||!Action("GraphUndo").IsEnabled)throw new Exception("Built-in command selection not applied");
            Click("GraphUndo");await Task.Delay(80);
            if(!IsSelected("GraphSignalTarget",rotor.Id)||!EndpointLabels("GraphSignalEndpoint","GraphUserIntCommand"))throw new Exception("User command undo lost exact original endpoint");
            SelectEntity("GraphSignalTarget",second.Id);await Task.Delay(60);
            if(!EndpointLabels("GraphSignalEndpoint","GraphUserIntCommand"))throw new Exception("Second user endpoint unavailable");
            Find<TextBox>("GraphSignalLiteral").Text="137";Click("GraphApply");await Task.Delay(80);
            if(!IsSelected("GraphSignalTarget",second.Id)||Find<TextBox>("GraphSignalLiteral").Text!="137")throw new Exception("Exact same-name user command/literal not applied");
            await Reveal("GraphSignalTarget","GraphSignalEndpoint","user-csharp-bridge-command-uuid");

            await SelectNode(stop.Id,"GraphSignalOperand");SelectEntity("GraphSignalTarget",second.Id);
            var operand=Find<ComboBox>("GraphSignalOperand");operand.SelectedItem=operand.Items.Cast<object>().Single(x=>x.ToString()==observed.Name);
            if(Find<TextBox>("GraphSignalLiteral").IsEnabled)throw new Exception("Variable operand did not disable literal editing");
            Click("GraphApply");await Task.Delay(80);
            if(!IsSelected("GraphSignalTarget",second.Id)||Find<ComboBox>("GraphSignalOperand").SelectedItem?.ToString()!=observed.Name||Find<TextBox>("GraphSignalLiteral").IsEnabled)
                throw new Exception("User command variable operand was not retained");

            await SelectNode(receive.Id,"GraphBehaviourEventSource");
            if(Find<ComboBox>("GraphBehaviourEventSource").Items.Count!=3||!IsSelected("GraphBehaviourEventSource",rotor.Id)||!EndpointLabels("GraphBehaviourEventEndpoint","GraphUserIntEvent"))
                throw new Exception("User event picker initial identity or eligible objects wrong");
            SelectEntity("GraphBehaviourEventSource",builtin.Id);await Task.Delay(60);
            if(!EndpointLabels("GraphBehaviourEventEndpoint","GraphEventAngleSet"))throw new Exception("Duplicate built-in event or user event offered for built-in object");
            Click("GraphApply");await Task.Delay(80);Click("GraphUndo");await Task.Delay(80);
            if(!IsSelected("GraphBehaviourEventSource",rotor.Id)||!EndpointLabels("GraphBehaviourEventEndpoint","GraphUserIntEvent"))throw new Exception("User event undo failed");
            SelectEntity("GraphBehaviourEventSource",second.Id);await Task.Delay(60);
            var variable=Find<ComboBox>("GraphBehaviourEventVariable");variable.SelectedItem=variable.Items.Cast<object>().Single(x=>x.ToString()==angle.Name);
            Click("GraphApply");await Task.Delay(80);
            if(!IsSelected("GraphBehaviourEventSource",second.Id)||Find<ComboBox>("GraphBehaviourEventVariable").SelectedItem?.ToString()!=angle.Name||!EndpointLabels("GraphBehaviourEventEndpoint","GraphUserIntEvent")||
                !TipContains(Find<ComboBox>("GraphBehaviourEventEndpoint"),ProjectForge.GameSdk.GraphIntEndpointCatalog.UserEvent))throw new Exception("User event UUID, endpoint or payload variable failed");
            await Reveal("GraphBehaviourEventSource","GraphBehaviourEventEndpoint","user-csharp-bridge-event-uuid");
            await SelectNode(builtEvent,"GraphBehaviourEventSource");
            var eventTargets=Find<ComboBox>("GraphBehaviourEventSource");
            if(eventTargets.Items.Count!=2||eventTargets.Items.Cast<object>().Any(x=>x.ToString()?.Contains(second.Id.ToString("D"))==true)||!IsSelected("GraphBehaviourEventSource",builtin.Id)||
                !EndpointLabels("GraphBehaviourEventEndpoint","GraphEventAngleSet","GraphEventSpeedChanged"))throw new Exception("Duplicate user event source remained selectable or built-in endpoints changed");
            Click("GraphCheck");await Until(()=>dialog.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.Text==L("GraphValid")),"User C# bridge graph did not validate");
            var unsaved=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(unsaved is null||!source.Bytes.SequenceEqual(unsaved.Bytes))throw new Exception("User C# graph draft wrote before save");
            Click("SaveNow");if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||!await opened)throw new Exception("User bridge graph did not save");
        }
        finally{if(dialog.IsVisible)dialog.Close(false);await opened;}
        var saved=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Saved user bridge graph missing");
        ProjectForge.VisualLogic.GraphNode Node(Guid id)=>saved.Document.Nodes.Single(n=>n.Id==id);
        if(SceneGraphDraft.ReadId(Node(command.Id),"entity_id")!=second.Id||SceneGraphDraft.ReadValue(Node(command.Id),"signal")!=ProjectForge.GameSdk.GraphIntEndpointCatalog.UserCommand||SceneGraphDraft.ReadValue(Node(command.Id),"value")!="137"||
            SceneGraphDraft.ReadId(Node(stop.Id),"entity_id")!=second.Id||SceneGraphDraft.ReadId(Node(stop.Id),"operand_variable_id")!=observed.Id||
            SceneGraphDraft.ReadId(Node(receive.Id),"entity_id")!=second.Id||SceneGraphDraft.ReadValue(Node(receive.Id),"signal")!=ProjectForge.GameSdk.GraphIntEndpointCatalog.UserEvent||SceneGraphDraft.ReadId(Node(receive.Id),"variable_id")!=angle.Id||
            SceneGraphDraft.ReadId(Node(builtEvent),"entity_id")!=builtin.Id||SceneGraphDraft.ReadValue(Node(builtEvent),"signal")!=ProjectForge.GameSdk.GraphIntEndpointCatalog.RotationSpeedChanged||
            authored.Document.Connections.Any(edge=>!saved.Document.Connections.Contains(edge)))throw new Exception("Saved user bridge graph lost exact identity, variable or authored edges");
        // Saved new command/event references prevent disabling the same bridge through the actual inspector.
        RefreshHierarchy(second.Id);var guarded=_currentScene;
        ToggleCSharpGraphBridge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!_bindingBusy,"User bridge disable guard did not finish");
        if(!ReferenceEquals(guarded,_currentScene)||HasChanges||SceneCSharpBehaviour.Read(_currentScene!.Entities.Single(e=>e.Id==second.Id)) is not {GraphBridge:true}||StatusText.Text!=L("BoundGraphBridgeReferenced"))
            throw new Exception("User bridge disable invalidated a saved graph reference");
        var guardGraph=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        if(guardGraph is null||!saved.Bytes.SequenceEqual(guardGraph.Bytes)||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||
            !sourceBytes.SequenceEqual(File.ReadAllBytes(Path.Combine(directory,"Scripts","UserRotor.cs"))))throw new Exception("GUI bridge authoring unexpectedly altered source code or scene");
    }
}
