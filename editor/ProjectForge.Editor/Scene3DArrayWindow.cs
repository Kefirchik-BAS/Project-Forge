using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>A bounded row of additional instances, with explicit world-space offset per copy.</summary>
internal readonly record struct Scene3DArrayRequest(int Count,Vector3 Step)
{
    /// <summary>Compute positions from the original in double precision; reject the entire row rather than clamp or overlap it.</summary>
    internal bool TryPositions(Vector3 origin,int available,out Vector3[] positions)
    {
        positions=[];
        if(Count<1||Count>available||Count>=ScenePrimitives3D.Limit||Step==Vector3.Zero||
            !float.IsFinite(Step.X)||!float.IsFinite(Step.Y)||!float.IsFinite(Step.Z))return false;
        var staged=new Vector3[Count];
        var seen=new HashSet<Vector3>{origin};
        for(int i=1;i<=Count;i++)
        {
            double x=origin.X+(double)Step.X*i,y=origin.Y+(double)Step.Y*i,z=origin.Z+(double)Step.Z*i;
            var point=new Vector3((float)x,(float)y,(float)z);
            // Validate the actual serialized single-precision coordinates; do not reject a legal rounded endpoint.
            if(!(point.X is >=-100 and <=100&&point.Y is >=-100 and <=100&&point.Z is >=-100 and <=100)||!seen.Add(point))return false;
            staged[i-1]=point;
        }
        positions=staged;
        return true;
    }
}

/// <summary>Collect an explicit count and spacing; preview the final position, never change the scene before confirmation.</summary>
internal sealed class Scene3DArrayWindow:Window
{
    private readonly ScenePrimitive3D _source;
    private readonly int _available;
    private readonly TextBox _count=new(){Name="Scene3DArrayCount",Text="3",MaxLength=3};
    private readonly TextBox[] _step="XYZ".Select((axis,index)=>new TextBox{Name="Scene3DArrayStep"+axis,Text=index==0?"2":"0",MaxLength=24}).ToArray();
    private readonly TextBlock _summary=new(){Name="Scene3DArraySummary",TextWrapping=TextWrapping.Wrap};
    private readonly Button _apply=new(){Name="Scene3DArrayApply"};

    internal Scene3DArrayWindow(ScenePrimitive3D source,int available)
    {
        _source=source;_available=available;Title=T("Scene3DArrayCopies");Width=440;SizeToContent=SizeToContent.Height;
        CanResize=false;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _count.Text=Math.Min(3,available).ToString(CultureInfo.InvariantCulture);
        var row=new Grid{ColumnDefinitions=new("*,*,*"),ColumnSpacing=8};
        for(int i=0;i<3;i++)
        {
            var cell=new StackPanel{Spacing=4,Children={Label("XYZ"[i].ToString()),_step[i]}};
            Grid.SetColumn(cell,i);row.Children.Add(cell);
        }
        _apply.Content=T("GraphApply");_apply.Click+=(_,_)=>{if(TryRead(out var result,out _))Close(result);};
        var cancel=new Button{Name="Scene3DArrayCancel",Content=T("Cancel")};cancel.Click+=(_,_)=>Close(null);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={_apply,cancel}};
        Content=new StackPanel{Margin=new Thickness(16),Spacing=10,Children={
            Label(source.Name),Label(T("Scene3DArrayHelp")),Label(string.Format(T("Scene3DArrayCountLabel"),available)),_count,
            Label(T("Scene3DArrayStepLabel")),row,_summary,footer}};
        _count.TextChanged+=(_,_)=>Refresh();
        foreach(var field in _step)field.TextChanged+=(_,_)=>Refresh();
        Refresh();
    }

    /// <summary>Accept both decimal separators, finite coordinates and the original scene bounds.</summary>
    private bool TryRead(out Scene3DArrayRequest result,out Vector3[] positions)
    {
        result=default;positions=[];
        if(!int.TryParse(_count.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int count))return false;
        float[] step=new float[3];
        for(int i=0;i<3;i++)
            if(!float.TryParse((_step[i].Text??"").Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out step[i]))return false;
        result=new(count,new(step[0],step[1],step[2]));
        return result.TryPositions(_source.Position,_available,out positions);
    }

    /// <summary>Reflect only a valid complete row and its final origin; invalid partial input disables Apply.</summary>
    private void Refresh()
    {
        _apply.IsEnabled=TryRead(out var request,out var positions);
        if(_apply.IsEnabled)_summary.ClearValue(TextBlock.ForegroundProperty);
        else _summary.Foreground=Brushes.Orange;
        _summary.Text=_apply.IsEnabled?string.Format(T("Scene3DArraySummary"),request.Count,
            positions[^1].X.ToString("G9",CultureInfo.InvariantCulture),
            positions[^1].Y.ToString("G9",CultureInfo.InvariantCulture),
            positions[^1].Z.ToString("G9",CultureInfo.InvariantCulture)):T("Scene3DArrayInvalid");
    }

    private static TextBlock Label(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
    private static string T(string key)=>EditorLocalization.Get(key);
}
