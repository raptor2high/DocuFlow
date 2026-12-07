using System.Windows.Threading;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Settings;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

public partial class App
{
    private sealed record SnippetOffer(TextSnippet Snippet, SnippetTextTarget Target, long Revision);
    private SnippetKeys? _snippetKeys;
    private SnippetOffer? _snippetOffer;
    private SnippetSuggestionWindow? _snippetWindow;
    private DispatcherTimer? _snippetDebounce, _snippetExpiry;
    private Task<SnippetTextTarget?>? _snippetRead;
    private Task<bool>? _snippetPaste;
    private long _snippetRequest, _snippetRequestTime;
    public string? TextSnippetsProblem { get; private set; }

    public bool TrySaveTextSnippets(TextSnippet[] snippets)
    {
        var updated = _settings.Clone();
        updated.TextSnippets = snippets;
        updated.Normalize();
        try { _store.Save(updated); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Could not save text snippets", ex);
            return false;
        }
        _settings.TextSnippets = updated.TextSnippets;
        ApplyTextSnippets();
        return true;
    }

    private void ApplyTextSnippets()
    {
        _snippetDebounce?.Stop();
        DismissSnippet();
        if (!_settings.OfferTextSnippets || _settings.TextSnippets.Length == 0 || InputsSuspended)
        {
            StopTextSnippets();
            TextSnippetsProblem = null;
        }
        else if (_snippetKeys is null)
        {
            var keys = new SnippetKeys(Dispatcher, OnSnippetActivity, AcceptSnippet);
            if (keys.Start())
            {
                _snippetKeys = keys;
                TextSnippetsProblem = null;
            }
            else
            {
                keys.Dispose();
                TextSnippetsProblem = "Windows couldn’t start snippet suggestions. Turn them off and back on to retry.";
            }
        }
        _settingsVm?.RefreshTextSnippetsStatus();
    }

    private void StopTextSnippets()
    {
        _snippetDebounce?.Stop();
        DismissSnippet();
        _snippetKeys?.Dispose();
        _snippetKeys = null;
    }

    private bool CanOfferSnippets() => _settings.OfferTextSnippets && _settings.TextSnippets.Length != 0 &&
        !InputLockActive && !_copyingSelection && AutomaticInputAllowed();

    private void OnSnippetActivity(long revision, bool typing)
    {
        _snippetDebounce?.Stop();
        DismissSnippet();
        if (!typing || !CanOfferSnippets()) return;
        _snippetRequest = revision;
        _snippetRequestTime = Environment.TickCount64;
        if (_snippetDebounce is null)
        {
            _snippetDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(65) };
            _snippetDebounce.Tick += CheckSnippet;
        }
        _snippetDebounce.Start();
    }

    private async void CheckSnippet(object? sender, EventArgs e)
    {
        var keys = _snippetKeys;
        long revision = _snippetRequest, started = _snippetRequestTime;
        if (keys is null || keys.Revision != revision || Environment.TickCount64 - started > 550 || !CanOfferSnippets())
        {
            _snippetDebounce!.Stop();
            return;
        }
        if (_snippetRead is { IsCompleted: false }) return;
        _snippetDebounce!.Stop();
        if (ClipboardPasteTarget.Capture() is not { } window || window.Process == Environment.ProcessId) return;
        var snippets = _settings.TextSnippets;
        int lookBehind = snippets.Max(item => item.Shortcut.Length) + 1;
        bool Current() => ReferenceEquals(keys, _snippetKeys) && keys.Revision == revision &&
            snippets.SequenceEqual(_settings.TextSnippets) && CanOfferSnippets() && ClipboardPasteTarget.Capture() == window;
        var target = await ReadSnippetTarget(window, lookBehind);
        if (!Current()) return;
        var match = target is null ? null : TextSnippet.Match(snippets, target.BeforeCaret);
        if (match is null)
        {
            // Some providers publish the new caret after the keystroke and its first accessibility update.
            await Task.Delay(125);
            if (!Current()) return;
            target = await ReadSnippetTarget(window, lookBehind);
            match = target is null ? null : TextSnippet.Match(snippets, target.BeforeCaret);
        }
        if (target is null || match is null || !Current() || Environment.TickCount64 - started > 950) return;

        string preview = match.Expand(DateTime.Now, () => "{clipboard}") ?? match.Replacement;
        preview = preview.Trim().ReplaceLineEndings(" ");
        if (preview.Length > 180) preview = preview[..180] + "…";
        var bubble = new SnippetSuggestionWindow(preview);
        _snippetOffer = new(match, target, revision);
        _snippetWindow = bubble;
        bubble.Closed += (_, _) =>
        {
            if (!ReferenceEquals(_snippetWindow, bubble)) return;
            _snippetWindow = null;
            DismissSnippet();
        };
        bubble.ShowAt(target.Anchor);
        keys.Arm(window, revision);
        if (_snippetExpiry is null)
        {
            _snippetExpiry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
            _snippetExpiry.Tick += (_, _) => DismissSnippet();
        }
        _snippetExpiry.Start();
    }

    private async void AcceptSnippet(long revision)
    {
        var offer = _snippetOffer;
        var keys = _snippetKeys;
        DismissSnippet();
        if (offer is null || keys is null || offer.Revision + 1 != revision) return;
        var window = offer.Target.Window;
        bool StillHere() => keys.Revision == revision && ClipboardPasteTarget.Capture() == window && !SnippetKeys.ModifiersDown();
        if (!StillHere()) return;

        var target = await ReadSnippetTarget(window, offer.Target.BeforeCaret.Length);
        if (!StillHere()) return;
        if (target is not null && target.SameCaret(offer.Target) && CanOfferSnippets() &&
            _settings.TextSnippets.Contains(offer.Snippet) &&
            offer.Snippet.Expand(DateTime.Now, SnippetTextTarget.ReadClipboardText) is { } expansion && StillHere())
        {
            if (!expansion.Contains('\n') && !expansion.Contains('\t'))
            {
                if (SnippetTextTarget.ReplaceShortcut(offer.Snippet.Shortcut.Length, expansion)) return;
            }
            else if (_messages is { } messages)
            {
                _copyingSelection = true;
                try
                {
                    _snippetPaste = SnippetTextTarget.PasteSnippetAsync(messages.Handle, expansion, offer.Snippet.Shortcut.Length,
                        () => ReferenceEquals(keys, _snippetKeys) && StillHere() && _settings.OfferTextSnippets &&
                            !InputLockActive && AutomaticInputAllowed() && _settings.TextSnippets.Contains(offer.Snippet));
                    if (await _snippetPaste) return;
                }
                finally
                {
                    _snippetPaste = null;
                    _clipboardHistory?.IgnoreCurrentClipboard();
                    _copyingSelection = false;
                }
            }
        }
        // A stale offer falls through to ordinary Tab in the same control.
        if (StillHere()) SnippetTextTarget.PassTab();
    }

    private async Task<SnippetTextTarget?> ReadSnippetTarget(ClipboardPasteTarget window, int lookBehind)
    {
        // UI Automation belongs off both the UI and keyboard-hook threads. A busy provider mustn't block input.
        if (_snippetRead is { IsCompleted: false }) return null;
        _snippetRead = Task.Run(() => SnippetTextTarget.Read(window, lookBehind));
        try { return await _snippetRead.WaitAsync(TimeSpan.FromMilliseconds(350)); }
        catch (TimeoutException) { return null; }
    }

    private void DismissSnippet()
    {
        _snippetExpiry?.Stop();
        _snippetKeys?.Disarm();
        _snippetOffer = null;
        var bubble = _snippetWindow;
        _snippetWindow = null;
        bubble?.Close();
    }
}
