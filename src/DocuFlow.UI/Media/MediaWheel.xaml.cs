using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Common;
using DocuFlow.UI.Wheel;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;
using ContextMenu = System.Windows.Controls.ContextMenu;

namespace DocuFlow.UI.Media;

public partial class MediaWheel : Window
{
    private enum ControlAction { PlayPause, Next, Louder, Mute, Quieter, Previous }
    private sealed record Segment(Button Button, TextBlock Icon, TextBlock Label);
    private readonly Segment[] _segments;
    private readonly MediaPlayback _playback = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private readonly Queue<ControlAction> _volumeRequests = new();
    private ContextMenu? _more;
    private MediaTrack? _track;
    private VolumeState? _volume;
    private string _title = "Finding media…", _artist = "", _problem = "";
    private bool _closed, _closing, _refreshing, _transportBusy, _volumeBusy, _dismissing;
    private bool _showKeyboardHint;
    private int _trackRevision, _volumeRevision;

    public MediaWheel(WheelSize size = WheelSize.Standard)
    {
        InitializeComponent();
        const double extent = WheelGeometry.Extent;
        Face.Width = Face.Height = extent;
        Rim.Width = Rim.Height = Finish.Width = Finish.Height = Backdrop.Width = Backdrop.Height = WheelGeometry.Disc;
        Backdrop.Clip = new EllipseGeometry(new Point(WheelGeometry.DiscR, WheelGeometry.DiscR),
            WheelGeometry.DiscR, WheelGeometry.DiscR);
        Scale.Width = Scale.Height = extent * WheelGeometry.SizeFactor(size);
        _segments =
        [
            MakeSegment(ControlAction.PlayPause, "Play", "\uE768"),
            MakeSegment(ControlAction.Next, "Next", "\uE893"),
            MakeSegment(ControlAction.Louder, "Louder", "\uE767"),
            MakeSegment(ControlAction.Mute, "Mute", "\uE74F"),
            MakeSegment(ControlAction.Quieter, "Quieter", "\uE993"),
            MakeSegment(ControlAction.Previous, "Previous", "\uE892"),
        ];
        foreach (var segment in _segments) segment.Button.IsEnabled = false;
        ApplyMaterial();
        ThemeManager.Current.Changed += ApplyMaterial;
        Face.MouseMove += (_, _) =>
        {
            _showKeyboardHint = false;
            UpdateHub();
        };
        Face.MouseLeave += (_, _) => UpdateHub();
        _poll.Tick += async (_, _) => await RefreshAsync();
        Loaded += async (_, _) => { if (!_closed) { _poll.Start(); await RefreshAsync(); } };
        Deactivated += (_, _) => { if (_more?.IsOpen != true) Dismiss(); };
        Closed += (_, _) =>
        {
            _closed = true;
            ThemeManager.Current.Changed -= ApplyMaterial;
            if (_more is not null) _more.IsOpen = false;
            _poll.Stop();
            _volumeRequests.Clear();
            _lifetime.Cancel();
            _lifetime.Dispose();
        };
    }


    private void ApplyMaterial()
    {
        bool highContrast = ThemeManager.Current.HighContrast;
        Resources["MediaWheelBaseFill"] = highContrast ? SystemColors.WindowBrush : new SolidColorBrush(ThemeManager.Token("WheelBase"));
        Resources["MediaWheelHubFill"] = highContrast ? SystemColors.WindowBrush : new SolidColorBrush(ThemeManager.Token("WheelHub"));
        Resources["MediaWheelSegmentFill"] = highContrast ? SystemColors.ControlBrush :
            new SolidColorBrush(ThemeManager.Token("WheelSegment")) { Opacity = ThemeManager.Current.GlassEnabled ? 0.90 : 1 };
        Resources["MediaWheelRimBrush"] = highContrast ? SystemColors.WindowTextBrush :
            new LinearGradientBrush(ThemeManager.Token("WheelRimTop"), ThemeManager.Token("WheelRimBottom"), 105);
        if (!ThemeManager.Current.GlassEnabled) Glass.Source = null;
    }

    private Segment MakeSegment(ControlAction action, string text, string glyph)
    {
        const int count = 6;
        const double centre = WheelGeometry.Extent / 2;
        double middle = WheelGeometry.MidAngle((int)action, count);
        double half = WheelGeometry.Step(count) / 2;
        double radians = middle * Math.PI / 180;
        var button = new Button
        {
            Style = (Style)FindResource("MediaSegment"), Width = WheelGeometry.Extent, Height = WheelGeometry.Extent,
            Tag = RadialWheel.Sector(middle - half, middle + half, WheelGeometry.Gap),
            TabIndex = (int)action,
        };
        var icon = new TextBlock { Text = glyph, FontSize = 19, TextAlignment = TextAlignment.Center };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "Orbit.Font.Icons");
        var label = new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center };
        var stack = new StackPanel { Width = 72, Children = { icon, label } };
        var content = new Canvas();
        Canvas.SetLeft(stack, centre + WheelGeometry.LabelR * Math.Cos(radians) - stack.Width / 2);
        Canvas.SetTop(stack, centre + WheelGeometry.LabelR * Math.Sin(radians) - 18);
        content.Children.Add(stack);
        button.Content = content;
        AutomationProperties.SetName(button, text);
        button.GotKeyboardFocus += (_, _) => UpdateHub();
        button.LostKeyboardFocus += (_, _) => UpdateHub();
        button.Click += async (_, _) => await ActivateAsync(action);
        Segments.Children.Add(button);
        return new(button, icon, label);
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

    public void Dismiss()
    {
        if (!_closed && !_closing) Close();
    }

    private void EaseOut()
    {
        if (_closed || _closing || _dismissing) return;
        _dismissing = true;
        Face.IsHitTestVisible = false;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(ThemeManager.Current.AnimationsSuppressed ? 65 : 105));
        fade.Completed += (_, _) => Dismiss();
        Face.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _closing = true;
        base.OnClosing(e);
        _closing = !e.Cancel;
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        _showKeyboardHint = false;
        UpdateHub();
        if (e.ChangedButton == MouseButton.Right ||
            (e.ChangedButton == MouseButton.Left && !IsButton(e.OriginalSource as DependencyObject)
             && (e.GetPosition(Face) - new Point(WheelGeometry.Extent / 2, WheelGeometry.Extent / 2)).Length < WheelGeometry.InnerR))
        {
            e.Handled = true;
            EaseOut();
        }
    }

    private static bool IsButton(DependencyObject? element)
    {
        for (; element is Visual; element = VisualTreeHelper.GetParent(element))
            if (element is Button) return true;
        return false;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape) { e.Handled = true; EaseOut(); return; }
        int direction = e.Key switch { Key.Right or Key.Down => 1, Key.Left or Key.Up => -1, _ => 0 };
        if (direction == 0 && e.Key != Key.Tab) return;
        _showKeyboardHint = true;
        if (direction == 0) { UpdateHub(); return; }
        int current = Array.FindIndex(_segments, segment => segment.Button.IsKeyboardFocused);
        for (int i = 0; i < _segments.Length; i++)
        {
            current = current < 0 ? (direction > 0 ? 0 : _segments.Length - 1)
                : (current + direction + _segments.Length) % _segments.Length;
            if (_segments[current].Button.Focus()) { e.Handled = true; break; }
        }
        UpdateHub();
    }

    private async Task RefreshAsync()
    {
        if (_closed || _dismissing || _refreshing) return;
        _refreshing = true;
        int trackRevision = _trackRevision, volumeRevision = _volumeRevision;
        try
        {
            if (!_volumeBusy)
            {
                var volume = await Task.Run(OutputVolume.Read, _lifetime.Token);
                if (!_closed && volumeRevision == _volumeRevision) RenderVolume(volume);
            }
            if (_closed || _transportBusy) return;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            MediaTrack? track = null;
            bool unavailable = false;
            try { track = await _playback.ReadAsync(timeout.Token); }
            catch (Exception ex) when (IsMediaFailure(ex)) { unavailable = true; }
            if (!_closed && !_dismissing && trackRevision == _trackRevision) RenderTrack(track, unavailable);
        }
        catch (OperationCanceledException) when (_closed) { }
        finally { _refreshing = false; }
    }

    private void RenderTrack(MediaTrack? track, bool unavailable)
    {
        _track = track;
        _title = !string.IsNullOrWhiteSpace(track?.Title) ? track.Title : track is not null ? "Current media" : "No active media";
        _artist = track is not null ? track.Artist : unavailable ? "Media unavailable" : "Start a song or video";
        bool playing = track?.IsPlaying == true;
        var play = _segments[(int)ControlAction.PlayPause];
        SetLabel(play, playing ? "Pause" : "Play", playing ? "\uE769" : "\uE768");
        play.Button.IsEnabled = track?.Allows(playing ? PlaybackAction.Pause : PlaybackAction.Play) == true;
        _segments[(int)ControlAction.Previous].Button.IsEnabled = track?.Allows(PlaybackAction.Previous) == true;
        _segments[(int)ControlAction.Next].Button.IsEnabled = track?.Allows(PlaybackAction.Next) == true;
        MoreButton.Visibility = track is { } && (track.IsSpotify || track.Allows(PlaybackAction.Shuffle)) ? Visibility.Visible : Visibility.Collapsed;
        UpdateHub();
    }

    private void RenderVolume(VolumeState? volume)
    {
        _volume = volume;
        foreach (var action in new[] { ControlAction.Louder, ControlAction.Mute, ControlAction.Quieter })
            _segments[(int)action].Button.IsEnabled = volume.HasValue;
        bool muted = volume?.Muted == true;
        SetLabel(_segments[(int)ControlAction.Mute], muted ? "Unmute" : "Mute", muted ? "\uE198" : "\uE74F");
        VolumeMeter.Value = volume?.Percent ?? 0;
        UpdateHub();
    }

    private static void SetLabel(Segment segment, string label, string icon)
    {
        segment.Icon.Text = icon;
        segment.Label.Text = label;
        AutomationProperties.SetName(segment.Button, label);
    }

    private void UpdateHub()
    {
        int index = _showKeyboardHint
            ? Array.FindIndex(_segments, segment => segment.Button.IsKeyboardFocused)
            : Array.FindIndex(_segments, segment => segment.Button.IsMouseOver);
        string heading = _title, detail = _artist;
        bool volume = false;
        if (_problem.Length > 0)
        {
            heading = "Couldn’t apply control";
            detail = _problem;
        }
        else if (index >= 0)
        {
            var action = (ControlAction)index;
            var segment = _segments[index];
            heading = segment.Label.Text;
            volume = action is ControlAction.Louder or ControlAction.Quieter or ControlAction.Mute;
            detail = action switch
            {
                ControlAction.Next => "Next track",
                ControlAction.Previous => "Previous track",
                ControlAction.PlayPause => _title,
                _ => _volume is { } level ? (level.Muted ? $"Muted · {level.Percent}%" : $"Volume {level.Percent}%") : "No audio output",
            };
        }
        if (TrackTitle.Text != heading)
        {
            TrackTitle.Text = heading;
            UIElementAutomationPeer.CreatePeerForElement(TrackTitle)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        TrackArtist.Text = detail;
        TrackTitle.ToolTip = heading;
        TrackArtist.ToolTip = detail;
        VolumeMeter.Visibility = volume && _volume.HasValue ? Visibility.Visible : Visibility.Collapsed;
    }

    private Task ActivateAsync(ControlAction action) => action switch
    {
        ControlAction.PlayPause => ActOnTrackAsync(_track?.IsPlaying == true ? PlaybackAction.Pause : PlaybackAction.Play),
        ControlAction.Next => ActOnTrackAsync(PlaybackAction.Next),
        ControlAction.Previous => ActOnTrackAsync(PlaybackAction.Previous),
        _ => QueueVolumeAsync(action),
    };

    private async Task ActOnTrackAsync(PlaybackAction action)
    {
        if (_closed || _dismissing || _transportBusy || _track is not { } track || !track.Allows(action)) return;
        _transportBusy = true;
        _trackRevision++;
        ShowProblem("");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            if (!await track.ApplyAsync(action, timeout.Token) && !_closed)
                ShowProblem(action switch
                {
                    PlaybackAction.Next => "No next track available",
                    PlaybackAction.Previous => "No previous track",
                    _ => "The player declined the command.",
                });
        }
        catch (Exception ex) when (IsMediaFailure(ex))
        {
            if (!_closed) ShowProblem("The player didn’t respond.");
        }
        finally { _transportBusy = false; }
        if (!_dismissing) await RefreshAsync();
    }

    private async Task QueueVolumeAsync(ControlAction action)
    {
        if (_closed || _dismissing || _volumeRequests.Count >= 32) return;
        _volumeRequests.Enqueue(action);
        if (_volumeBusy) return;
        _volumeBusy = true;
        _volumeRevision++;
        ShowProblem("");
        try
        {
            while (!_closed && !_dismissing && _volumeRequests.TryDequeue(out var next))
            {
                int steps = next == ControlAction.Louder ? 1 : next == ControlAction.Quieter ? -1 : 0;
                var volume = await Task.Run(() => OutputVolume.Change(steps, next == ControlAction.Mute, stepPercent: 2), _lifetime.Token);
                if (_closed) return;
                RenderVolume(volume);
                if (!volume.HasValue)
                {
                    _volumeRequests.Clear();
                    ShowProblem("Windows audio unavailable.");
                }
            }
        }
        catch (OperationCanceledException) when (_closed) { }
        finally { _volumeBusy = false; }
    }

    private void OnMore(object sender, RoutedEventArgs e)
    {
        if (_track is not { } track) return;
        var menu = new ContextMenu { PlacementTarget = MoreButton, Placement = PlacementMode.Bottom };
        if (track.Allows(PlaybackAction.Shuffle))
        {
            var shuffle = new MenuItem { Header = track.ShuffleOn == true ? "Turn shuffle off" : "Turn shuffle on" };
            shuffle.Click += async (_, _) => await ActOnTrackAsync(PlaybackAction.Shuffle);
            menu.Items.Add(shuffle);
        }
        if (track.IsSpotify)
        {
            var spotify = new MenuItem { Header = "Open Spotify" };
            spotify.Click += (_, _) =>
            {
                try { using var process = Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true }); Dismiss(); }
                catch (Win32Exception) { ShowProblem("Windows couldn’t open Spotify."); }
            };
            menu.Items.Add(spotify);
        }
        if (menu.Items.Count == 0) return;
        _more = menu;
        menu.Closed += (_, _) => _more = null;
        menu.IsOpen = true;
    }

    private void ShowProblem(string message)
    {
        _problem = message;
        UpdateHub();
    }

    private static bool IsMediaFailure(Exception ex) =>
        ex is COMException or InvalidOperationException or UnauthorizedAccessException or OperationCanceledException or TimeoutException;
}
