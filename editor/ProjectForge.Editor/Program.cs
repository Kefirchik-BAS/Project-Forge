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
