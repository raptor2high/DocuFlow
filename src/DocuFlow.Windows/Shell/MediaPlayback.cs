using System.Runtime.InteropServices;
using Windows.Media.Control;

namespace DocuFlow.Windows.Shell;

public enum PlaybackAction { Play, Pause, Previous, Next, Shuffle }

public sealed class MediaTrack
{
    private readonly GlobalSystemMediaTransportControlsSession _session;
    private readonly GlobalSystemMediaTransportControlsSessionPlaybackInfo _playback;

    internal MediaTrack(GlobalSystemMediaTransportControlsSession session, GlobalSystemMediaTransportControlsSessionPlaybackInfo playback,
        string title, string artist)
    {
        _session = session;
        _playback = playback;
        Title = title;
        Artist = artist;
    }

    public string Title { get; }
    public string Artist { get; }
    public bool IsPlaying => _playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
    public bool? ShuffleOn => _playback.IsShuffleActive;
    public bool IsSpotify => _session.SourceAppUserModelId is { } id &&
        (id.Equals("Spotify.exe", StringComparison.OrdinalIgnoreCase) || id.StartsWith("SpotifyAB.SpotifyMusic_", StringComparison.OrdinalIgnoreCase));

    public bool Allows(PlaybackAction action) => _playback.Controls is { } controls && action switch
    {
        PlaybackAction.Play => controls.IsPlayEnabled || controls.IsPlayPauseToggleEnabled,
        PlaybackAction.Pause => controls.IsPauseEnabled || controls.IsPlayPauseToggleEnabled,
        PlaybackAction.Previous => controls.IsPreviousEnabled,
        PlaybackAction.Next => controls.IsNextEnabled,
        PlaybackAction.Shuffle => controls.IsShuffleEnabled && ShuffleOn.HasValue,
        _ => false,
    };

    public async Task<bool> ApplyAsync(PlaybackAction action)
    {
        if (!Allows(action)) return false;
        var current = _session.GetPlaybackInfo();
        if (current?.Controls is not { } controls) return false;
        bool playing = current.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        return action switch
        {
            PlaybackAction.Play when playing => true,
            PlaybackAction.Pause when !playing => true,
            PlaybackAction.Play when controls.IsPlayEnabled => await _session.TryPlayAsync(),
            PlaybackAction.Pause when controls.IsPauseEnabled => await _session.TryPauseAsync(),
            PlaybackAction.Play or PlaybackAction.Pause when controls.IsPlayPauseToggleEnabled => await _session.TryTogglePlayPauseAsync(),
            PlaybackAction.Previous when controls.IsPreviousEnabled => await _session.TrySkipPreviousAsync(),
            PlaybackAction.Next when controls.IsNextEnabled => await _session.TrySkipNextAsync(),
            PlaybackAction.Shuffle when controls.IsShuffleEnabled => current.IsShuffleActive == !ShuffleOn ||
                await _session.TryChangeShuffleActiveAsync(ShuffleOn == false),
            _ => false,
        };
    }
}

public sealed class MediaPlayback
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;

    public async Task<MediaTrack?> ReadAsync(CancellationToken cancellationToken)
    {
        _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(cancellationToken);
        var session = _manager.GetCurrentSession();
        if (session?.GetPlaybackInfo() is not { } playback) return null;
        string title = "", artist = "";
        try
        {
            using var metadataTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            metadataTimeout.CancelAfter(TimeSpan.FromMilliseconds(800));
            var media = await session.TryGetMediaPropertiesAsync().AsTask(metadataTimeout.Token);
            title = media?.Title ?? "";
            artist = media?.Artist ?? "";
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
        catch (COMException) { }
        return new MediaTrack(session, playback, title, artist);
    }
}
