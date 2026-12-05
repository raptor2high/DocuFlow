using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Common;
using DocuFlow.UI.Wheel;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;
using Windows.Devices.Radios;

namespace DocuFlow.UI.QuickToggles;

public partial class QuickTogglesWheel : Window
{
    private enum ActionKind { Wifi, Bluetooth, Theme, Microphone, Awake, Icons }
    private sealed record Segment(Button Button, TextBlock Icon);
    private sealed record ActionHint(string State, string Hint);

    private readonly StayAwake _awake;
    private readonly TriggerKey _triggerKey;
    private readonly string? _shortcut;
    private readonly Segment[] _segments;
    private readonly QuickRadios _radios = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(1) };
    private (RadioAvailability Wifi, RadioAvailability Bluetooth) _radioState = (RadioAvailability.Unknown, RadioAvailability.Unknown);
    private bool? _microphoneMuted, _desktopIcons, _windowsDark;
    private ActionKind? _feedbackFor;
    private string? _feedback;
    private bool _closing, _closed, _reading, _working, _keyboardNavigation, _wasDeactivated;
    private bool _triggerTapped;
    private int _revision;

    public QuickTogglesWheel(StayAwake awake, WheelSize size, string? shortcut, TriggerKey triggerKey)
    {
        _awake = awake;
        _triggerKey = triggerKey;
        _shortcut = shortcut;
        InitializeComponent();
        Face.Width = Face.Height = WheelGeometry.Extent;
        Disc.Width = Disc.Height = Rim.Width = Rim.Height = Backdrop.Width = Backdrop.Height = WheelGeometry.Disc;
        Backdrop.Clip = new EllipseGeometry(new Point(WheelGeometry.DiscR, WheelGeometry.DiscR),
            WheelGeometry.DiscR, WheelGeometry.DiscR);
        Scale.Width = Scale.Height = WheelGeometry.Extent * WheelGeometry.SizeFactor(size);
        _windowsDark = SystemTheme.WindowsDarkMode;
        _segments =
        [
            MakeSegment(ActionKind.Wifi, "Wi-Fi", "\uE701"),
            MakeSegment(ActionKind.Bluetooth, "Bluetooth", "\uE702"),
            MakeSegment(ActionKind.Theme, "Dark\nmode", "\uE708"),
            MakeSegment(ActionKind.Microphone, "Microphone", "\uE720"),
            MakeSegment(ActionKind.Awake, "Stay\nawake", "\uE706"),
            MakeSegment(ActionKind.Icons, "Desktop\nicons", "\uE7F4"),
        ];
        ApplyMaterial();
        Render();
        ThemeManager.Current.Changed += ApplyMaterial;
        Face.MouseMove += (_, _) => { _keyboardNavigation = false; UpdateHub(); };
        Face.MouseLeave += (_, _) => UpdateHub();
        _poll.Tick += async (_, _) => await RefreshAsync();
        Loaded += async (_, _) => { if (!_closed) { _poll.Start(); await RefreshAsync(); } };
        Deactivated += (_, _) => { if (!_working) Dismiss(); };
        Closed += (_, _) =>
        {
            _closed = true;
            ThemeManager.Current.Changed -= ApplyMaterial;
            _poll.Stop();
            _lifetime.Cancel();
            _lifetime.Dispose();
        };
    }

    public void ShowAt(Win32.POINT anchor)
    {
        PointerPopup.Show(this, anchor, () =>
        {
            if (ThemeManager.Current.GlassEnabled)
            {
                var topLeft = Backdrop.PointToScreen(new Point());
                var bottomRight = Backdrop.PointToScreen(new Point(Backdrop.ActualWidth, Backdrop.ActualHeight));
                Glass.Source = ScreenInfo.Capture(new Win32.RECT((int)topLeft.X, (int)topLeft.Y, (int)bottomRight.X, (int)bottomRight.Y));
            }
            WheelOpeningAnimation.Play(Face, OpeningScale);
        });
        Focus();
    }

    private void ApplyMaterial()
    {
        bool highContrast = ThemeManager.Current.HighContrast;
        Disc.Fill = highContrast ? SystemColors.WindowBrush : new SolidColorBrush(ThemeManager.Token("WheelBase"));
        Hub.Background = highContrast ? SystemColors.WindowBrush : new SolidColorBrush(ThemeManager.Token("WheelHub"));
        var fill = highContrast ? SystemColors.ControlBrush :
            new SolidColorBrush(ThemeManager.Token("WheelSegment")) { Opacity = ThemeManager.Current.GlassEnabled ? 0.88 : 1 };
        foreach (var segment in _segments) segment.Button.Background = fill;
        if (!ThemeManager.Current.GlassEnabled) Glass.Source = null;
    }

    private Segment MakeSegment(ActionKind action, string label, string glyph)
    {
        const int count = 6;
        double middle = WheelGeometry.MidAngle((int)action, count);
        double half = WheelGeometry.Step(count) / 2;
        double radians = middle * Math.PI / 180;
        var button = new Button
        {
            Width = WheelGeometry.Extent, Height = WheelGeometry.Extent, TabIndex = (int)action,
            Style = (Style)FindResource("QuickSegment"),
            Tag = RadialWheel.Sector(middle - half, middle + half, WheelGeometry.Gap),
        };
        var icon = new TextBlock { Text = glyph, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "Orbit.Font.Icons");
        icon.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.OnAccent");
        var badge = new Border
        {
            Width = 24, Height = 24, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
            HorizontalAlignment = HorizontalAlignment.Center, Child = icon,
        };
        badge.SetResourceReference(Border.BackgroundProperty, "Orbit.Accent");
        badge.SetResourceReference(Border.BorderBrushProperty, "Orbit.Accent");
        var text = new TextBlock
        {
            Text = label, FontSize = 11, FontWeight = FontWeights.SemiBold,
            TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 3, 0, 0),
        };
        text.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(Control.Foreground)) { Source = button });
        var stack = new StackPanel { Width = 76, Children = { badge, text } };
        stack.Measure(new Size(stack.Width, double.PositiveInfinity));
        var content = new Canvas();
        const double centre = WheelGeometry.Extent / 2;
        Canvas.SetLeft(stack, centre + WheelGeometry.LabelR * Math.Cos(radians) - stack.Width / 2);
        Canvas.SetTop(stack, centre + WheelGeometry.LabelR * Math.Sin(radians) - stack.DesiredSize.Height / 2);
        content.Children.Add(stack);
        button.Content = content;
        AutomationProperties.SetName(button, label.Replace('\n', ' '));
        button.MouseEnter += (_, _) => UpdateHub();
        button.MouseLeave += (_, _) => UpdateHub();
        button.GotKeyboardFocus += (_, _) => UpdateHub();
        button.LostKeyboardFocus += (_, _) => UpdateHub();
        button.Click += async (_, _) => await ActivateAsync(action);
        Segments.Children.Add(button);
        return new(button, icon);
    }

    public void Dismiss()
    {
        if (!_closed && !_closing) Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _closing = true;
        base.OnClosing(e);
        _closing = !e.Cancel;
    }

    private void OnClose(object sender, RoutedEventArgs e) => Dismiss();

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        _triggerTapped = false;
        _keyboardNavigation = false;
        if (e.ChangedButton == MouseButton.Right)
        {
            e.Handled = true;
            Dismiss();
        }
        else UpdateHub();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); return; }
        if (IsTriggerKey(e.Key))
        {
            if (!e.IsRepeat)
                _triggerTapped = Keyboard.Modifiers == (_triggerKey == TriggerKey.Ctrl ? ModifierKeys.Control : ModifierKeys.Shift);
            return;
        }
        _triggerTapped = false;
        int step = e.Key switch { Key.Right or Key.Down => 1, Key.Left or Key.Up => -1, _ => 0 };
        if (step == 0 && e.Key != Key.Tab) return;
        _keyboardNavigation = true;
        if (step != 0)
        {
            int selected = Array.FindIndex(_segments, segment => segment.Button.IsKeyboardFocused);
            int next = selected < 0 ? (step > 0 ? 0 : _segments.Length - 1) : (selected + step + _segments.Length) % _segments.Length;
            _segments[next].Button.Focus();
            e.Handled = true;
        }
        UpdateHub();
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        base.OnPreviewKeyUp(e);
        if (!_triggerTapped || !IsTriggerKey(e.Key)) return;
        _triggerTapped = false;
        e.Handled = true;
        Dismiss();
    }

    private bool IsTriggerKey(Key key) => _triggerKey == TriggerKey.Ctrl
        ? key is Key.LeftCtrl or Key.RightCtrl
        : key is Key.LeftShift or Key.RightShift;

    private async Task RefreshAsync()
    {
        if (_closed || _reading || _working) return;
        _reading = true;
        int revision = _revision;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            var devices = await Task.Run(() => (OutputVolume.ReadMicrophoneMute(), SystemTheme.WindowsDarkMode), timeout.Token);
            if (_closed || revision != _revision) return;
            (_microphoneMuted, _windowsDark) = devices;
            _desktopIcons = ExplorerSelection.DesktopIconsVisible();
            Render();
            var radios = await _radios.ReadAsync(timeout.Token);
            if (!_closed && revision == _revision) { _radioState = radios; Render(); }
        }
        catch (OperationCanceledException) { }
        finally { _reading = false; }
    }

    private void Render()
    {
        for (int i = 0; i < _segments.Length; i++)
        {
            var state = Describe((ActionKind)i);
            var segment = _segments[i];
            AutomationProperties.SetItemStatus(segment.Button, state.State);
            AutomationProperties.SetHelpText(segment.Button, state.Hint);
        }
        _segments[(int)ActionKind.Microphone].Icon.Text = _microphoneMuted == true ? "\uEC54" : "\uE720";
        UpdateHub();
    }

    private void UpdateHub()
    {
        int selected = Array.FindIndex(_segments, segment =>
            _keyboardNavigation ? segment.Button.IsKeyboardFocused : segment.Button.IsMouseOver);
        string trigger = _triggerKey == TriggerKey.Ctrl ? "Ctrl" : "Shift";
        var state = selected >= 0 ? Describe((ActionKind)selected) : new ActionHint("Toggles", Hub.IsMouseOver
            ? "Click to close" : _shortcut is not null ? $"{trigger} or the shortcut again" : $"{trigger} or Esc to close");
        var hint = selected >= 0 && _feedbackFor == (ActionKind)selected && _feedback is { } feedback
            ? new ActionHint(state.State, feedback) : state;
        if (Heading.Text != hint.State || Hint.Text != hint.Hint)
        {
            Heading.Text = hint.State;
            Hint.Text = hint.Hint;
            Hub.ToolTip = selected < 0 && _shortcut is { } shortcut ? $"Click to close. You can also press {shortcut}." : $"{hint.State}\n{hint.Hint}";
            UIElementAutomationPeer.CreatePeerForElement(Heading)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    private ActionHint Describe(ActionKind action) => action switch
    {
        ActionKind.Wifi => DescribeRadio("Wi-Fi", _radioState.Wifi),
        ActionKind.Bluetooth => DescribeRadio("Bluetooth", _radioState.Bluetooth),
        ActionKind.Theme => _windowsDark switch
        {
            true => new("Dark mode", "Click for light mode"),
            false => new("Light mode", "Click for dark mode"),
            null => new("Windows theme", "Open Windows Colors"),
        },
        ActionKind.Microphone => _microphoneMuted switch
        {
            true => new("Microphone muted", "Click to unmute"),
            false => new("Microphone on", "Click to mute"),
            null => new("Microphone", "Open Sound settings"),
        },
        ActionKind.Awake => _awake.IsEnabled ? new("Staying awake", "Click to let the PC sleep") :
            new("Stay awake", "Keep the screen on"),
        ActionKind.Icons => _desktopIcons switch
        {
            true => new("Desktop icons", "Click to hide them"),
            false => new("Icons hidden", "Click to show them"),
            null => new("Desktop icons", "Windows desktop unavailable"),
        },
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };

    private static ActionHint DescribeRadio(string name, RadioAvailability state) => state switch
    {
        RadioAvailability.On => new($"{name} is on", "Click to turn it off"),
        RadioAvailability.Off => new($"{name} is off", "Click to turn it on"),
        RadioAvailability.Mixed => new($"{name} partly on", "Click to turn it off"),
        _ => new($"{name} unavailable", "Open Windows settings"),
    };

    private async Task ActivateAsync(ActionKind action)
    {
        if (_working || _closed) return;
        _working = true;
        _revision++;
        _feedbackFor = action;
        _feedback = "Applying…";
        UpdateHub();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            _feedback = action switch
            {
                ActionKind.Wifi => await ChangeRadioAsync(RadioKind.WiFi, _radioState.Wifi, timeout.Token),
                ActionKind.Bluetooth => await ChangeRadioAsync(RadioKind.Bluetooth, _radioState.Bluetooth, timeout.Token),
                ActionKind.Theme => await ChangeThemeAsync(timeout.Token),
                ActionKind.Microphone => await ChangeMicrophoneAsync(timeout.Token),
                ActionKind.Awake => _awake.TrySet(!_awake.IsEnabled) ? null : "Windows declined the change",
                ActionKind.Icons => ChangeIcons(),
                _ => null,
            };
        }
        catch (OperationCanceledException) { _feedback = "Windows didn’t confirm the change"; }
        finally { _working = false; }

        if (_closed) return;
        Render();
        if (!IsActive && _wasDeactivated) Dismiss();
        else await RefreshAsync();
    }

    protected override void OnDeactivated(EventArgs e) { _wasDeactivated = true; base.OnDeactivated(e); }
    protected override void OnActivated(EventArgs e) { _wasDeactivated = false; base.OnActivated(e); }

    private async Task<string?> ChangeRadioAsync(RadioKind kind, RadioAvailability state, CancellationToken token)
    {
        string settings = kind == RadioKind.Bluetooth ? "ms-settings:bluetooth" :
            state == RadioAvailability.Missing ? "ms-settings:network-status" : "ms-settings:network-wifi";
        if (state is not (RadioAvailability.On or RadioAvailability.Off or RadioAvailability.Mixed)) return OpenSettings(settings);
        var result = await _radios.SetAsync(kind, state == RadioAvailability.Off, token);
        _radioState = await _radios.ReadAsync(token);
        return result switch
        {
            RadioChange.Applied => null,
            RadioChange.Denied or RadioChange.NoRadio => OpenSettings(settings),
            _ => "Windows didn’t confirm the change",
        };
    }

    private async Task<string?> ChangeThemeAsync(CancellationToken token)
    {
        bool? dark = SystemTheme.WindowsDarkMode;
        if (dark is null) return OpenSettings("ms-settings:colors");
        bool result = await Task.Run(() => SystemTheme.TrySetWindowsDarkMode(!dark.Value), token);
        _windowsDark = SystemTheme.WindowsDarkMode;
        return result ? null : OpenSettings("ms-settings:colors");
    }

    private async Task<string?> ChangeMicrophoneAsync(CancellationToken token)
    {
        bool? muted = OutputVolume.ReadMicrophoneMute();
        if (muted is null) return OpenSettings("ms-settings:sound");
        _microphoneMuted = await Task.Run(() => OutputVolume.SetMicrophoneMute(!muted.Value), token);
        return _microphoneMuted == !muted.Value ? null : "Windows couldn’t change the microphone";
    }

    private string? ChangeIcons()
    {
        bool? current = ExplorerSelection.DesktopIconsVisible();
        if (current is null) return "Windows desktop unavailable";
        bool? changed = ExplorerSelection.DesktopIconsVisible(!current.Value);
        _desktopIcons = changed ?? current;
        return changed == !current.Value ? null : "Windows couldn’t change the icons";
    }

    private string? OpenSettings(string uri)
    {
        if (_closed) return null;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
            Dismiss();
            return null;
        }
        catch (Win32Exception) { return "Couldn’t open Windows settings"; }
    }
}
