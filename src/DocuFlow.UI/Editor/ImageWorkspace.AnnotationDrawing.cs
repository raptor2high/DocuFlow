using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DocuFlow.UI.Editor;

public partial class ImageWorkspace
{
    private enum TextBackground { Plain, Filled, Contrast }
    private sealed record TextAppearance(int Face, bool Bold, bool Outline, bool Shadow, TextBackground Background);
    private sealed record PictureAnnotation(Guid Id, string Text, Point At, double Size, double LineWidth, uint Rgb,
        double Angle = 0, TextAppearance? Appearance = null, double MinimumWidth = 0)
    {
        public string Kind => Appearance is null ? "Label" : "Text";
    }
    private static readonly Typeface LabelTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal,
        FontWeights.SemiBold, FontStretches.Normal);

    private static double AnnotationPadding(PictureAnnotation annotation) => annotation.Size *
        (annotation.Appearance is { Background: TextBackground.Plain } ? .07 : .36);

    private static Typeface AnnotationTypeface(PictureAnnotation annotation) => annotation.Appearance is { } appearance
        ? new Typeface(new FontFamily(AnnotationFaces[appearance.Face].Family), FontStyles.Normal,
            appearance.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal)
        : LabelTypeface;

    private static FormattedText FormatAnnotation(PictureAnnotation label, Brush ink) =>
        new(label.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, AnnotationTypeface(label), label.Size, ink, 1)
        {
            MaxTextWidth = label.LineWidth,
        };

    private static Rect AnnotationRect(PictureAnnotation label, FormattedText text)
    {
        double padding = AnnotationPadding(label);
        return new Rect(0, 0, Math.Max(label.MinimumWidth, text.WidthIncludingTrailingWhitespace + 2 * padding),
            text.Height + padding);
    }

    private static Matrix AnnotationMatrix(PictureAnnotation label)
    {
        var matrix = Matrix.Identity;
        matrix.Rotate(label.Angle);
        matrix.Translate(label.At.X, label.At.Y);
        return matrix;
    }

    private static Rect AnnotationBounds(PictureAnnotation label) =>
        new MatrixTransform(AnnotationMatrix(label)).TransformBounds(AnnotationRect(label, FormatAnnotation(label, Brushes.Black)));

    private static (Brush Foreground, Brush? Background) AnnotationPaint(uint rgb, TextBackground? background)
    {
        var colour = AnnotationColor(rgb);
        var accent = new SolidColorBrush(colour);
        return background switch
        {
            TextBackground.Plain => (accent, null),
            TextBackground.Contrast => (accent, TextPlate(colour)),
            _ => (FilledAnnotationInk(colour), accent),
        };
    }

    private static void DrawAnnotation(DrawingContext drawing, PictureAnnotation label, double grip = 0)
    {
        var appearance = label.Appearance;
        var (ink, backing) = AnnotationPaint(label.Rgb, appearance?.Background);
        var text = FormatAnnotation(label, ink);
        var bounds = AnnotationRect(label, text);
        double padding = AnnotationPadding(label);
        drawing.PushTransform(new MatrixTransform(AnnotationMatrix(label)));
        if (backing is not null) drawing.DrawRoundedRectangle(backing, null, bounds, padding, padding);
        var origin = new Point(padding, padding / 2);
        if (appearance is { Shadow: true } or { Outline: true })
        {
            var glyphs = text.BuildGeometry(origin);
            if (appearance.Shadow)
            {
                var shadow = new SolidColorBrush(Color.FromArgb(130, 0, 0, 0));
                drawing.PushTransform(new TranslateTransform(label.Size * .065, label.Size * .085));
                drawing.DrawGeometry(shadow, new Pen(shadow, label.Size * .045), glyphs);
                drawing.Pop();
            }
            var outline = appearance.Outline
                ? new Pen(AnnotationLuminance(((SolidColorBrush)ink).Color) > .3 ? Brushes.Black : Brushes.White,
                    label.Size * .09) { LineJoin = PenLineJoin.Round }
                : null;
            if (outline is not null) drawing.DrawGeometry(null, outline, glyphs);
            drawing.DrawGeometry(ink, null, glyphs);
        }
        else drawing.DrawText(text, origin);
        if (grip > 0)
        {
            drawing.DrawRectangle(null, new Pen(Brushes.Black, grip / 6), bounds);
            drawing.DrawRectangle(null, new Pen(Brushes.White, grip / 7) { DashStyle = DashStyles.Dash }, bounds);
            var edge = new Pen(Brushes.Black, grip / 10);
            foreach (var corner in new[] { bounds.TopLeft, bounds.TopRight, bounds.BottomLeft, bounds.BottomRight })
                drawing.DrawRectangle(Brushes.White, edge, new Rect(corner.X - grip / 2, corner.Y - grip / 2, grip, grip));
            if (appearance is not null)
            {
                double y = bounds.Height / 2 - grip * .7;
                drawing.DrawRoundedRectangle(Brushes.White, edge, new Rect(-grip / 4, y, grip / 2, grip * 1.4), grip / 5, grip / 5);
                drawing.DrawRoundedRectangle(Brushes.White, edge,
                    new Rect(bounds.Right - grip / 4, y, grip / 2, grip * 1.4), grip / 5, grip / 5);
            }
        }
        drawing.Pop();
    }

    private static double AnnotationLuminance(Color colour) => .2126 * colour.ScR + .7152 * colour.ScG + .0722 * colour.ScB;

    private static SolidColorBrush FilledAnnotationInk(Color colour) =>
        AnnotationLuminance(colour) > .3 ? Brushes.Black : Brushes.White;

    private static SolidColorBrush TextPlate(Color ink) => AnnotationLuminance(ink) > .33
        ? new SolidColorBrush(Color.FromArgb(225, 17, 27, 44))
        : new SolidColorBrush(Color.FromArgb(229, 246, 249, 255));

    private void RefreshAnnotationOverlay()
    {
        if (AnnotationArtwork is null || CanvasPicture.Width <= 0 || CanvasPicture.Height <= 0) return;
        AnnotationArtwork.Width = CanvasPicture.Width;
        AnnotationArtwork.Height = CanvasPicture.Height;
        AnnotationRotation.Angle = CropRotation.Angle;
        if (_showBefore || (CurrentAnnotations.Count == 0 && _textBoxFrame is null))
        {
            AnnotationArtwork.Source = null;
        }
        else
        {
            var pictureBounds = new Rect(0, 0, _pixelWidth, _pixelHeight);
            var artwork = new DrawingGroup();
            using (var drawing = artwork.Open())
            {
                drawing.DrawRectangle(Brushes.Transparent, null, pictureBounds);
                drawing.PushClip(new RectangleGeometry(pictureBounds));
                foreach (var entry in CurrentAnnotations)
                {
                    if (_annotationDraft?.Id == entry.Id) continue;
                    var label = _annotationDrag?.Preview.Id == entry.Id ? _annotationDrag.Preview : entry;
                    bool selected = _selectedAnnotation == label.Id && (_tool is "Text" or "Label" or "Move");
                    DrawAnnotation(drawing, label, selected ? 7 / AnnotationScale : 0);
                }
                if (_textBoxFrame is Rect frame)
                {
                    var edge = new Pen(Brushes.White, 1 / AnnotationScale) { DashStyle = DashStyles.Dash };
                    drawing.DrawRectangle(new SolidColorBrush(Color.FromArgb(68, 13, 23, 42)), edge, frame);
                }
            }
            artwork.Freeze();
            AnnotationArtwork.Source = new DrawingImage(artwork);
        }
        ArrangeAnnotationInput();
    }

    private static BitmapSource CompositeAnnotations(BitmapSource image, IReadOnlyList<PictureAnnotation> labels, int width, int height)
    {
        if (labels.Count == 0) return image;
        var view = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(view, BitmapScalingMode.HighQuality);
        using (var drawing = view.RenderOpen())
        {
            drawing.PushTransform(new ScaleTransform((double)image.PixelWidth / width, (double)image.PixelHeight / height));
            drawing.DrawImage(image, new Rect(0, 0, width, height));
            foreach (var label in labels) DrawAnnotation(drawing, label);
        }
        var result = new RenderTargetBitmap(image.PixelWidth, image.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        result.Render(view);
        result.Freeze();
        return result;
    }

    private static IReadOnlyList<PictureAnnotation> CropAnnotations(IReadOnlyList<PictureAnnotation> labels, CropEdit crop)
    {
        if (labels.Count == 0) return labels;
        var scale = (double)crop.Bounds.Width / crop.SampleArea.Width;
        var rotation = new RotateTransform(crop.Angle, crop.SourceWidth / 2d, crop.SourceHeight / 2d);
        var area = new Rect(0, 0, crop.Bounds.Width, crop.Bounds.Height);
        var remaining = new List<PictureAnnotation>();
        foreach (var label in labels)
        {
            var at = rotation.Transform(label.At) - crop.SampleArea.TopLeft;
            var shifted = label with
            {
                At = new Point(at.X * scale, at.Y * crop.Bounds.Height / crop.SampleArea.Height),
                Size = label.Size * scale, LineWidth = label.LineWidth * scale,
                Angle = label.Angle + crop.Angle, MinimumWidth = label.MinimumWidth * scale,
            };
            if (area.IntersectsWith(AnnotationBounds(shifted))) remaining.Add(shifted);
        }
        return remaining;
    }
}
