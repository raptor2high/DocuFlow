using System.Windows;
using DocuFlow.Core;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Common;

namespace DocuFlow.UI.Settings;

/// <summary>What the Settings window needs from the app. Every member has a real effect.</summary>
public interface ISettingsHost
{
    AppSettings Settings { get; }
    /// <summary>Applies a change, persists it and triggers its side effects (theme, detector, …).</summary>
    void Update(Action<AppSettings> change);
    bool LaunchAtStartup { get; set; }
    bool SteadyClicksEnabled { get => false; set { } }
    bool AccentFallbackActive { get; }
    IEnumerable<(string Category, string Detail)> Capabilities { get; }
    string VersionText { get; }
    string SettingsPath { get; }
    string LogsPath { get; }
    string? LicensePath { get; }
    void PreviewWheel();
    void OpenEditor() { }
    void ShowOnboarding();
    void OpenPath(string path);
    void ResetSettings();
    void Quit() { }
    // Updates (defaults keep design-review hosts simple)
    string UpdateStatusText => "You're up to date";
    string UpdateButtonText => "Check now";
    bool UpdateBusy => false;
    bool KeyboardShortcutAvailable => true;
    bool Paused => false;
    void RetryWheelShortcut() { }
    bool DockShortcutAvailable => false;
    void RetryDockShortcut() { }
    bool TrySetDockShortcut(string combo) => false;
    void OpenDock() { }
    void LaunchDockPin(DockPin pin) { }
    string? SaveDockSetup(DockPin[] pins, string? shortcut) => "Dock settings are unavailable.";
    bool ScenesShortcutAvailable => false;
    bool SceneIsRunning => false;
    bool TrySetScenesShortcut(string combo) => false;
    string? SaveScenesSetup(WorkspaceScene[] scenes, bool changeKey, string? shortcut) => "Scenes settings are unavailable.";
    void RetryScenesShortcut() { }
    void OpenScenesPicker() { }
    void RunScene(Guid id) { }
    bool MediaWheelShortcutAvailable => false;
    bool TrySetMediaWheelShortcut(string combo) => false;
    void RetryMediaWheelShortcut() { }
    void OpenMediaWheel() { }
    bool QuickTogglesShortcutAvailable => false;
    bool TrySetQuickTogglesShortcut(string combo) => false;
    void RetryQuickTogglesShortcut() { }
    void OpenQuickToggles() { }
    bool ClipboardHistoryAvailable => false;
    bool ClipboardWheelShortcutAvailable => false;
    bool TrySetClipboardWheelShortcut(string combo) => false;
    void RetryClipboardWheelShortcut() { }
    void OpenClipboardWheel() { }
    bool RecentFilesShortcutAvailable => false;
    bool TrySetRecentFilesShortcut(string combo) => false;
    void RetryRecentFilesShortcut() { }
    void OpenRecentFiles() { }
    bool JustDeletedShortcutAvailable => false;
    bool TrySetJustDeletedShortcut(string combo) => false;
    void RetryJustDeletedShortcut() { }
    void OpenJustDeleted() { }
    bool JustClosedShortcutAvailable => false;
    bool TrySetJustClosedShortcut(string combo) => false;
    void RetryJustClosedShortcut() { }
    void OpenJustClosed() { }
    bool TextWheelShortcutAvailable => false;
    bool TrySetTextWheelShortcut(string combo) => false;
    void RetryTextWheelShortcut() { }
    void OpenTextWheel() { }
    bool InputLockShortcutAvailable => false;
    bool InputLockActive => false;
    string? TextSnippetsProblem => null;
    bool TrySaveTextSnippets(TextSnippet[] snippets)
    {
        Update(settings => settings.TextSnippets = snippets);
        return true;
    }
    bool TrySetInputLockShortcut(string combo) => false;
    void RetryInputLockShortcut() { }
    void TryInputLock() { }
    IReadOnlySet<string> ResetShortcutCycles(IReadOnlyList<string> pendingDefaults) => new HashSet<string>();
    void OpenTextReminders() { }
    string? ContextMenuProblem => null;
    string? PasteAsFileProblem => null;
    string? PeekShortcutProblem => null;
    string? ResortAfterRenameProblem => null;
    IReadOnlyList<MacroStepOption> MacroOptions => [];
    string? MacroStatus(ShortcutMacro macro) => null;
    string? SaveMacro(ShortcutMacro macro) => "Custom shortcuts are unavailable in this build.";
    void DeleteMacro(Guid id) { }
    bool TrySetWheelShortcut(string combo)
    {
        Update(settings => settings.WheelShortcut = combo);
        return true;
    }
    /// <summary>The Store version: the Microsoft Store handles updates, so the update switches are hidden.</summary>
    bool StoreManagedUpdates => false;
    bool CanUpdate => false;
    bool CanSetAutomaticInstall => false;
    bool CanRate => false;
    bool CanSwitchToStore => false;
    bool CanShowPremiumTools => false;
    bool HasSupportSite => false;
    /// <summary>Every option DocuFlow has, for the Wheel page (built by the app from the live registry).</summary>
    IReadOnlyList<WheelCategory> WheelCatalog => [];
    void UpdateButtonClicked() { }
    /// <summary>"Rate" in the Store version (the Store's own rating window); "Star on GitHub" otherwise.</summary>
    string RateButtonText => "Rate";
    string RateHint => "A quick rating helps other people find DocuFlow.";
    void RateClicked() { }
    /// <summary>The upgrade guide, opened because the user's actions reached the free limit.</summary>
    void ShowActionsUpgrade() { }
    void ShowAboutUpgrade() { }
    /// <summary>About › Switch to the Microsoft Store version.</summary>
    void SwitchToStore() { }
    /// <summary>Opens the help form on the website ("help", "bug"), with DocuFlow's version filled in.</summary>
    void OpenSupport(string topic, string from, string? details = null) { }
    /// <summary>Versions and the last problems in the log, for pasting into a report.</summary>
    string SupportDetails() => "";
}

public sealed class SettingsViewModel : ObservableObject
{
    private readonly ISettingsHost _host;

    public SettingsViewModel(ISettingsHost host)
    {
        _host = host;
        PreviewWheelCommand = new RelayCommand(host.PreviewWheel);
        ShowOnboardingCommand = new RelayCommand(host.ShowOnboarding);
        OpenLogsCommand = new RelayCommand(() => host.OpenPath(host.LogsPath));
        OpenSettingsFileCommand = new RelayCommand(() => host.OpenPath(Path.GetDirectoryName(host.SettingsPath)!));
        OpenLicenseCommand = new RelayCommand(() => { if (host.LicensePath is { } p) host.OpenPath(p); }, () => host.LicensePath is not null);
        ResetCommand = new RelayCommand(() => { host.ResetSettings(); RaiseAll(); });
        UpdateCommand = new RelayCommand(host.UpdateButtonClicked);
        RateCommand = new RelayCommand(host.RateClicked);
    }

    private AppSettings S => _host.Settings;

    public bool OfferTextSnippets
    {
        get => S.OfferTextSnippets;
        set { if (value != S.OfferTextSnippets) Set(s => s.OfferTextSnippets = value, nameof(OfferTextSnippets)); }
    }
    public string? TextSnippetsProblem => _host.TextSnippetsProblem;
    internal IReadOnlyList<TextSnippet> TextSnippets => S.TextSnippets;
    internal bool TrySaveTextSnippets(TextSnippet[] snippets)
    {
        if (!_host.TrySaveTextSnippets(snippets)) return false;
        Raise(nameof(TextSnippets));
        return true;
    }
    public void RefreshTextSnippetsStatus() => Raise(nameof(TextSnippetsProblem));

    internal IReadOnlySet<string> ResetShortcutCycles(IReadOnlyList<string> pendingDefaults)
    {
        var reset = _host.ResetShortcutCycles(pendingDefaults);
        RaiseAll();
        return reset;
    }

    public bool MacrosAvailable => ShortcutMacro.IsAvailable;
    public bool MacrosPlanned => !MacrosAvailable;
    internal IReadOnlyList<ShortcutMacro> ShortcutMacros => S.ShortcutMacros;
    internal IReadOnlyList<MacroStepOption> MacroOptions => _host.MacroOptions;
    internal string? MacroStatus(ShortcutMacro macro) => _host.MacroStatus(macro);
    internal string? SaveMacro(ShortcutMacro macro) => _host.SaveMacro(macro);
    internal void DeleteMacro(Guid id) => _host.DeleteMacro(id);

    private void Set(Action<AppSettings> change, params string[] related)
    {
        _host.Update(change);
        foreach (var r in related) Raise(r);
    }

    // ---- General
    public bool SteadyClicksEnabled { get => _host.SteadyClicksEnabled; set { _host.SteadyClicksEnabled = value; Raise(); } }
    public bool LaunchAtStartup { get => _host.LaunchAtStartup; set { _host.LaunchAtStartup = value; Raise(); } }
    public bool ShowCompletionNotifications { get => S.ShowCompletionNotifications; set => Set(s => s.ShowCompletionNotifications = value, nameof(ShowCompletionNotifications)); }
    public bool RevealWhenDone { get => S.RevealWhenDone; set => Set(s => s.RevealWhenDone = value, nameof(RevealWhenDone)); }

    // ---- Appearance
    public bool ThemeSystem { get => S.Theme == AppTheme.System; set { if (value) SetTheme(AppTheme.System); } }
    public bool ThemeLight { get => S.Theme == AppTheme.Light; set { if (value) SetTheme(AppTheme.Light); } }
    public bool ThemeDark { get => S.Theme == AppTheme.Dark; set { if (value) SetTheme(AppTheme.Dark); } }
    private void SetTheme(AppTheme t) => Set(s => s.Theme = t, nameof(ThemeSystem), nameof(ThemeLight), nameof(ThemeDark), nameof(AccentFallbackVisible));
    public void RefreshTheme()
    {
        Raise(nameof(ThemeSystem));
        Raise(nameof(ThemeLight));
        Raise(nameof(ThemeDark));
        Raise(nameof(AccentFallbackVisible));
    }

    public bool GlassLook { get => S.GlassLook; set => Set(s => s.GlassLook = value, nameof(GlassLook)); }
    public bool UseWindowsAccent { get => S.UseWindowsAccent; set => Set(s => s.UseWindowsAccent = value, nameof(UseWindowsAccent), nameof(AccentFallbackVisible)); }
    public bool AccentFallbackVisible => S.UseWindowsAccent && _host.AccentFallbackActive;

    public bool SizeSmall { get => S.WheelSize == WheelSize.Small; set { if (value) SetSize(WheelSize.Small); } }
    public bool SizeCompact { get => S.WheelSize == WheelSize.Compact; set { if (value) SetSize(WheelSize.Compact); } }
    public bool SizeStandard { get => S.WheelSize == WheelSize.Standard; set { if (value) SetSize(WheelSize.Standard); } }
    public bool SizeLarge { get => S.WheelSize == WheelSize.Large; set { if (value) SetSize(WheelSize.Large); } }
    private void SetSize(WheelSize size) => Set(s => s.WheelSize = size, nameof(SizeSmall), nameof(SizeCompact), nameof(SizeStandard), nameof(SizeLarge));

    // ---- Shortcuts
    public bool TriggerShift { get => S.TriggerKey == TriggerKey.Shift; set { if (value) SetTrigger(TriggerKey.Shift); } }
    public bool TriggerCtrl { get => S.TriggerKey == TriggerKey.Ctrl; set { if (value) SetTrigger(TriggerKey.Ctrl); } }
    public string TriggerName => S.TriggerKey == TriggerKey.Ctrl ? "Ctrl" : "Shift";
    public bool KeyboardShortcut
    {
        get => S.KeyboardShortcut;
        set
        {
            Set(s => s.KeyboardShortcut = value, nameof(KeyboardShortcut));
            RefreshKeyboardShortcut();
            RefreshDockShortcut();
            RefreshScenesShortcut();
            RefreshMediaWheelShortcut();
        }
    }
    public bool KeyboardShortcutReady => S.KeyboardShortcut && !_host.Paused && _host.KeyboardShortcutAvailable;
    public bool CanRetryWheelShortcut => S.KeyboardShortcut && !_host.Paused && !KeyboardShortcutReady;
    public string KeysWheelStatus => CanRetryWheelShortcut
        ? "Windows couldn’t register this shortcut. Retry or choose a different one."
        : _host.Paused && KeyboardShortcut ? "Paused. Resume DocuFlow to use this key."
        : KeyboardShortcut ? "Select the shortcut to change it." : "Off. You can still change the saved shortcut.";
    public string KeyboardShortcutHint => !KeyboardShortcut
        ? "Turn this on to open the wheel with a shortcut. You can change the combination while it’s off."
        : _host.Paused
            ? "DocuFlow is paused. Resume from the notification area to use the shortcut. You can change the keys here."
        : KeyboardShortcutReady
            ? "Select files in File Explorer, on the desktop or in VS Code, then press the shortcut to open the wheel. Select the shortcut button to change it."
            : "Windows couldn't register this shortcut. Choose a different combination or retry.";
    public string KeyboardShortcutGuide => !KeyboardShortcut
        ? "The keyboard shortcut is off."
        : _host.Paused
            ? "The keyboard shortcut is paused."
        : KeyboardShortcutReady
            ? "Open the wheel for selected files. Click the centre to switch modes."
            : "This shortcut is unavailable. Retry or choose a different combination above.";
    /// <summary>"Ctrl + Alt + Space", or the combination the user picked.</summary>
    public string WheelShortcutText => KeyCombo.Display(S.WheelShortcut);
    public bool WheelShortcutIsDefault => S.WheelShortcut == KeyCombo.DefaultWheel;
    public bool TrySetWheelShortcut(string combo)
    {
        if (!_host.TrySetWheelShortcut(combo)) return false;
        Raise(nameof(WheelShortcutText));
        Raise(nameof(WheelShortcutIsDefault));
        RefreshKeyboardShortcut();
        RefreshDockShortcut();
        RefreshScenesShortcut();
        RefreshMediaWheelShortcut();
        return true;
    }
    internal void RetryWheelShortcut()
    {
        _host.RetryWheelShortcut();
        RefreshKeyboardShortcut();
    }
    public void RefreshKeyboardShortcut()
    {
        Raise(nameof(KeyboardShortcutReady));
        Raise(nameof(CanRetryWheelShortcut));
        Raise(nameof(KeysWheelStatus));
        Raise(nameof(KeyboardShortcutHint));
        Raise(nameof(KeyboardShortcutGuide));
        Raise(nameof(UseFileUnderPointerHint));
        Raise(nameof(UseClipboardHint));
        Raise(nameof(PasteAsFileProblem));
        Raise(nameof(HasPasteAsFileProblem));
    }

    public IReadOnlyList<DockPin> DockPins => S.DockPins;
    public bool CanOpenDock => S.DockPins.Length != 0 && !_host.Paused;
    internal void OpenDock() => _host.OpenDock();
    internal void LaunchDockPin(DockPin pin) => _host.LaunchDockPin(pin);
    internal string? SaveDockSetup(DockPin[] pins, string? shortcut)
    {
        var problem = _host.SaveDockSetup(pins, shortcut);
        if (problem is not null) return problem;
        Raise(nameof(DockPins));
        Raise(nameof(DockShortcutEnabled));
        Raise(nameof(DockShortcutText));
        RefreshDockShortcut();
        RefreshScenesShortcut();
        RefreshMediaWheelShortcut();
        return null;
    }
    internal string SavedDockShortcut => S.DockShortcut;
    internal void SetDockPins(DockPin[] pins)
    {
        Set(s => s.DockPins = pins, nameof(DockPins));
        RefreshDockShortcut();
        RefreshScenesShortcut();
        RefreshMediaWheelShortcut();
    }

    public bool DockShortcutEnabled
    {
        get => S.DockShortcutEnabled;
        set
        {
            Set(s => s.DockShortcutEnabled = value, nameof(DockShortcutEnabled));
            RefreshDockShortcut();
            RefreshScenesShortcut();
            RefreshMediaWheelShortcut();
        }
    }
    public string DockShortcutText => KeyCombo.Display(S.DockShortcut);
    internal bool DockShortcutIsDefault => S.DockShortcut == KeyCombo.DefaultDock;
    public bool DockShortcutReady => DockShortcutEnabled && CanOpenDock && _host.DockShortcutAvailable;
    public bool CanRetryDockShortcut => DockShortcutEnabled && CanOpenDock && !DockShortcutReady;
    public string DockStatusLabel => !DockShortcutEnabled ? "Shortcut off" : S.DockPins.Length == 0 ? "No pins" :
        _host.Paused ? "Paused" : DockShortcutReady ? "Ready" : "Shortcut unavailable";
    public string DockKeyLabel => DockShortcutEnabled ? DockShortcutText : "Off";
    public string DockKeyAction => DockShortcutEnabled ? "Turn off" : "Turn on";
    public string DockKeyDescription => LauncherKeyDescription(DockShortcutEnabled);
    public string DockShortcutStatus => !DockShortcutEnabled ? "Off. You can still open Dock from its settings page."
        : S.DockPins.Length == 0 ? "Pin an item in Dock to activate the shortcut."
        : _host.Paused ? "Paused. Resume DocuFlow to use this shortcut."
        : CanRetryDockShortcut ? "This shortcut is in use or unavailable. Retry or choose another."
        : $"Press {DockShortcutText} to open your pins.";

    internal bool TrySetDockShortcut(string combo)
    {
        if (!_host.TrySetDockShortcut(combo)) return false;
        Raise(nameof(DockShortcutText));
        RefreshDockShortcut();
        RefreshScenesShortcut();
        RefreshMediaWheelShortcut();
        return true;
    }

    internal void RetryDockShortcut()
    {
        _host.RetryDockShortcut();
        RefreshDockShortcut();
    }

    public void RefreshDockShortcut()
    {
        Raise(nameof(CanOpenDock));
        Raise(nameof(DockShortcutReady));
        Raise(nameof(CanRetryDockShortcut));
        Raise(nameof(DockShortcutStatus));
        Raise(nameof(DockStatusLabel));
        Raise(nameof(DockKeyLabel));
        Raise(nameof(DockKeyAction));
        Raise(nameof(DockKeyDescription));
    }

    public IReadOnlyList<WorkspaceScene> SavedScenes => S.Scenes;
    public bool CanOpenScenes => S.Scenes.Length > 0 && !_host.Paused && !_host.SceneIsRunning;
    internal void OpenScenesPicker() => _host.OpenScenesPicker();
    internal void RunScene(Guid id) => _host.RunScene(id);
    internal string SavedScenesShortcut => S.ScenesShortcut;
    internal string? SaveScenesSetup(WorkspaceScene[] scenes, bool changeKey = false, string? shortcut = null)
    {
        var problem = _host.SaveScenesSetup(scenes, changeKey, shortcut);
        if (problem is not null) return problem;
        Raise(nameof(SavedScenes));
        Raise(nameof(ScenesShortcutEnabled));
        Raise(nameof(ScenesShortcutText));
        RefreshScenesShortcut();
        RefreshDockShortcut();
        RefreshMediaWheelShortcut();
        RefreshQuickTogglesShortcut();
        RefreshClipboardWheelShortcut();
        RefreshRecentFilesShortcut();
        RefreshJustDeletedShortcut();
        RefreshJustClosedShortcut();
        RefreshTextWheelShortcut();
        RefreshInputLockShortcut();
        return null;
    }

    public bool ScenesShortcutEnabled
    {
        get => S.ScenesShortcutEnabled;
        set
        {
            Set(s => s.ScenesShortcutEnabled = value, nameof(ScenesShortcutEnabled));
            RefreshScenesShortcut();
            RefreshDockShortcut();
            RefreshMediaWheelShortcut();
        }
    }

    public string ScenesShortcutText => KeyCombo.Display(S.ScenesShortcut);
    internal bool ScenesShortcutIsDefault => S.ScenesShortcut == KeyCombo.DefaultScenes;
    public bool ScenesShortcutReady => ScenesShortcutEnabled && !_host.Paused && _host.ScenesShortcutAvailable;
    public bool CanRetryScenesShortcut => ScenesShortcutEnabled && S.Scenes.Length > 0 && !_host.Paused && !ScenesShortcutReady;
    public string ScenesStatusLabel => !ScenesShortcutEnabled ? "Shortcut off" : S.Scenes.Length == 0 ? "No scenes" :
        _host.SceneIsRunning ? "Opening" : _host.Paused ? "Paused" : ScenesShortcutReady ? "Ready" : "Shortcut unavailable";
    public string ScenesKeyLabel => ScenesShortcutEnabled ? ScenesShortcutText : "Off";
    public string ScenesKeyAction => ScenesShortcutEnabled ? "Turn off" : "Turn on";
    public string ScenesKeyDescription => LauncherKeyDescription(ScenesShortcutEnabled);

    private static string LauncherKeyDescription(bool enabled) => enabled
        ? "Click the shortcut to change it. Use a key combination or a mouse side button."
        : "Click Turn on to use the saved shortcut, or click Off to choose a new one.";

    public string ScenesShortcutStatus => _host.SceneIsRunning ? "Opening a scene…"
        : S.Scenes.Length == 0 ? "Save a scene to activate its shortcut."
        : _host.Paused ? "Paused. Resume DocuFlow to open a scene."
        : !ScenesShortcutEnabled ? "Off. You can still run a scene from Settings."
        : CanRetryScenesShortcut ? "This shortcut is in use or unavailable. Retry or choose another."
        : $"Press {ScenesShortcutText} to choose a scene.";

    internal bool TrySetScenesShortcut(string combo)
    {
        if (!_host.TrySetScenesShortcut(combo)) return false;
        Raise(nameof(ScenesShortcutText));
        RefreshScenesShortcut();
        RefreshDockShortcut();
        RefreshMediaWheelShortcut();
        return true;
    }

    internal void RetryScenesShortcut()
    {
        _host.RetryScenesShortcut();
        RefreshScenesShortcut();
    }

    public void RefreshScenesShortcut()
    {
        Raise(nameof(CanOpenScenes));
        Raise(nameof(ScenesShortcutReady));
        Raise(nameof(CanRetryScenesShortcut));
        Raise(nameof(ScenesShortcutStatus));
        Raise(nameof(ScenesStatusLabel));
        Raise(nameof(ScenesKeyLabel));
        Raise(nameof(ScenesKeyAction));
        Raise(nameof(ScenesKeyDescription));
    }

    public bool CanOpenMediaWheel => !_host.Paused;
    internal void OpenMediaWheel() => _host.OpenMediaWheel();

    public bool MediaWheelShortcutEnabled
    {
        get => S.MediaWheelShortcutEnabled;
        set
        {
            Set(s => s.MediaWheelShortcutEnabled = value, nameof(MediaWheelShortcutEnabled));
            RefreshMediaWheelShortcut();
            RefreshDockShortcut();
            RefreshScenesShortcut();
        }
    }

    public string MediaWheelShortcutText => KeyCombo.Display(S.MediaWheelShortcut);
    internal bool MediaWheelShortcutIsDefault => S.MediaWheelShortcut == KeyCombo.DefaultMediaWheel;
    public bool MediaWheelShortcutReady => MediaWheelShortcutEnabled && CanOpenMediaWheel && _host.MediaWheelShortcutAvailable;
    public bool CanRetryMediaWheelShortcut => MediaWheelShortcutEnabled && CanOpenMediaWheel && !MediaWheelShortcutReady;
    public string MediaWheelShortcutStatus => !CanOpenMediaWheel ? "Paused. Resume DocuFlow to open the Media wheel."
        : !MediaWheelShortcutEnabled ? "Shortcut off. You can still open the Media wheel from Wheels."
        : CanRetryMediaWheelShortcut ? "This shortcut is in use or unavailable. Retry or choose another."
        : $"Press {MediaWheelShortcutText} to open the Media wheel.";

    internal bool TrySetMediaWheelShortcut(string combo)
    {
        if (!_host.TrySetMediaWheelShortcut(combo)) return false;
        Raise(nameof(MediaWheelShortcutText));
        RefreshMediaWheelShortcut();
        RefreshDockShortcut();
        RefreshScenesShortcut();
        return true;
    }

    internal void RetryMediaWheelShortcut()
    {
        _host.RetryMediaWheelShortcut();
        RefreshMediaWheelShortcut();
    }

    public void RefreshMediaWheelShortcut()
    {
        Raise(nameof(CanOpenMediaWheel));
        Raise(nameof(MediaWheelShortcutReady));
        Raise(nameof(CanRetryMediaWheelShortcut));
        Raise(nameof(MediaWheelShortcutStatus));
        RefreshQuickTogglesShortcut();
    }

    public bool CanOpenQuickToggles => !_host.Paused;
    internal void OpenQuickToggles() => _host.OpenQuickToggles();

    public bool QuickTogglesShortcutEnabled
    {
        get => S.QuickTogglesShortcutEnabled;
        set
        {
            Set(s => s.QuickTogglesShortcutEnabled = value, nameof(QuickTogglesShortcutEnabled));
            RefreshDockShortcut();
            RefreshScenesShortcut();
            RefreshMediaWheelShortcut();
        }
    }

    public string QuickTogglesShortcutText => KeyCombo.Display(S.QuickTogglesShortcut);
    internal bool QuickTogglesShortcutIsDefault => S.QuickTogglesShortcut == KeyCombo.DefaultQuickToggles;
    public bool QuickTogglesShortcutReady => QuickTogglesShortcutEnabled && CanOpenQuickToggles && _host.QuickTogglesShortcutAvailable;
    public bool CanRetryQuickTogglesShortcut => QuickTogglesShortcutEnabled && CanOpenQuickToggles && !QuickTogglesShortcutReady;
    public string QuickTogglesShortcutStatus => !CanOpenQuickToggles ? "Paused. Resume DocuFlow to open Quick toggles."
        : !QuickTogglesShortcutEnabled ? "Shortcut off. You can still open Quick toggles from Wheels."
        : CanRetryQuickTogglesShortcut ? "This shortcut is in use or unavailable. Retry or choose another."
        : $"Press {QuickTogglesShortcutText} to open Quick toggles.";

    internal bool TrySetQuickTogglesShortcut(string combo)
    {
        if (!_host.TrySetQuickTogglesShortcut(combo)) return false;
        Raise(nameof(QuickTogglesShortcutText));
        RefreshDockShortcut();
        RefreshScenesShortcut();
        RefreshMediaWheelShortcut();
        return true;
    }

    internal void RetryQuickTogglesShortcut()
    {
        _host.RetryQuickTogglesShortcut();
        RefreshQuickTogglesShortcut();
    }

    private void RefreshQuickTogglesShortcut()
    {
        Raise(nameof(CanOpenQuickToggles));
        Raise(nameof(QuickTogglesShortcutReady));
        Raise(nameof(CanRetryQuickTogglesShortcut));
        Raise(nameof(QuickTogglesShortcutStatus));
        RefreshClipboardWheelShortcut();
    }

    public bool CanOpenClipboardWheel => !_host.Paused;
    internal void OpenClipboardWheel() => _host.OpenClipboardWheel();

    public bool ClipboardHistoryEnabled
    {
        get => S.ClipboardHistoryEnabled;
        set
        {
            Set(s => s.ClipboardHistoryEnabled = value, nameof(ClipboardHistoryEnabled));
            RefreshDockShortcut();
            RefreshScenesShortcut();
            RefreshMediaWheelShortcut();
        }
    }

    public bool ClipboardWheelShortcutEnabled
    {
        get => S.ClipboardWheelShortcutEnabled;
        set
        {
            Set(s => s.ClipboardWheelShortcutEnabled = value, nameof(ClipboardWheelShortcutEnabled));
            RefreshDockShortcut();
            RefreshScenesShortcut();
            RefreshMediaWheelShortcut();
        }
    }

    public string ClipboardWheelShortcutText => KeyCombo.Display(S.ClipboardWheelShortcut);
    internal bool ClipboardWheelShortcutIsDefault => S.ClipboardWheelShortcut == KeyCombo.DefaultClipboardWheel;
    public bool ClipboardWheelShortcutReady => ClipboardHistoryEnabled && ClipboardWheelShortcutEnabled && CanOpenClipboardWheel && _host.ClipboardWheelShortcutAvailable;
    public bool CanRetryClipboardWheelShortcut => ClipboardHistoryEnabled && ClipboardWheelShortcutEnabled && CanOpenClipboardWheel && !ClipboardWheelShortcutReady;
    public string ClipboardWheelShortcutStatus => !ClipboardHistoryEnabled ? "Turn on clipboard history in Wheels to use this shortcut."
        : !CanOpenClipboardWheel ? "Paused. Resume DocuFlow to open the Clipboard wheel."
        : !_host.ClipboardHistoryAvailable ? "Clipboard history is unavailable. Open the wheel to retry."
        : !ClipboardWheelShortcutEnabled ? "Shortcut off. You can still open the Clipboard wheel from Wheels."
        : CanRetryClipboardWheelShortcut ? "This shortcut is in use or unavailable. Retry or choose another."
        : $"Press {ClipboardWheelShortcutText} to open the Clipboard wheel.";

    internal bool TrySetClipboardWheelShortcut(string combo)
    {
        if (!_host.TrySetClipboardWheelShortcut(combo)) return false;
        Raise(nameof(ClipboardWheelShortcutText));
        RefreshDockShortcut();
        RefreshScenesShortcut();
        RefreshMediaWheelShortcut();
        return true;
    }

    internal void RetryClipboardWheelShortcut()
    {
        _host.RetryClipboardWheelShortcut();
        RefreshClipboardWheelShortcut();
    }

    public void RefreshClipboardWheelShortcut()
    {
        Raise(nameof(ClipboardHistoryEnabled));
        Raise(nameof(CanOpenClipboardWheel));
        Raise(nameof(ClipboardWheelShortcutReady));
        Raise(nameof(CanRetryClipboardWheelShortcut));
        Raise(nameof(ClipboardWheelShortcutStatus));
        RefreshRecentFilesShortcut();
    }

    public bool CanOpenRecentFiles => !_host.Paused;
    internal void OpenRecentFiles() => _host.OpenRecentFiles();

    public bool RecentFilesShortcutEnabled
    {
        get => S.RecentFilesShortcutEnabled;
        set
        {
            Set(s => s.RecentFilesShortcutEnabled = value, nameof(RecentFilesShortcutEnabled));
            RefreshDockShortcut();
            RefreshScenesShortcut();
            RefreshMediaWheelShortcut();
        }
    }

    public string RecentFilesShortcutText => KeyCombo.Display(S.RecentFilesShortcut);
    internal bool RecentFilesShortcutIsDefault => S.RecentFilesShortcut == KeyCombo.DefaultRecentFiles;
    public bool RecentFilesShortcutReady => RecentFilesShortcutEnabled && CanOpenRecentFiles && _host.RecentFilesShortcutAvailable;
    public bool CanRetryRecentFilesShortcut => RecentFilesShortcutEnabled && CanOpenRecentFiles && !RecentFilesShortcutReady;
    public string RecentFilesShortcutStatus => !CanOpenRecentFiles ? "Paused. Resume DocuFlow to open Recent files."
        : !RecentFilesShortcutEnabled ? "Shortcut off. You can still open Recent files from Wheels."
        : CanRetryRecentFilesShortcut ? "This shortcut is in use or unavailable. Retry or choose another."
        : $"Press {RecentFilesShortcutText} to open Recent files.";

    internal bool TrySetRecentFilesShortcut(string combo)
    {
        if (!_host.TrySetRecentFilesShortcut(combo)) return false;
        Raise(nameof(RecentFilesShortcutText));
        RefreshDockShortcut();
        RefreshScenesShortcut();
        RefreshMediaWheelShortcut();
        return true;
    }

    internal void RetryRecentFilesShortcut()
    {
        _host.RetryRecentFilesShortcut();
        RefreshRecentFilesShortcut();
    }

    private void RefreshRecentFilesShortcut()
    {
        Raise(nameof(CanOpenRecentFiles));
        Raise(nameof(RecentFilesShortcutReady));
        Raise(nameof(CanRetryRecentFilesShortcut));
        Raise(nameof(RecentFilesShortcutStatus));
        RefreshJustDeletedShortcut();
    }

    public bool CanOpenJustDeleted => !_host.Paused;
    internal void OpenJustDeleted() => _host.OpenJustDeleted();

    public bool JustDeletedShortcutEnabled
    {
        get => S.JustDeletedShortcutEnabled;
        set
        {
            Set(s => s.JustDeletedShortcutEnabled = value, nameof(JustDeletedShortcutEnabled));
            RefreshDockShortcut();
            RefreshScenesShortcut();
            RefreshMediaWheelShortcut();
        }
    }

    public string JustDeletedShortcutText => KeyCombo.Display(S.JustDeletedShortcut);
    internal bool JustDeletedShortcutIsDefault => S.JustDeletedShortcut == KeyCombo.DefaultJustDeleted;
    public bool JustDeletedShortcutReady => JustDeletedShortcutEnabled && CanOpenJustDeleted && _host.JustDeletedShortcutAvailable;
    public bool CanRetryJustDeletedShortcut => JustDeletedShortcutEnabled && CanOpenJustDeleted && !JustDeletedShortcutReady;
    public string JustDeletedShortcutStatus => !CanOpenJustDeleted ? "Paused. Resume DocuFlow to open Just deleted."
        : !JustDeletedShortcutEnabled ? "Shortcut off. You can still open Just deleted from Wheels."
        : CanRetryJustDeletedShortcut ? "This shortcut is in use or unavailable. Retry or choose another."
        : $"Press {JustDeletedShortcutText} to open Just deleted.";

    internal bool TrySetJustDeletedShortcut(string combo)
    {
        if (!_host.TrySetJustDeletedShortcut(combo)) return false;
        Raise(nameof(JustDeletedShortcutText));
        RefreshDockShortcut();
        RefreshScenesShortcut();
        RefreshMediaWheelShortcut();
        return true;
    }

    internal void RetryJustDeletedShortcut()
    {
        _host.RetryJustDeletedShortcut();
        RefreshJustDeletedShortcut();
    }

    private void RefreshJustDeletedShortcut()
    {
        Raise(nameof(CanOpenJustDeleted));
        Raise(nameof(JustDeletedShortcutReady));
        Raise(nameof(CanRetryJustDeletedShortcut));
        Raise(nameof(JustDeletedShortcutStatus));
        RefreshJustClosedShortcut();
    }

    public bool CanOpenJustClosed => !_host.Paused;
    internal void OpenJustClosed() => _host.OpenJustClosed();

    public bool JustClosedHistoryEnabled
    {
        get => S.JustClosedHistoryEnabled;
        set => Set(s => s.JustClosedHistoryEnabled = value, nameof(JustClosedHistoryEnabled));
    }

    public void RefreshJustClosedHistory() => Raise(nameof(JustClosedHistoryEnabled));

    public bool JustClosedShortcutEnabled
    {
        get => S.JustClosedShortcutEnabled;
        set
        {
            Set(s => s.JustClosedShortcutEnabled = value, nameof(JustClosedShortcutEnabled));
            RefreshDockShortcut();
            RefreshScenesShortcut();
            RefreshMediaWheelShortcut();
        }
    }

    public string JustClosedShortcutText => KeyCombo.Display(S.JustClosedShortcut);
    internal bool JustClosedShortcutIsDefault => S.JustClosedShortcut == KeyCombo.DefaultJustClosed;
    public bool JustClosedShortcutReady => JustClosedShortcutEnabled && CanOpenJustClosed && _host.JustClosedShortcutAvailable;
    public bool CanRetryJustClosedShortcut => JustClosedShortcutEnabled && CanOpenJustClosed && !JustClosedShortcutReady;
    public string JustClosedShortcutStatus => !CanOpenJustClosed ? "Paused. Resume DocuFlow to open Just closed."
        : !JustClosedShortcutEnabled ? "Shortcut off. You can still open Just closed from Wheels."
        : CanRetryJustClosedShortcut ? "This shortcut is in use or unavailable. Retry or choose another."
        : $"Press {JustClosedShortcutText} to open Just closed.";

    internal bool TrySetJustClosedShortcut(string combo)
    {
        if (!_host.TrySetJustClosedShortcut(combo)) return false;
        Raise(nameof(JustClosedShortcutText));
        RefreshDockShortcut();
        RefreshScenesShortcut();
        RefreshMediaWheelShortcut();
        return true;
    }

    internal void RetryJustClosedShortcut()
    {
        _host.RetryJustClosedShortcut();
        RefreshJustClosedShortcut();
    }

    private void RefreshJustClosedShortcut()
    {
        Raise(nameof(CanOpenJustClosed));
        Raise(nameof(JustClosedShortcutReady));
        Raise(nameof(CanRetryJustClosedShortcut));
        Raise(nameof(JustClosedShortcutStatus));
        RefreshTextWheelShortcut();
    }

    public bool CanOpenTextWheel => !_host.Paused;
    internal void OpenTextWheel() => _host.OpenTextWheel();
    internal void OpenTextReminders() => _host.OpenTextReminders();

    public bool TextWheelShortcutEnabled
    {
        get => S.TextWheelShortcutEnabled;
        set
        {
            Set(s => s.TextWheelShortcutEnabled = value, nameof(TextWheelShortcutEnabled));
            RefreshDockShortcut();
            RefreshScenesShortcut();
            RefreshMediaWheelShortcut();
        }
    }

    public string TextWheelShortcutText => KeyCombo.Display(S.TextWheelShortcut);
    internal bool TextWheelShortcutIsDefault => S.TextWheelShortcut == KeyCombo.DefaultTextWheel;
    public bool TextWheelShortcutReady => TextWheelShortcutEnabled && CanOpenTextWheel && _host.TextWheelShortcutAvailable;
    public bool CanRetryTextWheelShortcut => TextWheelShortcutEnabled && CanOpenTextWheel && !TextWheelShortcutReady;
    public string TextWheelShortcutStatus => !CanOpenTextWheel ? "Paused. Resume DocuFlow to open Text wheel."
        : !TextWheelShortcutEnabled ? "Shortcut off. You can still open Text wheel from Wheels."
        : CanRetryTextWheelShortcut ? "This shortcut is in use or unavailable. Retry or choose another."
        : $"Select some text and press {TextWheelShortcutText}.";

    internal bool TrySetTextWheelShortcut(string combo)
    {
        if (!_host.TrySetTextWheelShortcut(combo)) return false;
        Raise(nameof(TextWheelShortcutText));
        RefreshDockShortcut();
        RefreshScenesShortcut();
        RefreshMediaWheelShortcut();
        return true;
    }

    internal void RetryTextWheelShortcut()
    {
        _host.RetryTextWheelShortcut();
        RefreshTextWheelShortcut();
    }

    private void RefreshTextWheelShortcut()
    {
        Raise(nameof(CanOpenTextWheel));
        Raise(nameof(TextWheelShortcutReady));
        Raise(nameof(CanRetryTextWheelShortcut));
        Raise(nameof(TextWheelShortcutStatus));
    }

    public bool InputLockShortcutEnabled
    {
        get => S.InputLockShortcutEnabled;
        set
        {
            Set(s => s.InputLockShortcutEnabled = value, nameof(InputLockShortcutEnabled));
            RefreshInputLockShortcut();
        }
    }

    public bool InputLockMouse
    {
        get => S.InputLockMouse;
        set => Set(s => s.InputLockMouse = value, nameof(InputLockMouse));
    }

    internal IReadOnlyList<AppSleepRule> SleepApps => S.SleepApps;
    public bool ScreenCornersEnabled
    {
        get => S.ScreenCornersEnabled;
        set => Set(s => s.ScreenCornersEnabled = value, nameof(ScreenCornersEnabled));
    }

    public bool CornerAppEnabled
    {
        get => S.CornerAppEnabled;
        set => Set(s => s.CornerAppEnabled = value, nameof(CornerAppEnabled));
    }

    internal CornerLaunchTarget CornerApp => S.CornerApp;
    internal void SetCornerApp(CornerLaunchTarget app) => Set(s => s.CornerApp = app);
    internal CornerAssignment AssignmentFor(ScreenCorner corner) => S.AssignmentFor(corner);
    internal void SetCornerAssignment(ScreenCorner corner, CornerAssignment assignment) =>
        Set(s => s.ScreenCornerAssignments[corner] = assignment);

    internal bool IsSleepAppListed(AppSleepRule app) => SleepApps.Any(existing =>
        existing.Identity.Equals(app.Identity, StringComparison.OrdinalIgnoreCase) ||
        existing.Executable.Equals(app.Executable, StringComparison.OrdinalIgnoreCase));

    internal bool AddSleepApp(AppSleepRule app)
    {
        if (IsSleepAppListed(app)) return false;
        Set(s => s.SleepApps = [.. s.SleepApps, app], nameof(SleepApps));
        return true;
    }

    internal void RemoveSleepApp(AppSleepRule app) =>
        Set(s => s.SleepApps = s.SleepApps.Where(existing => existing != app).ToArray(), nameof(SleepApps));

    public string InputLockShortcutText => KeyCombo.Display(S.InputLockShortcut);
    internal bool InputLockShortcutIsDefault => S.InputLockShortcut == KeyCombo.DefaultInputLock;
    public bool InputLockShortcutReady => InputLockShortcutEnabled && !_host.Paused && _host.InputLockShortcutAvailable;
    public bool CanRetryInputLockShortcut => InputLockShortcutEnabled && !_host.Paused && !InputLockShortcutReady;
    public bool CanTryInputLock => InputLockShortcutReady && !_host.InputLockActive;
    public bool CanChangeInputLockMouse => !_host.InputLockActive;
    public string InputLockShortcutStatus => _host.InputLockActive ? "Locked."
        : !InputLockShortcutEnabled ? "Off. The shortcut is free for other apps."
        : _host.Paused ? "Resume DocuFlow to use Input lock."
        : CanRetryInputLockShortcut ? "This shortcut is in use or unavailable. Retry or choose another."
        : $"Ready. Press {InputLockShortcutText} to lock.";

    internal bool TrySetInputLockShortcut(string combo)
    {
        if (!_host.TrySetInputLockShortcut(combo)) return false;
        Raise(nameof(InputLockShortcutText));
        RefreshInputLockShortcut();
        return true;
    }

    internal void RetryInputLockShortcut()
    {
        _host.RetryInputLockShortcut();
        RefreshInputLockShortcut();
    }

    internal void TryInputLock() => _host.TryInputLock();

    public void RefreshInputLockShortcut()
    {
        Raise(nameof(InputLockShortcutReady));
        Raise(nameof(CanRetryInputLockShortcut));
        Raise(nameof(CanTryInputLock));
        Raise(nameof(CanChangeInputLockMouse));
        Raise(nameof(InputLockShortcutStatus));
    }
    public bool UseFileUnderPointer { get => S.UseFileUnderPointer; set => Set(s => s.UseFileUnderPointer = value, nameof(UseFileUnderPointer)); }
    public string UseFileUnderPointerHint => KeyboardShortcutReady
        ? $"With nothing selected, point at a file in File Explorer or on the desktop and press {WheelShortcutText}."
        : KeyboardShortcut && _host.Paused ? "Resume DocuFlow to use this with the wheel shortcut." : "Requires an available wheel shortcut.";
    public bool UseClipboard { get => S.UseClipboard; set => Set(s => s.UseClipboard = value, nameof(UseClipboard)); }
    public bool PasteAsFile { get => S.PasteAsFile; set => Set(s => s.PasteAsFile = value, nameof(PasteAsFile), nameof(PasteAsFileProblem), nameof(HasPasteAsFileProblem)); }
    public string? PasteAsFileProblem => _host.PasteAsFileProblem;
    public bool HasPasteAsFileProblem => !string.IsNullOrEmpty(PasteAsFileProblem);
    public bool PeekEnabled { get => S.PeekEnabled; set => Set(s => s.PeekEnabled = value, nameof(PeekEnabled), nameof(PeekShortcutStatus), nameof(PeekShortcutNotice)); }
    public string? PeekShortcutNotice => !PeekEnabled ? null
        : _host.Paused ? "Resume DocuFlow to use Peek." : _host.PeekShortcutProblem;
    public string PeekShortcutStatus => !PeekEnabled ? "Peek is off."
        : _host.Paused ? "Resume DocuFlow to use Peek." : _host.PeekShortcutProblem ?? "Select an item and press Space. Press Space again to close.";
    public void RefreshPeekShortcut()
    {
        Raise(nameof(PeekEnabled));
        Raise(nameof(PeekShortcutStatus));
        Raise(nameof(PeekShortcutNotice));
    }
    public bool ResortAfterRename
    {
        get => S.ResortAfterRename;
        set => Set(s => s.ResortAfterRename = value, nameof(ResortAfterRename), nameof(ResortAfterRenameProblem), nameof(HasResortAfterRenameProblem));
    }
    public string? ResortAfterRenameProblem => _host.ResortAfterRenameProblem;
    public bool HasResortAfterRenameProblem => !string.IsNullOrEmpty(ResortAfterRenameProblem);
    public string UseClipboardHint => !KeyboardShortcut
        ? $"Needs {WheelShortcutText} (above), which is off."
        : _host.Paused
            ? "Resume DocuFlow to use copied files or images with the wheel shortcut."
        : KeyboardShortcutReady
            ? $"With no files selected in File Explorer or on the desktop, {WheelShortcutText} can open the wheel for copied files or an image. Image results go to the current folder or Pictures."
            : "Choose an available keyboard shortcut above to use copied files or images.";
    public bool ContextMenu { get => S.ContextMenu; set => Set(s => s.ContextMenu = value, nameof(ContextMenu), nameof(ContextMenuProblem), nameof(HasContextMenuProblem)); }
    public string? ContextMenuProblem => _host.ContextMenuProblem;
    public bool HasContextMenuProblem => !string.IsNullOrEmpty(ContextMenuProblem);
    public string ContextMenuHint => DocuFlow.Windows.Shell.AppPackage.IsPackaged
        ? "Right-click selected files or folders in File Explorer and choose Open in DocuFlow."
        : "Right-click selected files or folders in File Explorer and choose Open in DocuFlow. On Windows 11, look under Show more options.";
    public bool LastUsedFirst { get => S.LastUsedFirst; set => Set(s => s.LastUsedFirst = value, nameof(LastUsedFirst)); }
    public bool ShowSizeEstimates { get => S.ShowSizeEstimates; set => Set(s => s.ShowSizeEstimates = value, nameof(ShowSizeEstimates)); }
    public bool OfferUndo { get => S.OfferUndo; set => Set(s => s.OfferUndo = value, nameof(OfferUndo)); }
    public bool KeepOpenOnCentre { get => S.KeepOpenOnCentre; set => Set(s => s.KeepOpenOnCentre = value, nameof(KeepOpenOnCentre), nameof(CentreReleaseHint)); }
    public string CentreReleaseHint => S.KeepOpenOnCentre ? "Keep the wheel open: click an option, or outside to close" : "Cancel without doing anything";
    private void SetTrigger(TriggerKey k) => Set(s => s.TriggerKey = k, nameof(TriggerShift), nameof(TriggerCtrl), nameof(TriggerName));

    // ---- Conversions
    public bool OutputBeside { get => S.OutputLocation == OutputLocation.BesideOriginal; set { if (value) Set(s => s.OutputLocation = OutputLocation.BesideOriginal, nameof(OutputBeside), nameof(OutputToFolder)); } }
    public bool OutputToFolder { get => S.OutputLocation == OutputLocation.Folder; set { if (value && HasOutputFolder) Set(s => s.OutputLocation = OutputLocation.Folder, nameof(OutputBeside), nameof(OutputToFolder)); } }
    public string OutputFolderText => HasOutputFolder ? S.OutputFolder! : "No folder chosen";
    public bool HasOutputFolder => !string.IsNullOrWhiteSpace(S.OutputFolder);

    public void ChooseOutputFolder(string folder) =>
        Set(s => { s.OutputFolder = folder; s.OutputLocation = OutputLocation.Folder; },
            nameof(OutputFolderText), nameof(HasOutputFolder), nameof(OutputBeside), nameof(OutputToFolder));

    public bool Quality75 { get => S.JpegQuality == 75; set { if (value) SetQuality(75); } }
    public bool Quality85 { get => S.JpegQuality == 85; set { if (value) SetQuality(85); } }
    public bool Quality92 { get => S.JpegQuality == 92; set { if (value) SetQuality(92); } }
    public bool Quality100 { get => S.JpegQuality == 100; set { if (value) SetQuality(100); } }
    public string JpgQualityHint => S.JpegQuality is 75 or 85 or 92 or 100
        ? "Default quality for new JPG images."
        : $"Current custom quality: {S.JpegQuality}. Choose a preset to replace it.";
    private void SetQuality(int q) => Set(s => s.JpegQuality = q, nameof(Quality75), nameof(Quality85), nameof(Quality92), nameof(Quality100), nameof(JpgQualityHint));

    public IReadOnlyList<CapabilityRow> Capabilities => ConversionCapabilities.Rows;

    // ---- Advanced
    public bool ExtendedDragDetection { get => S.ExtendedDragDetection; set => Set(s => s.ExtendedDragDetection = value, nameof(ExtendedDragDetection)); }
    public bool DetailedLogging { get => S.DetailedLogging; set => Set(s => s.DetailedLogging = value, nameof(DetailedLogging)); }
    public bool WorkOnlyInExplorer { get => S.WorkOnlyInExplorer; set => Set(s => s.WorkOnlyInExplorer = value, nameof(WorkOnlyInExplorer)); }
    public bool ShowPremiumTools { get => S.ShowPremiumTools; set => Set(s => s.ShowPremiumTools = value, nameof(ShowPremiumTools)); }

    // ---- Your actions (the first two are free; more with the Store version's upgrade)
    /// <summary>This version has no upgrade: it's in the Microsoft Store version.</summary>
    public bool Licensed => false;
    public IReadOnlyList<CustomAction> CustomActions => S.CustomActions;
    public void SetCustomActions(IEnumerable<CustomAction> actions) => _host.Update(s => s.CustomActions = actions.Select(a => a.Clone()).ToArray());
    /// <summary>Adding past the free actions: the upgrade guide, saying so.</summary>
    public void ShowActionsUpgrade() => _host.ShowActionsUpgrade();
    public void OpenSupport(string topic, string from, string? details = null) => _host.OpenSupport(topic, from, details);
    public void OpenEditor() => _host.OpenEditor();
    public string SupportDetails() => _host.SupportDetails();
    public void SwitchToStore() => _host.SwitchToStore();
    public string SettingsPath => _host.SettingsPath;
    public string LogsPath => _host.LogsPath;

    // ---- Wheel (customization)
    public IReadOnlyList<WheelCategory> WheelCatalog => _host.WheelCatalog;
    public IReadOnlySet<string> HiddenOptions => new HashSet<string>(S.HiddenOptions, StringComparer.Ordinal);

    public IReadOnlyList<string> OptionOrder => S.OptionOrder;

    public void SetWheel(IEnumerable<string> hidden, IEnumerable<string> order) =>
        Set(s => { s.HiddenOptions = hidden.ToArray(); s.OptionOrder = order.ToArray(); }, nameof(HiddenCount));

    public int HiddenCount => S.HiddenOptions.Length;

    // ---- About
    public string VersionText => _host.VersionText;
    public void Quit() => _host.Quit();
    public bool CanShowAboutUpgrade => _host.CanShowPremiumTools;
    public void ShowAboutUpgrade() => _host.ShowAboutUpgrade();
    public string AboutUpgradeHint => CanShowAboutUpgrade
        ? "See upgrade options and ways to support development."
        : "Planned. See upgrade options and ways to support development.";
    public Visibility UpdateSwitchesVisibility => _host.CanUpdate && !_host.StoreManagedUpdates ? Visibility.Visible : Visibility.Collapsed;
    public bool CanSetAutomaticInstall => _host.CanSetAutomaticInstall;
    public string AutomaticInstallHint => _host.CanSetAutomaticInstall
        ? "Install verified updates when DocuFlow is idle. Turn this off to choose when to install."
        : _host.StoreManagedUpdates
            ? "The Microsoft Store manages automatic updates for this edition."
            : "Automatic installation is available in the installed desktop edition with an update channel.";
    public bool RateEnabled => _host.CanRate;
    public Visibility StoreSwitchVisibility => _host.CanSwitchToStore ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PremiumToolsVisibility => _host.CanShowPremiumTools ? Visibility.Visible : Visibility.Collapsed;
    public bool HasSupportSite => _host.HasSupportSite;
    public string AboutHelpHint => HasSupportSite
        ? "Open the support form for a question, bug, or purchase issue. Copy diagnostic details to include in your report."
        : "Copy your version and recent errors for a report. The support form isn’t configured for this build.";
    public bool CheckForUpdates { get => S.CheckForUpdates; set => Set(s => s.CheckForUpdates = value, nameof(CheckForUpdates)); }
    public bool AutoInstallUpdates
    {
        get => CanSetAutomaticInstall && S.AutoInstallUpdates;
        set
        {
            if (CanSetAutomaticInstall) Set(s => s.AutoInstallUpdates = value, nameof(AutoInstallUpdates));
        }
    }
    public string UpdateStatusText => _host.UpdateStatusText;
    public string UpdateButtonText => _host.CanUpdate ? _host.UpdateButtonText : "Open Store";
    public bool UpdateButtonEnabled => _host.CanUpdate && !_host.UpdateBusy;
    public RelayCommand UpdateCommand { get; }

    /// <summary>Called by the app when an update check or download changes state.</summary>
    public void RefreshUpdates()
    {
        Raise(nameof(UpdateStatusText));
        Raise(nameof(UpdateButtonText));
        Raise(nameof(UpdateButtonEnabled));
    }

    public RelayCommand RateCommand { get; }
    public string RateButtonText => _host.RateButtonText;
    public string RateHint => _host.RateHint;
    public RelayCommand PreviewWheelCommand { get; }
    public RelayCommand ShowOnboardingCommand { get; }
    public RelayCommand OpenLogsCommand { get; }
    public RelayCommand OpenSettingsFileCommand { get; }
    public RelayCommand OpenLicenseCommand { get; }
    public RelayCommand ResetCommand { get; }

    /// <summary>Refreshes values that can change outside the window (e.g. accent fallback after a system theme change).</summary>
    public void Refresh() => RaiseAll();
}

public sealed record CapabilityRow(string Category, string Detail);
