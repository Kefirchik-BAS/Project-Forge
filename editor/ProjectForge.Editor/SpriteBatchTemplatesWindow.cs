using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Manage project-scoped reusable formations without modifying the current scene or placement review.</summary>
internal sealed class SpriteBatchTemplatesWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal static bool StorageError(Exception error)=>error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException or WaitHandleCannotBeOpenedException;

    internal SpriteBatchTemplatesWindow(SpriteBatchTemplateStore store,ProjectResourceEntry[] entries,SpriteBatchRequest? reviewed)
    {
        Title=T("SpriteBatchTemplateTitle");Width=780;Height=485;MinWidth=650;MinHeight=400;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        SpriteBatchTemplateSnapshot? snapshot=null;
        var list=new ListBox{Name="SpriteBatchTemplateList",ItemTemplate=new FuncDataTemplate<SpriteBatchTemplate>((item,_)=>
            item is null?null:new StackPanel{Spacing=3,Margin=new Thickness(3),Children={
                new TextBlock{Text=item.Name,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=EditorLocalization.Format("SpriteBatchTemplateSummary",T("BatchSpriteMode"+item.Mode),item.Paths.Length,item.Paths.Length*item.Repeat),
                    FontSize=11,Opacity=.8,TextWrapping=TextWrapping.Wrap}}})};
        var name=new TextBox{Name="SpriteBatchTemplateName",MaxLength=SpriteBatchTemplateStore.MaxName,PlaceholderText=T("SpriteBatchTemplateName")};
        var save=new Button{Name="SpriteBatchTemplateSave",Content=T("SpriteBatchTemplateSave")};
        var use=new Button{Name="SpriteBatchTemplateUse",Content=T("SpriteBatchTemplateUse"),IsEnabled=false};
        use.Classes.Add("primary");
        var remove=new Button{Name="SpriteBatchTemplateRemove",Content=T("SpriteBatchTemplateRemove"),IsEnabled=false};
        var close=new Button{Name="SpriteBatchTemplateClose",Content=T("Cancel"),IsCancel=true};
        var status=new TextBlock{Name="SpriteBatchTemplateStatus",TextWrapping=TextWrapping.Wrap};
        var detail=new TextBlock{Name="SpriteBatchTemplateDetails",TextWrapping=TextWrapping.Wrap};
        var paths=new ListBox{Name="SpriteBatchTemplatePaths",ItemTemplate=new FuncDataTemplate<string>((path,_)=>path is null?null:
            new TextBlock{Text=path,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(3),FontSize=12})};
        var title=new TextBlock{Text=T("SpriteBatchTemplateHelp"),TextWrapping=TextWrapping.Wrap};
        var form=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto,Auto,Auto"),ColumnDefinitions=new("240,*"),ColumnSpacing=12,RowSpacing=8};
        Grid.SetColumnSpan(title,2);form.Children.Add(title);
        var left=StudioDialog.Section(T("SpriteBatchTemplateTitle"),list);Grid.SetRow(left,1);form.Children.Add(left);
        var rightGrid=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=8,Children={detail}};
        Grid.SetRow(paths,1);rightGrid.Children.Add(paths);
        var right=StudioDialog.Section(T("SpriteBatchTemplateContents"),rightGrid);Grid.SetColumn(right,1);Grid.SetRow(right,1);form.Children.Add(right);
        var nameRow=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=8,Children={name}};
        Grid.SetColumn(save,1);nameRow.Children.Add(save);Grid.SetRow(nameRow,2);Grid.SetColumnSpan(nameRow,2);form.Children.Add(nameRow);
        Grid.SetRow(status,3);Grid.SetColumnSpan(status,2);form.Children.Add(status);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={remove,close,use}};
        Grid.SetRow(footer,4);Grid.SetColumnSpan(footer,2);form.Children.Add(footer);Content=form;
        void RefreshActions()
        {
            var selected=list.SelectedItem as SpriteBatchTemplate;
            bool available=selected?.Resolve(entries) is not null;
            use.IsEnabled=snapshot is not null&&selected is not null&&available;
            remove.IsEnabled=snapshot is not null&&selected is not null;
            string? label=SpriteBatchTemplateStore.ValidName(name.Text);
            save.IsEnabled=snapshot is not null&&reviewed is not null&&snapshot.Items.Count<SpriteBatchTemplateStore.TotalLimit&&label is not null&&
                !snapshot.Items.Any(x=>string.Equals(x.Name,label,StringComparison.OrdinalIgnoreCase));
            detail.Text=selected is null?T("SpriteBatchTemplateChoose"):
                EditorLocalization.Format("SpriteBatchTemplateSummary",T("BatchSpriteMode"+selected.Mode),selected.Paths.Length,selected.Paths.Length*selected.Repeat)+"\n"+
                EditorLocalization.Format(selected.Collider?"SpriteBatchTemplateCollider":"SpriteBatchTemplateNoCollider",selected.Gap)+
                (selected.Mode==SpriteBatchMode.Grid?"\n"+EditorLocalization.Format("SpriteBatchTemplateColumns",selected.Columns):
                    selected.Mode is SpriteBatchMode.Ring or SpriteBatchMode.Arc?"\n"+
                        EditorLocalization.Format("SpriteBatchTemplateRadius",selected.Radius,selected.StartDegrees)+
                        (selected.Mode==SpriteBatchMode.Arc?" · "+EditorLocalization.Format("SpriteBatchTemplateArc",selected.ArcDegrees):""):"")+
                (available?"":"\n"+T("SpriteBatchTemplateMissing"));
            paths.ItemsSource=selected?.Paths.Select(path=>entries.Any(e=>e.Kind==ProjectResourceKind.Sprite&&e.RelativePath==path)?
                path:T("SpriteBatchTemplateMissingPath")+" · "+path).ToArray()??[];
            ToolTip.SetTip(save,reviewed is null?T("SpriteBatchTemplateReviewFirst"):
                snapshot?.Items.Count>=SpriteBatchTemplateStore.TotalLimit?T("SpriteBatchTemplateFull"):
                label is not null&&snapshot?.Items.Any(x=>string.Equals(x.Name,label,StringComparison.OrdinalIgnoreCase))==true?
                    T("SpriteBatchTemplateDuplicate"):T("SpriteBatchTemplateSaveHelp"));
        }
        void Populate(Guid? selected=null)
        {
            list.ItemsSource=snapshot?.Items??Array.Empty<SpriteBatchTemplate>();
            list.SelectedItem=snapshot?.Items.FirstOrDefault(x=>x.Id==selected);
            RefreshActions();
        }
        void Failure(Exception error){status.Text=error.Message;snapshot=null;Populate();}
        try{snapshot=store.Read();status.Text=snapshot.Items.Count==0?T("SpriteBatchTemplateEmpty"):"";}
        catch(Exception error) when(StorageError(error)){Failure(error);}
        name.TextChanged+=(_,_)=>RefreshActions();list.SelectionChanged+=(_,_)=>RefreshActions();Populate();
        save.Click+=(_,_)=>
        {
            if(!save.IsEnabled||snapshot is null||reviewed is null||SpriteBatchTemplateStore.ValidName(name.Text) is not {} label)return;
            try
            {
                var item=SpriteBatchTemplate.FromRequest(label,reviewed);
                snapshot=store.Add(snapshot,item);name.Text="";Populate(item.Id);
                status.Text=EditorLocalization.Format("SpriteBatchTemplateSaved",item.Name);
            }
            catch(Exception error) when(StorageError(error)){Failure(error);}
        };
        use.Click+=(_,_)=>
        {
            if(!use.IsEnabled||snapshot is null||list.SelectedItem is not SpriteBatchTemplate selected)return;
            try
            {
                var current=store.Read();
                var actual=current.Items.SingleOrDefault(x=>x.Id==selected.Id);
                if(current.Digest!=snapshot.Digest||actual is null)throw new InvalidDataException(T("SpriteBatchTemplateChanged"));
                if(actual.Resolve(entries) is null)throw new InvalidDataException(T("SpriteBatchTemplateMissing"));
                Close(actual);
            }
            catch(Exception error) when(StorageError(error)){Failure(error);}
        };
        remove.Click+=(_,_)=>
        {
            if(!remove.IsEnabled||snapshot is null||list.SelectedItem is not SpriteBatchTemplate selected)return;
            try{snapshot=store.Remove(snapshot,selected);Populate();status.Text=EditorLocalization.Format("SpriteBatchTemplateRemoved",selected.Name);}
            catch(Exception error) when(StorageError(error)){Failure(error);}
        };
        close.Click+=(_,_)=>Close(null);
    }
}
