using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Show an exact bounded pattern preview; no scene changes until explicit confirmation.</summary>
internal sealed class ObjectArrayWindow : Window
{
    private readonly ForgeSceneManifest _scene;
    private readonly IReadOnlySet<Guid> _selection;
    private readonly string? _sourceError;
    private ObjectArrayRequest? _reviewedRequest;
    private readonly ComboBox _pattern=new(){Name="ObjectArrayPattern",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly TextBox _rows = new() { Name = "ObjectArrayRows", Text = "2", MaxLength = 2 };
    private readonly TextBox _columns = new() { Name = "ObjectArrayColumns", Text = "2", MaxLength = 2 };
    private readonly TextBox _dx = new() { Name = "ObjectArrayStepX", Text = "100", MaxLength = 24 };
    private readonly TextBox _dy = new() { Name = "ObjectArrayStepY", Text = "100", MaxLength = 24 };
    private readonly TextBlock _countLabel=new(){TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    private readonly TextBlock _xLabel=new(){TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    private readonly TextBlock _yLabel=new(){TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    private readonly TextBox _seed=new(){Name="ObjectArraySeed",Text="1",MaxLength=10};
    private readonly TextBox _jitter=new(){Name="ObjectArrayJitter",Text="25",MaxLength=2};
    private readonly Grid _jitterFields=new(){Name="ObjectArrayJitterFields",IsVisible=false,ColumnDefinitions=new("*,*,Auto"),ColumnSpacing=12};
    private readonly TextBlock _hint=new(){TextWrapping=TextWrapping.Wrap,Opacity=.85};
    private readonly ListBox _preview = new() { Name = "ObjectArrayPreview" };
    private readonly Canvas _scheme=new(){Name="ObjectArrayScheme",Width=270,Height=210,Background=new SolidColorBrush(Color.Parse("#212630")),ClipToBounds=true,IsHitTestVisible=false};
    private readonly TextBlock _status = new() { Name = "ObjectArrayStatus", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gold };
    private readonly Button _apply = new() { Name = "ObjectArrayApply", IsEnabled = false, Content = T("ObjectArrayApply") };
    private static string T(string key) => EditorLocalization.Get(key);

    internal ObjectArrayWindow(ForgeSceneManifest scene, IReadOnlySet<Guid> selection, string? sourceError)
    {
        _scene = scene; _selection = selection; _sourceError = sourceError;
        Title = T("ObjectArrayTitle"); Width = 900; Height = 635; MinWidth = 700; MinHeight = 530;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var body = new Grid { Margin = new Thickness(12), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 8 };
        var intro = new StackPanel { Spacing = 6 };
        intro.Children.Add(new TextBlock { Text = T("ObjectArrayHelp"), TextWrapping = TextWrapping.Wrap });
        var patternRow=new Grid{ColumnDefinitions=new("Auto,*"),ColumnSpacing=8};
        var patternLabel=new TextBlock{Text=T("ObjectArrayPatternLabel"),VerticalAlignment=VerticalAlignment.Center};
        patternRow.Children.Add(patternLabel);
        _pattern.ItemsSource=new[]{T("ObjectArrayPatternGrid"),T("ObjectArrayPatternBorder"),T("ObjectArrayPatternChecker"),
            T("ObjectArrayPatternStaggered"),T("ObjectArrayPatternLine"),T("ObjectArrayPatternRing"),
            T("ObjectArrayPatternTriangle"),T("ObjectArrayPatternArc"),T("ObjectArrayPatternJitter")};
        _pattern.SelectedIndex=0;
        Avalonia.Automation.AutomationProperties.SetName(_pattern,patternLabel.Text);
        Grid.SetColumn(_pattern,1);patternRow.Children.Add(_pattern);intro.Children.Add(patternRow);intro.Children.Add(_hint);
        var fields = new Grid { ColumnDefinitions = new("*,*"), RowDefinitions = new("Auto,Auto"), ColumnSpacing = 12, RowSpacing = 4 };
        AddField(_rows, new TextBlock(), "ObjectArrayRowsLabel", 0, 0);
        AddField(_columns, _countLabel, "ObjectArrayColumnsLabel", 0, 1);
        AddField(_dx, _xLabel, "ObjectArrayStepXLabel", 1, 0);
        AddField(_dy, _yLabel, "ObjectArrayStepYLabel", 1, 1);
        AddField(_seed,new TextBlock(),"ObjectArraySeedLabel",0,0,_jitterFields);
        AddField(_jitter,new TextBlock(),"ObjectArrayJitterLabel",0,1,_jitterFields);
        var reroll=new Button{Name="ObjectArraySeedNext",Content=T("ObjectArraySeedNext")};
        Grid.SetColumn(reroll,2);_jitterFields.Children.Add(reroll);
        reroll.Click+=(_,_)=>_seed.Text=uint.TryParse(_seed.Text,out uint current)?unchecked(current+1u).ToString(System.Globalization.CultureInfo.InvariantCulture):"1";
        void AddField(TextBox input,TextBlock label,string key,int row,int column,Grid? host=null)
        {
            label.Text=T(key);label.TextWrapping=TextWrapping.Wrap;label.VerticalAlignment=VerticalAlignment.Center;
            Avalonia.Automation.AutomationProperties.SetName(input,label.Text);
            var pair = new Grid { ColumnDefinitions = new("*,100"), ColumnSpacing = 5,Children={label} };
            Grid.SetColumn(input, 1); pair.Children.Add(input);
            Grid.SetRow(pair, row); Grid.SetColumn(pair, column); (host??fields).Children.Add(pair);
        }
        intro.Children.Add(fields);intro.Children.Add(_jitterFields); intro.Children.Add(_status); body.Children.Add(intro);
        var middle=new Grid{ColumnDefinitions=new("Auto,6,*"),ColumnSpacing=6};
        var schemePanel=new StackPanel{Spacing=5,Children={_scheme,
            new TextBlock{Text=T("ObjectArraySchemeLegend"),TextWrapping=TextWrapping.Wrap,MaxWidth=270,FontSize=12}}};
        middle.Children.Add(StudioDialog.Section(T("ObjectArraySchemeTitle"),schemePanel));
        StudioDialog.Divider(middle,1,0,"ObjectArrayDivider");
        var list=StudioDialog.Section(T("ObjectArrayCoordinates"),_preview);
        Grid.SetColumn(list,2);middle.Children.Add(list);Grid.SetRow(middle,1);body.Children.Add(middle);
        var cancel = new Button { Name = "ObjectArrayCancel", Content = T("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close();
        _apply.Classes.Add("primary");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { cancel, _apply } };
        Grid.SetRow(buttons, 2); body.Children.Add(buttons); Content = body;
        foreach (var input in new[] { _rows, _columns, _dx, _dy, _seed, _jitter }) input.TextChanged += (_, _) => Refresh();
        _pattern.SelectionChanged+=(_,_)=>Refresh();
        _apply.Click += (_, _) =>
        {
            var request = CurrentRequest();
            // Reject a new request until its own preview is published, even if it is independently valid.
            if (request == _reviewedRequest && ObjectArrayPlan.Review(_scene, _selection, request, _sourceError).CanApply)
                Close(request);
            else Refresh();
        };
        Refresh();
    }

    /// <summary>Read raw control values at confirmation, including edits whose TextChanged event is queued.</summary>
    private ObjectArrayRequest CurrentRequest() => new(_rows.Text ?? "", _columns.Text ?? "", _dx.Text ?? "", _dy.Text ?? "",
        (ObjectArrayPattern)_pattern.SelectedIndex,_seed.Text??"",_jitter.Text??"");

    /// <summary>Keep exact per-object preview and authorization in sync with all inputs.</summary>
    private void Refresh()
    {
        var request = CurrentRequest();
        bool line=request.Pattern is ObjectArrayPattern.Line or ObjectArrayPattern.Ring or ObjectArrayPattern.Arc;
        bool ring=request.Pattern==ObjectArrayPattern.Ring;
        bool arc=request.Pattern==ObjectArrayPattern.Arc;
        _rows.IsEnabled=!line;_dy.IsEnabled=!ring;
        _jitterFields.IsVisible=request.Pattern==ObjectArrayPattern.Jitter;
        _countLabel.Text=T(line?"ObjectArrayPatternCount":"ObjectArrayColumnsLabel");
        _xLabel.Text=T(ring||arc?"ObjectArrayPatternRadius":"ObjectArrayStepXLabel");
        _yLabel.Text=T(arc?"ObjectArrayArcAngle":"ObjectArrayStepYLabel");
        Avalonia.Automation.AutomationProperties.SetName(_columns,_countLabel.Text);
        Avalonia.Automation.AutomationProperties.SetName(_dx,_xLabel.Text);
        Avalonia.Automation.AutomationProperties.SetName(_dy,_yLabel.Text);
        _hint.Text=T(request.Pattern switch
        {
            ObjectArrayPattern.Border=>"ObjectArrayBorderHelp",ObjectArrayPattern.Checkerboard=>"ObjectArrayCheckerHelp",
            ObjectArrayPattern.Staggered=>"ObjectArrayStaggeredHelp",ObjectArrayPattern.Line=>"ObjectArrayLineHelp",
            ObjectArrayPattern.Ring=>"ObjectArrayRingHelp",ObjectArrayPattern.Triangle=>"ObjectArrayTriangleHelp",
            ObjectArrayPattern.Arc=>"ObjectArrayArcHelp",ObjectArrayPattern.Jitter=>"ObjectArrayJitterHelp",_=>"ObjectArrayGridHelp"
        });
        var review = ObjectArrayPlan.Review(_scene, _selection, request, _sourceError);
        _reviewedRequest = review.CanApply ? request : null;
        _preview.ItemsSource = review.Rows;
        _apply.IsEnabled = review.CanApply;
        _status.Text = review.Error is null ? EditorLocalization.Format("ObjectArrayCount", _selection.Count, review.Rows.Length) : T(review.Error);
        if(review.CanApply&&_scene.Entities.Any(e=>_selection.Contains(e.Id)&&EncounterCopyPolicy.HasOutput(e)))
            _status.Text+=" "+T("EncounterCopyOutputCleared");
        RenderScheme(review);
    }

    /// <summary>Fit exact authored centers, retaining original/copy distinction. This is a placement diagram, not sprite bounds.</summary>
    private void RenderScheme(ObjectArrayReview review)
    {
        _scheme.Children.Clear();
        var original=_scene.Entities.Where(e=>_selection.Contains(e.Id)).Select(e=>ForgeSceneTransform2D.Read(e))
            .Select(p=>(X:p.PositionX,Y:p.PositionY)).ToArray();
        var copies=review.Rows.Select(r=>(X:r.Pose.PositionX,Y:r.Pose.PositionY)).ToArray();
        var all=original.Concat(copies).Where(p=>double.IsFinite(p.X)&&double.IsFinite(p.Y)).ToArray();
        if(all.Length==0)return;
        double minX=all.Min(p=>p.X),maxX=all.Max(p=>p.X),minY=all.Min(p=>p.Y),maxY=all.Max(p=>p.Y);
        const double pad=14;
        double scale=Math.Min((_scheme.Width-2*pad)/Math.Max(maxX-minX,1),(_scheme.Height-2*pad)/Math.Max(maxY-minY,1));
        double centerX=minX+(maxX-minX)/2,centerY=minY+(maxY-minY)/2;
        void Mark((double X,double Y) point,bool source)
        {
            if(!double.IsFinite(point.X)||!double.IsFinite(point.Y))return;
            double size=source?9:6;
            var mark=new Ellipse{Width=size,Height=size,Fill=source?Brushes.Gold:Brushes.Teal,Stroke=source?Brushes.Orange:Brushes.LightCyan,StrokeThickness=1};
            Canvas.SetLeft(mark,_scheme.Width/2+(point.X-centerX)*scale-size/2);
            Canvas.SetTop(mark,_scheme.Height/2+(point.Y-centerY)*scale-size/2);
            _scheme.Children.Add(mark);
        }
        foreach(var p in copies)Mark(p,false);
        foreach(var p in original)Mark(p,true);
    }
}
