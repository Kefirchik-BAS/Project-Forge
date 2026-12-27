using Avalonia.Controls;

namespace ProjectForge.Editor;

/// <summary>Host the shared catalog either as a picker or as a project-owned tool window.</summary>
internal sealed class ResourceBrowserWindow : Window
{
    internal ResourceBrowserView Browser { get; }

    /// <summary>Keep ownership of the preview and in-flight callbacks tied to this window.</summary>
    internal ResourceBrowserWindow(ResourceBrowserView browser, Action<ProjectResourceEntry>? activate,
        Action? dock)
    {
        Browser = browser;
        Title = EditorLocalization.Get(activate is null ? "ResourceBrowser" : "ResourceBrowserFloating");
        Width = 790; Height = 530; MinWidth = 620; MinHeight = 365;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Content = browser;
        browser.ActivateEntry = activate ?? (entry => Close(entry));
        browser.CloseView = () => Close();
        browser.DockView = dock;
        Opened += async (_, _) => { browser.FocusSearch(); await browser.RefreshAsync(); };
        Closed += (_, _) => browser.Release();
    }
}
