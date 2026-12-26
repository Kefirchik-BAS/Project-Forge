using System.Globalization;
using System.IO;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Single-task local advisor; no work or network access begins until the user presses a button.</summary>
internal sealed class LocalAiWindow : Window
{
    private readonly ForgeSceneManifest _scene;
    private readonly LocalAiClient _client;
    private readonly LocalAiEndpointPreferenceStore? _endpointPreferences;
    private readonly GraphDocument? _graphSnapshot;
    private readonly Guid? _selectedGraphNode;
    private readonly Func<LocalAiPositionProposal,bool>? _applyPosition;
    private readonly Func<LocalAiCreateProposal,bool>? _applyCreate;
    private readonly Func<LocalAiLayoutProposal,bool>? _applyLayout;
    private readonly Func<LocalAiCreate3DProposal,bool>? _applyCreate3D;
    private readonly Func<LocalAiLayout3DProposal,bool>? _applyLayout3D;
    private readonly Func<LocalAiMove3DProposal,bool>? _applyMove3D;
    private LocalAiMove3DProposal? _move3DProposal;
    private LocalAiPositionProposal? _proposal;
    private LocalAiCreateProposal? _createProposal;
    private LocalAiLayoutProposal? _layoutProposal;
    private LocalAiCreate3DProposal? _create3DProposal;
    private LocalAiLayout3DProposal? _layout3DProposal;
    private LocalAiLayoutDraft? _layoutPreview;
    private LocalAiCreate3DDraft? _create3DPreview;
    private LocalAiLayout3DDraft? _layout3DPreview;
    private readonly ComboBox _provider=new(){Name="LocalAiProvider",ItemsSource=new[]{"llama.cpp","Ollama"},SelectedIndex=0,MinWidth=105};
    private readonly ComboBox _models=new(){Name="LocalAiModels",MinWidth=180,MaxWidth=550};
    private readonly TextBox _port=new(){Name="LocalAiPort",Text="8080",MaxLength=5,Width=90};
    private readonly TextBlock _modelLabel=new(){Name="LocalAiModel",TextWrapping=TextWrapping.Wrap};
    private readonly CheckBox _contextEnabled=new(){Name="LocalAiContextEnabled",IsChecked=true};
    private readonly ComboBox _focus=new(){Name="LocalAiFocus",MinWidth=180,MaxWidth=440};
    private readonly CheckBox _graphEnabled=new(){Name="LocalAiGraphEnabled",IsChecked=false};
    private readonly CheckBox _labels=new(){Name="LocalAiLabels",IsChecked=false};
    private readonly TextBox _preview=new(){Name="LocalAiContextPreview",IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=130};
    private readonly TextBox _question=new(){Name="LocalAiQuestion",AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=76,MaxLength=LocalAiClient.MaxQuestionBytes};
    private readonly TextBox _answer=new(){Name="LocalAiAnswer",IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=100};
    private readonly TextBlock _status=new(){Name="LocalAiStatus",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _budget=new(){Name="LocalAiQuestionBudget"};
    private readonly TextBlock _contextBudget=new(){Name="LocalAiContextBudget",TextWrapping=TextWrapping.Wrap};
    private readonly Button _connect=new(){Name="LocalAiConnect"},_send=new(){Name="LocalAiSend"},_cancel=new(){Name="LocalAiCancel"},_move=new(){Name="LocalAiMoveDraft"},_apply=new(){Name="LocalAiApplyPosition"},_create=new(){Name="LocalAiCreateDraft"},_layout=new(){Name="LocalAiLayoutDraft"},_rememberEndpoint=new(){Name="LocalAiRememberEndpoint"},_resetEndpoint=new(){Name="LocalAiResetEndpoint"},_layoutMap=new(){Name="LocalAiLayoutMap"},_create3D=new(){Name="LocalAiCreate3DDraft"},_create3DVisual=new(){Name="LocalAiCreate3DVisual"},_layout3D=new(){Name="LocalAiLayout3DDraft"};
    private LocalAiModel? _model;
    private LocalAiProvider _selectedProvider=LocalAiProvider.LlamaCpp;
    private LocalAiContext? _context;
    private CancellationTokenSource? _active;
    private bool _closed,_disposed,_draftDisplayed;

    /// <summary>Present explicit connection, context preview, question, plain-text answer and cancellation controls.</summary>
    internal LocalAiWindow(ForgeSceneManifest scene,LocalAiClient client,Guid? selected2D=null,
        GraphDocument? graphSnapshot=null,Guid? selectedGraphNode=null,Func<LocalAiPositionProposal,bool>? applyPosition=null,Func<LocalAiCreateProposal,bool>? applyCreate=null,Func<LocalAiLayoutProposal,bool>? applyLayout=null,LocalAiEndpointPreferenceStore? endpointPreferences=null,Func<LocalAiCreate3DProposal,bool>? applyCreate3D=null,Func<LocalAiLayout3DProposal,bool>? applyLayout3D=null,Func<LocalAiMove3DProposal,bool>? applyMove3D=null)
    {
        _scene=scene;_client=client;_graphSnapshot=graphSnapshot;_selectedGraphNode=selectedGraphNode;_applyPosition=graphSnapshot is null?applyPosition:null;_applyCreate=graphSnapshot is null?applyCreate:null;_applyLayout=graphSnapshot is null?applyLayout:null;_endpointPreferences=endpointPreferences;_applyCreate3D=graphSnapshot is null?applyCreate3D:null;_applyLayout3D=graphSnapshot is null?applyLayout3D:null;_applyMove3D=graphSnapshot is null?applyMove3D:null;
        var saved=endpointPreferences?.Load()??LocalAiEndpointPreferences.Default;
        _selectedProvider=saved.Provider;_provider.SelectedIndex=saved.Provider==LocalAiProvider.Ollama?1:0;
        _port.Text=saved.Port.ToString(CultureInfo.InvariantCulture);
        Title=T("LocalAiTitle");Width=850;Height=780;MinWidth=550;MinHeight=650;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        if(OperatingSystem.IsWindows())FontFamily=new FontFamily("Segoe UI");
        _contextEnabled.Content=T("LocalAiIncludeContext");_labels.Content=T("LocalAiIncludeLabels");
        _graphEnabled.Content=T("LocalAiIncludeGraph");_graphEnabled.IsVisible=graphSnapshot is not null;
        ToolTip.SetTip(_graphEnabled,T("LocalAiGraphHelp"));
        try{_focus.ItemsSource=new object[]{T("LocalAiNoFocus")}.Concat(LocalAiContext.FocusChoices(scene,selected2D)).ToArray();}
        catch(InvalidDataException){_focus.ItemsSource=new object[]{T("LocalAiNoFocus")};}
        _focus.SelectedIndex=0;
        ToolTip.SetTip(_focus,T("LocalAiFocusHelp"));
        _connect.Content=T("LocalAiConnect");_send.Content=T("LocalAiSend");_cancel.Content=T("LocalAiCancel");_move.Content=T("LocalAiMoveDraft");
        ToolTip.SetTip(_move,T("LocalAiMoveDraftHelp"));_move.IsVisible=graphSnapshot is null;
        _create.IsVisible=graphSnapshot is null;_create.Content=T("LocalAiCreateDraft");ToolTip.SetTip(_create,T("LocalAiCreateDraftHelp"));
        _layout.IsVisible=graphSnapshot is null;_layout.Content=T("LocalAiLayoutDraft");ToolTip.SetTip(_layout,T("LocalAiLayoutDraftHelp"));
        _create3D.IsVisible=graphSnapshot is null;_create3D.Content=T("LocalAiCreate3DDraft");ToolTip.SetTip(_create3D,T("LocalAiCreate3DDraftHelp"));
        _layout3D.IsVisible=graphSnapshot is null;_layout3D.Content=T("LocalAiLayout3DDraft");ToolTip.SetTip(_layout3D,T("LocalAiLayout3DDraftHelp"));
        _apply.IsVisible=_applyPosition is not null||_applyCreate is not null||_applyLayout is not null||_applyCreate3D is not null||_applyLayout3D is not null||_applyMove3D is not null;_apply.Content=T("LocalAiApplyPosition");
        ToolTip.SetTip(_apply,T("LocalAiApplyPositionHelp"));
        _layoutMap.Content=T("LocalAiLayoutMap");ToolTip.SetTip(_layoutMap,T("LocalAiLayoutMapHelp"));
        _create3DVisual.Content=T("LocalAiCreate3DVisual");ToolTip.SetTip(_create3DVisual,T("LocalAiCreate3DVisualHelp"));
        _rememberEndpoint.Content=T("LocalAiRememberEndpoint");_resetEndpoint.Content=T("LocalAiResetEndpoint");
        _rememberEndpoint.IsVisible=_resetEndpoint.IsVisible=endpointPreferences is not null;
        ToolTip.SetTip(_rememberEndpoint,T("LocalAiRememberEndpointHelp"));ToolTip.SetTip(_resetEndpoint,T("LocalAiResetEndpointHelp"));
        _question.PlaceholderText=T("LocalAiQuestionHint");
        var close=new Button {Name="LocalAiClose",Content=T("InspectClose")};
        var toolbar=new WrapPanel {Children={_provider,Label("127.0.0.1 :"),_port,_connect}};
        var contextOptions=new WrapPanel {Children={_contextEnabled,_labels,_graphEnabled,Label(T("LocalAiFocusLabel")),_focus}};
        var heading=new StackPanel {Spacing=7,Children={
            Label(T("LocalAiHelp")),toolbar,new WrapPanel{Children={Label(T("LocalAiSelectModel")),_models,_modelLabel,_rememberEndpoint,_resetEndpoint}},contextOptions,Label(T("LocalAiPreviewLabel")),_contextBudget,_preview,
            new WrapPanel{Children={Label(T("LocalAiQuestionLabel")),_budget}},_question}};
        // The growing settings area must scroll on smaller displays; keep all actions, cancellation and answer outside it.
        var options=new ScrollViewer{Name="LocalAiOptions",Content=heading,
            VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        var actions=new StackPanel{Name="LocalAiActions",Spacing=4,Margin=new Thickness(0,8,0,4),Children={
            new WrapPanel{Children={_send,_move,_create,_layout,_create3D,_layout3D,_layoutMap,_create3DVisual,_apply,_cancel,close}},
            _status,Label(T("LocalAiAnswerLabel"))}};
        var body=new Grid{Name="LocalAiBody",Margin=new Thickness(14),RowDefinitions=new RowDefinitions("3*,Auto,2*")};
        Grid.SetRow(options,0);Grid.SetRow(actions,1);Grid.SetRow(_answer,2);
        body.Children.Add(options);body.Children.Add(actions);body.Children.Add(_answer);
        Content=body;

        _port.TextChanged+=(_,_)=>
        {
            if(_model is { } model&&(!ReadPort(out int port)||model.Port!=port))
            {ClearModels();}
            RefreshControls();
        };
        _provider.SelectionChanged+=(_,_)=>
        {
            var next=_provider.SelectedIndex==1?LocalAiProvider.Ollama:LocalAiProvider.LlamaCpp;
            if(next==_selectedProvider)return;
            _selectedProvider=next;ClearModels();
            _port.Text=next==LocalAiProvider.Ollama?"11434":"8080";
            _status.Text=T("LocalAiIdle");RefreshControls();
        };
        _models.SelectionChanged+=(_,_)=>
        {
            _model=_models.SelectedItem as LocalAiModel;
            _modelLabel.Text=_model is { } model?EditorLocalization.Format("LocalAiConnected",model.DisplayName):T("LocalAiDisconnected");
            RefreshControls();
        };
        _question.TextChanged+=(_,_)=>RefreshControls();
        _contextEnabled.IsCheckedChanged+=(_,_)=>RefreshContext();
        _labels.IsCheckedChanged+=(_,_)=>RefreshContext();
        _focus.SelectionChanged+=(_,_)=>RefreshContext();
        _graphEnabled.IsCheckedChanged+=(_,_)=>RefreshContext();
        _connect.Click+=async(_,_)=>await ConnectAsync();
        _rememberEndpoint.Click+=(_,_)=>RememberEndpoint();
        _resetEndpoint.Click+=(_,_)=>ResetEndpoint();
        _send.Click+=async(_,_)=>await AskAsync();
        _move.Click+=async(_,_)=>await AskAsync(_focus.SelectedItem is LocalAiFocusChoice{Is3D:true}?LocalAiRequestKind.Move3D:LocalAiRequestKind.Move2D);
        _create.Click+=async(_,_)=>await AskAsync(LocalAiRequestKind.Create2D);
        _layout.Click+=async(_,_)=>await AskAsync(LocalAiRequestKind.Layout2D);
        _create3D.Click+=async(_,_)=>await AskAsync(LocalAiRequestKind.Create3D);
        _layout3D.Click+=async(_,_)=>await AskAsync(LocalAiRequestKind.Layout3D);
        _apply.Click+=(_,_)=>ApplyProposal();
        _layoutMap.Click+=async(_,_)=>await ShowLayoutMapAsync();
        _create3DVisual.Click+=async(_,_)=>await ShowCreate3DVisualAsync();
        _cancel.Click+=(_,_)=>{if(_active is { } active){_cancel.IsEnabled=false;active.Cancel();}};
        close.Click+=(_,_)=>Close();
        Closed+=(_,_)=>{_closed=true;if(_active is { } active)active.Cancel();else DisposeClient();};
        _modelLabel.Text=T("LocalAiDisconnected");_status.Text=T("LocalAiIdle");
        RefreshContext();
    }

    /// <summary>Use the document snapshot already displayed in the editor; only the exact preview can be included.</summary>
    private void RefreshContext()
    {
        _proposal=null;_move3DProposal=null;_createProposal=null;_layoutProposal=null;_create3DProposal=null;_layout3DProposal=null;_layoutPreview=null;_create3DPreview=null;_layout3DPreview=null;
        if(_draftDisplayed){_draftDisplayed=false;_answer.Text="";_status.Text=T("LocalAiIdle");}
        _context=null;
        if(_contextEnabled.IsChecked==true)
        {
            try{_context=LocalAiContext.Capture(_scene,_labels.IsChecked==true,_focus.SelectedItem as LocalAiFocusChoice,
                _graphEnabled.IsChecked==true?_graphSnapshot:null,_selectedGraphNode);_preview.Text=_context.Json;}
            catch(InvalidDataException){_preview.Text=T("LocalAiContextInvalid");}
        }
        else _preview.Text=T("LocalAiContextOff");
        _contextBudget.Text=EditorLocalization.Format("LocalAiContextBudget",_context is null?0:Encoding.UTF8.GetByteCount(_context.Json),LocalAiContext.MaxBytes);
        RefreshControls();
    }

    /// <summary>Return the user's numeric loopback port and reject anything outside the TCP port range.</summary>
    private bool ReadPort(out int port)=>int.TryParse(_port.Text,NumberStyles.None,CultureInfo.InvariantCulture,out port)&&port is >=1 and <=65535;

    /// <summary>Keep one operation in flight and prevent stale model or context selection from being sent.</summary>
    private void RefreshControls()
    {
        bool idle=_active is null&&!_closed;
        _budget.Text=EditorLocalization.Format("LocalAiQuestionBudget",Encoding.UTF8.GetByteCount(_question.Text??""),LocalAiClient.MaxQuestionBytes);
        _provider.IsEnabled=_port.IsEnabled=_contextEnabled.IsEnabled=_question.IsEnabled=idle;
        _models.IsEnabled=idle&&_models.ItemCount>0;
        _labels.IsEnabled=idle&&_contextEnabled.IsChecked==true;
        _focus.IsEnabled=idle&&_contextEnabled.IsChecked==true&&_focus.ItemCount>1;
        _graphEnabled.IsEnabled=idle&&_contextEnabled.IsChecked==true&&_graphSnapshot is not null;
        _connect.IsEnabled=idle&&ReadPort(out _);
        _rememberEndpoint.IsEnabled=idle&&_endpointPreferences is not null&&ReadPort(out int savedPort)&&
            _model?.Port==savedPort&&_model.Provider==_selectedProvider;
        _resetEndpoint.IsEnabled=idle&&_endpointPreferences is not null;
        _send.IsEnabled=idle&&ReadPort(out int port)&&_model?.Port==port&&
            _model.Provider==_selectedProvider&&LocalAiClient.IsQuestionValid(_question.Text)&&(_contextEnabled.IsChecked!=true||_context is not null);
        bool focus3D=_focus.SelectedItem is LocalAiFocusChoice{Is3D:true};
        _move.Content=T(focus3D?"LocalAiMove3DDraft":"LocalAiMoveDraft");
        ToolTip.SetTip(_move,T(focus3D?"LocalAiMove3DDraftHelp":"LocalAiMoveDraftHelp"));
        _move.IsEnabled=_send.IsEnabled&&_graphSnapshot is null&&(focus3D?
            LocalAiMove3DDraft.TryOrigin(_context,out _)&&LocalAiMove3DProposal.Eligible(_scene,_focus.SelectedItem as LocalAiFocusChoice):
            LocalAiMoveDraft.TryOrigin(_context,out _,out _));
        _create.IsEnabled=_send.IsEnabled&&_graphSnapshot is null&&LocalAiCreateDraft.ValidContext(_context);
        _layout.IsEnabled=_send.IsEnabled&&_graphSnapshot is null&&LocalAiLayoutDraft.ValidContext(_context);
        _create3D.IsEnabled=_send.IsEnabled&&_graphSnapshot is null&&LocalAiCreate3DDraft.ValidContext(_context);
        _layoutMap.IsVisible=_layoutPreview is not null;_layoutMap.IsEnabled=idle&&_layoutPreview is not null;
        _layout3D.IsEnabled=_send.IsEnabled&&_graphSnapshot is null&&LocalAiLayout3DDraft.ValidContext(_context);
        _create3DVisual.IsVisible=_create3DPreview is not null||_layout3DPreview is not null;_create3DVisual.IsEnabled=idle&&_create3DVisual.IsVisible;
        ToolTip.SetTip(_create3DVisual,T(_layout3DPreview is not null?"LocalAiLayout3DVisualHelp":"LocalAiCreate3DVisualHelp"));
        bool createReady=_applyCreate is not null&&_createProposal is not null,layoutReady=_applyLayout is not null&&_layoutProposal is not null,create3DReady=_applyCreate3D is not null&&_create3DProposal is not null,layout3DReady=_applyLayout3D is not null&&_layout3DProposal is not null;
        bool move3DReady=_applyMove3D is not null&&_move3DProposal is not null;
        _apply.IsEnabled=idle&&(move3DReady||layout3DReady||create3DReady||layoutReady||createReady||_applyPosition is not null&&_proposal is not null);
        _apply.Content=T(move3DReady?"LocalAiApplyMove3D":layout3DReady?"LocalAiApplyLayout3D":create3DReady?"LocalAiApplyCreate3D":layoutReady?"LocalAiApplyLayout":createReady?"LocalAiApplyCreate":"LocalAiApplyPosition");
        ToolTip.SetTip(_apply,T(move3DReady?"LocalAiApplyMove3DHelp":layout3DReady?"LocalAiApplyLayout3DHelp":create3DReady?"LocalAiApplyCreate3DHelp":layoutReady?"LocalAiApplyLayoutHelp":createReady?"LocalAiApplyCreateHelp":"LocalAiApplyPositionHelp"));
        _cancel.IsEnabled=!idle&&!_closed&&_active?.IsCancellationRequested==false;
    }

    /// <summary>Remember only an explicitly verified endpoint after the user presses the preference button.</summary>
    private void RememberEndpoint()
    {
        if(_closed||_active is not null||_endpointPreferences is null||_model is not { } model||
            !ReadPort(out int port)||model.Port!=port||model.Provider!=_selectedProvider)return;
        _status.Text=T(_endpointPreferences.TrySave(new(_selectedProvider,port))?"LocalAiEndpointSaved":"LocalAiEndpointSaveFailed");
    }

    /// <summary>Explicitly return to default provider and port while forgetting every discovered identity. Never connect automatically.</summary>
    private void ResetEndpoint()
    {
        if(_closed||_active is not null||_endpointPreferences is null)return;
        if(!_endpointPreferences.TrySave(LocalAiEndpointPreferences.Default)){_status.Text=T("LocalAiEndpointSaveFailed");return;}
        ClearModels();_provider.SelectedIndex=0;_selectedProvider=LocalAiProvider.LlamaCpp;
        _port.Text=LocalAiEndpointPreferences.Default.Port.ToString(CultureInfo.InvariantCulture);
        _status.Text=T("LocalAiEndpointReset");RefreshControls();
    }

    /// <summary>Forget all model identities when the endpoint/provider changes or revalidation fails.</summary>
    private void ClearModels()
    {
        _model=null;_models.ItemsSource=null;_modelLabel.Text=T("LocalAiDisconnected");
    }

    /// <summary>Discover local model identities only; no project metadata is sent.</summary>
    private async Task ConnectAsync()
    {
        if(_closed||_active is not null||!ReadPort(out int port))return;
        ClearModels();
        var provider=_selectedProvider;
        var active=Begin("LocalAiConnecting");
        try
        {
            var models=await _client.DiscoverModelsAsync(provider,port,active.Token);
            active.Token.ThrowIfCancellationRequested();
            if(!_closed)
            {
                _models.ItemsSource=models;_models.SelectedIndex=0;
                _model=models[0];_modelLabel.Text=EditorLocalization.Format("LocalAiConnected",_model.DisplayName);
                _status.Text=T(provider==LocalAiProvider.Ollama?"LocalAiOllamaReady":"LocalAiReady");
            }
        }
        catch(OperationCanceledException){if(!_closed)_status.Text=T("LocalAiCancelled");}
        catch(LocalAiException error){if(!_closed)_status.Text=Describe(error);}
        catch(Exception){if(!_closed)_status.Text=T("LocalAiUnexpected");}
        finally{End(active);}
    }

    /// <summary>Send one standalone question and the displayed optional scene snapshot; a movement draft is validated for preview only, never executed.</summary>
    private async Task AskAsync(LocalAiRequestKind kind=LocalAiRequestKind.Advice)
    {
        if(_closed||_active is not null||_model is not { } model||!ReadPort(out int port)||model.Port!=port||model.Provider!=_selectedProvider||
            !LocalAiClient.IsQuestionValid(_question.Text)||(_contextEnabled.IsChecked==true&&_context is null))return;
        var question=_question.Text!;var context=_contextEnabled.IsChecked==true?_context:null;
        if(kind==LocalAiRequestKind.Move3D&&(_graphSnapshot is not null||!LocalAiMove3DDraft.TryOrigin(context,out _)||!LocalAiMove3DProposal.Eligible(_scene,_focus.SelectedItem as LocalAiFocusChoice)))return;
        if(kind==LocalAiRequestKind.Move2D&&(_graphSnapshot is not null||!LocalAiMoveDraft.TryOrigin(context,out _,out _)))return;
        if(kind==LocalAiRequestKind.Create2D&&(_graphSnapshot is not null||!LocalAiCreateDraft.ValidContext(context)))return;
        if(kind==LocalAiRequestKind.Layout2D&&(_graphSnapshot is not null||!LocalAiLayoutDraft.ValidContext(context)))return;
        if(kind==LocalAiRequestKind.Create3D&&(_graphSnapshot is not null||!LocalAiCreate3DDraft.ValidContext(context)))return;
        if(kind==LocalAiRequestKind.Layout3D&&(_graphSnapshot is not null||!LocalAiLayout3DDraft.ValidContext(context)))return;
        _answer.Text="";_draftDisplayed=false;_proposal=null;_move3DProposal=null;_createProposal=null;_layoutProposal=null;_create3DProposal=null;_layout3DProposal=null;_layoutPreview=null;_create3DPreview=null;_layout3DPreview=null;
        var active=Begin("LocalAiThinking");
        try
        {
            var reply=await _client.AskAsync(model,question,context,active.Token,kind);
            active.Token.ThrowIfCancellationRequested();
            if(!_closed)
            {
                if(kind==LocalAiRequestKind.Move2D)
                {
                    if(LocalAiMoveDraft.TryParse(reply,context,out var draft))
                    {
                        _answer.Text=EditorLocalization.Format("LocalAiMoveDraftPreview",draft.BeforeX,draft.BeforeY,draft.X,draft.Y);
                        if(_applyPosition is not null)
                        {
                            _proposal=LocalAiPositionProposal.Create(_scene,_focus.SelectedItem as LocalAiFocusChoice,draft);
                            if(_proposal is { } p)_answer.Text=EditorLocalization.Format("LocalAiApplyPositionPreview",p.BeforeX,p.BeforeY,p.X,p.Y);
                        }
                        _draftDisplayed=true;_status.Text=T("LocalAiMoveDraftReady");
                    }
                    else _status.Text=T("LocalAiMoveDraftInvalid");
                }
                else if(kind==LocalAiRequestKind.Move3D)
                {
                    if(LocalAiMove3DDraft.TryParse(reply,context,out var draft))
                    {
                        _move3DProposal=_applyMove3D is null?null:LocalAiMove3DProposal.Create(_scene,_focus.SelectedItem as LocalAiFocusChoice,draft);
                        var before=_move3DProposal?.Before??draft.Before;var after=draft.Position;
                        _answer.Text=EditorLocalization.Format("LocalAiMove3DPreview",before.X,before.Y,before.Z,after.X,after.Y,after.Z);
                        _draftDisplayed=true;_status.Text=T(_applyMove3D is not null&&_move3DProposal is null?"LocalAiMove3DConflict":"LocalAiMoveDraftReady");
                    }
                    else _status.Text=T("LocalAiMoveDraftInvalid");
                }
                else if(kind==LocalAiRequestKind.Create2D)
                {
                    if(LocalAiCreateDraft.TryParse(reply,context,out var draft))
                    {
                        string preset=ObjectPreset(draft),size=ObjectSize(draft);
                        _answer.Text=EditorLocalization.Format("LocalAiCreatePreview",draft.Name,preset,draft.X,draft.Y,size);
                        if(_applyCreate is not null)_createProposal=LocalAiCreateProposal.Create(_scene,draft);
                        _draftDisplayed=true;_status.Text=T(_applyCreate is not null&&_createProposal is null?"LocalAiCreateConflict":"LocalAiCreateReady");
                    }
                    else _status.Text=T("LocalAiCreateInvalid");
                }
                else if(kind==LocalAiRequestKind.Layout2D)
                {
                    if(LocalAiLayoutDraft.TryParse(reply,context,out var draft)&&draft is not null)
                    {
                        _layoutPreview=draft;
                        var rows=draft.Objects.Select(d=>EditorLocalization.Format("LocalAiLayoutRow",d.Name,ObjectPreset(d),d.X,d.Y,ObjectSize(d)));
                        _answer.Text=EditorLocalization.Format("LocalAiLayoutPreview",draft.Objects.Count,string.Join("\n",rows));
                        if(_applyLayout is not null)_layoutProposal=LocalAiLayoutProposal.Create(_scene,draft);
                        _draftDisplayed=true;_status.Text=T(_applyLayout is not null&&_layoutProposal is null?"LocalAiLayoutConflict":"LocalAiLayoutReady");
                    }
                    else _status.Text=T("LocalAiLayoutInvalid");
                }
                else if(kind==LocalAiRequestKind.Create3D)
                {
                    if(LocalAiCreate3DDraft.TryParse(reply,context,out var draft))
                    {
                        _create3DPreview=draft;
                        string kindLabel=T(draft.Kind switch{"cube"=>"Scene3DCube","plane"=>"Scene3DPlane","sphere"=>"Scene3DSphere",_=>"Scene3DCylinder"});
                        _answer.Text=EditorLocalization.Format("LocalAiCreate3DPreview",draft.Name,kindLabel,
                            draft.Position.X,draft.Position.Y,draft.Position.Z,draft.Scale.X,draft.Scale.Y,draft.Scale.Z,draft.Rgb.ToString("X6",CultureInfo.InvariantCulture));
                        if(_applyCreate3D is not null)_create3DProposal=LocalAiCreate3DProposal.Create(_scene,draft);
                        _draftDisplayed=true;_status.Text=T(_applyCreate3D is not null&&_create3DProposal is null?"LocalAiCreate3DConflict":"LocalAiCreate3DReady");
                    }
                    else _status.Text=T("LocalAiCreate3DInvalid");
                }
                else if(kind==LocalAiRequestKind.Layout3D)
                {
                    if(LocalAiLayout3DDraft.TryParse(reply,context,out var draft)&&draft is not null)
                    {
                        _layout3DPreview=draft;
                        var rows=draft.Objects.Select(LocalAiCreate3DPreviewWindow.DescribeRow);
                        _answer.Text=EditorLocalization.Format("LocalAiLayout3DPreview",draft.Objects.Count,string.Join("\n",rows));
                        if(_applyLayout3D is not null)_layout3DProposal=LocalAiLayout3DProposal.Create(_scene,draft);
                        _draftDisplayed=true;_status.Text=T(_applyLayout3D is not null&&_layout3DProposal is null?"LocalAiLayout3DConflict":"LocalAiLayout3DReady");
                    }
                    else _status.Text=T("LocalAiLayout3DInvalid");
                }
                else
                {
                    _answer.Text=reply.Text;
                    _status.Text=T(reply.Truncated?"LocalAiTruncated":"LocalAiAnswered");
                }
            }
        }
        catch(OperationCanceledException){if(!_closed)_status.Text=T("LocalAiCancelled");}
        catch(LocalAiException error)
        {
            if(!_closed)
            {
                _status.Text=Describe(error);
                if(error.Failure is LocalAiFailure.ModelChanged or LocalAiFailure.Incompatible or LocalAiFailure.Connection or
                    LocalAiFailure.CloudEnabled or LocalAiFailure.CloudUnverified or LocalAiFailure.NoLocalModels)
                {ClearModels();}
            }
        }
        catch(Exception){if(!_closed)_status.Text=T("LocalAiUnexpected");}
        finally{End(active);}
    }

    /// <summary>Show an optional diagram of validated objects only, without invoking the model or mutating the scene.</summary>
    private async Task ShowLayoutMapAsync()
    {
        if(_closed||_active is not null||_layoutPreview is not { } draft)return;
        await new LocalAiLayoutPreviewWindow(draft).ShowDialog(this);
    }

    /// <summary>Read-only perspective of the validated draft, never the existing scene or its resources.</summary>
    private async Task ShowCreate3DVisualAsync()
    {
        if(_closed||_active is not null)return;
        if(_layout3DPreview is { } group)await new LocalAiCreate3DPreviewWindow(group).ShowDialog(this);
        else if(_create3DPreview is { } draft)await new LocalAiCreate3DPreviewWindow(draft).ShowDialog(this);
    }

    /// <summary>Localized names and sizes are host-rendered from checked numeric fields, never raw model text.</summary>
    private static string ObjectPreset(LocalAiCreateDraft d)=>T(d.Kind switch
    {LocalAiObjectKind.Empty=>"LocalAiCreateEmpty",LocalAiObjectKind.Solid=>"LocalAiCreateSolid",_=>"LocalAiCreateTrigger"});
    private static string ObjectSize(LocalAiCreateDraft d)=>d.Width is double w&&d.Height is double h?
        EditorLocalization.Format("LocalAiCreateSize",w,h):T("LocalAiCreateNoSize");

    /// <summary>Explicit user action only; discard the one-shot proposal before trusted host revalidation.</summary>
    private void ApplyProposal()
    {
        if(_closed||_active is not null)return;
        var move3D=_move3DProposal;var position=_proposal;var create=_createProposal;var layout=_layoutProposal;var create3D=_create3DProposal;var layout3D=_layout3DProposal;
        _proposal=null;_move3DProposal=null;_createProposal=null;_layoutProposal=null;_create3DProposal=null;_layout3DProposal=null;RefreshControls();
        if(move3D is not null&&_applyMove3D is not null)
        {
            if(_applyMove3D(move3D)){Close();return;}
            _status.Text=T("LocalAiMove3DConflict");
        }
        else if(layout3D is not null&&_applyLayout3D is not null)
        {
            if(_applyLayout3D(layout3D)){Close();return;}
            _status.Text=T("LocalAiLayout3DConflict");
        }
        else if(create3D is not null&&_applyCreate3D is not null)
        {
            if(_applyCreate3D(create3D)){Close();return;}
            _status.Text=T("LocalAiCreate3DConflict");
        }
        else if(layout is not null&&_applyLayout is not null)
        {
            if(_applyLayout(layout)){Close();return;}
            _status.Text=T("LocalAiLayoutConflict");
        }
        else if(create is not null&&_applyCreate is not null)
        {
            if(_applyCreate(create)){Close();return;}
            _status.Text=T("LocalAiCreateConflict");
        }
        else if(position is not null&&_applyPosition is not null)
        {
            if(_applyPosition(position)){Close();return;}
            _status.Text=T("LocalAiApplyPositionRejected");
        }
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
    private static string Describe(LocalAiException error)=>error.Failure switch
    {
        LocalAiFailure.HttpStatus=>EditorLocalization.Format("LocalAiHttpStatus",error.Status),
        LocalAiFailure.ContextTooLong when error.PromptTokens>0&&error.ContextTokens>0=>EditorLocalization.Format("LocalAiContextTooLongCounts",error.PromptTokens,error.ContextTokens),
        _=>T("LocalAiError"+error.Failure)
    };
    private static string T(string key)=>EditorLocalization.Get(key);
    private static TextBlock Label(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
}
