using System.Reflection;
using System.Runtime.Loader;

if (args.Length != 1)
{
    Console.Error.WriteLine("Укажите папку сборки редактора с ForgeEditorTest=true.");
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
    var main = editor.GetType("ProjectForge.Editor.MainWindow") ?? throw new InvalidOperationException("Не найден редактор.");
    var method = main.GetMethod("BenchmarkAdaptiveTileVisibility", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("Соберите редактор с ForgeEditorTest=true.");
    method.Invoke(null, null);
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
