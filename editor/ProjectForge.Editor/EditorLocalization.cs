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
            ["PendingTitle"] = ("Несохранённые изменения", "Unsaved changes"),
            ["PendingPrompt"] = ("Сохранить изменения сцены в проекте «{0}»?", "Save scene changes in “{0}”?"),
            ["SkipSave"] = ("Не сохранять", "Discard"),
            ["SaveNow"] = ("Сохранить", "Save"),
            ["SavedProjectName"] = ("Проект «{0}» сохранён", "Saved “{0}”"),
            ["SaveFailed"] = ("Не удалось сохранить проект", "Could not save project"),
            ["CopySuffix"] = (" (копия)", " (copy)"),
            ["Undone"] = ("Изменение отменено", "Edit undone"),
            ["Redone"] = ("Изменение повторено", "Edit redone"),
            ["SelectVisibleMenu"] = ("Выделить все в списке    Ctrl+A", "Select all in list    Ctrl+A"),
            ["GroupCopied"] = ("Создано копий · {0}", "Copies created · {0}"),
            ["ArrangeRow"] = ("Выровнять в ряд", "Align in a row"),
            ["ArrangeColumn"] = ("Выровнять в столбец", "Align in a column"),
            ["SpaceX"] = ("Распределить по горизонтали", "Distribute horizontally"),
            ["SpaceY"] = ("Распределить по вертикали", "Distribute vertically"),
            ["SpaceMinimum"] = ("Выберите хотя бы три объекта.", "Select at least three objects."),
            ["AlignMinimum"] = ("Выберите хотя бы два объекта.", "Select at least two objects."),
            ["Arranged"] = ("Объекты упорядочены.", "Objects arranged."),
            ["Duplicated"] = ("Копия объекта создана", "Object duplicated"),
        ["PreviewAccessDenied"] = ("Нет доступа к проекту «{0}». Проверьте права на чтение папки и запись журнала проекта. {1}", "Access denied for project “{0}”. Check folder read access and project journal write access. {1}"),
        ["CameraHeading"] = ("Камера 2D", "2D camera"),
        ["CameraFree"] = ("Свободная камера", "Free camera"),
        ["CameraZoomLabel"] = ("Масштаб (0,15–4)", "Zoom (0.15–4)"),
        ["CameraAssign"] = ("Следить за объектом", "Follow object"),
        ["CameraApplyZoom"] = ("Применить масштаб", "Apply zoom"),
        ["CameraClear"] = ("Сброс", "Reset"),
        ["CameraZoomError"] = ("Масштаб камеры должен быть от 0,15 до 4.", "Camera zoom must be between 0.15 and 4."),
        ["CameraUpdated"] = ("Камера обновлена для следующего запуска F5.", "Camera updated for the next preview."),
        ["CameraFollowOn"] = ("Камера: следить", "Camera: follow"),
        ["CameraFollowOff"] = ("Камера: свободно", "Camera: free"),
        ["PlayerAuto"] = ("Управление выделенным объектом", "Control selected object"),
        ["PlayerDisabled"] = (" (отключён)", " (disabled)"),
        ["ChoosePlayer"] = ("Назначить", "Assign"),
        ["ApplySpeed"] = ("Применить", "Apply"),
        ["PlayerUpdated"] = ("Управление обновлено. Изменения вступят в силу при следующем запуске F5.", "Controls updated for the next preview."),
        ["MovementKeysError"] = ("Укажите четыре разные латинские буквы: вверх, влево, вниз, вправо.", "Enter four different Latin letters: up, left, down, right."),
        ["PlayerSpeedError"] = ("Введите скорость от 1 до 10 000 единиц в секунду.", "Enter a speed from 1 to 10,000 units per second."),
        ["PreviewSelectToMove"] = ("Для управления выделите активный объект перед F5", "Select an active object before F5 to move it"),
        ["PreviewStop"] = ("Стоп", "Stop"),
        ["PreviewClosed"] = ("Предпросмотр остановлен", "Preview stopped"),
        ["PreviewActiveCount"] = ("Предпросмотр запущен. Активных объектов", "Preview running. Active objects"),
        ["NewEntity"] = ("Объект {0}", "Object {0}"),
        ["EntityAdded"] = ("Создан объект «{0}»", "Created object “{0}”"),
        ["NothingSelected"] = ("Ничего не выбрано", "Nothing selected"), ["DefaultProjectName"] = ("Моя первая игра", "My First Game"),
        ["DeleteProjectTitle"] = ("Удаление проекта", "Delete project"), ["DeleteProjectMessage"] = ("Проект «{0}» и все файлы в его папке будут безвозвратно удалены. Продолжить?", "Project “{0}” and all files in its folder will be permanently deleted. Continue?"),
        ["RuntimePreviewWindowTitle"] = ("Project Forge — Предпросмотр игры", "Project Forge — Runtime Preview"), ["RuntimePreviewHeader"] = ("ИГРОВОЙ ПРОЦЕСС ECS • ПРОСМОТР 2D", "NATIVE ECS RUNTIME • 2D PREVIEW"), ["RuntimePreviewGpuUnavailable"] = ("Нативный GPU-рендерер недоступен в этой сборке", "Native GPU renderer is unavailable in this build"), ["RuntimePreviewNativeRenderer"] = ("Нативный рендерер: {0}", "Native renderer: {0}"), ["ButtonGpuDiagnostics"] = ("GPU-диагностика", "GPU diagnostics"), ["Button2DPreview"] = ("Просмотр 2D", "2D preview"), ["ButtonFitView"] = ("Вписать всё", "Fit all"), ["ButtonPause"] = ("Пауза", "Pause"), ["ButtonResume"] = ("Продолжить", "Resume"), ["ButtonStep"] = ("Шаг", "Step"), ["Cancel"] = ("Отмена", "Cancel"), ["DeletePermanently"] = ("Удалить навсегда", "Delete permanently"), ["UnsafeProjectPath"] = ("Путь проекта не прошёл проверку безопасности.", "The project path failed safety validation."), ["CouldNotDeleteProject"] = ("Не удалось удалить проект", "Could not delete project"), ["CouldNotOpenRecent"] = ("Не удалось открыть недавний проект", "Could not open recent project")
    };
    /// <summary>Translates common editor status and log messages for the selected language.</summary>
    public static string Translate(string message)
    {
        var values = new Dictionary<string, (string Ru, string En)>
        {
            ["Project Forge editor started."] = ("Редактор Project Forge запущен.", "Project Forge editor started."),
            ["Enter a project name first."] = ("Сначала укажите название проекта.", "Enter a project name first."),
            ["Could not create project"] = ("Не удалось создать проект", "Could not create project"),
            ["Could not open project"] = ("Не удалось открыть проект", "Could not open project"),
            ["There is no project to save."] = ("Нет проекта для сохранения.", "There is no project to save."),
            ["Could not save project"] = ("Не удалось сохранить проект", "Could not save project"),
            ["Project closed."] = ("Проект закрыт.", "Project closed."),
            ["Open a project before starting preview."] = ("Сначала откройте проект.", "Open a project before starting preview."),
            ["The runtime is already active."] = ("Среда выполнения уже запущена.", "The runtime is already active."),
            ["Could not start runtime preview"] = ("Не удалось запустить предпросмотр", "Could not start runtime preview"),
            ["Runtime paused."] = ("Среда выполнения приостановлена.", "Runtime paused."),
            ["Runtime resumed."] = ("Среда выполнения продолжена.", "Runtime resumed."),
            ["No runtime session is active."] = ("Среда выполнения не запущена.", "No runtime session is active."),
            ["Runtime stopped."] = ("Среда выполнения остановлена.", "Runtime stopped."),
            ["Open a project before adding scene objects."] = ("Сначала откройте проект, чтобы добавлять объекты.", "Open a project before adding scene objects."),
            ["Open a project before importing a sprite."] = ("Сначала откройте проект, чтобы импортировать спрайт.", "Open a project before importing a sprite."),
            ["Sprite imported. Save the project to persist the scene reference."] = ("Спрайт импортирован. Сохраните проект.", "Sprite imported. Save the project to persist the scene reference."),
            ["Could not import sprite"] = ("Не удалось импортировать спрайт", "Could not import sprite"),
            ["Select an object to delete."] = ("Выберите объект для удаления.", "Select an object to delete."),
            ["Select an object before editing its name."] = ("Выберите объект перед изменением имени.", "Select an object before editing its name."),
            ["Select an object before editing its transform."] = ("Выберите объект перед изменением трансформации.", "Select an object before editing its transform."),
            ["Transform updated. Save the project to persist the change."] = ("Трансформация обновлена. Сохраните проект.", "Transform updated. Save the project to persist the change."),
            ["Object position updated. Save the project to persist the change."] = ("Положение объекта обновлено. Сохраните проект.", "Object position updated. Save the project to persist the change."),
            ["Runtime advanced by one fixed step."] = ("Выполнен один шаг симуляции.", "Runtime advanced by one fixed step."),
            ["Executed one paused native ECS fixed step."] = ("Выполнен один шаг приостановленной симуляции ECS.", "Executed one paused native ECS fixed step."),
            ["Could not step native runtime"] = ("Не удалось выполнить шаг симуляции", "Could not step native runtime")
        };
        if (message.StartsWith("ViewportZoom|", StringComparison.Ordinal)) { var zoom = message["ViewportZoom|".Length..]; return _language == "ru" ? "Масштаб: " + zoom + "%" : "Zoom: " + zoom + "%"; }
        if (values.TryGetValue(message, out var value)) return _language == "en" ? value.En : value.Ru;
        if (_language == "ru" && message.StartsWith("Project open: ", StringComparison.Ordinal)) return "Проект открыт: " + message["Project open: ".Length..];
        if (_language == "ru" && message.StartsWith("Native ECS runtime preview is open — ", StringComparison.Ordinal)) return "Открыт предпросмотр ECS — " + message["Native ECS runtime preview is open — ".Length..];
        return message;
    }
    /// <summary>Formats the viewport zoom status using the active interface language.</summary>
    public static string Format(string key, double value) => key == "ViewportZoom" ? $"ViewportZoom|{value:0}" : Format(key, (object)value);

    /// <summary>Returns a localized dialog string.</summary>
    public static string Get(string key)
    {
        if (Dialogs.TryGetValue(key, out var value)) return _language == "en" ? value.En : value.Ru;
        if (Application.Current is { } app && app.Resources.TryGetResource(key, null, out var resource) && resource is string text)
            return text;
        return key;
    }
    /// <summary>Formats a localized dialog string.</summary>
    public static string Format(string key, params object[] args) => string.Format(System.Globalization.CultureInfo.CurrentCulture, Get(key), args);
    /// <summary>Updates DynamicResource values for the active language.</summary>
    public static void Apply(string language)
    {
        _language = language == "en" ? "en" : "ru"; var app = Application.Current; if (app is null) return;
        var values = new Dictionary<string, (string Ru, string En)>
        {
            ["SelectionGroup"] = ("Выбрано объектов: {0}. Перемещайте группу на сцене.", "Objects selected: {0}. Drag the group in the scene."),
            ["GroupSingleOnly"] = ("Выберите один объект для этой операции.", "Select one object for this operation."),
            ["GroupDeleted"] = ("Удалено объектов: {0}.", "Deleted objects: {0}."),
            ["SnapGroup"] = ("Привязать выделение к сетке", "Snap selection to grid"),
            ["GridTitle"] = ("Сетка · {0}", "Grid · {0}"),
            ["HideLines"] = ("Скрыть сетку", "Hide grid"),
            ["ShowLines"] = ("Показать сетку", "Show grid"),
            ["ManualSnap"] = ("Привязка только с Shift", "Snap only with Shift"),
            ["AlwaysSnap"] = ("Включить постоянную привязку", "Enable continuous snapping"),
            ["TransformHelp"] = ("Рамка · Ctrl — добавить · Стрелки — сдвиг · Shift — сетка", "Drag a box · Ctrl adds · Arrows move · Shift snaps"),
            ["LayerUp"] = ("↑ Выше", "↑ Forward"),
            ["LayerDown"] = ("↓ Ниже", "↓ Backward"),
            ["LayerMenu"] = ("Слои", "Layers"),
            ["HideObjects"] = ("Скрыть", "Hide"),
            ["RevealObjects"] = ("Показать", "Show"),
            ["LockObjects"] = ("Закрепить", "Lock"),
            ["UnlockObjects"] = ("Открепить", "Unlock"),
            ["RevealAll"] = ("Показать все объекты", "Show all objects"),
            ["UnlockAll"] = ("Открепить все объекты", "Unlock all objects"),
            ["ProtectedSelection"] = ("Сначала открепите объекты в иерархии.", "Unlock the objects in the hierarchy first."),
            ["LayerState"] = ("Скрыто · {0}   Закреплено · {1}", "Hidden · {0}   Locked · {1}"),
            ["BringFront"] = ("На передний план", "Bring to front"),
            ["SendBack"] = ("На задний план", "Send to back"),
            ["CheckGpu"] = ("Проверить GPU", "Test GPU"),
            ["CheckGpuHint"] = ("Должны появиться три логотипа. Центральный крупнее, боковые наклонены.", "Expect three logos with a larger center and tilted sides."),
            ["HomeLabel"] = ("Главная", "Home"),
            ["WelcomeTitle"] = ("Добро пожаловать!", "Welcome!"),
            ["RecentLabel"] = ("Недавние", "Recent"),
            ["RecentEmptyHint"] = ("Здесь появятся проекты, которые вы откроете.", "Projects you open will appear here."),
            ["MaskBrush"] = ("Кисть", "Brush"),
            ["MaskBucket"] = ("Заливка", "Flood fill"),
            ["MaskRect"] = ("Прямоугольник", "Rectangle"),
            ["MaskEllipse"] = ("Эллипс", "Ellipse"),
            ["PolygonTool"] = ("Многоугольник", "Polygon"),
            ["CloseContour"] = ("Замкнуть контур", "Close contour"),
            ["ColliderHeader"] = ("КОЛЛАЙДЕР 2D", "2D COLLIDER"),
            ["NoCollider"] = ("Нет коллайдера", "No collider"),
            ["BoxShape"] = ("Прямоугольник", "Rectangle"),
            ["CleanSpecks"] = ("Убрать точки до 3 клеток", "Remove specks up to 3 cells"),
            ["FillHoles"] = ("Заполнить отверстия", "Fill enclosed holes"),
            ["KeepLargest"] = ("Оставить крупнейшую часть", "Keep largest region"),
            ["GrowShape"] = ("Расширить на 1 клетку", "Expand by 1 cell"),
            ["ShrinkShape"] = ("Сузить на 1 клетку", "Contract by 1 cell"),
            ["FlipHorizontal"] = ("Отразить по горизонтали", "Flip horizontally"),
            ["FlipVertical"] = ("Отразить по вертикали", "Flip vertically"),
            ["InvertCells"] = ("Инвертировать маску", "Invert mask"),
            ["MaskProcess"] = ("Обработка", "Process mask"),
            ["MaskShape"] = ("Маска столкновений", "Collision mask"),
            ["MaskResolution"] = ("Сетка маски", "Mask grid"),
            ["RedoStroke"] = ("Повторить", "Redo"),
            ["BrushWidth"] = ("Кисть", "Brush"),
            ["BoxRange"] = ("Допустимые размеры от 0,1 до 20 000.", "Dimensions must be between 0.1 and 20,000."),
            ["ShapeSaved"] = ("Коллайдер обновлён", "Collider updated"),
            ["Eraser"] = ("Ластик", "Eraser"),
            ["MaskApply"] = ("Применить", "Apply"),
            ["CloseMask"] = ("Отмена", "Cancel"),
            ["ClearShape"] = ("Очистить", "Clear"),
            ["FillShape"] = ("Заполнить", "Fill"),
            ["UndoStroke"] = ("Отменить", "Undo"),
            ["AutoShape"] = ("По альфе", "From alpha"),
            ["PaintShape"] = ("Кисть", "Paint"),
            ["AlphaThreshold"] = ("Порог альфа-канала", "Alpha threshold"),
            ["BoxSize"] = ("Ширина × высота", "Width × height"),
            ["AllShapes"] = ("Показать все контуры", "Show all outlines"),
            ["ResizeShape"] = ("Применить", "Apply"),
            ["ColliderOffset"] = ("Смещение центра X / Y", "Center offset X / Y"),
            ["DynamicBody"] = ("Динамическое тело (Box2D)", "Dynamic body (Box2D)"),
            ["BodyDensity"] = ("Плотность, кг/м²", "Density, kg/m²"),
            ["BodyFriction"] = ("Трение", "Friction"),
            ["BodyBounce"] = ("Упругость", "Restitution"),
            ["BodyGravity"] = ("Гравитация ×", "Gravity ×"),
            ["BodyRange"] = ("Плотность 0,01–1000, трение 0–10, упругость 0–1, гравитация от −100 до 100.", "Density 0.01–1000, friction 0–10, restitution 0–1, gravity −100 to 100."),
            ["DynamicHint"] = ("Сборка Box2D. Назначьте тело игроком для управления. Масса зависит от площади и плотности.", "Box2D build. Assign this body as player to control it. Mass depends on area and density."),
            ["DynamicTriggerConflict"] = ("Отключите триггер для динамического тела.", "Disable trigger mode for a dynamic body."),
            ["PhysicsBuildRequired"] = ("Для динамических тел нужна сборка редактора с Box2D.", "Dynamic bodies require the Box2D editor build."),
            ["PhysicsGeometry"] = ("Коллайдер «{0}» выходит за пределы Box2D. Допустимо до 4096 частей размером от 1 до 100000 единиц по каждой оси.", "Collider '{0}' exceeds Box2D limits. Use up to 4096 parts measuring 1 to 100000 units on each axis."),
            ["TriggerMode"] = ("Триггер (не блокирует)", "Trigger (non-blocking)"),
            ["TriggerEnter"] = ("Триггер: {0} → вход", "Trigger: {0} → enter"),
            ["TriggerExit"] = ("Триггер: {0} → выход", "Trigger: {0} → exit"),
            ["TriggerOverflow"] = ("Пропущено событий триггера: {0}", "Dropped trigger events: {0}"),
            ["ColliderLayer"] = ("Слой объекта", "Object layer"),
            ["ColliderFilter"] = ("Столкновения со слоями", "Collides with layers"),
            ["ColliderSettingsRange"] = ("Смещение от −10 000 до 10 000, слой от 1 до 8.", "Offset from −10,000 to 10,000, layer from 1 to 8."),
            ["BoxHelp"] = ("В F5 оба коллайдера должны разрешать слой друг друга. Изменения сохранит «Применить».", "In F5, both colliders must allow each other’s layer. Use Apply to save."),
            ["PlayerHeading"] = ("ИГРОК", "PLAYER"),
            ["MovementKeysLabel"] = ("Клавиши: ↑ ← ↓ → (4 латинские буквы); стрелки всегда работают", "Keys: ↑ ← ↓ → (4 Latin letters); arrows always work"),
            ["MovementKeysApply"] = ("Применить клавиши", "Apply keys"),
            ["MovementKeysReset"] = ("WASD", "WASD"),
            ["PlayerSpeedLabel"] = ("Скорость, ед/с", "Speed, units/s"),
            ["PlayerReset"] = ("Сброс", "Reset"),
            ["MenuEdit"] = ("Правка", "Edit"),
            ["MenuUndo"] = ("Отменить    Ctrl+Z", "Undo    Ctrl+Z"),
            ["MenuRedo"] = ("Повторить    Ctrl+Y", "Redo    Ctrl+Y"),
            ["CopyObjectsMenu"] = ("Копировать    Ctrl+C", "Copy    Ctrl+C"),
            ["CutObjectsMenu"] = ("Вырезать    Ctrl+X", "Cut    Ctrl+X"),
            ["PasteObjectsMenu"] = ("Вставить в центр вида    Ctrl+V", "Paste at view center    Ctrl+V"),
            ["PasteOriginalMenu"] = ("Вставить на прежнее место    Ctrl+Shift+V", "Paste in place    Ctrl+Shift+V"),
            ["FocusObjectsMenu"] = ("Показать выделение    Shift+F", "Frame selection    Shift+F"),
            ["ObjectsCopied"] = ("Скопировано объектов · {0}", "Objects copied · {0}"),
            ["ObjectsCut"] = ("Вырезано объектов · {0}", "Objects cut · {0}"),
            ["ObjectsPasted"] = ("Вставлено объектов · {0}", "Objects pasted · {0}"),
            ["ObjectClipboardEmpty"] = ("Буфер объектов пуст", "Object clipboard is empty"),
            ["SelectForClipboard"] = ("Сначала выделите объекты", "Select objects first"),
            ["MenuDuplicate"] = ("Дублировать    Ctrl+D", "Duplicate    Ctrl+D"),
            ["MenuFile"] = ("Файл", "File"), ["MenuNew"] = ("Создать проект…", "New project…"), ["MenuOpen"] = ("Открыть проект…", "Open project…"), ["MenuSave"] = ("Сохранить проект", "Save project"), ["MenuClose"] = ("Закрыть проект", "Close project"), ["MenuExit"] = ("Выход", "Exit"), ["ResetPanels"] = ("Сбросить размеры панелей", "Reset panel sizes"), ["MenuSettings"] = ("Настройки", "Settings"),
            ["ButtonFitView"] = ("Вписать всё", "Fit all"), ["ButtonNew"] = ("Новый проект", "New project"), ["ButtonOpen"] = ("Открыть", "Open"), ["ButtonSave"] = ("Сохранить", "Save"), ["ButtonImport"] = ("Импорт спрайта", "Import sprite"), ["ButtonRun"] = ("Запуск", "Run"), ["ButtonPause"] = ("Пауза", "Pause"), ["ButtonResume"] = ("Продолжить", "Resume"), ["ButtonStep"] = ("Шаг", "Step"), ["ButtonStop"] = ("Остановить", "Stop"),
            ["WelcomeSubtitle"] = ("Создавайте игры, сцены и интерактивные миры в Project Forge.", "Create games, scenes and interactive worlds with Project Forge."), ["LabelLanguage"] = ("Язык:", "Language:"), ["HeadingCreate"] = ("Новый проект", "New project"), ["ButtonCreate"] = ("Создать новый проект", "Create new project"), ["ButtonOpenProject"] = ("Открыть существующий проект", "Open existing project"), ["HeadingRecent"] = ("Недавно открытые проекты", "Recent projects"), ["ButtonOpenRecent"] = ("Открыть", "Open"), ["ButtonRemoveRecent"] = ("Убрать из списка", "Remove from list"), ["ButtonDeleteProject"] = ("Удалить с диска", "Delete from disk"),
            ["NoProjectOpen"] = ("Проект не открыт", "No project open"),
            ["StartProjectHint"] = ("Создайте проект или откройте существующий.", "Create a project or open an existing one."),
            ["ZeroObjects"] = ("0 объектов", "0 objects"),
            ["DefaultSceneTitle"] = ("Сцена: Main", "Scene: Main"),
            ["ViewportTitle"] = ("ПРОСМОТР 2D", "2D VIEWPORT"),
            ["EmptySceneHint"] = ("Добавьте объект или импортируйте спрайт", "Add an object or import a sprite"),
            ["ProjectFormat"] = ("Формат: forge-project", "Format: forge-project"),
            ["ProjectScripting"] = ("Скрипты: C#", "Scripting: C#"),
            ["ProjectTarget"] = ("Платформа: Desktop", "Target: Desktop"),
            ["StatusReady"] = ("Готово — проект не открыт", "Ready — no project open"),
            ["EditorFooter"] = ("РЕДАКТОР PROJECT FORGE", "PROJECT FORGE EDITOR"),
            ["SceneTitle"] = ("Сцена: {0}", "Scene: {0}"),
            ["SceneTitleWithCount"] = ("Сцена · {0}  ({1})", "Scene · {0}  ({1})"),
            ["HeadingScenes"] = ("СЦЕНЫ", "SCENES"),
            ["NewSceneName"] = ("Имя новой сцены", "New scene name"),
            ["CreateScene"] = ("Создать сцену", "Create scene"),
            ["SceneOpened"] = ("Открыта сцена «{0}»", "Opened scene “{0}”"),
            ["SceneOpenFailed"] = ("Не удалось открыть или создать сцену", "Could not open or create scene"),
            ["HeadingAnimation"] = ("АНИМАЦИЯ 2D", "2D ANIMATION"),
            ["AnimationHint"] = ("Выберите спрайт слева, затем добавьте кадр. Порядок кадров сверху вниз.", "Select a sprite on the left, then add a frame. Frames play top to bottom."),
            ["AddAnimationFrame"] = ("Добавить кадр", "Add frame"),
            ["RemoveAnimationFrame"] = ("Убрать кадр", "Remove frame"),
            ["AnimationRate"] = ("Кадров/сек", "Frames/sec"),
            ["AnimationLoop"] = ("Повтор", "Loop"),
            ["ApplyAnimation"] = ("Применить настройки", "Apply playback"),
            ["ClearAnimation"] = ("Удалить анимацию", "Remove animation"),
            ["AnimationRateError"] = ("Укажите целое число от 1 до 60.", "Enter an integer from 1 to 60."),
            ["SheetGridHint"] = ("Для спрайт-листа выберите изображение слева и укажите сетку.", "Select a sprite sheet on the left and enter its grid."),
            ["SheetColumns"] = ("Столбцы", "Columns"),
            ["SheetRows"] = ("Строки", "Rows"),
            ["ImportSheetFrames"] = ("Нарезать в анимацию", "Slice into animation"),
            ["SheetGridError"] = ("Нужна ровная сетка 2–256 кадров, не превышающая остаток анимации. Лист до 4096×4096.", "Use an evenly divisible grid of 2–256 frames within the remaining clip capacity. Sheet up to 4096×4096."),
            ["SheetImportError"] = ("Не удалось нарезать лист. Проверьте изображение и доступ к папке спрайтов.", "Could not slice the sheet. Check the image and sprite folder access."),
            ["SheetImported"] = ("Добавлено кадров: {0}. F5 для просмотра.", "Added frames: {0}. F5 to preview."),
            ["AnimationMotionOnly"] = ("Только при движении игрока", "Only while player moves"),
            ["MoveAnimationFrameUp"] = ("↑ Кадр", "↑ Frame"),
            ["MoveAnimationFrameDown"] = ("↓ Кадр", "↓ Frame"),
            ["AnimationUpdated"] = ("Анимация обновлена. F5 для просмотра.", "Animation updated. F5 to preview."),
            ["HeadingPrefabs"] = ("ШАБЛОНЫ ОБЪЕКТОВ", "OBJECT TEMPLATES"),
            ["PrefabName"] = ("Имя шаблона", "Template name"),
            ["SavePrefab"] = ("Сохранить как шаблон", "Save as template"),
            ["InsertPrefab"] = ("Вставить копию", "Insert copy"),
            ["RefreshPrefabs"] = ("Обновить шаблоны", "Refresh templates"),
            ["PrefabSaved"] = ("Шаблон сохранён в проекте.", "Template saved in project."),
            ["PrefabInserted"] = ("Копия шаблона добавлена в сцену.", "Template copy inserted into scene."),
            ["PrefabFailed"] = ("Не удалось обработать шаблон.", "Template operation failed."),
            ["HeadingSpriteAssets"] = ("СПРАЙТЫ", "SPRITES"),
            ["AssignSprite"] = ("Применить спрайт", "Apply sprite"),
            ["RefreshSpriteAssets"] = ("Обновить список спрайтов", "Refresh sprite list"),
            ["NoSpriteAssigned"] = ("Спрайт не назначен", "No sprite assigned"),
            ["RemoveSprite"] = ("Снять спрайт", "Remove sprite"),
            ["SpriteAssigned"] = ("Спрайт назначен", "Sprite assigned"),
            ["SpriteRemoved"] = ("Спрайт снят. Файл сохранён.", "Sprite removed. File retained."),
            ["SpriteUnavailable"] = ("Не удалось загрузить спрайт проекта.", "Could not load the project sprite."),
            ["SpriteAssetSearch"] = ("Поиск спрайтов", "Find sprites"),
            ["SpriteAssetCount"] = ("Спрайтов · {0}", "Sprites · {0}"),
            ["SpriteAssetDimensions"] = ("{0} × {1} пикс.", "{0} × {1} px"),
            ["PlaceSprite"] = ("Разместить на сцене", "Place in scene"),
            ["CancelSpritePlacement"] = ("Отменить размещение", "Cancel placement"),
            ["SpritePlacementHint"] = ("Щелчок — поставить · Ctrl — серия · Shift — сетка · Esc — отмена", "Click to place · Ctrl to repeat · Shift to snap · Esc to cancel"),
            ["SpritePlacementDone"] = ("Спрайт размещён на сцене.", "Sprite placed in scene."),
            ["SpritePlacementCancelled"] = ("Размещение отменено.", "Placement cancelled."),
            ["HierarchySearch"] = ("Поиск объектов", "Find objects"),
            ["ClearHierarchySearch"] = ("Очистить поиск", "Clear search"),
            ["FilteredObjectCount"] = ("Найдено · {0} из {1}", "Found · {0} of {1}"),
            ["ObjectCount"] = ("Объектов · {0}", "Objects · {0}"),
            ["HeadingProject"] = ("ПРОЕКТ", "PROJECT"), ["HeadingHierarchy"] = ("ИЕРАРХИЯ", "HIERARCHY"), ["ButtonAdd"] = ("+ Объект", "+ Object"), ["ButtonDelete"] = ("Удалить", "Delete"), ["HeadingFiles"] = ("ФАЙЛЫ", "FILES"), ["HeadingInspector"] = ("ИНСПЕКТОР", "INSPECTOR"), ["HeadingObject"] = ("ОБЪЕКТ", "OBJECT"), ["CheckEnabled"] = ("Активен", "Enabled"), ["LabelName"] = ("Имя", "Name"), ["ButtonApplyName"] = ("Применить имя", "Apply name"), ["HeadingTransform"] = ("ТРАНСФОРМАЦИЯ 2D", "TRANSFORM 2D"), ["LabelX"] = ("Позиция X", "Position X"), ["LabelY"] = ("Позиция Y", "Position Y"), ["LabelRotation"] = ("Поворот °", "Rotation °"), ["LabelScaleX"] = ("Масштаб X", "Scale X"), ["LabelScaleY"] = ("Масштаб Y", "Scale Y"), ["ButtonApplyTransform"] = ("Применить трансформацию", "Apply transform"), ["HeadingSettings"] = ("НАСТРОЙКИ ПРОЕКТА", "PROJECT SETTINGS"), ["HeadingOutput"] = ("ВЫВОД", "OUTPUT")
        };
        foreach (var pair in values) app.Resources[pair.Key] = _language == "en" ? pair.Value.En : pair.Value.Ru;
    }
}