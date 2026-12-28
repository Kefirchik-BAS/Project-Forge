using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Headless;

if (args.Length != 1)
{
    Console.Error.WriteLine("Укажите папку Release-сборки редактора с ForgeEditorTest=true.");
    return 2;
}
string folder = Path.GetFullPath(args[0]);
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
    var method = main.GetMethod("BenchmarkStandaloneSceneTextureBudgetAsync", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Соберите редактор с ForgeEditorTest=true.");
    var completion = new System.Threading.Tasks.TaskCompletionSource();
    Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
    {
        try { await (Task)method.Invoke(null, null)!; completion.SetResult(); }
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
