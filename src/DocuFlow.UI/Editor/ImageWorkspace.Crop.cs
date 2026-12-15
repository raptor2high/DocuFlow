using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DocuFlow.UI.Editor;

public partial class ImageWorkspace
{
    [Flags]
    private enum CropHandle { Draw = 0, Left = 1, Right = 2, Top = 4, Bottom = 8, Move = 16 }

    private readonly record struct CropDrag(Point Origin, Rect StartingBox, CropHandle Handle);
    private readonly record struct CropEdit(Int32Rect Bounds, Rect SampleArea, int SourceWidth, int SourceHeight, double Angle);

    private const string CropHint = "Drag to frame the picture · Adjust the sides or corners · Enter to crop";
    private Rect _cropBox = Rect.Empty;
    private Rect _requestedCropBox = Rect.Empty;
    private CropDrag? _cropDrag;
    private bool _dragThresholdReached;
    private Point? _panStart;
    private Vector _panOffsets;
    private Button? _cropApply;
    private Button? _inspectorCropApply;
    private readonly List<(RadioButton Button, double? Ratio)> _cropPresets = [];
    private bool _syncCropPresets;

    private Point CropCenter => new(_pixelWidth / 2d, _pixelHeight / 2d);
    private bool CanCrop => _tool == "Crop" && !_cropBox.IsEmpty && _cropBox.Width >= 1 && _cropBox.Height >= 1;

    private void ResetCrop()
    {
        _cropDrag = null;
        if (Mouse.Captured == CanvasViewport) CanvasViewport.ReleaseMouseCapture();
        _cropBox = Rect.Empty;
        _requestedCropBox = Rect.Empty;
        _cropRatio = null;
        CropRotation.Angle = 0;
        AnnotationRotation.Angle = 0;
        CropOverlay.Visibility = Visibility.Collapsed;
        _cropPresets.Clear();
        _cropApply = null;
        _inspectorCropApply = null;
        CanvasViewport.Cursor = null;
    }

    private void SetCropRatio(double? ratio)
    {
        if (_syncCropPresets) return;
        if (_tool != "Crop") _tools["Crop"].IsChecked = true;
        if (_cropRatio == ratio) return;
        _cropRatio = ratio;
        if (!_cropBox.IsEmpty && ratio is double aspect)
        {
            double width = Math.Min(_cropBox.Width, _cropBox.Height * aspect);
            double height = width / aspect;
            _cropBox.Inflate((width - _cropBox.Width) / 2, (height - _cropBox.Height) / 2);
        }
        _requestedCropBox = _cropBox;
        UpdateCropGuide();
    }

    private void SyncCropControls()
    {
        _syncCropPresets = true;
        foreach (var (button, ratio) in _cropPresets) button.IsChecked = _cropRatio == ratio;
        _syncCropPresets = false;
        bool ready = CanCrop && _cropDrag is null;
        if (_cropApply is not null) _cropApply.IsEnabled = ready;
        if (_inspectorCropApply is not null) _inspectorCropApply.IsEnabled = ready;
    }

    private void SetCropAngle(double angle)
    {
        CropRotation.Angle = angle;
        AnnotationRotation.Angle = angle;
        if (!_requestedCropBox.IsEmpty)
        {
            var center = CropCenter;
            _cropBox = LimitCrop(new Rect(center, center), _requestedCropBox);
        }
        UpdateCropGuide();
    }

    private Point ToImagePoint(Point p) => new(p.X * _pixelWidth / CanvasPicture.Width, p.Y * _pixelHeight / CanvasPicture.Height);
    private Point ToCanvasPoint(Point p) => new(p.X * CanvasPicture.Width / _pixelWidth, p.Y * CanvasPicture.Height / _pixelHeight);

    private Matrix InverseCropRotation()
    {
        var center = CropCenter;
        var matrix = Matrix.Identity;
        matrix.RotateAt(-CropRotation.Angle, center.X, center.Y);
        return matrix;
    }

    private bool InsidePicture(Point point) => InsideUnrotatedPicture(InverseCropRotation().Transform(point));

    private bool InsideUnrotatedPicture(Point p)
    {
        const double tolerance = 0.00001;
        return p.X >= -tolerance && p.X <= _pixelWidth + tolerance &&
               p.Y >= -tolerance && p.Y <= _pixelHeight + tolerance;
    }

    private bool InsidePicture(Rect rect)
    {
        var inverse = InverseCropRotation();
        return InsideUnrotatedPicture(inverse.Transform(rect.TopLeft)) && InsideUnrotatedPicture(inverse.Transform(rect.TopRight)) &&
               InsideUnrotatedPicture(inverse.Transform(rect.BottomLeft)) && InsideUnrotatedPicture(inverse.Transform(rect.BottomRight));
    }

    // The rotated picture is convex, so we can find the last valid frame along the drag
    // without changing the aspect ratio or allowing empty corners into the selection.
    private Rect LimitCrop(Rect from, Rect to)
    {
        if (InsidePicture(to)) return to;
        double low = 0, high = 1;
        Rect best = from;
        for (int step = 0; step < 22; step++)
        {
            double t = (low + high) / 2;
            var candidate = new Rect(
                from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t,
                from.Width + (to.Width - from.Width) * t, from.Height + (to.Height - from.Height) * t);
            if (InsidePicture(candidate))
            {
                best = candidate;
                low = t;
            }
            else high = t;
        }
        return best;
    }

    private Rect DragBox(CropDrag drag, Point pointer)
    {
        var delta = pointer - drag.Origin;
        var box = drag.StartingBox;
        if (drag.Handle == CropHandle.Move)
        {
            box.Offset(delta);
            return LimitCrop(drag.StartingBox, box);
        }
        if (drag.Handle == CropHandle.Draw)
        {
            double width = Math.Abs(delta.X), height = Math.Abs(delta.Y);
            if (_cropRatio is double ratio)
            {
                width = Math.Min(width, height * ratio);
                height = width / ratio;
            }
            var target = new Rect(drag.Origin, drag.Origin + new Vector(Math.CopySign(width, delta.X), Math.CopySign(height, delta.Y)));
            return LimitCrop(new Rect(drag.Origin, drag.Origin), target);
        }

        int x = drag.Handle.HasFlag(CropHandle.Left) ? -1 : drag.Handle.HasFlag(CropHandle.Right) ? 1 : 0;
        int y = drag.Handle.HasFlag(CropHandle.Top) ? -1 : drag.Handle.HasFlag(CropHandle.Bottom) ? 1 : 0;
        double w = Math.Max(1, box.Width + x * delta.X);
        double h = Math.Max(1, box.Height + y * delta.Y);
        if (_cropRatio is double aspect)
        {
            if (x == 0) w = h * aspect;
            else if (y == 0) h = w / aspect;
            else
            {
                // Project the dragged corner onto the locked aspect diagonal.
                h = (w * aspect + h) / (aspect * aspect + 1);
                w = h * aspect;
            }
            h = Math.Max(h, Math.Max(1, 1 / aspect));
            w = h * aspect;
        }
        return LimitCrop(box, new Rect(
            x < 0 ? box.Right - w : x > 0 ? box.Left : box.Left + (box.Width - w) / 2,
            y < 0 ? box.Bottom - h : y > 0 ? box.Top : box.Top + (box.Height - h) / 2, w, h));
    }

    private CropHandle HitCropHandle(Point canvas)
    {
        if (_cropBox.IsEmpty) return CropHandle.Draw;
        var box = new Rect(ToCanvasPoint(_cropBox.TopLeft), ToCanvasPoint(_cropBox.BottomRight));
        const double grip = 8;
        var hitBounds = box;
        hitBounds.Inflate(grip, grip);
        if (!hitBounds.Contains(canvas)) return CropHandle.Draw;
        var handle = CropHandle.Draw;
        double left = Math.Abs(canvas.X - box.Left), right = Math.Abs(canvas.X - box.Right);
        double top = Math.Abs(canvas.Y - box.Top), bottom = Math.Abs(canvas.Y - box.Bottom);
        if (Math.Min(left, right) <= Math.Min(grip, box.Width / 3)) handle |= left <= right ? CropHandle.Left : CropHandle.Right;
        if (Math.Min(top, bottom) <= Math.Min(grip, box.Height / 3)) handle |= top <= bottom ? CropHandle.Top : CropHandle.Bottom;
        return handle == CropHandle.Draw && box.Contains(canvas) ? CropHandle.Move : handle;
    }

    private static Cursor CursorFor(CropHandle handle) => handle switch
    {
        CropHandle.Move => Cursors.SizeAll,
        CropHandle.Left or CropHandle.Right => Cursors.SizeWE,
        CropHandle.Top or CropHandle.Bottom => Cursors.SizeNS,
        (CropHandle.Left | CropHandle.Top) or (CropHandle.Right | CropHandle.Bottom) => Cursors.SizeNWSE,
        (CropHandle.Left | CropHandle.Bottom) or (CropHandle.Right | CropHandle.Top) => Cursors.SizeNESW,
        _ => Cursors.Cross,
    };

    private void OnCanvasDown(object sender, MouseButtonEventArgs e)
    {
        for (var element = e.OriginalSource as Visual; element is not null; element = VisualTreeHelper.GetParent(element) as Visual)
            if (element is ScrollBar || element == _annotationInput) return;
        if (_showBefore || CanvasPicture.Width <= 0 || CanvasPicture.Height <= 0) return;
        var canvas = e.GetPosition(ImageSurface);
        var point = ToImagePoint(canvas);
        if (HandleAnnotationPointerDown(point, e))
        {
            e.Handled = true;
            return;
        }
        if (_tool == "Crop")
        {
            var handle = HitCropHandle(canvas);
            if (handle == CropHandle.Draw && !InsidePicture(point)) return;
            if (!CanvasViewport.CaptureMouse()) return;
            _cropDrag = new CropDrag(point, _cropBox, handle);
            _dragThresholdReached = false;
            SyncCropControls();
        }
        else if (_tool == "Move" && (CanvasViewport.ScrollableWidth > 0 || CanvasViewport.ScrollableHeight > 0))
        {
            if (!CanvasViewport.CaptureMouse()) return;
            _panStart = e.GetPosition(CanvasViewport);
            _panOffsets = new Vector(CanvasViewport.HorizontalOffset, CanvasViewport.VerticalOffset);
        }
        else return;
        CanvasViewport.Focus();
        e.Handled = true;
    }

    private void OnCanvasMove(object sender, MouseEventArgs e)
    {
        if (_panStart is Point start)
        {
            var delta = e.GetPosition(CanvasViewport) - start;
            CanvasViewport.ScrollToHorizontalOffset(_panOffsets.X - delta.X);
            CanvasViewport.ScrollToVerticalOffset(_panOffsets.Y - delta.Y);
            CanvasViewport.Cursor = Cursors.SizeAll;
            return;
        }
        if (_showBefore || CanvasPicture.Width <= 0 || CanvasPicture.Height <= 0) return;
        var canvas = e.GetPosition(ImageSurface);
        if (_tool != "Crop")
        {
            UpdateAnnotationPointer(ToImagePoint(canvas));
            return;
        }
        if (_cropDrag is CropDrag drag)
        {
            if (drag.Handle == CropHandle.Draw && !_dragThresholdReached)
            {
                var movement = canvas - ToCanvasPoint(drag.Origin);
                if (Math.Abs(movement.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(movement.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                _dragThresholdReached = true;
            }
            _cropBox = DragBox(drag, ToImagePoint(canvas));
            _requestedCropBox = _cropBox;
            UpdateCropGuide();
            CanvasViewport.Cursor = CursorFor(drag.Handle);
        }
        else
        {
            var handle = HitCropHandle(canvas);
            CanvasViewport.Cursor = handle != CropHandle.Draw || InsidePicture(ToImagePoint(canvas)) ? CursorFor(handle) : null;
        }
    }

    private void OnCanvasUp(object sender, MouseButtonEventArgs e)
    {
        if (HasAnnotationGesture && FinishAnnotationDrag(ToImagePoint(e.GetPosition(ImageSurface))))
        {
            e.Handled = true;
            return;
        }
        if (_cropDrag is null && _panStart is null) return;
        OnCanvasMove(sender, e);
        CanvasViewport.ReleaseMouseCapture();
        OnCanvasMove(sender, e);
        e.Handled = true;
    }

    private void OnCanvasLostCapture(object sender, MouseEventArgs e)
    {
        if (HasAnnotationGesture && !CanvasViewport.IsMouseCaptured) CancelAnnotationDrag();
        if (_cropDrag is CropDrag drag && !CanCrop) _requestedCropBox = _cropBox = drag.StartingBox;
        _cropDrag = null;
        _panStart = null;
        CanvasViewport.Cursor = null;
        UpdateCropGuide();
    }

    private void OnCanvasLeave(object sender, MouseEventArgs e)
    {
        if (!CanvasViewport.IsMouseCaptured) CanvasViewport.Cursor = null;
    }

    private void UpdateCropGuide()
    {
        SyncCropControls();
        bool visible = CanCrop && !_showBefore && CanvasPicture.Width > 0 && CanvasPicture.Height > 0;
        CropOverlay.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (_tool == "Crop")
            CanvasStatus.Text = visible ? $"{Math.Round(_cropBox.Width):N0} × {Math.Round(_cropBox.Height):N0} px · {CropHint}" : CropHint;
        if (!visible) return;

        var box = new Rect(ToCanvasPoint(_cropBox.TopLeft), ToCanvasPoint(_cropBox.BottomRight));
        var outline = new RectangleGeometry(box);
        var photo = new RectangleGeometry(new Rect(0, 0, CanvasPicture.Width, CanvasPicture.Height),
            0, 0, new RotateTransform(CropRotation.Angle, CanvasPicture.Width / 2, CanvasPicture.Height / 2));
        CropShade.Data = new CombinedGeometry(GeometryCombineMode.Exclude, photo, outline);
        CropFrame.Data = outline;
        var grid = new GeometryGroup();
        for (int segment = 1; segment < 3; segment++)
        {
            double x = box.Left + box.Width * segment / 3, y = box.Top + box.Height * segment / 3;
            grid.Children.Add(new LineGeometry(new Point(x, box.Top), new Point(x, box.Bottom)));
            grid.Children.Add(new LineGeometry(new Point(box.Left, y), new Point(box.Right, y)));
        }
        CropGrid.Data = grid;
        CropHandles.Data = BuildHandles(box);
    }

    private static Geometry BuildHandles(Rect box)
    {
        var handles = new GeometryGroup();
        double x = Math.Min(12, box.Width / 5), y = Math.Min(12, box.Height / 5);
        foreach (var (p, sx, sy) in new[] { (box.TopLeft, 1, 1), (box.TopRight, -1, 1), (box.BottomLeft, 1, -1), (box.BottomRight, -1, -1) })
        {
            handles.Children.Add(new LineGeometry(p, p + new Vector(sx * x, 0)));
            handles.Children.Add(new LineGeometry(p, p + new Vector(0, sy * y)));
        }
        double midX = box.Left + box.Width / 2, midY = box.Top + box.Height / 2;
        foreach (double edge in new[] { box.Top, box.Bottom })
            handles.Children.Add(new LineGeometry(new Point(midX - x / 2, edge), new Point(midX + x / 2, edge)));
        foreach (double edge in new[] { box.Left, box.Right })
            handles.Children.Add(new LineGeometry(new Point(edge, midY - y / 2), new Point(edge, midY + y / 2)));
        return handles;
    }

    private void ApplyCrop()
    {
        if (!CanCrop || _showBefore || _cropDrag is not null) return;
        var bounds = new Int32Rect((int)Math.Round(_cropBox.X), (int)Math.Round(_cropBox.Y),
            Math.Max(1, (int)Math.Round(_cropBox.Width)), Math.Max(1, (int)Math.Round(_cropBox.Height)));
        if (CropRotation.Angle == 0)
        {
            bounds.Width = Math.Min(bounds.Width, _pixelWidth - bounds.X);
            bounds.Height = Math.Min(bounds.Height, _pixelHeight - bounds.Y);
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            if (bounds.Width == _pixelWidth && bounds.Height == _pixelHeight)
            {
                CloseQuickTool();
                return;
            }
        }
        var sample = CropRotation.Angle == 0 ? new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height) : _cropBox;
        CommitCrop(new CropEdit(bounds, sample, _pixelWidth, _pixelHeight, CropRotation.Angle));
    }

    private static BitmapSource RenderCrop(BitmapSource source, CropEdit crop, bool preview)
    {
        var b = crop.Bounds;
        if (!preview && crop.Angle == 0)
        {
            var cropped = new CroppedBitmap(source, b);
            cropped.Freeze();
            return cropped;
        }

        double scale = preview ? Math.Min(1, Math.Min(
            (double)source.PixelWidth / crop.SourceWidth, (double)source.PixelHeight / crop.SourceHeight)) : 1;
        int width = Math.Max(1, (int)Math.Round(b.Width * scale));
        int height = Math.Max(1, (int)Math.Round(b.Height * scale));
        var sample = crop.SampleArea;
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(width / sample.Width, height / sample.Height));
            dc.PushTransform(new TranslateTransform(-sample.X, -sample.Y));
            dc.PushTransform(new RotateTransform(crop.Angle, crop.SourceWidth / 2d, crop.SourceHeight / 2d));
            dc.DrawImage(source, new Rect(0, 0, crop.SourceWidth, crop.SourceHeight));
        }
        var result = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        result.Freeze();
        return result;
    }
}
