using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Assign a named project reputation to the selected NPC's approach/patrol activation.</summary>
internal sealed class NpcRelationshipWindow:Window
{
    internal NpcRelationshipWindow(ForgeSceneManifest scene,ForgeSceneEntity npc,GraphDocument? graph,ProjectSharedKeyReport report,Action<NpcRelationshipSettings> validate)
    {
        static string L(string ru,string en)=>NpcRelationshipSettings.L(ru,en);
        static TextBlock Text(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control field)=>new(){Spacing=4,Children={Text(title),field}};
        Title=L("Отношение NPC · репутация","NPC relationship · reputation");Name="NpcRelationshipWindow";Width=620;Height=485;MinWidth=480;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var choices=NpcRelationshipSettings.Choices(report,npc);
        var values=choices.Select(key=>report.Rows.Single(r=>r.Key==key).Caption).ToArray();
        var keyPicker=new ComboBox{Name="RelationshipKey",ItemsSource=values,SelectedIndex=values.Length>0?0:-1,HorizontalAlignment=HorizontalAlignment.Stretch};
        var operation=new ComboBox{Name="RelationshipOperation",ItemsSource=new[]{L("Ниже порога","Below threshold"),L("Не ниже порога","At or above threshold")},
            SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var threshold=new NumericUpDown{Name="RelationshipThreshold",Minimum=-1000000,Maximum=1000000,Value=0,FormatString="0",HorizontalAlignment=HorizontalAlignment.Stretch};
        var preview=Text("");preview.Name="RelationshipPreview";var status=Text("");status.Name="RelationshipStatus";
        var apply=new Button{Name="RelationshipCreate",Content=L("Создать черновик","Create draft")};apply.Classes.Add("primary");
        var cancel=new Button{Name="RelationshipCancel",Content=L("Отмена","Cancel")};cancel.Click+=(_,_)=>Close(null);
        NpcRelationshipSettings? Settings()
        {
            if(keyPicker.SelectedIndex<0||keyPicker.SelectedIndex>=choices.Length||operation.SelectedIndex<0||
                threshold.Value is not decimal value||decimal.Truncate(value)!=value)return null;
            var options=new NpcRelationshipSettings(npc.Id,choices[keyPicker.SelectedIndex],NpcRelationshipSettings.Output(npc),operation.SelectedIndex==0?"lt":"ge",(int)value);
            return options.SourcesAvailable(scene,graph,report)?options:null;
        }
        void Refresh()
        {
            var s=Settings();apply.IsEnabled=s is not null;
            if(s is null){preview.Text="";status.Text=NpcRelationshipSettings.Reason(scene,npc,graph,report)??NpcRelationshipSettings.Unavailable().Message;return;}
            preview.Text=s.Reputation+(s.Operation=="lt"?" < ":" ≥ ")+s.Threshold+" → "+
                L("поведение активно","behaviour active")+"\n"+L("Иначе NPC не перемещается. Ключ активности: ","Otherwise the NPC remains stationary. Activation value: ")+s.Activation;
            status.Text=L("При запуске сцены и изменении репутации состояние пересчитывается автоматически.","Recomputed on scene start and on changes to reputation.");
        }
        keyPicker.SelectionChanged+=(_,_)=>Refresh();operation.SelectionChanged+=(_,_)=>Refresh();threshold.ValueChanged+=(_,_)=>Refresh();
        apply.Click+=(_,_)=>{try{if(Settings() is {} s){validate(s);Close(s);}}catch(Exception error){status.Text=error.Message;}};
        var content=new StackPanel{Spacing=10,Children={new TextBlock{Text=npc.Name,FontWeight=FontWeight.Bold},
            Text(L("Свяжите поведение NPC с общим числом репутации или принадлежности к фракции. Это число можно менять через диалоги, задания и обычную визуальную логику.",
                "Link NPC behaviour to a shared reputation or faction value. Dialogues, quests and visual logic can change that value.")),
            Field(L("Общий параметр","Shared value"),keyPicker),Field(L("Когда NPC активен","When NPC is active"),operation),
            Field(L("Порог","Threshold"),threshold),StudioAssetCatalog.Surface(preview),
            Text(L("Не создаёт новый способ движения. Если ранее создан готовый игровой контакт этого NPC без ключа активности, условие будет добавлено и в него.",
                "Does not create a new movement system. A previously generated gameplay contact without an activation value also receives the condition."))}};
        var grid=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto,Auto"),RowSpacing=8,Children={new ScrollViewer{Content=content}}};
        Grid.SetRow(status,1);grid.Children.Add(status);var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetRow(buttons,2);grid.Children.Add(buttons);Content=grid;Refresh();
    }
}
