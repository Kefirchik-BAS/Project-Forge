using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Read-only authored collision/material picker and exact recipe preview; no file reading or playback.</summary>
internal sealed class ContactSoundRecipePanel : StackPanel
{
    private readonly ContactSoundRecipeSettings.Body[] _bodies;
    private readonly GraphDocument _graph;
    private readonly ComboBox _first,_second,_target;
    private readonly TextBlock _preview;
    private static string T(string key)=>EditorLocalization.Get(key);
    internal event Action? Changed;
    internal ContactSoundRecipePanel(ForgeSceneManifest scene,ForgeMaterial[] materials,GraphDocument graph)
    {
        _graph=graph;_bodies=ContactSoundRecipeSettings.Bodies(scene,materials);Spacing=6;IsVisible=false;
        ComboBox Pick(string name,string placeholder)
        {
            var picker=new ComboBox{Name=name,HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=T(placeholder),MaxDropDownHeight=260,
                ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<ContactSoundRecipeSettings.Body>((body,_)=>
                    body is null?null:new TextBlock{Text=body.ToString(),TextWrapping=TextWrapping.Wrap})};
            picker.SelectionChanged+=(_,_)=>ToolTip.SetTip(picker,picker.SelectedItem?.ToString());
            return picker;
        }
        _first=Pick("GraphContactSoundFirst","GraphContactSoundFirstLabel");
        _second=Pick("GraphContactSoundSecond","GraphContactSoundSecondLabel");
        _target=Pick("GraphContactSoundTarget","GraphContactSoundTargetLabel");
        _preview=new TextBlock{Name="GraphContactSoundPreview",TextWrapping=TextWrapping.Wrap,Opacity=.9};
        void Field(string key,Control input){Children.Add(new TextBlock{Text=T(key),FontWeight=FontWeight.SemiBold});Children.Add(input);}
        Field("GraphContactSoundFirstLabel",_first);Field("GraphContactSoundSecondLabel",_second);Field("GraphContactSoundTargetLabel",_target);
        Children.Add(_preview);Children.Add(new TextBlock{Text=T("GraphContactSoundHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.8});
        _first.SelectionChanged+=(_,_)=>UpdateSecond();_second.SelectionChanged+=(_,_)=>UpdateTarget();_target.SelectionChanged+=(_,_)=>Update();
        var dynamicBodies=_bodies.Where(ContactSoundRecipeSettings.IsDynamic).ToArray();
        _first.ItemsSource=dynamicBodies;_first.SelectedIndex=dynamicBodies.Length==1?0:-1;UpdateSecond();
    }
    private void UpdateSecond()
    {
        var first=_first.SelectedItem as ContactSoundRecipeSettings.Body;
        var options=first is null?[]:_bodies.Where(b=>ContactSoundRecipeSettings.Compatible(first,b)).ToArray();
        _second.ItemsSource=options;_second.SelectedIndex=options.Length==1?0:-1;UpdateTarget();
    }
    private void UpdateTarget()
    {
        var options=new[]{_first.SelectedItem as ContactSoundRecipeSettings.Body,_second.SelectedItem as ContactSoundRecipeSettings.Body}
            .OfType<ContactSoundRecipeSettings.Body>().Where(b=>b.Sound is not null).ToArray();
        _target.ItemsSource=options;_target.SelectedIndex=options.Length==1?0:-1;Update();
    }
    internal ContactSoundRecipeSettings? Read()
    {
        var settings=Selection();return settings?.Error(_bodies,_graph) is null?settings:null;
    }
    private ContactSoundRecipeSettings? Selection()=>_first.SelectedItem is ContactSoundRecipeSettings.Body first&&_second.SelectedItem is ContactSoundRecipeSettings.Body second
        ?new(first.Id,second.Id,(_target.SelectedItem as ContactSoundRecipeSettings.Body)?.Id??Guid.Empty):null;
    internal string Error()=>Selection()?.Error(_bodies,_graph)??"GraphContactSoundPair";
    private void Update()
    {
        var settings=Read();
        _preview.Text=settings is not null&&_target.SelectedItem is ContactSoundRecipeSettings.Body item&&item.Sound is { } sound&&item.Material is { } material
            ?EditorLocalization.Format("GraphContactSoundPreview",_first.SelectedItem?.ToString()??"",_second.SelectedItem?.ToString()??"",item,material.Name,sound.AssetPath,sound.Volume):"";
        Changed?.Invoke();
    }
}
