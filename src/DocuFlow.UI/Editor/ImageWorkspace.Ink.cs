using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace DocuFlow.UI.Editor;

public partial class ImageWorkspace
{
    private sealed record PictureInk(Guid Id, string Tool, uint Rgb, double Width, Geometry Outline) : PictureMark(Id)
    {
        public override string Kind => Tool;
        public override string Detail => $"#{Rgb:X6}";
    }

    private sealed record InkGesture(PictureInk Original, Point Start, PictureInk Preview,
        List<Point>? Samples = null, AnnotationHandle? Grip = null);

    private static readonly double[] MarkerWidths = [.009, .015, .027, .046];
    private const double MarkerOpacity = .42;
    private InkGesture? _inkGesture;

    private static bool IsInkTool(string tool) => tool is "Pen" or HighlighterPenTool;

    private bool BeginInk(Point point)
    {
        if (!InsidePicture(point) || !CanvasViewport.CaptureMouse()) return false;
        point = ClampImagePoint(point);
        var widths = _tool == HighlighterPenTool ? MarkerWidths : StrokeWidths;
        double width = Math.Clamp(Math.Min(_pixelWidth, _pixelHeight) * widths[_penSize], 1, 512);
        var mark = new PictureInk(Guid.NewGuid(), _tool, _penRgb, width, InkOutline([point], width));
        _selectedAnnotation = null;
        _inkGesture = new InkGesture(mark, point, mark, Samples: [point]);
        CanvasViewport.Focus();
        CanvasViewport.Cursor = Cursors.Cross;
        RefreshAnnotationOverlay();
        return true;
    }

    private void UpdateInkGesture(InkGesture gesture, Point point, bool final = false)
    {
        var original = gesture.Original;
        PictureInk preview;
        if (gesture.Samples is { } samples)
        {
            double distance = (samples[^1] - point).Length * AnnotationScale;
            if (distance < (final ? .01 : .5)) return;
            samples.Add(point);
            preview = original with { Outline = InkOutline(samples, original.Width) };
        }
        else
        {
            var delta = point - gesture.Start;
            if (gesture.Preview == original && delta.Length * AnnotationScale < SystemParameters.MinimumHorizontalDragDistance) return;
            var transform = Matrix.Identity;
            double scale = 1;
            if (gesture.Grip is { } grip)
            {
                var diagonal = grip.At - grip.Opposite;
                scale = Math.Clamp(1 + delta * diagonal / diagonal.LengthSquared, .01, 100);
                transform.ScaleAt(scale, scale, grip.Opposite.X, grip.Opposite.Y);
            }
            else
            {
                var bounds = original.Outline.Bounds;
                transform.Translate(ClampMarkOffset(delta.X, bounds.Left, bounds.Right, _pixelWidth),
                    ClampMarkOffset(delta.Y, bounds.Top, bounds.Bottom, _pixelHeight));
            }
            preview = transform.IsIdentity ? original : original with
            {
                Outline = TransformInk(original.Outline, transform), Width = original.Width * scale,
            };
        }
        if (preview == gesture.Preview) return;
        _inkGesture = gesture with { Preview = preview };
        RefreshAnnotationOverlay();
    }

    private bool FinishInkGesture(Point point)
    {
        if (_inkGesture is not { } gesture) return false;
        UpdateInkGesture(gesture, point, final: true);
        var mark = _inkGesture!.Preview;
        _inkGesture = null;
        CanvasViewport.ReleaseMouseCapture();

        if (gesture.Samples is not null)
        {
            var picture = new Rect(0, 0, _pixelWidth, _pixelHeight);
            mark = mark with { Outline = ClipInk(mark.Outline, picture) };
            CommitAnnotation(mark, $"Added {mark.Kind.ToLowerInvariant()} stroke");
        }
        else if (mark != gesture.Original)
            CommitAnnotation(mark, $"{(gesture.Grip is null ? "Moved" : "Resized")} {mark.Kind.ToLowerInvariant()} stroke");
        else
            RefreshAnnotationOverlay();
        return true;
    }

    private AnnotationHandle? InkGrip(PictureInk ink, Point point)
    {
        foreach (var (corner, opposite) in RectCorners(ink.Outline.Bounds))
            if ((corner - point).Length * AnnotationScale <= 7)
                return new AnnotationHandle(corner, opposite);
        return null;
    }

    private bool HitInk(PictureInk ink, Point point)
    {
        double tolerance = 5 / AnnotationScale;
        var bounds = ink.Outline.Bounds;
        bounds.Inflate(tolerance, tolerance);
        return bounds.Contains(point) && (ink.Outline.FillContains(point) ||
            ink.Outline.StrokeContains(new Pen(Brushes.Black, tolerance * 2), point));
    }

    private static Geometry InkOutline(IReadOnlyList<Point> points, double width)
    {
        if (points.Count == 1)
        {
            var dot = new EllipseGeometry(points[0], width / 2, width / 2);
            dot.Freeze();
            return dot;
        }

        var path = new StreamGeometry();
        using (var stream = path.Open())
        {
            stream.BeginFigure(points[0], isFilled: false, isClosed: false);
            for (int i = 1; i < points.Count - 1; i++)
            {
                var midpoint = points[i] + (points[i + 1] - points[i]) / 2;
                stream.QuadraticBezierTo(points[i], midpoint, isStroked: true, isSmoothJoin: true);
            }
            stream.LineTo(points[^1], isStroked: true, isSmoothJoin: true);
        }
        var pen = new Pen(Brushes.Black, width)
        {
            StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round,
        };
        var outline = path.GetWidenedPathGeometry(pen, .05, ToleranceType.Absolute);
        outline.Freeze();
        return outline;
    }

    private static Geometry TransformInk(Geometry geometry, Matrix transform)
    {
        var copy = geometry.Clone();
        var matrix = copy.Transform?.Value ?? Matrix.Identity;
        matrix.Append(transform);
        copy.Transform = new MatrixTransform(matrix);
        copy.Freeze();
        return copy;
    }

    private static Geometry ClipInk(Geometry outline, Rect area)
    {
        if (area.Contains(outline.Bounds)) return outline;
        var clipped = Geometry.Combine(outline, new RectangleGeometry(area), GeometryCombineMode.Intersect, null);
        clipped.Freeze();
        return clipped;
    }

    private static void DrawInk(DrawingContext drawing, PictureInk ink, double grip = 0)
    {
        var brush = new SolidColorBrush(AnnotationColor(ink.Rgb))
        {
            Opacity = ink.Tool == HighlighterPenTool ? MarkerOpacity : 1,
        };
        drawing.DrawGeometry(brush, null, ink.Outline);
        if (grip <= 0) return;
        var edge = new Pen(Brushes.Black, grip / 8);
        foreach (var (corner, _) in RectCorners(ink.Outline.Bounds))
            drawing.DrawRectangle(Brushes.White, edge, new Rect(corner.X - grip / 2, corner.Y - grip / 2, grip, grip));
    }
}
