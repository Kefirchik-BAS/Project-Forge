using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace ProjectForge.Editor;

/// <summary>
/// Owns application-wide Avalonia resources and creates the main editor window.
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// Loads application resources declared in App.axaml.
    /// </summary>
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        EditorLocalization.Apply(EditorPreferences.LoadLanguage());
    }

    /// <summary>
    /// Creates the desktop window after the platform lifetime is available.
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = desktop.Args switch
            {
                ["--play", var path] => RuntimePreviewWindow.OpenStandaloneLaunch(path, game =>
                {
                    desktop.MainWindow = game;
                    game.Show();
                },allowPackagedCSharp:true),
                ["--script-game-worker", var request, var digest] => CSharpBoundGame.OpenWindow(request, digest),
                _ => new MainWindow()
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
