using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private readonly Grid _structureHome = new() { Name = "GraphStructureHome" };
    private readonly Grid _structureDock = new() { Name = "GraphStructureDock" };
    private readonly ToggleButton _structureDockToggle = new() { Name = "GraphStructureDockToggle" };
    private Border? _structureDockSurface;
    private Grid? _structureDockLayout;
    private Control? _structureWorkspace;
    private bool? _studioStructureRequested;
    private bool _studioStructureDocked;

    /// <summary>Use the exact existing searchable declaration tree in either location, never two copies.</summary>
    private Control BuildStructureHome()
    {
        _structureHome.Children.Add(BuildStructureNavigator());
        return _structureHome;
    }

    /// <summary>On a narrow screen keep the editable graph large; the tree is still available in Navigation.</summary>
    private Control BuildStudioStructureToggle()
    {
        _structureDockToggle.Content = T("GraphStudioStructure");
        _structureDockToggle.Classes.Add("studio-mode");
        _structureDockToggle.Padding = new Thickness(7, 5);
        _structureDockToggle.FontSize = 12;
        ToolTip.SetTip(_structureDockToggle, T("GraphStudioStructureHelp"));
        _structureDockToggle.Click += (_, _) =>
        {
            _studioStructureRequested = !_studioStructureDocked;
            UpdateStudioStructureDock();
        };
        return _structureDockToggle;
    }

    /// <summary>The left dock is optional, defaulting to open whenever the graph and inspector fit; the right inspector is unchanged.</summary>
    private Control BuildStudioStructureDock(Control workspace)
    {
        _structureDockSurface = StudioSurface(_structureDock);
        _structureDockSurface.IsVisible = false;
        _structureDockLayout = new Grid { ColumnDefinitions = new("0,*") };
        _structureWorkspace=workspace;
        Grid.SetColumn(workspace, 1);
        _structureDockLayout.Children.Add(_structureDockSurface);
        _structureDockLayout.Children.Add(workspace);
        _structureDockLayout.SizeChanged += (_, _) => UpdateStudioStructureDock();
        SizeChanged += (_, _) => UpdateStudioStructureDock();
        return _structureDockLayout;
    }

    /// <summary>Reparent only on a real visibility change, preserving the tree, query, selected row and graph draft.</summary>
    private void UpdateStudioStructureDock()
    {
        if (_structureDockLayout is null || _structureDockSurface is null || _structureSection is null) return;
        double width = _structureDockLayout.Bounds.Width;
        // A monitor can clamp the client area while a dialog's requested Width is larger.
        // Limit the nested graph workspace to the actual arranged root, not its old desired width.
        if (Content is Control root && root.Bounds.Width>0) width=Math.Min(width,root.Bounds.Width);
        if (ClientSize.Width>16) width=Math.Min(width,ClientSize.Width-16);
        if (width <= 0) return;
        bool canDock = !_studioFocusMode&&width >= 980;
        bool show = canDock && (_studioStructureRequested ?? true);
        double dockWidth=Math.Clamp(Math.Round(width*0.18),198,222);
        _structureDockToggle.IsEnabled = canDock;
        _structureDockToggle.IsChecked = show;
        if (show != _studioStructureDocked)
        {
            _studioStructureDocked = show;
            if (show)
            {
                _structureHome.Children.Remove(_structureSection);
                _structureHome.IsVisible = false;
                _structureDock.Children.Add(_structureSection);
                _structureSection.IsExpanded = true;
                _structureSection.VerticalAlignment=VerticalAlignment.Stretch;
                _structureTree.Height=double.NaN;
                _structureDockLayout.ColumnDefinitions[0].Width = new GridLength(dockWidth);
                _structureDockLayout.ColumnSpacing = 4;
                _structureDockSurface.IsVisible = true;
                RefreshStructureNavigator();
                // An indexed tree keeps its previous expansion and selection; first dock opens Events.
            }
            else
            {
                _structureDock.Children.Remove(_structureSection);
                _structureDockSurface.IsVisible = false;
                _structureDockLayout.ColumnDefinitions[0].Width = new GridLength(0);
                _structureDockLayout.ColumnSpacing = 0;
                _structureHome.Children.Add(_structureSection);
                _structureHome.IsVisible = true;
                _structureSection.VerticalAlignment=VerticalAlignment.Top;
                _structureTree.Height = 235;
            }
        }
        // A newly docked column must not leave the right inspector beyond the real window edge.
        if(show && _structureDockLayout.ColumnDefinitions[0].Width.Value!=dockWidth)
            _structureDockLayout.ColumnDefinitions[0].Width=new GridLength(dockWidth);
        double workspaceWidth=Math.Max(0,width-(show?dockWidth+4:0));
        if (_structureWorkspace is {} workspace && workspace.MaxWidth!=workspaceWidth)
            workspace.MaxWidth=workspaceWidth;
        // The docked tree occupies the remaining bounded grid row; search and Go keep their own measured rows.
    }
}
