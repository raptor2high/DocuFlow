using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Common;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;
using Windows.Devices.Radios;

namespace DocuFlow.UI.QuickToggles;

public partial class QuickTogglesWheel : Window
{
    private readonly Func<AppTheme> _getTheme;
    private readonly Action<AppTheme> _setTheme;
    private readonly QuickRadios _radios = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _closing, _closed, _working, _reading, _wasDeactivated;
    private int _revision;
    private RadioAvailability _wifi, _bluetooth;
    private RadioKind? _confirmOff;
    private bool? _micMuted;
    private string? _settingsUri;

    public QuickTogglesWheel(Func<AppTheme> getTheme, Action<AppTheme> setTheme)
    {
        _getTheme = getTheme;
        _setTheme = setTheme;
        InitializeComponent();
        RenderTheme();
        _poll.Tick += async (_, _) => await RefreshAsync();
        Loaded += async (_, _) => { if (!_closed) { _poll.Start(); await RefreshAsync(); } };
        Deactivated += (_, _) => { if (!_working) Dismiss(); };
        Closed += (_, _) =>
        {
            _closed = true;
            _poll.Stop();
            _lifetime.Cancel();
            _lifetime.Dispose();
        };
    }

    public void ShowAt(Win32.POINT anchor)
    {
        PointerPopup.Show(this, anchor);
        CloseButton.Focus();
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

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (_confirmOff.HasValue) CancelConfirmation();
        else Dismiss();
    }

    private async Task RefreshAsync()
    {
        if (_closed || _reading || _working) return;
        _reading = true;
        int revision = _revision;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            var mic = await Task.Run(OutputVolume.ReadMicrophoneMute, timeout.Token);
            if (_closed || revision != _revision) return;
            _micMuted = mic;
            RenderMicrophone();
            RenderTheme();
            try
            {
                var radios = await _radios.ReadAsync(timeout.Token);
                if (!_closed && revision == _revision) RenderRadios(radios.Wifi, radios.Bluetooth);
            }
            catch (OperationCanceledException) when (!_closed && revision == _revision)
            {
                RenderRadios(RadioAvailability.Unknown, RadioAvailability.Unknown);
            }
        }
        catch (OperationCanceledException) { }
        finally { _reading = false; }
    }

    private void RenderRadios(RadioAvailability wifi, RadioAvailability bluetooth)
    {
        _wifi = wifi;
        _bluetooth = bluetooth;
        RenderRadio(WifiButton, WifiState, "Wi-Fi", wifi);
        RenderRadio(BluetoothButton, BluetoothState, "Bluetooth", bluetooth);
        if (_confirmOff is { } kind && !IsOn(State(kind))) CancelConfirmation();
    }

    private static void RenderRadio(Button button, TextBlock label, string name, RadioAvailability state)
    {
        string status = state switch
        {
            RadioAvailability.On => "On", RadioAvailability.Off => "Off", RadioAvailability.Mixed => "Partly on",
            RadioAvailability.Disabled => "Disabled", RadioAvailability.Missing => "No adapter", _ => "Unavailable",
        };
        string tip = IsOn(state) ? $"Turn {name} off" : state == RadioAvailability.Off ? $"Turn {name} on" : $"Open Windows {name} settings";
        RenderTile(button, label, status, tip, IsOn(state));
    }

    private void RenderMicrophone()
    {
        string state = _micMuted switch { true => "Muted", false => "Unmuted", null => "No input" };
        string tip = _micMuted switch { true => "Unmute the default microphone", false => "Mute the default microphone", null => "Open Windows sound settings" };
        RenderTile(MicrophoneButton, MicState, state, tip, _micMuted == true);
        MicIcon.Text = _micMuted == true ? "\uEC54" : "\uE720";
    }

    private void RenderTheme()
    {
        AppTheme theme = _getTheme();
        bool dark = IsDark(theme);
        string state = theme == AppTheme.System ? (dark ? "System · Dark" : "System · Light") : (dark ? "On" : "Off");
        RenderTile(ThemeButton, ThemeState, state, dark ? "Use the light theme in DocuFlow" : "Use the dark theme in DocuFlow", dark);
        FollowButton.IsEnabled = theme != AppTheme.System;
    }

    private static bool IsDark(AppTheme theme) => theme == AppTheme.Dark || (theme == AppTheme.System && SystemTheme.IsDark);

    private static void RenderTile(Button button, TextBlock label, string state, string tip, bool active)
    {
        button.IsEnabled = true;
        label.Text = state;
        button.ToolTip = tip;
        AutomationProperties.SetItemStatus(button, state);
        AutomationProperties.SetHelpText(button, tip);
        button.SetResourceReference(Control.BackgroundProperty, active ? "Orbit.AccentSubtle" : "Orbit.Surface");
        button.SetResourceReference(Control.BorderBrushProperty, active ? "Orbit.Accent" : "Orbit.Stroke");
    }

    private RadioAvailability State(RadioKind kind) => kind == RadioKind.WiFi ? _wifi : _bluetooth;
    private static bool IsOn(RadioAvailability state) => state is RadioAvailability.On or RadioAvailability.Mixed;
    private static string NameOf(RadioKind kind) => kind == RadioKind.WiFi ? "Wi-Fi" : "Bluetooth";
    private static string SettingsFor(RadioKind kind) => kind == RadioKind.WiFi ? "ms-settings:network-wifi" : "ms-settings:bluetooth";

    private Task SelectRadioAsync(RadioKind kind)
    {
        if (_working || _closed) return Task.CompletedTask;
        CancelConfirmation();
        var state = State(kind);
        if (IsOn(state))
        {
            _confirmOff = kind;
            ConfirmButton.Content = $"Turn off {NameOf(kind)}";
            Confirmation.Visibility = Visibility.Visible;
            ShowStatus(kind == RadioKind.WiFi ? "Turning off Wi-Fi can interrupt your connection." : "Turning off Bluetooth can disconnect paired devices.");
            CancelButton.Focus();
            return Task.CompletedTask;
        }
        if (state == RadioAvailability.Off) return ChangeRadioAsync(kind, true);
        OpenSettings(kind == RadioKind.WiFi && state == RadioAvailability.Missing ? "ms-settings:network-status" : SettingsFor(kind));
        return Task.CompletedTask;
    }

    private Task ChangeRadioAsync(RadioKind kind, bool on) => ChangeAsync(async token =>
    {
        var result = await _radios.SetAsync(kind, on, token);
        if (_closed || result == RadioChange.Applied) return;
        ShowStatus(result switch
        {
            RadioChange.NoRadio => $"Windows couldn’t find an available {NameOf(kind)} adapter.",
            RadioChange.Denied => $"Windows restricted the {NameOf(kind)} change.",
            _ => $"Windows hasn’t confirmed the {NameOf(kind)} change.",
        }, SettingsFor(kind));
    }, $"Changing {NameOf(kind)}…", SettingsFor(kind));

    private async Task ChangeAsync(Func<CancellationToken, Task> change, string working, string settingsUri)
    {
        if (_working || _closed) return;
        CancelConfirmation();
        _working = true;
        _revision++;
        ShowStatus(working);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            await change(timeout.Token);
            if (!_closed && Status.Text == working) ShowStatus("");
        }
        catch (OperationCanceledException)
        {
            if (!_closed) ShowStatus("Windows hasn’t confirmed the change.", settingsUri);
        }
        finally { _working = false; }
        if (!_closed && !IsActive && _wasDeactivated) Dismiss();
        await RefreshAsync();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        _wasDeactivated = true;
        base.OnDeactivated(e);
    }

    protected override void OnActivated(EventArgs e)
    {
        _wasDeactivated = false;
        base.OnActivated(e);
    }

    private void ShowStatus(string message, string? settingsUri = null)
    {
        Status.Text = message;
        _settingsUri = settingsUri;
        SettingsButton.Visibility = settingsUri is null ? Visibility.Hidden : Visibility.Visible;
        UIElementAutomationPeer.CreatePeerForElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void CancelConfirmation()
    {
        if (_confirmOff is not { } kind) return;
        _confirmOff = null;
        Confirmation.Visibility = Visibility.Hidden;
        ShowStatus("");
        (kind == RadioKind.WiFi ? WifiButton : BluetoothButton).Focus();
    }

    private void OpenSettings(string uri)
    {
        if (_working) return;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
            Dismiss();
        }
        catch (Win32Exception) { ShowStatus("Windows couldn’t open that Settings page."); }
    }

    private async void OnWifi(object sender, RoutedEventArgs e) => await SelectRadioAsync(RadioKind.WiFi);
    private async void OnBluetooth(object sender, RoutedEventArgs e) => await SelectRadioAsync(RadioKind.Bluetooth);
    private async void OnConfirm(object sender, RoutedEventArgs e) { if (_confirmOff is { } kind) await ChangeRadioAsync(kind, false); }
    private void OnCancel(object sender, RoutedEventArgs e) => CancelConfirmation();
    private void OnClose(object sender, RoutedEventArgs e) => Dismiss();
    private void OnSettings(object sender, RoutedEventArgs e) { if (_settingsUri is { } uri) OpenSettings(uri); }
    private void OnWindowsColors(object sender, RoutedEventArgs e) => OpenSettings("ms-settings:colors");
    private void OnTheme(object sender, RoutedEventArgs e) => ChangeTheme(IsDark(_getTheme()) ? AppTheme.Light : AppTheme.Dark);
    private void OnFollowWindows(object sender, RoutedEventArgs e) => ChangeTheme(AppTheme.System);

    private void ChangeTheme(AppTheme theme)
    {
        if (_working) return;
        CancelConfirmation();
        _setTheme(theme);
        RenderTheme();
        ShowStatus(theme == AppTheme.System ? "DocuFlow now follows the Windows theme." : $"DocuFlow is using the {theme.ToString().ToLowerInvariant()} theme.");
    }

    private async void OnMicrophone(object sender, RoutedEventArgs e)
    {
        if (_working || _closed) return;
        const string settingsUri = "ms-settings:sound";
        if (_micMuted is not { } before) { OpenSettings(settingsUri); return; }
        await ChangeAsync(async token =>
        {
            _micMuted = await Task.Run(() => OutputVolume.SetMicrophoneMute(!before), token);
            if (_closed) return;
            RenderMicrophone();
            if (_micMuted != !before) ShowStatus("Windows couldn’t change the default microphone mute.", settingsUri);
        }, before ? "Unmuting the default microphone…" : "Muting the default microphone…", settingsUri);
    }
}
