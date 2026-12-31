using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private bool _stampMode;
    private bool _stampCollider;
    private SceneStampShape _stampShape;
    private (int X, int Y)? _stampStart;
    private const int StampLimit = GridBrushStroke.Limit;

    /// <summary>Arms an atomic two-point shape using the selected project sprite and explicit mode.</summary>
    private void OnStampSpriteClick(object? sender, RoutedEventArgs e)
    {
        if (_spritePickerMode) CancelSpritePlacement();
        if (_placementAsset is not null)
        {
            var wasStamp = _stampMode;
            CancelSpritePlacement();
            if (wasStamp) { SetStatus(EditorLocalization.Get("SpritePlacementCancelled")); return; }
        }
        if (_currentScene is null || _dragEntityId.HasValue || _switching || _confirming || _saving ||
            SpriteAssetsList.SelectedItem is not SpriteAssetEntry entry ||
            _assetPreviewBitmap is null || !IsUsableSpriteAsset(entry.AssetPath)) return;
        _placementAsset = entry.AssetPath;
        _placementRegion = _assetRegion;
        _stampMode = true;
        _stampShape=Enum.IsDefined((SceneStampShape)StampShapeInput.SelectedIndex)?
            (SceneStampShape)StampShapeInput.SelectedIndex:SceneStampShape.Rectangle;
        StampShapeInput.IsEnabled=false;
        _stampCollider = StampColliderInput.IsChecked == true;
        StampColliderInput.IsEnabled = false;
        SpritePlacementHint.IsVisible = true;
        SpritePlacementMessage.Text = EditorLocalization.Get(_stampShape==SceneStampShape.Line?"StampFirstPoint":"StampFirstCorner");
        StampSpriteButton.Content = EditorLocalization.Get("CancelSpritePlacement");
        SetStatus(EditorLocalization.Get(_stampShape==SceneStampShape.Line?"StampFirstPoint":"StampFirstCorner"));
    }

    /// <summary>Converts screen coordinates to a valid integer grid index, including scene boundaries.</summary>
    private (int X, int Y)? StampCell(Point point)
    {
        var world = PlacementTransform(point, false);
        if (world is null) return null;
        var limit = 10000 / _gridStep;
        return (Math.Clamp((int)Math.Round(world.Value.PositionX / _gridStep), -limit, limit),
            Math.Clamp((int)Math.Round(world.Value.PositionY / _gridStep), -limit, limit));
    }

    /// <summary>Paint exact cells on a single noninteractive drawing surface; large invalid shapes allocate no markers.</summary>
    private sealed class StampShapePreview:Control
    {
        private GridStampPlan? _plan;
        internal void ShowPlan(GridStampPlan plan){_plan=plan;InvalidateVisual();}
        public override void Render(DrawingContext context)
        {
            base.Render(context);
            if(_plan is not {} plan||Bounds.Width<=0||Bounds.Height<=0)return;
            var fill=new SolidColorBrush(Color.Parse(plan.Exceeded?"#40FF3333":"#408AA9FF"));
            var pen=new Pen(plan.Exceeded?Brushes.Red:Brushes.Orange,1);
            // Filled rectangles and one-dimensional lines need only a single draw operation.
            if(plan.Exceeded||plan.Count==((long)plan.Right-plan.Left+1)*((long)plan.Bottom-plan.Top+1))
            {
                context.DrawRectangle(fill,pen,new Rect(Bounds.Size));
                return;
            }
            double width=Bounds.Width/((long)plan.Right-plan.Left+1),height=Bounds.Height/((long)plan.Bottom-plan.Top+1);
            foreach(var (x,y) in plan.Cells)
            {
                var cell=new Rect(((long)x-plan.Left)*width,((long)y-plan.Top)*height,width,height);
                context.DrawRectangle(fill,pen,cell);
            }
        }
    }

    /// <summary>Draw a camera-correct preview of precisely the selected cells and the atomic operation count.</summary>
    private void UpdateStampGhost(Point point)
    {
        if (StampCell(point) is not { } cell) return;
        var plan=GridStampPlan.Build(_stampShape,_stampStart??cell,cell);
        var start=ScreenCenter(new ForgeTransform2D((plan.Left-0.5)*_gridStep,(plan.Top-0.5)*_gridStep,0,1,1));
        var end=ScreenCenter(new ForgeTransform2D((plan.Right+0.5)*_gridStep,(plan.Bottom+0.5)*_gridStep,0,1,1));
        if(_ghost is null)
        {
            var preview=new StampShapePreview{Name="SceneStampPreview",IsHitTestVisible=false,ClipToBounds=true};
            var count=new TextBlock{IsHitTestVisible=false,Foreground=Brushes.White,FontSize=11,
                HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Center,VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center};
            _ghost=new Border{IsHitTestVisible=false,Child=new Grid{Children={preview,count}}};
        }
        var overlay=(Grid)_ghost.Child!;
        ((StampShapePreview)overlay.Children[0]).ShowPlan(plan);
        ((TextBlock)overlay.Children[1]).Text=EditorLocalization.Format("StampCellCount",plan.Count);
        _ghost.Width=end.X-start.X;_ghost.Height=end.Y-start.Y;
        Canvas.SetLeft(_ghost,start.X);Canvas.SetTop(_ghost,start.Y);
        if(_ghost.Parent is null)SceneCanvas.Children.Add(_ghost);
    }

    /// <summary>Commit exactly the previewed two-point shape in one history entry, preserving existing objects.</summary>
    private bool TryStampSprite(Point point,string path)
    {
        if(_currentScene is null||StampCell(point) is not {} cell)return true;
        if(_stampStart is null)
        {
            _stampStart=cell;
            SpritePlacementMessage.Text=EditorLocalization.Get(_stampShape==SceneStampShape.Line?"StampSecondPoint":"StampSecondCorner");
            SetStatus(SpritePlacementMessage.Text);
            UpdateStampGhost(point);return true;
        }
        var plan=GridStampPlan.Build(_stampShape,_stampStart.Value,cell);
        if(plan.Exceeded)
        {
            SetStatus(EditorLocalization.Get("StampLimit"));UpdateStampGhost(point);return true;
        }
        CommitGridCells(path,plan.Cells,_stampCollider,_placementRegion);
        return true;
    }

    /// <summary>Creates one atomic grid edit shared by rectangle and freehand tools.</summary>
    private bool CommitGridCells(string path, IReadOnlyList<(int X, int Y)> cells, bool collider, TileSourceRect? region = null)
    {
        if (_currentScene is null || cells.Count == 0 || cells.Count > StampLimit) return false;
        if (!IsUsableSpriteAsset(path) || SceneSpriteRegion.Pixels(GetSpriteBitmap(path), region) is not { } pixels)
        {
            CancelSpritePlacement();
            SetStatus(EditorLocalization.Get("SpriteUnavailable"));
            return false;
        }
        // Match the existing sprite geometry; uniform scale fits the largest dimension inside the grid cell.
        var geometry = GridSpriteGeometry.Fit(pixels.Width, pixels.Height,_gridStep);
        var scale = geometry.Scale;
        var occupied = _currentScene.Entities
            .Where(entity => ForgeSceneSprite2D.ReadAssetPath(entity) == path && SceneSpriteRegion.Read(entity) == region)
            .Select(ForgeSceneTransform2D.Read)
            .Select(transform => (transform.PositionX, transform.PositionY)).ToHashSet();
        var created = new List<ForgeSceneEntity>(cells.Count);
        foreach (var (x, y) in cells)
        {
            var worldX = (double)x * _gridStep; var worldY = (double)y * _gridStep;
            if (!occupied.Add((worldX, worldY))) continue;
            var entity = WithLibrarySprite(CreateSceneEntity(Path.GetFileNameWithoutExtension(path)), path, region);
            entity = ForgeSceneTransform2D.Write(entity, new ForgeTransform2D(worldX, worldY, 0, scale, scale));
            if (collider)
            {
                // Local dimensions use the image aspect ratio, before applying the uniform cell scale.
                entity = SceneBox2D.Write(entity, new SceneBox2D(geometry.Width, geometry.Height));
            }
            created.Add(entity);
        }
        // The native renderer has a 4096-command frame capacity; a large fill must not make a playable scene exceed it.
        if (created.Count > 0 && _currentScene.Entities.Length > 4096 - created.Count)
        {
            SetStatus(EditorLocalization.Get("StampSceneLimit"));
            return false;
        }
        CancelSpritePlacement();
        if (created.Count > 0)
        {
            RememberScene();
            _currentScene = _currentScene with { Entities = _currentScene.Entities.Concat(created).ToArray() };
            RefreshHierarchy(selectionIds: created.Select(entity => entity.Id).ToArray());
        }
        SetStatus(EditorLocalization.Format("StampDone", created.Count, cells.Count - created.Count));
        return true;
    }
}
