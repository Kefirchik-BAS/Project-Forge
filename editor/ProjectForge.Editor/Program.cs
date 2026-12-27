using Avalonia;
using System;

namespace ProjectForge.Editor;

/// <summary>
/// Provides the desktop application entry point.
/// </summary>
internal static class Program
{
    /// <summary>
    /// Starts the Avalonia desktop lifetime.
    /// </summary>
    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            ConfigureRedirectedDiagnostics();
            if (args is ["--script-trial-worker", var request, var digest]) return CSharpBehaviourTrial.RunWorker(request, digest);
            if (args.Length > 0 && args[0] == "--script-trial-worker") return 2;
            if (args.Length > 0 && args[0] == "--script-game-worker" && args.Length != 3) return 2;
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            try
            {
                var logs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ProjectForge", "Logs");
                Directory.CreateDirectory(logs);
                File.AppendAllText(Path.Combine(logs, "editor.log"), $"{DateTimeOffset.Now:O} {error}{Environment.NewLine}");
            }
            catch (Exception logError)
            {
                Console.Error.WriteLine(logError);
            }
            return 1;
        }
    }

    /// <summary>Use UTF-8 for captured editor diagnostics, without changing an attached terminal's code page.</summary>
    internal static void ConfigureRedirectedDiagnostics()
    {
        try
        {
            if ((Console.IsOutputRedirected || Console.IsErrorRedirected) &&
                Console.OutputEncoding.CodePage != System.Text.Encoding.UTF8.CodePage)
                Console.OutputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        }
        catch (IOException)
        {
            // A Windows GUI launch may lack a console handle entirely; logging must not prevent startup.
        }
    }

    /// <summary>
    /// Configures the cross-platform Avalonia application builder.
    /// </summary>
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
    }
}
