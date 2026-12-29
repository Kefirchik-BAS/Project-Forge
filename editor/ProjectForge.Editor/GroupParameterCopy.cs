using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using System.Collections.Frozen;
using System.Globalization;

namespace ProjectForge.Editor;

internal sealed record GroupParameterSource(Guid Id,string Name,string ClassName)
{
    public override string ToString()=>Name+" · "+ClassName+" · "+Id.ToString("D");
}
internal sealed record GroupParameterRequest(Guid Source,string[] Keys);
internal sealed record GroupParameterRow(Guid Id,string Name,string ClassName,string Before,string After,string Delta,
    bool Bridge,string? Blocked,bool Changed);
internal sealed record GroupParameterReview(GroupParameterRequest Request,string SourceClass,string SourceValues,
    GroupParameterRow[] Rows,string? Error)
{
    internal bool CanApply=>Error is null&&Rows.Any(r=>r.Changed)&&Rows.All(r=>r.Blocked is null);
}

/// <summary>Copy only selected already-authored Int32 values to existing instances of the exact same class, never bind or execute code.</summary>
internal static class GroupParameterCopyPlan
{
    internal static bool HasParameterPayload(ForgeSceneEntity e)=>e.Components.Any(c=>c.TypeId==SceneCSharpBehaviour.TypeId&&c.Data.ContainsKey("parameters"));
    internal static string? Blocked(ForgeSceneManifest scene,ForgeSceneEntity entity,SceneCSharpBehaviour? binding,
        IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden)=>
        locked.Contains(entity.Id)||hidden.Contains(entity.Id)?"GroupParameterProtected":
        entity.PrefabInstance is not null?"GroupParameterLinked":
        binding is null?"GroupParameterMissing":
        !SceneCSharpBehaviour.Eligible(scene,entity)?"GroupParameterIneligible":null;

    /// <summary>Merge marked source values only; unmarked target defaults/parameters and GraphBridge stay intact.</summary>
    private static SceneCSharpBehaviour? Merge(SceneCSharpBehaviour target,SceneCSharpBehaviour source,string[] keys)
    {
        if(target.ClassName!=source.ClassName||source.Parameters is not {} values||keys.Any(k=>!values.ContainsKey(k)))return null;
        var merged=target.Parameters?.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal)??new Dictionary<string,int>(StringComparer.Ordinal);
        foreach(string key in keys)merged[key]=values[key];
        if(merged.Count>SceneCSharpBehaviour.MaximumParameters)return null;
        return target with{Parameters=merged.ToFrozenDictionary(StringComparer.Ordinal)};
    }

    /// <summary>Review the exact complete group; different classes, inaccessible/ineligible recipients and overflow block all targets.</summary>
    internal static GroupParameterReview Review(ForgeSceneManifest scene,ForgeSceneEntity[] selected,GroupParameterRequest request,
        IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden)
    {
        GroupParameterReview Fail(string error)=>new(request,"","",[],error);
        if(selected.Length is <2 or >SceneCSharpBehaviour.MaximumBindings||
            selected.Select(e=>e.Id).Distinct().Count()!=selected.Length||
            selected.SingleOrDefault(e=>e.Id==request.Source) is not {} source||
            selected.Any(e=>!scene.Entities.Any(current=>ReferenceEquals(current,e))))return Fail("GroupParameterInvalid");
        var binding=SceneCSharpBehaviour.Read(source);
        if(Blocked(scene,source,binding,locked,hidden) is {} sourceError)return Fail(sourceError);
        if(binding is not {} authored||authored.Parameters is not {} values||request.Keys.Length==0||
            request.Keys.Length!=request.Keys.Distinct(StringComparer.Ordinal).Count()||
            request.Keys.Any(k=>!values.ContainsKey(k)))return Fail("GroupParameterChoose");
        var rows=selected.Where(e=>e.Id!=source.Id).Select(target=>
        {
            var before=SceneCSharpBehaviour.Read(target);
            string? blocked=Blocked(scene,target,before,locked,hidden);
            if(blocked is null&&before!.Value.ClassName!=authored.ClassName)blocked="GroupParameterClass";
            SceneCSharpBehaviour? after=blocked is null?Merge(before!.Value,authored,request.Keys):null;
            if(blocked is null&&after is null)blocked="GroupParameterLimit";
            string Previous(string key)=>before is {} prior&&prior.Parameters is {} oldValues&&
                oldValues.TryGetValue(key,out int oldValue)?oldValue.ToString(CultureInfo.InvariantCulture):EditorLocalization.Get("GroupParameterUnset");
            string delta=after is null?"":string.Join("\n",request.Keys.Select(key=>
                key+": "+Previous(key)+" → "+values[key].ToString(CultureInfo.InvariantCulture)));
            return new GroupParameterRow(target.Id,target.Name,before?.ClassName??"—",before?.ParameterSummary??"",
                after?.ParameterSummary??"",delta,before?.GraphBridge==true,blocked,
                blocked is null&&!SceneCSharpBehaviour.Equivalent(before,after));
        }).ToArray();
        return new(request,authored.ClassName,authored.ParameterSummary,rows,null);
    }

    /// <summary>Commit only the changed parameter payload in its original component slot and verify the typed roundtrip.</summary>
    internal static ForgeSceneManifest Apply(ForgeSceneManifest scene,GroupParameterReview review)
    {
        if(!review.CanApply)return scene;
        var source=scene.Entities.Single(e=>e.Id==review.Request.Source);
        var original=SceneCSharpBehaviour.Read(source)??throw Stale();
        if(original.ClassName!=review.SourceClass||original.ParameterSummary!=review.SourceValues)throw Stale();
        var changed=review.Rows.Where(r=>r.Changed).ToDictionary(r=>r.Id);
        if(changed.Keys.Any(id=>!scene.Entities.Any(e=>e.Id==id)))throw Stale();
        var result=scene.Entities.Select(entity=>
        {
            if(!changed.TryGetValue(entity.Id,out var row))return entity;
            var before=SceneCSharpBehaviour.Read(entity)??throw Stale();
            if(entity.PrefabInstance is not null||!SceneCSharpBehaviour.Eligible(scene,entity)||
                before.ClassName!=row.ClassName||before.ParameterSummary!=row.Before||before.GraphBridge!=row.Bridge)throw Stale();
            var after=Merge(before,original,review.Request.Keys)??throw Stale();
            if(after.ParameterSummary!=row.After||after.ClassName!=before.ClassName||after.GraphBridge!=before.GraphBridge)throw Stale();
            var written=SceneCSharpBehaviour.Write(entity,after);
            var component=written.Components.Single(c=>c.TypeId==SceneCSharpBehaviour.TypeId);
            var next=entity with{Components=entity.Components.Select(c=>c.TypeId==SceneCSharpBehaviour.TypeId?component:c).ToArray()};
            if(!SceneCSharpBehaviour.Equivalent(SceneCSharpBehaviour.Read(next),after))throw Stale();
            return next;
        }).ToArray();
        ProjectService.ValidateLinkedPrefabScene(result);
        return scene with{Entities=result};
    }
    private static InvalidDataException Stale()=>new(EditorLocalization.Get("GroupParameterStale"));
}

internal sealed class GroupParameterCopyWindow:Window
{
    private readonly ForgeSceneManifest _scene;
    private readonly ForgeSceneEntity[] _selected;
    private readonly IReadOnlySet<Guid> _locked,_hidden;
    private readonly ComboBox _source=new(){Name="GroupParameterSource",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly WrapPanel _keys=new(){Name="GroupParameterKeys"};
    private readonly ListBox _rows=new(){Name="GroupParameterRows"};
    private readonly TextBlock _status=new(){Name="GroupParameterStatus",TextWrapping=TextWrapping.Wrap};
    private readonly Button _apply=new(){Name="GroupParameterApply",Content=T("GroupParameterApply"),IsEnabled=false};
    private readonly List<(string Key,CheckBox Box)> _choices=[];
    private Guid? _sourceId;
    private bool _initialized,_changing;
    private GroupParameterReview? _shown;
    private static string T(string key)=>EditorLocalization.Get(key);
    internal GroupParameterCopyWindow(ForgeSceneManifest scene,ForgeSceneEntity[] selected,IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden)
    {
        _scene=scene;_selected=selected;_locked=locked;_hidden=hidden;
        Title=T("GroupParameterTitle");Width=780;Height=585;MinWidth=480;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        _source.ItemsSource=selected.Select(e=>(Entity:e,Binding:SceneCSharpBehaviour.Read(e)))
            .Where(item=>item.Binding?.Parameters is {Count:>0}&&GroupParameterCopyPlan.Blocked(scene,item.Entity,item.Binding,locked,hidden) is null)
            .Select(item=>new GroupParameterSource(item.Entity.Id,item.Entity.Name,item.Binding!.Value.ClassName)).ToArray();
        Avalonia.Automation.AutomationProperties.SetName(_source,T("GroupParameterSource"));
        var all=new Button{Name="GroupParameterAll",Content=T("GroupParameterAll")};
        var none=new Button{Name="GroupParameterNone",Content=T("GroupParameterNone")};
        var controls=new WrapPanel{Children={all,none}};none.Margin=new Thickness(6,0,0,0);
        var keyScroll=new ScrollViewer{Content=_keys,MaxHeight=128,
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        var top=new StackPanel{Spacing=5,Children={new TextBlock{Text=T("GroupParameterHelp"),TextWrapping=TextWrapping.Wrap},
            _source,controls,keyScroll,_status}};
        grid.Children.Add(top);
        _rows.ItemTemplate=new FuncDataTemplate<GroupParameterRow>((row,_)=>
        {
            var panel=new StackPanel{Spacing=2,Margin=new Thickness(3)};
            if(row is null)return panel;
            panel.Children.Add(new TextBlock{Text=row.Name+" · "+row.Id,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold});
            panel.Children.Add(new TextBlock{Text=row.ClassName+(row.Bridge?" · "+T("GroupParameterBridge"):""),TextWrapping=TextWrapping.Wrap});
            panel.Children.Add(new TextBlock{Text=row.Blocked is {} blocked?T(blocked):
                (row.Changed?row.Delta:T("GroupParameterUnchanged")+"\n"+row.Delta),TextWrapping=TextWrapping.Wrap,
                Foreground=row.Blocked is not null?Brushes.Gold:Brushes.White});
            return panel;
        });
        Grid.SetRow(_rows,1);grid.Children.Add(_rows);
        var cancel=new Button{Name="GroupParameterCancel",Content=T("Cancel"),IsCancel=true};cancel.Click+=(_,_)=>Close();
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,_apply}};
        Grid.SetRow(actions,2);grid.Children.Add(actions);Content=grid;
        _source.SelectionChanged+=(_,_)=>RefreshSource();
        all.Click+=(_,_)=>MarkAll(true);none.Click+=(_,_)=>MarkAll(false);
        _apply.Click+=(_,_)=>Accept();
        _source.SelectedIndex=_source.ItemCount>0?0:-1;RefreshSource();
    }
    /// <summary>Source changes deliberately reset all marks; duplicate delayed selection events do not.</summary>
    private void RefreshSource()
    {
        Guid? id=(_source.SelectedItem as GroupParameterSource)?.Id;
        if(_initialized&&_sourceId==id){Refresh();return;}
        _initialized=true;_sourceId=id;_changing=true;
        ToolTip.SetTip(_source,_source.SelectedItem?.ToString());
        try
        {
            _keys.Children.Clear();_choices.Clear();
            if(id is Guid source&&SceneCSharpBehaviour.Read(_selected.Single(e=>e.Id==source))?.Parameters is {} parameters)
                foreach(var pair in parameters.OrderBy(p=>p.Key,StringComparer.Ordinal))
                {
                    var box=new CheckBox{Name="GroupParameterKey"+_choices.Count,Tag=pair.Key,
                        Content=new TextBlock{Text=pair.Key+" = "+pair.Value.ToString(CultureInfo.InvariantCulture),TextWrapping=TextWrapping.Wrap},
                        MaxWidth=430,Margin=new Thickness(0,0,10,3)};
                    Avalonia.Automation.AutomationProperties.SetName(box,pair.Key);
                    box.IsCheckedChanged+=(_,_)=>{if(!_changing)Refresh();};
                    _choices.Add((pair.Key,box));_keys.Children.Add(box);
                }
        }
        finally{_changing=false;}
        Refresh();
    }
    private void MarkAll(bool value)
    {
        _changing=true;try{foreach(var choice in _choices)choice.Box.IsChecked=value;}finally{_changing=false;}
        Refresh();
    }
    private GroupParameterRequest? Request()=>_source.SelectedItem is GroupParameterSource source&&_sourceId==source.Id?
        new(source.Id,_choices.Where(c=>c.Box.IsChecked==true).Select(c=>c.Key).ToArray()):null;
    private static bool SameRequest(GroupParameterRequest a,GroupParameterRequest b)=>a.Source==b.Source&&a.Keys.SequenceEqual(b.Keys);
    /// <summary>Preview the current exact marked values and all recipients; no partial apply.</summary>
    private void Refresh()
    {
        _shown=Request() is {} request?GroupParameterCopyPlan.Review(_scene,_selected,request,_locked,_hidden):null;
        _rows.ItemsSource=_shown?.Rows??[];
        _status.Text=_shown is null?T("GroupParameterChoose"):_shown.Error is {} error?T(error):
            _shown.Rows.Any(r=>r.Blocked is not null)?T("GroupParameterBlocked"):
            EditorLocalization.Format("GroupParameterCount",_shown.Request.Keys.Length,_shown.Rows.Count(r=>r.Changed));
        _status.Foreground=_shown?.CanApply==true?Brushes.White:Brushes.Gold;
        _apply.IsEnabled=_shown?.CanApply==true;
    }
    /// <summary>Re-read source and all checkboxes before accepting; no delayed event can authorize different values.</summary>
    private void Accept()
    {
        if(Request() is not {} request||_shown is not {CanApply:true} shown||!SameRequest(shown.Request,request))
        {Refresh();return;}
        var current=GroupParameterCopyPlan.Review(_scene,_selected,request,_locked,_hidden);
        if(current.CanApply&&current.SourceClass==shown.SourceClass&&current.SourceValues==shown.SourceValues&&
            current.Rows.SequenceEqual(shown.Rows))Close(current);
        else Refresh();
    }
}
