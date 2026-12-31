using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Open reversible workspace settings; closing without Save changes nothing.</summary>
    private async void OnWorkspaceSettingsClick(object? sender, RoutedEventArgs args)
    {
        if (!_layoutOpen || _dragEntityId.HasValue || _marquee is not null) return;
        await BuildWorkspaceSettingsDialog().ShowDialog(this);
    }

    /// <summary>Build local panel visibility, docking and grid controls with an explicit save action.</summary>
    private Window BuildWorkspaceSettingsDialog()
    {
        string T(string key) => EditorLocalization.Get(key);
        var initial = CapturePanels();
        var dialog = new Window { Title = T("WorkspaceSettings"), Width = 690, Height = 555,
            MinWidth = 570, MinHeight = 420, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var shell = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing=10 };
        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 12 };
        var body = new StackPanel { Spacing = 8 };
        columns.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });
        var preview = new Grid { Name = "WorkspaceDraftPreview", Height = 154, ClipToBounds = true,
            ColumnDefinitions = new ColumnDefinitions("*,*,*"), RowDefinitions = new RowDefinitions("*,Auto") };
        var previewPanel = new StackPanel { Spacing = 8 };
        previewPanel.Children.Add(new TextBlock { Text=T("WorkspaceDraftPreviewTitle"), Foreground=Brush.Parse("#FFC070"),FontWeight=FontWeight.SemiBold });
        previewPanel.Children.Add(new Border { Background=Brush.Parse("#141A24"),BorderBrush=Brush.Parse("#485668"),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(5),Padding=new Thickness(4),Child=preview });
        previewPanel.Children.Add(new TextBlock { Text=T("WorkspaceDraftPreviewHelp"), FontSize=12, Foreground=Brush.Parse("#B4C1D2"), TextWrapping=TextWrapping.Wrap });
        previewPanel.Children.Add(new TextBlock { Text=T("WorkspaceSideGripHelp"), FontSize=12, Foreground=Brush.Parse("#B4C1D2"), TextWrapping=TextWrapping.Wrap });
        Grid.SetColumn(previewPanel,1);columns.Children.Add(previewPanel);shell.Children.Add(columns);dialog.Content=shell;
        var draftSizes=initial;
        var hierarchy = new CheckBox { Content = T("PanelHierarchy"), IsChecked = initial.Hierarchy, Name = "WorkspaceHierarchy" };
        var inspector = new CheckBox { Content = T("HeadingInspector"), IsChecked = initial.Inspector, Name = "WorkspaceInspector" };
        var output = new CheckBox { Content = T("PanelOutput"), IsChecked = initial.Output, Name = "WorkspaceOutput" };
        var resources = new CheckBox { Content = T("DockShow"), IsChecked = initial.ResourceTab, Name = "WorkspaceResourceTab" };
        ToolTip.SetTip(resources, T("DockShowHelp"));
        body.Children.Add(hierarchy); body.Children.Add(inspector); body.Children.Add(output); body.Children.Add(resources);
        body.Children.Add(new Separator());
        body.Children.Add(new TextBlock { Text = T("WorkspaceDocking"), FontWeight = FontWeight.SemiBold });
        var swapped = new CheckBox { Name = "WorkspaceSwapSides", Content = T("WorkspaceInspectorLeft"), IsChecked = initial.SwapSides };
        var fullOutput = new CheckBox { Name = "WorkspaceOutputAcrossWidth", Content = T("WorkspaceOutputAcrossWidth"), IsChecked = initial.OutputAcrossWidth };
        body.Children.Add(swapped); body.Children.Add(fullOutput);
        body.Children.Add(new Separator());
        var grid = new CheckBox { Content = T("WorkspaceGrid"), IsChecked = initial.Visible };
        var snap = new CheckBox { Content = T("WorkspaceSnap"), IsChecked = initial.Snap };
        var steps = new[] { 4, 8, 16, 32, 64 };
        var step = new ComboBox { ItemsSource = steps, SelectedIndex = Array.IndexOf(steps, initial.Step),
            HorizontalAlignment = HorizontalAlignment.Stretch };
        body.Children.Add(grid); body.Children.Add(snap);
        body.Children.Add(new TextBlock { Text = T("WorkspaceStep") }); body.Children.Add(step);
        // The small diagram reflects the exact draft docking rules used by ArrangePanels; it has no live side effects.
        PanelSizes ReadDraft() => draftSizes with { Hierarchy = hierarchy.IsChecked == true,
            Inspector = inspector.IsChecked == true, Output = output.IsChecked == true, ResourceTab = resources.IsChecked == true,
            SwapSides = swapped.IsChecked == true, OutputAcrossWidth = fullOutput.IsChecked == true,
            Visible = grid.IsChecked == true, Snap = snap.IsChecked == true, Step = step.SelectedItem is int size ? size : initial.Step };
        void RefreshPreview()
        {
            var layout = ReadDraft().Normalized();
            preview.Children.Clear();
            int h = layout.SwapSides ? 2 : 0, i = layout.SwapSides ? 0 : 2;
            bool bottom = layout.Output || layout.ResourceTab;
            // Relative logical pane widths, with enough space for the scene even if both panes are shown.
            preview.ColumnDefinitions[h].Width = new GridLength(layout.Hierarchy ? layout.Left : 0, GridUnitType.Star);
            preview.ColumnDefinitions[i].Width = new GridLength(layout.Inspector ? layout.Right : 0, GridUnitType.Star);
            preview.ColumnDefinitions[1].Width = new GridLength(520,GridUnitType.Star);
            preview.RowDefinitions[1].Height = new GridLength(bottom ? Math.Clamp((layout.ResourceTab?layout.ResourceHeight:layout.Bottom)/5,20,62) : 0);
            void Pane(string name,string label,int col,int row,int span=1,int rows=1,bool main=false)
            {
                var cell=new Border {Name=name,Margin=new Thickness(2),CornerRadius=new CornerRadius(3),
                    BorderBrush=Brush.Parse(main?"#FFC070":"#485668"),BorderThickness=new Thickness(1),
                    Background=Brush.Parse(main?"#202A37":"#273141"),
                    Child=new TextBlock {Text=label,FontSize=11,TextTrimming=TextTrimming.CharacterEllipsis,
                        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(3)}};
                Grid.SetColumn(cell,col);Grid.SetRow(cell,row);Grid.SetColumnSpan(cell,span);Grid.SetRowSpan(cell,rows);
                preview.Children.Add(cell);
            }
            if(layout.Hierarchy)Pane("WorkspacePreviewHierarchy",T("WorkspacePreviewTree"),h,0,rows:layout.OutputAcrossWidth?1:2);
            Pane("WorkspacePreviewScene",T("WorkspacePreviewScene"),1,0,main:true);
            if(layout.Inspector)Pane("WorkspacePreviewInspector",T("WorkspacePreviewInspectorShort"),i,0);
            if(bottom)Pane("WorkspacePreviewBottom",T(layout.ResourceTab?"WorkspacePreviewResources":"WorkspacePreviewConsole"),
                layout.OutputAcrossWidth||layout.SwapSides?0:1,1,span:layout.OutputAcrossWidth?3:2);
        }
        foreach(var toggle in new[]{hierarchy,inspector,output,resources,swapped,fullOutput})
            toggle.IsCheckedChanged += (_,_)=>RefreshPreview();
        var reset=new Button { Name="WorkspaceResetDraft",Content=T("WorkspaceResetDraft"),HorizontalAlignment=HorizontalAlignment.Left };
        ToolTip.SetTip(reset,T("WorkspaceResetDraftHelp"));
        reset.Click += (_,_) =>
        {
            var current=ReadDraft();
            draftSizes=new PanelSizes() with {Step=current.Step,Snap=current.Snap,Visible=current.Visible};
            hierarchy.IsChecked=draftSizes.Hierarchy;inspector.IsChecked=draftSizes.Inspector;
            output.IsChecked=draftSizes.Output;resources.IsChecked=draftSizes.ResourceTab;
            swapped.IsChecked=draftSizes.SwapSides;fullOutput.IsChecked=draftSizes.OutputAcrossWidth;
            RefreshPreview();
        };
        previewPanel.Children.Add(reset);
        RefreshPreview();
        var save = new Button { Content = T("ButtonSave"), Name = "WorkspaceSave", IsDefault = true };
        var cancel = new Button { Content = T("WorkspaceProfileClose"), Name = "WorkspaceCancel", IsCancel = true };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        actions.Children.Add(save); actions.Children.Add(cancel); Grid.SetRow(actions,1);shell.Children.Add(actions);
        cancel.Click += (_, _) => dialog.Close();
        save.Click += (_, _) =>
        {
            if (_layoutOpen)
                ApplyPanelProfile(ReadDraft());
            dialog.Close();
        };
        return dialog;
    }
}
