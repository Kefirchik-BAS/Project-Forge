using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private sealed record HudEventRow(HudButton Button,Guid? EventId,string Status)
    {
        public override string ToString()=>$"{Button.Text} · {Button.Id.ToString()[..8]} · {Status}";
    }

    private sealed record HudActionTarget(Guid Id,string Text) { public override string ToString()=>Text; }
    private sealed record HudEventSelection(HudEventRow Row,HudButtonAction Action,Guid[] Targets,string Text);

    /// <summary>Pick a saved HUD button visually or by exact identity, then reveal or create its ordinary event.</summary>
    private async Task ShowHudButtonEventsAsync()
    {
        try
        {
            var buttons=SceneHud.Read(_scene).Buttons;
            if(buttons.Length==0){_status.Text=T("GraphHudButtonMissing");return;}
            var source=_draft.Document;
            var rows=buttons.Select(button=>
            {
                var existing=_draft.HudButtonEvent(button.Id);
                return new HudEventRow(button,existing,T(existing.HasValue?"GraphHudButtonBound":"GraphHudButtonUnbound"));
            }).ToArray();
            var dialog=new Window{Name="GraphHudButtonsWindow",Title=T("GraphHudButtons"),Width=860,Height=650,
                MinWidth=560,MinHeight=490,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var list=new ListBox{Name="GraphHudButtonsList",ItemsSource=rows,SelectedIndex=0,MinWidth=215};
            var preview=new HudPreviewCanvas{Name="GraphHudButtonsPreview",Activated=id=>
            {
                var row=rows.FirstOrDefault(r=>r.Button.Id==id);
                if(row is not null)list.SelectedItem=row;
            }};
            preview.SetDocument(HudDocument.Empty with {Buttons=buttons});
            var surface=new Border{Child=preview,Background=Brush.Parse("#171F30"),CornerRadius=new CornerRadius(8),ClipToBounds=true};
            var detail=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#EEC27B")};
            var variants=Enum.GetValues<HudButtonAction>();
            var actionPicker=new ComboBox{Name="GraphHudButtonAction",ItemsSource=variants.Select(action=>T("GraphHudAction"+action)).ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
            var targetPicker=new ComboBox{Name="GraphHudButtonTarget",HorizontalAlignment=HorizontalAlignment.Stretch,IsVisible=false};
            var message=new TextBox{Name="GraphHudButtonMessage",PlaceholderText=T("GraphHudActionMessage"),MaxLength=300,IsVisible=false};
            var targetChecks=new List<(HudActionTarget Target,CheckBox Check)>();
            var targetList=new StackPanel{Spacing=2};
            var countLabel=new TextBlock{VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
            var allTargets=MakeButton("GraphHudTargetAll",()=>{foreach(var item in targetChecks)item.Check.IsChecked=true;});
            var clearTargets=MakeButton("GraphHudTargetClear",()=>{foreach(var item in targetChecks)item.Check.IsChecked=false;});
            var groupTools=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6,Children={allTargets,clearTargets,countLabel}};
            var groupPanel=new StackPanel{Spacing=4,IsVisible=false,Children={groupTools,new ScrollViewer{MaxHeight=135,Content=targetList}}};
            var actionPanel=new StackPanel{Spacing=5,Children={new TextBlock{Text=T("GraphHudActionPrompt")},actionPicker,targetPicker,groupPanel,message}};
            HudButtonAction SelectedAction()=>actionPicker.SelectedIndex>=0?variants[actionPicker.SelectedIndex]:HudButtonAction.Empty;
            Guid[] SelectedTargets()=>SceneGraphDraft.IsHudTargetGroup(SelectedAction())?
                targetChecks.Where(v=>v.Check.IsChecked==true).Select(v=>v.Target.Id).ToArray():
                targetPicker.SelectedItem is HudActionTarget target?[target.Id]:[];
            string SelectedText()=>message.Text??"";
            var confirm=MakeButton("GraphHudButtonOpen",()=>
            {
                if(list.SelectedItem is HudEventRow row&&(row.EventId.HasValue||_draft.CanCreateHudButtonEventForTargets(row.Button.Id,SelectedAction(),SelectedTargets(),SelectedText()))
                    &&ReferenceEquals(source,_draft.Document))dialog.Close(new HudEventSelection(row,SelectedAction(),SelectedTargets(),SelectedText()));
            });
            confirm.Name="GraphHudButtonsConfirm";
            var cancel=MakeButton("Cancel",()=>dialog.Close(null));cancel.IsCancel=true;
            void Update()
            {
                if(list.SelectedItem is not HudEventRow row){confirm.IsEnabled=false;actionPanel.IsVisible=false;return;}
                actionPanel.IsVisible=!row.EventId.HasValue;
                confirm.Content=T(row.EventId.HasValue?"GraphHudButtonOpen":"GraphHudButtonCreate");
                countLabel.Text=EditorLocalization.Format("GraphHudTargetCount",SelectedTargets().Length,SceneGraphDraft.MaxHudActionTargets);
                confirm.IsEnabled=row.EventId.HasValue||_draft.CanCreateHudButtonEventForTargets(row.Button.Id,SelectedAction(),SelectedTargets(),SelectedText());
                detail.Text=$"{row.Button.Id} · {row.Status}"+(confirm.IsEnabled?"":$" · {T("GraphHudButtonSettingsRequired")}");
            }
            void UpdateTargets()
            {
                var action=SelectedAction();
                string Caption(HudText item)=>$"{item.Text} · {item.Id.ToString()[..8]}";
                HudActionTarget[] targets=action switch
                {
                    HudButtonAction.ShowElement or HudButtonAction.HideElement=>SceneHud.Elements(_scene).Select(item=>new HudActionTarget(item.Id,Caption(item))).ToArray(),
                    HudButtonAction.EnableButton or HudButtonAction.DisableButton=>buttons.Select(item=>new HudActionTarget(item.Id,Caption(item))).ToArray(),
                    HudButtonAction.ChangeScene=>_targets.Select(level=>new HudActionTarget(level.SceneId,$"{level.Name} · {level.SceneId.ToString()[..8]}")).ToArray(),
                    _=>[]
                };
                bool group=SceneGraphDraft.IsHudTargetGroup(action);
                targetPicker.ItemsSource=group?Array.Empty<HudActionTarget>():targets;targetPicker.SelectedIndex=-1;
                targetPicker.IsVisible=action==HudButtonAction.ChangeScene;
                groupPanel.IsVisible=group;
                targetChecks.Clear();targetList.Children.Clear();
                if(group)
                    foreach(var target in targets)
                    {
                        var check=new CheckBox{Content=target.Text,IsChecked=false,Tag=target.Id};
                        targetChecks.Add((target,check));targetList.Children.Add(check);
                        check.IsCheckedChanged+=(_,_)=>Update();
                    }
                allTargets.IsEnabled=targets.Length>0&&targets.Length<=SceneGraphDraft.MaxHudActionTargets;
                clearTargets.IsEnabled=targets.Length>0;
                message.IsVisible=action==HudButtonAction.Message;
                Update();
            }
            list.SelectionChanged+=(_,_)=>Update();
            actionPicker.SelectionChanged+=(_,_)=>UpdateTargets();
            targetPicker.SelectionChanged+=(_,_)=>Update();
            message.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Update();};
            UpdateTargets();
            var body=new Grid{ColumnDefinitions=new("2*,3*"),ColumnSpacing=9};
            body.Children.Add(list);Grid.SetColumn(surface,1);body.Children.Add(surface);
            var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=6,Children={cancel,confirm}};
            var layout=new Grid{RowDefinitions=new("Auto,*,Auto,Auto,Auto"),Margin=new Thickness(14),RowSpacing=8};
            layout.Children.Add(new TextBlock{Text=T("GraphHudButtonsHelp"),TextWrapping=TextWrapping.Wrap});
            Grid.SetRow(body,1);layout.Children.Add(body);Grid.SetRow(actionPanel,2);layout.Children.Add(actionPanel);
            Grid.SetRow(detail,3);layout.Children.Add(detail);Grid.SetRow(actions,4);layout.Children.Add(actions);dialog.Content=layout;
            if(await dialog.ShowDialog<HudEventSelection?>(this) is not { } selected)return;
            if(!ReferenceEquals(source,_draft.Document)){_status.Text=T("GraphQuickAddStale");return;}
            if(selected.Row.EventId is Guid existing){FocusNode(existing);return;}
            TryEdit(()=>
            {
                double entryWidth=NodeWidth(GraphNodeTypes.UiClick),operationWidth=0;
                double height=Math.Max(NodeHeight(GraphNodeTypes.UiClick),NodeHeight(GraphNodeTypes.End));
                int count=SceneGraphDraft.HudButtonActionCount(selected.Action,selected.Targets.Length);
                if(SceneGraphDraft.HudButtonActionNode(selected.Action) is string operation)
                {operationWidth=NodeWidth(operation)+70;height=Math.Max(height,NodeHeight(operation));}
                var position=FindFreePosition(40,100,entryWidth+70+operationWidth*count+NodeWidth(GraphNodeTypes.End),height);
                double actionX=position.X+entryWidth+70;
                double[] actionPositions=Enumerable.Range(0,count).Select(i=>actionX+operationWidth*i).ToArray();
                var entry=_draft.CreateHudButtonEventForTargets(selected.Row.Button.Id,position.X,position.Y,actionX+operationWidth*count,
                    selected.Action,selected.Targets,selected.Text,actionPositions);
                _armed=null;Refresh();FocusNode(entry);_status.Text=T("GraphHudEventCreated");
            });
        }
        catch(Exception error){_status.Text=error.Message;}
    }
}
