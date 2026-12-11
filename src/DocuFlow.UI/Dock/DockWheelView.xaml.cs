using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Settings;
using DocuFlow.UI.Wheel;

namespace DocuFlow.UI.Launchers;

public partial class DockWheelView : UserControl
{
    private const string PinDragFormat = "DocuFlow.Dock.Pin";
    private IReadOnlyList<DockPin> _pins = [];
    private Guid? _selected, _dragging;
    private Button[] _buttons = [];
    private int _page;
    private string _title = "Dock", _hint = "Point and click";
    private Dictionary<Guid, WorkspaceScene>? _scenes;
    public event Action<DockPin>? ItemClicked;
    public event Action<Guid, Guid>? MoveRequested;
    public event Action? CentreClicked;

    public DockWheelView()
    {
        InitializeComponent();
        Face.Width = Face.Height = WheelGeometry.Extent;
        Rim.Width = Rim.Height = WheelGeometry.Disc;
    }

    public void SetPins(IReadOnlyList<DockPin> pins, string title, string hint, Guid? selected = null)
    {
        _scenes = null;
        SetItems(pins, title, hint, selected);
    }

    public void SetScenes(IReadOnlyList<WorkspaceScene> scenes, Guid? selected = null)
    {
        _scenes = scenes.ToDictionary(scene => scene.Id);
        SetItems(scenes.Select(scene => new DockPin(scene.Id, DockPinKind.App, scene.Name, "")).ToArray(),
            "Scenes", MoveRequested is null ? "Click to close" : "Drag to reorder", selected);
    }

    private void SetItems(IReadOnlyList<DockPin> pins, string title, string hint, Guid? selected)
    {
        _page = 0;
        _pins = pins;
        _selected = selected;
        _title = title;
        _hint = hint;
        HubCategory.Text = _scenes is null ? "DOCK" : "SCENES";
        AutomationProperties.SetName(Hub, _scenes is null ? "Dock centre" : "Scenes centre");
        if (selected is { } id)
        {
            int index = pins.ToList().FindIndex(pin => pin.Id == id);
            if (index >= 0) _page = index / DockPin.WheelCapacity;
        }
        Draw();
    }

    public void Highlight(Guid selected)
    {
        _selected = selected;
        for (int i = 0; i < _buttons.Length; i++)
            _buttons[i].SetResourceReference(Control.BackgroundProperty,
                _pins[_page * DockPin.WheelCapacity + i].Id == selected ? "Orbit.AccentSubtle" : "Orbit.CardFillHover");
        SetHub(_pins.FirstOrDefault(pin => pin.Id == selected));
    }

    public void Bloom()
    {
        var scale = new ScaleTransform(1, 1, WheelGeometry.Extent / 2, WheelGeometry.Extent / 2);
        Face.RenderTransform = scale;
        WheelOpeningAnimation.Play(Face, scale);
    }

    private void Draw()
    {
        Slices.Children.Clear();
        var page = _pins.Skip(_page * DockPin.WheelCapacity).Take(DockPin.WheelCapacity).ToArray();
        _buttons = page.Select((pin, index) => CreateSlice(pin, index, page.Length)).ToArray();
        foreach (var button in _buttons) Slices.Children.Add(button);
        SetHub(page.FirstOrDefault(pin => pin.Id == _selected));
    }

    private Button CreateSlice(DockPin pin, int index, int count)
    {
        double angle = WheelGeometry.MidAngle(index, count), half = WheelGeometry.Step(count) / 2;
        var button = new Button
        {
            Style = (Style)FindResource("DockSlice"), TabIndex = index,
            Tag = RadialWheel.Sector(angle - half, angle + half, WheelGeometry.Gap),
            Width = WheelGeometry.Extent, Height = WheelGeometry.Extent, ToolTip = pin.Name,
        };
        button.SetResourceReference(Control.BackgroundProperty, pin.Id == _selected ? "Orbit.AccentSubtle" : "Orbit.CardFillHover");
        AutomationProperties.SetName(button, pin.Name);
        WorkspaceScene? scene = _scenes?.GetValueOrDefault(pin.Id);
        double labelWidth = scene is not null && count <= 4 ? 105 : count >= 7 ? 54 : 72;
        var stack = new StackPanel { Width = labelWidth };
        if (scene is null)
            stack.Children.Add(PinIcon(pin, count >= 7 ? 20 : 25));
        else
        {
            var glyph = SceneIcon(scene.Purpose, count >= 7 ? 16 : 21);
            glyph.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Button.Foreground)) { Source = button });
            stack.Children.Add(glyph);
        }
        var label = new TextBlock
        {
            Text = pin.Name, FontSize = 10, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 0),
        };
        label.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Button.Foreground)) { Source = button });
        stack.Children.Add(label);
        if (scene is { Items.Length: > 0 })
        {
            var icons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
            foreach (var item in scene.Items.Take(3))
            {
                var icon = PinIcon(item, 13);
                icon.Margin = new Thickness(1, 0, 1, 0);
                if (icon is TextBlock text)
                    text.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Button.Foreground)) { Source = button });
                icons.Children.Add(icon);
            }
            stack.Children.Add(icons);
        }
        double rad = Math.PI * angle / 180;
        Canvas.SetLeft(stack, WheelGeometry.Extent / 2 + WheelGeometry.LabelR * Math.Cos(rad) - stack.Width / 2);
        Canvas.SetTop(stack, WheelGeometry.Extent / 2 + WheelGeometry.LabelR * Math.Sin(rad) - (scene is { Items.Length: > 0 } ? 25 : 21));
        button.Content = new Canvas { Children = { stack } };
        button.MouseEnter += (_, _) => SetHub(pin);
        button.MouseLeave += (_, _) => SetHub(_pins.FirstOrDefault(item => item.Id == _selected));
        button.GotKeyboardFocus += (_, _) => SetHub(pin);
        button.Click += (_, _) => ItemClicked?.Invoke(pin);
        if (MoveRequested is not null) AttachDrag(button, pin.Id);
        return button;
    }

    internal static TextBlock SceneIcon(ScenePurpose purpose, int size) => new()
    {
        Text = purpose switch
        {
            ScenePurpose.Gaming => "\uE7FC", ScenePurpose.Work => "\uE821", ScenePurpose.Study => "\uE7BE",
            ScenePurpose.Chill => "\uE708", _ => "\uE734",
        },
        Style = (Style)Application.Current.FindResource("Orbit.Glyph"), FontSize = size,
        HorizontalAlignment = HorizontalAlignment.Center,
    };

    internal static FrameworkElement PinIcon(DockPin pin, int size)
    {
        if (pin.Kind == DockPinKind.App && AppCatalog.IconOf(pin.Target) is { } icon)
            return new Image { Source = icon, Width = size, Height = size };
        return new TextBlock
        {
            Text = pin.Kind == DockPinKind.Group ? "\uE8B7" : DockWindow.DockGlyph(pin.Kind),
            FontSize = size - 3, Style = (Style)Application.Current.FindResource("Orbit.Glyph"), Height = size,
        };
    }

    private void AttachDrag(Button button, Guid id)
    {
        Point start = new();
        button.AllowDrop = true;
        button.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(this);
        button.PreviewMouseMove += (_, e) =>
        {
            if (!button.IsPressed || _dragging is not null || e.LeftButton != MouseButtonState.Pressed) return;
            Vector travel = e.GetPosition(this) - start;
            if (Math.Abs(travel.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(travel.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _dragging = id;
            try { DragDrop.DoDragDrop(button, new DataObject(PinDragFormat, id.ToString()), DragDropEffects.Move); }
            finally { _dragging = null; }
        };
        button.DragOver += (_, e) =>
        {
            e.Effects = _dragging is { } from && from != id && e.Data.GetDataPresent(PinDragFormat) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        };
        button.Drop += (_, e) =>
        {
            if (_dragging is not { } from || from == id || !e.Data.GetDataPresent(PinDragFormat)) return;
            Dispatcher.BeginInvoke(() => MoveRequested?.Invoke(from, id));
            e.Handled = true;
        };
    }

    private void SetHub(DockPin? pin)
    {
        HubTitle.Text = pin?.Name ?? _title;
        HubHint.Text = pin is not null ? (MoveRequested is null ? (pin.Kind == DockPinKind.Group ? "Open group" : "Click to open") : "Click to edit")
            : PageCount > 1 ? $"Page {_page + 1} of {PageCount} · next" : _hint;
        if (pin is not null && _scenes?.GetValueOrDefault(pin.Id) is { } scene)
            HubHint.Text = MoveRequested is not null ? (_pins.Count > 1 ? "Drag to reorder" : "Click to select")
                : scene.CloseApps.Length > 0 ? $"Closes {scene.CloseApps[0].Name}" + (scene.CloseApps.Length > 1 ? "…" : "") : "Click to run";
        Hub.Focusable = PageCount > 1 || CentreClicked is not null;
        Hub.IsHitTestVisible = Hub.Focusable;
    }

    private int PageCount => (_pins.Count + DockPin.WheelCapacity - 1) / DockPin.WheelCapacity;

    private void OnHubClick(object sender, RoutedEventArgs e)
    {
        if (PageCount > 1) { _page = (_page + 1) % PageCount; Draw(); }
        else CentreClicked?.Invoke();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (_buttons.Length == 0) return;
        int current = Array.IndexOf(_buttons, Keyboard.FocusedElement);
        if (e.Key == Key.Enter && current >= 0)
        {
            e.Handled = true;
            if (!e.IsRepeat) _buttons[current].RaiseEvent(new RoutedEventArgs(Button.ClickEvent, _buttons[current]));
            return;
        }
        int offset = e.Key switch { Key.Left or Key.Up => -1, Key.Right or Key.Down => 1, _ => 0 };
        if (offset == 0 && e.Key is not (Key.Home or Key.End)) return;
        int next = e.Key == Key.Home ? 0 : e.Key == Key.End ? _buttons.Length - 1 :
            current < 0 ? (offset < 0 ? _buttons.Length - 1 : 0) : (current + offset + _buttons.Length) % _buttons.Length;
        _buttons[next].Focus();
        e.Handled = true;
    }
}
