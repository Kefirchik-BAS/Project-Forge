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
    public static void Main(string[] args)
    {
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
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
