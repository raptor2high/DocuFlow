using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace DocuFlow.UI.Editor;

public partial class ImageWorkspace
{
    private sealed record PictureStroke(Guid Id, string Tool, Point From, Point To, uint Rgb, double Width) : PictureMark(Id)
    {
        public override string Kind => Tool;
        public override string Detail => $"#{Rgb:X6}";
    }

    private enum StrokePart { Draw, Body, Start, End }
    private sealed record StrokeDrag(PictureStroke Original, Point Start, StrokePart Part, PictureStroke Preview);
    private static readonly double[] StrokeWidths = [.002, .0035, .007, .0115];
    private StrokeDrag? _strokeDrag;

    private static bool IsStrokeTool(string tool) => tool is "Arrow" or "Line" or "Double arrow";

    private bool BeginStroke(Point point)
    {
        if (!InsidePicture(point) || !CanvasViewport.CaptureMouse()) return false;
        _selectedAnnotation = null;
        double width = Math.Clamp(Math.Min(_pixelWidth, _pixelHeight) * StrokeWidths[_arrowSize], 1, 256);
        var stroke = new PictureStroke(Guid.NewGuid(), _tool, point, point, _arrowRgb, width);
        _strokeDrag = new StrokeDrag(stroke, point, StrokePart.Draw, stroke);
        CanvasViewport.Focus();
        CanvasViewport.Cursor = Cursors.Cross;
        RefreshAnnotationOverlay();
        return true;
    }

    private StrokePart? StrokeGrip(PictureStroke stroke, Point point)
    {
        double startDistance = (point - stroke.From).Length;
        double endDistance = (point - stroke.To).Length;
        if (Math.Min(startDistance, endDistance) * AnnotationScale > 7) return null;
        return startDistance <= endDistance ? StrokePart.Start : StrokePart.End;
    }

    private void UpdateStrokeDrag(StrokeDrag drag, Point point)
    {
        var delta = point - drag.Start;
        if (drag.Preview == drag.Original && delta.Length * AnnotationScale < SystemParameters.MinimumHorizontalDragDistance)
            return;
        var stroke = drag.Original;
        var preview = drag.Part switch
        {
            StrokePart.Draw => stroke with { To = ClampStrokePoint(point) },
            StrokePart.Start => stroke with { From = ClampStrokePoint(stroke.From + delta) },
            StrokePart.End => stroke with { To = ClampStrokePoint(stroke.To + delta) },
            _ => TranslateStroke(stroke, delta),
        };
        _strokeDrag = drag with { Preview = preview };
        RefreshAnnotationOverlay();
    }

    private Point ClampStrokePoint(Point point) =>
        new(Math.Clamp(point.X, 0, _pixelWidth), Math.Clamp(point.Y, 0, _pixelHeight));

    private PictureStroke TranslateStroke(PictureStroke stroke, Vector offset)
    {
        offset.X = ClampOffset(offset.X, stroke.From.X, stroke.To.X, _pixelWidth);
        offset.Y = ClampOffset(offset.Y, stroke.From.Y, stroke.To.Y, _pixelHeight);
        return stroke with { From = stroke.From + offset, To = stroke.To + offset };

        static double ClampOffset(double amount, double first, double second, double extent) =>
            Math.Clamp(amount, Math.Min(0, -Math.Min(first, second)), Math.Max(0, extent - Math.Max(first, second)));
    }

    private bool FinishStrokeDrag(Point point)
    {
        if (_strokeDrag is not { } drag) return false;
        UpdateStrokeDrag(drag, point);
        var stroke = _strokeDrag!.Preview;
        _strokeDrag = null;
        CanvasViewport.ReleaseMouseCapture();
        if (stroke == drag.Original || (stroke.To - stroke.From).Length * AnnotationScale < 1)
        {
            RefreshAnnotationOverlay();
            return true;
        }
        string action = drag.Part switch
        {
            StrokePart.Draw => "Added",
            StrokePart.Body => "Moved",
            _ => "Resized",
        };
        CommitAnnotation(stroke, $"{action} {stroke.Kind.ToLowerInvariant()}");
        return true;
    }

    private bool HitStroke(PictureStroke stroke, Point point)
    {
        var geometry = StrokeGeometry(stroke);
        return geometry.FillContains(point) ||
            geometry.StrokeContains(new Pen(Brushes.Black, 10 / AnnotationScale), point);
    }

    private static bool StrokeTouchesArea(PictureStroke stroke, Rect area) =>
        StrokeGeometry(stroke).FillContainsWithDetail(new RectangleGeometry(area)) != IntersectionDetail.Empty;

    private static void DrawStroke(DrawingContext drawing, PictureStroke stroke, double grip = 0)
    {
        drawing.DrawGeometry(new SolidColorBrush(AnnotationColor(stroke.Rgb)), null, StrokeGeometry(stroke));
        if (grip <= 0) return;
        var edge = new Pen(Brushes.Black, grip / 8);
        drawing.DrawEllipse(Brushes.White, edge, stroke.From, grip / 2, grip / 2);
        drawing.DrawEllipse(Brushes.White, edge, stroke.To, grip / 2, grip / 2);
    }

    private static Geometry StrokeGeometry(PictureStroke stroke)
    {
        var axis = stroke.To - stroke.From;
        double length = axis.Length;
        if (length < .001) return Geometry.Empty;
        axis /= length;
        bool startHead = stroke.Tool == "Double arrow";
        bool endHead = stroke.Tool != "Line";
        double head = Math.Min(4.8 * stroke.Width, length * (startHead ? .44 : .76));
        double radius = stroke.Width / 2;
        double start = startHead ? head * .72 : -radius;
        double end = endHead ? length - head * .72 : length + radius;
        var geometry = new GeometryGroup
        {
            FillRule = FillRule.Nonzero,
            Transform = new MatrixTransform(axis.X, axis.Y, -axis.Y, axis.X, stroke.From.X, stroke.From.Y),
        };
        geometry.Children.Add(new RectangleGeometry(new Rect(start, -radius, end - start, stroke.Width), radius, radius));
        if (startHead) geometry.Children.Add(CreateArrowhead(0, head, head * .53, radius));
        if (endHead) geometry.Children.Add(CreateArrowhead(length, length - head, -head * .53, radius));
        return geometry;
    }

    private static Geometry CreateArrowhead(double tip, double back, double halfHeight, double radius)
    {
        var corners = new[] { new Point(tip, 0), new Point(back, -halfHeight), new Point(back, halfHeight) };
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            for (int i = 0; i < corners.Length; i++)
            {
                Point corner = corners[i];
                var incoming = RoundTowards(corner, corners[(i + 2) % 3]);
                var outgoing = RoundTowards(corner, corners[(i + 1) % 3]);
                if (i == 0) path.BeginFigure(incoming, isFilled: true, isClosed: true);
                else path.LineTo(incoming, isStroked: true, isSmoothJoin: false);
                path.QuadraticBezierTo(corner, outgoing, isStroked: true, isSmoothJoin: false);
            }
        }
        return geometry;

        Point RoundTowards(Point origin, Point target)
        {
            var direction = target - origin;
            return origin + direction * Math.Min(.22, radius / direction.Length);
        }
    }
}
