using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Common;
using DocuFlow.UI.Wheel;
using DocuFlow.Windows.Interop;

namespace DocuFlow.UI.Launchers;

public sealed class DockRadialWindow : Window
{
    private readonly DockWheelView _wheel = new();
    private readonly IReadOnlyList<DockPin> _pins = [];
    private DockPin? _group;
    private bool _closed;

    public DockRadialWindow(IReadOnlyList<DockPin> pins, WheelSize size, Action<DockPin> launch)
        : this(size, "Dock")
    {
        _pins = pins;
        _wheel.ItemClicked += pin =>
        {
            if (pin.Items is { Length: > 0 } children && pin.Kind == DockPinKind.Group)
            {
                _group = pin;
                _wheel.SetPins(children, pin.Name, "Back to Dock");
                return;
            }
            Dismiss();
            launch(pin);
        };
        _wheel.SetPins(pins, "Dock", "Point and click");
    }

    public DockRadialWindow(IReadOnlyList<WorkspaceScene> scenes, WheelSize size, Action<Guid> run)
        : this(size, "Scenes")
    {
        _wheel.ItemClicked += pin => { Dismiss(); run(pin.Id); };
        _wheel.SetScenes(scenes);
    }

    private DockRadialWindow(WheelSize size, string title)
    {
        Title = $"DocuFlow {title}";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        _wheel.Width = _wheel.Height = WheelGeometry.Extent * WheelGeometry.SizeFactor(size);
        Content = _wheel;
        _wheel.CentreClicked += BackOrClose;
        Closed += (_, _) => _closed = true;
        Deactivated += (_, _) => Dismiss();
    }

    public void ShowAt(Win32.POINT anchor)
    {
        PointerPopup.Show(this, anchor, _wheel.Bloom);
        _wheel.Focus();
    }

    public void Dismiss()
    {
        if (_closed) return;
        _closed = true;
        Close();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key is not (Key.Escape or Key.Back)) return;
        e.Handled = true;
        BackOrClose();
    }

    private void BackOrClose()
    {
        if (_group is null) { Dismiss(); return; }
        var id = _group.Id;
        _group = null;
        _wheel.SetPins(_pins, "Dock", "Point and click", id);
    }
}
