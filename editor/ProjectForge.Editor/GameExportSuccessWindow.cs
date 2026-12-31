using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Successful publication is final; every folder, clipboard or execution action is deliberate and independently reported.</summary>
internal sealed class GameExportSuccessWindow : Window
{
    private readonly GameExportCompletionReceipt _receipt;
    private readonly TextBox _path=new(){Name="GameExportPublishedPath",IsReadOnly=true,TextWrapping=TextWrapping.Wrap};
    private readonly TextBox _folderPath=new(){Name="GameExportPublishedFolder",IsReadOnly=true,TextWrapping=TextWrapping.Wrap};
    private readonly Button _copyFolder=new(){Name="GameExportCopyFolder"};
    private readonly TextBlock _status=new(){Name="GameExportSuccessStatus",TextWrapping=TextWrapping.Wrap};
    private readonly Button _folder=new(){Name="GameExportOpenFolder"},_copy=new(){Name="GameExportCopyPath"},
        _launch=new(){Name="GameExportLaunch"},_close=new(){Name="GameExportSuccessClose",IsCancel=true};
    private bool _busy;
    private readonly bool _canLaunch;

    internal GameExportSuccessWindow(GameExportCompletionReceipt receipt,bool windows,
        Func<string,Task<bool>>? openFolder=null,Func<string,Task<bool>>? copyPath=null,Action<string>? launch=null)
    {
        _receipt=receipt;_canLaunch=windows&&receipt.CanQuickLaunch;
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("GameExportSuccessTitle");Width=850;Height=500;MinWidth=570;MinHeight=350;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _path.Text=receipt.Executable;
        _folder.Content=L("GameExportOpenFolder");_copy.Content=L("GameExportCopyPath");
        _launch.Content=L("GameExportLaunch");_close.Content=L("TrialClose");
        _folderPath.Text=receipt.Folder;_copyFolder.Content=L("GameExportCopyFolder");
        _launch.Classes.Add("primary");
        var reason=new TextBlock{TextWrapping=TextWrapping.Wrap,Text=L(receipt.HasPackagedCSharp?"GameExportCSharpManual":
            _canLaunch?"GameExportLaunchHelp":"GameExportQuickUnavailable")};
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("*,6,290"),RowSpacing=8,ColumnSpacing=5};
        var header=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=L("GameExportSuccessTitle"),Foreground=Brushes.MediumTurquoise,FontSize=21,FontWeight=FontWeight.Bold},
            new TextBlock{Text=L("GameExportKeepFolder"),TextWrapping=TextWrapping.Wrap}}});
        Grid.SetColumnSpan(header,3);grid.Children.Add(header);
        Grid PathRow(TextBox path,Button copy)
        {
            var row=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=6,Children={path}};
            copy.VerticalAlignment=VerticalAlignment.Top;Grid.SetColumn(copy,1);row.Children.Add(copy);return row;
        }
        var paths=new StackPanel{Spacing=8,Children={new TextBlock{Text=L("GameExportExecutableLabel"),FontWeight=FontWeight.SemiBold},PathRow(_path,_copy),
            new TextBlock{Text=L("GameExportFolderLabel"),FontWeight=FontWeight.SemiBold},PathRow(_folderPath,_copyFolder)}};
        var pathPanel=StudioDialog.Section(L("GameExportOutputLabel"),new ScrollViewer{Content=paths});Grid.SetRow(pathPanel,1);grid.Children.Add(pathPanel);
        StudioDialog.Divider(grid,1,1,"GameExportSuccessDivider");
        var actions=new StackPanel{Spacing=8,Children={_folder,_launch,reason,StudioAssetCatalog.Surface(_status)}};
        _folder.HorizontalAlignment=_launch.HorizontalAlignment=HorizontalAlignment.Stretch;
        var actionPanel=StudioDialog.Section(L("GameExportActionsLabel"),new ScrollViewer{Content=actions});Grid.SetRow(actionPanel,1);Grid.SetColumn(actionPanel,2);grid.Children.Add(actionPanel);
        _close.HorizontalAlignment=HorizontalAlignment.Right;Grid.SetRow(_close,2);Grid.SetColumnSpan(_close,3);grid.Children.Add(_close);Content=grid;
        _close.Click+=(_,_)=>Close();Closing+=(_,args)=>{if(_busy)args.Cancel=true;};
        async Task CopyAsync(string value,TextBox field)
        {
            if(_busy)return;
            SetBusy(true);bool copied=false;
            try
            {
                if(copyPath is not null)copied=await copyPath(value);
                else if(Clipboard is {} clipboard){await clipboard.SetTextAsync(value);copied=true;}
            }catch(Exception){}
            finally{SetBusy(false);}
            if(!copied){field.Focus();field.SelectAll();}
            _status.Text=L(copied?"RecoveryPathCopied":"RecoveryPathCopyFallback");
        }
        _copy.Click+=async(_,_)=>await CopyAsync(_receipt.Executable,_path);
        _copyFolder.Click+=async(_,_)=>await CopyAsync(_receipt.Folder,_folderPath);
        _folder.Click+=async(_,_)=>
        {
            if(_busy)return;
            SetBusy(true);
            try
            {
                string folder=_receipt.RequireFolder();
                bool opened=await (openFolder??OpenFolderAsync)(folder);
                _status.Text=L(opened?"GameExportFolderRequested":"GameExportFolderFailed");
            }
            catch(Exception){_status.Text=L("GameExportFolderFailed");}
            finally{SetBusy(false);}
        };
        _launch.Click+=async(_,_)=>
        {
            if(_busy||!_canLaunch)return;
            SetBusy(true);_status.Text=L("GameExportChecking");
            try
            {
                string executable=await Task.Run(_receipt.RequireLaunch);
                (launch??LaunchExact)(executable);
                _status.Text=L("GameExportLaunchRequested");
            }
            catch(Exception){_status.Text=L("GameExportLaunchFailed");}
            finally{SetBusy(false);}
        };
        SetBusy(false);Opened+=(_,_)=>_close.Focus();
    }

    private void SetBusy(bool busy)
    {
        _busy=busy;_folder.IsEnabled=_copy.IsEnabled=_copyFolder.IsEnabled=_close.IsEnabled=!busy;_launch.IsEnabled=!busy&&_canLaunch;
    }

    /// <summary>Windows shell folder action only, never a command line or executable path.</summary>
    private static Task<bool> OpenFolderAsync(string folder)
    {
        if(!OperatingSystem.IsWindows())return Task.FromResult(false);
        using var request=Process.Start(new ProcessStartInfo{FileName=folder,UseShellExecute=true});
        return Task.FromResult(true);
    }

    /// <summary>Only the exact receipt-verified standalone executable, with no supplied arguments.</summary>
    private static void LaunchExact(string executable)
    {
        if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
        using var process=Process.Start(new ProcessStartInfo{FileName=executable,WorkingDirectory=Path.GetDirectoryName(executable)!,UseShellExecute=false})
            ??throw new InvalidOperationException("Game process unavailable.");
    }
}
