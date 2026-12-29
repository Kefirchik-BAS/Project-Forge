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
        foreach(var c in new Control[]{Label("GraphDecorMotionTarget"),_target,Label("GraphDecorMotionAxis"),_axis,Label("GraphDecorMotionDirection"),_direction,
            Label("GraphDecorMotionAmplitude"),_amplitude,Label("GraphDecorMotionPeriod"),_period,_preview,Label("GraphDecorMotionHelp")})Children.Add(c);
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

    internal string Error()=>_target.Items.Count==0?"GraphDecorMotionNoTarget":"GraphDecorMotionInvalid";

    private void Update()
    {
        _preview.Text=Read() is {} options?EditorLocalization.Format("GraphDecorMotionPreview",(_target.SelectedItem as Choice)?.Label??"",
            _axis.SelectedItem?.ToString()??"",options.Positive?"+":"−",options.Amplitude,
            EditorLocalization.Get(options.Axis==DecorativeMotionAxis.Rotation?"GraphDecorMotionDegrees":"GraphDecorMotionPixels"),
            options.Half,options.Period,(options.Period/60d).ToString("0.##",CultureInfo.InvariantCulture)):"";
        Changed?.Invoke();
    }
}
