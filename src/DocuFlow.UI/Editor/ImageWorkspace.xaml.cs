using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DocuFlow.UI.Editor;

public partial class ImageWorkspace : UserControl
{
    private readonly BitmapSource _picture;
    private int _pixelWidth;
    private int _pixelHeight;
    private readonly Dictionary<Inspector, RadioButton> _inspectorTabs = new();
    private readonly Dictionary<string, RadioButton> _tools = new();
    private Inspector _inspector;
    private QuickTool? _quickTool;
    private string _tool = "Move";
    private double? _zoom;
    private double? _cropRatio;

    private enum Inspector { Simple, Adjust, Looks, AI, Layers, History }
    private enum QuickTool { AutoCorrect, Brightness, Colour, Crop, Rotate, RedEye, Resize, Email }

    public string DocumentName { get; }
    public string? FilePath { get; }

    internal ImageWorkspace(string name, BitmapSource picture, int width, int height, string? filePath = null,
        Func<BitmapSource>? loadOriginal = null)
    {
        DocumentName = name;
        FilePath = filePath;
        _picture = picture;
        _originalWidth = _pixelWidth = width;
        _originalHeight = _pixelHeight = height;
        _loadOriginal = loadOriginal ?? (() => picture);
        InitializeComponent();
        InitializeToolPicker();
        CanvasPicture.Source = picture;
        PictureDimensions.Text = Dimensions;

        AddToolGroup("Select", ("Move", "\uE7C2"), ("Crop", "\uE7A8"));
        AddToolGroup("Draw", ("Text", TextGlyph), ("Arrow", ArrowGlyph), ("Box", BoxGlyph), ("Pen", PenGlyph));
        AddToolGroup("Hide", ("Blur", "\uE890"), ("Black", "\uE003"));
        AddToolGroup("Pixel", ("Pixel", "\uE70F"));
        AddToolGroup("AI", ("Eraser", "\uE75C"));

        foreach (var item in Enum.GetValues<Inspector>())
        {
            var tab = new RadioButton { Content = item.ToString(), Style = (Style)FindResource("WorkspaceChoice") };
            tab.Checked += (_, _) =>
            {
                _inspector = item;
                RenderInspector();
            };
            _inspectorTabs.Add(item, tab);
            InspectorTabs.Children.Add(tab);
        }
        SelectInspector(Inspector.Simple);
        _tools["Move"].IsChecked = true;
        Loaded += (_, _) => ArrangePicture();
    }

    private void AddToolGroup(string heading, params (string Label, string Glyph)[] tools)
    {
        var title = Label(heading.ToUpperInvariant());
        title.FontSize = 9.2;
        title.FontWeight = FontWeights.SemiBold;
        title.TextAlignment = TextAlignment.Center;
        title.SetResourceReference(ForegroundProperty, "Orbit.TextTertiary");
        title.Margin = new Thickness(0, ToolButtons.Children.Count == 0 ? 10.4 : 11.2, 0, 0);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level3);
        ToolButtons.Children.Add(title);
        foreach (var (label, glyph) in tools)
        {
            var button = new RadioButton
            {
                Content = label,
                Tag = glyph,
                Style = (Style)FindResource("CanvasTool"),
                ToolTip = label == "Black" ? "Black box (K)" : label,
            };
            AutomationProperties.SetName(button, label);
            button.Checked += (_, _) =>
            {
                if (label == "Crop")
                {
                    if (_quickTool != QuickTool.Crop) _quickTool = null;
                    UpdateTool("Crop");
                    if (_inspector == Inspector.Simple) RenderInspector();
                }
                else
                {
                    if (_quickTool is QuickTool.Crop or QuickTool.RedEye)
                    {
                        _quickTool = null;
                        if (_inspector == Inspector.Simple) RenderInspector();
                    }
                    UpdateTool(label switch
                    {
                        "Text" => _annotationMode,
                        "Arrow" => _arrowMode.Name,
                        "Box" => _shapeMode.Name,
                        "Pen" => _penMode.Name,
                        _ => label,
                    });
                }
                if (button.IsLoaded) button.BringIntoView();
            };
            if (label == "Text") WireToolPicker(button, "Text and Label", TextVariants, () => _annotationMode, SelectAnnotationMode);
            if (label == "Arrow") WireToolPicker(button, "Arrow tools", ArrowVariants, () => _arrowMode.Name, SelectArrowMode, "DRAW");
            if (label == "Box") WireToolPicker(button, "Shape tools", ShapeVariants, () => _shapeMode.Name, SelectShapeMode, "DRAW");
            if (label == "Pen") WireToolPicker(button, "Pen tools", PenVariants, () => _penMode.Name, SelectPenMode, "DRAW");
            _tools.Add(label, button);
            ToolButtons.Children.Add(button);
        }
    }

    private string Dimensions => $"{_pixelWidth:N0} × {_pixelHeight:N0} px";

    private void SelectInspector(Inspector inspector)
    {
        var tab = _inspectorTabs[inspector];
        if (tab.IsChecked == true) RenderInspector();
        else tab.IsChecked = true;
    }

    internal bool NavigateTo(string command)
    {
        switch (command)
        {
            case "Crop": _tools["Crop"].IsChecked = true; break;
            case "Undo": ChangeRevision(-1); break;
            case "Redo": ChangeRevision(1); break;
            case "Save a copy": OpenExport(saveCopy: true); break;
            case "Resize…": OpenQuickTool(QuickTool.Resize); break;
            case "Light and colour": SelectInspector(Inspector.Adjust); break;
            case "Simple picture mode": SelectInspector(Inspector.Simple); break;
            case "Adjustments panel": SelectInspector(Inspector.Adjust); break;
            case "Show Looks panel": SelectInspector(Inspector.Looks); break;
            case "Show AI tools": SelectInspector(Inspector.AI); break;
            case "Zoom in": ZoomBy(1.25); break;
            case "Zoom out": ZoomBy(0.8); break;
            case "Fit on screen": SetZoom(null); break;
            case "Actual size": SetZoom(1); break;
            case "Export as…": ShowExport(); break;
            default: return false;
        }
        return true;
    }

    internal static bool IsWorkspaceCommand(string label) => label is
        "Crop" or "Undo" or "Redo" or "Save a copy" or "Resize…" or "Light and colour" or "Simple picture mode" or "Adjustments panel" or
        "Show Looks panel" or "Show AI tools" or "Zoom in" or "Zoom out" or "Fit on screen" or "Actual size" or "Export as…";

    private void UpdateTool(string tool)
    {
        FinishPendingAnnotation();
        CancelAnnotationDrag();
        ShowBefore(false);
        if (_tool == "Crop" && tool != "Crop") ResetCrop();
        if (_panStart is not null && Mouse.Captured == CanvasViewport) CanvasViewport.ReleaseMouseCapture();
        _tool = tool;
        BeforeButton.IsEnabled = _revisionIndex > 0 && tool != "Crop";
        RenderToolOptions();
        UpdateCropGuide();
        RefreshAnnotationOverlay();
    }

    private double FitZoom()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        const double inset = 30;
        double width = Math.Max(1, CanvasViewport.ViewportWidth - 2 * inset) * dpi.DpiScaleX;
        double height = Math.Max(1, CanvasViewport.ViewportHeight - 2 * inset) * dpi.DpiScaleY;
        return Math.Min(8, Math.Min(width / _pixelWidth, height / _pixelHeight));
    }

    private void ArrangePicture()
    {
        if (!IsLoaded || CanvasViewport.ViewportWidth <= 0 || CanvasViewport.ViewportHeight <= 0) return;
        double zoom = _zoom ?? FitZoom();
        var dpi = VisualTreeHelper.GetDpi(this);
        CanvasPicture.Width = Math.Max(1, Math.Round(_pixelWidth * zoom) / dpi.DpiScaleX);
        CanvasPicture.Height = Math.Max(1, Math.Round(_pixelHeight * zoom) / dpi.DpiScaleY);
        ZoomLabel.Text = $"{zoom:P0}";
        UpdateCropGuide();
        RefreshAnnotationOverlay();
    }

    private void SetZoom(double? zoom)
    {
        _zoom = zoom is double value ? Math.Clamp(value, 0.01, 8) : null;
        ArrangePicture();
        if (_zoom is null)
        {
            CanvasViewport.ScrollToHome();
        }
    }

    private void ZoomBy(double factor) => SetZoom((_zoom ?? FitZoom()) * factor);
    private void OnZoomIn(object sender, RoutedEventArgs e) => ZoomBy(1.25);
    private void OnZoomOut(object sender, RoutedEventArgs e) => ZoomBy(0.8);
    private void OnFit(object sender, RoutedEventArgs e) => SetZoom(null);
    private void OnActualSize(object sender, RoutedEventArgs e) => SetZoom(1);

    private void OnViewportChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_zoom is null && (e.ViewportWidthChange != 0 || e.ViewportHeightChange != 0)) ArrangePicture();
    }

    private void OnCanvasMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        if (_cropDrag is not null || HasAnnotationGesture) { e.Handled = true; return; }
        ZoomBy(e.Delta > 0 ? 1.25 : 0.8);
        e.Handled = true;
    }

    internal void ShowExport() => OpenExport(saveCopy: false);

    private TextBlock Label(string text, string style = "Orbit.Text.Caption") =>
        new() { Text = text, Style = (Style)FindResource(style) };
}
