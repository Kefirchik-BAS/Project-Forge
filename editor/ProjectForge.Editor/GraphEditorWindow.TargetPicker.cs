using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Add searchable visual review only to typed 2D reference fields. A choice remains local until Apply.</summary>
    private void AddObjectTargetPicker(GraphNode node,ComboBox? primary,ComboBox? secondary)
    {
        void Attach(ComboBox? input,string property,string role,string suffix)
        {
            if(input is null)return;
            var baseline=SceneGraphDraft.ReadId(node,property);
            var preview=new StackPanel{Name="GraphTargetDraft"+suffix,Spacing=4,IsVisible=false};
            var search=MakeButton("GraphTargetSearch",async()=>
            {
                var document=_draft.Document;
                try
                {
                    if(await PickGraphTargetAsync(input,role) is Guid chosen&&ReferenceEquals(document,_draft.Document)&&_selected==node.Id)
                    {
                        var exact=input.Items.OfType<Choice>().FirstOrDefault(c=>c.Id==chosen);
                        if(exact is not null)input.SelectedItem=exact;
                    }
                }
                catch(Exception error){_status.Text=error.Message;}
            });
            search.Name="GraphTargetSearch"+suffix;search.HorizontalAlignment=HorizontalAlignment.Stretch;
            void Update()
            {
                search.IsEnabled=input.Items.Count>0;
                var selected=(input.SelectedItem as Choice)?.Id;
                preview.Children.Clear();preview.IsVisible=selected!=baseline;
                if(!preview.IsVisible)return;
                var hint=Label(T("GraphTargetNotApplied"),true);hint.Foreground=Brush.Parse("#FFC678");hint.FontSize=11;
                preview.Children.Add(hint);
                if(_scene.Entities.FirstOrDefault(e=>e.Id==selected) is { } entity)
                {
                    var card=ObjectCard(entity,compact:true);card.Name="GraphTargetDraftCard"+suffix;
                    preview.Children.Add(card);
                }
                else preview.Children.Add(Label(T("GraphTargetNoSelection")));
            }
            input.SelectionChanged+=(_,_)=>Update();
            input.PropertyChanged+=(_,change)=>{if(change.Property==ItemsControl.ItemsSourceProperty)Update();};
            var block=new StackPanel{Spacing=3,Children={search,preview}};
            // Some specialised node forms put both endpoints in a grid. Keep their original arrangement.
            if(input.Parent is StackPanel parent)parent.Children.Insert(parent.Children.IndexOf(input)+1,block);
            else _inspector.Children.Add(block);
            Update();
        }
        if(GraphObjectContextIndex.HasPrimary2D(node.NodeTypeId))Attach(primary,"entity_id","GraphInspectorLinkPrimary","Primary");
        if(GraphObjectContextIndex.HasSecondary2D(node.NodeTypeId))Attach(secondary,"other_entity_id","GraphInspectorLinkSecondary","Secondary");
    }

    /// <summary>Review the exact eligible choice list from the active field, with no graph edits on search or cancel.</summary>
    private async Task<Guid?> PickGraphTargetAsync(ComboBox input,string role)
    {
        var entities=_scene.Entities.ToDictionary(e=>e.Id);
        var choices=input.Items.OfType<Choice>().Where(c=>entities.ContainsKey(c.Id)).ToArray();
        if(choices.Length==0)return null;
        var dialog=new Window{Name="GraphTargetPickerWindow",Title=T(role),Width=680,Height=440,MinWidth=520,MinHeight=340,
            WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var search=new TextBox{Name="GraphTargetPickerSearch",PlaceholderText=T("GraphTargetSearchHint")};
        var list=new ListBox{Name="GraphTargetPickerList"};
        list.ItemTemplate=new FuncDataTemplate<Choice>((choice,_)=>
        {
            if(choice is null||!entities.TryGetValue(choice.Id,out var entity))return new TextBlock();
            var title=new TextBlock{Text=entity.Name,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap,MaxLines=2};
            var asset=ForgeSceneSprite2D.ReadAssetPath(entity);
            var identity=new TextBlock{Text=choice.Id.ToString("N")[..8]+(asset is null?"":" · "+System.IO.Path.GetFileName(asset)),
                TextTrimming=TextTrimming.CharacterEllipsis,FontSize=11,Foreground=Brush.Parse("#B4C1D3")};
            var row=new StackPanel{Spacing=3,Children={title,identity}};
            ToolTip.SetTip(row,entity.Name+"\n"+choice.Id.ToString("D")+(asset is null?"":"\n"+asset));
            return row;
        });
        var details=new StackPanel{Name="GraphTargetPickerDetails",Spacing=6};
        var apply=new Button{Name="GraphTargetPickerChoose",Content=T("GraphTargetChoose"),MinWidth=120};
        apply.Classes.Add("primary");
        var cancel=new Button{Name="GraphTargetPickerCancel",Content=T("Cancel"),MinWidth=96,IsCancel=true};
        var result=Label("");result.FontSize=11;
        string shownQuery="";Choice[] shown=[];bool filtering=false;
        bool Current()=>shownQuery==(search.Text??"").Trim();
        void Preview()
        {
            details.Children.Clear();
            if(Current()&&list.SelectedItem is Choice choice&&shown.Contains(choice)&&entities.TryGetValue(choice.Id,out var entity))
            {
                var card=ObjectCard(entity);card.Name="GraphTargetPickerCard";
                details.Children.Add(card);
                details.Children.Add(Label(entity.Id.ToString("D")));
                if(!entity.Enabled)details.Children.Add(Label(T("GraphInspectorLinkDisabled")));
                apply.IsEnabled=true;
            }
            else
            {
                details.Children.Add(Label(T("GraphTargetNoSelection")));apply.IsEnabled=false;
            }
        }
        void Filter()
        {
            var prior=(list.SelectedItem as Choice)?.Id??(input.SelectedItem as Choice)?.Id;
            var query=(search.Text??"").Trim();shownQuery=query;
            var matches=choices.Where(c=>
            {
                var entity=entities[c.Id];
                return ContainsPaletteTerm(entity.Name,query)||ContainsPaletteTerm(c.Id.ToString("D"),query)||
                    ContainsPaletteTerm(ForgeSceneSprite2D.ReadAssetPath(entity)??"",query)||ContainsPaletteTerm(c.Label,query);
            }).ToArray();
            shown=matches;filtering=true;
            try
            {
                list.ItemsSource=matches;
                list.SelectedIndex=matches.Length==0?-1:Math.Max(0,Array.FindIndex(matches,c=>c.Id==prior));
            }
            finally{filtering=false;}
            result.Text=EditorLocalization.Format("GraphTargetMatchCount",matches.Length,choices.Length);
            Preview();
        }
        void Choose()
        {
            if(!Current()){Filter();return;}
            if(apply.IsEnabled&&list.SelectedItem is Choice selected&&shown.Contains(selected)&&input.Items.OfType<Choice>().Any(c=>c.Id==selected.Id))
                dialog.Close(selected.Id);
        }
        apply.Click+=(_,_)=>Choose();cancel.Click+=(_,_)=>dialog.Close(null);
        list.SelectionChanged+=(_,_)=>{if(!filtering)Preview();};
        search.PropertyChanged+=(_,change)=>{if(change.Property==TextBox.TextProperty)Filter();};
        list.DoubleTapped+=(_,_)=>Choose();
        dialog.KeyDown+=(_,key)=>{if(key.Key==Key.Escape){dialog.Close(null);key.Handled=true;}};
        var head=new StackPanel{Spacing=4,Children={Label(T("GraphTargetSearchHelp")),search,result}};
        var body=new Grid{ColumnDefinitions=new("3*,2*"),ColumnSpacing=10};
        body.Children.Add(list);
        var review=new ScrollViewer{Content=StudioSurface(details)};Grid.SetColumn(review,1);body.Children.Add(review);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
            Spacing=8,Children={cancel,apply}};
        var layout=new Grid{RowDefinitions=new("Auto,*,Auto"),Margin=new Thickness(12),RowSpacing=10};
        layout.Children.Add(head);Grid.SetRow(body,1);layout.Children.Add(body);Grid.SetRow(footer,2);layout.Children.Add(footer);
        dialog.Content=layout;Filter();dialog.Opened+=(_,_)=>search.Focus();
        return await dialog.ShowDialog<Guid?>(this);
    }
}
