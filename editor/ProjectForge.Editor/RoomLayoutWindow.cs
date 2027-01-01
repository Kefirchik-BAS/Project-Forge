using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Draft a real level perimeter. The preview and application share exactly the same wall rectangles.</summary>
internal sealed class RoomLayoutWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal RoomLayoutWindow(double centerX,double centerY,ForgeSceneEntity[] existing,RoomLayoutTemplateStore? templateStore=null)
    {
        Title=T("RoomLayoutTitle");Width=1040;Height=730;MinWidth=780;MinHeight=510;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        TextBox Input(string name,double value)=>new(){Name=name,Text=value.ToString("0.########",CultureInfo.InvariantCulture),MaxLength=24};
        var cx=Input("RoomLayoutX",centerX);var cy=Input("RoomLayoutY",centerY);
        var width=Input("RoomLayoutWidth",320);var height=Input("RoomLayoutHeight",240);var thickness=Input("RoomLayoutThickness",24);
        var columns=new ComboBox{Name="RoomLayoutColumns",ItemsSource=Enumerable.Range(1,4).ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var rows=new ComboBox{Name="RoomLayoutRows",ItemsSource=Enumerable.Range(1,4).ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var innerDoor=Input("RoomLayoutInnerDoorWidth",64);
        var materials=RoomLayoutPlan.Materials();
        var material=new ComboBox{Name="RoomLayoutMaterial",HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=0,ItemsSource=materials.Select(shape=>T(PrototypeShapeAsset.NameKey(shape))).ToArray()};
        var floorMaterials=RoomLayoutPlan.FloorMaterials();
        var floor=new ComboBox{Name="RoomLayoutFloorMaterial",HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=0,
            ItemsSource=new[]{T("RoomLayoutNoFloor")}.Concat(floorMaterials.Select(shape=>T(PrototypeShapeAsset.NameKey(shape)))).ToArray()};
        var sides=new[]{RoomOpening.Top,RoomOpening.Right,RoomOpening.Bottom,RoomOpening.Left};
        var doors=sides.Select(side=>(Side:side,Enabled:new CheckBox{Name="RoomLayout"+side+"Enabled",Content=T("RoomLayout"+side),IsChecked=side==RoomOpening.Bottom},
            Width:Input("RoomLayout"+side+"Width",64),Offset:Input("RoomLayout"+side+"Offset",0))).ToArray();
        var form=new StackPanel{Spacing=5};
        bool filling=false;
        var presets=Enum.GetValues<RoomLayoutPresetKind>();
        var preset=new ComboBox{Name="RoomLayoutPreset",HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=0,ItemsSource=presets.Select(kind=>T("RoomLayoutPreset"+kind)).ToArray()};
        var usePreset=new Button{Name="RoomLayoutUsePreset",Content=T("RoomLayoutUsePreset")};
        ToolTip.SetTip(usePreset,T("RoomLayoutPresetHelp"));
        var presetPanel=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=5,Children={preset}};
        Grid.SetColumn(usePreset,1);presetPanel.Children.Add(usePreset);
        form.Children.Add(new TextBlock{Text=T("RoomLayoutPresetLabel"),FontWeight=FontWeight.SemiBold});
        form.Children.Add(presetPanel);
        var savedPlans=new ComboBox{Name="RoomLayoutSavedPlans",HorizontalAlignment=HorizontalAlignment.Stretch,
            PlaceholderText=T("RoomLayoutTemplateChoose"),
            ItemTemplate=new FuncDataTemplate<RoomLayoutTemplate>((item,_)=>item is null?null:new TextBlock{Text=item.Name,TextTrimming=TextTrimming.CharacterEllipsis})};
        var savedName=new TextBox{Name="RoomLayoutSavedName",PlaceholderText=T("RoomLayoutTemplateName"),MaxLength=RoomLayoutTemplateStore.MaxName};
        var savedUse=new Button{Name="RoomLayoutSavedUse",Content=T("RoomLayoutTemplateUse")};
        var savedSave=new Button{Name="RoomLayoutSavedSave",Content=T("RoomLayoutTemplateSave")};
        var savedRemove=new Button{Name="RoomLayoutSavedRemove",Content=T("RoomLayoutTemplateRemove")};
        var savedStatus=new TextBlock{Name="RoomLayoutSavedStatus",TextWrapping=TextWrapping.Wrap,FontSize=11};
        var savedNameHint=new TextBlock{Name="RoomLayoutSavedNameHint",TextWrapping=TextWrapping.Wrap,FontSize=11,IsVisible=false};
        RoomLayoutTemplateSnapshot? templates=null;
        if(templateStore is not null)
        {
            try{templates=templateStore.Read();if(templates.Items.Count==0)savedStatus.Text=T("RoomLayoutTemplateEmpty");}
            catch(Exception error) when(TemplateInputError(error)){savedStatus.Text=T("RoomLayoutTemplateInvalid");}
        }
        else savedStatus.Text=T("RoomLayoutTemplateUnavailable");
        var savedListRow=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=5,Children={savedPlans}};
        Grid.SetColumn(savedUse,1);savedListRow.Children.Add(savedUse);
        var savedNameRow=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=5,Children={savedName}};
        Grid.SetColumn(savedSave,1);savedNameRow.Children.Add(savedSave);
        var savedForm=new StackPanel{Spacing=5,Children={new TextBlock{Text=T("RoomLayoutTemplateList"),FontWeight=FontWeight.SemiBold},savedListRow,savedNameRow,savedNameHint,savedRemove,
            new TextBlock{Text=T("RoomLayoutTemplateHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11,Opacity=.85},savedStatus}};
        form.Children.Add(new Expander{Name="RoomLayoutSavedExpander",Header=T("RoomLayoutTemplateTitle"),Content=savedForm,
            IsExpanded=false,HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch});
        Control Row(string key,Control input)
        {
            var panel=new Grid{ColumnDefinitions=new("145,*"),ColumnSpacing=7};
            panel.Children.Add(new TextBlock{Text=T(key),TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center});
            Grid.SetColumn(input,1);panel.Children.Add(input);form.Children.Add(panel);return panel;
        }
        Row("GroupFormationCenterX",cx);Row("GroupFormationCenterY",cy);
        Row("RoomLayoutInnerWidth",width);Row("RoomLayoutInnerHeight",height);Row("RoomLayoutWallThickness",thickness);
        ToolTip.SetTip(columns,T("RoomLayoutGridColumns"));ToolTip.SetTip(rows,T("RoomLayoutGridRows"));
        Avalonia.Automation.AutomationProperties.SetName(columns,T("RoomLayoutGridColumns"));
        Avalonia.Automation.AutomationProperties.SetName(rows,T("RoomLayoutGridRows"));
        var counts=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=6,Children={columns}};
        Grid.SetColumn(rows,1);counts.Children.Add(rows);
        var gridInputs=new Grid{ColumnDefinitions=new("145,*"),RowDefinitions=new("Auto,Auto"),ColumnSpacing=7,RowSpacing=5};
        gridInputs.Children.Add(new TextBlock{Text=T("RoomLayoutGridCounts"),TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center});
        Grid.SetColumn(counts,1);gridInputs.Children.Add(counts);
        var innerLabel=new TextBlock{Text=T("RoomLayoutInnerDoorLabel"),TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
        Grid.SetRow(innerLabel,1);gridInputs.Children.Add(innerLabel);
        Grid.SetRow(innerDoor,1);Grid.SetColumn(innerDoor,1);gridInputs.Children.Add(innerDoor);
        int roomMask=1,maskColumns=1,maskRows=1;
        var roomCells=new Grid{Name="RoomLayoutCells",ColumnSpacing=4,RowSpacing=4};
        var allRooms=new Button{Name="RoomLayoutAllRooms",Content=T("RoomLayoutAllRooms"),HorizontalAlignment=HorizontalAlignment.Stretch};
        var maskHelp=new TextBlock{Text=T("RoomLayoutMaskHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11,Opacity=.85};
        var gridOptions=new StackPanel{Spacing=5,Children={gridInputs,
            new TextBlock{Text=T("RoomLayoutGridHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11,Opacity=.85},
            new TextBlock{Text=T("RoomLayoutMaskLabel"),FontWeight=FontWeight.SemiBold},roomCells,allRooms,maskHelp}};
        void BuildRoomCells(int? mask=null)
        {
            int cols=columns.SelectedIndex+1,lines=rows.SelectedIndex+1;
            if(cols<1||lines<1)return;
            roomMask=mask??((1<<(cols*lines))-1);maskColumns=cols;maskRows=lines;
            roomCells.Children.Clear();
            roomCells.ColumnDefinitions=new(string.Join(",",Enumerable.Repeat("*",cols)));
            roomCells.RowDefinitions=new(string.Join(",",Enumerable.Repeat("Auto",lines)));
            for(int j=0;j<lines;j++)for(int i=0;i<cols;i++)
            {
                int bit=1<<(j*cols+i);
                var cell=new CheckBox{Name="RoomLayoutCell"+i+"_"+j,Content=(j*cols+i+1).ToString(),
                    IsChecked=(roomMask&bit)!=0,HorizontalAlignment=HorizontalAlignment.Stretch};
                Avalonia.Automation.AutomationProperties.SetName(cell,EditorLocalization.Format("RoomLayoutMaskCell",i+1,j+1));
                ToolTip.SetTip(cell,EditorLocalization.Format("RoomLayoutMaskCell",i+1,j+1));
                cell.IsCheckedChanged+=(_,_)=>Review();
                Grid.SetColumn(cell,i);Grid.SetRow(cell,j);roomCells.Children.Add(cell);
            }
        }
        var gridExpander=new Expander{Name="RoomLayoutGridOptions",Header=T("RoomLayoutGridOptions"),Content=gridOptions,
            IsExpanded=false,HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        form.Children.Add(gridExpander);
        var wallImage=new Image{Name="RoomLayoutWallMaterialPreview",Width=36,Height=36,Stretch=Stretch.Uniform};
        var floorImage=new Image{Name="RoomLayoutFloorMaterialPreview",Width=36,Height=36,Stretch=Stretch.Uniform};
        Bitmap? wallBitmap=null,floorBitmap=null;
        Action<Bitmap?,Bitmap?>? materialPreviewChanged=null;
        Control MaterialRow(ComboBox picker,Image image)
        {
            var grid=new Grid{ColumnDefinitions=new("*,38"),ColumnSpacing=5,Children={picker}};
            Grid.SetColumn(image,1);grid.Children.Add(image);return grid;
        }
        Bitmap? Thumbnail(PrototypeShape? shape,Image image,Bitmap? prior)
        {
            image.Source=null;prior?.Dispose();
            if(shape is null)return null;
            try
            {
                using var png=PrototypeShapeAsset.Encode(shape.Value);
                using var stream=new MemoryStream(png.ToArray());
                var bitmap=new Bitmap(stream);image.Source=bitmap;return bitmap;
            }
            catch(Exception){return null;}
        }
        void RefreshMaterials()
        {
            // Clear preview references before releasing the old thumbnail owners.
            materialPreviewChanged?.Invoke(null,null);
            wallBitmap=Thumbnail(material.SelectedIndex>=0?materials[material.SelectedIndex]:null,wallImage,wallBitmap);
            floorBitmap=Thumbnail(floor.SelectedIndex>0?floorMaterials[floor.SelectedIndex-1]:null,floorImage,floorBitmap);
            materialPreviewChanged?.Invoke(wallBitmap,floorBitmap);
        }
        Row("RoomLayoutMaterialLabel",MaterialRow(material,wallImage));Row("RoomLayoutFloorMaterialLabel",MaterialRow(floor,floorImage));
        form.Children.Add(new TextBlock{Text=T("RoomLayoutOpenings"),FontWeight=FontWeight.SemiBold,Margin=new Thickness(0,6,0,0)});
        var doorGrid=new Grid{ColumnDefinitions=new("*,82,82"),RowDefinitions=new("Auto,Auto,Auto,Auto,Auto"),ColumnSpacing=5,RowSpacing=4};
        void DoorCell(Control control,int row,int column)
        {Grid.SetRow(control,row);Grid.SetColumn(control,column);doorGrid.Children.Add(control);}
        DoorCell(new TextBlock{Text=T("RoomLayoutDoorSide"),FontSize=11},0,0);
        DoorCell(new TextBlock{Text=T("RoomLayoutDoorWidthShort"),FontSize=11},0,1);
        DoorCell(new TextBlock{Text=T("RoomLayoutDoorOffsetShort"),FontSize=11},0,2);
        for(int i=0;i<doors.Length;i++)
        {
            DoorCell(doors[i].Enabled,i+1,0);DoorCell(doors[i].Width,i+1,1);DoorCell(doors[i].Offset,i+1,2);
        }
        form.Children.Add(doorGrid);
        form.Children.Add(new TextBlock{Text=T("RoomLayoutDoorHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11,Opacity=.85});
        var reset=new Button{Content=T("RoomLayoutResetCenter")};form.Children.Add(reset);
        var report=new TextBlock{Name="RoomLayoutReport",TextWrapping=TextWrapping.Wrap,FontSize=12};
        var list=new ListBox{Name="RoomLayoutWalls"};
        var origins=existing.Select(ForgeSceneTransform2D.Read).Where(p=>double.IsFinite(p.PositionX)&&double.IsFinite(p.PositionY))
            .Select(p=>new Point(p.PositionX,p.PositionY)).ToArray();
        var preview=new RoomSample{Name="RoomLayoutPreview",MinHeight=130,ClipToBounds=true,Origins=origins};
        materialPreviewChanged=preview.SetMaterials;
        var showMaterials=new CheckBox{Name="RoomLayoutShowMaterials",Content=T("RoomLayoutShowMaterials"),IsChecked=true};
        ToolTip.SetTip(showMaterials,T("RoomLayoutShowMaterialsHelp"));
        showMaterials.IsCheckedChanged+=(_,_)=>preview.ShowMaterials=showMaterials.IsChecked==true;
        var collisionPreview=new RoomCollisionPreview(existing);
        var collisionReport=new TextBlock{Name="RoomLayoutCollisionReport",FontSize=12,TextWrapping=TextWrapping.Wrap};
        var showContours=new CheckBox{Name="RoomLayoutShowColliderContours",Content=T("RoomLayoutShowColliderContours"),IsChecked=true};
        ToolTip.SetTip(showContours,T("RoomLayoutColliderHelp"));
        showContours.IsCheckedChanged+=(_,_)=>preview.ShowContours=showContours.IsChecked==true;
        var apply=new Button{Name="RoomLayoutApply",Content=T("RoomLayoutApply"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Name="RoomLayoutCancel",Content=T("Cancel"),IsCancel=true};
        RoomLayoutReview? current=null;
        void TemplateButtons()
        {
            var name=RoomLayoutTemplateStore.ValidName(savedName.Text);
            savedUse.IsEnabled=savedRemove.IsEnabled=templates is not null&&savedPlans.SelectedItem is RoomLayoutTemplate;
            bool duplicate=templates is not null&&name is not null&&templates.Items.Any(item=>string.Equals(item.Name,name,StringComparison.OrdinalIgnoreCase));
            bool full=templates is not null&&templates.Items.Count>=RoomLayoutTemplateStore.TotalLimit;
            savedSave.IsEnabled=templates is not null&&current is {CanApply:true}&&name is not null&&!full&&!duplicate;
            savedNameHint.Text=duplicate?T("RoomLayoutTemplateDuplicate"):full?T("RoomLayoutTemplateFull"):"";
            savedNameHint.IsVisible=duplicate||full;
            savedName.IsEnabled=templates is not null;
        }
        void RefreshTemplates(Guid? selected=null)
        {
            var rows=templates?.Items.ToArray()??[];
            savedPlans.ItemsSource=rows;
            savedPlans.SelectedIndex=Array.FindIndex(rows,item=>item.Id==selected);
            TemplateButtons();
        }
        void TemplateFailure(Exception error){savedStatus.Text=error.Message;templates=null;RefreshTemplates();}
        savedName.TextChanged+=(_,_)=>TemplateButtons();savedPlans.SelectionChanged+=(_,_)=>TemplateButtons();
        RefreshTemplates();
        list.ItemTemplate=new FuncDataTemplate<object>((part,_)=>
        {
            (string Label,Rect Bounds)? item=part switch
            {
                RoomWall wall=>(EditorLocalization.Format("RoomLayoutWallLabel",T(wall.Side),wall.Segment,wall.Bounds.Width,wall.Bounds.Height),wall.Bounds),
                RoomFloor tile=>(EditorLocalization.Format("RoomLayoutFloorPiece",tile.Segment,tile.Bounds.Width,tile.Bounds.Height),tile.Bounds),
                _=>null
            };
            if(item is not {} info)return null;
            return new StackPanel{Margin=new Thickness(3),Spacing=2,Children={
                new TextBlock{Text=info.Label,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=EditorLocalization.Format("RoomLayoutWallPosition",info.Bounds.Center.X,info.Bounds.Center.Y),FontSize=11}}};
        });
        static bool Read(TextBox input,out double number)=>double.TryParse(input.Text?.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out number)&&double.IsFinite(number);
        void Review()
        {
            if(filling)return;
            current=null;apply.IsEnabled=false;TemplateButtons();report.Text=T("RoomLayoutDimensionsInvalid");preview.Review=null;preview.Collisions=null;collisionReport.Text="";list.ItemsSource=Array.Empty<object>();
            foreach(var door in doors)door.Width.IsEnabled=door.Offset.IsEnabled=door.Enabled.IsChecked==true;
            int gridColumns=columns.SelectedIndex+1,gridRows=rows.SelectedIndex+1;
            innerDoor.IsEnabled=gridColumns>1||gridRows>1;
            if(gridColumns<1||gridRows<1)return;
            if(gridColumns!=maskColumns||gridRows!=maskRows)BuildRoomCells();
            // Read the current controls even if a selection event has not yet been delivered.
            roomMask=0;
            foreach(var cell in roomCells.Children.OfType<CheckBox>())
                if(cell.IsChecked==true)roomMask|=1<<(Grid.GetRow(cell)*gridColumns+Grid.GetColumn(cell));
            double innerGap=64;
            if(innerDoor.IsEnabled&&!Read(innerDoor,out innerGap)){report.Text=T("RoomLayoutInnerOpeningInvalid");return;}
            if(material.SelectedIndex<0||floor.SelectedIndex<0||!Read(cx,out double x)||!Read(cy,out double y)||!Read(width,out double w)||!Read(height,out double h)||!Read(thickness,out double t))return;
            var openings=new List<RoomOpeningSpec>();
            foreach(var door in doors.Where(d=>d.Enabled.IsChecked==true))
            {
                if(!Read(door.Width,out double gap)||!Read(door.Offset,out double offset)){report.Text=T("RoomLayoutOpeningInvalid");return;}
                openings.Add(new(door.Side,gap,offset));
            }
            var primary=openings.FirstOrDefault();
            current=RoomLayoutPlan.Review(new(x,y,w,h,t,primary?.Side??RoomOpening.None,primary?.Width??64,primary?.Offset??0,
                materials[material.SelectedIndex],openings.Skip(1).ToArray(),floor.SelectedIndex==0?null:floorMaterials[floor.SelectedIndex-1],gridColumns,gridRows,innerGap,roomMask==((1<<(gridColumns*gridRows))-1)?null:roomMask),existing.Length);
            if(!current.CanApply){report.Text=T(current.Error!);return;}
            preview.Review=current;list.ItemsSource=current.Walls.Cast<object>().Concat(current.Floors).ToArray();list.SelectedIndex=0;
            double totalWidth=current.Request.InteriorWidth,totalHeight=current.Request.InteriorHeight;
            var area=new Rect(x-totalWidth/2-t,y-totalHeight/2-t,totalWidth+2*t,totalHeight+2*t);
            var plannedWalls=current.Walls;
            var reviewed=current;
            int visible=origins.Count(point=>reviewed.Request.RoomMask is null?area.Contains(point):
                plannedWalls.Any(wall=>wall.Bounds.Contains(point))||reviewed.Floors.Any(tile=>tile.Bounds.Contains(point))||
                Enumerable.Range(0,gridColumns*gridRows).Any(i=>reviewed.Request.RoomAt(i%gridColumns,i/gridColumns)&&reviewed.Request.RoomBounds(i%gridColumns,i/gridColumns).Contains(point)));
            int overlap=origins.Count(point=>plannedWalls.Any(wall=>wall.Bounds.Contains(point)));
            report.Text=EditorLocalization.Format("RoomLayoutSummaryComplete",current.Walls.Length,current.Floors.Length,openings.Count,totalWidth+2*t,totalHeight+2*t)+" · "+
                EditorLocalization.Format("RoomLayoutExisting",visible,overlap);
            if(gridColumns>1||gridRows>1)report.Text+=" · "+EditorLocalization.Format("RoomLayoutGridSummary",gridColumns,gridRows,innerGap)+
                " · "+EditorLocalization.Format("RoomLayoutRoomCount",current.Request.RoomCount);
            var collisions=collisionPreview.Inspect(current);preview.Collisions=collisions;
            collisionReport.Text=EditorLocalization.Format("RoomLayoutColliderSummary",collisions.Colliders.Count,collisions.Walls.Count)+
                (collisions.MaskOverlaps>0?" · "+EditorLocalization.Format("RoomLayoutColliderMasks",collisions.MaskOverlaps):"");
            collisionReport.Foreground=Brush.Parse(collisions.Colliders.Count>0?"#F4A69B":"#9FC8B7");
            apply.IsEnabled=true;TemplateButtons();
        }
        foreach(var input in new[]{cx,cy,width,height,thickness,innerDoor}.Concat(doors.SelectMany(door=>new[]{door.Width,door.Offset})))input.TextChanged+=(_,_)=>Review();
        foreach(var door in doors)door.Enabled.IsCheckedChanged+=(_,_)=>Review();
        columns.SelectionChanged+=(_,_)=>Review();rows.SelectionChanged+=(_,_)=>Review();
        allRooms.Click+=(_,_)=>{BuildRoomCells();Review();};
        material.SelectionChanged+=(_,_)=>{RefreshMaterials();Review();};floor.SelectionChanged+=(_,_)=>{RefreshMaterials();Review();};list.SelectionChanged+=(_,_)=>preview.Selected=list.SelectedItem;
        void FillDesign(RoomLayoutPreset ready,PrototypeShape? wallMaterial=null,PrototypeShape? floorMaterial=null,bool fillMaterials=false)
        {
            filling=true;
            try
            {
                static string Number(double value)=>value.ToString("R",CultureInfo.InvariantCulture);
                width.Text=Number(ready.Width);height.Text=Number(ready.Height);thickness.Text=Number(ready.Thickness);
                columns.SelectedIndex=ready.Columns-1;rows.SelectedIndex=ready.Rows-1;innerDoor.Text=Number(ready.InnerDoorWidth);
                gridExpander.IsExpanded=ready.Columns>1||ready.Rows>1;
                BuildRoomCells(ready.RoomMask);
                if(fillMaterials){material.SelectedIndex=Array.IndexOf(materials,wallMaterial!.Value);floor.SelectedIndex=floorMaterial is {} fm?Array.IndexOf(floorMaterials,fm)+1:0;}
                foreach(var door in doors)
                {
                    var opening=ready.Openings.FirstOrDefault(x=>x.Side==door.Side);
                    door.Enabled.IsChecked=opening is not null;
                    door.Width.Text=Number(opening?.Width??64);door.Offset.Text=Number(opening?.Offset??0);
                }
            }
            finally{filling=false;}
            Review();
        }
        usePreset.Click+=(_,_)=>{if(preset.SelectedIndex>=0)FillDesign(RoomLayoutPlan.Preset(presets[preset.SelectedIndex]));};
        savedUse.Click+=(_,_)=>{
            if(templateStore is null||templates is null||savedPlans.SelectedItem is not RoomLayoutTemplate chosen)return;
            try
            {
                var latest=templateStore.Read();
                if(latest.Digest!=templates.Digest||latest.Items.FirstOrDefault(item=>item.Id==chosen.Id) is not {} actual)
                    throw new InvalidDataException(T("RoomLayoutTemplateChanged"));
                var request=actual.Request;
                var openings=(request.Opening==RoomOpening.None?Array.Empty<RoomOpeningSpec>():new[]{new RoomOpeningSpec(request.Opening,request.DoorWidth,request.DoorOffset)})
                    .Concat(request.AdditionalOpenings??[]).ToArray();
                FillDesign(new RoomLayoutPreset(request.Width,request.Height,request.Thickness,openings,request.Columns,request.Rows,
                    request.InnerDoorWidth,request.RoomMask),request.Material,request.FloorMaterial,true);
                savedStatus.Text=EditorLocalization.Format("RoomLayoutTemplateLoaded",actual.Name);
            }
            catch(Exception error) when(TemplateInputError(error)){TemplateFailure(error);}
        };
        savedSave.Click+=(_,_)=>{
            Review();
            if(templateStore is null||templates is null||current is not {CanApply:true} approved||
                RoomLayoutTemplateStore.ValidName(savedName.Text) is not {} name||!savedSave.IsEnabled)return;
            try
            {
                var template=new RoomLayoutTemplate(Guid.NewGuid(),name,approved.Request with{X=0,Y=0});
                templates=templateStore.Add(templates,template);savedName.Text="";RefreshTemplates(template.Id);
                savedStatus.Text=EditorLocalization.Format("RoomLayoutTemplateSaved",name);
            }
            catch(Exception error) when(TemplateInputError(error)){TemplateFailure(error);}
        };
        savedRemove.Click+=(_,_)=>{
            if(templateStore is null||templates is null||savedPlans.SelectedItem is not RoomLayoutTemplate chosen)return;
            try{templates=templateStore.Remove(templates,chosen);RefreshTemplates();savedStatus.Text=EditorLocalization.Format("RoomLayoutTemplateRemoved",chosen.Name);}
            catch(Exception error) when(TemplateInputError(error)){TemplateFailure(error);}
        };
        reset.Click+=(_,_)=>{cx.Text=centerX.ToString("0.########",CultureInfo.InvariantCulture);cy.Text=centerY.ToString("0.########",CultureInfo.InvariantCulture);};
        cancel.Click+=(_,_)=>Close(null);apply.Click+=(_,_)=>{Review();if(current is {CanApply:true} approved)Close(approved);};
        var main=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("342,6,*"),RowSpacing=8,ColumnSpacing=6};
        var header=new TextBlock{Text=T("RoomLayoutHelp"),TextWrapping=TextWrapping.Wrap};
        Grid.SetColumnSpan(header,3);main.Children.Add(header);
        var left=StudioDialog.Section(T("RoomLayoutSettings"),new ScrollViewer{Content=form});Grid.SetRow(left,1);main.Children.Add(left);
        StudioDialog.Divider(main,1,1,"RoomLayoutDivider");
        var previewToggles=new WrapPanel{Orientation=Orientation.Horizontal,Children={showContours,showMaterials}};
        showContours.Margin=new Thickness(0,0,12,0);
        var diagnostics=new StackPanel{Spacing=3,Children={report,collisionReport,previewToggles}};
        var right=new Grid{RowDefinitions=new("Auto,1.3*,*"),RowSpacing=6,Children={diagnostics}};
        Grid.SetRow(preview,1);right.Children.Add(preview);Grid.SetRow(list,2);right.Children.Add(list);
        var review=StudioDialog.Section(T("RoomLayoutPreviewHeading"),right);Grid.SetColumn(review,2);Grid.SetRow(review,1);main.Children.Add(review);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);main.Children.Add(footer);Content=main;BuildRoomCells();RefreshMaterials();Review();
        Closed+=(_,_)=>{preview.SetMaterials(null,null);wallImage.Source=floorImage.Source=null;wallBitmap?.Dispose();floorBitmap?.Dispose();};
    }
    /// <summary>Keep invalid local preference data separate from room geometry authoring.</summary>
    private static bool TemplateInputError(Exception error)=>error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    /// <summary>Render the exact room interior and independent wall rectangles, including the actual open doorway.</summary>
    private sealed class RoomSample:Control
    {
        private RoomLayoutReview? _review;private object? _selected;private RoomCollisionReview? _collisions;
        private bool _showContours=true,_showMaterials=true;private Bitmap? _wall,_floor;
        internal bool ShowMaterials{get=>_showMaterials;set{_showMaterials=value;InvalidateVisual();}}
        /// <summary>Borrow the dialog-owned thumbnails; the source sprite is stretched exactly to the reviewed segment rectangle.</summary>
        internal void SetMaterials(Bitmap? wall,Bitmap? floor)
        {_wall=wall;_floor=floor;InvalidateVisual();}
        internal RoomCollisionReview? Collisions{get=>_collisions;set{_collisions=value;InvalidateVisual();}}
        internal bool ShowContours{get=>_showContours;set{_showContours=value;InvalidateVisual();}}
        internal Point[] Origins{get;init;}=[];
        internal RoomLayoutReview? Review{get=>_review;set{_review=value;InvalidateVisual();}}
        internal object? Selected{get=>_selected;set{_selected=value;InvalidateVisual();}}
        public override void Render(DrawingContext context)
        {
            base.Render(context);context.DrawRectangle(Brush.Parse("#171C25"),null,new Rect(Bounds.Size));
            if(_review is not {CanApply:true} review||Bounds.Width<36||Bounds.Height<36)return;
            var r=review.Request;double w=r.InteriorWidth,h=r.InteriorHeight;
            double scale=Math.Min((Bounds.Width-30)/(w+2*r.Thickness),(Bounds.Height-30)/(h+2*r.Thickness));
            Rect Map(Rect world)=>new((world.X-r.X)*scale+Bounds.Width/2,(world.Y-r.Y)*scale+Bounds.Height/2,
                world.Width*scale,world.Height*scale);
            if(r.RoomMask is null)context.DrawRectangle(Brush.Parse("#293242"),null,Map(new Rect(r.X-w/2,r.Y-h/2,w,h)));
            else for(int j=0;j<r.Rows;j++)for(int i=0;i<r.Columns;i++)
            {
                if(!r.RoomAt(i,j))continue;
                var cell=r.RoomBounds(i,j);
                context.DrawRectangle(Brush.Parse("#293242"),null,Map(new Rect(cell.X-r.Thickness/2,cell.Y-r.Thickness/2,
                    cell.Width+r.Thickness,cell.Height+r.Thickness)));
            }
            foreach(var tile in review.Floors)
            {
                bool active=Equals(tile,_selected);var bounds=Map(tile.Bounds);
                if(_showMaterials&&_floor is {} texture)
                {
                    context.DrawImage(texture,new Rect(texture.Size),bounds);
                    if(active)context.DrawRectangle(Brush.Parse("#60549FB9"),null,bounds);
                    context.DrawRectangle(null,new Pen(Brush.Parse(active?"#8EE2F5":"#567687"),active?2:.8),bounds);
                }
                else context.DrawRectangle(Brush.Parse(active?"#547B91":"#385465"),new Pen(Brush.Parse(active?"#8EE2F5":"#567687"),active?2:1),bounds);
            }
            foreach(var wall in review.Walls)
            {
                bool active=Equals(wall,_selected),overlap=_showContours&&_collisions?.Walls.Contains(wall)==true;
                var bounds=Map(wall.Bounds);var pen=new Pen(Brush.Parse(overlap?"#FFB1A5":"#FFC879"),active?2:1);
                if(_showMaterials&&_wall is {} texture)
                {
                    context.DrawImage(texture,new Rect(texture.Size),bounds);
                    if(overlap||active)context.DrawRectangle(Brush.Parse(overlap?"#90D85F52":"#40F5C47C"),null,bounds);
                    context.DrawRectangle(null,pen,bounds);
                }
                else context.DrawRectangle(Brush.Parse(overlap?(active?"#D98779":"#9E514A"):(active?"#F5C47C":"#996E38")),pen,bounds);
            }
            if(_showContours&&_collisions is {} diagnostics)
            {
                Point Screen(Vector point)=>new((point.X-r.X)*scale+Bounds.Width/2,(point.Y-r.Y)*scale+Bounds.Height/2);
                foreach(var outline in diagnostics.Visible)
                {
                    var box=outline.Box;var u=box.U*box.HalfX;var v=box.V*box.HalfY;
                    var a=Screen(box.Center-u-v);var b=Screen(box.Center+u-v);
                    var c=Screen(box.Center+u+v);var d=Screen(box.Center-u+v);
                    var pen=new Pen(Brush.Parse(diagnostics.Colliders.Contains(outline.EntityId)?"#FFB1A5":outline.MaskEnvelope?"#D4BCF5":"#69DBE8"),1.5);
                    context.DrawLine(pen,a,b);context.DrawLine(pen,b,c);context.DrawLine(pen,c,d);context.DrawLine(pen,d,a);
                }
            }
            var area=new Rect(r.X-w/2-r.Thickness,r.Y-h/2-r.Thickness,w+2*r.Thickness,h+2*r.Thickness);
            foreach(var origin in Origins.Where(point=>area.Contains(point)))
            {
                bool onWall=review.Walls.Any(wall=>wall.Bounds.Contains(origin));
                Point p=new((origin.X-r.X)*scale+Bounds.Width/2,(origin.Y-r.Y)*scale+Bounds.Height/2);
                context.DrawEllipse(onWall?Brush.Parse("#F28B82"):Brush.Parse("#69DBE8"),new Pen(Brushes.White,1),p,3.8,3.8);
            }
        }
    }
}
