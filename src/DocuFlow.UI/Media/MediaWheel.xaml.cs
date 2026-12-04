using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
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

namespace DocuFlow.UI.Media;

public partial class MediaWheel : Window
{
    private readonly MediaPlayback _playback = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly DispatcherTimer _poll = new() { Interval = TimeSpan.FromSeconds(1) };
    private MediaTrack? _track;
    private bool _closed, _closing, _refreshing, _applying;
    private int _commandVersion;

    public MediaWheel()
    {
        InitializeComponent();
        _poll.Tick += async (_, _) => await RefreshAsync();
        Loaded += async (_, _) => { if (!_closed) { _poll.Start(); await RefreshAsync(); } };
        Deactivated += (_, _) => Dismiss();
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
        Dismiss();
    }

    private async Task RefreshAsync()
    {
        if (_closed || _refreshing || _applying) return;
        int revision = _commandVersion;
        _refreshing = true;
        try
        {
            var volume = await Task.Run(OutputVolume.Read, _lifetime.Token);
            if (_closed || revision != _commandVersion) return;
            RenderVolume(volume);

            MediaTrack? track = null;
            bool playbackUnavailable = false;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            try { track = await _playback.ReadAsync(timeout.Token); }
            catch (Exception ex) when (IsMediaFailure(ex)) { playbackUnavailable = true; }
            if (!_closed && revision == _commandVersion) RenderTrack(track, playbackUnavailable);
        }
        catch (OperationCanceledException) when (_closed) { }
        finally { _refreshing = false; }
    }

    private void RenderTrack(MediaTrack? track, bool unavailable)
    {
        _track = track;
        string title = track?.Title is { Length: > 0 } value ? value : track is not null ? "Current media" : "No active media";
        if (TrackTitle.Text != title)
        {
            TrackTitle.Text = title;
            UIElementAutomationPeer.CreatePeerForElement(TrackTitle)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        TrackTitle.ToolTip = title;
        TrackArtist.Text = track?.Artist ?? (unavailable ? "Windows media unavailable" : "Start a song or video");
        bool playing = track?.IsPlaying == true;
        PlayButton.IsEnabled = track?.Allows(playing ? PlaybackAction.Pause : PlaybackAction.Play) == true;
        PreviousButton.IsEnabled = track?.Allows(PlaybackAction.Previous) == true;
        NextButton.IsEnabled = track?.Allows(PlaybackAction.Next) == true;
        ShuffleButton.IsEnabled = track?.Allows(PlaybackAction.Shuffle) == true;
        PlayIcon.Text = playing ? "\uE769" : "\uE768";
        SetLabel(PlayButton, playing ? "Pause" : "Play");
        string shuffle = track?.ShuffleOn == true ? "Shuffle on" : "Shuffle off";
        AutomationProperties.SetItemStatus(ShuffleButton, ShuffleButton.IsEnabled ? shuffle : "Unavailable for this player");
        ShuffleButton.ToolTip = ShuffleButton.IsEnabled ? shuffle : "This player does not offer shuffle through Windows.";
        ShuffleButton.SetResourceReference(Control.BackgroundProperty, track?.ShuffleOn == true ? "Orbit.AccentSubtle" : "Orbit.SurfaceAlt");
        SpotifyButton.Visibility = track?.IsSpotify == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RenderVolume(VolumeState? volume)
    {
        LouderButton.IsEnabled = QuieterButton.IsEnabled = MuteButton.IsEnabled = volume.HasValue;
        VolumeLabel.Text = volume is { } value ? $"{value.Percent}%{(value.Muted ? " · Muted" : " volume")}" : "No audio output";
        bool muted = volume?.Muted == true;
        string label = muted ? "Unmute" : "Mute";
        MuteIcon.Text = muted ? "\uE198" : "\uE74F";
        MuteLabel.Text = label;
        SetLabel(MuteButton, label);
        MuteButton.SetResourceReference(Control.BackgroundProperty, muted ? "Orbit.AccentSubtle" : "Orbit.SurfaceAlt");
    }

    private static void SetLabel(Button button, string label)
    {
        AutomationProperties.SetName(button, label);
        button.ToolTip = label;
    }

    private async Task ActAsync(Func<CancellationToken, Task<bool>> action, string failure)
    {
        if (_closed || _applying) return;
        _applying = true;
        _commandVersion++;
        Status.Text = "";
        try
        {
            if (!await action(_lifetime.Token) && !_closed) ShowProblem(failure);
        }
        catch (Exception ex) when (IsMediaFailure(ex)) { if (!_closed) ShowProblem(failure); }
        finally { _applying = false; }
        await RefreshAsync();
    }

    private Task ActOnTrackAsync(PlaybackAction action) => _track is { } track
        ? ActAsync(token => track.ApplyAsync(action).WaitAsync(TimeSpan.FromSeconds(3), token), "The player couldn’t apply that control.")
        : Task.CompletedTask;

    private Task ChangeVolumeAsync(int steps, bool mute = false) => ActAsync(async token =>
    {
        var volume = await Task.Run(() => OutputVolume.Change(steps, mute), token);
        if (!_closed) RenderVolume(volume);
        return volume.HasValue;
    }, "Windows couldn’t change the output volume.");

    private void ShowProblem(string message)
    {
        Status.Text = message;
        Status.ToolTip = message;
        UIElementAutomationPeer.CreatePeerForElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private static bool IsMediaFailure(Exception ex) => ex is COMException or InvalidOperationException or UnauthorizedAccessException or OperationCanceledException or TimeoutException;

    private async void OnPlay(object sender, RoutedEventArgs e) => await ActOnTrackAsync(_track?.IsPlaying == true ? PlaybackAction.Pause : PlaybackAction.Play);
    private async void OnNext(object sender, RoutedEventArgs e) => await ActOnTrackAsync(PlaybackAction.Next);
    private async void OnPrevious(object sender, RoutedEventArgs e) => await ActOnTrackAsync(PlaybackAction.Previous);
    private async void OnShuffle(object sender, RoutedEventArgs e) => await ActOnTrackAsync(PlaybackAction.Shuffle);
    private async void OnLouder(object sender, RoutedEventArgs e) => await ChangeVolumeAsync(1);
    private async void OnQuieter(object sender, RoutedEventArgs e) => await ChangeVolumeAsync(-1);
    private async void OnMute(object sender, RoutedEventArgs e) => await ChangeVolumeAsync(0, mute: true);
    private void OnDismiss(object sender, RoutedEventArgs e) => Dismiss();

    private void OnSpotify(object sender, RoutedEventArgs e)
    {
        if (_track?.IsSpotify != true) return;
        try
        {
            using var process = Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true });
            Dismiss();
        }
        catch (Win32Exception) { ShowProblem("Windows couldn’t open Spotify. Open it to save the track."); }
    }
}
