using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Choose an exact eligible sprite and inspect the bounded motion before graph insertion.</summary>
internal sealed class DecorativeMotionRecipePanel:StackPanel
{
    private sealed record Choice(Guid Id,string Label){public override string ToString()=>Label;}
    private readonly ForgeSceneManifest _scene;
    private readonly GraphDocument _document;
    private readonly ComboBox _target,_axis,_direction;
    private readonly TextBox _amplitude,_period;
    private readonly TextBlock _preview;
    private readonly TextBlock _pathPreview;
    internal event Action? Changed;

    internal DecorativeMotionRecipePanel(ForgeSceneManifest scene,GraphDocument document)
    {
        _scene=scene;_document=document;Spacing=6;IsVisible=false;
        string L(string key)=>EditorLocalization.Get(key);
        TextBlock Label(string key)=>new(){Text=L(key),TextWrapping=TextWrapping.Wrap};
        var targets=DecorativeMotionRecipeSettings.AvailableTargets(scene,document).Select(e=>new Choice(e.Id,
            PortalRepairWindow.Destination.Safe(e.Name)+" · "+e.Id.ToString("D"))).ToArray();
        _target=new ComboBox{Name="DecorMotionTarget",ItemsSource=targets,SelectedIndex=targets.Length==1?0:-1,HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=L("GraphDecorMotionChoose")};
        _axis=new ComboBox{Name="DecorMotionAxis",ItemsSource=new[]{L("GraphDecorMotionX"),L("GraphDecorMotionY"),L("GraphDecorMotionAngle")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        _direction=new ComboBox{Name="DecorMotionDirection",ItemsSource=new[]{L("GraphDecorMotionPositive"),L("GraphDecorMotionNegative")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        _amplitude=new TextBox{Name="DecorMotionAmplitude",Text="30",MaxLength=3};
        _period=new TextBox{Name="DecorMotionPeriod",Text="120",MaxLength=3};
        _preview=new TextBlock{Name="DecorMotionPreview",TextWrapping=TextWrapping.Wrap,Opacity=.9};
        _pathPreview=new TextBlock{Name="DecorMotionPathPreview",TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold};
        var targetSelector=StudioChoiceFilter.Wrap<Choice>(_target,"DecorMotionTarget",item=>item.Label);
        foreach(var c in new Control[]{Label("GraphDecorMotionTarget"),targetSelector,Label("GraphDecorMotionAxis"),_axis,Label("GraphDecorMotionDirection"),_direction,
            Label("GraphDecorMotionAmplitude"),_amplitude,Label("GraphDecorMotionPeriod"),_period,_preview,_pathPreview,Label("GraphDecorMotionHelp")})Children.Add(c);
        _target.SelectionChanged+=(_,_)=>Update();_axis.SelectionChanged+=(_,_)=>Update();_direction.SelectionChanged+=(_,_)=>Update();
        _amplitude.TextChanged+=(_,_)=>Update();_period.TextChanged+=(_,_)=>Update();Update();
    }

    internal DecorativeMotionRecipeSettings? Read()
    {
        if(_target.SelectedItem is not Choice target||_axis.SelectedIndex is <0 or >2||_direction.SelectedIndex is <0 or >1||
            !int.TryParse(_amplitude.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int amplitude)||
            !int.TryParse(_period.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int period))return null;
        var result=new DecorativeMotionRecipeSettings(target.Id,(DecorativeMotionAxis)_axis.SelectedIndex,amplitude,period,_direction.SelectedIndex==0);
        return result.TargetAvailable(_scene,_document)?result:null;
    }

    /// <summary>Explain the precise invalid field without conflating a search filter with absence of eligible objects.</summary>
    internal string Error()
    {
        if(DecorativeMotionRecipeSettings.AvailableTargets(_scene,_document).Length==0)return "GraphDecorMotionNoTarget";
        if(_target.SelectedItem is not Choice)return "GraphDecorMotionChoose";
        if(_axis.SelectedIndex is <0 or >2||_direction.SelectedIndex is <0 or >1)return "GraphDecorMotionInvalid";
        if(!int.TryParse(_amplitude.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int amplitude)||
            amplitude<1||amplitude>(_axis.SelectedIndex==2?180:500))return _axis.SelectedIndex==2?"DecorMotionAngleRange":"DecorMotionDistanceRange";
        if(!int.TryParse(_period.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int period)||
            period<30||period>600||period%2!=0)return "DecorMotionPeriodRange";
        return "DecorMotionBounds";
    }

    private void Update()
    {
        var cycle=Read();
        _preview.Text=cycle is {} options?EditorLocalization.Format("GraphDecorMotionPreview",(_target.SelectedItem as Choice)?.Label??"",
            _axis.SelectedItem?.ToString()??"",options.Positive?"+":"−",options.Amplitude,
            EditorLocalization.Get(options.Axis==DecorativeMotionAxis.Rotation?"GraphDecorMotionDegrees":"GraphDecorMotionPixels"),
            options.Half,options.Period,(options.Period/60d).ToString("0.##",CultureInfo.InvariantCulture)):EditorLocalization.Get(Error());
        _pathPreview.Text=cycle is not null?EditorLocalization.Format("DecorMotionPathPreview",
            cycle.Half,cycle.Positive?cycle.Amplitude:-cycle.Amplitude,cycle.Period):"";
        Changed?.Invoke();
    }
}
