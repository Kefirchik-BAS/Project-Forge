using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

internal sealed record GroupEffectSource(Guid Id,string Name)
{
    public override string ToString()=>Name+" · "+Id.ToString("D");
}
internal sealed record GroupEffectRequest(Guid Source,bool Light,bool Particles);
internal sealed record GroupEffectValues(PointLight2D? Light,ParticleEmitterSettings? Particles)
{
    internal static GroupEffectValues Read(ForgeSceneEntity e)=>new(SceneLighting2D.Read(e),SceneParticleEmitter.Read(e));
}
internal sealed record GroupEffectRow(Guid Id,string Name,GroupEffectValues Before,GroupEffectValues After,string? Blocked,bool CopyLight,bool CopyParticles)
{
    internal bool Changed=>Blocked is null&&Before!=After;
}
internal sealed record GroupEffectReview(GroupEffectRequest Request,GroupEffectValues? Source,GroupEffectRow[] Rows,
    int Lights,int Emitters,string? Error)
{
    internal bool CanApply=>Error is null&&Source is not null&&Rows.Any(r=>r.Changed)&&Rows.All(r=>r.Blocked is null);
}

/// <summary>Copy typed authored effects only, preserving all other components, exact UUIDs and scene limits.</summary>
internal static class GroupEffectCopyPlan
{
    internal const int Limit=256;
    internal static bool HasEffect(ForgeSceneEntity e)=>e.Components.Any(c=>c.TypeId==SceneLighting2D.TypeId||c.TypeId==SceneParticleEmitter.TypeId);
    internal static string? Blocked(ForgeSceneEntity entity,IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden)=>
        locked.Contains(entity.Id)||hidden.Contains(entity.Id)?"GroupEffectProtected":
        entity.PrefabInstance is not null?"GroupEffectLinked":null;

    /// <summary>Review every target including disabled objects; quotas count the entire authored scene.</summary>
    internal static GroupEffectReview Review(ForgeSceneManifest scene,ForgeSceneEntity[] selected,GroupEffectRequest request,
        IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden)
    {
        int lights=scene.Entities.Count(e=>SceneLighting2D.Read(e).HasValue);
        int emitters=scene.Entities.Count(e=>SceneParticleEmitter.Read(e).HasValue);
        GroupEffectReview Fail(string error)=>new(request,null,[],lights,emitters,error);
        if(selected.Length is <2 or >Limit||selected.Select(e=>e.Id).Distinct().Count()!=selected.Length||
            selected.SingleOrDefault(e=>e.Id==request.Source) is not {} source||
            selected.Any(e=>!scene.Entities.Any(current=>ReferenceEquals(current,e))))return Fail("GroupEffectInvalid");
        if(Blocked(source,locked,hidden) is {} sourceError)return Fail(sourceError);
        var values=GroupEffectValues.Read(source);
        if(!request.Light&&!request.Particles||request.Light&&!values.Light.HasValue||request.Particles&&!values.Particles.HasValue)
            return Fail("GroupEffectChoose");
        var rows=selected.Where(e=>e.Id!=source.Id).Select(target=>
        {
            var before=GroupEffectValues.Read(target);
            var proposed=new GroupEffectValues(request.Light?values.Light:before.Light,request.Particles?values.Particles:before.Particles);
            string? blocked=Blocked(target,locked,hidden);
            return new GroupEffectRow(target.Id,target.Name,before,blocked is null?proposed:before,blocked,request.Light,request.Particles);
        }).ToArray();
        lights+=rows.Count(r=>r.Changed&&!r.Before.Light.HasValue&&r.After.Light.HasValue);
        emitters+=rows.Count(r=>r.Changed&&!r.Before.Particles.HasValue&&r.After.Particles.HasValue);
        string? error=lights>SceneLighting2D.Limit?"LightLimit":emitters>ParticleSimulation.EmitterLimit?"ParticleLimit":null;
        return new(request,values,rows,lights,emitters,error);
    }

    /// <summary>Keep an existing component in its original slot; missing components are appended by the regular typed writer.</summary>
    private static ForgeSceneEntity PreserveSlot(ForgeSceneEntity before,ForgeSceneEntity written,string type)
    {
        if(!before.Components.Any(c=>c.TypeId==type))return written;
        var replacement=written.Components.Single(c=>c.TypeId==type);
        return before with{Components=before.Components.Select(c=>c.TypeId==type?replacement:c).ToArray()};
    }

    /// <summary>Re-encode only changed settings using validated existing writers and validate the entire resulting scene.</summary>
    internal static ForgeSceneManifest Apply(ForgeSceneManifest scene,GroupEffectReview review)
    {
        if(!review.CanApply)return scene;
        var changed=review.Rows.Where(r=>r.Changed).ToDictionary(r=>r.Id);
        if(!scene.Entities.Any(e=>e.Id==review.Request.Source&&GroupEffectValues.Read(e)==review.Source)||
            changed.Keys.Any(id=>!scene.Entities.Any(e=>e.Id==id)))
            throw new InvalidDataException(EditorLocalization.Get("GroupEffectStale"));
        var result=scene.Entities.Select(entity=>
        {
            if(!changed.TryGetValue(entity.Id,out var row))return entity;
            if(entity.PrefabInstance is not null||GroupEffectValues.Read(entity)!=row.Before)
                throw new InvalidDataException(EditorLocalization.Get("GroupEffectStale"));
            var next=entity;
            if(row.Before.Light!=row.After.Light)
                next=PreserveSlot(next,SceneLighting2D.Write(next,row.After.Light),SceneLighting2D.TypeId);
            if(row.Before.Particles!=row.After.Particles)
                next=PreserveSlot(next,SceneParticleEmitter.Write(next,row.After.Particles),SceneParticleEmitter.TypeId);
            if(GroupEffectValues.Read(next)!=row.After)throw new InvalidDataException(EditorLocalization.Get("GroupEffectInvalid"));
            return next;
        }).ToArray();
        SceneLighting2D.Validate(result);SceneParticleEmitter.ValidateScene(result);ProjectService.ValidateLinkedPrefabScene(result);
        return scene with{Entities=result};
    }
}

internal sealed class GroupEffectCopyWindow:Window
{
    private readonly ForgeSceneManifest _scene;
    private readonly ForgeSceneEntity[] _selected;
    private readonly IReadOnlySet<Guid> _locked,_hidden;
    private readonly ComboBox _source=new(){Name="GroupEffectSource",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly CheckBox _light=new(){Name="GroupEffectLight",Content=T("GroupEffectLight")};
    private readonly CheckBox _particles=new(){Name="GroupEffectParticles",Content=T("GroupEffectParticles")};
    private readonly ListBox _rows=new(){Name="GroupEffectRows"};
    private readonly TextBlock _summary=new(){Name="GroupEffectSummary",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _status=new(){Name="GroupEffectStatus",TextWrapping=TextWrapping.Wrap};
    private readonly Button _apply=new(){Name="GroupEffectApply",Content=T("GroupEffectApply"),IsEnabled=false};
    private GroupEffectReview? _shown;
    private bool _changing,_sourceInitialized;
    private Guid? _sourceId;
    private static string T(string key)=>EditorLocalization.Get(key);
    internal GroupEffectCopyWindow(ForgeSceneManifest scene,ForgeSceneEntity[] selected,IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden)
    {
        _scene=scene;_selected=selected;_locked=locked;_hidden=hidden;
        Title=T("GroupEffectTitle");Width=800;Height=620;MinWidth=520;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        _source.ItemsSource=selected.Where(e=>GroupEffectCopyPlan.HasEffect(e)&&GroupEffectCopyPlan.Blocked(e,locked,hidden) is null)
            .Select(e=>new GroupEffectSource(e.Id,e.Name)).ToArray();
        var top=new StackPanel{Spacing=5,Children={
            new TextBlock{Text=T("GroupEffectHelp"),TextWrapping=TextWrapping.Wrap},_source,
            new WrapPanel{Children={_light,_particles}},_summary,_status}};
        _particles.Margin=new Thickness(12,0,0,0);
        Avalonia.Automation.AutomationProperties.SetName(_source,T("GroupEffectSource"));
        grid.Children.Add(top);
        _rows.ItemTemplate=new FuncDataTemplate<GroupEffectRow>((row,_)=>
        {
            var panel=new StackPanel{Spacing=3,Margin=new Thickness(3)};
            if(row is null)return panel;
            panel.Children.Add(new TextBlock{Text=row.Name+" · "+row.Id,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold});
            if(row.Blocked is {} blocked)panel.Children.Add(new TextBlock{Text=T(blocked),Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap});
            else
            {
                if(row.CopyLight)panel.Children.Add(new TextBlock{Text=DescribeChange(Light(row.Before.Light),Light(row.After.Light),
                    row.Before.Light.HasValue,row.Before.Light==row.After.Light),TextWrapping=TextWrapping.Wrap});
                if(row.CopyParticles)panel.Children.Add(new TextBlock{Text=DescribeChange(Particles(row.Before.Particles),Particles(row.After.Particles),
                    row.Before.Particles.HasValue,row.Before.Particles==row.After.Particles),TextWrapping=TextWrapping.Wrap});
            }
            return panel;
        });
        Grid.SetRow(_rows,1);grid.Children.Add(_rows);
        var cancel=new Button{Name="GroupEffectCancel",Content=T("Cancel"),IsCancel=true};
        cancel.Click+=(_,_)=>Close();
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,_apply}};
        Grid.SetRow(actions,2);grid.Children.Add(actions);Content=grid;
        _source.SelectionChanged+=(_,_)=>SetSource();
        _light.IsCheckedChanged+=(_,_)=>{if(!_changing)Refresh();};
        _particles.IsCheckedChanged+=(_,_)=>{if(!_changing)Refresh();};
        _apply.Click+=(_,_)=>Accept();
        _source.SelectedIndex=_source.ItemCount>0?0:-1;SetSource();
    }

    /// <summary>Defaults to copying only effects which actually exist on the new exact reference.</summary>
    private void SetSource()
    {
        Guid? id=(_source.SelectedItem as GroupEffectSource)?.Id;
        // A delayed duplicate SelectionChanged must retain the user's independently reviewed toggles.
        if(_sourceInitialized&&_sourceId==id){Refresh();return;}
        _sourceInitialized=true;_sourceId=id;
        var values=id is Guid sourceId?GroupEffectValues.Read(_selected.Single(e=>e.Id==sourceId)):null;
        _changing=true;
        try
        {
            _light.IsEnabled=values?.Light.HasValue==true;_light.IsChecked=_light.IsEnabled;
            _particles.IsEnabled=values?.Particles.HasValue==true;_particles.IsChecked=_particles.IsEnabled;
        }
        finally{_changing=false;}
        Refresh();
    }
    private GroupEffectRequest? Request()=>_source.SelectedItem is GroupEffectSource source?
        new(source.Id,_light.IsChecked==true,_particles.IsChecked==true):null;

    /// <summary>Display full authored values, including retained endpoints, exact cone angle and shape.</summary>
    private static string Light(PointLight2D? value)=>value is {} light?
        EditorLocalization.Format("GroupEffectLightValues",light.Radius,light.Intensity,light.Rgb.ToString("X6"),light.Tint,light.ConeDegrees):
        T("GroupEffectNoLight");
    private static string Particles(ParticleEmitterSettings? value)=>value is {} e?
        EditorLocalization.Format("GroupEffectParticleValues",e.Rate,e.LifetimeTicks,e.Speed,e.Direction,e.Spread,e.Gravity,
            e.Size,e.EndSize==0?T("ParticleKeepStart"):e.EndSize.ToString(),e.Rgb.ToString("X6"),
            e.EndRgb==-1?T("ParticleKeepStart"):"#"+e.EndRgb.ToString("X6"),
            T(e.Shape==ParticleShape.Circle?"ParticleCircle":e.Shape==ParticleShape.Diamond?"ParticleDiamond":"ParticleSquare")):
        T("GroupEffectNoParticles");
    private static string DescribeChange(string before,string after,bool existed,bool equal)=>
        T(equal?"GroupEffectUnchanged":existed?"GroupEffectReplace":"GroupEffectAdd")+": "+(equal?after:before+" → "+after);

    /// <summary>One fully reviewed proposal; a single incompatible recipient or exceeded budget disables the entire write.</summary>
    private void Refresh()
    {
        _shown=Request() is {} request?GroupEffectCopyPlan.Review(_scene,_selected,request,_locked,_hidden):null;
        _rows.ItemsSource=_shown?.Rows??[];
        _summary.Text=_shown is {Source:{} source} shown ?
            string.Join("\n",new[]{shown.Request.Light?Light(source.Light):null,shown.Request.Particles?Particles(source.Particles):null}.OfType<string>()):"";
        if(_shown is {} current)
        {
            string budget=EditorLocalization.Format("GroupEffectBudget",current.Rows.Count(r=>r.Changed),current.Lights,
                SceneLighting2D.Limit,current.Emitters,ParticleSimulation.EmitterLimit);
            string? error=current.Error??(current.Rows.Any(r=>r.Blocked is not null)?"GroupEffectBlocked":null);
            _status.Text=error is null?budget:T(error)+"\n"+budget;
        }
        else _status.Text=T("GroupEffectChoose");
        _status.Foreground=_shown?.CanApply==true?Brushes.White:Brushes.Gold;
        _apply.IsEnabled=_shown?.CanApply==true;
    }
    /// <summary>Recheck the raw source/toggles and exact reviewed rows; delayed UI events never authorize another operation.</summary>
    private void Accept()
    {
        if(Request() is not {} request||_shown is not {CanApply:true} shown||shown.Request!=request){Refresh();return;}
        var current=GroupEffectCopyPlan.Review(_scene,_selected,request,_locked,_hidden);
        if(current.CanApply&&current.Source==shown.Source&&current.Rows.SequenceEqual(shown.Rows)&&
            current.Lights==shown.Lights&&current.Emitters==shown.Emitters)Close(current);
        else Refresh();
    }
}
