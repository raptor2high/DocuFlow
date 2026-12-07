using System.Windows;
using DocuFlow.Core;
using DocuFlow.Infrastructure;
using DocuFlow.Tools;
using DocuFlow.Tools.Metadata;
using DocuFlow.UI.Metadata;
using DocuFlow.UI.Toasts;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

/// <summary>The windows and pickers that collect choices for options that need them (see <see cref="InputBroker"/>).</summary>
public partial class App
{
    private void RegisterInputs()
    {
        _inputs.Register(MetadataProvider.InfoId, AskMetadataAsync);
        _inputs.Register(ImageToolsProvider.EditId, AskPhotoEditAsync);
        _inputs.Register(DocuFlow.Conversion.Media.MediaFoundationProvider.TrimId, AskTrimAsync);
        _inputs.Register(FileActionsProvider.CopyToPrefix + FileActionsProvider.ChooseSuffix, (op, files, _) => AskFolderAsync("Copy to", files));
        _inputs.Register(FileActionsProvider.MoveToPrefix + FileActionsProvider.ChooseSuffix, (op, files, _) => AskFolderAsync("Move to", files));
        // A crowned Premium tool (or a third of your own actions): how to get it, on the website, about that tool.
        _inputs.Register(OperationRegistry.LockedPrefix, (op, files, _) =>
        {
            OpenUpgradePage(op.Id[OperationRegistry.LockedPrefix.Length..], op.Label);
            return Task.FromResult<(bool, object?)>((false, null));
        });
    }

    /// <summary>The website's guide to the Store version, about what was tried (no external payment: it leads to the Store).</summary>
    public bool CanShowPremiumTools => Distribution.UpgradeUrl is not null;
    public bool CanSwitchToStore => !AppPackage.IsPackaged && StoreSwitch.IsConfigured;

    private void OpenUpgradePage(string optionId, string label)
    {
        if (Distribution.UpgradeUrl is not { } page)
        {
            _toasts.ShowMessage(ToastKind.Info, "Upgrade unavailable", "This build has no upgrade option.", ScreenInfo.CursorPosition);
            return;
        }
        string query = optionId.StartsWith(CustomActionsProvider.Prefix, StringComparison.Ordinal)
            ? $"reason=actions&used={CustomAction.FreeActions}&limit={CustomAction.FreeActions}"
            : $"tool={Uri.EscapeDataString(optionId)}&name={Uri.EscapeDataString(label)}";
        Log.Info($"Upgrade page for {optionId}");
        UpdateManager.OpenUrl($"{page}?{query}&from=desktop");
    }

    /// <summary>About › Switch to the Microsoft Store version: install it, then hand over (see <see cref="StoreSwitch"/>).</summary>
    public void SwitchToStore()
    {
        if (!CanSwitchToStore || StoreSwitch.StorePage is not { } page) return;
        Log.Info("Switch to the Store version: asked");
        bool portable = !File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));
        ShowInFront(new DocuFlow.UI.Settings.SwitchWindow(
            install: (progress, ct) => StoreSwitch.InstallAsync(progress, ct),
            handOver: () => { SaveNow(); StoreSwitch.HandOver(_paths); Quit(); },
            openStorePage: () => UpdateManager.OpenUrl(page),
            portable));
    }

    /// <summary>Settings › Your actions › Add, past the free ones: the upgrade guide, saying so.</summary>
    public void ShowActionsUpgrade() => OpenUpgradePage(CustomActionsProvider.Prefix, "");

    public void ShowAboutUpgrade()
    {
        if (Distribution.UpgradeUrl is { } page) UpdateManager.OpenUrl(page);
    }

    /// <summary>Opens the photo editor; the edited full-resolution bitmap becomes the job's input.</summary>
    private async Task<(bool, object?)> AskPhotoEditAsync(OperationDescriptor op, FileSet files, Win32.POINT anchor)
    {
        var image = DocuFlow.Conversion.Imaging.WicImageCodec.Load(files[0]); // upright, BGRA32
        var editor = new DocuFlow.UI.Editor.PhotoEditorWindow(image, Path.GetFileName(files[0]));
        ShowInFront(editor);
        var edited = await editor.Result;
        return edited is null ? (false, null) : (true, edited);
    }

    /// <summary>Opens the Trim window; the chosen range becomes the job's input.</summary>
    private async Task<(bool, object?)> AskTrimAsync(OperationDescriptor op, FileSet files, Win32.POINT anchor)
    {
        string file = files[0];
        var length = await DocuFlow.Conversion.Media.MediaFoundationProvider.DurationAsync(file);
        var window = new DocuFlow.UI.Trim.TrimWindow(file, length, DocuFlow.Conversion.Media.MediaFoundationProvider.IsVideo(file));
        ShowInFront(window);
        var range = await window.Result;
        return range is null ? (false, null) : (true, range);
    }

    /// <summary>A folder picker in front of everything; the chosen folder becomes the job's input.</summary>
    private Task<(bool, object?)> AskFolderAsync(string verb, FileSet files)
    {
        // An invisible, activated owner makes the dialog open in front (DocuFlow has no window of its own).
        var owner = new Window
        {
            Width = 0, Height = 0, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = true,
            AllowsTransparency = true, Opacity = 0, Topmost = true, WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        owner.Show();
        owner.Activate();
        try
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog
            {
                Title = files.Count == 1 ? $"{verb}: choose a folder for {Path.GetFileName(Path.TrimEndingDirectorySeparator(files[0]))}" : $"{verb}: choose a folder for {files.Count} items",
                InitialDirectory = _settings.RecentFolders.FirstOrDefault(Directory.Exists) ?? Path.GetDirectoryName(files[0]),
            };
            return Task.FromResult<(bool, object?)>(dialog.ShowDialog(owner) == true ? (true, dialog.FolderName) : (false, null));
        }
        finally { owner.Close(); }
    }

    // ------------------------------------------------------------------ Float shelf

    private DocuFlow.UI.Shelf.ShelfWindow? _shelf;

    /// <summary>One shelf at a time: floating more files adds them to the open one.</summary>
    private void ShowShelf(IReadOnlyList<string> paths)
    {
        if (_shelf is null)
        {
            _shelf = new DocuFlow.UI.Shelf.ShelfWindow();
            _shelf.Closed += (_, _) => _shelf = null;
        }
        _shelf.Add(paths);
        Log.Info($"Floated {paths.Count} item(s)");
    }

    // ------------------------------------------------------------------ keyboard flow

    /// <summary>The wheel's keyboard shortcut for people: "Ctrl + Alt + Space", or the user's own.</summary>
    private string ShortcutName => KeyCombo.Display(_settings.WheelShortcut);

    /// <summary>Claims a replacement before releasing the active wheel shortcut.</summary>
    private bool TryApplyHotkey(bool enabled, string combo)
    {
        if (!enabled || InputsSuspended)
        {
            _hotkey?.Dispose();
            _hotkey = null;
            Log.Info(enabled ? "Keyboard shortcut paused" : "Keyboard shortcut off");
            return true;
        }
        if (_messages is null || !KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key)) return false;
        if (UsesShortcut(_dockHotkey, modifiers, key) || UsesShortcut(_scenesHotkey, modifiers, key) ||
            UsesShortcut(_mediaHotkey, modifiers, key) || UsesShortcut(_quickTogglesHotkey, modifiers, key) ||
            UsesShortcut(_clipboardWheelHotkey, modifiers, key) || UsesShortcut(_recentFilesHotkey, modifiers, key) ||
            UsesShortcut(_justDeletedHotkey, modifiers, key) || UsesShortcut(_justClosedHotkey, modifiers, key) ||
            UsesShortcut(_textWheelHotkey, modifiers, key) || UsesShortcut(_inputLockHotkey, modifiers, key)) return false;
        if (_hotkey is { Registered: true } current && current.Modifiers == modifiers && current.Key == key) return true;

        var replacement = Shortcuts.Claim(_messages, modifiers, key, OnHotkey,
            () => _settings.KeyboardShortcut && AutomaticInputAllowed() && !_readingSelection);
        if (!replacement.Registered)
        {
            replacement.Dispose();
            Log.Info($"Keyboard shortcut {combo} could not be registered");
            return false;
        }

        _hotkey?.Dispose();
        _hotkey = replacement;
        Log.Info($"Keyboard shortcut {combo} ready");
        return true;
    }

    public bool KeyboardShortcutAvailable => !Paused && _hotkey?.Registered == true;

    public void RetryWheelShortcut()
    {
        TryApplyHotkey(_settings.KeyboardShortcut, _settings.WheelShortcut);
    }

    public bool TrySetWheelShortcut(string combo)
    {
        if (!KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key)) return false;
        string normalized = KeyCombo.Format(modifiers, key);
        if (_settings.KeyboardShortcut && ((DockHasShortcut && normalized == _settings.DockShortcut) ||
                                           (ScenesHaveShortcut && normalized == _settings.ScenesShortcut) ||
                                           (MediaHasShortcut && normalized == _settings.MediaWheelShortcut) ||
                                           (QuickTogglesHaveShortcut && normalized == _settings.QuickTogglesShortcut) ||
                                           (ClipboardHasShortcut && normalized == _settings.ClipboardWheelShortcut) ||
                                           (RecentFilesHaveShortcut && normalized == _settings.RecentFilesShortcut) ||
                                           (JustDeletedHasShortcut && normalized == _settings.JustDeletedShortcut) ||
                                           (JustClosedHasShortcut && normalized == _settings.JustClosedShortcut) ||
                                           (TextWheelHasShortcut && normalized == _settings.TextWheelShortcut))) return false;
        if (ShortcutMacro.IsAvailable && _settings.ShortcutMacros.Any(macro => macro.Shortcut == normalized)) return false;
        if (_settings.KeyboardShortcut && !TryApplyHotkey(true, normalized)) return false;
        _settings.WheelShortcut = normalized;
        RetryDockShortcut();
        RetryScenesShortcut();
        RetryMediaWheelShortcut();
        RetryQuickTogglesShortcut();
        RetryClipboardWheelShortcut();
        RetryRecentFilesShortcut();
        RetryJustDeletedShortcut();
        RetryJustClosedShortcut();
        RetryTextWheelShortcut();
        ScheduleSave();
        return true;
    }

    private bool _readingSelection;
    private bool _copyingSelection;

    private async void OnHotkey()
    {
        if (!AutomaticInputAllowed()) return;
        if (_settingsWindow?.CaptureMacroKey(_settings.WheelShortcut) == true) return;
        if (_settingsWindow?.HandleRegisteredShortcut(_settings.WheelShortcut) == true) return;
        if (!_settings.KeyboardShortcut || Paused || _readingSelection || _textDialogOpen) return;
        if (_dockWindow is not null) { CloseDock(); return; }
        if (_scenesPicker is not null) { CloseScenesPicker(); return; }
        if (_mediaWheel is not null) { CloseMediaWheel(); return; }
        if (_quickTogglesWheel is not null) { CloseQuickToggles(); return; }
        if (_clipboardWheel is not null) { CloseClipboardWheel(); return; }
        if (_recentFilesWheel is not null) { CloseRecentFiles(); return; }
        if (_justDeletedWheel is not null) { CloseJustDeleted(); return; }
        if (_justClosedWheel is not null) { CloseJustClosed(); return; }
        if (_textWheel is not null) { CloseTextWheel(); return; }
        if (_openingTextWheel) CloseTextWheel();
        if (_interaction?.CycleIfOpenFromKeyboard() == true) return; // pressed again: next mode
        var pointer = ScreenInfo.CursorPosition;
        var sourceWindow = VsCodeSelection.ForegroundWindow;
        var shortcut = _hotkey;
        bool IsCurrent() => AutomaticInputAllowed() && _settings.KeyboardShortcut && ReferenceEquals(_hotkey, shortcut) &&
            VsCodeSelection.ForegroundWindow == sourceWindow;

        IReadOnlyList<string> files = ExplorerSelection.FromForegroundWindow();
        if (!IsCurrent()) return;
        string? explorerFolder = ExplorerSelection.LastFolder;
        Log.Info($"Keyboard shortcut: {ExplorerSelection.LastResult}");
        if (files.Count == 0 && ExplorerSelection.LastWasExplorerView && _messages is not null)
        {
            // Gallery, Home and other views that aren't a folder keep their selection to themselves: copy it.
            _readingSelection = _copyingSelection = true;
            try
            {
                var copied = await VsCodeSelection.ReadExplorerCopyAsync(_messages.Handle, sourceWindow, IsCurrent);
                if (copied is null || !IsCurrent()) return;
                files = copied;
            }
            catch (Exception ex) { Log.Warn($"Reading the File Explorer selection with Ctrl+C failed: {ex.Message}"); }
            finally { _clipboardHistory?.IgnoreCurrentClipboard(); _copyingSelection = _readingSelection = false; }
            Log.Info($"Keyboard shortcut: File Explorer view without a folder (Gallery, Home…), copied {files.Count} item(s)");
        }
        if (!IsCurrent()) return;
        bool vsCode = files.Count == 0 && _messages is not null && VsCodeSelection.IsEditorWindow(sourceWindow);
        if (vsCode)
        {
            _readingSelection = _copyingSelection = true;
            try
            {
                var copied = await VsCodeSelection.ReadAsync(_messages!.Handle, sourceWindow, IsCurrent);
                if (copied is null || !IsCurrent()) return;
                files = copied;
            }
            catch (Exception ex) { Log.Warn($"Reading the VS Code selection failed: {ex.Message}"); }
            finally { _clipboardHistory?.IgnoreCurrentClipboard(); _copyingSelection = _readingSelection = false; }
            Log.Info($"Keyboard shortcut in VS Code: {files.Count} item(s)");
        }
        if (!IsCurrent()) return;
        if (files.Count == 0 && _settings.UseFileUnderPointer)
        {
            _readingSelection = true;
            try
            {
                string? pointedFile = await ExplorerSelection.FromPointerAsync(pointer);
                if (_settings.UseFileUnderPointer && pointedFile is not null)
                {
                    files = [pointedFile];
                    Log.Info("Keyboard shortcut: using the Explorer file under the pointer");
                }
            }
            finally { _readingSelection = false; }
            if (!IsCurrent()) return;
        }
        if (files.Count == 0 && !vsCode && _settings.UseClipboard)
        {
            (FileSet Files, string? OutputFolder, string? Label)? clipboard;
            _readingSelection = true;
            try
            {
                clipboard = await FromClipboardAsync(explorerFolder);
            }
            catch (Exception ex)
            {
                Log.Warn($"Reading the clipboard failed: {ex.Message}");
                if (IsCurrent())
                    _toasts.ShowMessage(ToastKind.Info, "Clipboard unavailable",
                        "Try copying the files or image again.", ScreenInfo.CursorPosition);
                return;
            }
            finally { _readingSelection = false; }
            if (!IsCurrent() || !_settings.UseClipboard) return;
            if (clipboard is { } clip)
            {
                Log.Info($"Keyboard shortcut: nothing selected, using the clipboard ({clip.Files.Count} item(s))");
                _interaction?.OpenForSelection(clip.Files, clip.OutputFolder, clip.Label);
                return;
            }
        }
        if (files.Count == 0)
        {
            _toasts.ShowMessage(DocuFlow.UI.Toasts.ToastKind.Info, "No file found",
                vsCode ? $"Select files in VS Code's Explorer (or open a file), then press {ShortcutName}."
                : _settings.UseFileUnderPointer ? $"Select a file or point at one in File Explorer or on the desktop, then press {ShortcutName}."
                : _settings.UseClipboard ? $"Select files or copy files or an image, then press {ShortcutName}."
                : $"Select files in File Explorer, on the desktop or in VS Code, then press {ShortcutName}.",
                ScreenInfo.CursorPosition);
            return;
        }
        _interaction?.OpenForSelection(new FileSet(files));
    }

    public string? ContextMenuProblem { get; private set; }
    private ExplorerSelection.RenameResort? _renameResort;
    public string? ResortAfterRenameProblem { get; private set; }

    private void ApplyRenameResort()
    {
        ResortAfterRenameProblem = null;
        if (!_settings.ResortAfterRename)
        {
            _renameResort?.Dispose();
            _renameResort = null;
            return;
        }
        if (_renameResort is not null || _messages is null) return;

        var watcher = new ExplorerSelection.RenameResort(_messages, AutomaticInputAllowed);
        if (watcher.Start()) _renameResort = watcher;
        else
        {
            watcher.Dispose();
            ResortAfterRenameProblem = "Windows couldn’t start watching for renames. Turn this off and back on to retry.";
        }
    }

    /// <summary>Applies the File Explorer preference for the current distribution.</summary>
    private void ApplyContextMenu()
    {
        _contextMenu ??= new ContextMenu(files => Dispatcher.BeginInvoke(() => OpenExplorerSelection(files)));
        ContextMenuProblem = AppPackage.IsPackaged
            ? _contextMenu.ApplyPackaged(_settings.ContextMenu)
            : _contextMenu.Apply(_settings.ContextMenu, Path.Combine(AppContext.BaseDirectory, "DocuFlow.exe"));
        Log.Info(ContextMenuProblem ?? $"Right-click menu {(_settings.ContextMenu ? "on" : "off")}");
    }

    private void OpenExplorerSelection(IReadOnlyList<string> paths)
    {
        if (!_settings.ContextMenu || _sleeping || ForegroundMatchesSleepRules()) return;
        if (Paused)
        {
            _toasts.ShowMessage(ToastKind.Info, "DocuFlow is paused",
                "Resume DocuFlow from the notification area to open the wheel.", ScreenInfo.CursorPosition);
            return;
        }
        var files = new FileSet(paths.Where(path => File.Exists(path) || Directory.Exists(path)));
        if (files.IsEmpty) return;
        Log.Info($"Right-click menu: {files.Count} item(s)");
        _interaction?.OpenForSelection(files);
    }

    /// <summary>Puts a Copy to / Move to destination at the top of the recent folders.</summary>
    private void RememberFolder(string folder) =>
        Dispatcher.BeginInvoke(() => Update(s => s.RecentFolders = [folder, .. s.RecentFolders]));

    private async Task<(bool, object?)> AskMetadataAsync(OperationDescriptor op, FileSet files, Win32.POINT anchor)
    {
        var snapshot = await FileProperties.ReadAsync(files[0]);
        var window = new MetadataWindow(snapshot);
        ShowInFront(window);
        var edit = await window.Result;
        return edit is { IsEmpty: false } ? (true, edit) : (false, null);
    }

    /// <summary>
    /// Shows a window centred on the screen and brings it forward. DocuFlow runs in the background, so Windows
    /// may otherwise open it behind File Explorer.
    /// </summary>
    private static void ShowInFront(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.Show();
        window.Topmost = true;
        window.Activate();
        window.Topmost = false;
        Log.Info($"Opened {window.GetType().Name}");
    }
}
