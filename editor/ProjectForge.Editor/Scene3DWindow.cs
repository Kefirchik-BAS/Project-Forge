using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

/// <summary>Edits a private 3D draft; only Apply returns a new scene snapshot.</summary>
internal sealed class Scene3DWindow : Window
{
    private readonly ForgeSceneManifest _source;
    private readonly List<ScenePrimitive3D> _draft;
    private readonly ListBox _list = new() { Name="Scene3DObjects", MinHeight=120,MaxHeight=180 };
    private readonly TextBox _search = new() { Name="Scene3DSearch", MaxLength=96 };
    private readonly TextBlock _count = new() { Name="Scene3DObjectCount" };
    private readonly TextBox _name = new() { Name="Scene3DName", MaxLength=80 };
    private readonly CheckBox _enabled = new() { Name="Scene3DEnabled" };
    private readonly TextBox[] _numbers = Enumerable.Range(0,12).Select(i=>new TextBox { Name="Scene3DNumber"+i }).ToArray();
    private readonly TextBox _controlSpeed = new() { Name="Scene3DControlSpeed" };
    private readonly Button _characterToggle=new(){Name="Scene3DCharacterToggle"};
    private readonly StackPanel _characterFields=new(){Spacing=4};
    private readonly CheckBox _characterCameraRelative=new(){Name="Scene3DCharacterCameraRelative"};
    private readonly TextBox _characterWalk=new(){Name="Scene3DCharacterWalk"},_characterJump=new(){Name="Scene3DCharacterJump"},
        _characterAcceleration=new(){Name="Scene3DCharacterAcceleration"},_characterBraking=new(){Name="Scene3DCharacterBraking"},
        _characterBuffer=new(){Name="Scene3DCharacterBuffer"},_characterCoyote=new(){Name="Scene3DCharacterCoyote"};
    private readonly ComboBox _bodyMode = new() {Name="Scene3DBodyMode"};
    private readonly StackPanel _bodyFields = new() {Spacing=4};
    private readonly StackPanel _rotationLockFields = new() {Spacing=4};
    private readonly Button _jointEdit=new(){Name="Scene3DJointEdit"};
    private readonly TextBlock _jointSummary=new(){Name="Scene3DJointSummary",TextWrapping=TextWrapping.Wrap};
    private readonly CheckBox _sensor=new(){Name="Scene3DBodySensor"};
    private readonly ComboBox _collisionLayer=new(){Name="Scene3DBodyCollisionLayer"};
    private readonly CheckBox[] _collisionMask=Enumerable.Range(0,8).Select(i=>new CheckBox
        {Name="Scene3DBodyCollisionMask"+i,Content=(i+1).ToString(CultureInfo.InvariantCulture)}).ToArray();
    private readonly CheckBox[] _rotationLocks = "XYZ".Select(c=>new CheckBox {Name="Scene3DBodyLock"+c,Content=c.ToString()}).ToArray();
    private readonly TextBox[] _bodyNumbers = Enumerable.Range(0,16).Select(i=>new TextBox {Name="Scene3DBodyNumber"+i}).ToArray();
    private readonly TextBox _rgb = new() { Name="Scene3DColor", MaxLength=7 };
    private readonly Button _apply = new() { Name="Scene3DApply" };
    private readonly TextBlock _status = new() { TextWrapping=TextWrapping.Wrap, Foreground=Brushes.Orange };
    private readonly Button _focusSelection=new(){Name="Scene3DFocusSelection",Margin=new Thickness(0,0,4,4)};
    private readonly Scene3DCanvas _canvas = new() { Name="Scene3DPreview", ClipToBounds=true, MinHeight=250,Focusable=true };
    private readonly StackPanel _fields = new() { Spacing=6 };
    private bool _refreshing;
    private Guid? _selectedId;
    private string _query="";
    private SceneCamera3D? _camera;
    private SceneLighting3D? _lighting;
    private readonly string _projectDirectory;
    private readonly Scene3DClipboard _clipboard;
    private readonly Guid _clipboardProject;
    private readonly Button _copyToBuffer=new(){Name="Scene3DCopyBuffer"},_pasteBuffer=new(){Name="Scene3DPasteBuffer"};
    private readonly Button _arrayCopies=new(){Name="Scene3DArrayCopies",Margin=new Thickness(0,0,4,4)};
    private readonly TextBlock _clipboardStatus=new(){Name="Scene3DClipboardStatus",TextWrapping=TextWrapping.Wrap};
    private readonly Dictionary<string,ObjTriangle[]> _meshAssets=new(StringComparer.Ordinal);
    private readonly TextBlock _assetStatus=new() { TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Orange };
    private readonly TextBlock _meshPath=new(){Name="Scene3DMeshPath",TextWrapping=TextWrapping.Wrap};
    private readonly Button _replaceMesh=new(){Name="Scene3DReplaceMesh"};
    private bool _importing;
    private readonly CheckBox _moveXZ=new() {Name="Scene3DMoveXZ"};
    private readonly ComboBox _snapXZ=new() {Name="Scene3DMoveSnap",MinWidth=90};
    private readonly ComboBox _plane=new(){Name="Scene3DMovePlane",MinWidth=75};
    private sealed record ObjectDrag(Guid Id,Vector3 Original,Vector3 Anchor,Point Start,SceneProjection3D Projection,PlacementPlane3D Plane,float Snap);
    private ObjectDrag? _objectDrag;
    private bool _dragMoved;
    private const int DraftHistoryLimit=64;
    private readonly List<DraftState> _draftUndo=[],_draftRedo=[];
    private readonly Button _undoDraft=new(){Name="Scene3DUndo"},_redoDraft=new(){Name="Scene3DRedo"};
    private sealed record DraftState(ScenePrimitive3D[] Items,SceneCamera3D? Camera,SceneLighting3D? Lighting,Guid? Selected);
    private DraftState? _dragHistory;
    private TextBox? _historyField;
    private Action? _refreshHistoryCamera;


    /// <summary>Populate draft, primitive toolbar, orbitable preview and live transform inspector.</summary>
    internal Scene3DWindow(ForgeSceneManifest scene,string? projectDirectory=null,Scene3DClipboard? clipboard=null,Guid? projectId=null)
    {
        _clipboard=clipboard??new();_clipboardProject=projectId??Guid.NewGuid();
        _source=scene;_draft=ScenePrimitives3D.Read(scene).ToList();_camera=SceneCamera3D.Read(scene);_canvas.Camera=_camera;_lighting=SceneLighting3D.Read(scene);_canvas.Lighting=_lighting;
        _projectDirectory=projectDirectory??Path.GetDirectoryName(Path.GetDirectoryName(scene.SceneFilePath))??"";
        foreach(var asset in _draft.Select(p=>p.AssetPath).OfType<string>().Distinct(StringComparer.Ordinal))
            try{_meshAssets[asset]=ProjectMeshAssets.Read(_projectDirectory,asset);}
            catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException){}
        _canvas.Assets=_meshAssets;
        Title=T("Scene3D")+" · "+scene.Name;Width=1020;Height=690;MinWidth=720;MinHeight=530;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var cube=Button("Scene3DCube","Scene3DAddCube");cube.Click+=(_,_)=>Add("cube");
        var plane=Button("Scene3DPlane","Scene3DAddPlane");plane.Click+=(_,_)=>Add("plane");
        var sphere=Button("Scene3DSphere","Scene3DAddSphere");sphere.Click+=(_,_)=>Add("sphere");
        var cylinder=Button("Scene3DCylinder","Scene3DAddCylinder");cylinder.Click+=(_,_)=>Add("cylinder");
        var remove=Button("ButtonDelete","Scene3DDelete");remove.Click+=(_,_)=>RemoveSelected();
        var copy=Button("Scene3DCopy","Scene3DCopy");copy.Click+=(_,_)=>Duplicate();
        ToolTip.SetTip(copy,T("Scene3DCopyShortcut"));ToolTip.SetTip(remove,T("Scene3DDeleteShortcut"));
        _arrayCopies.Content=T("Scene3DArrayCopies");ToolTip.SetTip(_arrayCopies,T("Scene3DArrayHelp"));
        _arrayCopies.Click+=async(_,_)=>await OpenArrayCopiesAsync();
        var import=Button("Scene3DImportObj","Scene3DImportObj");
        import.Click+=async(_,_)=>
        {
            if(_importing||_draft.Count>=ScenePrimitives3D.Limit||!CommitFields())return;
            _importing=true;import.IsEnabled=false;
            try
            {
                var files=await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {Title=T("Scene3DImportObj"),AllowMultiple=false,FileTypeFilter=[new FilePickerFileType("Wavefront OBJ") { Patterns=["*.obj"] }]});
                if(files.Count!=1||!IsVisible)return;
                if(!files[0].Path.IsFile)throw new InvalidDataException(T("SpriteImportLocalOnly"));
                AddImportedObj(files[0].Path.LocalPath);
            }
            catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            { _assetStatus.Text=T("Scene3DMeshImportError")+": "+e.Message; }
            finally{_importing=false;import.IsEnabled=true;}
        };
        var library=Button("Scene3DMeshLibrary","Scene3DMeshLibrary");
        library.Click+=async(_,_) =>
        {
            if(_importing||_draft.Count>=ScenePrimitives3D.Limit||!CommitFields())return;
            _importing=true;library.IsEnabled=false;
            try
            {
                string? selected=await new SceneMeshLibraryWindow(_projectDirectory).ShowDialog<string?>(this);
                if(selected is not null&&IsVisible)AddExistingMesh(selected);
            }
            catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            { _assetStatus.Text=T("Scene3DMeshImportError")+": "+e.Message; }
            finally{_importing=false;library.IsEnabled=true;}
        };
        _undoDraft.Content=T("GraphUndo");_redoDraft.Content=T("GraphRedo");
        ToolTip.SetTip(_undoDraft,T("Scene3DUndoHelp")+" (Ctrl+Z)");
        ToolTip.SetTip(_redoDraft,T("Scene3DRedoHelp")+" (Ctrl+Y)");
        _copyToBuffer.Content=T("Scene3DCopyBuffer");_pasteBuffer.Content=T("Scene3DPasteBuffer");
        ToolTip.SetTip(_copyToBuffer,T("Scene3DCopyBufferHelp"));ToolTip.SetTip(_pasteBuffer,T("Scene3DPasteBufferHelp"));
        _copyToBuffer.Click+=(_,_)=>CopyToBuffer();_pasteBuffer.Click+=(_,_)=>PasteBuffer();
        var buttons=new WrapPanel { Children={cube,plane,sphere,cylinder,import,library,copy,_arrayCopies,remove,_undoDraft,_redoDraft,_copyToBuffer,_pasteBuffer} };
        _enabled.Content=T("CheckEnabled");
        _fields.Children.Add(Label(T("LabelName")));_fields.Children.Add(_name);_fields.Children.Add(_enabled);
        _replaceMesh.Content=T("Scene3DReplaceMesh");
        _replaceMesh.Click+=async(_,_)=>
        {
            int index=SelectedDraftIndex();
            if(_importing||index<0||_draft[index].AssetPath is not string path||!CommitFields())return;
            Guid id=_draft[index].Id;_importing=true;_replaceMesh.IsEnabled=false;
            try
            {
                string? selected=await new SceneMeshLibraryWindow(_projectDirectory,path).ShowDialog<string?>(this);
                if(selected is not null&&IsVisible&&_selectedId==id)ReplaceSelectedMesh(selected);
            }
            catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {_assetStatus.Text=T("Scene3DMeshImportError")+": "+e.Message;}
            finally{_importing=false;_replaceMesh.IsEnabled=true;}
        };
        _fields.Children.Add(_meshPath);_fields.Children.Add(_replaceMesh);
        for (int i=0;i<4;i++)
        {
            _fields.Children.Add(Label(T(i switch { 0=>"Scene3DPosition",1=>"Scene3DRotation",2=>"Scene3DScale",_=>"Scene3DAngularVelocity" })));
            var grid=new Grid { ColumnDefinitions=new("*,*,*"),ColumnSpacing=5 };
            for(int j=0;j<3;j++)
            {
                var cell=new StackPanel { Children={Label("XYZ"[j].ToString()),_numbers[i*3+j]} };
                Grid.SetColumn(cell,j);grid.Children.Add(cell);
            }
            _fields.Children.Add(grid);
        }
        _fields.Children.Add(Label(T("Scene3DControlSpeed")));_fields.Children.Add(_controlSpeed);
        _bodyMode.ItemsSource=new[]{"Scene3DBodyNone","Scene3DBodyStaticBox","Scene3DBodyDynamicBox","Scene3DBodyStaticSphere","Scene3DBodyDynamicSphere","Scene3DBodyStaticCylinder","Scene3DBodyDynamicCylinder","Scene3DBodyStaticCapsule","Scene3DBodyDynamicCapsule"}.Select(T).ToArray();
        _fields.Children.Add(Label(T("Scene3DBody")));_fields.Children.Add(_bodyMode);
        _bodyFields.Children.Add(Label(T("Scene3DBodyHelp")));
        _sensor.Content=T("Scene3DBodySensor");
        _bodyFields.Children.Add(_sensor);
        string[] labels=["Scene3DBodyHalfX","Scene3DBodyHalfY","Scene3DBodyHalfZ","Scene3DBodyRadius",
            "Scene3DBodyVX","Scene3DBodyVY","Scene3DBodyVZ","Scene3DBodyDensity","Scene3DBodyFriction","Scene3DBodyRestitution","Scene3DBodyGravity","Scene3DBodyOmegaX","Scene3DBodyOmegaY","Scene3DBodyOmegaZ","Scene3DBodyLinearDamping","Scene3DBodyAngularDamping"];
        for(int i=0;i<labels.Length;i++)
        {
            var row=new Grid {ColumnDefinitions=new("*,100")};
            row.Children.Add(Label(T(labels[i])));Grid.SetColumn(_bodyNumbers[i],1);row.Children.Add(_bodyNumbers[i]);
            _bodyFields.Children.Add(row);
        }
        _rotationLockFields.Children.Add(Label(T("Scene3DBodyRotationLocks")));
        var locks=new WrapPanel();foreach(var checkbox in _rotationLocks)locks.Children.Add(checkbox);
        _rotationLockFields.Children.Add(locks);
        var lockHelp=Label(T("Scene3DBodyRotationLocksHelp"));lockHelp.TextWrapping=TextWrapping.Wrap;
        _rotationLockFields.Children.Add(lockHelp);_bodyFields.Children.Add(_rotationLockFields);
        _bodyFields.Children.Add(Label(T("Scene3DBodyCollisionLayer")));
        _collisionLayer.ItemsSource=Enumerable.Range(1,8).Select(i=>T("Scene3DBodyCollisionCategory")+" "+i).ToArray();
        _bodyFields.Children.Add(_collisionLayer);
        _bodyFields.Children.Add(Label(T("Scene3DBodyCollisionMask")));
        var mask=new WrapPanel();foreach(var checkbox in _collisionMask)mask.Children.Add(checkbox);
        _bodyFields.Children.Add(mask);
        var allLayers=Button("Scene3DBodyCollisionAll","Scene3DBodyCollisionAll");
        var noLayers=Button("Scene3DBodyCollisionNone","Scene3DBodyCollisionNone");
        allLayers.Click+=(_,_)=>SetCollisionMask(255);
        noLayers.Click+=(_,_)=>SetCollisionMask(0);
        _bodyFields.Children.Add(new WrapPanel{Children={allLayers,noLayers}});
        var filterHelp=Label(T("Scene3DBodyCollisionHelp"));filterHelp.TextWrapping=TextWrapping.Wrap;
        _bodyFields.Children.Add(filterHelp);

        _jointEdit.Content=T("Scene3DJointEdit");_jointEdit.Click+=async(_,_)=>await EditJointAsync();
        _bodyFields.Children.Add(_jointSummary);_bodyFields.Children.Add(_jointEdit);
        _fields.Children.Add(_bodyFields);
        _characterToggle.Click+=(_,_)=>ToggleCharacter();
        _fields.Children.Add(_characterToggle);
        _characterFields.Children.Add(Label(T("Scene3DCharacterWalk")));_characterFields.Children.Add(_characterWalk);
        _characterFields.Children.Add(Label(T("Scene3DCharacterJump")));_characterFields.Children.Add(_characterJump);
        _characterFields.Children.Add(Label(T("Scene3DCharacterAcceleration")));_characterFields.Children.Add(_characterAcceleration);
        _characterFields.Children.Add(Label(T("Scene3DCharacterBraking")));_characterFields.Children.Add(_characterBraking);
        _characterFields.Children.Add(Label(T("Scene3DCharacterBuffer")));_characterFields.Children.Add(_characterBuffer);
        _characterFields.Children.Add(Label(T("Scene3DCharacterCoyote")));_characterFields.Children.Add(_characterCoyote);
        _characterCameraRelative.Content=T("Scene3DCharacterCameraRelative");
        _characterFields.Children.Add(_characterCameraRelative);
        var cameraHelp=Label(T("Scene3DCharacterCameraRelativeHelp"));cameraHelp.TextWrapping=TextWrapping.Wrap;
        _characterFields.Children.Add(cameraHelp);
        _characterFields.Children.Add(Label(T("Scene3DCharacterHelp")));
        _fields.Children.Add(_characterFields);
        _fields.Children.Add(Label(T("Scene3DRgb")));_fields.Children.Add(_rgb);_fields.Children.Add(_status);
        _search.PlaceholderText=T("Scene3DSearch");
        var clearSearch=Button("ClearHierarchySearch","Scene3DClearSearch");
        clearSearch.Click+=(_,_)=>_search.Text="";
        var searchRow=new Grid {ColumnDefinitions=new("*,Auto"),ColumnSpacing=4};
        searchRow.Children.Add(_search);Grid.SetColumn(clearSearch,1);searchRow.Children.Add(clearSearch);
        var left=new StackPanel { Spacing=8,Children={buttons,_assetStatus,_clipboardStatus,searchRow,_count,_list,_fields} };
        var orbit=new Slider { Name="Scene3DOrbit",Minimum=-180,Maximum=180,Value=30,Width=125 };
        var elevation=new Slider {Name="Scene3DElevation",Minimum=-85,Maximum=85,Value=SceneMeshBatch.DefaultElevation,Width=125};
        var zoom=new Slider {Name="Scene3DZoom",Minimum=.5,Maximum=2.5,Value=1,Width=125};
        var fit=Button("ButtonFitView","Scene3DFit");
        _focusSelection.Content=T("Scene3DFocusSelection");
        _focusSelection.IsEnabled=false;
        ToolTip.SetTip(_focusSelection,T("Scene3DFocusShortcut"));
        _moveXZ.Content=T("Scene3DMoveXZ");
        _snapXZ.ItemsSource=new[]{T("Scene3DNoSnap"),"0.1 m","0.5 m","1 m"};
        _snapXZ.SelectedIndex=0;
        _plane.ItemsSource=new[]{"XZ","XY","YZ"};_plane.SelectedIndex=0;
        var gridToggle=new CheckBox {Name="Scene3DGrid",Content=T("Scene3DGrid")};
        var moveControls=new WrapPanel {Children={_moveXZ,Label(T("Scene3DPlacementPlane")),_plane,Label(T("Scene3DSnap")),_snapXZ,gridToggle}};
        void UpdateGrid()
        {
            _canvas.ShowGrid=gridToggle.IsChecked==true;
            _canvas.GridPlane=SelectedPlane();
            _canvas.GridStep=_snapXZ.SelectedIndex switch{1=>.1f,2=>.5f,_=>1f};
            _canvas.InvalidateVisual();
        }
        gridToggle.IsCheckedChanged+=(_,_)=>UpdateGrid();

        var freeControls=new WrapPanel {Children={new StackPanel {Children={Label(T("Scene3DOrbit")),orbit}},
            new StackPanel {Children={Label(T("Scene3DElevation")),elevation}},
            new StackPanel {Children={Label(T("Scene3DZoom")),zoom}},fit,_focusSelection}};
        IPointer? navigationPointer=null;
        Point anchor=default;
        bool orbitDrag=false,objectDrag=false;
        // Update the transient projection without touching the camera asset or scene draft.
        void UpdateFreeView()
        {
            _canvas.Angle=(float)orbit.Value;_canvas.Elevation=(float)elevation.Value;_canvas.Zoom=(float)zoom.Value;
            _canvas.InvalidateVisual();
        }
        foreach(var slider in new[]{orbit,elevation,zoom})
            slider.PropertyChanged+=(_,e)=>{if(e.Property==Slider.ValueProperty)UpdateFreeView();};
        fit.Click+=(_,_)=>{EndNavigation();orbit.Value=30;elevation.Value=SceneMeshBatch.DefaultElevation;zoom.Value=1;_canvas.Pan=Vector3.Zero;_canvas.FocusRadius=null;_canvas.FocusCenter=null;UpdateFreeView();};
        void FocusSelection()
        {
            EndNavigation();
            if(!CommitFields()||!_canvas.FocusSelected())return;
            zoom.Value=1;UpdateFreeView();
        }
        _focusSelection.Click+=(_,_)=>FocusSelection();
        var gameView=new CheckBox { Name="Scene3DGameView",Content=T("Scene3DGameView"),
            IsEnabled=_camera.HasValue,IsChecked=_camera.HasValue };
        void EndNavigation()
        {
            var pointer=navigationPointer;navigationPointer=null;
            if(_objectDrag is not null){EndObjectDrag();zoom.Value=_canvas.Zoom;}
            objectDrag=false;
            if(pointer?.Captured==_canvas)pointer.Capture(null);
        }
        void UpdateView()
        {
            EndNavigation();
            _canvas.Camera=gameView.IsChecked==true?_camera:null;
            freeControls.IsEnabled=moveControls.IsEnabled=_canvas.Camera is null;
            _moveXZ.IsEnabled=_snapXZ.IsEnabled=_plane.IsEnabled=gridToggle.IsEnabled=moveControls.IsEnabled;
            // Keep each control's own state explicit for accessibility and automated authoring.
            orbit.IsEnabled=elevation.IsEnabled=zoom.IsEnabled=fit.IsEnabled=freeControls.IsEnabled;
            _focusSelection.IsEnabled=_canvas.CanFocusSelected;
            _canvas.InvalidateVisual();
        }
        _refreshHistoryCamera=()=>
        {
            bool hadCamera=gameView.IsEnabled;
            gameView.IsEnabled=_camera.HasValue;
            if(!_camera.HasValue||!hadCamera)gameView.IsChecked=_camera.HasValue;
            UpdateView();
        };
        _undoDraft.Click+=(_,_)=>{EndNavigation();MoveDraftHistory(false);};
        _redoDraft.Click+=(_,_)=>{EndNavigation();MoveDraftHistory(true);};
        KeyDown+=(_,e)=>
        {
            // TextBox owns editing, including native undo/delete; do not steal input from other controls.
            if(e.Handled||_importing||e.Source is TextBox||e.Source is Visual visual&&visual.GetVisualAncestors().OfType<TextBox>().Any())return;
            if(e.KeyModifiers==KeyModifiers.Control&&e.Key is Key.Z or Key.Y)
            {EndNavigation();MoveDraftHistory(e.Key==Key.Y);e.Handled=true;return;}
            if(e.Source is not Visual source||!(ReferenceEquals(source,_canvas)||ReferenceEquals(source,_list)||
                source.GetVisualAncestors().Any(v=>ReferenceEquals(v,_list))))return;
            if(e.KeyModifiers==KeyModifiers.Control&&e.Key==Key.D)
            {
                EndNavigation();Duplicate();e.Handled=true;
            }
            else if(e.KeyModifiers==KeyModifiers.Control&&e.Key==Key.C)
            {
                EndNavigation();CopyToBuffer();e.Handled=true;
            }
            else if(e.KeyModifiers==KeyModifiers.Control&&e.Key==Key.V)
            {
                EndNavigation();PasteBuffer();e.Handled=true;
            }
            else if(e.KeyModifiers==KeyModifiers.None&&e.Key==Key.Delete)
            {
                EndNavigation();if(CommitFields())RemoveSelected();e.Handled=true;
            }
            else if(e.KeyModifiers==KeyModifiers.None&&e.Key==Key.F&&_canvas.CanFocusSelected)
            {
                FocusSelection();e.Handled=true;
            }
        };
        _snapXZ.SelectionChanged+=(_,_)=>{if(_objectDrag is not null)EndNavigation();UpdateGrid();};
        _plane.SelectionChanged+=(_,_)=>{if(_objectDrag is not null)EndNavigation();UpdateGrid();};
        gameView.IsCheckedChanged+=(_,_)=>UpdateView();
        UpdateFreeView();UpdateView();
        _canvas.PointerPressed+=(_,e)=>
        {
            var point=e.GetCurrentPoint(_canvas);
            if(navigationPointer is not null)return;
            if(_canvas.Camera is null && (point.Properties.IsMiddleButtonPressed||point.Properties.IsRightButtonPressed))
            {
                navigationPointer=e.Pointer;anchor=point.Position;orbitDrag=point.Properties.IsRightButtonPressed;objectDrag=false;
                e.Pointer.Capture(_canvas);e.Handled=true;return;
            }
            if(!point.Properties.IsLeftButtonPressed)return;
            _canvas.Focus();
            if(_moveXZ.IsChecked==true && _canvas.Camera is null)
            {
                if(BeginObjectDrag(point.Position))
                {
                    objectDrag=true;navigationPointer=e.Pointer;e.Pointer.Capture(_canvas);
                }
            }
            else SelectAt(point.Position);
            e.Handled=true;
        };
        _canvas.PointerMoved+=(_,e)=>
        {
            if(e.Pointer!=navigationPointer||_canvas.Camera is not null)return;
            var point=e.GetCurrentPoint(_canvas);
            if(objectDrag)
            {
                if(!point.Properties.IsLeftButtonPressed)EndNavigation();
                else UpdateObjectDrag(point.Position);
                e.Handled=true;return;
            }
            if(orbitDrag?!point.Properties.IsRightButtonPressed:!point.Properties.IsMiddleButtonPressed){EndNavigation();return;}
            var delta=point.Position-anchor;anchor=point.Position;
            if(orbitDrag)
            {
                orbit.Value=((orbit.Value-delta.X*.45+180)%360+360)%360-180;
                elevation.Value=Math.Clamp(elevation.Value+delta.Y*.35,-85,85);
            }
            else _canvas.PanBy(delta);
            e.Handled=true;
        };
        _canvas.PointerReleased+=(_,e)=>{if(e.Pointer==navigationPointer){EndNavigation();e.Handled=true;}};
        _canvas.PointerCaptureLost+=(_,_)=>{if(navigationPointer is not null)EndNavigation();};
        _canvas.SizeChanged+=(_,_)=>{if(navigationPointer is not null)EndNavigation();};
        _moveXZ.IsCheckedChanged+=(_,_)=>{if(_objectDrag is not null)EndNavigation();};
        _canvas.PointerWheelChanged+=(_,e)=>
        {
            if(_canvas.Camera is not null||objectDrag)return;
            zoom.Value=Math.Clamp(zoom.Value*Math.Pow(1.15,e.Delta.Y),.5,2.5);e.Handled=true;
        };
        var cameraButton=Button("Scene3DCamera","Scene3DOpenCamera");
        cameraButton.Click+=async(_,_)=>
        {
            if(!CommitFields()||!ProjectMeshAssets.WithinBudget(_draft,_meshAssets))return;
            var result=await new SceneCamera3DWindow(_draft.ToArray(),_camera,_canvas.Angle,_meshAssets,_lighting).ShowDialog<SceneCamera3DWindow.Result?>(this);
            if(result is null||result.Camera==_camera)return;
            var before=CaptureDraft();
            _camera=result.Camera;
            RecordDraft(before);
            _refreshHistoryCamera?.Invoke();
        };
        var lightingButton=Button("Scene3DLighting","Scene3DLighting");
        lightingButton.Click+=async(_,_)=>
        {
            if(!CommitFields()||!ProjectMeshAssets.WithinBudget(_draft,_meshAssets))return;
            var result=await new SceneLighting3DWindow(_draft.ToArray(),_meshAssets,_camera,_lighting).ShowDialog<SceneLighting3DWindow.Result?>(this);
            if(result is null||result.Lighting==_lighting)return;
            var before=CaptureDraft();
            _lighting=result.Lighting;_canvas.Lighting=_lighting;
            RecordDraft(before);
        };
        var showBodies=new CheckBox {Name="Scene3DShowBodies",Content=T("Scene3DColliders")};
        showBodies.IsCheckedChanged+=(_,_)=>{_canvas.ShowBodies=showBodies.IsChecked==true;_canvas.InvalidateVisual();};
        var preview=new Grid { RowDefinitions=new("*,Auto,Auto,Auto,Auto,Auto,Auto"),RowSpacing=6 };
        preview.Children.Add(_canvas);
        Grid.SetRow(freeControls,1);preview.Children.Add(freeControls);
        var navHint=Label(T("Scene3DFreeViewHint"));Grid.SetRow(navHint,2);preview.Children.Add(navHint);
        Grid.SetRow(moveControls,3);preview.Children.Add(moveControls);
        Grid.SetRow(gameView,4);preview.Children.Add(gameView);
        var sceneTools=new WrapPanel { Children={cameraButton,lightingButton} };Grid.SetRow(sceneTools,5);preview.Children.Add(sceneTools);
        Grid.SetRow(showBodies,6);preview.Children.Add(showBodies);
        var scroll=new ScrollViewer { Content=left,VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        var editor=new Grid { ColumnDefinitions=new("330,*"),ColumnSpacing=12 };
        editor.Children.Add(scroll);Grid.SetColumn(preview,1);editor.Children.Add(preview);
        _apply.Content=T("GraphApply");
        _apply.Click+=(_,_)=>{if(CommitFields()&&ProjectMeshAssets.WithinBudget(_draft,_meshAssets))Close(SceneLighting3D.Write(SceneCamera3D.Write(ScenePrimitives3D.Write(_source,_draft),_camera),_lighting));};
        var cancel=Button("Cancel","Scene3DCancel");cancel.Click+=(_,_)=>Close(null);
        var footer=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={_apply,cancel} };
        var title=Label(T("Scene3DHelp"));title.TextWrapping=TextWrapping.Wrap;
        var layout=new Grid { RowDefinitions=new("Auto,*,Auto"),Margin=new Thickness(14),RowSpacing=9 };
        layout.Children.Add(title);Grid.SetRow(editor,1);layout.Children.Add(editor);Grid.SetRow(footer,2);layout.Children.Add(footer);
        Content=layout;
        _list.SelectionChanged+=(_,_)=>ChangeSelection();
        _search.TextChanged+=(_,_)=>ChangeSearch();
        foreach(var field in _numbers.Concat(_bodyNumbers).Append(_name).Append(_rgb).Append(_controlSpeed).Append(_characterWalk).Append(_characterJump).Append(_characterAcceleration).Append(_characterBraking).Append(_characterBuffer).Append(_characterCoyote))
        {
            field.TextChanged+=(_,_)=>CommitFields(field);
            field.LostFocus+=(_,_)=>{if(_historyField==field)_historyField=null;};
        }
        _enabled.IsCheckedChanged+=(_,_)=>CommitFields();
        _characterCameraRelative.IsCheckedChanged+=(_,_)=>CommitFields();
        foreach(var checkbox in _rotationLocks)checkbox.IsCheckedChanged+=(_,_)=>CommitFields();
        _collisionLayer.SelectionChanged+=(_,_)=>CommitFields();
        _sensor.IsCheckedChanged+=(_,_)=>CommitFields();
        foreach(var checkbox in _collisionMask)checkbox.IsCheckedChanged+=(_,_)=>CommitFields();
        _bodyMode.SelectionChanged+=(_,_)=>
        {
            UpdateBodyFieldVisibility();
            // Switching away from static body must not retain a hidden sensor flag.
            if(!_refreshing&&!_sensor.IsVisible)
            {
                _refreshing=true;_sensor.IsChecked=false;_refreshing=false;
            }
            // Switching to a static/no-body mode must not retain invisible rotation locks.
            if(!_refreshing&&!_rotationLockFields.IsVisible)
            {
                _refreshing=true;foreach(var checkbox in _rotationLocks)checkbox.IsChecked=false;_refreshing=false;
            }
            if(!_refreshing&&_bodyMode.SelectedIndex==0)
            {
                _refreshing=true;_collisionLayer.SelectedIndex=0;
                foreach(var checkbox in _collisionMask)checkbox.IsChecked=true;
                _refreshing=false;
            }
            CommitFields();
        };
        RefreshList(_draft.Count>0?0:-1);
        RefreshHistoryButtons();
    }

    /// <summary>Capture immutable draft data, not transient viewport, filter or imported resource files.</summary>
    private DraftState CaptureDraft()=>new(_draft.ToArray(),_camera,_lighting,_selectedId);

    /// <summary>Record a successful reversible draft change with a bounded history and normal redo invalidation.</summary>
    private void RecordDraft(DraftState before,TextBox? field=null)
    {
        if(field is null||_historyField!=field||_draftUndo.Count==0)
        {
            _draftUndo.Add(before);
            if(_draftUndo.Count>DraftHistoryLimit)_draftUndo.RemoveAt(0);
        }
        _historyField=field;_draftRedo.Clear();RefreshHistoryButtons();
    }

    /// <summary>Undo or redo inside this modal only; the main editor still sees one Apply operation.</summary>
    private void MoveDraftHistory(bool redo)
    {
        _historyField=null;
        if(!CommitFields())
        {
            // A malformed partial value has not reached the draft. Restore that field set first.
            LoadFields();RefreshHistoryButtons();return;
        }
        var from=redo?_draftRedo:_draftUndo;var to=redo?_draftUndo:_draftRedo;
        if(from.Count==0)return;
        var state=from[^1];from.RemoveAt(from.Count-1);to.Add(CaptureDraft());
        if(to.Count>DraftHistoryLimit)to.RemoveAt(0);
        _draft.Clear();_draft.AddRange(state.Items);
        _camera=state.Camera;_lighting=state.Lighting;_canvas.Lighting=_lighting;
        _refreshHistoryCamera?.Invoke();
        RebuildList(state.Selected,reveal:true);LoadFields();RefreshHistoryButtons();
    }

    /// <summary>Reflect available local history; undo can also restore a rejected incomplete input.</summary>
    private void RefreshHistoryButtons()
    {
        _undoDraft.IsEnabled=_draftUndo.Count>0||(!_apply.IsEnabled&&SelectedDraftIndex()>=0);
        _redoDraft.IsEnabled=_draftRedo.Count>0;
        int index=SelectedDraftIndex();
        _copyToBuffer.IsEnabled=!_importing&&_apply.IsEnabled&&index>=0;
        _arrayCopies.IsEnabled=!_importing&&_apply.IsEnabled&&index>=0&&_draft.Count<ScenePrimitives3D.Limit&&
            CanArrayCopy(_draft[index]);
        _pasteBuffer.IsEnabled=!_importing&&_apply.IsEnabled&&_draft.Count<ScenePrimitives3D.Limit&&
            _clipboard.TryRead(_clipboardProject,out _,out _);
    }

    /// <summary>Read the selected world plane; unknown selection defaults to XZ.</summary>
    private PlacementPlane3D SelectedPlane()=>_plane.SelectedIndex switch{1=>PlacementPlane3D.XY,2=>PlacementPlane3D.YZ,_=>PlacementPlane3D.XZ};

    /// <summary>Begin a translation of the visible selected face on the chosen plane through the object origin.</summary>
    internal bool BeginObjectDrag(Point point)
    {
        if(_canvas.Camera is not null||_moveXZ.IsChecked!=true||!CommitFields()||_objectDrag is not null)return false;
        SelectAt(point);
        int index=SelectedDraftIndex();
        if(index<0)return false;
        var item=_draft[index];var camera=_canvas.ViewCamera();
        var projection=new SceneProjection3D(camera,_canvas.Bounds.Width,_canvas.Bounds.Height);
        var plane=SelectedPlane();
        if(projection.OnPlane(point,plane,item.Position) is not Vector3 anchor){_status.Text=T("Scene3DPlaneNotVisible");return false;}
        float snap=_snapXZ.SelectedIndex switch{1=>.1f,2=>.5f,3=>1f,_=>0f};
        _objectDrag=new(item.Id,item.Position,anchor,point,projection,plane,snap);
        _dragHistory=CaptureDraft();
        _dragMoved=false;
        _canvas.DragCamera=camera;
        _canvas.DragGridOrigin=item.Position;
        return true;
    }

    /// <summary>Translate in the captured plane with optional relative grid increments, keeping a stable projection throughout the gesture.</summary>
    internal bool UpdateObjectDrag(Point point)
    {
        if(_objectDrag is not { } drag || drag.Projection.OnPlane(point,drag.Plane,drag.Original) is not Vector3 hit)return false;
        double dx=point.X-drag.Start.X,dy=point.Y-drag.Start.Y;
        if(!_dragMoved && dx*dx+dy*dy<9)return false;
        int index=_draft.FindIndex(item=>item.Id==drag.Id);
        if(index<0)return false;
        _dragMoved=true;
        var delta=hit-drag.Anchor;
        float snap=drag.Snap;
        if(snap>0)delta=new(MathF.Round(delta.X/snap,MidpointRounding.AwayFromZero)*snap,
            MathF.Round(delta.Y/snap,MidpointRounding.AwayFromZero)*snap,MathF.Round(delta.Z/snap,MidpointRounding.AwayFromZero)*snap);
        var position=drag.Plane.Lock(Vector3.Clamp(drag.Original+delta,new(-100),new(100)),drag.Original);
        if(!float.IsFinite(position.X)||!float.IsFinite(position.Y)||!float.IsFinite(position.Z))return false;
        if(_draft[index].Position==position)return true;
        _draft[index]=_draft[index] with {Position=position};
        LoadFields();
        return true;
    }

    /// <summary>Release the frozen projection and preserve the camera framing where the free-view limits permit.</summary>
    internal void EndObjectDrag()
    {
        if(_objectDrag is not { } drag)return;
        _objectDrag=null;
        var before=_dragHistory;_dragHistory=null;
        if(before is not null&&_draft.Any(p=>p.Id==drag.Id&&p.Position!=drag.Original))RecordDraft(before);
        var frozen=_canvas.DragCamera;_canvas.DragCamera=null;_canvas.DragGridOrigin=null;
        if(_dragMoved && frozen is { } camera && _canvas.Camera is null)
        {
            var current=_canvas.ViewCamera();
            var oldTarget=new Vector3(camera.TargetX,camera.TargetY,camera.TargetZ);
            var newTarget=new Vector3(current.TargetX,current.TargetY,current.TargetZ);
            var oldDistance=Vector3.Distance(new(camera.EyeX,camera.EyeY,camera.EyeZ),oldTarget);
            var newDistance=Vector3.Distance(new(current.EyeX,current.EyeY,current.EyeZ),newTarget);
            _canvas.Pan=Vector3.Clamp(_canvas.Pan+oldTarget-newTarget,new(-1000),new(1000));
            if(oldDistance>0 && float.IsFinite(newDistance))_canvas.Zoom=Math.Clamp(_canvas.Zoom*newDistance/oldDistance,.5f,2.5f);
        }
        _dragMoved=false;_canvas.InvalidateVisual();
    }

    /// <summary>Select the top visible face in the exact authoring projection, preserving invalid fields for correction.</summary>
    internal void SelectAt(Point point)
    {
        if(!CommitFields())return;
        Guid? id=_canvas.Pick(point);
        if(id==_selectedId)return;
        var row=FindRow(id);
        if(id.HasValue&&row is null)RebuildList(id,reveal:true);
        else
        {
            _refreshing=true;_list.SelectedItem=row;_selectedId=id;_refreshing=false;
            if(row is not null)_list.ScrollIntoView(row);
        }
        LoadFields();
    }

    /// <summary>Add a bounded primitive with predictable default placement and visible colours.</summary>
    private void Add(string kind)
    {
        if(_draft.Count>=ScenePrimitives3D.Limit||!CommitFields())return;
        var before=CaptureDraft();
        int n=_draft.Count;bool plane=kind=="plane";
        _draft.Add(new(Guid.NewGuid(),T(kind switch {"plane"=>"Scene3DPlane","sphere"=>"Scene3DSphere","cylinder"=>"Scene3DCylinder",_=>"Scene3DCube"})+" "+(n+1),true,kind,
            plane?new(0,-.52f,0):new(n%5,0,n/5%5),Vector3.Zero,
            plane?new(8,1,8):Vector3.One,kind switch {"plane"=>0x4C647B,"sphere"=>0x6CE1E6,"cylinder"=>0xB8B8FF,_=>0xE89652}));
        if(!ProjectMeshAssets.WithinBudget(_draft,_meshAssets)){_draft.RemoveAt(n);_assetStatus.Text=T("Scene3DMeshBudget");return;}
        RecordDraft(before);RefreshList(n);
    }

    /// <summary>Choose a distinct name across both dimensions, trimming safely to the authoring limit.</summary>
    private string CopyName(string original,bool preserveOriginal=false)
    {
        var occupied=_draft.Select(p=>p.Name).Concat(_source.Entities.Select(e=>e.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return UniqueCopyName(original,occupied,preserveOriginal);
    }

    /// <summary>Choose distinct, UTF-16-safe names against a caller's entire pending batch.</summary>
    private static string UniqueCopyName(string original,HashSet<string> occupied,bool preserveOriginal=false)
    {
        if(preserveOriginal&&!occupied.Contains(original))return original;
        for(int i=2;i<=occupied.Count+2;i++)
        {
            string suffix=" ("+i.ToString(CultureInfo.InvariantCulture)+")";
            int length=Math.Min(original.Length,80-suffix.Length);
            if(length>0&&char.IsHighSurrogate(original[length-1]))length--;
            string candidate=original[..length].TrimEnd()+suffix;
            if(!occupied.Contains(candidate))return candidate;
        }
        throw new InvalidOperationException("No unique 3D copy name.");
    }

    /// <summary>Duplicate the selected draft with a fresh ID, unique name and one metre inward at a scene boundary.</summary>
    private void Duplicate()
    {
        int i=SelectedDraftIndex();if(i<0||_draft.Count>=ScenePrimitives3D.Limit||!CommitFields())return;
        var before=CaptureDraft();
        var p=_draft[i];_draft.Add(p with { Id=Guid.NewGuid(),Name=CopyName(p.Name),Joint=null,Position=p.Position with { X=p.Position.X<=99?p.Position.X+1:p.Position.X-1 } });
        if(!ProjectMeshAssets.WithinBudget(_draft,_meshAssets)){_draft.RemoveAt(_draft.Count-1);_assetStatus.Text=T("Scene3DMeshBudget");return;}
        RecordDraft(before);RefreshList(_draft.Count-1);
    }

    /// <summary>Array copies are not new input-controlled characters; ordinary geometry retains its material and physical body.</summary>
    private static bool CanArrayCopy(ScenePrimitive3D item)=>item.Character is null&&item.ControlSpeed==0;

    /// <summary>Collect a validated row of additional copies without editing the authoring draft while the dialog is open.</summary>
    private async Task OpenArrayCopiesAsync()
    {
        int i=SelectedDraftIndex();
        if(_importing||i<0||!CommitFields()||!CanArrayCopy(_draft[i])||_draft.Count>=ScenePrimitives3D.Limit)return;
        var source=_draft[i];
        var request=await new Scene3DArrayWindow(source,ScenePrimitives3D.Limit-_draft.Count)
            .ShowDialog<Scene3DArrayRequest?>(this);
        if(request is not { } row||!IsVisible||_selectedId!=source.Id)return;
        CreateArrayCopies(row);
    }

    /// <summary>Validate the complete array including fresh mesh reads before applying one undoable draft operation.</summary>
    internal bool CreateArrayCopies(Scene3DArrayRequest request)
    {
        int i=SelectedDraftIndex();
        if(_importing||i<0||!CommitFields()||!CanArrayCopy(_draft[i]))return false;
        var source=_draft[i];
        if(!request.TryPositions(source.Position,ScenePrimitives3D.Limit-_draft.Count,out var positions))
        { _assetStatus.Text=T("Scene3DArrayInvalid");return false; }
        var names=_draft.Select(p=>p.Name).Concat(_source.Entities.Select(e=>e.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ids=_draft.Select(p=>p.Id).Concat(_source.Entities.Select(e=>e.Id)).ToHashSet();
        var copies=new List<ScenePrimitive3D>(positions.Length);
        foreach(var position in positions)
        {
            Guid id;
            do{id=Guid.NewGuid();}while(!ids.Add(id));
            string name=UniqueCopyName(source.Name,names);names.Add(name);
            var copy=source with{Id=id,Name=name,Position=position,RenderHidden=false,Joint=null};
            if(!copy.IsValid)return false;
            copies.Add(copy);
        }
        Dictionary<string,ObjTriangle[]> assets;
        try{assets=ProjectMeshAssets.Load(_projectDirectory,_draft.Concat(copies));}
        catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { _assetStatus.Text=T("Scene3DArrayRejected");return false; }
        var before=CaptureDraft();
        foreach(var asset in assets)_meshAssets[asset.Key]=asset.Value;
        _draft.AddRange(copies);RecordDraft(before);RefreshList(_draft.Count-1);
        _assetStatus.Text=string.Format(T("Scene3DArrayCreated"),copies.Count);
        return true;
    }

    /// <summary>Capture the selected authored object, even across modal/scene changes; no scene mutation.</summary>
    private void CopyToBuffer()
    {
        int i=SelectedDraftIndex();
        if(_importing||i<0||!CommitFields())return;
        if(_clipboard.Store(_clipboardProject,_source.SceneId,_draft[i]))
        {_clipboardStatus.Text=T("Scene3DBufferCopied");RefreshHistoryButtons();}
    }

    /// <summary>Insert one new project-local instance. Verify the complete mesh budget before any draft/history update.</summary>
    private void PasteBuffer()
    {
        if(_importing||_draft.Count>=ScenePrimitives3D.Limit||!CommitFields())return;
        if(!_clipboard.TryRead(_clipboardProject,out var sceneId,out var source))
        {_clipboardStatus.Text=T("Scene3DBufferEmpty");return;}
        bool sameScene=sceneId==_source.SceneId;
        var id=Guid.NewGuid();
        if(_draft.Any(p=>p.Id==id)||_source.Entities.Any(e=>e.Id==id))return;
        var position=sameScene?source.Position with{X=source.Position.X<=99?source.Position.X+1:source.Position.X-1}:source.Position;
        var item=source with{Id=id,Name=CopyName(source.Name,!sameScene),Position=position,Joint=null};
        if(!item.IsValid)return;
        Dictionary<string,ObjTriangle[]> assets;
        try{assets=ProjectMeshAssets.Load(_projectDirectory,_draft.Append(item));}
        catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {_clipboardStatus.Text=T("Scene3DBufferRejected");return;}
        var before=CaptureDraft();
        foreach(var asset in assets)_meshAssets[asset.Key]=asset.Value;
        _draft.Add(item);RecordDraft(before);RefreshList(_draft.Count-1);
        _clipboardStatus.Text=T("Scene3DBufferPasted");
    }

    /// <summary>Import a selected OBJ, then add a scene-local instance without editing its original bytes.</summary>
    internal void AddImportedObj(string source)
    {
        if(_draft.Count>=ScenePrimitives3D.Limit||!CommitFields())return;
        var imported=ProjectMeshAssets.Import(_projectDirectory,source);
        AddMeshInstance(imported.Path,imported.Triangles);
    }

    /// <summary>Reuse an existing project-local mesh; validate bytes again at insertion time.</summary>
    internal void AddExistingMesh(string assetPath)
    {
        if(_draft.Count>=ScenePrimitives3D.Limit||!CommitFields())return;
        AddMeshInstance(assetPath,ProjectMeshAssets.Read(_projectDirectory,assetPath));
    }

    /// <summary>Replace only the selected OBJ resource, retaining identity, pose, physics and all graph links.</summary>
    internal bool ReplaceSelectedMesh(string assetPath)
    {
        int i=SelectedDraftIndex();
        if(i<0||_draft[i].Kind!="obj"||!CommitFields())return false;
        var current=_draft[i];
        if(current.AssetPath==assetPath)return true;
        if(!ProjectMeshAssets.ListCatalog(_projectDirectory).Contains(assetPath,StringComparer.Ordinal))
            throw new InvalidDataException(T("Scene3DMeshMissing"));
        var triangles=ProjectMeshAssets.Read(_projectDirectory,assetPath);
        var candidate=current with {AssetPath=assetPath};
        var assets=new Dictionary<string,ObjTriangle[]>(_meshAssets,StringComparer.Ordinal){[assetPath]=triangles};
        if(!ProjectMeshAssets.WithinBudget(_draft.Select((item,index)=>index==i?candidate:item),assets))
        {_assetStatus.Text=T("Scene3DMeshBudget");return false;}
        var before=CaptureDraft();
        _meshAssets[assetPath]=triangles;_draft[i]=candidate;
        RecordDraft(before);RefreshList(i);return true;
    }

    /// <summary>Create one undoable instance without altering the reusable mesh file.</summary>
    private void AddMeshInstance(string assetPath,ObjTriangle[] triangles)
    {
        var before=CaptureDraft();
        _meshAssets[assetPath]=triangles;
        var name=Path.GetFileNameWithoutExtension(assetPath);name=name[..Math.Min(name.Length,80)];
        _draft.Add(new(Guid.NewGuid(),name,true,"obj",Vector3.Zero,Vector3.Zero,Vector3.One,0xC0C9D9,assetPath));
        if(!ProjectMeshAssets.WithinBudget(_draft,_meshAssets)){_draft.RemoveAt(_draft.Count-1);_assetStatus.Text=T("Scene3DMeshBudget");return;}
        RecordDraft(before);RefreshList(_draft.Count-1);
    }

    /// <summary>Remove only a local 3D draft item; no 2D entity or asset is affected.</summary>
    private void RemoveSelected()
    {
        int i=SelectedDraftIndex();if(i<0)return;
        var before=CaptureDraft();
        int row=_list.SelectedIndex;
        if(_camera is { } camera&&camera.FollowId==_draft[i].Id)
        {
            _camera=camera with { FollowId=null,HorizontalFollow=false,SmoothSeconds=0 };
            if(_canvas.Camera is not null)_canvas.Camera=_camera;
        }
        _draft.RemoveAt(i);
        ScenePrimitives3D.PruneInvalidJoints(_draft);
        RecordDraft(before);
        var matches=_draft.Where(Matches).ToArray();
        RebuildList(matches.Length==0?null:matches[Math.Clamp(row,0,matches.Length-1)].Id,reveal:false);LoadFields();
    }

    /// <summary>Resolve the selection by stable scene-local UUID, never by filtered row position.</summary>
    private int SelectedDraftIndex()=>_selectedId is { } id?_draft.FindIndex(p=>p.Id==id):-1;

    /// <summary>Match a localized name/type, raw kind, asset path, or UUID, independently of letter case.</summary>
    private bool Matches(ScenePrimitive3D item)=>_query.Length==0||
        Display(item).Contains(_query,StringComparison.OrdinalIgnoreCase)||
        item.Kind.Contains(_query,StringComparison.OrdinalIgnoreCase)||
        item.Id.ToString().Contains(_query,StringComparison.OrdinalIgnoreCase)||
        (item.AssetPath?.Contains(_query,StringComparison.OrdinalIgnoreCase)??false);

    /// <summary>Find a visible row by UUID, independent of the current list order.</summary>
    private ListBoxItem? FindRow(Guid? id)=>_list.Items.OfType<ListBoxItem>().FirstOrDefault(row=>row.Tag is Guid actual&&actual==id);

    /// <summary>Rebuild only list rows. Revealing a canvas selection or a new object clears a conflicting filter.</summary>
    private void RebuildList(Guid? selected,bool reveal)
    {
        _refreshing=true;
        if(reveal&&selected is { } id&&_draft.Any(p=>p.Id==id&&!Matches(p)))
        {
            _query="";_search.Text="";
        }
        var rows=_draft.Where(Matches).Select(p=>new ListBoxItem { Content=Display(p),Tag=p.Id }).ToArray();
        var row=rows.FirstOrDefault(r=>r.Tag is Guid rowId&&rowId==selected);
        _list.ItemsSource=rows;_list.SelectedItem=row;
        _selectedId=row?.Tag is Guid actual?actual:null;
        _count.Text=string.Format(T("FilteredObjectCount"),rows.Length,_draft.Count);
        _refreshing=false;
        if(reveal&&row is not null&&IsVisible)_list.ScrollIntoView(row);
    }

    /// <summary>Apply a list search only while the current draft fields are valid.</summary>
    private void ChangeSearch()
    {
        if(_refreshing)return;
        string requested=(_search.Text??"").Trim();
        if(requested==_query)return;
        if(!CommitFields())
        {
            _refreshing=true;_search.Text=_query;_refreshing=false;return;
        }
        _query=requested;
        RebuildList(_selectedId,reveal:false);LoadFields();
    }

    /// <summary>Reject moving away from invalid input, retaining both selection and the editable text.</summary>
    private void ChangeSelection()
    {
        if(_refreshing)return;
        Guid? requested=(_list.SelectedItem as ListBoxItem)?.Tag is Guid id?id:null;
        if(requested==_selectedId)return;
        if(!CommitFields())
        {
            _refreshing=true;
            _list.SelectedItem=FindRow(_selectedId);
            _refreshing=false;return;
        }
        _refreshing=true;
        _list.SelectedItem=FindRow(requested);
        _selectedId=(_list.SelectedItem as ListBoxItem)?.Tag is Guid next?next:null;
        _refreshing=false;LoadFields();
    }

    /// <summary>Refresh after adding or duplicating a draft item and reveal its row.</summary>
    private void RefreshList(int index)
    {
        RebuildList(index>=0&&index<_draft.Count?_draft[index].Id:null,reveal:true);LoadFields();
    }

    /// <summary>Load the selected valid snapshot and update the canvas selection.</summary>
    private void LoadFields()
    {
        if(_refreshing)return;
        // A selected snapshot replaces the edit session. Delayed no-op control events must not
        // close the next text session, but selection/undo/reload always starts a new one.
        _historyField=null;_refreshing=true;int i=SelectedDraftIndex();
        _fields.IsEnabled=i>=0;
        string? path=i>=0?_draft[i].AssetPath:null;
        _meshPath.IsVisible=_replaceMesh.IsVisible=path is not null;
        _meshPath.Text=path is null?"":T("Scene3DMeshAsset")+": "+path;
        if(i>=0)
        {
            var p=_draft[i];_name.Text=p.Name;_enabled.IsChecked=p.Enabled;
            var n=new[]{p.Position.X,p.Position.Y,p.Position.Z,p.Rotation.X,p.Rotation.Y,p.Rotation.Z,p.Scale.X,p.Scale.Y,p.Scale.Z,p.AngularVelocity.X,p.AngularVelocity.Y,p.AngularVelocity.Z};
            for(int j=0;j<n.Length;j++)_numbers[j].Text=n[j].ToString("G9",CultureInfo.InvariantCulture);
            _rgb.Text=p.Rgb.ToString("X6");
            _controlSpeed.Text=p.ControlSpeed.ToString("G9",CultureInfo.InvariantCulture);
            _characterFields.IsVisible=p.Character.HasValue;
            _characterToggle.Content=T(p.Character.HasValue?"Scene3DCharacterRemove":"Scene3DCharacterAdd");
            var character=p.Character??SceneCharacter3D.Default;
            _characterWalk.Text=character.WalkSpeed.ToString("G9",CultureInfo.InvariantCulture);
            _characterJump.Text=character.JumpSpeed.ToString("G9",CultureInfo.InvariantCulture);
            _characterAcceleration.Text=character.Acceleration.ToString("G9",CultureInfo.InvariantCulture);
            _characterBraking.Text=character.Braking.ToString("G9",CultureInfo.InvariantCulture);
            _characterBuffer.Text=character.JumpBufferMs.ToString(CultureInfo.InvariantCulture);
            _characterCoyote.Text=character.CoyoteMs.ToString(CultureInfo.InvariantCulture);
            _characterCameraRelative.IsChecked=character.CameraRelative;
            var b=p.Body??SceneBody3D.DefaultFor(p);
            _bodyMode.SelectedIndex=p.Body is null?0:(b.Shape switch {"box"=>1,"sphere"=>3,"cylinder"=>5,_=>7})+(b.Motion=="dynamic"?1:0);
            UpdateBodyFieldVisibility();
            _sensor.IsChecked=b.Sensor;
            for(int j=0;j<3;j++)_rotationLocks[j].IsChecked=(b.RotationLocks&(1u<<j))!=0;
            _collisionLayer.SelectedIndex=(int)b.CollisionLayer;
            for(int j=0;j<8;j++)_collisionMask[j].IsChecked=(b.CollisionMask&(1u<<j))!=0;
            float[] body=[b.HalfExtent.X,b.HalfExtent.Y,b.HalfExtent.Z,b.Radius,b.Velocity.X,b.Velocity.Y,b.Velocity.Z,
                b.Density,b.Friction,b.Restitution,b.GravityFactor,b.AngularVelocity.X,b.AngularVelocity.Y,b.AngularVelocity.Z,b.LinearDamping,b.AngularDamping];
            for(int j=0;j<body.Length;j++)_bodyNumbers[j].Text=body[j].ToString("G9",CultureInfo.InvariantCulture);
        }
        _status.Text="";_apply.IsEnabled=true;_refreshing=false;RefreshPreview();RefreshHistoryButtons();
    }

    /// <summary>One reversible authoring action creates an upright physical character, or removes only its controller.</summary>
    private void ToggleCharacter()
    {
        if(_refreshing)return;int i=SelectedDraftIndex();if(i<0)return;
        var item=_draft[i];
        if(item.Character is null&&!CommitFields())return;
        item=_draft[i];
        var before=CaptureDraft();
        if(item.Character.HasValue)_draft[i]=item with{Character=null};
        else
        {
            var body=item.Body??SceneBody3D.DefaultFor(item);
            body=body with {Motion="dynamic",Shape="capsule",Sensor=false,RotationLocks=body.RotationLocks|5,
                AngularVelocity=new(0,body.AngularVelocity.Y,0),GravityFactor=Math.Max(.1f,body.GravityFactor),
                Restitution=0};
            var candidate=item with {Rotation=new(0,item.Rotation.Y,0),AngularVelocity=Vector3.Zero,
                ControlSpeed=0,Body=body,Character=SceneCharacter3D.Default};
            if(!candidate.IsValid)return;
            _draft[i]=candidate;
        }
        RecordDraft(before);RefreshList(i);
    }

    /// <summary>Commit a single validated link edit, preserving the selected object and undo snapshot.</summary>
    private async Task EditJointAsync()
    {
        int i=SelectedDraftIndex();
        if(i<0||_importing||!CommitFields())return;
        var owner=_draft[i];
        var result=await new SceneDistanceJoint3DWindow(owner,_draft.ToArray()).ShowDialog<SceneDistanceJoint3DWindow.Result?>(this);
        if(result is null||!IsVisible||_selectedId!=owner.Id||i>=_draft.Count||_draft[i]!=owner||result.Joint==owner.Joint)return;
        var proposed=owner with{Joint=result.Joint};
        if(result.Joint is { } joint&&(!joint.IsValid(owner.Id)||!_draft.Any(target=>joint.CanConnect(owner,target))))return;
        var before=CaptureDraft();_draft[i]=proposed;RecordDraft(before);RefreshList(i);
    }

    /// <summary>Explain whether the selected body owns a persistent link and whether it is active.</summary>
    private void RefreshJointEditor()
    {
        int index=SelectedDraftIndex();
        if(index<0){_jointEdit.IsEnabled=false;_jointSummary.Text="";return;}
        var owner=_draft[index];
        _jointEdit.IsEnabled=owner.Body is {Sensor:false}&&_draft.Any(target=>new SceneDistanceJoint3D(target.Id,1).CanConnect(owner,target));
        if(owner.Joint is not { } joint){_jointSummary.Text=T("Scene3DJointNone");return;}
        var target=_draft.First(p=>p.Id==joint.Target);
        _jointSummary.Text=T(joint.Hertz==0?"Scene3DJointRigid":"Scene3DJointSpringLabel")+" · "+target.Name+" · "+
            joint.RestLength.ToString("G6",CultureInfo.InvariantCulture)+" m"+(owner.Enabled&&target.Enabled?"":" · "+T("JointDisabled"));
    }

    /// <summary>Rotation-lock axes are meaningful only for a dynamic solver body.</summary>
    private void UpdateBodyFieldVisibility()
    {
        _bodyFields.IsVisible=_bodyMode.SelectedIndex>0;
        _rotationLockFields.IsVisible=_bodyMode.SelectedIndex>0&&_bodyMode.SelectedIndex%2==0;
        _sensor.IsVisible=_bodyMode.SelectedIndex>0&&_bodyMode.SelectedIndex%2!=0;
    }

    /// <summary>Set all collision-mask bits as one reversible inspector edit.</summary>
    private void SetCollisionMask(uint mask)
    {
        if(_refreshing||_bodyMode.SelectedIndex<=0)return;
        _refreshing=true;
        for(int j=0;j<8;j++)_collisionMask[j].IsChecked=(mask&(1u<<j))!=0;
        _refreshing=false;
        CommitFields();
    }

    /// <summary>Update live only for a complete valid edit; invalid drafts cannot be applied.</summary>
    private bool CommitFields(TextBox? editField=null)
    {
        if(_refreshing)return true;
        int i=SelectedDraftIndex();if(i<0)return true;
        var values=new float[12];
        bool valid=true;
        for(int j=0;j<12;j++)valid &= float.TryParse((_numbers[j].Text??"").Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out values[j]);
        valid &= SceneSpritePresentation.TryParseTint(_rgb.Text,out int rgb);
        valid &= float.TryParse((_controlSpeed.Text??"").Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out float speed);
        SceneBody3D? body=null;
        if(_bodyMode.SelectedIndex>0)
        {
            var b=new float[16];
            for(int j=0;j<b.Length;j++)valid &= float.TryParse((_bodyNumbers[j].Text??"").Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out b[j]);
            uint locks=0,mask=0;
            for(int j=0;j<8;j++)if(_collisionMask[j].IsChecked==true)mask|=1u<<j;
            valid&=_collisionLayer.SelectedIndex is >=0 and <8;
            if(_bodyMode.SelectedIndex%2==0)for(int j=0;j<3;j++)if(_rotationLocks[j].IsChecked==true)locks|=1u<<j;
            body=new(_bodyMode.SelectedIndex is 1 or 3 or 5 or 7?"static":"dynamic",_bodyMode.SelectedIndex switch {<=2=>"box",<=4=>"sphere",<=6=>"cylinder",_=>"capsule"},
                new(b[0],b[1],b[2]),b[3],new(b[4],b[5],b[6]),b[7],b[8],b[9],b[10],new(b[11],b[12],b[13]),b[14],b[15],locks,(uint)_collisionLayer.SelectedIndex,mask,_sensor.IsVisible&&_sensor.IsChecked==true);
        }
        SceneCharacter3D? character=null;
        if(_draft[i].Character.HasValue&&body is {Motion:"dynamic",Shape:"capsule"})
        {
            valid&=float.TryParse((_characterWalk.Text??"").Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out float walk);
            valid&=float.TryParse((_characterJump.Text??"").Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out float jump);
            valid&=float.TryParse((_characterAcceleration.Text??"").Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out float acceleration);
            valid&=float.TryParse((_characterBraking.Text??"").Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out float braking);
            valid&=int.TryParse(_characterBuffer.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int buffer);
            valid&=int.TryParse(_characterCoyote.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int coyote);
            character=new(walk,jump,acceleration,braking,buffer,coyote,_characterCameraRelative.IsChecked==true);
        }
        var candidate=_draft[i] with { Name=(_name.Text??"").Trim(),Enabled=_enabled.IsChecked==true,
            Position=new(values[0],values[1],values[2]),Rotation=new(values[3],values[4],values[5]),
            Scale=new(values[6],values[7],values[8]),AngularVelocity=new(values[9],values[10],values[11]),ControlSpeed=speed,Rgb=rgb,Body=body,Character=character };
        valid &= candidate.IsValid;
        _apply.IsEnabled=valid;_status.Text=valid?"":T(character.HasValue?"Scene3DCharacterInvalid":body.HasValue?"Scene3DBodyInvalid":"Scene3DInvalid");
        if(!valid){RefreshHistoryButtons();return false;}
        bool characterRemoved=_draft[i].Character.HasValue&&!candidate.Character.HasValue;
        if(candidate!=_draft[i])
        {
            var before=CaptureDraft();
            _draft[i]=candidate;ScenePrimitives3D.PruneInvalidJoints(_draft);RecordDraft(before,editField);
        }
        else RefreshHistoryButtons();
        if(characterRemoved){_characterFields.IsVisible=false;_characterToggle.Content=T("Scene3DCharacterAdd");}
        // Never let renaming or changing a type hide the object currently being edited.
        if(!Matches(candidate))RebuildList(candidate.Id,reveal:true);
        else if(FindRow(candidate.Id) is { } row)
            row.Content=Display(candidate);
        RefreshPreview();return true;
    }

    /// <summary>Send an independent snapshot to the software authoring preview.</summary>
    private void RefreshPreview()
    {
        RefreshJointEditor();
        var missing=_draft.Select(p=>p.AssetPath).OfType<string>().Distinct(StringComparer.Ordinal).Where(a=>!_meshAssets.ContainsKey(a)).ToArray();
        bool budget=ProjectMeshAssets.WithinBudget(_draft,_meshAssets);
        _assetStatus.Text=!budget?T("Scene3DMeshBudget"):missing.Length>0?T("Scene3DMeshMissing")+": "+string.Join(", ",missing):"";
        if(!budget){_apply.IsEnabled=false;_focusSelection.IsEnabled=false;return;}
        _canvas.Items=_draft.ToArray();_canvas.Selected=_selectedId;
        _focusSelection.IsEnabled=_canvas.CanFocusSelected;
        _canvas.InvalidateVisual();
    }

    private static string Display(ScenePrimitive3D p)=>(p.Enabled?"":"○ ")+p.Name+" · "+T(p.Kind switch {"cube"=>"Scene3DCube","plane"=>"Scene3DPlane","sphere"=>"Scene3DSphere","cylinder"=>"Scene3DCylinder",_=>"Scene3DMesh"})+(p.Body is { } b?" · "+T(b.Sensor?"Scene3DBodySensorShort":b.Motion=="dynamic"?"Scene3DBodyDynamic":"Scene3DBodyStatic"):"");
    private static string T(string key)=>EditorLocalization.Get(key);
    private static TextBlock Label(string text)=>new() { Text=text,Foreground=new SolidColorBrush(Color.Parse("#B3BAC9")),TextWrapping=TextWrapping.Wrap };
    private static Button Button(string key,string name)=>new() { Content=T(key),Name=name,Margin=new Thickness(0,0,4,4) };
}

/// <summary>Bounded perspective painter preview for authoring only; native depth rendering is a separate stage.</summary>
internal sealed class Scene3DCanvas : Control
{
    private ScenePrimitive3D[] _items=[];
    private SceneMeshBatch? _mesh;
    private SceneMeshBatch? _projectedMesh;
    private ProjectionKey _projectionKey;
    private ProjectedFace[] _projectedFaces=[];
    internal long ProjectionBuilds { get; private set; }

    /// <summary>Exact inputs consumed by the software perspective projection.</summary>
    private readonly record struct ProjectionKey(Size Size,Vector3 Eye,Vector3 Target,float Fov,float Near,float Far)
    {
        internal static ProjectionKey Create(Size size,ForgeCamera3D c)=>new(size,
            new(c.EyeX,c.EyeY,c.EyeZ),new(c.TargetX,c.TargetY,c.TargetZ),c.VerticalFovDegrees,c.NearPlane,c.FarPlane);
    }

    /// <summary>One clipped face, with UI drawing resources materialized only when first painted.</summary>
    private struct ProjectedFace(Guid id,int rgb,Point[] points,float depth,int order)
    {
        internal readonly Guid Id=id;
        internal readonly int Rgb=rgb,Order=order;
        internal readonly Point[] Points=points;
        internal readonly float Depth=depth;
        private StreamGeometry? _shape;
        private IBrush? _brush;

        /// <summary>Retain the same path and colour across redraws; selection is supplied per frame.</summary>
        internal void Draw(DrawingContext context,IPen? selection)
        {
            if(_shape is null)
            {
                var shape=new StreamGeometry();
                using(var g=shape.Open())
                {
                    g.BeginFigure(Points[0],true);
                    for(int i=1;i<Points.Length;i++)g.LineTo(Points[i]);
                    g.EndFigure(true);
                }
                _shape=shape;
                _brush=new SolidColorBrush(Color.FromRgb((byte)(Rgb>>16),(byte)(Rgb>>8),(byte)Rgb));
            }
            context.DrawGeometry(_brush,selection,_shape);
        }
    }

    private static readonly IBrush SceneBackground=new SolidColorBrush(Color.Parse("#18202D"));
    private static readonly IPen SelectedFacePen=new Pen(Brushes.Gold,1);

    /// <summary>Release old projected faces and drawing resources when the scene geometry is replaced.</summary>
    private void ClearProjection(){_projectedMesh=null;_projectedFaces=[];}
    internal IReadOnlyDictionary<string,ObjTriangle[]>? Assets { get; set; }
    internal ScenePrimitive3D[] Items
    {
        get=>_items;
        set { _items=value;RebuildMesh(); }
    }
    private SceneLighting3D? _lighting;
    internal SceneLighting3D? Lighting
    {
        get=>_lighting;
        set { if(_lighting==value)return;_lighting=value;RebuildMesh(); }
    }

    /// <summary>Rebuild identical face colours and bounds after geometry or lighting changes.</summary>
    private void RebuildMesh()
    {
        _mesh=new SceneMeshBatch(_items,Assets,_lighting);ClearProjection();InvalidateVisual();
    }
    /// <summary>Bind the runtime's already generated immutable batch without regenerating faces or vertices.</summary>
    internal void UsePreparedMesh(ScenePrimitive3D[] items,IReadOnlyDictionary<string,ObjTriangle[]> assets,
        SceneLighting3D? lighting,SceneMeshBatch mesh)
    {
        _items=items;Assets=assets;_lighting=lighting;_mesh=mesh;ClearProjection();InvalidateVisual();
    }

    /// <summary>Geometry shared by all runtime preview backends, also used by picking.</summary>
    internal SceneMeshBatch? PreparedMesh => _mesh;
    internal SceneCamera3D? Camera { get; set; }
    internal Guid? Selected { get; set; }
    internal float Angle { get; set; }=30;
    internal float? Elevation {get;set;}
    internal float Zoom {get;set;}=1;
    internal Vector3 Pan {get;set;}
    internal float? FocusRadius {get;set;}
    internal Vector3? FocusCenter {get;set;}
    internal bool CanFocusSelected=>Camera is null && Selected is Guid id &&
        _mesh?.Faces.Any(t=>t.Id==id)==true;
    internal ForgeCamera3D? DragCamera {get;set;}
    internal Vector3? DragGridOrigin {get;set;}
    internal bool ShowGrid {get;set;}
    internal float GridStep {get;set;}=1;
    internal PlacementPlane3D GridPlane {get;set;}
    internal int VisibleGridSegments {get;private set;}
    internal Vector3 GridOrigin=>DragGridOrigin??_items.Where(p=>p.Id==Selected).Select(p=>p.Position).FirstOrDefault();

    /// <summary>One projection for faces, selection and diagnostic overlays.</summary>
    internal ForgeCamera3D ViewCamera()=> Camera is null && DragCamera is { } frozen?frozen:
        (_mesh??new SceneMeshBatch([])).Camera(Bounds.Width,Bounds.Height,Angle,Camera,Elevation,Zoom,Pan,FocusRadius,FocusCenter);

    /// <summary>Frame the selected visible geometry in the independent free view, including off-centre imported meshes.</summary>
    internal bool FocusSelected()
    {
        if(Camera is not null||Selected is not Guid id||_mesh is null||
            !_mesh.TryGetVisibleBounds(id,out var center,out var radius))return false;
        // A separate reference centre also frames offset OBJ geometry beyond ordinary pan limits.
        FocusCenter=center;Pan=Vector3.Zero;FocusRadius=radius;Zoom=1;
        InvalidateVisual();return true;
    }

    /// <summary>Translate free view parallel to its screen plane, scaled by the actual camera distance.</summary>
    internal void PanBy(Avalonia.Vector delta)
    {
        if(Camera is not null||_mesh is null||_mesh.IsEmpty||Bounds.Height<1||
            !double.IsFinite(delta.X)||!double.IsFinite(delta.Y))return;
        var c=ViewCamera();
        var difference=new Vector3(c.TargetX-c.EyeX,c.TargetY-c.EyeY,c.TargetZ-c.EyeZ);
        var forward=Vector3.Normalize(difference);
        var right=Vector3.Normalize(Vector3.Cross(forward,Vector3.UnitY));
        var up=Vector3.Normalize(Vector3.Cross(right,forward));
        float units=2*difference.Length()*MathF.Tan(c.VerticalFovDegrees*MathF.PI/360)/(float)Bounds.Height;
        var next=Pan+(-right*(float)delta.X+up*(float)delta.Y)*units;
        if(float.IsFinite(next.X)&&float.IsFinite(next.Y)&&float.IsFinite(next.Z))
            Pan=Vector3.Clamp(next,new(-1000),new(1000));
        InvalidateVisual();
    }
    internal bool ShowBodies { get; set; }
    internal bool ShowAuthoredJointWires { get; set; }=true;
    internal ProjectForge.GameSdk.DistanceJoint3DState? LiveJointProbe {get;set;}
    internal SceneBody3DDiagnostic[] BodyDiagnostics { get; set; }=[];
    internal Scene3DSegmentProbe? SegmentProbe {get;set;}
    internal Scene3DSphereProbe? SphereProbe {get;set;}
    internal Scene3DContactProbe? ContactProbe {get;set;}
    internal ProjectForge.GameSdk.GroundProbe3DHit? GroundProbe {get;set;}
    internal int VisibleGroundSegments {get;private set;}
    internal int VisibleContactSegments {get;private set;}
    internal int VisibleSphereSegments {get;private set;}
    internal int VisibleProbeSegments {get;private set;}
    internal int VisibleBodySegments {get;private set;}
    internal int VisibleJointSegments {get;private set;}
    internal int VisibleVelocitySegments {get;private set;}


    /// <summary>Use the shared camera, clip against the full frustum, then draw far-to-near faces.</summary>
    public override void Render(DrawingContext context)
    {
        base.Render(context);context.FillRectangle(SceneBackground,new Rect(Bounds.Size));
        VisibleBodySegments=0;VisibleJointSegments=0;VisibleVelocitySegments=0;VisibleProbeSegments=0;VisibleSphereSegments=0;VisibleContactSegments=0;VisibleGroundSegments=0;VisibleGridSegments=0;
        if(Bounds.Width<1||Bounds.Height<1||_mesh is null||!_mesh.HasGeometry)return;
        var faces=ProjectFaces();
        for(int i=0;i<faces.Length;i++)faces[i].Draw(context,faces[i].Id==Selected?SelectedFacePen:null);
        if(ShowGrid && Camera is null)DrawPlacementGrid(context);
        if(ShowBodies){DrawBodyWire(context);if(ShowAuthoredJointWires)DrawJointWire(context);}
        if(LiveJointProbe is { } joint)DrawLiveJointWire(context,joint);
        if(SegmentProbe is { } probe)DrawSegmentProbe(context,probe);
        if(SphereProbe is { } sphere)DrawSphereProbe(context,sphere);
        if(ContactProbe is { } contacts)DrawContactProbe(context,contacts);
        if(GroundProbe is {HasHit:true} ground)DrawGroundProbe(context,ground);
    }

    /// <summary>Draw a bounded world-plane reference grid centered at the selected origin, frozen while a drag is active.</summary>
    private void DrawPlacementGrid(DrawingContext context)
    {
        if(!float.IsFinite(GridStep)||GridStep is <.1f or >1)return;
        var origin=GridOrigin;
        var projection=new SceneProjection3D(ViewCamera(),Bounds.Width,Bounds.Height);
        var regular=new Pen(new SolidColorBrush(Color.FromArgb(85,170,190,205)),1);
        var xAxis=new Pen(new SolidColorBrush(Color.FromArgb(210,255,140,130)),1.6);
        var yAxis=new Pen(new SolidColorBrush(Color.FromArgb(210,125,225,145)),1.6);
        var zAxis=new Pen(new SolidColorBrush(Color.FromArgb(210,110,190,255)),1.6);
        var (_,u,v)=GridPlane.Basis();
        Pen Axis(Vector3 axis)=>axis==Vector3.UnitX?xAxis:axis==Vector3.UnitY?yAxis:zAxis;
        float extent=10*GridStep;
        void Draw(Vector3 a,Vector3 b,Pen pen)
        {
            if(projection.Segment(origin+a,origin+b) is { } line)
            {
                context.DrawLine(pen,line.A,line.B);
                VisibleGridSegments++;
            }
        }
        for(int i=-10;i<=10;i++)
        {
            float n=i*GridStep;
            Draw(-u*extent+v*n,u*extent+v*n,i==0?Axis(u):regular);
            Draw(u*n-v*extent,u*n+v*extent,i==0?Axis(v):regular);
        }
    }

    /// <summary>Draw a clipped diagnostic line, with contact marker and surface normal independent of the mesh.</summary>
    private void DrawSegmentProbe(DrawingContext context,Scene3DSegmentProbe probe)
    {
        if(_mesh is null)return;
        var projection=new SceneProjection3D(ViewCamera(),Bounds.Width,Bounds.Height);
        void Draw(Vector3 a,Vector3 b,IBrush brush)
        {
            if(Vector3.DistanceSquared(a,b)>1e-10f && projection.Segment(a,b) is { } line)
            {
                context.DrawLine(new Pen(brush,2.4),line.A,line.B);
                VisibleProbeSegments++;
            }
        }
        if(probe.Hit.Entity.HasValue)
        {
            Draw(probe.Start,probe.Hit.Point,Brushes.Lime);
            Draw(probe.Hit.Point,probe.End,Brushes.Gray);
            if(projection.Segment(probe.Hit.Point,probe.Hit.Point) is { } point)
                context.DrawEllipse(Brushes.White,new Pen(Brushes.Black,1),point.A,4,4);
            Draw(probe.Hit.Point,probe.Hit.Point+probe.Hit.Normal*.65f,Brushes.White);
        }
        else Draw(probe.Start,probe.End,Brushes.Goldenrod);
    }

    /// <summary>Draw three clipped great circles, then emphasize exactly the live returned collider outlines.</summary>
    private void DrawSphereProbe(DrawingContext context,Scene3DSphereProbe probe)
    {
        var projection=new SceneProjection3D(ViewCamera(),Bounds.Width,Bounds.Height);
        void Draw(IEnumerable<(Vector3 A,Vector3 B)> segments,IBrush brush,double width)
        {
            var geometry=new StreamGeometry();int count=0;
            using(var g=geometry.Open())
                foreach(var (a,b) in segments)
                    if(projection.Segment(a,b) is { } line)
                    {
                        g.BeginFigure(line.A,false);g.LineTo(line.B);g.EndFigure(false);count++;
                    }
            if(count>0)context.DrawGeometry(null,new Pen(brush,width),geometry);
            VisibleSphereSegments+=count;
        }
        IEnumerable<(Vector3 A,Vector3 B)> Circles()
        {
            const int segments=SceneColliderWire3D.CircleSegments;
            for(int axis=0;axis<3;axis++)
            {
                Vector3 Point(int i)
                {
                    float angle=MathF.Tau*(i%segments)/segments;
                    float a=probe.Radius*MathF.Cos(angle),b=probe.Radius*MathF.Sin(angle);
                    return probe.Center+(axis switch{0=>new Vector3(0,a,b),1=>new(a,0,b),_=>new(a,b,0)});
                }
                for(int i=0;i<segments;i++)yield return(Point(i),Point(i+1));
            }
        }
        Draw(Circles(),probe.Hits.Length>0?Brushes.Lime:Brushes.Goldenrod,2);
        var ids=probe.Hits.ToHashSet();
        Draw(_items.Where(p=>ids.Contains(p.Id)).SelectMany(SceneColliderWire3D.Segments),Brushes.Lime,2.4);
    }

    /// <summary>Highlight the selected body and exact published counterparts in separate colors.</summary>
    private void DrawContactProbe(DrawingContext context,Scene3DContactProbe probe)
    {
        var projection=new SceneProjection3D(ViewCamera(),Bounds.Width,Bounds.Height);
        var hits=probe.Hits.ToHashSet();
        void Draw(IEnumerable<ScenePrimitive3D> items,IBrush brush)
        {
            var geometry=new StreamGeometry();int count=0;
            using(var g=geometry.Open())
                foreach(var (a,b) in items.SelectMany(SceneColliderWire3D.Segments))
                    if(projection.Segment(a,b) is { } line)
                    {g.BeginFigure(line.A,false);g.LineTo(line.B);g.EndFigure(false);count++;}
            if(count>0)context.DrawGeometry(null,new Pen(brush,2.8),geometry);
            VisibleContactSegments+=count;
        }
        Draw(_items.Where(p=>p.Id==probe.Source),Brushes.OrangeRed);
        Draw(_items.Where(p=>hits.Contains(p.Id)),probe.Mode is 3 or 6?Brushes.Violet:probe.Mode>=4?Brushes.MediumPurple:Brushes.Lime);
    }

    /// <summary>Draw the true support point and unit normal, never a fake center ray.</summary>
    private void DrawGroundProbe(DrawingContext context,ProjectForge.GameSdk.GroundProbe3DHit hit)
    {
        var projection=new SceneProjection3D(ViewCamera(),Bounds.Width,Bounds.Height);
        if(projection.Segment(hit.Point,hit.Point) is { } marker)
            context.DrawEllipse(Brushes.Cyan,new Pen(Brushes.Black,1),marker.A,5,5);
        if(projection.Segment(hit.Point,hit.Point+hit.Normal*.65f) is { } line)
        {
            context.DrawLine(new Pen(Brushes.Cyan,2.5),line.A,line.B);
            VisibleGroundSegments++;
        }
    }

    /// <summary>Batch clipped static/dynamic outlines and live velocity arrows into three non-interactive paths.</summary>
    private void DrawBodyWire(DrawingContext context)
    {
        if(_mesh is null)return;
        var projection=new SceneProjection3D(ViewCamera(),Bounds.Width,Bounds.Height);
        int Draw(IEnumerable<(Vector3 A,Vector3 B)> segments,IBrush brush)
        {
            var geometry=new StreamGeometry();int count=0;
            using(var g=geometry.Open())
                foreach(var line in segments)
                    if(projection.Segment(line.A,line.B) is { } p)
                    {
                        g.BeginFigure(p.A,false);g.LineTo(p.B);g.EndFigure(false);count++;
                    }
            if(count>0)context.DrawGeometry(null,new Pen(brush,1.4),geometry);
            return count;
        }
        VisibleBodySegments=Draw(_items.Where(p=>p.Body is {Motion:"static",Sensor:false}).SelectMany(SceneColliderWire3D.Segments),Brushes.Cyan)
            +Draw(_items.Where(p=>p.Body is {Sensor:true}).SelectMany(SceneColliderWire3D.Segments),Brushes.MediumPurple)
            +Draw(_items.Where(p=>p.Body is {Motion:"dynamic"}).SelectMany(SceneColliderWire3D.Segments),Brushes.Gold);
        VisibleVelocitySegments=Draw(BodyDiagnostics.Where(b=>b.Dynamic).SelectMany(b=>SceneColliderWire3D.VelocitySegments(b.Position,b.Velocity)),Brushes.Magenta);
    }

    /// <summary>Draw only the actual selected native anchors in runtime diagnostics.</summary>
    private void DrawLiveJointWire(DrawingContext context,ProjectForge.GameSdk.DistanceJoint3DState joint)
    {
        var projection=new SceneProjection3D(ViewCamera(),Bounds.Width,Bounds.Height);
        if(projection.Segment(joint.WorldAnchorFirst,joint.WorldAnchorSecond) is not { } line)return;
        var brush=joint.Hertz==0?Brushes.Lime:Brushes.DeepPink;
        context.DrawLine(new Pen(brush,3),line.A,line.B);
        context.DrawEllipse(brush,new Pen(Brushes.Black,1),line.A,5,5);
        context.DrawEllipse(brush,new Pen(Brushes.Black,1),line.B,5,5);
        VisibleJointSegments++;
    }

    /// <summary>Show enabled authored links in collider view, with unscaled COM anchors and distinct mode colours.</summary>
    private void DrawJointWire(DrawingContext context)
    {
        var projection=new SceneProjection3D(ViewCamera(),Bounds.Width,Bounds.Height);
        foreach(var owner in _items)
        {
            if(!owner.Enabled||owner.Joint is not { } joint)continue;
            var target=_items.FirstOrDefault(p=>p.Id==joint.Target);
            if(!target.Enabled||!joint.CanConnect(owner,target))continue;
            if(projection.Segment(SceneDistanceJoint3D.WorldAnchor(owner,joint.AnchorOwner),SceneDistanceJoint3D.WorldAnchor(target,joint.AnchorTarget)) is not { } line)continue;
            var brush=joint.Hertz==0?Brushes.Lime:Brushes.DeepPink;
            context.DrawLine(new Pen(brush,2.4),line.A,line.B);
            context.DrawEllipse(brush,null,line.A,3,3);context.DrawEllipse(brush,null,line.B,3,3);VisibleJointSegments++;
        }
    }

    /// <summary>Retain one ordered projected frame while mesh, view camera and viewport size are unchanged.</summary>
    private ProjectedFace[] ProjectFaces()
    {
        if(Bounds.Width<1||Bounds.Height<1||_mesh is null||_mesh.IsEmpty){ClearProjection();return _projectedFaces;}
        var camera=ViewCamera();var key=ProjectionKey.Create(Bounds.Size,camera);
        if(ReferenceEquals(_projectedMesh,_mesh)&&_projectionKey==key)return _projectedFaces;
        var projection=new SceneProjection3D(camera,Bounds.Width,Bounds.Height);
        var faces=new List<ProjectedFace>(_mesh.Faces.Count);
        for(int i=0;i<_mesh.Faces.Count;i++)
        {
            var t=_mesh.Faces[i];
            if(projection.Triangle(t.A,t.B,t.C) is { } p)faces.Add(new(t.Id,t.Rgb,p.Points,p.Depth,i));
        }
        // Depth descending, then original face order at equal depth, the same stable painter contract.
        faces.Sort(static (a,b)=>{int depth=b.Depth.CompareTo(a.Depth);return depth!=0?depth:a.Order.CompareTo(b.Order);});
        _projectedFaces=faces.ToArray();_projectedMesh=_mesh;_projectionKey=key;ProjectionBuilds++;
        return _projectedFaces;
    }

    /// <summary>Test the frontmost painted polygon, including clipped OBJ faces, in screen coordinates.</summary>
    internal Guid? Pick(Point point)
    {
        if(!double.IsFinite(point.X)||!double.IsFinite(point.Y)||!new Rect(Bounds.Size).Contains(point))return null;
        var faces=ProjectFaces();
        for(int i=faces.Length-1;i>=0;i--)
            if(Contains(faces[i].Points,point))return faces[i].Id;
        return null;
    }

    /// <summary>All projected faces are convex; reject edge-on degeneracy before inclusive edge testing.</summary>
    private static bool Contains(Point[] polygon,Point point)
    {
        double area=0;bool positive=false,negative=false;
        for(int i=0;i<polygon.Length;i++)
        {
            var a=polygon[i];var b=polygon[(i+1)%polygon.Length];
            area+=a.X*b.Y-b.X*a.Y;
            double cross=(b.X-a.X)*(point.Y-a.Y)-(b.Y-a.Y)*(point.X-a.X);
            positive|=cross>1e-6;negative|=cross< -1e-6;
            if(positive&&negative)return false;
        }
        return Math.Abs(area)>1e-5;
    }
}
