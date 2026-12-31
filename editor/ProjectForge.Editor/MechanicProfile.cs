using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Genre suggestions and explicit choices are independent of runtime components.</summary>
internal sealed record MechanicProfile(string[] Genres, string[] Include, string[] Exclude)
{
    internal static readonly Dictionary<string,string[]> Packs = new()
    {
        ["TopDown"]=["TopDownPlayer","FollowCamera","Patrol","Chase","Damage","Heal","SolidCollider","ConeLight","Loot"],
        ["Platform"]=["PlatformPlayer","FollowCamera","OneWayPlatform","MovingPlatformX","MovingPlatformY","Checkpoint","Finish","Pickup","Damage"],
        ["Role"]=["Player","Loot","Level","QuestTurnIn","Interact","BranchConversation","StagedConversation","RepeatableExchange","LockedPortal"],
        ["Survival"]=["TopDownPlayer","Damage","Heal","PersistentPickup","TwoResourceCrafting","StorageTransfer","Chase","Fire","PointLight"],
        ["Puzzle"]=["Interact","SharedSwitch","ProgressZone","TimedActivation","CompositeGate","ObjectiveGate","TriggerBounds","Finish"],
        ["Adventure"]=["Player","Interact","Portal","ChoicePortal","BranchConversation","StagedConversation","Checkpoint","PersistentPickup"],
        ["Physics2D"]=["DynamicBody","SolidCollider","DistanceJoint","SpringJoint","Rotate","Move","TriggerBounds","Finish"],
        ["Tile"]=["TileRoute","TilePatrol","TopDownPlayer","FollowCamera","SolidCollider","Portal","Pickup","Interact"]
    };

    // Independent ready scripts use exact catalogue IDs, not translated titles or native preset IDs.
    // These are recommendations only; custom native preset inclusions and exclusions retain their own meaning.
    internal static readonly IReadOnlyDictionary<string,string[]> ReadyScriptPacks = new Dictionary<string,string[]>(StringComparer.Ordinal)
    {
        ["TopDown"]=["free-wasd","held-velocity","movement-animation","movement-sound","area-key-sound","parameter-velocity","parameter-rotation","sensor-visitor-light"],
        ["Platform"]=["held-velocity","key-impulse","key-brake","movement-animation","contact-impulse","clip-show","marker-particles","parameter-velocity"],
        ["Role"]=["resource-recharge","resource-drain","stock-restock","area-recharge","area-key-count","counter-color","resource-low-opacity","resource-empty-sound"],
        ["Survival"]=["resource-drain","area-resource-drain","resource-low-light","resource-low-opacity","contact-counter","movement-sound","sensor-zone-sound-once","parameter-particle-loop"],
        ["Puzzle"]=["visibility-toggle","timed-visibility","one-shot-area","parameter-position","parameter-light","parameter-mirror","area-key-tint","counter-visibility"],
        ["Adventure"]=["area-key-animation","area-key-sound","area-key-count","area-visibility","counter-visibility","clip-show","clip-opacity","parameter-material-sound"],
        ["Physics2D"]=["held-velocity","key-impulse","angular-impulse","key-brake","contact-impulse","parameter-angular-speed","parameter-velocity","contact-mirror"],
        ["Tile"]=["free-wasd","held-movement","key-position-pair","parameter-position","parameter-translate","movement-animation","area-key-light","sensor-zone-opacity"],
    };

    /// <summary>Union the selected genres without duplicates; omit retired or unknown ready-script identities.</summary>
    internal HashSet<string> ResolveReadyScripts()=>Genres.Where(ReadyScriptPacks.ContainsKey).SelectMany(g=>ReadyScriptPacks[g])
        .Where(ReadyObjectScriptGuide.IsKnownId).ToHashSet(StringComparer.Ordinal);

    internal static MechanicProfile Empty => new([],[],[]);

    /// <summary>Manual exclusions apply across every selected genre.</summary>
    internal HashSet<string> Resolve()=>Genres.Where(Packs.ContainsKey).SelectMany(g=>Packs[g])
        .Concat(Include).Except(Exclude).Intersect(MechanicPreset.All.Select(p=>p.Id)).ToHashSet();

    /// <summary>Store editor-only preferences outside project files using the project path as identity.</summary>
    internal static string? Location(string? project)
    {
#if FORGE_EDITOR_TEST
        return null;
#else
        if (string.IsNullOrWhiteSpace(project)) return null;
        var path=Path.GetFullPath(project);
        if (OperatingSystem.IsWindows()) path=path.ToUpperInvariant();
        var key=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(path)));
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"ProjectForge","profiles",key+".json");
#endif
    }

    /// <summary>Ignore unreadable preferences without blocking access to the full catalog.</summary>
    internal static MechanicProfile Load(string? path)
    {
        try
        {
            if (path is null || !File.Exists(path) || new FileInfo(path).Length>32768) return Empty;
            var saved=JsonSerializer.Deserialize<MechanicProfile>(File.ReadAllBytes(path));
            if (saved is not { Genres:not null, Include:not null, Exclude:not null }) return Empty;
            return new(Packs.Keys.Intersect(saved.Genres).ToArray(),saved.Include,saved.Exclude);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){ return Empty; }
    }

    /// <summary>Commit only after the user confirms the complete draft.</summary>
    internal void Save(string? path)
    {
        if (path is null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                JsonSerializer.Serialize(output,this);
            File.Move(temp,path,true);
        }
        finally { File.Delete(temp); }
    }
}

internal sealed class MechanicProfileWindow : Window
{
    /// <summary>Rebuild the visible checklist without losing edits hidden by search.</summary>
    internal MechanicProfileWindow(MechanicProfile profile,string? path)
    {
        static string T(string key)=>EditorLocalization.Get(key);
        Title=T("PackTitle"); Width=860; Height=610; MinWidth=680; MinHeight=470;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var amber=Brush.Parse("#FFC070");
        var root=new Grid { Margin=new Thickness(18),RowDefinitions=new("Auto,*,Auto"),RowSpacing=14 };
        root.Children.Add(new TextBlock { Text=T("PackIntro"),TextWrapping=TextWrapping.Wrap });
        var columns=new Grid {ColumnDefinitions=new("225,*"),ColumnSpacing=18};
        Grid.SetRow(columns,1); root.Children.Add(columns);
        var genres=new StackPanel {Spacing=4};
        columns.Children.Add(new ScrollViewer {Content=genres});
        var right=new Grid {RowDefinitions=new("Auto,Auto,*"),RowSpacing=8};
        Grid.SetColumn(right,1); columns.Children.Add(right);
        var search=new TextBox {Name="PackSearch",PlaceholderText=T("PresetSearch"),MaxLength=100};
        right.Children.Add(search);
        var count=new TextBlock {Foreground=amber};
        Grid.SetRow(count,1); right.Children.Add(count);
        var items=new StackPanel();
        var scroll=new ScrollViewer {Content=items};
        Grid.SetRow(scroll,2); right.Children.Add(scroll);
        var chosen=profile.Genres.ToHashSet();
        var include=profile.Include.ToHashSet();
        var exclude=profile.Exclude.ToHashSet();
        var checks=new Dictionary<string,CheckBox>();
        MechanicProfile Draft()=>new(chosen.ToArray(),include.ToArray(),exclude.ToArray());
        void Count()=>count.Text=T("PackSelected")+" "+Draft().Resolve().Count+" / "+MechanicPreset.All.Length;
        void Refresh()
        {
            Count();
            items.Children.Clear();
            var active=Draft().Resolve();
            foreach(var group in MechanicPreset.All.Where(p=>p.Matches(search.Text?.Trim()??"")).GroupBy(p=>p.Category))
            {
                items.Children.Add(new TextBlock {Text=T("Preset"+group.Key),Foreground=amber,Margin=new Thickness(0,8,0,3)});
                foreach(var preset in group)
                {
                    var box=new CheckBox { Content=preset.Title,IsChecked=active.Contains(preset.Id),Name="PackItem"+preset.Id };
                    ToolTip.SetTip(box,T(preset.DescriptionKey));
                    box.IsCheckedChanged+=(_,_)=>{
                        if(box.IsChecked==true){ exclude.Remove(preset.Id); include.Add(preset.Id); }
                        else { include.Remove(preset.Id); exclude.Add(preset.Id); }
                        Count();
                    };
                    items.Children.Add(box);
                }
            }
            if(items.Children.Count==0) items.Children.Add(new TextBlock {Text=T("PresetNoResults")});
        }
        genres.Children.Add(new TextBlock {Text=T("PackGenres"),Foreground=amber});
        foreach(var key in MechanicProfile.Packs.Keys)
        {
            var box=new CheckBox { Content=T("Pack"+key),Name="Genre"+key,IsChecked=chosen.Contains(key) };
            box.IsCheckedChanged+=(_,_)=>{
                if(box.IsChecked==true) chosen.Add(key); else chosen.Remove(key);
                Refresh();
            };
            checks.Add(key,box); genres.Children.Add(box);
        }
        var reset=new Button {Content=T("PackDefaults")};
        reset.Click+=(_,_)=>{include.Clear();exclude.Clear();Refresh();};
        genres.Children.Add(reset);
        var clear=new Button {Content=T("PackClear")};
        clear.Click+=(_,_)=>{foreach(var box in checks.Values) box.IsChecked=false;include.Clear();exclude.Clear();search.Text="";Refresh();};
        genres.Children.Add(clear);
        var footer=new StackPanel {Orientation=Orientation.Horizontal,Spacing=10,HorizontalAlignment=HorizontalAlignment.Right};
        Grid.SetRow(footer,2);root.Children.Add(footer);
        var status=new TextBlock {VerticalAlignment=VerticalAlignment.Center,Foreground=amber};
        var cancel=new Button {Content=T("Cancel")};
        var apply=new Button {Content=T("PackSave"),Background=amber,Foreground=Brushes.Black,Name="SaveMechanicProfile"};
        footer.Children.Add(status);footer.Children.Add(cancel);footer.Children.Add(apply);
        cancel.Click+=(_,_)=>Close();
        apply.Click+=(_,_)=>{
            try { var result=Draft();result.Save(path);Close(result); }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException) {status.Text=T("PackError");}
        };
        search.TextChanged+=(_,_)=>Refresh();
        Content=root;Refresh();
    }
}
