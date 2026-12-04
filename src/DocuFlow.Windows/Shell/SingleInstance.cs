namespace DocuFlow.Windows.Shell;

/// <summary>
/// One DocuFlow per user session. A second launch signals the first (which then opens Settings) and exits.
/// The mutex name is also used by the installer to detect a running copy (Inno Setup AppMutex).
/// </summary>
public sealed class SingleInstance : IDisposable
{
    public const string MutexName = "DocuFlow.Running";
    private const string ActivateEventName = "DocuFlow.Activate";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle? _activate;
    private RegisteredWaitHandle? _wait;
    private bool _released;

    public SingleInstance(string? packageFamily = null)
    {
        // The installed package has its own COM activation. A running desktop copy cannot answer it.
        string suffix = packageFamily is null ? "" : "." + packageFamily;
        _mutex = new Mutex(initiallyOwned: true, MutexName + suffix, out bool created);
        IsFirst = created;
        _activate = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName + suffix);
    }

    public bool IsFirst { get; }

    /// <summary>First instance: invoke <paramref name="onActivate"/> (on a thread-pool thread) when another launch happens.</summary>
    public void ListenForActivation(Action onActivate)
    {
        if (_activate is null) return;
        _wait = ThreadPool.RegisterWaitForSingleObject(_activate, (_, _) => onActivate(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <summary>Second instance: ask the first one to come forward.</summary>
    public void SignalFirstInstance() => _activate?.Set();

    /// <summary>Gives up the running-copy mutex early, e.g. just before handing over to the installer during an update.</summary>
    public void ReleaseOwnership()
    {
        if (_released) return;
        _released = true;
        if (IsFirst) { try { _mutex.ReleaseMutex(); } catch (ApplicationException) { } }
        _mutex.Dispose();
    }

    public void Dispose()
    {
        _wait?.Unregister(null);
        _activate?.Dispose();
        ReleaseOwnership();
    }
}
