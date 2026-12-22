using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Avalonia;
namespace ProjectForge.Editor;
/// <summary>Stores editor-wide preferences and applies localized UI resources.</summary>
internal static class EditorPreferences
{
    private static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ProjectForge", "editor-settings.json");
    /// <summary>Loads the saved language, defaulting to Russian.</summary>
    public static string LoadLanguage() { try { if (!File.Exists(FilePath)) return "ru"; using var document = JsonDocument.Parse(File.ReadAllText(FilePath)); return document.RootElement.TryGetProperty("language", out var value) && value.GetString() == "en" ? "en" : "ru"; } catch { return "ru"; } }
    /// <summary>Persists the language preference atomically.</summary>
    public static void SaveLanguage(string language) { Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!); var temporary = FilePath + ".tmp"; File.WriteAllText(temporary, JsonSerializer.Serialize(new { language = language == "en" ? "en" : "ru" })); File.Move(temporary, FilePath, true); }
}
/// <summary>Provides runtime-switchable Russian and English editor text.</summary>
internal static class EditorLocalization
{
    private static string _language = "ru";
    private static readonly Dictionary<string, (string Ru, string En)> Dialogs = new()
    {
        ["NothingSelected"] = ("Ничего не выбрано", "Nothing selected"), ["DefaultProjectName"] = ("Моя первая игра", "My First Game"),
        ["DeleteProjectTitle"] = ("Удаление проекта", "Delete project"), ["DeleteProjectMessage"] = ("Проект «{0}» и все файлы в его папке будут безвозвратно удалены. Продолжить?", "Project “{0}” and all files in its folder will be permanently deleted. Continue?"),
        ["Cancel"] = ("Отмена", "Cancel"), ["DeletePermanently"] = ("Удалить навсегда", "Delete permanently"), ["UnsafeProjectPath"] = ("Путь проекта не прошёл проверку безопасности.", "The project path failed safety validation."), ["CouldNotDeleteProject"] = ("Не удалось удалить проект", "Could not delete project"), ["CouldNotOpenRecent"] = ("Не удалось открыть недавний проект", "Could not open recent project")
    };
    /// <summary>Returns a localized dialog string.</summary>
    public static string Get(string key) => Dialogs.TryGetValue(key, out var value) ? (_language == "en" ? value.En : value.Ru) : key;
    /// <summary>Formats a localized dialog string.</summary>
    public static string Format(string key, params object[] args) => string.Format(System.Globalization.CultureInfo.CurrentCulture, Get(key), args);
    /// <summary>Updates DynamicResource values for the active language.</summary>
    public static void Apply(string language)
    {
        _language = language == "en" ? "en" : "ru"; var app = Application.Current; if (app is null) return;
        var values = new Dictionary<string, (string Ru, string En)>
        {
            ["MenuFile"] = ("Файл", "File"), ["MenuNew"] = ("Создать проект…", "New project…"), ["MenuOpen"] = ("Открыть проект…", "Open project…"), ["MenuSave"] = ("Сохранить проект", "Save project"), ["MenuClose"] = ("Закрыть проект", "Close project"), ["MenuExit"] = ("Выход", "Exit"), ["MenuSettings"] = ("Настройки", "Settings"),
            ["ButtonNew"] = ("Новый проект", "New project"), ["ButtonOpen"] = ("Открыть", "Open"), ["ButtonSave"] = ("Сохранить", "Save"), ["ButtonImport"] = ("Импорт спрайта", "Import sprite"), ["ButtonRun"] = ("Запуск", "Run"), ["ButtonPause"] = ("Пауза", "Pause"), ["ButtonStop"] = ("Остановить", "Stop"),
            ["WelcomeSubtitle"] = ("Создавайте игры, сцены и интерактивные миры в Project Forge.", "Create games, scenes and interactive worlds with Project Forge."), ["LabelLanguage"] = ("Язык:", "Language:"), ["HeadingCreate"] = ("Новый проект", "New project"), ["ButtonCreate"] = ("Создать новый проект", "Create new project"), ["ButtonOpenProject"] = ("Открыть существующий проект", "Open existing project"), ["HeadingRecent"] = ("Недавно открытые проекты", "Recent projects"), ["ButtonOpenRecent"] = ("Открыть", "Open"), ["ButtonRemoveRecent"] = ("Убрать из списка", "Remove from list"), ["ButtonDeleteProject"] = ("Удалить с диска", "Delete from disk"),
            ["HeadingProject"] = ("ПРОЕКТ", "PROJECT"), ["HeadingHierarchy"] = ("ИЕРАРХИЯ", "HIERARCHY"), ["ButtonAdd"] = ("+ Объект", "+ Object"), ["ButtonDelete"] = ("Удалить", "Delete"), ["HeadingFiles"] = ("ФАЙЛЫ", "FILES"), ["HeadingInspector"] = ("ИНСПЕКТОР", "INSPECTOR"), ["HeadingObject"] = ("ОБЪЕКТ", "OBJECT"), ["CheckEnabled"] = ("Активен", "Enabled"), ["LabelName"] = ("Имя", "Name"), ["ButtonApplyName"] = ("Применить имя", "Apply name"), ["HeadingTransform"] = ("ТРАНСФОРМАЦИЯ 2D", "TRANSFORM 2D"), ["LabelX"] = ("Позиция X", "Position X"), ["LabelY"] = ("Позиция Y", "Position Y"), ["LabelRotation"] = ("Поворот °", "Rotation °"), ["LabelScaleX"] = ("Масштаб X", "Scale X"), ["LabelScaleY"] = ("Масштаб Y", "Scale Y"), ["ButtonApplyTransform"] = ("Применить трансформацию", "Apply transform"), ["HeadingSettings"] = ("НАСТРОЙКИ ПРОЕКТА", "PROJECT SETTINGS"), ["HeadingOutput"] = ("ВЫВОД", "OUTPUT")
        };
        foreach (var pair in values) app.Resources[pair.Key] = _language == "en" ? pair.Value.En : pair.Value.Ru;
    }
}