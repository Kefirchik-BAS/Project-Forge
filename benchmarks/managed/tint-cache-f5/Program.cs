using System.Reflection;
using System.Runtime.Loader;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using SkiaSharp;
using System.Diagnostics;

if (args.Length is < 1 or > 2 || args.Length == 2 && args[1] != "--cache-only")
{
    Console.Error.WriteLine("Укажите папку Release-сборки редактора с ForgeEditorTest=true; необязательно --cache-only.");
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
    if (args.Length == 2)
    {
        BenchmarkCache(editor);
        return 0;
    }
    var main = editor.GetType("ProjectForge.Editor.MainWindow") ?? throw new InvalidOperationException("Не найден редактор.");
    var method = main.GetMethod("BenchmarkTintCacheF5", BindingFlags.NonPublic | BindingFlags.Static)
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

/// <summary>Isolate the actual editor cache from graph/native and UI work, using the same decoded atlas and tint sequence.</summary>
static void BenchmarkCache(Assembly editor)
{
    const int frames = 40, trials = 5, rgbStart = 0x102030, increment = 0x101;
    var type = editor.GetType("ProjectForge.Editor.SpriteTintCache") ?? throw new InvalidOperationException("Не найден tint cache.");
    using var sprite = new SKBitmap(8, 8);
    sprite.Erase(SKColors.White);
    for (int x = 0; x < 8; x++) sprite.SetPixel(x, 0, SKColors.Transparent);
    using var data = sprite.Encode(SKEncodedImageFormat.Png, 100);
    using var stream = new MemoryStream(data.ToArray());
    using var bitmap = new Bitmap(stream);
    (IDisposable Cache, Func<Bitmap, int, Bitmap?> Get, Action<bool> Begin, Action End) Create()
    {
        var cache = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, [128L * 1024 * 1024, 512], null) ?? throw new InvalidOperationException("Не удалось создать tint cache.");
        MethodInfo Method(string name) => type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(name);
        return ((IDisposable)cache, Method("Get").CreateDelegate<Func<Bitmap, int, Bitmap?>>(cache),
            Method("BeginFrame").CreateDelegate<Action<bool>>(cache), Method("EndFrame").CreateDelegate<Action>(cache));
    }
    static (double Ms, long Alloc) Measure(Action action, int frames)
    {
        long before = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
        action();
        long end = Stopwatch.GetTimestamp(), allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        return ((end - start) * 1000.0 / Stopwatch.Frequency / frames, allocated / frames);
    }
    static void Print(string name, (double Ms, long Alloc)[] samples) => Console.WriteLine(FormattableString.Invariant(
        $"{name}: cache-only {samples.Select(s => s.Ms).Order().ElementAt(samples.Length / 2):F3} ms/frame; cache alloc {samples.Select(s => s.Alloc).Order().ElementAt(samples.Length / 2)} B/frame"));
    // Cold fit: 240 valid unique derivatives, no eviction necessary. Construct/dispose outside timing.
    (double Ms, long Alloc) Cold()
    {
        var session = Create(); using var cache = session.Cache;
        return Measure(() =>
        {
            session.Begin(true);
            for (int n = 0; n < 240; n++) if (session.Get(bitmap, 0xF00000 + n * 0x102) is null) throw new Exception("Cold tint cache rejected valid fit.");
            session.End();
        }, 1);
    }
    for (int n = 0; n < 3; n++) _ = Cold();
    Print("cold-fit", Enumerable.Range(0, trials).Select(_ => Cold()).ToArray());
    foreach (var (name, changing, stable) in new[]
    {
        ("small-churn", 8, 8), ("dense-churn", 120, 120), ("dense-hit", 0, 240)
    })
    {
        var session = Create(); using var cache = session.Cache;
        int tick = 0;
        var painter = Enumerable.Range(0, changing + stable).OrderBy(n => n % 3).ToArray();
        void Run()
        {
            for (int f = 0; f < frames; f++)
            {
                tick++; session.Begin(true);
                foreach (int n in painter)
                {
                    int rgb = n < changing ? rgbStart + increment * ((tick - 1) * changing + n + 1) : 0xF00000 + (n - changing) * 0x102;
                    if (session.Get(bitmap, rgb) is null) throw new Exception("Tint cache rejected fitting current/previous frame colors.");
                }
                session.End();
            }
        }
        for (int n = 0; n < 3; n++) _ = Measure(Run, frames);
        Print(name, Enumerable.Range(0, trials).Select(_ => Measure(Run, frames)).ToArray());
    }
}
