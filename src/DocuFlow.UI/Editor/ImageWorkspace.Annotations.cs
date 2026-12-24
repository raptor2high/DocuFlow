using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DocuFlow.UI.Editor;

public partial class ImageWorkspace
{
    private sealed record AnnotationDrag(PictureAnnotation Original, Point Start, AnnotationHandle? Handle, PictureAnnotation Preview);
    private readonly record struct AnnotationHandle(Point At, Point Opposite, bool Reflow = false);
    private static readonly double[] AnnotationSizeFractions = [.025, .042, .075, .125];
    private Guid? _selectedAnnotation;
    private AnnotationDrag? _annotationDrag;
    private PictureAnnotation? _annotationDraft;
    private TextBox? _annotationInput;
    private Point? _textBoxStart;
    private Rect? _textBoxFrame;
    private double _draftMinimumHeight;
    private double AnnotationScale => CanvasPicture.Width / _pixelWidth;

    private Point ClampImagePoint(Point point) =>
        new(Math.Clamp(point.X, 0, _pixelWidth), Math.Clamp(point.Y, 0, _pixelHeight));

    private static double ClampMarkOffset(double amount, double start, double end, double extent) =>
        Math.Clamp(amount, Math.Min(0, -start), Math.Max(0, extent - end));

    private double PresetAnnotationSize => Math.Clamp(Math.Min(_pixelWidth, _pixelHeight) *
        AnnotationSizeFractions[_annotationSize], 1, 2048);

    private PictureAnnotation FitAnnotation(PictureAnnotation label)
    {
        var bounds = AnnotationBounds(label);
        double scale = Math.Min(1, Math.Min(_pixelWidth / bounds.Width, _pixelHeight / bounds.Height));
        if (scale < 1 && label.Size > 1)
        {
            label = ScaleAnnotation(label, Math.Max(1 / label.Size, scale));
            bounds = AnnotationBounds(label);
        }
        double x = bounds.Left < 0 ? -bounds.Left : bounds.Right > _pixelWidth ? _pixelWidth - bounds.Right : 0;
        double y = bounds.Top < 0 ? -bounds.Top : bounds.Bottom > _pixelHeight ? _pixelHeight - bounds.Bottom : 0;
        return label with { At = label.At + new Vector(x, y) };
    }

    private static PictureAnnotation ScaleAnnotation(PictureAnnotation label, double scale) =>
        label with { Size = label.Size * scale, LineWidth = Math.Max(1, label.LineWidth * scale),
            MinimumWidth = label.MinimumWidth * scale };

    private TextAppearance CurrentTextAppearance => new(_annotationFace, _annotationBold, _annotationOutline,
        _annotationShadow, _annotationBackground);

    private void BeginAnnotationInput(Point point, PictureAnnotation? existing = null, Rect? frame = null)
    {
        bool textMode = existing is not null ? existing.Appearance is not null : _tool == "Text";
        var draft = existing ?? new PictureAnnotation(Guid.NewGuid(), "", point, PresetAnnotationSize, _pixelWidth, _annotationRgb,
            Appearance: textMode ? CurrentTextAppearance : null);
        if (frame is Rect box)
            draft = draft with { LineWidth = Math.Max(1, box.Width - 2 * AnnotationPadding(draft)) };
        _draftMinimumHeight = frame?.Height ?? 0;
        _annotationDraft = draft;
        _selectedAnnotation = existing?.Id;
        var input = new TextBox
        {
            Text = draft.Text, AcceptsReturn = textMode, TextWrapping = TextWrapping.Wrap, MaxLength = textMode ? 4000 : 500,
            FontFamily = LabelTypeface.FontFamily, FontWeight = LabelTypeface.Weight,
            Background = new SolidColorBrush(Color.FromArgb(215, 13, 23, 42)),
            Foreground = Brushes.White, CaretBrush = Brushes.White,
            BorderThickness = textMode ? new Thickness(1) : new Thickness(0, 0, 0, 1),
            VerticalContentAlignment = textMode ? VerticalAlignment.Top : VerticalAlignment.Center,
        };
        if (textMode) input.Style = (Style)FindResource("AnnotationTextInput");
        input.SetResourceReference(BorderBrushProperty, "Orbit.Accent");
        ScrollViewer.SetVerticalScrollBarVisibility(input, ScrollBarVisibility.Auto);
        AutomationProperties.SetName(input, textMode ? "Text box contents" : "Label text");
        input.TextChanged += (_, _) => ArrangeAnnotationInput();
        input.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            if (e.Key == Key.Enter && textMode && Keyboard.Modifiers == ModifierKeys.Shift) return;
            if (e.Key == Key.Enter) FinishPendingAnnotation();
            else EndAnnotationInput();
            CanvasViewport.Focus();
            e.Handled = true;
        };
        _annotationInput = input;
        AnnotationInputLayer.Children.Add(input);
        RefreshAnnotationOverlay();
        input.Focus();
        if (existing is not null) input.SelectAll();
    }

    private static string AnnotationText(PictureAnnotation draft, string value) =>
        draft.Appearance is null ? value.ReplaceLineEndings(" ").Trim() : value.ReplaceLineEndings("\n");

    private PictureAnnotation DraftLayout(PictureAnnotation draft, string text) =>
        FitAnnotation(draft with
        {
            Text = text,
            LineWidth = draft.Appearance is null ? Math.Max(1, _pixelWidth - draft.Size * .72) : draft.LineWidth,
        });

    private void ArrangeAnnotationInput()
    {
        if (_annotationInput is not { } input || _annotationDraft is not { } draft || _showBefore ||
            CanvasPicture.Width <= 0 || CanvasPicture.Height <= 0) return;
        var label = DraftLayout(draft, string.IsNullOrWhiteSpace(input.Text) ? " " : AnnotationText(draft, input.Text));
        var bounds = AnnotationRect(label, FormatAnnotation(label, Brushes.White));
        var origin = ToCanvasPoint(AnnotationBounds(label).TopLeft);
        input.FontSize = Math.Max(11, label.Size * AnnotationScale);
        double padding = Math.Max(3, AnnotationPadding(label) * AnnotationScale);
        input.Padding = new Thickness(padding, Math.Max(1, padding / 2), padding, Math.Max(1, padding / 2));
        double inputWidth = bounds.Width;
        if (label.Appearance is { } style)
        {
            var face = AnnotationTypeface(label);
            var (ink, backing) = AnnotationPaint(label.Rgb, style.Background);
            input.FontFamily = face.FontFamily;
            input.FontWeight = face.Weight;
            input.Background = backing ?? Brushes.Transparent;
            input.BorderThickness = backing is null ? new Thickness(0, 0, 0, 1) : new Thickness(0);
            input.Foreground = ink;
            input.CaretBrush = ink;
            inputWidth = Math.Max(inputWidth, label.LineWidth + 2 * AnnotationPadding(label));
        }
        input.Width = Math.Clamp(inputWidth * AnnotationScale + 7, Math.Min(32, CanvasPicture.Width), CanvasPicture.Width);
        input.MinHeight = Math.Min(CanvasPicture.Height, Math.Max(22, Math.Max(bounds.Height, _draftMinimumHeight) * AnnotationScale));
        double top = Math.Clamp(origin.Y, 0, CanvasPicture.Height - input.MinHeight);
        input.MaxHeight = Math.Max(input.MinHeight, CanvasPicture.Height - top);
        Canvas.SetLeft(input, Math.Clamp(origin.X, 0, CanvasPicture.Width - input.Width));
        Canvas.SetTop(input, top);
    }

    private void EndAnnotationInput()
    {
        _annotationDraft = null;
        _annotationInput = null;
        _draftMinimumHeight = 0;
        AnnotationInputLayer.Children.Clear();
        RefreshAnnotationOverlay();
    }

    internal void FinishPendingAnnotation()
    {
        if (_annotationDraft is not { } draft || _annotationInput is not { } input) return;
        var text = AnnotationText(draft, input.Text);
        var previous = CurrentAnnotations.OfType<PictureAnnotation>().FirstOrDefault(label => label.Id == draft.Id);
        EndAnnotationInput();
        if (string.IsNullOrWhiteSpace(text) || (previous is not null && previous.Text == text &&
            previous.Size == draft.Size && previous.Rgb == draft.Rgb && previous.Appearance == draft.Appearance)) return;
        var label = DraftLayout(draft, text);
        CommitAnnotation(label, $"{(previous is null ? "Added" : "Edited")} {label.Kind.ToLowerInvariant()}");
    }

    private void CommitAnnotation(PictureMark mark, string description)
    {
        var marks = CurrentAnnotations.ToList();
        int index = marks.FindIndex(item => item.Id == mark.Id);
        if (index < 0) marks.Add(mark);
        else marks[index] = mark;
        _selectedAnnotation = mark.Id;
        AddRevision(new PictureRevision(CurrentPreview, _pixelWidth, _pixelHeight, null, marks, description, mark.Detail));
        RefreshPicture();
    }

    private void UpdateAnnotationStyle(bool sizeChanged)
    {
        if (_tool is not ("Text" or "Label")) return;
        if (_annotationDraft is { } draft)
        {
            _annotationDraft = draft with
            {
                Rgb = _annotationRgb, Size = sizeChanged ? PresetAnnotationSize : draft.Size,
                Appearance = draft.Appearance is null ? null : CurrentTextAppearance,
            };
            ArrangeAnnotationInput();
        }
        else if (_tool == "Text" && !sizeChanged &&
            CurrentAnnotations.OfType<PictureAnnotation>().FirstOrDefault(item => item.Id == _selectedAnnotation) is { Appearance: not null } selected)
        {
            var formatted = FitAnnotation(selected with { Rgb = _annotationRgb, Appearance = CurrentTextAppearance });
            if (formatted != selected) CommitAnnotation(formatted, "Formatted text");
        }
        else
        {
            _selectedAnnotation = null;
            RefreshAnnotationOverlay();
        }
    }

    private void SelectAnnotationLayer(PictureMark mark)
    {
        FinishPendingAnnotation();
        if (_tool != "Move" && (mark is not PictureAnnotation || _tool is not ("Text" or "Label")))
            _tools["Move"].IsChecked = true;
        _selectedAnnotation = mark.Id;
        if (mark is PictureAnnotation label && _tool == label.Kind) SyncAnnotationOptions(label);
        RefreshAnnotationOverlay();
        CanvasViewport.Focus();
    }

    internal bool HandleAnnotationKey(Key key)
    {
        if (key == Key.Escape && _annotationInput is not null)
        {
            EndAnnotationInput();
            CanvasViewport.Focus();
            return true;
        }
        if (key == Key.Escape && (_textBoxStart is not null || _strokeDrag is not null || _shapeDrag is not null || _inkGesture is not null))
        {
            CancelAnnotationDrag();
            return true;
        }
        if (_tool is not ("Move" or "Text" or "Label") || _selectedAnnotation is not Guid id || _showBefore) return false;
        if (key == Key.Escape)
        {
            CancelAnnotationDrag();
            _selectedAnnotation = null;
            RefreshAnnotationOverlay();
            return true;
        }
        if (key != Key.Delete) return false;
        var mark = CurrentAnnotations.FirstOrDefault(item => item.Id == id);
        if (mark is null) return false;
        CancelAnnotationDrag();
        _selectedAnnotation = null;
        AddRevision(new PictureRevision(CurrentPreview, _pixelWidth, _pixelHeight, null,
            CurrentAnnotations.Where(item => item.Id != id).ToArray(), $"Deleted {mark.Kind.ToLowerInvariant()}", mark.Detail));
        RefreshPicture();
        return true;
    }

    private PictureMark? HitAnnotation(Point point)
    {
        if (!new Rect(0, 0, _pixelWidth, _pixelHeight).Contains(point)) return null;
        for (int i = CurrentAnnotations.Count - 1; i >= 0; i--)
        {
            var mark = CurrentAnnotations[i];
            if (mark is PictureInk ink)
            {
                if (_tool == "Move" && HitInk(ink, point)) return ink;
                continue;
            }
            if (mark is PictureStroke stroke)
            {
                if (_tool == "Move" && HitStroke(stroke, point)) return stroke;
                continue;
            }
            if (mark is PictureShape shape)
            {
                if (_tool == "Move" && HitShape(shape, point)) return shape;
                continue;
            }
            var label = (PictureAnnotation)mark;
            var bounds = AnnotationRect(label, FormatAnnotation(label, Brushes.Black));
            var inverse = AnnotationMatrix(label);
            inverse.Invert();
            if (bounds.Contains(inverse.Transform(point))) return label;
        }
        return null;
    }

    private AnnotationHandle? AnnotationGrip(PictureAnnotation label, Point point)
    {
        var bounds = AnnotationRect(label, FormatAnnotation(label, Brushes.Black));
        var transform = AnnotationMatrix(label);
        double radius = 7 / AnnotationScale;
        foreach (var (corner, opposite) in new[] { (bounds.BottomRight, bounds.TopLeft), (bounds.TopLeft, bounds.BottomRight),
            (bounds.TopRight, bounds.BottomLeft), (bounds.BottomLeft, bounds.TopRight) })
        {
            if ((transform.Transform(corner) - point).Length <= radius) return new AnnotationHandle(corner, opposite);
        }
        if (label.Appearance is not null)
            foreach (var (x, opposite) in new[] { (bounds.Left, bounds.Right), (bounds.Right, bounds.Left) })
            {
                var side = new Point(x, bounds.Height / 2);
                if ((transform.Transform(side) - point).Length <= radius)
                    return new AnnotationHandle(side, new Point(opposite, side.Y), Reflow: true);
            }
        return null;
    }

    private bool HandleAnnotationPointerDown(Point point, MouseButtonEventArgs e)
    {
        if (IsStrokeTool(_tool)) return BeginStroke(point);
        if (IsShapeTool(_tool)) return BeginShape(point);
        if (IsInkTool(_tool)) return BeginInk(point);
        if (_tool is not ("Move" or "Text" or "Label")) return false;
        var inputWasOpen = _annotationInput is not null;
        FinishPendingAnnotation();
        var selected = CurrentAnnotations.FirstOrDefault(item => item.Id == _selectedAnnotation);
        var grip = selected is PictureAnnotation selectedLabel ? AnnotationGrip(selectedLabel, point) : null;
        var strokeGrip = _tool == "Move" && selected is PictureStroke selectedStroke ? StrokeGrip(selectedStroke, point) : null;
        var shapeGrip = _tool == "Move" && selected is PictureShape selectedShape ? ShapeGrip(selectedShape, point) : null;
        var inkGrip = _tool == "Move" && selected is PictureInk selectedInk ? InkGrip(selectedInk, point) : null;
        var mark = grip is not null || strokeGrip is not null || shapeGrip is not null || inkGrip is not null
            ? selected : HitAnnotation(point);
        if (mark is PictureInk ink)
        {
            _selectedAnnotation = ink.Id;
            if (CanvasViewport.CaptureMouse())
                _inkGesture = new InkGesture(ink, point, ink, Grip: inkGrip);
            CanvasViewport.Focus();
            RefreshAnnotationOverlay();
            return true;
        }
        if (mark is PictureShape shape)
        {
            _selectedAnnotation = shape.Id;
            if (CanvasViewport.CaptureMouse())
                _shapeDrag = new ShapeDrag(shape, point, IsNew: false, shapeGrip, shape);
            CanvasViewport.Focus();
            RefreshAnnotationOverlay();
            return true;
        }
        if (mark is PictureStroke stroke)
        {
            _selectedAnnotation = stroke.Id;
            if (CanvasViewport.CaptureMouse())
                _strokeDrag = new StrokeDrag(stroke, point, strokeGrip ?? StrokePart.Body, stroke);
            CanvasViewport.Focus();
            RefreshAnnotationOverlay();
            return true;
        }
        if (mark is PictureAnnotation label)
        {
            _selectedAnnotation = label.Id;
            if (e.ClickCount == 2 && grip is null)
            {
                if (_tool != label.Kind) SelectAnnotationMode(label.Kind);
                SyncAnnotationOptions(label);
                BeginAnnotationInput(point, label);
                return true;
            }
            if (_tool == label.Kind)
                SyncAnnotationOptions(label);
            if (CanvasViewport.CaptureMouse())
                _annotationDrag = new AnnotationDrag(label, point, grip, label);
            CanvasViewport.Focus();
            RefreshAnnotationOverlay();
            return true;
        }

        _selectedAnnotation = null;
        if (_tool == "Label" && new Rect(0, 0, _pixelWidth, _pixelHeight).Contains(point))
        {
            BeginAnnotationInput(point);
            return true;
        }
        if (_tool == "Text" && new Rect(0, 0, _pixelWidth, _pixelHeight).Contains(point) && CanvasViewport.CaptureMouse())
        {
            _textBoxStart = point;
            CanvasViewport.Focus();
            RefreshAnnotationOverlay();
            return true;
        }
        RefreshAnnotationOverlay();
        return inputWasOpen;
    }

    private int ClosestAnnotationSize(PictureAnnotation label)
    {
        double fraction = label.Size / Math.Min(_pixelWidth, _pixelHeight);
        return Enumerable.Range(0, AnnotationSizeFractions.Length).MinBy(index => Math.Abs(AnnotationSizeFractions[index] - fraction));
    }

    private void SyncAnnotationOptions(PictureAnnotation label)
    {
        _annotationRgb = label.Rgb;
        _annotationSize = ClosestAnnotationSize(label);
        if (label.Appearance is { } style)
        {
            _annotationFace = style.Face;
            _annotationBold = style.Bold;
            _annotationOutline = style.Outline;
            _annotationShadow = style.Shadow;
            _annotationBackground = style.Background;
        }
        RenderToolOptions();
    }

    private bool UpdateAnnotationPointer(Point point)
    {
        if (_inkGesture is { } ink)
        {
            UpdateInkGesture(ink, point);
            return true;
        }
        if (_shapeDrag is { } shape)
        {
            UpdateShapeDrag(shape, point);
            return true;
        }
        if (_strokeDrag is { } stroke)
        {
            UpdateStrokeDrag(stroke, point);
            return true;
        }
        if (_textBoxStart is Point start)
        {
            _textBoxFrame = new Rect(start, new Point(Math.Clamp(point.X, 0, _pixelWidth),
                Math.Clamp(point.Y, 0, _pixelHeight)));
            RefreshAnnotationOverlay();
            return true;
        }
        if (_annotationDrag is { } drag)
        {
            var delta = point - drag.Start;
            if (drag.Preview == drag.Original && delta.Length * AnnotationScale < SystemParameters.MinimumHorizontalDragDistance)
                return true;
            var label = drag.Original;
            if (drag.Handle is { Reflow: true } side)
            {
                var matrix = AnnotationMatrix(label);
                var inverse = matrix;
                inverse.Invert();
                double dx = inverse.Transform(point).X - inverse.Transform(drag.Start).X;
                bool left = side.At.X == 0;
                double oldWidth = side.At.X + side.Opposite.X;
                double minWidth = Math.Min(_pixelWidth, label.Size * 1.4);
                double width = Math.Clamp(oldWidth + (left ? -dx : dx), minWidth, _pixelWidth);
                var at = left ? matrix.Transform(new Point(oldWidth - width, 0)) : label.At;
                label = label with
                {
                    At = at, LineWidth = Math.Max(1, width - 2 * AnnotationPadding(label)),
                    MinimumWidth = width,
                };
            }
            else if (drag.Handle is { } corner)
            {
                var matrix = AnnotationMatrix(label);
                var anchor = matrix.Transform(corner.Opposite);
                var diagonal = matrix.Transform(corner.At) - anchor;
                double scale = Math.Clamp(1 + (delta * diagonal) / diagonal.LengthSquared, 1 / label.Size, 2048 / label.Size);
                var resized = ScaleAnnotation(label, scale);
                var origin = anchor + (label.At - anchor) * scale;
                label = resized with { At = origin };
            }
            else label = label with { At = label.At + delta };
            _annotationDrag = drag with { Preview = FitAnnotation(label) };
            RefreshAnnotationOverlay();
            return true;
        }

        if (IsStrokeTool(_tool) || IsShapeTool(_tool) || IsInkTool(_tool))
        {
            CanvasViewport.Cursor = InsidePicture(point) ? Cursors.Cross : null;
            return false;
        }
        if (_tool is not ("Move" or "Text" or "Label")) return false;
        var selected = CurrentAnnotations.FirstOrDefault(item => item.Id == _selectedAnnotation);
        if (selected is PictureAnnotation selectedLabel && AnnotationGrip(selectedLabel, point) is { } grip)
        {
            CanvasViewport.Cursor = grip.Reflow ? Cursors.SizeWE :
                (grip.At.X == 0) == (grip.At.Y == 0) ? Cursors.SizeNWSE : Cursors.SizeNESW;
        }
        else if (_tool == "Move" && selected is PictureStroke selectedStroke && StrokeGrip(selectedStroke, point) is not null)
            CanvasViewport.Cursor = Cursors.Cross;
        else if (_tool == "Move" && selected is PictureShape selectedShape && ShapeGrip(selectedShape, point) is { } shapeGrip)
            CanvasViewport.Cursor = (shapeGrip.At.X == selectedShape.Frame.Left) == (shapeGrip.At.Y == selectedShape.Frame.Top)
                ? Cursors.SizeNWSE : Cursors.SizeNESW;
        else if (_tool == "Move" && selected is PictureInk selectedInk && InkGrip(selectedInk, point) is { } inkGrip)
            CanvasViewport.Cursor = (inkGrip.At.X == selectedInk.Outline.Bounds.Left) == (inkGrip.At.Y == selectedInk.Outline.Bounds.Top)
                ? Cursors.SizeNWSE : Cursors.SizeNESW;
        else if (HitAnnotation(point) is not null) CanvasViewport.Cursor = Cursors.SizeAll;
        else
        {
            bool inPhoto = new Rect(0, 0, _pixelWidth, _pixelHeight).Contains(point);
            CanvasViewport.Cursor = !inPhoto ? null : _tool switch
            {
                "Text" => Cursors.Cross,
                "Label" => Cursors.IBeam,
                _ => null,
            };
        }
        return false;
    }

    private bool FinishAnnotationDrag(Point point)
    {
        if (FinishStrokeDrag(point) || FinishShapeDrag(point) || FinishInkGesture(point)) return true;
        if (_textBoxStart is Point start)
        {
            UpdateAnnotationPointer(point);
            var frame = _textBoxFrame ?? new Rect(start, start);
            _textBoxStart = null;
            _textBoxFrame = null;
            CanvasViewport.ReleaseMouseCapture();
            if (frame.Width * AnnotationScale < SystemParameters.MinimumHorizontalDragDistance)
            {
                double width = Math.Min(_pixelWidth, Math.Max(PresetAnnotationSize * 4, _pixelWidth * .22));
                frame = new Rect(Math.Min(start.X, _pixelWidth - width), start.Y, width, PresetAnnotationSize * 1.5);
            }
            BeginAnnotationInput(frame.TopLeft, frame: frame);
            return true;
        }
        if (_annotationDrag is null) return false;
        UpdateAnnotationPointer(point);
        var drag = _annotationDrag!;
        _annotationDrag = null;
        CanvasViewport.ReleaseMouseCapture();
        if (drag.Preview != drag.Original)
            CommitAnnotation(drag.Preview, $"{(drag.Handle.HasValue ? "Resized" : "Moved")} {drag.Original.Kind.ToLowerInvariant()}");
        return true;
    }

    private void CancelAnnotationDrag()
    {
        if (!HasAnnotationGesture) return;
        _strokeDrag = null;
        _shapeDrag = null;
        _inkGesture = null;
        _annotationDrag = null;
        _textBoxStart = null;
        _textBoxFrame = null;
        if (CanvasViewport.IsMouseCaptured) CanvasViewport.ReleaseMouseCapture();
        RefreshAnnotationOverlay();
    }

    private bool HasAnnotationGesture =>
        _annotationDrag is not null || _strokeDrag is not null || _shapeDrag is not null ||
        _inkGesture is not null || _textBoxStart.HasValue;
}
