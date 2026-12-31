using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.Gameplay;
using ProjectForge.VisualLogic;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Explicit per-component policy: never remove existing data implicitly.</summary>
internal enum GroupEffectMode { Keep, AddMissing, ExistingOnly, All, Remove }

/// <summary>One saved graph snapshot. Any explicitly addressed object is conservatively protected from effect deletion.</summary>
internal sealed record GroupEffectRemovalGuard(bool Known,string? Digest,IReadOnlySet<Guid> References)
{
    internal static GroupEffectRemovalGuard Unknown=>new(false,null,new HashSet<Guid>());
    internal static GroupEffectRemovalGuard From(SceneGraphSource? source)
    {
        if(source is null)return new(true,null,new HashSet<Guid>());
        var references=source.Document.Nodes.SelectMany(node=>new[]{
            SceneGraphDraft.ReadId(node,"entity_id"),SceneGraphDraft.ReadId(node,"other_entity_id")}).OfType<Guid>().ToHashSet();
        references.UnionWith(SceneGraphDraft.ObjectRuleOwners(source.Document).Values);
        return new(true,source.Digest,references);
    }
    internal string? Blocked(ForgeSceneEntity entity)=>!Known?"GroupEffectRemoveGraphUnavailable":
        References.Contains(entity.Id)||SceneCSharpBehaviour.Read(entity) is not null?"GroupEffectRemoveReferenced":null;
}

internal sealed record GroupEffectEditRequest(GroupEffectMode LightMode,PointLight2D Light,
    GroupEffectMode ParticleMode,ParticleEmitterSettings Particles,GroupEffectMode ShadowMode,ShadowBox2D Shadow,bool ShadowFromCollider);
internal sealed record GroupEffectEditRow(Guid Id,string Name,string[] Changes,string? Blocked);
internal sealed record GroupEffectEditReview(GroupEffectEditRow[] Rows,ForgeSceneManifest Scene,string? Error,int Lights,int Particles,int Shadows)
{
    internal bool RemovesEffects {get;init;}
    internal bool CanApply=>Error is null&&Rows.All(r=>r.Blocked is null)&&Rows.Any(r=>r.Changes.Length>0);
}

/// <summary>Build a private, typed scene plan with exact targets, protected-object checks and whole-scene budgets.</summary>
internal static class GroupEffectEditPlan
{
    private static bool Applies(GroupEffectMode mode,bool present)=>mode switch
    {
        GroupEffectMode.AddMissing=>!present,
        GroupEffectMode.ExistingOnly=>present,
        GroupEffectMode.All=>true,
        _=>false
    };

    /// <summary>Keep existing slots and all unrelated component instances and identifiers.</summary>
    private static ForgeSceneEntity PreserveSlot(ForgeSceneEntity before,ForgeSceneEntity written,string type)
    {
        if(!before.Components.Any(c=>c.TypeId==type))return written;
        var replacement=written.Components.Single(c=>c.TypeId==type);
        return before with{Components=before.Components.Select(c=>c.TypeId==type?replacement:c).ToArray()};
    }

    /// <summary>Review effect changes without modifying the supplied scene. Any incompatible row prevents the entire operation.</summary>
    internal static GroupEffectEditReview Review(ForgeSceneManifest scene,ForgeSceneEntity[] selected,
        GroupEffectEditRequest request,IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden,GroupEffectRemovalGuard? removalGuard=null)
    {
        var sceneById=scene.Entities.ToDictionary(e=>e.Id);
        if(selected.Length is <2 or >GroupEffectCopyPlan.Limit||
            selected.Select(e=>e.Id).Distinct().Count()!=selected.Length||
            selected.Any(e=>!sceneById.TryGetValue(e.Id,out var current)||!ReferenceEquals(current,e))||
            !Enum.IsDefined(request.LightMode)||!Enum.IsDefined(request.ParticleMode)||!Enum.IsDefined(request.ShadowMode)||
            !request.Light.IsValid||!request.Particles.IsValid||
            (request.ShadowMode is not (GroupEffectMode.Keep or GroupEffectMode.Remove)&&!request.ShadowFromCollider&&!request.Shadow.IsValid))
            return new([],scene,"GroupEffectInvalid",0,0,0);
        var rows=new List<GroupEffectEditRow>();
        var replacements=new Dictionary<Guid,ForgeSceneEntity>();
        bool removes=false;
        foreach(var entity in selected)
        {
            string? blocked=GroupEffectCopyPlan.Blocked(entity,locked,hidden);
            var changes=new List<string>();
            var next=entity;
            if(blocked is null)
            {
                var oldLight=SceneLighting2D.Read(entity);
                var oldParticles=SceneParticleEmitter.Read(entity);
                var oldShadow=SceneShadow2D.Read(entity);
                bool removeLight=request.LightMode==GroupEffectMode.Remove&&oldLight.HasValue;
                bool removeParticles=request.ParticleMode==GroupEffectMode.Remove&&oldParticles.HasValue;
                bool removeShadow=request.ShadowMode==GroupEffectMode.Remove&&oldShadow.HasValue;
                if(removeLight||removeParticles||removeShadow)blocked=(removalGuard??GroupEffectRemovalGuard.Unknown).Blocked(entity);
                if(blocked is null&&removeLight){next=SceneLighting2D.Write(next,null);changes.Add("GroupEffectRemoveLight");removes=true;}
                if(blocked is null&&removeParticles){next=SceneParticleEmitter.Write(next,null);changes.Add("GroupEffectRemoveParticles");removes=true;}
                if(blocked is null&&removeShadow){next=SceneShadow2D.Write(next,null);changes.Add("GroupEffectRemoveShadow");removes=true;}
                if(blocked is null&&Applies(request.LightMode,oldLight.HasValue)&&oldLight!=request.Light)
                {
                    next=PreserveSlot(next,SceneLighting2D.Write(next,request.Light),SceneLighting2D.TypeId);
                    changes.Add("GroupEffectLight");
                }
                if(blocked is null&&Applies(request.ParticleMode,oldParticles.HasValue)&&oldParticles!=request.Particles)
                {
                    next=PreserveSlot(next,SceneParticleEmitter.Write(next,request.Particles),SceneParticleEmitter.TypeId);
                    changes.Add("GroupEffectParticles");
                }
                if(blocked is null&&Applies(request.ShadowMode,oldShadow.HasValue))
                {
                    var shadow=request.Shadow;
                    if(request.ShadowFromCollider)
                    {
                        if(SceneBox2D.Read(entity) is {} box)
                            shadow=new((int)Math.Round(box.Width),(int)Math.Round(box.Height),
                                (int)Math.Round(box.OffsetX),(int)Math.Round(box.OffsetY));
                        else blocked="GroupEffectEditNoCollider";
                    }
                    if(blocked is null&&!shadow.IsValid)blocked="ShadowInvalid";
                    if(blocked is null&&oldShadow!=shadow)
                    {
                        next=PreserveSlot(next,SceneShadow2D.Write(next,shadow),SceneShadow2D.TypeId);
                        changes.Add("GroupEffectEditShadow");
                    }
                }
            }
            if(blocked is null&&changes.Count>0)replacements.Add(entity.Id,next);
            rows.Add(new(entity.Id,entity.Name,blocked is null?changes.ToArray():[],blocked));
        }
        var all=scene.Entities.Select(e=>replacements.TryGetValue(e.Id,out var next)?next:e).ToArray();
        int lights=all.Count(e=>SceneLighting2D.Read(e).HasValue);
        int particles=all.Count(e=>SceneParticleEmitter.Read(e).HasValue);
        int shadows=all.Count(e=>SceneShadow2D.Read(e).HasValue);
        string? error=lights>SceneLighting2D.Limit?"LightLimit":particles>ParticleSimulation.EmitterLimit?"ParticleLimit":
            shadows>SceneShadow2D.Limit?"ShadowLimit":null;
        if(error is null&&rows.All(r=>r.Blocked is null)&&replacements.Count>0)
        {
            SceneLighting2D.Validate(all);SceneParticleEmitter.ValidateScene(all);SceneShadow2D.Validate(all);
            ProjectService.ValidateLinkedPrefabScene(all);
            return new(rows.ToArray(),scene with{Entities=all},null,lights,particles,shadows){RemovesEffects=removes};
        }
        return new(rows.ToArray(),scene,error,lights,particles,shadows);
    }
}

/// <summary>Batch-create or tune independent lighting, shadow and particle components, with a live list of affected UUIDs.</summary>
internal sealed class GroupEffectEditWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal GroupEffectEditWindow(ForgeSceneManifest scene,ForgeSceneEntity[] selected,IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden,GroupEffectRemovalGuard? removalGuard=null)
    {
        Title=T("GroupEffectEditTitle");Width=920;Height=650;MinWidth=720;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var choices=new[]{T("GroupEffectEditKeep"),T("GroupEffectEditMissing"),T("GroupEffectEditExisting"),T("GroupEffectEditAll"),T("GroupEffectEditRemove")};
        ComboBox Mode(string name)=>new(){Name=name,ItemsSource=choices,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var lightMode=Mode("GroupEffectEditLightMode");var particleMode=Mode("GroupEffectEditParticleMode");var shadowMode=Mode("GroupEffectEditShadowMode");
        PointLight2D light=PointLight2D.Default;ParticleEmitterSettings particles=ParticleEmitterSettings.Default;
        var lightDetails=new TextBlock{TextWrapping=TextWrapping.Wrap};var particleDetails=new TextBlock{TextWrapping=TextWrapping.Wrap};
        var lightPick=new Button{Content=T("LightPresetTitle")};var particlePick=new Button{Content=T("ParticleEdit")};
        var collider=new CheckBox{Content=T("GroupEffectEditCollider")};
        var shadowFields=new[]{
            new TextBox{Text="64",MaxLength=5},new TextBox{Text="64",MaxLength=5},
            new TextBox{Text="0",MaxLength=5},new TextBox{Text="0",MaxLength=5}};
        var shadowLabels=new[]{"ShadowWidthLabel","ShadowHeightLabel","ShadowOffsetXLabel","ShadowOffsetYLabel"};
        var shadowForm=new Grid{ColumnDefinitions=new("*,100"),ColumnSpacing=6,RowSpacing=4};
        for(int i=0;i<shadowFields.Length;i++)
        {
            shadowForm.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label=new TextBlock{Text=T(shadowLabels[i]),TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
            Avalonia.Automation.AutomationProperties.SetName(shadowFields[i],label.Text);
            Grid.SetRow(label,i);shadowForm.Children.Add(label);
            Grid.SetRow(shadowFields[i],i);Grid.SetColumn(shadowFields[i],1);shadowForm.Children.Add(shadowFields[i]);
        }
        var options=new StackPanel{Spacing=8,Children={
            StudioDialog.Section(T("GroupEffectLight"),new StackPanel{Spacing=5,Children={lightMode,lightPick,lightDetails}}),
            StudioDialog.Section(T("GroupEffectParticles"),new StackPanel{Spacing=5,Children={particleMode,particlePick,particleDetails}}),
            StudioDialog.Section(T("GroupEffectEditShadow"),new StackPanel{Spacing=5,Children={shadowMode,collider,shadowForm}})}};
        var rows=new ListBox{Name="GroupEffectEditRows"};
        var search=new TextBox{Name="GroupEffectEditSearch",PlaceholderText=T("ArchiveSearchHint"),MaxLength=180};
        var filter=new ComboBox{Name="GroupEffectEditFilter",ItemsSource=new[]{T("GroupEffectEditFilterAll"),T("GroupEffectEditFilterChanged"),T("GroupEffectEditFilterBlocked"),T("GroupEffectEditFilterUnchanged")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var shown=new TextBlock{Name="GroupEffectEditShown",FontSize=11,Opacity=.8};
        rows.ItemTemplate=new FuncDataTemplate<GroupEffectEditRow>((row,_)=>
        {
            if(row is null)return null;
            var details=new TextBlock{Text=row.Blocked is {} error?T(error):row.Changes.Length==0?T("GroupEffectEditKeep"):string.Join(" · ",row.Changes.Select(T)),TextWrapping=TextWrapping.Wrap};
            if(row.Blocked is not null)details.Foreground=Brushes.Gold;
            return new StackPanel{Spacing=3,Margin=new Thickness(3),Children={
                new TextBlock{Text=row.Name+" · "+row.Id,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold},details}};
        });
        var summary=new TextBlock{TextWrapping=TextWrapping.Wrap};var errorText=new TextBlock{TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var apply=new Button{Name="GroupEffectEditApply",Content=T("GroupEffectApply"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Content=T("Cancel"),IsCancel=true};GroupEffectEditReview? current=null;
        void FilterRows()
        {
            var all=current?.Rows??[];
            string query=search.Text?.Trim()??"";
            Guid? old=(rows.SelectedItem as GroupEffectEditRow)?.Id;
            var visible=all.Where(row=>(row.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||row.Id.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase))&&
                (filter.SelectedIndex switch{1=>row.Changes.Length>0,2=>row.Blocked is not null,3=>row.Blocked is null&&row.Changes.Length==0,_=>true})).ToArray();
            rows.ItemsSource=visible;rows.SelectedItem=visible.FirstOrDefault(row=>row.Id==old);
            shown.Text=EditorLocalization.Format("GroupEffectEditShown",visible.Length,all.Length);
        }

        // Recompute the complete plan on every draft change; nothing writes until the reviewed choice is accepted.
        void Review()
        {
            lightDetails.Text=EditorLocalization.Format("GroupEffectLightValues",light.Radius,light.Intensity,light.Rgb.ToString("X6"),light.Tint,light.ConeDegrees);
            particleDetails.Text=EditorLocalization.Format("ParticleSummary",particles.Rate,particles.LifetimeTicks,particles.Size,particles.FinalSize);
            lightPick.IsEnabled=lightMode.SelectedIndex is >=1 and <=3;particlePick.IsEnabled=particleMode.SelectedIndex is >=1 and <=3;
            collider.IsEnabled=shadowMode.SelectedIndex is >=1 and <=3;shadowForm.IsEnabled=collider.IsEnabled&&collider.IsChecked!=true;
            current=null;apply.IsEnabled=false;apply.Content=T("GroupEffectApply");errorText.Text="";summary.Text="";rows.ItemsSource=Array.Empty<GroupEffectEditRow>();shown.Text="";
            int[] values=new int[4];
            if(shadowMode.SelectedIndex is >=1 and <=3&&collider.IsChecked!=true)
            {
                for(int i=0;i<4;i++)if(!int.TryParse(shadowFields[i].Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out values[i]))
                {errorText.Text=T("ShadowInvalid");return;}
            }
            else values=[64,64,0,0];
            var shadow=new ShadowBox2D(values[0],values[1],values[2],values[3]);
            if(!shadow.IsValid){errorText.Text=T("ShadowInvalid");return;}
            try
            {
                current=GroupEffectEditPlan.Review(scene,selected,new((GroupEffectMode)lightMode.SelectedIndex,light,
                    (GroupEffectMode)particleMode.SelectedIndex,particles,(GroupEffectMode)shadowMode.SelectedIndex,shadow,collider.IsChecked==true),locked,hidden,removalGuard);
                FilterRows();
                summary.Text=EditorLocalization.Format("GroupEffectEditSummary",current.Rows.Count(r=>r.Changes.Length>0),selected.Length,
                    current.Lights,SceneLighting2D.Limit,current.Particles,ParticleSimulation.EmitterLimit,current.Shadows,SceneShadow2D.Limit);
                errorText.Text=current.Error is {} error?T(error):current.Rows.Any(r=>r.Blocked is not null)?T("GroupEffectEditBlocked"):"";
                apply.IsEnabled=current.CanApply;
                if(current.RemovesEffects)apply.Content=T("GroupEffectRemoveApply");
            }
            catch(InvalidDataException ex){errorText.Text=ex.Message;}
        }
        lightPick.Click+=async(_,_)=>
        {
            if(await new PointLightPresetWindow(SceneLighting2D.Ambient(scene),0).ShowDialog<PointLight2D?>(this) is {} choice){light=choice;Review();}
        };
        particlePick.Click+=async(_,_)=>
        {
            if(await new ParticleEmitterWindow(particles).ShowDialog<ParticleEmitterSettings?>(this) is {} choice){particles=choice;Review();}
        };
        foreach(var mode in new[]{lightMode,particleMode,shadowMode})mode.SelectionChanged+=(_,_)=>Review();
        foreach(var field in shadowFields)field.TextChanged+=(_,_)=>Review();
        collider.IsCheckedChanged+=(_,_)=>Review();
        search.TextChanged+=(_,_)=>FilterRows();filter.SelectionChanged+=(_,_)=>FilterRows();
        cancel.Click+=(_,_)=>Close(null);
        apply.Click+=(_,_)=>{if(current is {CanApply:true} approved)Close(approved);};
        var layout=new Grid{Margin=new Thickness(12),ColumnDefinitions=new("350,6,*"),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8,ColumnSpacing=6};
        layout.ColumnDefinitions[0].MinWidth=280;layout.ColumnDefinitions[2].MinWidth=280;
        var help=new TextBlock{Text=T("GroupEffectEditHelp")+"\n"+T("GroupEffectRemoveHelp"),TextWrapping=TextWrapping.Wrap};Grid.SetColumnSpan(help,3);layout.Children.Add(help);
        var scroll=new ScrollViewer{Content=options,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};Grid.SetRow(scroll,1);layout.Children.Add(scroll);
        StudioDialog.Divider(layout,1,1,"GroupEffectEditDivider");
        var right=new Grid{RowDefinitions=new("Auto,Auto,Auto,Auto,*,Auto"),RowSpacing=5,Children={summary}};
        Grid.SetRow(errorText,1);right.Children.Add(errorText);Grid.SetRow(search,2);right.Children.Add(search);
        Grid.SetRow(filter,3);right.Children.Add(filter);Grid.SetRow(rows,4);right.Children.Add(rows);
        Grid.SetRow(shown,5);right.Children.Add(shown);Grid.SetRow(right,1);Grid.SetColumn(right,2);layout.Children.Add(right);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetRow(actions,2);Grid.SetColumnSpan(actions,3);layout.Children.Add(actions);
        Content=layout;Review();
    }
}
