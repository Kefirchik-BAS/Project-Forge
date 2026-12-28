using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

if (args.Length != 1) return 2;
string folder = Path.GetFullPath(args[0]);
AssemblyLoadContext.Default.Resolving += (_, name) =>
{
    string path = Path.Combine(folder, name.Name + ".dll");
    return File.Exists(path) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(path) : null;
};
try
{
    var editor = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder, "ProjectForge.Editor.dll"));
    var appType = editor.GetType("ProjectForge.Editor.App")!;
    var configure = typeof(AppBuilder).GetMethods().Single(m => m.Name == "Configure" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0);
    var builder = (AppBuilder)configure.MakeGenericMethod(appType).Invoke(null, null)!;
    var lifetime = new ClassicDesktopStyleApplicationLifetime { ShutdownMode = ShutdownMode.OnExplicitShutdown };
    builder.UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .With(new FontManagerOptions { DefaultFamilyName = OperatingSystem.IsWindows() ? "Segoe UI" : "DejaVu Sans" })
        .SetupWithLifetime(lifetime);
    var completion = new TaskCompletionSource();
    Dispatcher.UIThread.Post(async () =>
    {
        Window? window = null, modal = null;
        try
        {
            window = lifetime.MainWindow!;
            var main = window.GetType();
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            var run = main.GetMethod("RunSceneSmoke", flags)!;
            window.Opened -= (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), window, run);
            var localization = editor.GetType("ProjectForge.Editor.EditorLocalization")!;
            var apply = localization.GetMethod("Apply", flags)!;
            var get = localization.GetMethod("Get", flags)!;
            var user = main.GetMethod("ApplyLanguage", flags)!;
            window.Show();
            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();
            var app = Application.Current!;
            var host = app.Resources;
            object? Lookup(string key) => host.TryGetResource(key, null, out var value) ? value : null;
            string Label(string key) => (string)get.Invoke(null, [key])!;
            var brush = Lookup("ForgeAccent") ?? throw new Exception("Missing original application brush.");
            string HashStrings()
            {
                var keys = new HashSet<string>(StringComparer.Ordinal);
                void Add(IResourceDictionary dictionary)
                {
                    foreach (var key in dictionary.Keys.OfType<string>()) keys.Add(key);
                    foreach(var child in dictionary.MergedDictionaries.OfType<IResourceDictionary>()) Add(child);
                }
                Add(host);
                var rows = keys.Order(StringComparer.Ordinal).Select(key => (Key: key, Value: Lookup(key))).Where(x => x.Value is string)
                    .Select(x => x.Key + "\0" + (string)x.Value! + "\0");
                return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(rows))));
            }
            Console.WriteLine("Initial resources " + HashStrings());
            // Exercise a pre-existing direct localized key, an unrelated direct resource, and a later
            // merged provider with its own colliding localized and unrelated keys.
            var directSentinel = new object();
            host["AuditRootSentinel"] = directSentinel;
            host["WelcomeTitle"] = "direct collision";
            var provider = new ResourceDictionary { ["ButtonCreate"] = "merged collision", ["AuditMergedSentinel"] = "keep" };
            host.MergedDictionaries.Add(provider);
            var title = new TextBlock { FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center };
            var button = new TextBlock { FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center };
            var panel = new StackPanel { Width = 260, Height = 100, Spacing = 8, Background = Brushes.Black, Children = { title, button } };
            modal = new Window { Width = 320, Height = 160, Content = panel };
            title.Bind(TextBlock.TextProperty, title.GetResourceObservable("WelcomeTitle"));
            button.Bind(TextBlock.TextProperty, button.GetResourceObservable("ButtonCreate"));
            var opened = modal.ShowDialog(window);
            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();
            int notifications = 0, mergedCount = -1;
            app.ResourcesChanged += (_, _) => notifications++;
            foreach (var (mode, lang) in new[] { ("user", "en"), ("direct", "ru") })
            {
                notifications = 0;
                long bytes = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                (mode == "user" ? user : apply).Invoke(mode == "user" ? window : null, [lang]);
                double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
                int changes = notifications;
                Dispatcher.UIThread.RunJobs();
                modal.UpdateLayout();
                var expectedTitle = Label("WelcomeTitle");
                var expectedButton = Label("ButtonCreate");
                if (!window.GetVisualDescendants().OfType<TextBlock>().Any(x => x.Text == expectedTitle) ||
                    title.Text != expectedTitle || button.Text != expectedButton ||
                    !Equals(Lookup("WelcomeTitle"), expectedTitle) || !Equals(Lookup("ButtonCreate"), expectedButton) ||
                    !Equals(host["WelcomeTitle"], expectedTitle) || !ReferenceEquals(Lookup("AuditRootSentinel"), directSentinel) ||
                    !ReferenceEquals(Lookup("ForgeAccent"), brush) || !Equals(Lookup("AuditMergedSentinel"), "keep") ||
                    !host.MergedDictionaries.Contains(provider))
                    throw new Exception("Actual root/nested DynamicResource, lookup precedence or external resource identity changed.");
                if (mergedCount < 0) mergedCount = host.MergedDictionaries.Count;
                else if (mergedCount != host.MergedDictionaries.Count) throw new Exception("Language providers accumulated.");
                using var raster = new RenderTargetBitmap(new PixelSize((int)panel.Bounds.Width, (int)panel.Bounds.Height));
                raster.Render(panel);
                using var stream = new MemoryStream(); raster.Save(stream, new PngBitmapEncoderOptions());
                using var image = SkiaSharp.SKBitmap.Decode(stream.ToArray()) ?? throw new Exception("No nested modal raster.");
                if (image.Pixels.Distinct().Take(3).Count() < 3) throw new Exception("Nested modal raster blank.");
                Console.WriteLine(FormattableString.Invariant($"{mode}/{lang}: {ms:F3} ms / {allocated} B, resource notifications {changes}; resource SHA256 {HashStrings()}; pixels SHA256 {Convert.ToHexString(SHA256.HashData(image.Bytes))}; merged={mergedCount}"));
            }
            modal.Close(); await opened;
            completion.SetResult();
        }
        catch (Exception e) { completion.SetException(e is TargetInvocationException invocation && invocation.InnerException is { } inner ? inner : e); }
        finally { if (modal?.IsVisible == true) modal.Close(); window?.Close(); }
    });
    while (!completion.Task.IsCompleted) { Dispatcher.UIThread.RunJobs(); Thread.Sleep(1); }
    completion.Task.GetAwaiter().GetResult();
    return 0;
}
catch (Exception error) { Console.Error.WriteLine(error); return 1; }
