using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Editors.KitbasherEditor.UvEditor.Operations;
using Editors.KitbasherEditor.UvEditor.Topology;
using Editors.KitbasherEditor.UvEditor.Viewing;
using Microsoft.Xna.Framework;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;

namespace Editors.KitbasherEditor.UvEditor.Presentation
{
    /// <summary>
    /// Read only view of the UV points and edges of the active channel. Wheel zooms around the cursor, middle or right drag pans,
    /// left click or drag selects (Shift adds, Ctrl toggles). All maths is in <see cref="UvViewTransform"/> and <see cref="UvHitTest"/>.
    /// </summary>
    public sealed class UvCanvas : FrameworkElement
    {
        private const float PickRadius = 8f;
        private const double DragThreshold = 4;
        private const float ZoomStep = 1.2f;
        private const float BoxPaddingPixels = 8f;
        private const float HandleHitRadius = 7f;
        private const float HandleHalfSize = 4f;
        private const float RotateOffsetPixels = 28f;

        private static readonly Brush Background = Freeze(new SolidColorBrush(Color.FromRgb(0x1e, 0x1e, 0x1e)));
        private static readonly Brush PointBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xe6, 0xf0, 0xff)));
        private static readonly Pen PointOutlinePen = FreezePen(new Pen(new SolidColorBrush(Color.FromArgb(0xe0, 0x10, 0x10, 0x10)), 1));
        private static readonly Brush SelectedBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xff, 0xc8, 0x3c)));
        private static readonly Brush BoxFill = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0xff, 0xc8, 0x3c)));
        private static readonly Pen BoxPen = FreezePen(new Pen(SelectedBrush, 1));
        private static readonly Brush SelectionBoxFill = Freeze(new SolidColorBrush(Color.FromArgb(0x18, 0xff, 0xc8, 0x3c)));
        private static readonly Pen SelectionBoxPen = FreezePen(new Pen(SelectedBrush, 1) { DashStyle = DashStyles.Dash });
        private static readonly Pen HandleLinePen = FreezePen(new Pen(SelectedBrush, 1));
        private static readonly Brush HandleFill = Freeze(new SolidColorBrush(Color.FromRgb(0xf5, 0xf5, 0xf5)));
        private static readonly Pen HandlePen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20)), 1));
        private static readonly Brush EdgeBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x4a, 0x5a, 0x70)));
        private static readonly Brush SeamBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xe0, 0x6c, 0x3c)));
        private static readonly Pen UnitSquarePen = FreezePen(new Pen(new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80)), 1));
        private static readonly Pen GridPen = FreezePen(new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0xff, 0xff, 0xff)), 1));
        private static readonly Pen GridMajorPen = FreezePen(new Pen(new SolidColorBrush(Color.FromArgb(0x80, 0xff, 0xff, 0xff)), 1));
        private static readonly Brush CheckerBrush = CreateCheckerBrush();

        private readonly UvViewTransform _view = new();
        private UvEditorViewModel? _viewModel;
        private Geometry? _edgeGeometry;
        private Geometry? _seamGeometry;
        private IReadOnlyList<UvEdge> _edges = [];
        private Geometry? _moveStaticEdges;
        private Geometry? _moveStaticSeams;
        private List<UvEdge> _movingEdges = [];
        private BitmapSource? _textureBitmap;
        private int _textureBitmapVersion = -1;
        private bool _fitted;
        private UvChannel _fittedChannel;

        private Point? _leftStart;
        private Point _leftCurrent;
        private bool _boxing;
        private bool _pressedOnPoint;
        private bool _moveStarted;
        private bool _moveRefused;
        private UvBoxHandle _handle;
        private UvSelectionBox? _handleBox;
        private Point? _panLast;

        public UvCanvas()
        {
            ClipToBounds = true;
            Focusable = true;
            DataContextChanged += (_, _) => AttachViewModel();
            Unloaded += (_, _) => DetachViewModel();
        }

        public void Fit()
        {
            FitToContent();
            InvalidateVisual();
        }

        /// <summary>Shows every UV point of the channel, whether it is inside 0..1 or not. Returns false while there is nothing to fit to.</summary>
        private bool FitToContent()
        {
            if (_viewModel?.Topology == null || _view.ViewSize.X <= 0 || _view.ViewSize.Y <= 0)
                return false;

            var channel = _viewModel.Topology.Channel(_viewModel.SelectedChannel);
            _view.FitContent(Enumerable.Range(0, channel.PointCount).Select(channel.PositionOfPoint));
            _fitted = true;
            _fittedChannel = _viewModel.SelectedChannel;
            return true;
        }

        private void AttachViewModel()
        {
            DetachViewModel();
            _viewModel = DataContext as UvEditorViewModel;
            if (_viewModel == null)
                return;

            _viewModel.GeometryChanged += OnGeometryChanged;
            _viewModel.SelectionChanged += InvalidateVisual;
            _viewModel.DisplayChanged += InvalidateVisual;
            _viewModel.PreviewChanged += OnPreviewChanged;
            OnGeometryChanged();
        }

        private void DetachViewModel()
        {
            if (_viewModel == null)
                return;

            _viewModel.GeometryChanged -= OnGeometryChanged;
            _viewModel.SelectionChanged -= InvalidateVisual;
            _viewModel.DisplayChanged -= InvalidateVisual;
            _viewModel.PreviewChanged -= OnPreviewChanged;
            _viewModel = null;
        }

        private void OnGeometryChanged()
        {
            _edgeGeometry = null;
            _seamGeometry = null;
            _edges = [];
            ResetMoveCache();

            var topology = _viewModel?.Topology;
            if (topology != null && _viewModel != null)
            {
                var channel = topology.Channel(_viewModel.SelectedChannel);
                _edges = UvEdges.Build(topology, _viewModel.SelectedChannel);
                _edgeGeometry = BuildEdgeGeometry(channel, _edges.Where(x => !x.IsSeam), null, UvAffine.Identity);
                _seamGeometry = BuildEdgeGeometry(channel, _edges.Where(x => x.IsSeam), null, UvAffine.Identity);

                if (!_fitted || _fittedChannel != _viewModel.SelectedChannel)
                    FitToContent();
            }

            InvalidateVisual();
        }

        private void OnPreviewChanged()
        {
            if (_viewModel?.IsMoving != true)
                ResetMoveCache();
            InvalidateVisual();
        }

        private void ResetMoveCache()
        {
            _moveStaticEdges = null;
            _moveStaticSeams = null;
            _movingEdges = [];
        }

        /// <summary>Splits the edges into the ones that stay put and the ones with an end that is being moved, so a drag only rebuilds the second kind.</summary>
        private void BuildMoveCache(UvChannelTopology channel, HashSet<int> moving)
        {
            var still = new List<UvEdge>();
            _movingEdges = [];
            foreach (var edge in _edges)
            {
                if (moving.Contains(edge.PointA) || moving.Contains(edge.PointB))
                    _movingEdges.Add(edge);
                else
                    still.Add(edge);
            }

            _moveStaticEdges = BuildEdgeGeometry(channel, still.Where(x => !x.IsSeam), null, UvAffine.Identity);
            _moveStaticSeams = BuildEdgeGeometry(channel, still.Where(x => x.IsSeam), null, UvAffine.Identity);
        }

        private static Geometry BuildEdgeGeometry(UvChannelTopology channel, IEnumerable<UvEdge> edges, HashSet<int>? moving, UvAffine transform)
        {
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                foreach (var edge in edges)
                {
                    var a = channel.PositionOfPoint(edge.PointA);
                    var b = channel.PositionOfPoint(edge.PointB);
                    if (moving != null)
                    {
                        if (moving.Contains(edge.PointA))
                            a = transform.Apply(a);
                        if (moving.Contains(edge.PointB))
                            b = transform.Apply(b);
                    }

                    context.BeginFigure(new Point(a.X, a.Y), false, false);
                    context.LineTo(new Point(b.X, b.Y), true, false);
                }
            }

            geometry.Freeze();
            return geometry;
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            _view.Resize(new Vector2((float)sizeInfo.NewSize.Width, (float)sizeInfo.NewSize.Height));
            if (!_fitted && sizeInfo.NewSize.Width > 0 && sizeInfo.NewSize.Height > 0)
                FitToContent();
        }

        protected override void OnRender(DrawingContext dc)
        {
            var bounds = new Rect(RenderSize);
            dc.DrawRectangle(Background, null, bounds);

            var zoom = _view.Zoom;
            var origin = _view.Origin;
            var topLeft = _view.ToScreen(Vector2.Zero);
            var bottomRight = _view.ToScreen(Vector2.One);
            var unitRect = new Rect(new Point(topLeft.X, topLeft.Y), new Point(bottomRight.X, bottomRight.Y));
            DrawTexture(dc, unitRect);
            if (_viewModel?.ShowGrid == true)
                DrawGrid(dc, bounds);
            dc.DrawRectangle(null, UnitSquarePen, unitRect);

            var topology = _viewModel?.Topology;
            if (topology == null || _viewModel == null)
                return;

            dc.PushTransform(new MatrixTransform(zoom, 0, 0, zoom, origin.X, origin.Y));
            var thickness = 1.0 / zoom;
            var channelTopology = topology.Channel(_viewModel.SelectedChannel);
            var moving = _viewModel.IsMoving ? _viewModel.MovingPoints.ToHashSet() : null;
            var transform = moving != null ? _viewModel.MoveTransform : UvAffine.Identity;
            if (moving != null)
            {
                if (_moveStaticEdges == null)
                    BuildMoveCache(channelTopology, moving);

                var movingNormal = BuildEdgeGeometry(channelTopology, _movingEdges.Where(x => !x.IsSeam), moving, transform);
                var movingSeams = BuildEdgeGeometry(channelTopology, _movingEdges.Where(x => x.IsSeam), moving, transform);
                dc.DrawGeometry(null, new Pen(EdgeBrush, thickness), _moveStaticEdges);
                dc.DrawGeometry(null, new Pen(EdgeBrush, thickness), movingNormal);
                dc.DrawGeometry(null, new Pen(SeamBrush, thickness * 1.5), _moveStaticSeams);
                dc.DrawGeometry(null, new Pen(SeamBrush, thickness * 1.5), movingSeams);
            }
            else
            {
                if (_edgeGeometry != null)
                    dc.DrawGeometry(null, new Pen(EdgeBrush, thickness), _edgeGeometry);
                if (_seamGeometry != null)
                    dc.DrawGeometry(null, new Pen(SeamBrush, thickness * 1.5), _seamGeometry);
            }
            dc.Pop();

            DrawPoints(dc, channelTopology, _viewModel.Selection, bounds, moving, transform);
            DrawSelectionBox(dc, channelTopology);

            if (_boxing && _leftStart is { } start)
                dc.DrawRectangle(BoxFill, BoxPen, new Rect(start, _leftCurrent));
        }

        private void DrawTexture(DrawingContext dc, Rect unitRect)
        {
            var image = _viewModel?.TextureImage;
            if (image == null || _viewModel == null)
            {
                _textureBitmap = null;
                _textureBitmapVersion = -1;
                return;
            }

            if (_textureBitmap == null || _textureBitmapVersion != _viewModel.TextureVersion)
            {
                var pixels = image.Render(_viewModel.ChannelMask);
                var bitmap = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Bgra32, null, pixels, image.Width * 4);
                bitmap.Freeze();
                _textureBitmap = bitmap;
                _textureBitmapVersion = _viewModel.TextureVersion;
            }

            // Pixels are shown as blocks once a texel is larger than 2 screen pixels, and smoothed otherwise
            var magnified = unitRect.Width / image.Width > 2;
            var group = new DrawingGroup();
            RenderOptions.SetBitmapScalingMode(group, magnified ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.Linear);
            using (var groupContext = group.Open())
            {
                // UV outside 0..1 samples the texture again, so the texture repeats around the unit square, dimmed so the real tile stays clear
                if (_viewModel.ShowRepeat && unitRect.Width >= 8 && unitRect.Height >= 8)
                {
                    var repeated = new ImageBrush(_textureBitmap)
                    {
                        TileMode = TileMode.Tile,
                        Stretch = Stretch.Fill,
                        ViewportUnits = BrushMappingMode.Absolute,
                        Viewport = unitRect,
                        Opacity = 0.4,
                    };
                    groupContext.DrawRectangle(repeated, null, new Rect(RenderSize));
                }

                groupContext.DrawImage(_textureBitmap, unitRect);
            }

            dc.DrawRectangle(CheckerBrush, null, unitRect);
            dc.DrawDrawing(group);
        }

        private void DrawGrid(DrawingContext dc, Rect bounds)
        {
            var lines = UvGrid.Lines(_view);
            foreach (var line in lines.Vertical)
            {
                var x = _view.ToScreen(new Vector2(line.Position, 0)).X;
                dc.DrawLine(line.IsMajor ? GridMajorPen : GridPen, new Point(x, bounds.Top), new Point(x, bounds.Bottom));
            }

            foreach (var line in lines.Horizontal)
            {
                var y = _view.ToScreen(new Vector2(0, line.Position)).Y;
                dc.DrawLine(line.IsMajor ? GridMajorPen : GridPen, new Point(bounds.Left, y), new Point(bounds.Right, y));
            }
        }

        private static Brush CreateCheckerBrush()
        {
            var light = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50));
            var dark = new SolidColorBrush(Color.FromRgb(0x3a, 0x3a, 0x3a));
            var tile = new DrawingGroup();
            tile.Children.Add(new GeometryDrawing(dark, null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
            tile.Children.Add(new GeometryDrawing(light, null, new RectangleGeometry(new Rect(0, 0, 8, 8))));
            tile.Children.Add(new GeometryDrawing(light, null, new RectangleGeometry(new Rect(8, 8, 8, 8))));
            var brush = new DrawingBrush(tile)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, 16, 16),
                ViewportUnits = BrushMappingMode.Absolute,
            };
            brush.Freeze();
            return brush;
        }

        /// <summary>The box around the selected points of the baseline, drawn under the transform that is being applied. The handles are only shown while nothing is being dragged.</summary>
        private UvSelectionBox? CurrentBox(UvChannelTopology channel)
        {
            if (_viewModel?.Selection is not { Count: > 0 } selection)
                return null;

            return UvSelectionBox.FromPoints(channel, _viewModel.IsMoving ? _viewModel.MovingPoints : selection.Points());
        }

        private void DrawSelectionBox(DrawingContext dc, UvChannelTopology channel)
        {
            var box = CurrentBox(channel);
            if (box == null || _viewModel == null)
                return;

            var transform = _viewModel.IsMoving ? _viewModel.MoveTransform : UvAffine.Identity;
            var padded = box.Inflated(BoxPaddingPixels / _view.Zoom);
            Point Screen(float u, float v)
            {
                var screen = _view.ToScreen(transform.Apply(new Vector2(u, v)));
                return new Point(screen.X, screen.Y);
            }

            var outline = new StreamGeometry();
            using (var context = outline.Open())
            {
                context.BeginFigure(Screen(padded.Min.X, padded.Min.Y), true, true);
                context.LineTo(Screen(padded.Max.X, padded.Min.Y), true, false);
                context.LineTo(Screen(padded.Max.X, padded.Max.Y), true, false);
                context.LineTo(Screen(padded.Min.X, padded.Max.Y), true, false);
            }

            outline.Freeze();
            dc.DrawGeometry(SelectionBoxFill, SelectionBoxPen, outline);
            if (_viewModel.IsMoving)
                return;

            if (box.IsAvailable(UvBoxHandle.Rotate))
            {
                var top = box.HandleScreenPosition(_view, UvBoxHandle.Top, BoxPaddingPixels, RotateOffsetPixels);
                var rotate = box.HandleScreenPosition(_view, UvBoxHandle.Rotate, BoxPaddingPixels, RotateOffsetPixels);
                dc.DrawLine(HandleLinePen, new Point(top.X, top.Y), new Point(rotate.X, rotate.Y));
                dc.DrawEllipse(HandleFill, HandlePen, new Point(rotate.X, rotate.Y), HandleHalfSize + 1, HandleHalfSize + 1);
            }

            UvBoxHandle[] scaleHandles =
            [
                UvBoxHandle.TopLeft, UvBoxHandle.Top, UvBoxHandle.TopRight, UvBoxHandle.Right,
                UvBoxHandle.BottomRight, UvBoxHandle.Bottom, UvBoxHandle.BottomLeft, UvBoxHandle.Left,
            ];
            foreach (var handle in scaleHandles)
            {
                if (!box.IsAvailable(handle))
                    continue;

                var position = box.HandleScreenPosition(_view, handle, BoxPaddingPixels, RotateOffsetPixels);
                dc.DrawRectangle(HandleFill, HandlePen, new Rect(position.X - HandleHalfSize, position.Y - HandleHalfSize, HandleHalfSize * 2, HandleHalfSize * 2));
            }
        }

        private void DrawPoints(DrawingContext dc, UvChannelTopology channel, UvSelectionModel? selection, Rect bounds, HashSet<int>? moving, UvAffine transform)
        {
            var normal = new StreamGeometry();
            var selected = new StreamGeometry();
            using (var normalContext = normal.Open())
            using (var selectedContext = selected.Open())
            {
                for (var point = 0; point < channel.PointCount; point++)
                {
                    var position = channel.PositionOfPoint(point);
                    if (moving != null && moving.Contains(point))
                        position = transform.Apply(position);

                    var screen = _view.ToScreen(position);
                    if (screen.X < bounds.Left - 8 || screen.X > bounds.Right + 8 || screen.Y < bounds.Top - 8 || screen.Y > bounds.Bottom + 8)
                        continue;

                    var isSelected = selection?.IsSelected(point) == true;
                    var half = isSelected ? 3.5 : 2.5;
                    var context = isSelected ? selectedContext : normalContext;
                    context.BeginFigure(new Point(screen.X - half, screen.Y - half), true, true);
                    context.LineTo(new Point(screen.X + half, screen.Y - half), true, false);
                    context.LineTo(new Point(screen.X + half, screen.Y + half), true, false);
                    context.LineTo(new Point(screen.X - half, screen.Y + half), true, false);
                }
            }

            normal.Freeze();
            selected.Freeze();
            dc.DrawGeometry(PointBrush, PointOutlinePen, normal);
            dc.DrawGeometry(SelectedBrush, PointOutlinePen, selected);
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            var position = e.GetPosition(this);
            _view.ZoomAt(ToVector(position), e.Delta > 0 ? ZoomStep : 1f / ZoomStep);
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();

            if (e.ChangedButton == MouseButton.Left)
            {
                _leftStart = e.GetPosition(this);
                _leftCurrent = _leftStart.Value;
                _boxing = false;
                _moveStarted = false;
                _moveRefused = false;
                _handle = UvBoxHandle.None;
                _handleBox = null;
                var insideBox = false;
                if (_viewModel is { IsMoving: false, Topology: { } topology })
                {
                    var box = CurrentBox(topology.Channel(_viewModel.SelectedChannel));
                    var hit = box?.HitTest(_view, ToVector(_leftStart.Value), HandleHitRadius, BoxPaddingPixels, RotateOffsetPixels) ?? UvBoxHandle.None;
                    if (hit == UvBoxHandle.Inside)
                    {
                        insideBox = true;
                    }
                    else if (hit != UvBoxHandle.None)
                    {
                        _handle = hit;
                        _handleBox = box;
                    }
                }

                // A press on a point selects it first. A press inside the box, on empty space, drags the whole selection, unless Shift or Ctrl asks for a rubber band
                var modifiers = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
                _pressedOnPoint = _handle == UvBoxHandle.None && (PressOnPoint(_leftStart.Value) || (insideBox && !modifiers));
                CaptureMouse();
            }
            else if (e.ChangedButton is MouseButton.Middle or MouseButton.Right)
            {
                _panLast = e.GetPosition(this);
                CaptureMouse();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var position = e.GetPosition(this);

            if (_panLast is { } last)
            {
                _view.Pan(ToVector(position) - ToVector(last));
                _panLast = position;
                InvalidateVisual();
            }
            else if (_leftStart is { } start)
            {
                _leftCurrent = position;
                var dragged = (position - start).Length >= DragThreshold;

                if (_handle != UvBoxHandle.None && _handleBox != null && _viewModel != null)
                {
                    if (dragged && !_moveStarted && !_moveRefused)
                    {
                        _moveStarted = _viewModel.BeginMove();
                        _moveRefused = !_moveStarted;
                    }

                    if (_moveStarted)
                        _viewModel.UpdateTransform(HandleTransform(_handleBox, _handle, start, position));
                    return;
                }

                if (_pressedOnPoint && _viewModel != null)
                {
                    if (dragged && !_moveStarted && !_moveRefused)
                    {
                        _moveStarted = _viewModel.BeginMove();
                        _moveRefused = !_moveStarted;
                    }

                    if (_moveStarted)
                        _viewModel.UpdateMove(new Vector2((float)(position.X - start.X), (float)(position.Y - start.Y)) / _view.Zoom);
                    return;
                }

                if (!_boxing && dragged)
                    _boxing = true;
                if (_boxing)
                    InvalidateVisual();
            }
            else
            {
                UpdateCursor(position);
            }
        }

        private UvAffine HandleTransform(UvSelectionBox box, UvBoxHandle handle, Point start, Point current)
        {
            var startUv = _view.ToUv(ToVector(start));
            var currentUv = _view.ToUv(ToVector(current));
            var shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            return handle == UvBoxHandle.Rotate
                ? box.Rotate(startUv, currentUv, snap: shift)
                : box.Scale(handle, startUv, currentUv, uniform: shift, fromCenter: Keyboard.Modifiers.HasFlag(ModifierKeys.Alt));
        }

        private void UpdateCursor(Point position)
        {
            var handle = UvBoxHandle.None;
            if (_viewModel is { IsMoving: false, Topology: { } topology })
            {
                var box = CurrentBox(topology.Channel(_viewModel.SelectedChannel));
                handle = box?.HitTest(_view, ToVector(position), HandleHitRadius, BoxPaddingPixels, RotateOffsetPixels) ?? UvBoxHandle.None;
            }

            Cursor = handle switch
            {
                UvBoxHandle.Inside => Cursors.SizeAll,
                UvBoxHandle.Rotate => Cursors.Cross,
                UvBoxHandle.TopLeft or UvBoxHandle.BottomRight => Cursors.SizeNWSE,
                UvBoxHandle.TopRight or UvBoxHandle.BottomLeft => Cursors.SizeNESW,
                UvBoxHandle.Top or UvBoxHandle.Bottom => Cursors.SizeNS,
                UvBoxHandle.Left or UvBoxHandle.Right => Cursors.SizeWE,
                _ => null,
            };
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            if (_leftStart == null)
                Cursor = null;
        }

        /// <summary>A press on a point without Shift or Ctrl selects it when it is not selected yet, and makes a drag move the selection.</summary>
        private bool PressOnPoint(Point position)
        {
            var topology = _viewModel?.Topology;
            if (topology == null || _viewModel?.Selection == null || Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                return false;

            var hit = UvHitTest.PointAt(topology.Channel(_viewModel.SelectedChannel), _view, ToVector(position), PickRadius);
            if (hit < 0)
                return false;

            if (!_viewModel.Selection.IsSelected(hit))
                _viewModel.ApplyCanvasSelection([hit], UvSelectMode.Replace);
            return true;
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);

            if (e.ChangedButton == MouseButton.Left && _leftStart is { } start)
            {
                var end = e.GetPosition(this);
                var wasBoxing = _boxing;
                var moved = _moveStarted;
                var refused = _moveRefused;
                var onHandle = _handle != UvBoxHandle.None;
                _leftStart = null;
                _boxing = false;
                _pressedOnPoint = false;
                _moveStarted = false;
                _moveRefused = false;
                _handle = UvBoxHandle.None;
                _handleBox = null;

                // The move is kept before the capture goes, because losing the capture in the middle of a drag cancels it
                if (moved)
                    _viewModel?.CommitMove();
                else if (!refused && !onHandle)
                    Select(start, end, wasBoxing);
                ReleaseMouseCapture();
                InvalidateVisual();
            }
            else if (e.ChangedButton is MouseButton.Middle or MouseButton.Right && _panLast != null)
            {
                _panLast = null;
                ReleaseMouseCapture();
            }
        }

        private void Select(Point start, Point end, bool box)
        {
            var topology = _viewModel?.Topology;
            if (topology == null || _viewModel == null)
                return;

            var channel = topology.Channel(_viewModel.SelectedChannel);
            var mode = UvSelectMode.Replace;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
                mode = UvSelectMode.Toggle;
            else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                mode = UvSelectMode.Add;

            IEnumerable<int> points;
            if (box)
            {
                points = UvHitTest.PointsInRect(channel, _view, ToVector(start), ToVector(end));
            }
            else
            {
                var hit = UvHitTest.PointAt(channel, _view, ToVector(end), PickRadius);
                points = hit >= 0 ? [hit] : [];
            }

            _viewModel.ApplyCanvasSelection(points, mode);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_viewModel == null)
                return;

            if (e.Key == Key.Escape && _viewModel.IsMoving)
            {
                AbortMove();
                e.Handled = true;
            }
            else if (e.Key == Key.Z && Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && !_viewModel.IsMoving)
            {
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                    _viewModel.Redo();
                else
                    _viewModel.Undo();
                e.Handled = true;
            }
            else if (e.Key == Key.Y && Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && !_viewModel.IsMoving)
            {
                _viewModel.Redo();
                e.Handled = true;
            }
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (_viewModel?.IsMoving == true)
                AbortMove();
        }

        /// <summary>Esc, or losing the mouse in the middle of a drag: the mesh goes back to what it was.</summary>
        private void AbortMove()
        {
            _leftStart = null;
            _boxing = false;
            _pressedOnPoint = false;
            _moveStarted = false;
            _moveRefused = false;
            _handle = UvBoxHandle.None;
            _handleBox = null;
            _viewModel?.CancelMove();
            if (IsMouseCaptured)
                ReleaseMouseCapture();
            InvalidateVisual();
        }

        private static Vector2 ToVector(Point point) => new((float)point.X, (float)point.Y);

        private static Brush Freeze(SolidColorBrush brush)
        {
            brush.Freeze();
            return brush;
        }

        private static Pen FreezePen(Pen pen)
        {
            pen.Freeze();
            return pen;
        }
    }
}
