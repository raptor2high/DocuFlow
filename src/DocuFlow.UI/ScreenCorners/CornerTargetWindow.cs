using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using DocuFlow.Infrastructure;
using DocuFlow.Windows.Interop;
using ShapePath = System.Windows.Shapes.Path;

namespace DocuFlow.UI.ScreenCorners;

public sealed class CornerTargetWindow : Window
{
    public const double Radius = 150;
    private readonly Grid _face;
    private readonly ShapePath _surface, _activeSurface, _outline, _activeOutline, _rim;
    private readonly Grid _horizontalEdgeFade, _verticalEdgeFade, _activeEdge;
    private readonly Button _button;
    private readonly Grid _buttonContent;
    private readonly TextBlock _label, _icon;
    private readonly ScaleTransform _openingScale = new();
    private Win32.RECT _bounds;
    private ScreenCorner _corner;
    private bool _launcherPressed, _highlighted;

    public CornerTargetWindow()
    {
        Title = "DocuFlow screen corner";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Width = Height = Radius;
        SourceInitialized += (_, _) => Win32.AddExStyle(new WindowInteropHelper(this).Handle, Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW);

        _icon = new TextBlock { FontSize = 19, Margin = new Thickness(0, 0, 0, 4), HorizontalAlignment = HorizontalAlignment.Center };
        _icon.SetResourceReference(StyleProperty, "Orbit.Glyph");
        _icon.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Accent");
        _label = new TextBlock
        {
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
            FontSize = 13, LineHeight = 16, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 32,
        };
        _label.SetResourceReference(StyleProperty, "Orbit.Text.BodyStrong");
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(_icon);
        text.Children.Add(_label);
        var labelArea = new Grid { Width = 92, Height = 64 };
        labelArea.Children.Add(text);
        var faceLabels = new Canvas
        {
            Width = Radius, Height = Radius, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        };
        faceLabels.Children.Add(labelArea);
        _buttonContent = labelArea;
        _button = new Button
        {
            Content = faceLabels, Focusable = false, Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Stretch);
        _button.Template = new ControlTemplate(typeof(Button)) { VisualTree = presenter };
        _button.Click += (_, _) => { if (!AllowDrop) LaunchRequested?.Invoke(); };

        _surface = new ShapePath();
        _activeSurface = new ShapePath { Opacity = 0, IsHitTestVisible = false };
        _outline = new ShapePath { StrokeThickness = 1.2 };
        _activeOutline = new ShapePath { StrokeThickness = 1.5 };
        _rim = new ShapePath();
        _activeEdge = new Grid { Opacity = 0, Children = { _rim, _activeOutline } };
        _verticalEdgeFade = new Grid { Children = { _outline, _activeEdge } };
        _horizontalEdgeFade = new Grid { IsHitTestVisible = false, Children = { _verticalEdgeFade } };
        _face = new Grid { RenderTransform = _openingScale, ClipToBounds = true };
        _face.Children.Add(_surface);
        _face.Children.Add(_activeSurface);
        _face.Children.Add(_horizontalEdgeFade);
        _face.Children.Add(_button);
        Content = _face;
        // A window that never takes focus cannot rely on ButtonBase gaining mouse capture.
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (AllowDrop || !HitsFace(e.GetPosition(_face))) return;
            _launcherPressed = true;
            e.Handled = true;
        };
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (AllowDrop || !_launcherPressed) return;
            _launcherPressed = false;
            e.Handled = true;
            if (HitsFace(e.GetPosition(_face))) LaunchRequested?.Invoke();
        };
        MouseMove += (_, e) => { if (!AllowDrop) SetHighlight(HitsFace(e.GetPosition(_face))); };
        MouseLeave += (_, _) =>
        {
            _launcherPressed = false;
            if (!AllowDrop) SetHighlight(false);
        };
        IsVisibleChanged += (_, _) => _launcherPressed = false;

        DragEnter += ShowDropFeedback;
        DragOver += ShowDropFeedback;
        DragLeave += (_, _) => SetHighlight(false);
        Drop += (_, e) =>
        {
            e.Handled = true;
            e.Effects = DragDropEffects.None;
            if (!HitsFace(e.GetPosition(_face)) || !CanAccept(e)) return;
            try
            {
                if (e.Data.GetData(DataFormats.FileDrop, autoConvert: false) is string[] { Length: > 0 } files &&
                    FilesDropped?.Invoke(files) == true) e.Effects = DragDropEffects.Copy;
            }
            catch (System.Runtime.InteropServices.COMException) { /* The drag source is no longer available. */ }
        };
    }

    public event Action? LaunchRequested;
    public event Func<string[], bool>? FilesDropped;

    public void UpdateLauncherHover(Win32.POINT pointer)
    {
        if (!AllowDrop) SetHighlight(Contains(pointer));
    }

    public bool Contains(Win32.POINT point)
    {
        if (!IsVisible || point.X < _bounds.Left || point.X >= _bounds.Right ||
            point.Y < _bounds.Top || point.Y >= _bounds.Bottom) return false;
        double x = IsRight(_corner) ? _bounds.Right - point.X : point.X - _bounds.Left;
        double y = IsBottom(_corner) ? _bounds.Bottom - point.Y : point.Y - _bounds.Top;
        x /= _bounds.Width;
        y /= _bounds.Height;
        return x * x + y * y <= 1;
    }

    public void Present(ScreenCorner corner, Win32.RECT bounds, string glyph, string label, bool dropMode)
    {
        bool opening = !IsVisible || _corner != corner || !_bounds.Equals(bounds) || AllowDrop != dropMode;
        if (!opening && _label.Text == label && _icon.Text == glyph) return;
        _bounds = bounds;
        _corner = corner;
        _launcherPressed = false;
        AllowDrop = dropMode;
        _button.Cursor = dropMode ? null : Cursors.Hand;
        _button.IsHitTestVisible = !dropMode;
        _label.Text = label;
        _icon.Text = glyph;
        AutomationProperties.SetName(_button, label);
        if (!opening) return;

        SetQuadrant(corner);
        SetHighlight(false, immediate: true);
        bool animate = !ThemeManager.Current.AnimationsSuppressed && !ThemeManager.Current.HighContrast;
        _openingScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _openingScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        _face.BeginAnimation(OpacityProperty, null);
        _openingScale.ScaleX = _openingScale.ScaleY = animate ? 0.56 : 1;
        _face.Opacity = animate ? 0.32 : 1;

        var handle = new WindowInteropHelper(this).EnsureHandle();
        Win32.SetWindowPos(handle, Win32.HWND_TOPMOST, bounds.Left, bounds.Top, bounds.Width, bounds.Height, Win32.SWP_NOACTIVATE);
        if (!IsVisible)
        {
            Show();
            Win32.SetWindowPos(handle, Win32.HWND_TOPMOST, bounds.Left, bounds.Top, bounds.Width, bounds.Height, Win32.SWP_NOACTIVATE);
        }
        if (animate) AnimateOpening();
    }

    private void SetQuadrant(ScreenCorner corner)
    {
        bool right = IsRight(corner), bottom = IsBottom(corner);
        var vertex = new Point(right ? Radius : 0, bottom ? Radius : 0);
        var start = new Point(right ? 0 : Radius, vertex.Y);
        var end = new Point(vertex.X, bottom ? 0 : Radius);
        var sweep = right == bottom ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;
        var quadrant = new StreamGeometry();
        using (var drawing = quadrant.Open())
        {
            drawing.BeginFigure(vertex, isFilled: true, isClosed: true);
            drawing.LineTo(start, isStroked: false, isSmoothJoin: false);
            drawing.ArcTo(end, new Size(Radius, Radius), 0, false, sweep, false, true);
        }
        quadrant.Freeze();
        var arc = new StreamGeometry();
        using (var drawing = arc.Open())
        {
            drawing.BeginFigure(start, isFilled: false, isClosed: false);
            drawing.ArcTo(end, new Size(Radius, Radius), 0, false, sweep, true, true);
        }
        arc.Freeze();
        _surface.Data = _activeSurface.Data = _rim.Data = quadrant;
        _outline.Data = _activeOutline.Data = arc;
        _button.Clip = quadrant;

        _face.RenderTransformOrigin = new Point(right ? 1 : 0, bottom ? 1 : 0);
        const double labelCenter = Radius * 0.41;
        Canvas.SetLeft(_buttonContent, (right ? Radius - labelCenter : labelCenter) - _buttonContent.Width / 2);
        Canvas.SetTop(_buttonContent, (bottom ? Radius - labelCenter : labelCenter) - _buttonContent.Height / 2);

        var origin = _face.RenderTransformOrigin;
        _horizontalEdgeFade.OpacityMask = EdgeFade(new Point(origin.X, 0), new Point(1 - origin.X, 0));
        _verticalEdgeFade.OpacityMask = EdgeFade(new Point(0, origin.Y), new Point(0, 1 - origin.Y));
        _rim.OpacityMask = new RadialGradientBrush
        {
            Center = origin, GradientOrigin = origin, RadiusX = 1, RadiusY = 1,
            GradientStops =
            [
                new GradientStop(Colors.Transparent, 0.56),
                new GradientStop(Color.FromArgb(14, 255, 255, 255), 0.80),
                new GradientStop(Color.FromArgb(96, 255, 255, 255), 1),
            ],
        };
        _surface.SetResourceReference(Shape.FillProperty, "Orbit.Surface");
        _outline.SetResourceReference(Shape.StrokeProperty, "Orbit.Stroke");
        _activeSurface.SetResourceReference(Shape.FillProperty, "Orbit.AccentSubtle");
        _activeOutline.SetResourceReference(Shape.StrokeProperty, "Orbit.Accent");
        _rim.SetResourceReference(Shape.FillProperty, "Orbit.Accent");
    }

    private static LinearGradientBrush EdgeFade(Point edge, Point interior)
    {
        var mask = new LinearGradientBrush(Colors.Transparent, Colors.White, edge, interior);
        mask.GradientStops[1].Offset = 0.15;
        mask.Freeze();
        return mask;
    }

    private void AnimateOpening()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var grow = new DoubleAnimation(1, TimeSpan.FromMilliseconds(185)) { EasingFunction = ease };
        _openingScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        _openingScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        _face.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(140))
        {
            EasingFunction = ease,
        });
    }

    private static bool IsRight(ScreenCorner corner) => corner is ScreenCorner.TopRight or ScreenCorner.BottomRight;
    private static bool IsBottom(ScreenCorner corner) => corner is ScreenCorner.BottomLeft or ScreenCorner.BottomRight;

    private bool HitsFace(Point point) => _surface.Data?.FillContains(point) == true;

    private static bool CanAccept(DragEventArgs e) =>
        (e.AllowedEffects & DragDropEffects.Copy) != 0 && e.Data.GetDataPresent(DataFormats.FileDrop, autoConvert: false);

    private void ShowDropFeedback(object sender, DragEventArgs e)
    {
        bool accept = HitsFace(e.GetPosition(_face)) && CanAccept(e);
        SetHighlight(accept);
        e.Effects = accept ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void SetHighlight(bool active, bool immediate = false)
    {
        if (!immediate && _highlighted == active) return;
        _highlighted = active;
        ChangeOpacity(_activeSurface, active ? 1 : 0);
        _rim.Visibility = ThemeManager.Current.HighContrast ? Visibility.Collapsed : Visibility.Visible;
        ChangeOpacity(_activeEdge, active ? 1 : 0);

        void ChangeOpacity(UIElement layer, double target)
        {
            double previous = layer.Opacity;
            layer.Opacity = target;
            layer.BeginAnimation(OpacityProperty, immediate || ThemeManager.Current.AnimationsSuppressed ? null :
                new DoubleAnimation(previous, target, TimeSpan.FromMilliseconds(active ? 100 : 130))
                {
                    FillBehavior = FillBehavior.Stop,
                });
        }
    }
}
