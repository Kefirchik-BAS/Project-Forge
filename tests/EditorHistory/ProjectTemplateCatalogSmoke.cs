using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the actual welcome catalog and launcher outcome, including unavailable and cancelled drafts.</summary>
    private async Task VerifyProjectTemplateCatalogAsync()
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 100; ++i) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }

        bool contactEnabled = TemplateContactOption.IsEnabled, sessionEnabled = TemplateSessionLabOption.IsEnabled;
        var originalSelection = ProjectTemplateChoice.SelectedItem;
        string? originalName = ProjectNameInput.Text;
        ProjectTemplateBrowserWindow? modal = null;
        try
        {
            // Control availability explicitly so both full and minimal editor packages cover the same UI branch.
            TemplateContactOption.IsEnabled = false;
            TemplateSessionLabOption.IsEnabled = true;
            ProjectTemplateChoice.SelectedItem = TemplateEmptyOption;
            ProjectNameInput.Text = "Каталог-шаблон-тест";
            EditorLocalization.Apply("ru");
            RefreshTemplateSummary();
            Click(FirstProjectHelp);
            await Until(() => OwnedWindows.Any(w => w.Title == EditorLocalization.Get("HelpTitle") && w.IsVisible), "First-project help did not open.");
            var guide = OwnedWindows.Single(w => w.Title == EditorLocalization.Get("HelpTitle") && w.IsVisible);
            try
            {
                var guideSearch = Find<TextBox>(guide, "EditorHelpSearch");
                var guideList = Find<ListBox>(guide, "EditorHelpTopics");
                var guideTitle = Find<TextBlock>(guide, "EditorHelpTopicTitle");
                var guideText = Find<TextBlock>(guide, "EditorHelpDescription");
                if (guideList.SelectedItem as string != "GettingStartedCreate" || guideText.Text?.Contains("Экспедиция") != true)
                    throw new Exception("Getting-started help did not open on the first step.");
                guideSearch.Text = "Game.exe";
                await Until(() => guideList.Items.Cast<string>().Contains("GettingStartedExport"), "Export guide search failed.");
                guideList.SelectedItem = "GettingStartedExport";
                await Until(() => guideText.Text?.Contains("Data") == true, "Export guide omitted the full folder.");
                guideSearch.Text = "not-a-help-topic-1234";
                await Until(() => guideList.Items.Count == 0 && guideTitle.Text == EditorLocalization.Get("HelpNoResults") && guideText.Text == "", "Empty help search left stale details.");
                guideSearch.Text = "";
                await Until(() => guideList.Items.Count > 10, "Help search did not restore topics.");
                CaptureTestWindow(guide, "first-project-guide");
            }
            finally { guide.Close(); }
            if (_currentProject is not null || ProjectNameInput.Text != "Каталог-шаблон-тест" || ProjectTemplateChoice.SelectedItem != TemplateEmptyOption)
                throw new Exception("Opening or searching the guide changed the launcher.");
            var entries = TemplateCatalogEntries();
            if (entries.Length != ProjectTemplateChoice.Items.Count ||
                entries.Select(row => row.Id).Distinct().Count() != entries.Length ||
                entries.Any(row => row.Category == ProjectTemplateCategory.Other) ||
                ProjectTemplateSummary.Text?.Contains("Пустая сцена", StringComparison.Ordinal) != true)
                throw new Exception("Template metadata is incomplete or launcher summary is stale.");
            if (!ProjectTemplateCatalog.Filter(entries, null, false, "session numbers").Any(row => row.Id == "TemplateSessionLabOption") ||
                ProjectTemplateCatalog.Filter(entries, ProjectTemplateCategory.Physics, true, "contacts").Any(row => row.Id == "TemplateContactOption"))
                throw new Exception("Bilingual or availability filtering failed.");

            async Task<ProjectTemplateBrowserWindow> Open()
            {
                Click(BrowseProjectTemplates);
                await Until(() => OwnedWindows.OfType<ProjectTemplateBrowserWindow>().Any(w => w.IsVisible), "Template catalog did not open.");
                return OwnedWindows.OfType<ProjectTemplateBrowserWindow>().Single(w => w.IsVisible);
            }

            modal = await Open();
            var list = Find<ListBox>(modal, "TemplateCatalogList");
            var search = Find<TextBox>(modal, "TemplateCatalogSearch");
            var category = Find<ComboBox>(modal, "TemplateCatalogCategory");
            var only = Find<CheckBox>(modal, "TemplateCatalogAvailableOnly");
            var choose = Find<Button>(modal, "TemplateCatalogChoose");
            search.Text = "no-possible-template-12345";
            await Until(() => list.Items.Count == 0 && !choose.IsEnabled, "An empty catalog search permitted selection.");
            search.Text = "";
            category.SelectedItem = category.Items.Cast<object>().Single(item =>
                item.ToString() == EditorLocalization.Get("TemplateCatalogPhysics"));
            await Until(() => list.Items.Count > 0 && list.Items.OfType<ProjectTemplateEntry>().All(row => row.Category == ProjectTemplateCategory.Physics),
                "Template category filter did not apply.");
            list.SelectedItem = list.Items.OfType<ProjectTemplateEntry>().Single(row => row.Id == "TemplateContactOption");
            if (choose.IsEnabled || Find<TextBlock>(modal, "TemplateCatalogAvailability").Text?.Contains("Box2D", StringComparison.Ordinal) != true)
                throw new Exception("Missing physics template was not explained or blocked.");
            Click(choose);
            if (!modal.IsVisible) throw new Exception("Disabled template closed the catalog.");
            only.IsChecked = true;
            await Until(() => list.Items.OfType<ProjectTemplateEntry>().All(row => row.Available), "Available-only template filter failed.");
            Click(Find<Button>(modal, "TemplateCatalogCancel"));
            await Until(() => !modal.IsVisible, "Cancel did not close the catalog.");
            if (ProjectTemplateChoice.SelectedItem != TemplateEmptyOption || ProjectNameInput.Text != "Каталог-шаблон-тест" || _currentProject is not null)
                throw new Exception("Cancelled template browse modified the project launcher.");

            modal = await Open();
            list = Find<ListBox>(modal, "TemplateCatalogList");
            Find<TextBox>(modal, "TemplateCatalogSearch").Text = "session numbers";
            await Until(() => list.Items.Count == 1, "English search failed in Russian editor.");
            list.SelectedIndex = 0;
            if (((ProjectTemplateEntry)list.SelectedItem!).Id != "TemplateSessionLabOption" ||
                ProjectTemplateChoice.SelectedItem != TemplateEmptyOption || !Find<Button>(modal, "TemplateCatalogChoose").IsEnabled)
                throw new Exception("Template draft selection modified launcher before confirmation.");
            CaptureTestWindow(modal, "project-template-catalog");
            Click(Find<Button>(modal, "TemplateCatalogChoose"));
            await Until(() => ProjectTemplateChoice.SelectedItem == TemplateSessionLabOption, "Selected template did not return by identity.");
            if (ProjectNameInput.Text != "Каталог-шаблон-тест" || _currentProject is not null ||
                ProjectTemplateSummary.Text?.Contains("визуальный граф", StringComparison.Ordinal) != true)
                throw new Exception("Confirming template changed the project name or created a project.");
            EditorLocalization.Apply("en");
            RefreshTemplateSummary();
            if (ProjectTemplateSummary.Text?.Contains("visual graph", StringComparison.Ordinal) != true)
                throw new Exception("Template description did not localize.");
            modal = await Open();
            Find<TextBox>(modal, "TemplateCatalogSearch").Text = "лабиринт";
            await Until(() => Find<ListBox>(modal, "TemplateCatalogList").Items.OfType<ProjectTemplateEntry>().Any(row => row.Id == "TemplateTileMapOption"),
                "Russian search failed in English editor.");
            Click(Find<Button>(modal, "TemplateCatalogCancel"));
            await Until(() => !modal.IsVisible, "English cancel failed.");
        }
        finally
        {
            if (modal is { IsVisible: true }) modal.Close();
            TemplateContactOption.IsEnabled = contactEnabled;
            TemplateSessionLabOption.IsEnabled = sessionEnabled;
            ProjectTemplateChoice.SelectedItem = originalSelection;
            ProjectNameInput.Text = originalName;
            EditorLocalization.Apply("ru");
            RefreshTemplateSummary();
        }
    }
}
