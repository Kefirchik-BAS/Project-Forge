using Avalonia;
using Avalonia.Controls;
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
    private readonly TextBox _search=new(){Name="ReadySoundSearch",MaxLength=128};
    private readonly ListBox _list=new(){Name="ReadySoundList"};
    private readonly TextBlock _count=new(){Opacity=.8};
    private readonly TextBlock _title=new(){FontSize=21,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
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
        Name="BuiltInSoundWindow";Title=T("ReadySoundTitle");Width=760;Height=495;MinWidth=580;MinHeight=375;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _category.ItemsSource=new[]{new CategoryRow(null,T("PrototypeGalleryAll"))}.Concat(
            Enum.GetValues<BuiltInSoundCatalog.Category>().Select(c=>new CategoryRow(c,T(BuiltInSoundCatalog.CategoryKey(c))))).ToArray();
        _category.SelectedIndex=0;
        _search.PlaceholderText=T("ReadySoundSearch");
        var filters=new Grid{ColumnDefinitions=new("Auto,*"),ColumnSpacing=8};
        filters.Children.Add(_category);Grid.SetColumn(_search,1);filters.Children.Add(_search);
        var header=new StackPanel{Spacing=8,Children={new TextBlock{Text=Title,FontSize=21,FontWeight=FontWeight.SemiBold},
            new TextBlock{Text=T("ReadySoundHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.85},filters,_count}};
        var preview=new Border{Background=Brush.Parse("#252C3B"),CornerRadius=new CornerRadius(8),Padding=new Thickness(10),
            Child=_waveform};
        var details=new ScrollViewer{Content=new StackPanel{Spacing=10,Children={_title,_details,preview,
            new WrapPanel{Children={_play,_stop}},_status}}};
        var body=new Grid{ColumnDefinitions=new("1*,1*"),ColumnSpacing=12};
        body.Children.Add(_list);Grid.SetColumn(details,1);body.Children.Add(details);
        var cancel=new Button{Name="ReadySoundCancel",Content=T("Cancel"),IsCancel=true};
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
            Spacing=8,Children={cancel,_import}};
        var root=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=12,Margin=new Thickness(16)};
        root.Children.Add(header);Grid.SetRow(body,1);root.Children.Add(body);Grid.SetRow(footer,2);root.Children.Add(footer);
        Content=root;
        _category.SelectionChanged+=(_,_)=>Refresh();
        _search.TextChanged+=(_,_)=>Refresh();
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
        return (category is null||entry.Group==category)&&words.All(word=>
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
    private void Refresh()
    {
        var selected=(_list.SelectedItem as SoundRow)?.Entry;
        var rows=BuiltInSoundCatalog.Entries.Where(Matches).Select(e=>new SoundRow(e)).ToArray();
        _refreshing=true;
        try{_list.ItemsSource=rows;_list.SelectedItem=rows.FirstOrDefault(e=>e.Entry==selected)??rows.FirstOrDefault();}
        finally{_refreshing=false;}
        _count.Text=EditorLocalization.Format("PrototypeGalleryCount",rows.Length,BuiltInSoundCatalog.Entries.Count);
        ShowSelection();
    }

    /// <summary>Render the exact PCM peak envelope; no device opens merely because a row is selected.</summary>
    private void ShowSelection()
    {
        var selected=(_list.SelectedItem as SoundRow)?.Entry;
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
