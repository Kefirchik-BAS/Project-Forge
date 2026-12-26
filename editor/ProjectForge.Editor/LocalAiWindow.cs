using System.Globalization;
using System.IO;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Single-task local advisor; no work or network access begins until the user presses a button.</summary>
internal sealed class LocalAiWindow : Window
{
    private readonly ForgeSceneManifest _scene;
    private readonly LocalAiClient _client;
    private readonly TextBox _port=new(){Name="LocalAiPort",Text="8080",MaxLength=5,Width=90};
    private readonly TextBlock _modelLabel=new(){Name="LocalAiModel",TextWrapping=TextWrapping.Wrap};
    private readonly CheckBox _contextEnabled=new(){Name="LocalAiContextEnabled",IsChecked=true};
    private readonly CheckBox _labels=new(){Name="LocalAiLabels",IsChecked=false};
    private readonly TextBox _preview=new(){Name="LocalAiContextPreview",IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=130};
    private readonly TextBox _question=new(){Name="LocalAiQuestion",AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=76,MaxLength=LocalAiClient.MaxQuestionBytes};
    private readonly TextBox _answer=new(){Name="LocalAiAnswer",IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=100};
    private readonly TextBlock _status=new(){Name="LocalAiStatus",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _budget=new(){Name="LocalAiQuestionBudget"};
    private readonly Button _connect=new(){Name="LocalAiConnect"},_send=new(){Name="LocalAiSend"},_cancel=new(){Name="LocalAiCancel"};
    private LocalAiModel? _model;
    private LocalAiContext? _context;
    private CancellationTokenSource? _active;
    private bool _closed,_disposed;

    /// <summary>Present explicit connection, context preview, question, plain-text answer and cancellation controls.</summary>
    internal LocalAiWindow(ForgeSceneManifest scene,LocalAiClient client)
    {
        _scene=scene;_client=client;
        Title=T("LocalAiTitle");Width=850;Height=740;MinWidth=550;MinHeight=600;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        if(OperatingSystem.IsWindows())FontFamily=new FontFamily("Segoe UI");
        _contextEnabled.Content=T("LocalAiIncludeContext");_labels.Content=T("LocalAiIncludeLabels");
        _connect.Content=T("LocalAiConnect");_send.Content=T("LocalAiSend");_cancel.Content=T("LocalAiCancel");
        _question.PlaceholderText=T("LocalAiQuestionHint");
        var close=new Button {Name="LocalAiClose",Content=T("InspectClose")};
        var toolbar=new WrapPanel {Children={Label("127.0.0.1 :"),_port,_connect,_cancel,close}};
        var contextOptions=new WrapPanel {Children={_contextEnabled,_labels}};
        var heading=new StackPanel {Spacing=7,Children={
            Label(T("LocalAiHelp")),toolbar,_modelLabel,contextOptions,Label(T("LocalAiPreviewLabel")),_preview,
            new WrapPanel{Children={Label(T("LocalAiQuestionLabel")),_budget}},_question,new WrapPanel{Children={_send,_status}},Label(T("LocalAiAnswerLabel"))}};
        var body=new DockPanel{Margin=new Thickness(14),LastChildFill=true};
        DockPanel.SetDock(heading,Dock.Top);body.Children.Add(heading);body.Children.Add(_answer);
        Content=body;

        _port.TextChanged+=(_,_)=>
        {
            if(_model is { } model&&(!ReadPort(out int port)||model.Port!=port))
            {_model=null;_modelLabel.Text=T("LocalAiDisconnected");}
            RefreshControls();
        };
        _question.TextChanged+=(_,_)=>RefreshControls();
        _contextEnabled.IsCheckedChanged+=(_,_)=>RefreshContext();
        _labels.IsCheckedChanged+=(_,_)=>RefreshContext();
        _connect.Click+=async(_,_)=>await ConnectAsync();
        _send.Click+=async(_,_)=>await AskAsync();
        _cancel.Click+=(_,_)=>{if(_active is { } active){_cancel.IsEnabled=false;active.Cancel();}};
        close.Click+=(_,_)=>Close();
        Closed+=(_,_)=>{_closed=true;if(_active is { } active)active.Cancel();else DisposeClient();};
        _modelLabel.Text=T("LocalAiDisconnected");_status.Text=T("LocalAiIdle");
        RefreshContext();
    }

    /// <summary>Use the document snapshot already displayed in the editor; only the exact preview can be included.</summary>
    private void RefreshContext()
    {
        _context=null;
        if(_contextEnabled.IsChecked==true)
        {
            try{_context=LocalAiContext.Capture(_scene,_labels.IsChecked==true);_preview.Text=_context.Json;}
            catch(InvalidDataException){_preview.Text=T("LocalAiContextInvalid");}
        }
        else _preview.Text=T("LocalAiContextOff");
        RefreshControls();
    }

    /// <summary>Return the user's numeric loopback port and reject anything outside the TCP port range.</summary>
    private bool ReadPort(out int port)=>int.TryParse(_port.Text,NumberStyles.None,CultureInfo.InvariantCulture,out port)&&port is >=1 and <=65535;

    /// <summary>Keep one operation in flight and prevent stale model or context selection from being sent.</summary>
    private void RefreshControls()
    {
        bool idle=_active is null&&!_closed;
        _budget.Text=EditorLocalization.Format("LocalAiQuestionBudget",Encoding.UTF8.GetByteCount(_question.Text??""),LocalAiClient.MaxQuestionBytes);
        _port.IsEnabled=_contextEnabled.IsEnabled=_question.IsEnabled=idle;
        _labels.IsEnabled=idle&&_contextEnabled.IsChecked==true;
        _connect.IsEnabled=idle&&ReadPort(out _);
        _send.IsEnabled=idle&&ReadPort(out int port)&&_model?.Port==port&&
            LocalAiClient.IsQuestionValid(_question.Text)&&(_contextEnabled.IsChecked!=true||_context is not null);
        _cancel.IsEnabled=!idle&&!_closed&&_active?.IsCancellationRequested==false;
    }

    /// <summary>Connect checks the loaded llama.cpp model and does not send project metadata.</summary>
    private async Task ConnectAsync()
    {
        if(_closed||_active is not null||!ReadPort(out int port))return;
        _model=null;_modelLabel.Text=T("LocalAiDisconnected");
        var active=Begin("LocalAiConnecting");
        try
        {
            var model=await _client.DiscoverAsync(port,active.Token);
            active.Token.ThrowIfCancellationRequested();
            if(!_closed)
            {
                _model=model;_modelLabel.Text=EditorLocalization.Format("LocalAiConnected",model.DisplayName);
                _status.Text=T("LocalAiReady");
            }
        }
        catch(OperationCanceledException){if(!_closed)_status.Text=T("LocalAiCancelled");}
        catch(LocalAiException error){if(!_closed)_status.Text=Describe(error);}
        catch(Exception){if(!_closed)_status.Text=T("LocalAiUnexpected");}
        finally{End(active);}
    }

    /// <summary>Send one standalone question and the displayed optional scene snapshot; reply is never interpreted as an action.</summary>
    private async Task AskAsync()
    {
        if(_closed||_active is not null||_model is not { } model||!ReadPort(out int port)||model.Port!=port||
            !LocalAiClient.IsQuestionValid(_question.Text)||(_contextEnabled.IsChecked==true&&_context is null))return;
        var question=_question.Text!;var context=_contextEnabled.IsChecked==true?_context:null;
        _answer.Text="";
        var active=Begin("LocalAiThinking");
        try
        {
            var reply=await _client.AskAsync(model,question,context,active.Token);
            active.Token.ThrowIfCancellationRequested();
            if(!_closed)
            {
                _answer.Text=reply.Text;
                _status.Text=T(reply.Truncated?"LocalAiTruncated":"LocalAiAnswered");
            }
        }
        catch(OperationCanceledException){if(!_closed)_status.Text=T("LocalAiCancelled");}
        catch(LocalAiException error)
        {
            if(!_closed)
            {
                _status.Text=Describe(error);
                if(error.Failure is LocalAiFailure.ModelChanged or LocalAiFailure.Incompatible or LocalAiFailure.Connection)
                {_model=null;_modelLabel.Text=T("LocalAiDisconnected");}
            }
        }
        catch(Exception){if(!_closed)_status.Text=T("LocalAiUnexpected");}
        finally{End(active);}
    }

    /// <summary>Create one cancellable task and update the window immediately.</summary>
    private CancellationTokenSource Begin(string key)
    {
        _active=new();_status.Text=T(key);RefreshControls();return _active;
    }

    /// <summary>Release the task; closed windows never receive late results or retain a client.</summary>
    private void End(CancellationTokenSource active)
    {
        _active=null;active.Dispose();
        if(_closed)DisposeClient();else RefreshControls();
    }

    /// <summary>Dispose once after the last operation completes, including cancellation during close.</summary>
    private void DisposeClient(){if(_disposed)return;_disposed=true;_client.Dispose();}

    /// <summary>Map transport and protocol failures to actionable, non-sensitive localized text.</summary>
    private static string Describe(LocalAiException error)=>error.Failure==LocalAiFailure.HttpStatus
        ?EditorLocalization.Format("LocalAiHttpStatus",error.Status):T("LocalAiError"+error.Failure);
    private static string T(string key)=>EditorLocalization.Get(key);
    private static TextBlock Label(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
}
