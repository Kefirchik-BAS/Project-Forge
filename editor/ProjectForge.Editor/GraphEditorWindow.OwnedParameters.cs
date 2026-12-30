using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Show the same RGB preview and swatches in both script attachment and saved parameter editing.</summary>
    private static StackPanel ParameterColorPanel(TextBox field,Func<int?> read,string previewName)
    {
        var preview=new Border{Name=previewName,Width=24,Height=24,CornerRadius=new CornerRadius(4),
            BorderBrush=Brush.Parse("#768493"),BorderThickness=new Thickness(1)};
        void Preview()
        {
            int? value=read();
            preview.Background=value is int exact&&exact is >=0 and <=ProjectForge.VisualLogic.GraphNodeTypes.MaxSpriteTint
                ?new SolidColorBrush(Color.FromRgb((byte)(exact>>16),(byte)(exact>>8),(byte)exact)):Brushes.Transparent;
        }
        field.TextChanged+=(_,_)=>Preview();Preview();
        var colorRow=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=6};
        colorRow.Children.Add(field);Grid.SetColumn(preview,1);colorRow.Children.Add(preview);
        var palette=new WrapPanel();
        foreach(string hex in new[]{"FFFFFF","F8B84E","F45959","42CB8B","48B5F1","AD90FA"})
        {
            var swatch=new Button{Width=22,Height=22,Padding=new Thickness(2),
                Content=new Border{Width=14,Height=14,CornerRadius=new CornerRadius(2),Background=Brush.Parse("#"+hex)}};
            ToolTip.SetTip(swatch,"#"+hex);swatch.Click+=(_,_)=>field.Text="#"+hex;palette.Children.Add(swatch);
        }
        return new StackPanel{Spacing=4,Children={colorRow,palette}};
    }

    /// <summary>Edit one declaration in the graph draft. Cancelling leaves its history untouched.</summary>
    private async Task<Guid?> EditOwnedIntegerAsync(Window owner,ForgeSceneEntity entity,Guid? variableId)
    {
        var current=_draft.Document.Variables.FirstOrDefault(v=>v.Id==variableId);
        var dialog=new Window { Title=T("OwnParameters")+" · "+entity.Name,Width=470,Height=530,
            MinHeight=330,MinWidth=380,WindowStartupLocation=WindowStartupLocation.CenterOwner };
        var body=new StackPanel {Spacing=8,Margin=new Thickness(16)};
        var name=new TextBox { Name="OwnedIntegerLabel", MaxLength=80,PlaceholderText=T("ObjInlineName"),
            Text=current is null?"":SceneGraphDraft.ParameterOwners(_draft.Document)[current.Id].Label };
        var binding=current is null?null:SceneGraphDraft.ParameterOwners(_draft.Document)[current.Id];
        bool color=current is not null&&SceneGraphDraft.IsColorParameter(_draft.Document,current.Id,binding);
        string initialText=current?.DefaultValue?.ToString()??"0";
        if(color&&int.TryParse(initialText,out int rgb))initialText="#"+rgb.ToString("X6");
        var value=new TextBox {Name="OwnedIntegerValue",MaxLength=11,Text=initialText};
        int? ReadValue()
        {
            string text=value.Text?.Trim()??"";
            if(color&&text.StartsWith('#'))return SceneSpritePresentation.TryParseTint(text,out int tint)?tint:null;
            return int.TryParse(text,out int n)?n:null;
        }
        body.Children.Add(Label(T("OwnName"),true));
        body.Children.Add(name);
        body.Children.Add(Label(T("ObjInlineInitial")));
        var mode=new ComboBox {Name="ParameterInputMode",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=new[]{T("OwnNumber"),T("OwnRange"),T("OwnToggle")},
            SelectedIndex=binding?.Toggle==true?2:binding?.Minimum is null?0:1 };
        body.Children.Add(mode);
        var bounds=new StackPanel { Orientation=Orientation.Horizontal,Spacing=6 };
        var min=new TextBox {Text=binding?.Minimum?.ToString()??"0",Width=110,MaxLength=11};
        var max=new TextBox {Text=binding?.Maximum?.ToString()??"100",Width=110,MaxLength=11};
        bounds.Children.Add(Label(T("OwnMin")));bounds.Children.Add(min);
        bounds.Children.Add(Label(T("OwnMax")));bounds.Children.Add(max);
        body.Children.Add(bounds);
        Control valueInput=color?ParameterColorPanel(value,ReadValue,"OwnedIntegerColorPreview"):value;
        body.Children.Add(valueInput);
        var slider=new Slider {TickFrequency=1,IsSnapToTickEnabled=true};
        var flag=new CheckBox { Content=T("OwnEnabled") };
        body.Children.Add(slider);body.Children.Add(flag);
        bool changing=false;
        void Sync()
        {
            if(changing)return;
            changing=true;
            try
            {
                bounds.IsVisible=mode.SelectedIndex==1;
                flag.IsVisible=mode.SelectedIndex==2;
                valueInput.IsVisible=!flag.IsVisible;
                slider.IsVisible=false;
                if(ReadValue() is not int n)return;
                if(flag.IsVisible){flag.IsChecked=n!=0;return;}
                if(!bounds.IsVisible||!int.TryParse(min.Text,out int low)||!int.TryParse(max.Text,out int high)||low>=high||color)return;
                if(low>=slider.Maximum)slider.Maximum=high;
                slider.Minimum=low;slider.Maximum=high;
                slider.Value=Math.Clamp(n,low,high);
                slider.IsVisible=true;
            }
            finally{changing=false;}
        }
        foreach(var field in new[]{min,max,value})field.TextChanged+=(_,_)=>Sync();
        mode.SelectionChanged+=(_,_)=>Sync();
        slider.PropertyChanged+=(_,args)=>{
            if(!changing && args.Property==Slider.ValueProperty && mode.SelectedIndex==1)
                value.Text=((int)Math.Round(slider.Value)).ToString();
        };
        Sync();
        body.Children.Add(Label(T("OwnHint")));
        var status=Label(""); status.Foreground=Brush.Parse("#FFC070");
        body.Children.Add(status);
        var buttons=new WrapPanel();
        var apply=MakeButton("OwnApply",()=>{
            int initial=flag.IsChecked==true?1:0;
            if(mode.SelectedIndex!=2)
            {
                if(ReadValue() is not int exact){status.Text=color?EditorLocalization.Format("ObjScriptInvalidColor",name.Text??""):T("ObjInlineError");return;}
                initial=exact;
            }
            int low=0,high=0;
            bool ranged=mode.SelectedIndex==1;
            if(ranged && (!int.TryParse(min.Text,out low)||!int.TryParse(max.Text,out high)))
            {status.Text=T("OwnRangeInvalid");return;}
            try { dialog.Close(_draft.SaveObjectParameter(entity.Id,entity.Name,name.Text??"",initial,variableId,
                ranged?low:null,ranged?high:null,mode.SelectedIndex==2)); }
            catch(Exception e){ status.Text=e.Message; }
        });
        buttons.Children.Add(apply);
        if(current is not null)
        {
            var remove=MakeButton("OwnRemove",()=>{
                try { _draft.DeleteObjectParameter(entity.Id,current.Id);dialog.Close(Guid.Empty); }
                catch(Exception e){ status.Text=e.Message; }
            });
            buttons.Children.Add(remove);
        }
        buttons.Children.Add(MakeButton("Cancel",()=>dialog.Close()));
        body.Children.Add(buttons);
        dialog.Content=new ScrollViewer {Content=body};
        return await dialog.ShowDialog<Guid?>(owner);
    }
}
