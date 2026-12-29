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
        Title=L("GameExportSuccessTitle");Width=620;Height=315;MinWidth=380;MinHeight=265;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _path.Text=receipt.Executable;
        _folder.Content=L("GameExportOpenFolder");_copy.Content=L("GameExportCopyPath");
        _launch.Content=L("GameExportLaunch");_close.Content=L("TrialClose");
        var reason=new TextBlock{TextWrapping=TextWrapping.Wrap,Text=L(receipt.HasPackagedCSharp?"GameExportCSharpManual":
            _canLaunch?"GameExportLaunchHelp":"GameExportQuickUnavailable")};
        var content=new StackPanel{Spacing=8,Children={new TextBlock{Text=L("GameExportSuccessTitle"),FontSize=21,FontWeight=FontWeight.Bold},
            _path,new TextBlock{Text=L("GameExportKeepFolder"),TextWrapping=TextWrapping.Wrap},reason,_status}};
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        foreach(var button in new[]{_folder,_copy,_launch,_close}){button.Margin=new Thickness(0,0,8,4);buttons.Children.Add(button);}
        var layout=new DockPanel{Margin=new Thickness(16),LastChildFill=true};
        DockPanel.SetDock(buttons,Dock.Bottom);layout.Children.Add(buttons);layout.Children.Add(new ScrollViewer{Content=content});Content=layout;
        _close.Click+=(_,_)=>Close();Closing+=(_,args)=>{if(_busy)args.Cancel=true;};
        _copy.Click+=async(_,_)=>
        {
            if(_busy)return;
            SetBusy(true);bool copied=false;
            try
            {
                if(copyPath is not null)copied=await copyPath(_receipt.Executable);
                else if(Clipboard is {} clipboard){await clipboard.SetTextAsync(_receipt.Executable);copied=true;}
            }catch(Exception){}
            finally{SetBusy(false);}
            if(!copied){_path.Focus();_path.SelectAll();}
            _status.Text=L(copied?"RecoveryPathCopied":"RecoveryPathCopyFallback");
        };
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
        _busy=busy;_folder.IsEnabled=_copy.IsEnabled=_close.IsEnabled=!busy;_launch.IsEnabled=!busy&&_canLaunch;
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
