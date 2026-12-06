using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using DocuFlow.UI.Wheel;
using static DocuFlow.UI.Wheel.WheelGeometry;

namespace DocuFlow.UI.Settings;

/// <summary>
/// An editable copy of the wheel for Settings → Wheel: the same slices, in the same places, as the real one. Click a
/// slice to hide it (it turns into a faded, dashed outline) or to bring it back.
/// </summary>
public sealed class WheelEditor : FrameworkElement
{
    private IReadOnlyList<WheelEntry> _entries = [];
    private IReadOnlySet<string> _hidden = new HashSet<string>();
    private int _hover = HitOutside;
    public bool IsSettingsPreview { get; set; }

    /// <summary>A slice was clicked: its key (an option id or a group key).</summary>
    public event Action<string>? Toggled;

    public WheelEditor()
    {
        Cursor = Cursors.Arrow;
        Focusable = false;
    }

    /// <summary>Highlights a slice as if hovered (the guide's demo; real hovering sets this itself).</summary>
    public void SetHover(int index)
    {
        if (_hover == index) return;
        _hover = index;
        InvalidateVisual();
    }

    public void Show(IReadOnlyList<WheelEntry> entries, IReadOnlySet<string> hidden)
    {
        _entries = entries;
        _hidden = hidden;
        if (IsSettingsPreview)
        {
            UpdateTooltip();
            AutomationProperties.SetName(this, "File wheel preview");
            AutomationProperties.SetHelpText(this, string.Join(", ", entries.Select(entry => entry.Choice.Label +
                (entry.IsPlanned ? " (planned)" : hidden.Contains(entry.Choice.Key) ? " (hidden)" : ""))));
        }
        InvalidateVisual();
    }

    private double Scale => Math.Min(ActualWidth, ActualHeight) / Disc;

    private int Hit(Point p)
    {
        double k = Scale;
        if (k <= 0) return HitOutside;
        return HitTest(p.X / k - Disc / 2, p.Y / k - Disc / 2, _entries.Count);
    }

    /// <summary>The slice whose direction the pointer is in (anywhere on or around the wheel): the drop position.</summary>
    private int SliceAtAngle(Point p)
    {
        double k = Scale, n = Math.Max(1, _entries.Count);
        double angle = Math.Atan2(p.Y / k - Disc / 2, p.X / k - Disc / 2) * 180 / Math.PI;
        double step = 360 / n, rel = ((angle + 90 + step / 2) % 360 + 360) % 360;
        return Math.Min((int)n - 1, (int)(rel / step));
    }

    // ------------------------------------------------------------------ click to hide, drag to move

    private const double DragThreshold = 6;
    private int _press = -1, _dropAt = -1;
    private Point _pressAt, _pointer;
    private bool _dragging;

    /// <summary>A slice was dragged to a new place: the keys of the whole wheel in their new order.</summary>
    public event Action<IReadOnlyList<string>>? Reordered;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this);
        int hit = Hit(p);
        if (hit < 0 || hit >= _entries.Count || _entries[hit].IsPlanned) return;
        _press = hit;
        _pressAt = p;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_press >= 0)
        {
            if (!_dragging && (p - _pressAt).Length > DragThreshold) _dragging = true;
            if (_dragging)
            {
                _pointer = p;
                _dropAt = SliceAtAngle(p);
                if (_entries[_dropAt].IsPlanned)
                    _dropAt = Enumerable.Range(0, _entries.Count).Where(index => !_entries[index].IsPlanned)
                        .MinBy(index => Math.Min(Math.Abs(index - _dropAt), _entries.Count - Math.Abs(index - _dropAt)));
                Cursor = Cursors.SizeAll;
                InvalidateVisual();
                return;
            }
        }
        int hit = Hit(p);
        Cursor = hit >= 0 && !_entries[hit].IsPlanned ? Cursors.Hand : Cursors.Arrow;
        if (hit == _hover) return;
        _hover = hit;
        if (IsSettingsPreview) UpdateTooltip();
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        if (_dragging) return; // captured: keep dragging
        _hover = HitOutside;
        if (IsSettingsPreview) UpdateTooltip();
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ReleaseMouseCapture();
        if (_press < 0) return;
        int press = _press, drop = _dropAt;
        bool dragged = _dragging;
        _press = _dropAt = -1;
        _dragging = false;
        Cursor = Cursors.Hand;
        if (dragged)
        {
            if (drop >= 0 && drop != press)
                Reordered?.Invoke(Moved(_entries, press, drop).Where(entry => !entry.IsPlanned).Select(entry => entry.Choice.Key).ToList());
            InvalidateVisual();
        }
        else if (Hit(e.GetPosition(this)) == press) Toggled?.Invoke(_entries[press].Choice.Key);
    }

    /// <summary>Shows a drag in progress without a mouse (the guide's demo).</summary>
    public void PreviewDrag(int from, int to, Point pointer)
    {
        _press = from; _dropAt = to; _dragging = true; _pointer = pointer;
        InvalidateVisual();
    }

    public void EndPreview()
    {
        if (!_dragging) return;
        _press = _dropAt = -1; _dragging = false;
        InvalidateVisual();
    }

    private static List<WheelEntry> Moved(IReadOnlyList<WheelEntry> list, int from, int to)
    {
        var slots = Enumerable.Range(0, list.Count).Where(index => !list[index].IsPlanned).ToList();
        var editable = slots.Select(index => list[index]).ToList();
        var item = list[from];
        editable.RemoveAt(slots.IndexOf(from));
        editable.Insert(slots.IndexOf(to), item);
        var order = new Queue<WheelEntry>(editable);
        return list.Select(entry => entry.IsPlanned ? entry : order.Dequeue()).ToList();
    }

    private void UpdateTooltip()
    {
        var entry = _hover >= 0 && _hover < _entries.Count ? _entries[_hover] : null;
        ToolTip = entry is null ? null : entry.IsPlanned ? $"{entry.Choice.Label} · Planned" : entry.Choice.Label;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double k = Scale;
        if (k <= 0) return;
        // Draw in the wheel's own units (a 300-unit disc), centred, then scale to the control.
        dc.PushTransform(new ScaleTransform(k, k));
        dc.PushTransform(new TranslateTransform(Disc / 2 - Extent / 2, Disc / 2 - Extent / 2));
        var c = new Point(Extent / 2, Extent / 2);

        Color segment = ThemeManager.Token("WheelSegment"), text = ThemeManager.Token("WheelSegmentText"), accent = ThemeManager.Token("Accent");
        Color wheelBase = ThemeManager.Token("WheelBase");
        dc.DrawEllipse(new SolidColorBrush(wheelBase), new Pen(new SolidColorBrush(Color.FromArgb(0x30, text.R, text.G, text.B)), 1), c, DiscR, DiscR);

        // While dragging, draw the order as it would be after dropping, so the slices make room as you move.
        bool dragging = _dragging && _press >= 0 && _dropAt >= 0;
        var entries = dragging ? Moved(_entries, _press, _dropAt) : _entries.ToList();
        int n = entries.Count;
        double step = Step(n);
        var display = (FontFamily)FindResource("Orbit.Font.Display");
        var icons = (FontFamily)FindResource("Orbit.Font.Icons");
        for (int i = 0; i < n; i++)
        {
            var entry = entries[i];
            bool hidden = _hidden.Contains(entry.Choice.Key), moving = dragging && i == _dropAt;
            bool hover = moving || (!dragging && i == _hover);
            double mid = MidAngle(i, n);
            var geo = RadialWheel.Sector(mid - step / 2, mid + step / 2, n == 1 ? 0 : Gap);
            Color slice = entry.IsPlanned ? Blend(segment, wheelBase, 0.36) : segment;
            Brush fill = hidden ? Brushes.Transparent : new SolidColorBrush(hover && !entry.IsPlanned ? Blend(slice, accent, 0.18) : slice);
            var outline = hidden
                ? new Pen(new SolidColorBrush(Color.FromArgb(hover ? (byte)0xB0 : (byte)0x66, text.R, text.G, text.B)), 1.5) { DashStyle = new DashStyle([4, 3], 0) }
                : new Pen(new SolidColorBrush(hover && !entry.IsPlanned ? accent : slice), moving ? 3 : hover ? 2 : Corner) { LineJoin = PenLineJoin.Round };
            dc.DrawGeometry(fill, outline, geo);

            // Glyph and label at the same radius as the real wheel; hidden slices say so.
            double a = mid * Math.PI / 180;
            var at = new Point(c.X + LabelR * Math.Cos(a), c.Y + LabelR * Math.Sin(a));
            byte alpha = hidden ? (byte)0x70 : entry.IsPlanned ? (byte)0xB0 : (byte)0xFF;
            var ink = new SolidColorBrush(Color.FromArgb(alpha, text.R, text.G, text.B));
            bool dense = IsSettingsPreview && n >= 12;
            var glyphText = hidden ? "\uED1A" : entry.Choice.Glyph;
            var glyph = glyphText is null ? null : Text(glyphText, icons, dense ? 12 : 17, FontWeights.Normal, ink, 40);
            var dots = !hidden && (entry.Members.Count > 0 || entry.HasPlannedSubmenu)
                ? Text("• • •", display, 7, FontWeights.Normal, ink, 40) : null;
            double labelWidth = dense ? 56 : 74;
            var label = Text(entry.Choice.Label, display, dense ? 8.8 : n > 6 ? 10.5 : 11.5, FontWeights.SemiBold, ink, labelWidth);
            if (dense)
                (label, labelWidth, at) = FitDenseLabel(entry.Choice.Label, display, ink, at, c, mid, step, glyph, dots);
            double total = label.Height + (glyph is null ? 0 : glyph.Height + 2) + (IsSettingsPreview && dots is not null ? dots.Height : 0);
            double y = at.Y - total / 2;
            if (glyph is not null) { dc.DrawText(glyph, new Point(at.X - 20, y)); y += glyph.Height + 2; }
            dc.DrawText(label, new Point(at.X - labelWidth / 2, y));
            if (dots is not null) dc.DrawText(dots, new Point(at.X - 20, y + label.Height + 1));
        }

        // Hub: how many slices are on.
        dc.DrawEllipse(new SolidColorBrush(ThemeManager.Token("WheelHub")), new Pen(new SolidColorBrush(Color.FromArgb(0x22, text.R, text.G, text.B)), 1), c, HubR, HubR);
        int shown = _entries.Count(e => !_hidden.Contains(e.Choice.Key));
        bool overPlanned = _hover >= 0 && _hover < n && _entries[_hover].IsPlanned;
        var ink2 = new SolidColorBrush(text);
        var big = Text(n == 0 ? "—" : $"{shown} of {n}", display, 17, FontWeights.SemiBold, ink2, 100);
        var small = Text(dragging ? "Drop to place it" : overPlanned ? "Planned" : _hover >= 0 && _hover < n ? (_hidden.Contains(_entries[_hover].Choice.Key) ? "Click to show · drag to move" : "Click to hide · drag to move") : IsSettingsPreview ? "in this preview" : "on the wheel",
            display, 10, FontWeights.Normal, new SolidColorBrush(Color.FromArgb(0xA0, text.R, text.G, text.B)), 100);
        dc.DrawText(big, new Point(c.X - 50, c.Y - big.Height / 2 - 6));
        dc.DrawText(small, new Point(c.X - 50, c.Y + big.Height / 2 - 4));
        dc.Pop();
        dc.Pop();

        // The slice being moved, as a label under the pointer.
        if (dragging)
        {
            var label = Text(_entries[_press].Choice.Label, display, 12, FontWeights.SemiBold, new SolidColorBrush(ThemeManager.Token("OnAccent")), 160);
            label.TextAlignment = TextAlignment.Left;
            var box = new Rect(_pointer.X + 12, _pointer.Y + 14, label.Width + 20, label.Height + 10);
            dc.DrawRoundedRectangle(new SolidColorBrush(accent), null, box, box.Height / 2, box.Height / 2);
            dc.DrawText(label, new Point(box.X + 10, box.Y + 5));
        }
    }

    private (FormattedText Label, double Width, Point Position) FitDenseLabel(string name, FontFamily display, Brush ink,
        Point at, Point centre, double angle, double step, FormattedText? glyph, FormattedText? dots)
    {
        double above = glyph is null ? 0 : glyph.Height + 2;
        double below = dots?.Height ?? 0;
        double radians = angle * Math.PI / 180;
        var outward = new Vector(Math.Cos(radians), Math.Sin(radians));
        foreach (double size in new[] { 8.8, 8.1, 7.4 })
        {
            var wide = Text(name, display, size, FontWeights.SemiBold, ink, 120);
            foreach (double width in new[] { 58.0, 46.0, 36.0 })
            {
                if (width < wide.MinWidth) continue;
                var label = Text(name, display, size, FontWeights.SemiBold, ink, width);
                foreach (double shift in new[] { 0.0, 9.0, -9.0, 17.0, -17.0 })
                {
                    Point position = at + outward * shift;
                    Vector offset = position - centre;
                    if (LabelFits(offset.X, offset.Y + (above - below) / 2, label.Width, label.Height, angle, step))
                        return (label, width, position);
                }
            }
        }
        return (Text(name, display, 7.4, FontWeights.SemiBold, ink, 56), 56, at);
    }

    private FormattedText Text(string s, FontFamily family, double size, FontWeight weight, Brush brush, double maxWidth)
    {
        var t = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        { TextAlignment = TextAlignment.Center, MaxTextWidth = maxWidth, Trimming = TextTrimming.CharacterEllipsis, MaxLineCount = 2 };
        return t;
    }

    private static Color Blend(Color a, Color b, double k) =>
        Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));
}
