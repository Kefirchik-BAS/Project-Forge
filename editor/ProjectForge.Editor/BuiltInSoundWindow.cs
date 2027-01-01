using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.Audio;

namespace ProjectForge.Editor;

/// <summary>Browse and listen to original effects before explicitly copying one into the project audio library.</summary>
internal sealed class BuiltInSoundWindow : Window
{
    private sealed record CategoryRow(BuiltInSoundCatalog.Category? Value,string Title)
    {
        public override string ToString()=>Title;
    }
    private sealed record SoundRow(BuiltInSoundCatalog.Entry Entry)
    {
        public override string ToString()=>T(BuiltInSoundCatalog.NameKey(Entry));
    }
    private readonly ComboBox _category=new(){Name="ReadySoundCategory",MinWidth=155};
    private readonly ReadyMediaBookmarks _bookmarks=ReadyMediaBookmarks.Sound;
    private readonly ComboBox _durationFilter=new(){Name="ReadySoundDurationFilter",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly ComboBox _sort=new(){Name="ReadySoundSort",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly CheckBox _favoriteOnly=new(){Name="ReadySoundFavoritesOnly",Content=T("DockFavorites")};
    private readonly Button _favorite=new(){Name="ReadySoundFavorite",IsEnabled=false,HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly TextBox _search=new(){Name="ReadySoundSearch",MaxLength=128};
    private readonly ListBox _list=new(){Name="ReadySoundList"};
    private readonly TextBlock _count=new(){Name="StudioReadySoundCount",Opacity=.8};
    private readonly TextBlock _title=new(){Name="StudioReadySoundTitle",FontSize=16,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _details=new(){TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _status=new(){TextWrapping=TextWrapping.Wrap};
    private readonly StackPanel _waveform=new(){Orientation=Orientation.Horizontal,Spacing=2,Height=88,
        VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
    private readonly Button _play=new(){Name="ReadySoundPlay",Content=T("AudioPlay"),IsEnabled=false};
    private readonly Button _stop=new(){Name="ReadySoundStop",Content=T("AudioStop"),IsEnabled=false};
    private readonly Button _import=new(){Name="ReadySoundImport",Content=T("ReadySoundImport"),IsEnabled=false,IsDefault=true};
    private AudioPlayback? _playback;
    private ulong _voice;
    private PcmClip? _pcm;
    private BuiltInSoundCatalog.Entry? _shown;
    private bool _refreshing;
    private static string T(string key)=>EditorLocalization.Get(key);

    internal BuiltInSoundWindow()
    {
        Name="BuiltInSoundWindow";Title=T("ReadySoundTitle");Width=800;Height=585;MinWidth=580;MinHeight=470;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _category.ItemsSource=new[]{new CategoryRow(null,T("PrototypeGalleryAll"))}.Concat(
            Enum.GetValues<BuiltInSoundCatalog.Category>().Select(c=>new CategoryRow(c,T(BuiltInSoundCatalog.CategoryKey(c))))).ToArray();
        _category.SelectedIndex=0;
        _durationFilter.ItemsSource=new[]{T("ReadyMediaAllDurations"),T("ReadySoundDurationBrief"),T("ReadySoundDurationMedium"),T("ReadySoundDurationLong")};
        _durationFilter.SelectedIndex=0;
        _sort.ItemsSource=new[]{T("ReadyMediaDefaultOrder"),T("ReadyMediaNameOrder"),T("ReadyMediaDurationAsc"),T("ReadyMediaDurationDesc")};
        _sort.SelectedIndex=0;_favorite.Content=T("DockStar");
        ToolTip.SetTip(_favorite,T("ReadyMediaFavoriteHelp"));ToolTip.SetTip(_favoriteOnly,T("ReadyMediaFavoriteHelp"));
        _search.PlaceholderText=T("ReadySoundSearch");
        _import.Classes.Add("primary");
        _list.ItemTemplate=new FuncDataTemplate<SoundRow>((row,_)=>row is null?null:new StackPanel
        {
            Name="StudioReadySoundRow",Tag=row.Entry.Id,Spacing=2,Margin=new Thickness(3),
            Children={new TextBlock{Text=(_bookmarks.Contains(row.Entry.Id)?"★ ":"")+T(BuiltInSoundCatalog.NameKey(row.Entry)),FontWeight=FontWeight.SemiBold,
                TextWrapping=TextWrapping.Wrap,MaxLines=2,TextTrimming=TextTrimming.CharacterEllipsis},
                new TextBlock{Text=T(BuiltInSoundCatalog.CategoryKey(row.Entry.Group))+" · "+EditorLocalization.Format("StudioReadySoundDuration",row.Entry.Milliseconds),
                    FontSize=11,Foreground=Brush.Parse("#B4C1D3")}}
        });
        var filters=new StackPanel{Spacing=6,Children={_search,_category,_durationFilter,_sort,
            new WrapPanel{Children={_favoriteOnly,_favorite}}}};
        var preview=StudioAssetCatalog.Surface(_waveform);
        var detail=new StackPanel{Spacing=8,Children={StudioAssetCatalog.Surface(_details),preview,
            new WrapPanel{Children={_play,_stop}},_status}};
        var cancel=new Button{Name="ReadySoundCancel",Content=T("Cancel"),IsCancel=true};
        var footer=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_import}};
        Content=StudioAssetCatalog.Build(this,Title!,new TextBlock{Text=T("ReadySoundHelp"),TextWrapping=TextWrapping.Wrap},
            _search,filters,_list,_count,_title,detail,footer,"StudioReadySound");
        _category.SelectionChanged+=(_,_)=>Refresh();
        _search.TextChanged+=(_,_)=>Refresh();
        _durationFilter.SelectionChanged+=(_,_)=>Refresh();_sort.SelectionChanged+=(_,_)=>Refresh();
        _favoriteOnly.IsCheckedChanged+=(_,_)=>Refresh();_favorite.Click+=(_,_)=>ToggleFavorite();
        _list.SelectionChanged+=(_,_)=>{if(!_refreshing)ShowSelection();};
        _play.Click+=(_,_)=>Play();
        _stop.Click+=(_,_)=>ReleasePlayback();
        _import.Click+=(_,_)=>Confirm();
        cancel.Click+=(_,_)=>Close();
        Opened+=(_,_)=>_search.Focus();
        Closed+=(_,_)=>ReleasePlayback();
        Refresh();
    }

    /// <summary>Always evaluate the current query, even when a deferred TextChanged event has not refreshed the list yet.</summary>
    private bool Matches(BuiltInSoundCatalog.Entry entry)
    {
        var category=(_category.SelectedItem as CategoryRow)?.Value;
        var words=(_search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        bool duration=_durationFilter.SelectedIndex switch{1=>entry.Milliseconds<=250,2=>entry.Milliseconds is >250 and <=600,
            3=>entry.Milliseconds>600,_=>true};
        return (category is null||entry.Group==category)&&duration&&(_favoriteOnly.IsChecked!=true||_bookmarks.Contains(entry.Id))&&words.All(word=>
            T(BuiltInSoundCatalog.NameKey(entry)).Contains(word,StringComparison.OrdinalIgnoreCase)||entry.Id.Contains(word,StringComparison.OrdinalIgnoreCase)||
            T(BuiltInSoundCatalog.CategoryKey(entry.Group)).Contains(word,StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Never import a stale selection during a pending search refresh.</summary>
    private void Confirm()
    {
        if(_list.SelectedItem is SoundRow row&&_shown==row.Entry&&_pcm is not null&&Matches(row.Entry))Close(row.Entry);
        else Refresh();
    }

    /// <summary>Filter localized and stable names, retaining the exact selected effect when possible.</summary>
    private void Refresh(BuiltInSoundCatalog.Entry? preferred=null,bool redraw=false)
    {
        var selected=preferred??(_list.SelectedItem as SoundRow)?.Entry;
        var entries=BuiltInSoundCatalog.Entries.Where(Matches);
        entries=_sort.SelectedIndex switch
        {1=>entries.OrderBy(e=>T(BuiltInSoundCatalog.NameKey(e))).ThenBy(e=>e.Id,StringComparer.Ordinal),
            2=>entries.OrderBy(e=>e.Milliseconds).ThenBy(e=>e.Id,StringComparer.Ordinal),
            3=>entries.OrderByDescending(e=>e.Milliseconds).ThenBy(e=>e.Id,StringComparer.Ordinal),_=>entries};
        var rows=entries.Select(e=>new SoundRow(e)).ToArray();
        _refreshing=true;
        try{if(redraw)_list.ItemsSource=Array.Empty<SoundRow>();_list.ItemsSource=rows;_list.SelectedItem=rows.FirstOrDefault(e=>e.Entry==selected)??rows.FirstOrDefault();}
        finally{_refreshing=false;}
        _count.Text=EditorLocalization.Format("StudioReadySoundCount",rows.Length,BuiltInSoundCatalog.Entries.Count);
        ShowSelection();
    }

    /// <summary>Change only the local preference; a hidden or stale row cannot be bookmarked.</summary>
    private void ToggleFavorite()
    {
        if(_list.SelectedItem is not SoundRow row||!Matches(row.Entry))return;
        bool saved=_bookmarks.Toggle(row.Entry.Id);Refresh(row.Entry,true);
        if(!saved)_status.Text=T("ReadyMediaFavoriteSaveFailed");
    }

    /// <summary>Render the exact PCM peak envelope; no device opens merely because a row is selected.</summary>
    private void ShowSelection()
    {
        var selected=(_list.SelectedItem as SoundRow)?.Entry;
        _favorite.IsEnabled=selected is not null&&Matches(selected);
        _favorite.Content=T(selected is not null&&_bookmarks.Contains(selected.Id)?"DockUnstar":"DockStar");
        if(selected is not null&&selected==_shown&&_pcm is not null){_play.IsEnabled=_import.IsEnabled=Matches(selected);return;}
        ReleasePlayback();_pcm=null;_shown=null;_waveform.Children.Clear();_status.Text="";
        if(_list.SelectedItem is not SoundRow row)
        {
            _title.Text=T("PrototypeGalleryNoResults");_details.Text="";_play.IsEnabled=_import.IsEnabled=false;return;
        }
        _pcm=BuiltInSoundCatalog.Create(row.Entry);_shown=row.Entry;
        _title.Text=T(BuiltInSoundCatalog.NameKey(row.Entry));
        _details.Text=EditorLocalization.Format("ReadySoundDetails",T(BuiltInSoundCatalog.CategoryKey(row.Entry.Group)),
            row.Entry.Milliseconds,_pcm.SampleRate);
        var samples=_pcm.Samples;
        const int bars=36;
        for(int bar=0;bar<bars;bar++)
        {
            int peak=0;for(int i=bar*samples.Length/bars;i<(bar+1)*samples.Length/bars;i++)peak=Math.Max(peak,Math.Abs((int)samples[i]));
            _waveform.Children.Add(new Border{Width=4,Height=Math.Max(2,peak*84.0/short.MaxValue),
                CornerRadius=new CornerRadius(2),VerticalAlignment=VerticalAlignment.Center,Background=Brush.Parse("#F8B84E")});
        }
        _play.IsEnabled=_import.IsEnabled=true;
    }

    /// <summary>Listen on explicit request; an unavailable device never prevents asset import.</summary>
    private void Play()
    {
        if(_pcm is not {} pcm||_list.SelectedItem is not SoundRow row||row.Entry!=_shown||!Matches(row.Entry))return;
        ReleasePlayback();_status.Text="";
        try
        {
            if(!AudioPlayback.TryOpen(false,out _playback)||_playback is null||_playback.IsSilent)
            {
                ReleasePlayback();_status.Text=T("AudioUnavailable");return;
            }
            _voice=_playback.Add(pcm);_playback.Play(_voice);_stop.IsEnabled=true;
        }
        catch(Exception error){ReleasePlayback();_status.Text=error.Message;}
    }

    /// <summary>Release device and voice on selection, stop and close.</summary>
    private void ReleasePlayback()
    {
        _playback?.Dispose();_playback=null;_voice=0;_stop.IsEnabled=false;
    }
}
