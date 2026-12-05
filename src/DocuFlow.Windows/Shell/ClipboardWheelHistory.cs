using System.Runtime.InteropServices;

namespace DocuFlow.Windows.Shell;

/// <summary>Keeps a bounded memory-only cache of user copies while the feature is active.</summary>
public sealed class ClipboardWheelHistory(MessageWindow window, Func<bool> skipCapture) : IDisposable
{
    private const int ClipboardUpdate = 0x031d, MaxItems = 8, MaxBytes = 96 * 1024 * 1024;
    private readonly List<ClipboardHistoryEntry> _items = [];
    private CancellationTokenSource? _listening;
    private uint _seen, _pending;
    private int _generation;
    private bool _reading, _restoring;

    public bool IsListening => _listening is not null;
    public IReadOnlyList<ClipboardHistoryEntry> Items => _items;
    public event Action? Changed;

    public bool Start()
    {
        if (IsListening) return true;
        _seen = ClipboardHistoryFormats.Sequence;
        if (!AddClipboardFormatListener(window.Handle)) return false;
        _listening = new CancellationTokenSource();
        window.Message += OnMessage;
        return true;
    }

    public void Stop()
    {
        if (_listening is not { } listening) return;
        _listening = null;
        window.Message -= OnMessage;
        RemoveClipboardFormatListener(window.Handle);
        _pending = 0;
        listening.Cancel();
        listening.Dispose();
    }

    public void Clear()
    {
        IgnoreCurrentClipboard();
        if (_items.Count == 0) return;
        _items.Clear();
        Changed?.Invoke();
    }

    /// <summary>A temporary file-selection copy and its restoration are outside clipboard history.</summary>
    public void IgnoreCurrentClipboard()
    {
        _generation++;
        _seen = ClipboardHistoryFormats.Sequence;
        _pending = 0;
    }

    private bool OnMessage(int message, IntPtr wParam, IntPtr lParam)
    {
        if (message != ClipboardUpdate || _listening is null || skipCapture()) return false;
        uint sequence = ClipboardHistoryFormats.Sequence;
        if (sequence != 0 && sequence != _seen)
        {
            _pending = sequence;
            if (!_reading) _ = ReadPendingAsync();
        }
        return false;
    }

    private async Task ReadPendingAsync()
    {
        _reading = true;
        try
        {
            while (_pending != 0 && _listening is { } listening)
            {
                uint sequence = _pending;
                _pending = 0;
                if (sequence == _seen || skipCapture()) continue;
                int generation = _generation;
                var token = listening.Token;
                IntPtr owner = window.Handle;
                try
                {
                    var captured = await Task.Run(() => ClipboardHistoryFormats.Read(owner, sequence, token), token);
                    if (_listening != listening || _generation != generation || skipCapture() || captured is null) continue;
                    _seen = captured.Value.Sequence;
                    if (captured.Value.Item is { } item) Add(item);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) when (ex is ArgumentException or ExternalException or InvalidOperationException)
                {
                    Diagnostics.Write($"Clipboard history read failed ({ex.GetType().Name})");
                }
            }
        }
        finally { _reading = false; }
    }

    private void Add(ClipboardHistoryEntry item)
    {
        _items.RemoveAll(saved => saved.Matches(item));
        _items.Insert(0, item);
        while (_items.Count > MaxItems || _items.Sum(saved => saved.Bytes) > MaxBytes)
            _items.RemoveAt(_items.Count - 1);
        Changed?.Invoke();
    }

    public async Task<(ClipboardRestore Result, uint Sequence)> UseAsync(ClipboardHistoryEntry item, CancellationToken token)
    {
        if (_restoring || _listening is not { } listening || !_items.Contains(item) || skipCapture()) return (ClipboardRestore.Cancelled, 0);
        uint expected = ClipboardHistoryFormats.Sequence;
        IntPtr owner = window.Handle;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(token, listening.Token);
        operation.CancelAfter(TimeSpan.FromSeconds(3));
        var operationToken = operation.Token;
        _restoring = true;
        try
        {
            var (result, sequence) = await Task.Run(() => ClipboardHistoryFormats.Restore(owner, item, expected, operationToken), operationToken)
                .WaitAsync(operationToken);
            bool stillCurrent = sequence != 0 && sequence == ClipboardHistoryFormats.Sequence;
            if (_listening == listening && stillCurrent)
            {
                _seen = sequence;
                _pending = 0;
            }
            if (result == ClipboardRestore.MissingFiles && _items.Remove(item)) Changed?.Invoke();
            if (result == ClipboardRestore.Restored)
                return stillCurrent ? (result, sequence) : (ClipboardRestore.Changed, 0);
            return (result, 0);
        }
        catch (OperationCanceledException) { return (token.IsCancellationRequested || _listening != listening ? ClipboardRestore.Cancelled : ClipboardRestore.Unavailable, 0); }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or InvalidOperationException or UnauthorizedAccessException)
        {
            Diagnostics.Write($"Clipboard history restore failed ({ex.GetType().Name})");
            return (ClipboardRestore.Unavailable, 0);
        }
        finally { _restoring = false; }
    }

    public void Dispose()
    {
        Stop();
        Clear();
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool AddClipboardFormatListener(IntPtr window);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RemoveClipboardFormatListener(IntPtr window);
}
