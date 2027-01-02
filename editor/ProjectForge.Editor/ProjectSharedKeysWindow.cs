using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>An exact node from the bounded authored-reference snapshot.</summary>
internal sealed record ProjectSharedKeyNavigation(Guid SceneId,Guid NodeId,string Key,string? SavedGraphDigest);

/// <summary>Read-only project-wide key references. Apply copies exactly one literal into the parent recipe.</summary>
internal sealed class ProjectSharedKeysWindow:Window
{
    private sealed record SiteChoice(ProjectSharedKeyNavigation Target,string Caption) { public override string ToString()=>Caption; }

    /// <summary>Show the same localized graph command names as the palette without changing exact node identities.</summary>
    private static string SiteLabel(SceneSessionKeySite site)
    {
        if(site.Kind!="SharedKeySiteGraph")return site.Label;
        string[] fields=site.Label.Split(" · ",2,StringSplitOptions.None);
        string label=GraphEditorWindow.NodeLabel(fields[0]);
        return fields.Length==1?label:label+" · "+(fields[1] switch {"set"=>"=","add"=>"+=","subtract"=>"-=",_=>fields[1]});
    }

    internal ProjectSharedKeysWindow(ProjectSharedKeyReport report,string initial,Guid? graphScene=null,bool acrossScenes=false)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("ProjectSharedKeysTitle");Width=940;Height=650;MinWidth=650;MinHeight=440;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var search=new TextBox{Name="ProjectSharedKeysSearch",PlaceholderText=L("ProjectSharedKeysSearch")};
        var list=new ListBox{Name="ProjectSharedKeysList",ItemsSource=report.Rows};
        var details=new SelectableTextBlock{Name="ProjectSharedKeysDetails",TextWrapping=TextWrapping.Wrap};
        var selectedTitle=new TextBlock{Name="StudioSharedKeySelected",FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
        var count=new TextBlock{Name="StudioSharedKeyCount",TextWrapping=TextWrapping.Wrap,Opacity=.8};
        list.ItemTemplate=new FuncDataTemplate<ProjectSharedKeyRow>((row,_)=>row is null?null:new StackPanel
        {Margin=new Thickness(3),Spacing=3,Children={
            new TextBlock{Text=row.Caption,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=EditorLocalization.Format("StudioSharedKeyScenes",row.References.Count())+(row.InitialValue is int value?" · "+EditorLocalization.Format("SessionDefaultValue",value):""),FontSize=11,Opacity=.75}}});
        var apply=new Button{Name="ProjectSharedKeysApply",Content=L("ProjectSharedKeysChoose"),IsEnabled=false,IsVisible=graphScene is null};
        var sites=new ComboBox{Name="ProjectSharedKeysLocalSites",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=L(acrossScenes?"ProjectSharedKeysAllSites":"ProjectSharedKeysLocalSites")};
        var jump=new Button{Name="ProjectSharedKeysJump",Content=L("ProjectSharedKeysJump"),IsEnabled=false};
        var cancel=new Button{Name="ProjectSharedKeysCancel",Content=L("Cancel")};
        var status=new TextBlock{Name="ProjectSharedKeysStatus",TextWrapping=TextWrapping.Wrap,Foreground=report.Incomplete?Brushes.Gold:Brushes.LightGray,
            Text=EditorLocalization.Format(report.Incomplete?"ProjectSharedKeysPartial":"ProjectSharedKeysComplete",report.ScannedScenes,report.TotalScenes,report.UnreadableGraphs)};
        var header=new StackPanel{Spacing=5,Children={new TextBlock{Text=L(graphScene is null?"ProjectSharedKeysHelp":acrossScenes?"ProjectSharedKeysBrowseAllHelp":"ProjectSharedKeysBrowseHelp"),TextWrapping=TextWrapping.Wrap},status}};
        apply.Classes.Add("primary");jump.Classes.Add("primary");
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}};
        var footer=new StackPanel{Spacing=5};
        if(graphScene is not null)
        {
            footer.Children.Add(new TextBlock{Text=L(acrossScenes?"ProjectSharedKeysAllSites":"ProjectSharedKeysLocalSites"),TextWrapping=TextWrapping.Wrap});
            var row=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=7};row.Children.Add(sites);Grid.SetColumn(jump,1);row.Children.Add(jump);footer.Children.Add(row);
        }
        footer.Children.Add(buttons);
        Content=StudioAssetCatalog.Build(this,Title,header,search,search,list,count,selectedTitle,StudioAssetCatalog.Surface(details),footer,"StudioSharedKeys");
        // Selection is remembered by exact key and node, not by the visible list position.
        string? rememberedKey=null;
        ProjectSharedKeyNavigation? rememberedSite=null;
        bool filtering=false,updatingSites=false;
        void Selection()
        {
            var selected=list.SelectedItem as ProjectSharedKeyRow;apply.IsEnabled=graphScene is null&&selected is not null;
            if(selected is not null&&selected.Key!=rememberedKey){rememberedKey=selected.Key;rememberedSite=null;}
            string empty=rememberedKey is not null?ProjectItems.L("Выбранный параметр скрыт фильтром. Очистите поиск или выберите другой.","Selected value is hidden by the filter. Clear search or choose another."):L("ProjectSharedKeysSelect");
            selectedTitle.Text=selected?.Caption??empty;
            if(graphScene is Guid current)
            {
                var currentSites=selected?.References.Where(r=>r.SceneId==current||(acrossScenes&&r.SavedGraphDigest is not null))
                    .SelectMany(r=>(r.Sites??[]).Where(site=>site.Kind=="SharedKeySiteGraph").Select(site=>
                        new SiteChoice(new(r.SceneId,site.Id,site.Key,r.SavedGraphDigest),
                        (acrossScenes?PortalRepairWindow.Destination.Safe(r.SceneName)+" ("+r.SceneFile+") · ":"")+
                        SiteLabel(site)+" · "+L(site.Reads&&site.Writes?"SharedKeySiteReadWrite":site.Reads?"SharedKeySiteRead":"SharedKeySiteWrite")+" · "+site.Id.ToString("D")))).ToArray()??[];
                updatingSites=true;
                sites.ItemsSource=currentSites;
                sites.SelectedItem=currentSites.SingleOrDefault(site=>site.Target==rememberedSite)??(currentSites.Length==1?currentSites[0]:null);
                updatingSites=false;
                if(sites.SelectedItem is SiteChoice chosen)rememberedSite=chosen.Target;
                jump.IsEnabled=sites.SelectedItem is SiteChoice;
            }
            details.Text=selected is null?empty:
                selected.Caption+"\n"+(selected.InitialValue is int value?EditorLocalization.Format("SessionDefaultValue",value)+"\n":"")+"\n"+string.Join("\n\n",selected.References.Select(r=>
                    PortalRepairWindow.Destination.Safe(r.SceneName)+" ("+r.SceneFile+")\n"+r.SceneId.ToString("D")+"\n"+
                    EditorLocalization.Format("SessionKeyCatalogRow",r.Usage.DisplayCaption,r.Usage.GraphReads,r.Usage.GraphWrites,r.Usage.HudReads,r.Usage.BehaviourReads,r.Usage.BehaviourWrites)+
                    "\n"+string.Join("\n",(r.Sites??[]).Select(site=>
                        L(site.Kind)+" · "+L(site.Reads&&site.Writes?"SharedKeySiteReadWrite":site.Reads?"SharedKeySiteRead":"SharedKeySiteWrite")+
                        " · "+SiteLabel(site)+"\n"+site.Id.ToString("D")))+(r.SitesTruncated?"\n"+L("SharedKeyDetailsClipped"):"")));
        }
        search.TextChanged+=(_,_)=>{
            string term=search.Text?.Trim()??"";
            var matches=report.Rows.Where(r=>r.Caption.Contains(term,StringComparison.OrdinalIgnoreCase)||
                r.References.Any(s=>s.SceneName.Contains(term,StringComparison.OrdinalIgnoreCase)||s.SceneId.ToString("D").Contains(term,StringComparison.OrdinalIgnoreCase))).ToArray();
            filtering=true;list.ItemsSource=matches;
            list.SelectedItem=matches.SingleOrDefault(r=>r.Key==rememberedKey);filtering=false;
            count.Text=EditorLocalization.Format("StudioSharedKeyCount",list.ItemCount,report.Rows.Count());Selection();
        };
        list.SelectionChanged+=(_,_)=>{if(!filtering)Selection();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{if(graphScene is null&&list.SelectedItem is ProjectSharedKeyRow row)Close(row.Key);};
        sites.SelectionChanged+=(_,_)=>{
            if(updatingSites)return;
            if(sites.SelectedItem is SiteChoice choice)rememberedSite=choice.Target;
            else if(list.SelectedItem is ProjectSharedKeyRow)rememberedSite=null;
            jump.IsEnabled=sites.SelectedItem is SiteChoice;
        };
        jump.Click+=(_,_)=>{if(graphScene is not null&&sites.SelectedItem is SiteChoice target)Close(target.Target);};
        // Selection is explicit; a previously authored literal is offered without mutating the parent.
        list.SelectedItem=report.Rows.SingleOrDefault(r=>r.Key==initial);count.Text=EditorLocalization.Format("StudioSharedKeyCount",list.ItemCount,report.Rows.Count());Selection();
        Opened+=(_,_)=>search.Focus();
    }
}
