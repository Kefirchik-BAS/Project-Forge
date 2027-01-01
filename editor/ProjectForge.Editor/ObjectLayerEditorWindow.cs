using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Edits a detached object draft using local axes. Changes are committed only on Save.</summary>
internal sealed class ObjectLayerEditorWindow : Window
{
    private readonly Canvas _view = new() { Name="ObjectLayerCanvas", Background = new SolidColorBrush(Color.Parse("#171C25")), ClipToBounds = true };
    private readonly ComboBox _layers = new() { Name="ObjectLayerPicker",HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _values = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _warning=new(){Name="ObjectLayerWarning",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Orange};
    private readonly TextBlock[] _labels=Enumerable.Range(0,4).Select(_=>new TextBlock{TextWrapping=TextWrapping.Wrap}).ToArray();
    private readonly TextBox[] _fields=Enumerable.Range(0,4).Select(i=>new TextBox{Name="ObjectLayerValue"+i,MaxLength=32}).ToArray();
    private readonly Button _save=new(){Name="ObjectLayerSave"};
    private readonly SceneBox2D? _originalBox;
    private readonly SceneTriggerZone2D? _originalZone;
    private SceneTriggerZone2D? _zone, _startZone;
    private readonly PointLight2D? _originalLight;
    private readonly ShadowBox2D? _originalShadow;
    private PointLight2D? _light;
    private ShadowBox2D? _shadow;
    private readonly Size? _fitBasis;
    private readonly Func<Size?>? _reviewFit;
    private Size? _usedFitBasis;
    private readonly Button _fitComponent = new() { Name = "ObjectLayerFitSprite", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly int _lightIndex, _shadowIndex, _zoneIndex;
    private readonly TextBlock _qualityLabel = new(){TextWrapping=TextWrapping.Wrap};
    private readonly ComboBox _quality = new(){Name="ObjectLayerLightQuality",HorizontalAlignment=HorizontalAlignment.Stretch};
    private ShadowBox2D? _startShadow;
    private PointLight2D? _startLight;
    private bool _syncing,_valid=true;
    private readonly ForgeTransform2D _original;
    private readonly Bitmap? _bitmap;
    private readonly TileSourceRect? _region;
    private readonly SceneSpritePresentation _appearance;
    private readonly SpriteShadowGuide _shadowGuide = new();
    private bool HasSpriteShadow => _bitmap is not null && SceneSpriteRegion.Pixels(_bitmap,_region).HasValue;
    private readonly Size _spriteSize;
    private ForgeTransformHolder _pose;
    private SceneBox2D? _box;
    private double _scale=1;
    private Point _viewOrigin;
    private bool _drag;
    private Point _start;
    private ForgeTransformHolder _startPose;
    private SceneBox2D? _startBox;
    private Rect _startRect;
    private int _handle;
    private int Layer => _layers.SelectedIndex;

    private readonly record struct ForgeTransformHolder(ForgeTransform2D Value);

    /// <summary>Build a local-axis view of the existing transform, sprite and collider.</summary>
    internal ObjectLayerEditorWindow(ForgeSceneEntity entity, Bitmap? bitmap, Size? fitBasis = null,Func<Size?>? reviewFit=null)
    {
        Title = EditorLocalization.Get("EditObjectLayers") + " · " + entity.Name;
        Width=940;Height=640;MinWidth=650;MinHeight=450;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _original = ForgeSceneTransform2D.Read(entity);
        _pose = new(_original); _box = _originalBox=SceneBox2D.Read(entity); _bitmap = bitmap; _region = SceneSpriteRegion.Displayed(entity);
        _appearance=SceneSpritePresentation.Read(entity)??SceneSpritePresentation.Default;
        _spriteSize = SpritePreviewGeometry.BaseSize(SceneSpriteRegion.Pixels(bitmap, _region));
        _fitBasis = fitBasis is { } exact && SpriteComponentBounds.Valid(exact) ? exact : null;
        _reviewFit=reviewFit;
        _light = _originalLight = SceneLighting2D.Read(entity);
        _shadow = _originalShadow = SceneShadow2D.Read(entity);
        _zone = _originalZone = SceneTriggerZone2D.Read(entity);
        var labels = new List<string> { EditorLocalization.Get("ObjectLayerTransform") };
        if (SceneSpriteAnimation.EditorSprite(entity) is not null) labels.Add(EditorLocalization.Get("ObjectLayerSprite"));
        _colliderIndex = _box.HasValue ? labels.Count : -1;
        if (_box.HasValue) labels.Add(EditorLocalization.Get("ObjectLayerCollider"));
        _lightIndex = _light.HasValue ? labels.Count : -1;
        if (_light.HasValue) labels.Add(EditorLocalization.Get("LightHeading"));
        _shadowIndex = _shadow.HasValue ? labels.Count : -1;
        if (_shadow.HasValue) labels.Add(EditorLocalization.Get("ShadowHeading"));
        _zoneIndex = _zone.HasValue ? labels.Count : -1;
        if (_zone.HasValue) labels.Add(EditorLocalization.Get("TriggerZoneHeading"));
        _layers.ItemsSource = labels;
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("*,6,260"),RowSpacing=8,ColumnSpacing=5};
        var header=StudioAssetCatalog.Surface(new StackPanel{Spacing=4,Children={
            new TextBlock{Text=entity.Name+" · "+entity.Id.ToString("D"),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=EditorLocalization.Get("ObjectLayerHelp"),TextWrapping=TextWrapping.Wrap}}});
        Grid.SetColumnSpan(header,3);grid.Children.Add(header);
        var fit=new Button{Name="ObjectLayerFit",Content=EditorLocalization.Get("ButtonFitView")};
        var legend=new TextBlock{Text=EditorLocalization.Get("ObjectLayerLegend"),TextWrapping=TextWrapping.Wrap,FontSize=11};
        var toolbar=new Grid{ColumnDefinitions=new("Auto,*"),ColumnSpacing=7,Children={fit}};Grid.SetColumn(legend,1);toolbar.Children.Add(legend);
        var viewport=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=6,Children={toolbar}};
        Grid.SetRow(_view,1);viewport.Children.Add(_view);var canvasPanel=StudioDialog.Section(EditorLocalization.Get("ObjectLayerPreview"),viewport);
        Grid.SetRow(canvasPanel,1);grid.Children.Add(canvasPanel);StudioDialog.Divider(grid,1,1,"ObjectLayerDivider");
        var reset=new Button{Name="ObjectLayerReset",Content=EditorLocalization.Get("ObjectLayerReset"),HorizontalAlignment=HorizontalAlignment.Stretch};
        var side=new StackPanel{Spacing=6,Children={_layers,_values}};
        for(int field=0;field<_fields.Length;field++){side.Children.Add(_labels[field]);side.Children.Add(_fields[field]);}
        _quality.ItemsSource=new[]{"LightQualityLegacy","LightQualityMedium","LightQualityHigh","LightQualityMax"}.Select(EditorLocalization.Get).ToArray();
        side.Children.Add(_qualityLabel);side.Children.Add(_quality);
        _fitComponent.Content = EditorLocalization.Get(_reviewFit is null?"SpriteBoundsFit":"SpriteBoundsAnimationFit");
        side.Children.Add(_fitComponent);side.Children.Add(reset);side.Children.Add(_warning);
        var settings=StudioDialog.Section(EditorLocalization.Get("ObjectLayerSelect"),new ScrollViewer{Content=side,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled});
        Grid.SetRow(settings,1);Grid.SetColumn(settings,2);grid.Children.Add(settings);
        _save.Content=EditorLocalization.Get("ButtonSave");_save.Classes.Add("primary");
        var cancel=new Button{Name="ObjectLayerCancel",Content=EditorLocalization.Get("Cancel"),IsCancel=true};
        var footer=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_save}};
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);grid.Children.Add(footer);Content=grid;
        _save.Click+=(_,_)=>{
            if(!ReadCurrent())return;
            if(_usedFitBasis is {} previous&&_reviewFit is not null&&_reviewFit()!=previous)
            {_warning.Text=EditorLocalization.Get("SpriteBoundsUnavailable");return;}
            var draft = ForgeSceneTransform2D.Write(entity,_pose.Value);
            if(_light != _originalLight) draft=SceneLighting2D.Write(draft,_light);
            if(_shadow != _originalShadow) draft=SceneShadow2D.Write(draft,_shadow);
            if(_zone != _originalZone) draft=SceneTriggerZone2D.Write(draft,_zone);
            Close((draft,_box));
        };
        cancel.Click+=(_,_)=>Close();
        fit.Click+=(_,_)=>{if(!_drag)Fit();};
        reset.Click+=(_,_)=>{
            if(_drag)return;
            if(Layer==_colliderIndex)_box=_originalBox;
            else if(Layer==_lightIndex)_light=_originalLight;
            else if(Layer==_shadowIndex)_shadow=_originalShadow;
            else if(Layer==_zoneIndex)_zone=_originalZone;
            else _pose=new(_original);
            SyncFields();Fit();
        };
        _fitComponent.Click+=(_,_)=>{
            if(_drag)return;
            var reviewed=_reviewFit is null?_fitBasis:_reviewFit();
            if(reviewed is not {} basis||!SpriteComponentBounds.Valid(basis)||
                (_usedFitBasis is {} previous&&_reviewFit is not null&&previous!=basis))
            {_warning.Text=EditorLocalization.Get("SpriteBoundsUnavailable");return;}
            if(Layer==_colliderIndex&&_box is {} box)_box=SpriteComponentBounds.Collider(box,basis);
            else if(Layer==_lightIndex&&_light is {} light)_light=SpriteComponentBounds.Light(light,basis,_pose.Value);
            else if(Layer==_shadowIndex&&_shadow is {} shadow)_shadow=SpriteComponentBounds.Shadow(shadow,basis);
            else if(Layer==_zoneIndex&&_zone is {} zone)_zone=zone with{Width=basis.Width,Height=basis.Height,OffsetX=0,OffsetY=0};
            else return;
            if(_reviewFit is not null)_usedFitBasis=basis;
            SyncFields();Fit();
        };
        _quality.SelectionChanged+=(_,_)=>{
            if(_syncing||_drag||_quality.SelectedIndex is <0 or >3)return;
            if(Layer==_lightIndex&&_light is {} l)_light=l with{Quality=_quality.SelectedIndex};
            else if(Layer==_shadowIndex&&_shadow is {} sh){_shadow=sh with{Quality=_quality.SelectedIndex};Draw();}
        };
        _layers.SelectionChanged+=(_,_)=>{if(!_drag){SyncFields();Draw();}};
        foreach(var field in _fields)field.TextChanged+=(_,_)=>{if(!_syncing&&ReadCurrent())Draw();};
        _view.SizeChanged+=(_,_)=>{if(!_drag)Fit();};
        _view.PointerPressed += OnPressed;
        _view.PointerMoved += OnMoved;
        _view.PointerReleased += (_, _) => { _drag = false; };
        _view.PointerCaptureLost += (_, _) => { _drag = false; };
        _layers.SelectedIndex = 0;
        SyncFields();Fit();
    }

    /// <summary>Keep exact authored values in the controls, including very small valid scales and decimal precision.</summary>
    private void SyncFields()
    {
        _syncing=true;
        try
        {
            bool collider=Layer==_colliderIndex&&_box.HasValue;
            bool light=Layer==_lightIndex&&_light.HasValue;
            bool shadow=Layer==_shadowIndex&&_shadow.HasValue;
            bool zone=Layer==_zoneIndex&&_zone.HasValue;
            string[] keys=collider||zone?["ObjectLayerOffsetX","ObjectLayerOffsetY","GroupColliderWidthLabel","GroupColliderHeightLabel"]:
                shadow?["ShadowOffsetXLabel","ShadowOffsetYLabel","ShadowWidthLabel","ShadowHeightLabel"]:
                light?["LightRadiusLabel"]:["LabelX","LabelY","LabelScaleX","LabelScaleY"];
            var t=_pose.Value;
            double[] values=collider&&_box is {} b?[b.OffsetX,b.OffsetY,b.Width,b.Height]:
                zone&&_zone is {} z?[z.OffsetX,z.OffsetY,z.Width,z.Height]:
                shadow&&_shadow is {} sh?[sh.OffsetX,sh.OffsetY,sh.Width,sh.Height]:
                light&&_light is {} li?[li.Radius]:[t.PositionX,t.PositionY,t.ScaleX,t.ScaleY];
            for(int i=0;i<4;i++){
                _labels[i].IsVisible=_fields[i].IsVisible=i<keys.Length;
                if(i<keys.Length){_labels[i].Text=EditorLocalization.Get(keys[i]);_fields[i].Text=values[i].ToString("R",CultureInfo.InvariantCulture);}
            }
            _qualityLabel.IsVisible=_quality.IsVisible=light||shadow;
            _qualityLabel.Text=EditorLocalization.Get(light?"LightQualityLabel":"ShadowQualityLabel");
            _quality.SelectedIndex=light?_light!.Value.Quality:shadow?_shadow!.Value.Quality:0;
            ToolTip.SetTip(_quality,EditorLocalization.Get(light?"LightQualityHelp":"ShadowQualityHelp"));
            _fitComponent.IsVisible=collider||light||shadow||zone;
            _fitComponent.IsEnabled=(_fitBasis.HasValue||_reviewFit is not null)&&_fitComponent.IsVisible;
            ToolTip.SetTip(_fitComponent,EditorLocalization.Get(_reviewFit is not null?"SpriteBoundsAnimationHelp":light?"SpriteBoundsLightHelp":shadow?"SpriteBoundsShadowHelp":zone?"SpriteBoundsZoneHelp":"ColliderFitHelp"));
            _values.Text=collider?EditorLocalization.Get("ObjectLayerColliderExact"):
                light?EditorLocalization.Get("LightHelp"):shadow?EditorLocalization.Get("ShadowHelp"):zone?EditorLocalization.Get("HelpTriggerZoneHeading"):
                EditorLocalization.Format("ObjectLayerSharedPose",t.RotationDegrees);
        }
        finally{_syncing=false;}
        ReadCurrent();
    }

    /// <summary>Invalid input never changes the detached draft or enables saving it.</summary>
    private bool ReadCurrent()
    {
        var numbers=new double[4];
        bool ok=true;
        for(int i=0;i<(Layer==_lightIndex?1:4);i++)ok&=double.TryParse(_fields[i].Text?.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out numbers[i])&&double.IsFinite(numbers[i]);
        if(ok&&Layer==_colliderIndex&&_box is {} b)
        {
            ok=Math.Abs(numbers[0])<=10000&&Math.Abs(numbers[1])<=10000&&numbers[2] is >=.1 and <=20000&&numbers[3] is >=.1 and <=20000;
            if(ok)_box=b with{OffsetX=numbers[0],OffsetY=numbers[1],Width=numbers[2],Height=numbers[3]};
        }
        else if(ok&&Layer==_zoneIndex&&_zone is {} zone)
        {
            var next=zone with{OffsetX=numbers[0],OffsetY=numbers[1],Width=numbers[2],Height=numbers[3]};
            ok=next.IsValid;if(ok)_zone=next;
        }
        else if(ok&&Layer==_lightIndex&&_light is {} light)
        {
            ok=numbers[0] is >=16 and <=2000 && numbers[0]==Math.Truncate(numbers[0]);
            if(ok)_light=light with { Radius=(int)numbers[0] };
        }
        else if(ok&&Layer==_shadowIndex&&_shadow is {} shadow)
        {
            ok=numbers.All(n=>n==Math.Truncate(n)&&Math.Abs(n)<=2000)&&numbers[2]>=4&&numbers[3]>=4;
            if(ok)_shadow=shadow with { OffsetX=(int)numbers[0],OffsetY=(int)numbers[1],Width=(int)numbers[2],Height=(int)numbers[3] };
        }
        else if(ok)
        {
            var next=_pose.Value with{PositionX=numbers[0],PositionY=numbers[1],ScaleX=numbers[2],ScaleY=numbers[3]};
            ok=InspectorTransformRules.IsValid(next);
            if(ok)_pose=new(next);
        }
        _valid=ok;_save.IsEnabled=ok;_warning.Text=ok?"":EditorLocalization.Get(Layer==_colliderIndex?"ObjectLayerColliderInvalid":Layer==_zoneIndex?"TriggerZoneInvalid":Layer==_lightIndex?"LightInvalid":Layer==_shadowIndex?"ShadowInvalid":"InspectorTransformInvalid");
        return ok;
    }

    /// <summary>Fit the current authored outline and mask in the responsive local-axis viewport.</summary>
    private void Fit()
    {
        var t=_pose.Value;
        _viewOrigin=new Point(t.PositionX,t.PositionY);
        double x=Math.Max(50,_spriteSize.Width*t.ScaleX/2),y=Math.Max(50,_spriteSize.Height*t.ScaleY/2);
        if(_box is {} b)
        {
            x=Math.Max(x,(Math.Abs(b.OffsetX)+b.Width/2)*t.ScaleX);
            y=Math.Max(y,(Math.Abs(b.OffsetY)+b.Height/2)*t.ScaleY);
        }
        if(_zone is {} z)
        {
            x=Math.Max(x,(Math.Abs(z.OffsetX)+z.Width/2)*t.ScaleX);
            y=Math.Max(y,(Math.Abs(z.OffsetY)+z.Height/2)*t.ScaleY);
        }
        if(_shadow is {} sh&&!HasSpriteShadow)
        {
            x=Math.Max(x,(Math.Abs(sh.OffsetX)+sh.Width/2.0)*t.ScaleX);
            y=Math.Max(y,(Math.Abs(sh.OffsetY)+sh.Height/2.0)*t.ScaleY);
        }
        if(_light is {} light){x=Math.Max(x,light.Radius);y=Math.Max(y,light.Radius);}
        double width=_view.Bounds.Width>40?_view.Bounds.Width:600,height=_view.Bounds.Height>40?_view.Bounds.Height:400;
        _scale=Math.Min(6,Math.Min((width-28)/(2*x),(height-28)/(2*y)));
        Draw();
    }

    private readonly int _colliderIndex;

    /// <summary>Convert the selected layer's local dimensions into view coordinates.</summary>
    private Rect BoundsFor(int layer)
    {
        var t = _pose.Value;
        double x = _view.Bounds.Width/2 + (t.PositionX - _viewOrigin.X) * _scale;
        double y = _view.Bounds.Height/2 + (t.PositionY - _viewOrigin.Y) * _scale;
        double w = _spriteSize.Width * t.ScaleX * _scale, h = _spriteSize.Height * t.ScaleY * _scale;
        if (layer == _colliderIndex && _box is { } b)
        {
            x += b.OffsetX * t.ScaleX * _scale; y += b.OffsetY * t.ScaleY * _scale;
            w = b.Width * t.ScaleX * _scale; h = b.Height * t.ScaleY * _scale;
        }
        if (layer==_zoneIndex&&_zone is {} zone)
        {
            x+=zone.OffsetX*t.ScaleX*_scale;y+=zone.OffsetY*t.ScaleY*_scale;
            w=zone.Width*t.ScaleX*_scale;h=zone.Height*t.ScaleY*_scale;
        }
        if (layer==_shadowIndex&&_shadow is {} shadow)
        {
            x+=shadow.OffsetX*t.ScaleX*_scale;y+=shadow.OffsetY*t.ScaleY*_scale;
            w=shadow.Width*t.ScaleX*_scale;h=shadow.Height*t.ScaleY*_scale;
        }
        if (layer==_lightIndex&&_light is {} light) w=h=2*light.Radius*_scale;
        return new Rect(x - w / 2, y - h / 2, w, h);
    }

    /// <summary>Draw the selected outline and eight resize handles over the local-axis preview.</summary>
    private void Draw()
    {
        _view.Children.Clear();
        var sprite = BoundsFor(-2);
        if (_bitmap is not null)
        {
            var image = new Image { Source = SceneSpriteRegion.Image(_bitmap, _region), Width = sprite.Width, Height = sprite.Height, Stretch = Stretch.Fill, Opacity = .8*_appearance.Opacity, RenderTransform=_appearance.ImageMirror(), RenderTransformOrigin=new RelativePoint(.5,.5,RelativeUnit.Relative) };
            Canvas.SetLeft(image, sprite.X); Canvas.SetTop(image, sprite.Y); _view.Children.Add(image);
        }
        if (_box is {} collider)
        {
            var bounds=BoundsFor(_colliderIndex);
            if(collider.Mask is string mask)
            {
                var surface=new MaskSurface(mask,collider.IsTrigger){Width=bounds.Width,Height=bounds.Height};
                Canvas.SetLeft(surface,bounds.X);Canvas.SetTop(surface,bounds.Y);_view.Children.Add(surface);
            }
            Outline(bounds, Brushes.Orange, false);
        }
        if(_zone.HasValue) Outline(BoundsFor(_zoneIndex),Brushes.MediumSpringGreen,false);
        if(_shadow is {} shadow)
        {
            if(HasSpriteShadow)
            {
                if(_shadowGuide.Create(_bitmap!,_region,shadow.Quality,_appearance,(u,v)=>new Point(sprite.X+u*sprite.Width,sprite.Y+v*sprite.Height)) is {} geometry)
                    _view.Children.Add(SpriteShadowGuide.Visual(geometry,Layer==_shadowIndex?Brushes.DeepSkyBlue:Brushes.MediumPurple,
                        _view.Bounds.Size,"forge.object-shadow-silhouette"));
            }
            else Outline(BoundsFor(_shadowIndex),Brushes.MediumPurple,false);
        }
        if(_light.HasValue) LightOutline(BoundsFor(_lightIndex),Brushes.Gold,false);
        var rect = BoundsFor(Layer);
        if(Layer==_lightIndex)LightOutline(rect,Brushes.DeepSkyBlue,true);
        else if(Layer!=_shadowIndex||!HasSpriteShadow) Outline(rect, Brushes.DeepSkyBlue, true);

    }

    /// <summary>Represent the world-space reach as a circle, with four edge handles for radius.</summary>
    private void LightOutline(Rect r, IBrush brush, bool handles)
    {
        var ellipse = new Avalonia.Controls.Shapes.Ellipse{Width=r.Width,Height=r.Height,Stroke=brush,StrokeThickness=2,IsHitTestVisible=false};
        Canvas.SetLeft(ellipse,r.X);Canvas.SetTop(ellipse,r.Y);_view.Children.Add(ellipse);
        if(!handles)return;
        foreach(int i in new[]{1,3,5,7})
        {
            var p=Handles(r)[i];
            var dot=new Border{Width=8,Height=8,Background=brush,IsHitTestVisible=false};
            Canvas.SetLeft(dot,p.X-4);Canvas.SetTop(dot,p.Y-4);_view.Children.Add(dot);
        }
    }

    /// <summary>Draw an outline and optional handles using hit-test-independent visuals.</summary>
    private void Outline(Rect r, IBrush brush, bool handles)
    {
        var border = new Border { Width = r.Width, Height = r.Height, BorderBrush = brush,
            BorderThickness = new Thickness(2), IsHitTestVisible = false };
        Canvas.SetLeft(border, r.X); Canvas.SetTop(border, r.Y); _view.Children.Add(border);
        if (!handles) return;
        foreach (var p in Handles(r))
        {
            var dot = new Border { Width = 8, Height = 8, Background = brush, IsHitTestVisible = false };
            Canvas.SetLeft(dot, p.X - 4); Canvas.SetTop(dot, p.Y - 4); _view.Children.Add(dot);
        }
    }

    /// <summary>Keep handle ordering consistent with the drag calculations.</summary>
    private static Point[] Handles(Rect r) =>
        [r.TopLeft, new(r.Center.X, r.Top), r.TopRight, new(r.Right, r.Center.Y),
         r.BottomRight, new(r.Center.X, r.Bottom), r.BottomLeft, new(r.Left, r.Center.Y)];

    /// <summary>Pick a handle or begin translating the selected layer.</summary>
    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!_valid||(Layer==_shadowIndex&&HasSpriteShadow)||!e.GetCurrentPoint(_view).Properties.IsLeftButtonPressed) return;
        var p = e.GetPosition(_view); var r = BoundsFor(Layer);
        int index = Array.FindIndex(Handles(r), h => (h.X - p.X) * (h.X - p.X) + (h.Y - p.Y) * (h.Y - p.Y) <= 100);
        if (Layer==_lightIndex && index is not (1 or 3 or 5 or 7))return;
        if (index < 0 && !r.Contains(p)) return;
        _handle = index; _start = p; _startRect = r; _startPose = _pose; _startBox = _box; _startShadow=_shadow;_startLight=_light;_startZone=_zone;
        _drag = true; e.Pointer.Capture(_view); e.Handled = true;
    }

    /// <summary>Apply bounded changes to the draft while dragging.</summary>
    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (!_drag) return;
        var delta = e.GetPosition(_view) - _start;
        var t = _startPose.Value;
        if(Layer==_lightIndex&&_startLight is {} light)
        {
            var point=e.GetPosition(_view);var center=_startRect.Center;
            double distance=Math.Sqrt((point.X-center.X)*(point.X-center.X)+(point.Y-center.Y)*(point.Y-center.Y));
            _light=light with{Radius=(int)Math.Clamp(Math.Round(distance/_scale),16,2000)};
            SyncFields();Draw();return;
        }
        if (_handle < 0)
        {
            if (Layer == _colliderIndex && _startBox is { } b)
                _box = b with { OffsetX = Math.Clamp(b.OffsetX + delta.X / (_scale * t.ScaleX), -10000, 10000),
                    OffsetY = Math.Clamp(b.OffsetY + delta.Y / (_scale * t.ScaleY), -10000, 10000) };
            else if(Layer==_zoneIndex&&_startZone is {} zone)
                _zone=zone with{OffsetX=Math.Clamp(zone.OffsetX+delta.X/(_scale*t.ScaleX),-10000,10000),OffsetY=Math.Clamp(zone.OffsetY+delta.Y/(_scale*t.ScaleY),-10000,10000)};
            else if(Layer==_shadowIndex&&_startShadow is {} shadow)
                _shadow=shadow with{OffsetX=(int)Math.Clamp(Math.Round(shadow.OffsetX+delta.X/(_scale*t.ScaleX)),-2000,2000),
                    OffsetY=(int)Math.Clamp(Math.Round(shadow.OffsetY+delta.Y/(_scale*t.ScaleY)),-2000,2000)};
            else _pose = new(t with { PositionX = Math.Clamp(t.PositionX + delta.X / _scale,-10000,10000), PositionY = Math.Clamp(t.PositionY + delta.Y / _scale,-10000,10000) });
        }
        else
        {
            bool west = _handle is 0 or 6 or 7, east = _handle is 2 or 3 or 4;
            bool north = _handle is 0 or 1 or 2, south = _handle is 4 or 5 or 6;
            double w = Math.Max(2, _startRect.Width + (east ? delta.X : west ? -delta.X : 0));
            double h = Math.Max(2, _startRect.Height + (south ? delta.Y : north ? -delta.Y : 0));
            if (Layer == _colliderIndex && _startBox is { } b)
            {
                double width = Math.Clamp(w / (_scale * t.ScaleX), .1, 20000);
                double height = Math.Clamp(h / (_scale * t.ScaleY), .1, 20000);
                _box = b with { Width = width, Height = height,
                    OffsetX = Math.Clamp(b.OffsetX + (west ? -1 : east ? 1 : 0) * (width - b.Width) / 2, -10000, 10000),
                    OffsetY = Math.Clamp(b.OffsetY + (north ? -1 : south ? 1 : 0) * (height - b.Height) / 2, -10000, 10000) };
            }
            else if(Layer==_zoneIndex&&_startZone is {} zone)
            {
                double width=Math.Clamp(w/(_scale*t.ScaleX),.1,20000),height=Math.Clamp(h/(_scale*t.ScaleY),.1,20000);
                _zone=zone with{Width=width,Height=height,
                    OffsetX=Math.Clamp(zone.OffsetX+(west?-1:east?1:0)*(width-zone.Width)/2,-10000,10000),
                    OffsetY=Math.Clamp(zone.OffsetY+(north?-1:south?1:0)*(height-zone.Height)/2,-10000,10000)};
            }
            else if(Layer==_shadowIndex&&_startShadow is {} shadow)
            {
                int width=(int)Math.Clamp(Math.Round(w/(_scale*t.ScaleX)),4,2000);
                int height=(int)Math.Clamp(Math.Round(h/(_scale*t.ScaleY)),4,2000);
                _shadow=shadow with{Width=width,Height=height,
                    OffsetX=(int)Math.Clamp(Math.Round(shadow.OffsetX+(west?-1:east?1:0)*(width-shadow.Width)/2.0),-2000,2000),
                    OffsetY=(int)Math.Clamp(Math.Round(shadow.OffsetY+(north?-1:south?1:0)*(height-shadow.Height)/2.0),-2000,2000)};
            }
            else _pose = new(t with { ScaleX = west||east?Math.Clamp(w / (_spriteSize.Width * _scale), .000001,10):t.ScaleX,
                ScaleY = north||south?Math.Clamp(h / (_spriteSize.Height * _scale), .000001,10):t.ScaleY });
        }
        SyncFields();Draw();
    }
}
