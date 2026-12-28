using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Headless;

if (args.Length is < 1 or > 2 || (args.Length == 2 && args[1] != "--cache-only"))
{
    Console.Error.WriteLine("Укажите папку Release-сборки редактора с ForgeEditorTest=true и необязательный --cache-only.");
    return 2;
}
string folder = Path.GetFullPath(args[0]);
bool cacheOnly = args.Length == 2;
AssemblyLoadContext.Default.Resolving += (_, name) =>
{
    string path = Path.Combine(folder, name.Name + ".dll");
    return File.Exists(path) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(path) : null;
};
try
{
    var editor = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "ProjectForge.Editor.dll"));
    var app = editor.GetType("ProjectForge.Editor.App") ?? throw new InvalidOperationException("Не найдено приложение.");
    var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0);
    var builder = (AppBuilder)configure.MakeGenericMethod(app).Invoke(null, null)!;
    builder.UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .With(new Avalonia.Media.FontManagerOptions { DefaultFamilyName = OperatingSystem.IsWindows() ? "Segoe UI" : "DejaVu Sans" })
        .SetupWithoutStarting();
    var main = editor.GetType("ProjectForge.Editor.MainWindow") ?? throw new InvalidOperationException("Не найден редактор.");
    var method = main.GetMethod("BenchmarkEditorSpriteFrameAsync", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Соберите редактор с ForgeEditorTest=true.");
    object?[]? arguments = method.GetParameters().Length == 0 ? null : new object[] { cacheOnly };
    if (cacheOnly && arguments is null) throw new InvalidOperationException("Для --cache-only нужна сборка с новым измерителем.");
    var completion = new System.Threading.Tasks.TaskCompletionSource();
    Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
    {
        try { await (Task)method.Invoke(null, arguments)!; completion.SetResult(); }
        catch (Exception error) { completion.SetException(error is TargetInvocationException invocation && invocation.InnerException is { } inner ? inner : error); }
    });
    while (!completion.Task.IsCompleted)
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Thread.Sleep(1);
    }
    completion.Task.GetAwaiter().GetResult();
    return 0;
}
catch (TargetInvocationException error)
{
    Console.Error.WriteLine(error.InnerException);
    return 1;
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}
