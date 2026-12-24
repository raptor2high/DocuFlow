using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace DocuFlow.UI.Editor;

public partial class ImageWorkspace
{
    private const string StepsTool = "Numbered steps";
    private sealed record PictureShape(Guid Id, string Tool, Rect Frame, uint Rgb, double Width,
        int Number = 0, double Angle = 0) : PictureMark(Id)
    {
        public override string Kind => Tool;
        public override string Detail => Number > 0 ? Number.ToString(CultureInfo.CurrentCulture) : $"#{Rgb:X6}";
        public Point Center => new(Frame.X + Frame.Width / 2, Frame.Y + Frame.Height / 2);
    }

    private sealed record ShapeDrag(PictureShape Original, Point Start, bool IsNew, AnnotationHandle? Handle, PictureShape Preview);
    private ShapeDrag? _shapeDrag;

    private int NextStepNumber => CurrentAnnotations.OfType<PictureShape>()
        .Select(shape => shape.Number).DefaultIfEmpty(0).Max() + 1;

    private static bool IsShapeTool(string tool) => tool is "Box" or "Circle" or "Highlight" or "Filled box" or StepsTool;

    private bool BeginShape(Point point)
    {
        if (!InsidePicture(point)) return false;
        point = ClampImagePoint(point);
        double extent = Math.Min(_pixelWidth, _pixelHeight);
        double width = Math.Clamp(extent * StrokeWidths[_shapeSize], 1, 256);
        CanvasViewport.Focus();
        CanvasViewport.Cursor = Cursors.Cross;

        if (_tool == StepsTool)
        {
            double diameter = Math.Clamp(extent * AnnotationSizeFractions[_shapeSize], 1, 2048);
            var frame = new Rect(
                Math.Clamp(point.X - diameter / 2, 0, _pixelWidth - diameter),
                Math.Clamp(point.Y - diameter / 2, 0, _pixelHeight - diameter), diameter, diameter);
            int number = NextStepNumber;
            var badge = new PictureShape(Guid.NewGuid(), _tool, frame, _shapeRgb, diameter * .07, number);
            CommitAnnotation(badge, $"Added step {number}");
            return true;
        }

        if (!CanvasViewport.CaptureMouse()) return false;
        _selectedAnnotation = null;
        var shape = new PictureShape(Guid.NewGuid(), _tool, new Rect(point, point), _shapeRgb, width);
        _shapeDrag = new ShapeDrag(shape, point, IsNew: true, null, shape);
        RefreshAnnotationOverlay();
        return true;
    }

    private AnnotationHandle? ShapeGrip(PictureShape shape, Point point)
    {
        var rotation = ShapeRotation(shape);
        foreach (var (corner, opposite) in ShapeCorners(shape.Frame))
            if ((rotation.Transform(corner) - point).Length * AnnotationScale <= 7)
                return new AnnotationHandle(corner, opposite);
        return null;
    }

    private static (Point Corner, Point Opposite)[] ShapeCorners(Rect rect) =>
        [(rect.TopLeft, rect.BottomRight), (rect.TopRight, rect.BottomLeft),
         (rect.BottomLeft, rect.TopRight), (rect.BottomRight, rect.TopLeft)];

    private static RotateTransform ShapeRotation(PictureShape shape) =>
        new(shape.Angle, shape.Center.X, shape.Center.Y);

    private void UpdateShapeDrag(ShapeDrag drag, Point point)
    {
        var delta = point - drag.Start;
        if (drag.Preview == drag.Original && delta.Length * AnnotationScale < SystemParameters.MinimumHorizontalDragDistance)
            return;

        var shape = drag.Original;
        var preview = drag.IsNew
            ? shape with { Frame = new Rect(drag.Start, ClampImagePoint(point)) }
            : drag.Handle is { } grip ? ResizeShape(shape, grip, delta) : MoveShape(shape, delta);
        if (preview == drag.Preview) return;
        _shapeDrag = drag with { Preview = preview };
        RefreshAnnotationOverlay();
    }

    private PictureShape MoveShape(PictureShape shape, Vector delta)
    {
        var bounds = ShapeGeometry(shape).Bounds;
        var frame = shape.Frame;
        frame.Offset(ClampMarkOffset(delta.X, bounds.Left, bounds.Right, _pixelWidth),
            ClampMarkOffset(delta.Y, bounds.Top, bounds.Bottom, _pixelHeight));
        return shape with { Frame = frame };
    }

    private static PictureShape ResizeShape(PictureShape shape, AnnotationHandle grip, Vector delta)
    {
        var rotation = ShapeRotation(shape);
        var localDelta = rotation.Inverse!.Transform(rotation.Transform(grip.At) + delta) - grip.At;
        var corner = grip.At + localDelta;
        double width = shape.Width;
        if (shape.Number > 0)
        {
            var diagonal = grip.At - grip.Opposite;
            double scale = Math.Clamp(1 + (localDelta * diagonal) / diagonal.LengthSquared, 1 / shape.Frame.Width, 2048 / shape.Frame.Width);
            corner = grip.Opposite + diagonal * scale;
            width *= scale;
        }
        var local = new Rect(grip.Opposite, corner);
        var center = rotation.Transform(new Point(local.X + local.Width / 2, local.Y + local.Height / 2));
        return shape with { Frame = new Rect(center.X - local.Width / 2, center.Y - local.Height / 2, local.Width, local.Height), Width = width };
    }

    private bool FinishShapeDrag(Point point)
    {
        if (_shapeDrag is not { } drag) return false;
        UpdateShapeDrag(drag, point);
        var shape = _shapeDrag!.Preview;
        _shapeDrag = null;
        CanvasViewport.ReleaseMouseCapture();
        if (shape == drag.Original || Math.Min(shape.Frame.Width, shape.Frame.Height) * AnnotationScale < 1)
            RefreshAnnotationOverlay();
        else
        {
            string action = drag.IsNew ? "Added" : drag.Handle.HasValue ? "Resized" : "Moved";
            CommitAnnotation(shape, $"{action} {shape.Kind.ToLowerInvariant()}");
        }
        return true;
    }

    private static Geometry ShapeGeometry(PictureShape shape)
    {
        var frame = shape.Frame;
        double radius = shape.Tool switch
        {
            "Box" => shape.Width,
            "Filled box" => Math.Min(4, shape.Width),
            _ => 0,
        };
        Geometry geometry = shape.Tool is "Circle" or StepsTool
            ? new EllipseGeometry(frame)
            : new RectangleGeometry(frame, radius, radius);
        if (shape.Angle != 0) geometry.Transform = ShapeRotation(shape);
        return geometry;
    }

    private static bool IsShapeOutline(PictureShape shape) => shape.Tool is "Box" or "Circle";

    private bool HitShape(PictureShape shape, Point point)
    {
        var geometry = ShapeGeometry(shape);
        // Hollow shapes only take the pointer near their edges so marks inside stay selectable.
        if (!IsShapeOutline(shape) && geometry.FillContains(point)) return true;
        return geometry.StrokeContains(new Pen(Brushes.Black, shape.Width + 10 / AnnotationScale), point);
    }

    private static bool ShapeTouchesArea(PictureShape shape, Rect area)
    {
        var geometry = ShapeGeometry(shape);
        if (IsShapeOutline(shape))
            geometry = geometry.GetWidenedPathGeometry(new Pen(Brushes.Black, shape.Width));
        return geometry.FillContainsWithDetail(new RectangleGeometry(area)) != IntersectionDetail.Empty;
    }

    private static void DrawShape(DrawingContext drawing, PictureShape shape, double grip = 0)
    {
        if (Math.Min(shape.Frame.Width, shape.Frame.Height) < .001) return;
        var colour = AnnotationColor(shape.Rgb);
        var ink = new SolidColorBrush(colour);
        var geometry = ShapeGeometry(shape);
        if (IsShapeOutline(shape))
            drawing.DrawGeometry(null, new Pen(ink, shape.Width), geometry);
        else if (shape.Number > 0)
        {
            // Keep the rim inside the badge so a step near the image edge is still legible.
            double rim = Math.Min(shape.Width, Math.Min(shape.Frame.Width, shape.Frame.Height) * .1);
            var ring = new EllipseGeometry(shape.Center, (shape.Frame.Width - rim) / 2, (shape.Frame.Height - rim) / 2);
            drawing.DrawGeometry(ink, new Pen(Brushes.White, rim), ring);
            double size = Math.Min(shape.Frame.Width, shape.Frame.Height) * .57;
            var number = new FormattedText(shape.Detail, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(LabelTypeface.FontFamily, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                size, FilledAnnotationInk(colour), 1);
            double maxWidth = shape.Frame.Width * .78;
            if (number.Width > maxWidth) number.SetFontSize(size * maxWidth / number.Width);
            drawing.DrawText(number, new Point(shape.Center.X - number.Width / 2, shape.Center.Y - number.Height / 2));
        }
        else
        {
            if (shape.Tool == "Highlight") ink.Opacity = .35;
            drawing.DrawGeometry(ink, null, geometry);
        }

        if (grip <= 0) return;
        var rotation = ShapeRotation(shape);
        var edge = new Pen(Brushes.Black, grip / 8);
        foreach (var (corner, _) in ShapeCorners(shape.Frame))
        {
            var at = rotation.Transform(corner);
            drawing.DrawRectangle(Brushes.White, edge, new Rect(at.X - grip / 2, at.Y - grip / 2, grip, grip));
        }
    }
}
