using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    // One target selection per compatible group for the lifetime of the picker.
    private sealed record StepTarget(StackPanel Panel,ComboBox Selector,string EmptyKey);

    private static string? StepTargetKind(string type)=>type switch
    {
        GraphNodeTypes.SetVisible or GraphNodeTypes.SetOpacity or GraphNodeTypes.SetMirror or
            GraphNodeTypes.SetTint or GraphNodeTypes.FollowCamera=>"GraphVisualTarget",
        GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint or
            GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightCone=>"GraphLightTarget",
        GraphNodeTypes.ParticleBurst=>"GraphParticleTarget",
        _=>null
    };

    // The card is created only for the selected entity, never for every search result.
    private StepTarget BuildStepTarget(string type,string kind,Action changed)
    {
        var objects=_scene.Entities.Where(e=>e.Enabled&&_draft.IsQuickTarget(e.Id,type)).ToArray();
        var lookup=objects.ToDictionary(e=>e.Id);
        var duplicates=objects.GroupBy(e=>e.Name,StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()>1)
            .Select(g=>g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var options=objects.Select((e,i)=>
        {
            string path=ForgeSceneSprite2D.ReadAssetPath(e)??"";
            string suffix=duplicates.Contains(e.Name)?" · "+System.IO.Path.GetFileName(path)+" #"+(i+1):"";
            return (Item:new Choice(e.Id,e.Name+suffix),Path:path);
        }).ToArray();
        var search=new TextBox{Name="GraphStepTargetSearch",PlaceholderText=T("GraphTargetSearchHint"),MaxLength=256};
        var picker=new ComboBox{Name="GraphStepTarget",HorizontalAlignment=HorizontalAlignment.Stretch};
        Avalonia.Automation.AutomationProperties.SetName(picker,T(kind));
        var preview=new StackPanel{Name="GraphStepPreview"};
        var panel=new StackPanel{Spacing=4,Children={Label(T(kind),true),search,picker,preview}};
        bool filtering=false;
        Guid? last=null;
        void Preview()
        {
            if(filtering)return;
            preview.Children.Clear();
            if(picker.SelectedItem is Choice choice&&lookup.TryGetValue(choice.Id,out var entity))
            {
                last=choice.Id;
                var card=ObjectCard(entity,compact:true);
                card.Name="GraphStepTargetCard";
                preview.Children.Add(card);
            }
            changed();
        }
        void Filter()
        {
            var query=(search.Text??"").Trim();
            var matches=options.Where(o=>ContainsPaletteTerm(o.Item.Label,query)||ContainsPaletteTerm(o.Path,query)||
                ContainsPaletteTerm(o.Item.Id.ToString("D"),query)).Select(o=>o.Item).ToArray();
            filtering=true;
            try
            {
                picker.ItemsSource=matches;
                picker.SelectedIndex=matches.Length==0?-1:Math.Max(0,Array.FindIndex(matches,o=>o.Id==last));
                picker.IsVisible=matches.Length!=0;
            }
            finally{filtering=false;}
            Preview();
        }
        search.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Filter();};
        picker.SelectionChanged+=(_,_)=>Preview();
        Filter();
        search.IsVisible=options.Length>0;
        return new StepTarget(panel,picker,options.Length==0?kind switch
        {
            "GraphLightTarget"=>"GraphStepNoLights",
            "GraphParticleTarget"=>"GraphStepNoEmitters",
            _=>"GraphVisualTargetInvalid"
        }:"GraphStepNoMatch");
    }

    // Display named modes instead of engine codes. Confirming still uses the normal draft validator.
    private StepForm CreateVisualStep(Window owner,string type,StepTarget target,Action changed)
    {
        var panel=new StackPanel{Spacing=4};
        bool tint=type is GraphNodeTypes.SetTint or GraphNodeTypes.SetLightColor;
        ComboBox? mode=null;
        TextBox? input=null;
        if(type is GraphNodeTypes.SetVisible or GraphNodeTypes.SetMirror)
        {
            string[] labels=type==GraphNodeTypes.SetVisible?["GraphInvisible","GraphVisible"]:
                ["GraphStepNoFlip","GraphStepFlipX","GraphStepFlipY","GraphStepFlipBoth"];
            mode=new ComboBox{Name="GraphStepMode",ItemsSource=labels.Select(T).ToArray(),SelectedIndex=0,
                HorizontalAlignment=HorizontalAlignment.Stretch};
            Avalonia.Automation.AutomationProperties.SetName(mode,NodeLabel(type));
            panel.Children.Add(mode);
        }
        else if(type!=GraphNodeTypes.FollowCamera)
        {
            string initial=type switch
            {
                GraphNodeTypes.ParticleBurst=>"24", GraphNodeTypes.SetLightRadius=>"180",
                GraphNodeTypes.SetLightCone=>"360",_=>tint?"FFFFFF":"100"
            };
            input=new TextBox{Name="GraphStepVisualValue",Text=initial,MaxLength=tint?7:12};
            Avalonia.Automation.AutomationProperties.SetName(input,NodeLabel(type));
            panel.Children.Add(Label(tint?T("GraphTintSource"):NodeLabel(type),true));
            panel.Children.Add(tint?ForgeColorPicker.Row(owner,input):input);
            input.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)changed();};
        }
        SceneGraphDraft.StepValues Read()
        {
            if(target.Selector.SelectedItem is not Choice selected)
                throw new InvalidOperationException(T(target.EmptyKey));
            int value=mode?.SelectedIndex??0;
            if(input is not null)
            {
                if(tint)
                {
                    if(!SceneSpritePresentation.TryParseTint(input.Text,out value))throw new InvalidOperationException(T("GraphTintInvalid"));
                }
                else
                {
                    var (min,max,error)=type switch
                    {
                        GraphNodeTypes.ParticleBurst=>(0,GraphNodeTypes.MaxParticleBurst,"GraphParticleBurstInvalid"),
                        GraphNodeTypes.SetLightRadius=>(16,2000,"GraphLightRadiusInvalid"),
                        GraphNodeTypes.SetLightCone=>(10,360,"GraphLightConeInvalid"),
                        GraphNodeTypes.SetOpacity=>(0,100,"GraphOpacityInvalid"),
                        _=>(0,100,"GraphLightPercentInvalid")
                    };
                    if(!int.TryParse(input.Text,out value)||value<min||value>max)throw new InvalidOperationException(T(error));
                }
            }
            return new SceneGraphDraft.StepValues("",selected.Id,value,Visible:mode?.SelectedIndex==1);
        }
        return new StepForm(panel,Read);
    }
}
