using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using DocuFlow.Conversion.Documents;
using DocuFlow.Conversion.Imaging;
using DocuFlow.Conversion.Media;
using DocuFlow.Conversion.Pdf;
using DocuFlow.Core;
using DocuFlow.Infrastructure;
using DocuFlow.Infrastructure.Updates;
using DocuFlow.Jobs;
using DocuFlow.Tools;
using DocuFlow.Tools.Metadata;
using DocuFlow.UI;
using DocuFlow.UI.Editor;
using DocuFlow.UI.Onboarding;
using DocuFlow.UI.Settings;
using DocuFlow.UI.Toasts;
using DocuFlow.UI.Tray;
using DocuFlow.UI.Wheel;
using DocuFlow.Windows.DragDrop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

/// <summary>Composition root and lifecycle. DocuFlow lives in the notification area; it has no main window.</summary>
public partial class App : Application, ISettingsHost, ITrayCommands
{
    private readonly AppPaths _paths = new();
    private SingleInstance? _instance;
    private SettingsStore _store = null!;
    private SteadyClicks _steadyClicks = null!;
    private AppSettings _settings = new();
    private OperationRegistry _registry = null!;
    private MessageWindow? _messages;
    private SystemTheme? _systemTheme;
    private ContextMenu? _contextMenu;
    private TrayIcon? _tray;
    private DragSessionDetector? _detector;
    private InteractionController? _interaction;
    private ShellIntegration _shell = null!;
    private ToastManager _toasts = null!;
    private SettingsWindow? _settingsWindow;
    private EditorWorkspaceWindow? _editorWorkspace;
    private OnboardingWindow? _onboarding;
    private DispatcherTimer? _saveDebounce;
    private UpdateManager? _updates;
    private JobQueue? _jobs;
    private readonly InputBroker _inputs = new();
    private IShortcut? _hotkey;
    private SettingsViewModel? _settingsVm;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string[] args = e.Args;

        ThemeManager.Current.Initialize(this);

        // Design-review renders run alongside a live instance and never touch settings or the screen.
        int film = Array.IndexOf(args, "--render-film");
        if (film >= 0)
        {
            string dir = film + 1 < args.Length ? args[film + 1] : Path.Combine(Environment.CurrentDirectory, "film-assets");
            int code;
            try { code = FilmAssets.Run(dir, BuildRegistry()); }
            catch (Exception ex) { Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "error.txt"), ex.ToString()); code = 1; }
            Shutdown(code);
            return;
        }

        int store = Array.IndexOf(args, "--render-store");
        if (store >= 0)
        {
            string dir = store + 1 < args.Length ? args[store + 1] : Path.Combine(Environment.CurrentDirectory, "store-art");
            int code;
            try { code = StoreArt.Run(dir, BuildRegistry()); }
            catch (Exception ex) { Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "error.txt"), ex.ToString()); code = 1; }
            Shutdown(code);
            return;
        }

        int frames = Array.IndexOf(args, "--render-guide-frames");
        if (frames >= 0)
        {
            string dir = frames + 1 < args.Length ? args[frames + 1] : Path.Combine(Environment.CurrentDirectory, "guide-frames");
            int code;
            try { code = GuideExport.Frames(dir, BuildRegistry()); }
            catch (Exception ex) { Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "error.txt"), ex.ToString()); code = 1; }
            Shutdown(code);
            return;
        }

        int guide = Array.IndexOf(args, "--render-guide");
        if (guide >= 0)
        {
            string dir = guide + 1 < args.Length ? args[guide + 1] : Path.Combine(Environment.CurrentDirectory, "guide");
            int code;
            try { code = GuideExport.Run(dir, BuildRegistry()); }
            catch (Exception ex) { Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "error.txt"), ex.ToString()); code = 1; }
            Shutdown(code);
            return;
        }

        int github = Array.IndexOf(args, "--render-github");
        if (github >= 0 && github + 1 < args.Length)
        {
            int code;
            try { code = UiReview.RunGitHub(args[github + 1], BuildRegistry()); }
            catch (Exception ex) { Directory.CreateDirectory(args[github + 1]); File.WriteAllText(Path.Combine(args[github + 1], "error.txt"), ex.ToString()); code = 1; }
            Shutdown(code);
            return;
        }

        int render = Array.IndexOf(args, "--render-ui");
        if (render >= 0)
        {
            string dir = render + 1 < args.Length ? args[render + 1] : Path.Combine(Environment.CurrentDirectory, "ui-review");
            ThemeManager.Current.Apply(AppTheme.Light, false, false);
            int code;
            try { code = UiReview.Run(dir, BuildRegistry()); }
            catch (Exception ex) { Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "error.txt"), ex.ToString()); code = 1; }
            Shutdown(code);
            return;
        }

        bool explorerCommand = args.Contains(ContextMenu.StartupArgument);
        _instance = new SingleInstance(AppPackage.FamilyName);
        if (!_instance.IsFirst)
        {
            if (!explorerCommand) _instance.SignalFirstInstance(); // the running copy opens Settings
            Shutdown(0);
            return;
        }

        Log.Initialize(_paths.LogsDirectory);
        _store = new SettingsStore(_paths.SettingsFile);
        _settings = _store.Load();
        _steadyClicks = new SteadyClicks(_paths.LocalDirectory);
        if (_steadyClicks.Enabled)
        {
            try { _steadyClicks.SetEnabled(true); }
            catch (Exception ex) { Log.Error("Could not reapply Steady clicks", ex); }
        }
        Log.Detailed = _settings.DetailedLogging;
        DocuFlow.Windows.Diagnostics.Sink = Log.Info;
        Log.Info($"DocuFlow {VersionText} starting | {Environment.OSVersion} | .NET {Environment.Version}");

        DispatcherUnhandledException += (_, ex) =>
        {
            Log.Error("Unhandled UI exception", ex.Exception);
            ex.Handled = true; // keep the tray app alive; the failure is logged locally
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log.Error("Unhandled exception", ex.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, ex) => { Log.Error("Unobserved task exception", ex.Exception); ex.SetObserved(); };

        ApplyAppearance();

        ClipboardCaptures.Folder = Path.Combine(_paths.LocalDirectory, "Clipboard");
        _macroProvider = new MacroProvider(() => _registry);
        _registry = BuildRegistry(new FileActionsProvider(() => _settings.RecentFolders, RememberFolder), () => _settings.CustomActions,
            () => CanShowPremiumTools && _settings.ShowPremiumTools, ShortcutMacro.IsAvailable ? _macroProvider : null);
        _jobs = new JobQueue(_registry, maxConcurrentJobs: 2);
        var jobs = _jobs;
        jobs.JobStarted += OnRecentJobStarted;
        _shell = new ShellIntegration(Dispatcher) { FloatHandler = ShowShelf };
        _toasts = new ToastManager { NotifyOnCompletion = () => _settings.ShowCompletionNotifications, ReportProblem = job => OpenSupport("bug", "error", JobDetails(job)) };

        _messages = new MessageWindow();
        _systemTheme = new SystemTheme(_messages);
        _systemTheme.Changed += () => Dispatcher.BeginInvoke(ApplyAppearance);

        _detector = new DragSessionDetector();
        _detector.InputAllowed = AutomaticInputAllowed;
        _detector.Start();
        DocuFlow.UI.Onboarding.InternalDrag.Starting = () => _detector?.ArmInternal();
        ApplyInteractionSettings();

        var wheel = new RadialWheel();
        wheel.Prewarm();
        RegisterInputs();
        _interaction = new InteractionController(wheel, _detector, _registry, jobs, _toasts, () => _settings, CreateContext, _shell, _inputs.AskAsync);
        _interaction.JobFinished += (_, outputs) => { if (outputs.Count > 0) OnSuccessfulJob(); };
        _interaction.RememberChoice = (key, slot) => Update(s => s.LastUsed[key] = slot);

        var iconStream = GetResourceStream(new Uri("pack://application:,,,/DocuFlow.UI;component/Assets/docuflow-logo.ico"))!.Stream;
        using (var ms = new MemoryStream()) { iconStream.CopyTo(ms); _tray = new TrayIcon(_messages, ms.ToArray(), TrayTooltip); }
        _tray.Invoked += pt => ShowTrayMenu(pt);
        _tray.ContextMenuRequested += pt => ShowTrayMenu(pt);
        _tray.Show();

        if (AppPackage.IsPackaged) StartStoreUpdates();
        else if (Distribution.GitHubOwner is { } owner && Distribution.GitHubRepository is { } repository)
        {
            _updates = new UpdateManager(new UpdateService(owner, repository), _toasts, () => _settings, Update,
                () => _instance?.ReleaseOwnership(), Quit, IsInUse);
            _updates.Changed += () => _settingsVm?.RefreshUpdates();
            _updates.Start();
        }

        ApplyAppSleepRules(refreshInputs: false);
        ApplyScreenCorners();
        TryApplyHotkey(_settings.KeyboardShortcut, _settings.WheelShortcut);
        RetryDockShortcut();
        RetryScenesShortcut();
        RetryMediaWheelShortcut();
        RetryQuickTogglesShortcut();
        ApplyClipboardHistory();
        RetryClipboardWheelShortcut();
        RetryRecentFilesShortcut();
        RetryJustDeletedShortcut();
        ApplyClosedHistory();
        RetryJustClosedShortcut();
        RetryTextWheelShortcut();
        RetryInputLockShortcut();
        LoadTextReminders();
        RegisterSavedMacros();
        ApplyPasteAsFileShortcut();
        ApplyPeekShortcut();
        ApplyTextSnippets();
        ApplyRenameResort();
        ApplyContextMenu();
        _instance.ListenForActivation(() => Dispatcher.BeginInvoke(() => OpenSettings()));

        // The silent installer relaunches with --updated after an in-app update.
        bool updated = args.Contains("--updated");
        bool background = explorerCommand || args.Contains("--background") || updated || AppPackage.LaunchedAtSignIn;
        if (updated)
            _toasts.ShowMessage(ToastKind.Success, "DocuFlow updated", $"You're now on version {UpdateManager.Current}. Your settings were kept.", ScreenInfo.CursorPosition);
        else if (!_sleeping && !_settings.OnboardingCompleted && !background) ShowOnboarding();
        else if (!_sleeping && !background)
            _toasts.ShowMessage(ToastKind.Info, "DocuFlow is running",
                $"Drag files and tap {TriggerKeyName}. Find DocuFlow in the notification area.", ScreenInfo.CursorPosition);

        Log.Info("Ready");
    }

    /// <param name="showPremium">Show the Store version's Premium tools with a crown (Settings › General › Show Premium tools).</param>
    private static OperationRegistry BuildRegistry(FileActionsProvider? actions = null, Func<IReadOnlyList<CustomAction>>? customActions = null,
        Func<bool>? showPremium = null, MacroProvider? macros = null) =>
        new([new ImageConversionProvider(), new PdfProvider(), new PdfToolsProvider(), new DocumentProvider(), new MediaFoundationProvider(), new MediaEditingProvider(),
             new ImageToolsProvider(), new ImageTextProvider(), new ArchiveProvider(), new MetadataProvider(), actions ?? new FileActionsProvider(),
             new CustomActionsProvider(customActions ?? (() => [])), new PrintProvider(), new PremiumPreviewProvider(showPremium ?? (() => false)),
             .. macros is null ? Array.Empty<IOperationProvider>() : new IOperationProvider[] { macros }],
            licensed: () => false, showLocked: showPremium ?? (() => false));

    private OperationContext CreateContext() => new()
    {
        Output = new OutputOptions(_settings.OutputLocation, _settings.OutputFolder),
        JpegQuality = _settings.JpegQuality,
        Shell = _shell,
    };

    private string TrayTooltip => Paused ? "DocuFlow (paused)"
        : _sleeping ? "DocuFlow (sleeping in this app)" : $"DocuFlow · drag files and tap {TriggerKeyName}";

    private void ApplyAppearance()
    {
        ThemeManager.Current.Apply(_settings.Theme, _settings.UseWindowsAccent, glassLook: _settings.GlassLook);
    }

    private void ApplyInteractionSettings()
    {
        if (_detector is null) return;
        _detector.SetTriggerKey(_settings.TriggerKey == TriggerKey.Ctrl);
        _detector.SetExtendedDetection(_settings.ExtendedDragDetection);
        _detector.ExplorerOnly = _settings.WorkOnlyInExplorer;
    }

    private void ShowTrayMenu(DocuFlow.Windows.Interop.Win32.POINT anchor) => new TrayFlyout(this).ShowAt(anchor);

    // ------------------------------------------------------------------ ITrayCommands

    public bool Paused
    {
        get => _manualPause;
        set
        {
            if (_detector is null || Paused == value) return;
            _manualPause = value;
            if (value) _sceneRun?.Cancel();
            ApplyClipboardHistory();
            ApplyClosedHistory();
            RefreshInputAvailability();
            _tray?.SetTooltip(TrayTooltip);
            Log.Info(value ? "Paused" : "Resumed");
            if (!InputsSuspended && _settings.KeyboardShortcut && !KeyboardShortcutAvailable)
                _toasts?.ShowAction(ToastKind.Info, "Wheel shortcut unavailable",
                    $"Windows couldn't reclaim {ShortcutName}. You can retry or choose different keys in Shortcuts.",
                    "Open Shortcuts", () => OpenSettings("Shortcuts"), ScreenInfo.CursorPosition);
        }
    }

    public string TriggerKeyName => _settings.TriggerKey == TriggerKey.Ctrl ? "Ctrl" : "Shift";

    public void OpenSettings(string? page = null)
    {
        if (_settingsWindow is null)
        {
            _settingsVm = new SettingsViewModel(this);
            _settingsWindow = new SettingsWindow(_settingsVm);
            _settingsWindow.Closed += (_, _) => { _settingsWindow = null; _settingsVm = null; };
            _settingsWindow.Show();
        }
        if (page is not null) _settingsWindow.ShowPage(page);
        if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
    }

    public void OpenEditor()
    {
        if (_editorWorkspace is { } existing)
        {
            if (existing.WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(existing);
            existing.Activate();
            return;
        }

        var workspace = new EditorWorkspaceWindow(() => OpenSupport("feature", "editor"));
        workspace.Closed += (_, _) => _editorWorkspace = null;
        _editorWorkspace = workspace;
        ShowInFront(workspace);
    }

    public void ShowOnboarding()
    {
        if (_onboarding is not null) { _onboarding.Activate(); return; }
        var assets = new GuideAssets(_registry);
        _onboarding = new OnboardingWindow(TriggerKeyName, assets, Path.Combine(_paths.LocalDirectory, "Guide"));
        _onboarding.Completed += () => Update(s => s.OnboardingCompleted = true);
        _onboarding.ShowResultRequested += path => _shell.Reveal([path]);
        void OnJob(IReadOnlyList<string> sources, IReadOnlyList<string> outputs) => _onboarding?.OnJobFinished(sources, outputs);
        if (_interaction is not null) _interaction.JobFinished += OnJob;
        _onboarding.Closed += (_, _) =>
        {
            if (_interaction is not null) _interaction.JobFinished -= OnJob;
            assets.Dispose();
            _onboarding = null;
        };
        _onboarding.Show();
        _onboarding.Activate();
    }

    public async void Quit()
    {
        if (_editorWorkspace is { } editor)
        {
            var dialog = editor.OwnedWindows.OfType<Window>().FirstOrDefault(window => window.IsVisible);
            if (dialog is not null)
            {
                dialog.Activate();
                return;
            }
            editor.Close();
            if (_editorWorkspace is not null) return;
        }
        StopTextSnippets();
        if (_snippetPaste is { } paste) await paste;
        Log.Info("Exiting");
        Shutdown(0);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        StopTextSnippets();
        CloseScreenCorners();
        _foregroundApps?.Dispose();
        EndInputLock();
        _inputLockHotkey?.Dispose();
        _saveDebounce?.Stop();
        _updates?.Stop();
        if (_store is not null && _instance?.IsFirst == true) SaveNow();
        _hotkey?.Dispose();
        ReleaseDockShortcut();
        CloseDock();
        _scenesHotkey?.Dispose();
        _scenesHotkey = null;
        CloseScenesPicker();
        ReleaseMediaWheelShortcut();
        CloseMediaWheel();
        ReleaseQuickTogglesShortcut();
        CloseQuickToggles();
        _stayAwake.Dispose();
        ReleaseClipboardWheelShortcut();
        CloseClipboardWheel();
        ReleaseRecentFilesShortcut();
        CloseRecentFiles();
        ReleaseJustDeletedShortcut();
        CloseJustDeleted();
        ReleaseJustClosedShortcut();
        CloseJustClosed();
        ReleaseTextWheelShortcut();
        CloseTextWheel();
        _textReminderTimer?.Stop();
        StopClosedHistory();
        _clipboardHistory?.Dispose();
        _sceneRun?.Cancel();
        ReleaseMacros();
        _pasteAsFileShortcut?.Dispose();
        _peekShortcut?.Dispose();
        ClosePeek();
        _renameResort?.Dispose();
        _contextMenu?.Dispose();
        _interaction?.Dispose();
        _detector?.Dispose();
        _tray?.Dispose();
        _systemTheme?.Dispose();
        _messages?.Dispose();
        _instance?.Dispose();
        Log.Shutdown();
        base.OnExit(e);
    }

    // ------------------------------------------------------------------ ISettingsHost

    AppSettings ISettingsHost.Settings => _settings;

    public void Update(Action<AppSettings> change)
    {
        var before = _settings.Clone();
        change(_settings);
        _settings.Normalize();
        if (!before.SleepApps.SequenceEqual(_settings.SleepApps)) ApplyAppSleepRules();
        if (CornerSettingsChanged(before, _settings)) ApplyScreenCorners();

        if (before.Theme != _settings.Theme || before.GlassLook != _settings.GlassLook ||
            before.UseWindowsAccent != _settings.UseWindowsAccent)
            ApplyAppearance();
        bool shortcutChanged = before.KeyboardShortcut != _settings.KeyboardShortcut || before.WheelShortcut != _settings.WheelShortcut;
        if (shortcutChanged && !TryApplyHotkey(_settings.KeyboardShortcut, _settings.WheelShortcut))
            _settings.WheelShortcut = before.WheelShortcut;
        if (!before.DockPins.SequenceEqual(_settings.DockPins))
            CloseDock();
        if (!before.Scenes.SequenceEqual(_settings.Scenes)) CloseScenesPicker();
        bool dockChanged = before.DockShortcutEnabled != _settings.DockShortcutEnabled || before.DockPins.Length != _settings.DockPins.Length;
        bool scenesChanged = before.ScenesShortcutEnabled != _settings.ScenesShortcutEnabled || before.Scenes.Length != _settings.Scenes.Length;
        bool mediaShortcutChanged = before.MediaWheelShortcutEnabled != _settings.MediaWheelShortcutEnabled;
        bool quickTogglesChanged = before.QuickTogglesShortcutEnabled != _settings.QuickTogglesShortcutEnabled;
        bool clipboardChanged = before.ClipboardHistoryEnabled != _settings.ClipboardHistoryEnabled ||
            before.ClipboardWheelShortcutEnabled != _settings.ClipboardWheelShortcutEnabled;
        bool recentChanged = before.RecentFilesShortcutEnabled != _settings.RecentFilesShortcutEnabled;
        bool deletedChanged = before.JustDeletedShortcutEnabled != _settings.JustDeletedShortcutEnabled;
        bool closedChanged = before.JustClosedShortcutEnabled != _settings.JustClosedShortcutEnabled;
        bool textChanged = before.TextWheelShortcutEnabled != _settings.TextWheelShortcutEnabled;
        bool inputLockChanged = before.InputLockShortcutEnabled != _settings.InputLockShortcutEnabled;
        if (inputLockChanged && !_settings.InputLockShortcutEnabled) EndInputLock();
        if (textChanged)
        {
            if (!_settings.TextWheelShortcutEnabled) CloseTextWheel();
            RetryTextWheelShortcut();
        }
        if (before.JustClosedHistoryEnabled != _settings.JustClosedHistoryEnabled)
        {
            if (!_settings.JustClosedHistoryEnabled) CloseJustClosed();
            ApplyClosedHistory();
        }
        if (closedChanged) RetryJustClosedShortcut();
        if (deletedChanged) RetryJustDeletedShortcut();
        if (recentChanged) RetryRecentFilesShortcut();
        if (before.ClipboardHistoryEnabled != _settings.ClipboardHistoryEnabled) ApplyClipboardHistory();
        if (clipboardChanged) RetryClipboardWheelShortcut();
        if (quickTogglesChanged) RetryQuickTogglesShortcut();
        if (mediaShortcutChanged) RetryMediaWheelShortcut();
        if (scenesChanged)
        {
            RetryScenesShortcut();
            RetryDockShortcut();
        }
        else if (shortcutChanged || dockChanged || mediaShortcutChanged || quickTogglesChanged || clipboardChanged || recentChanged || deletedChanged || closedChanged || textChanged)
        {
            RetryDockShortcut();
            RetryScenesShortcut();
        }
        if (!mediaShortcutChanged && (shortcutChanged || dockChanged || scenesChanged || quickTogglesChanged || clipboardChanged || recentChanged || deletedChanged || closedChanged || textChanged)) RetryMediaWheelShortcut();
        if (!quickTogglesChanged && (shortcutChanged || dockChanged || scenesChanged || mediaShortcutChanged || clipboardChanged || recentChanged || deletedChanged || closedChanged || textChanged)) RetryQuickTogglesShortcut();
        if (!clipboardChanged && (shortcutChanged || dockChanged || scenesChanged || mediaShortcutChanged || quickTogglesChanged || recentChanged || deletedChanged || closedChanged || textChanged)) RetryClipboardWheelShortcut();
        if (!recentChanged && (shortcutChanged || dockChanged || scenesChanged || mediaShortcutChanged || quickTogglesChanged || clipboardChanged || deletedChanged || closedChanged || textChanged)) RetryRecentFilesShortcut();
        if (!deletedChanged && (shortcutChanged || dockChanged || scenesChanged || mediaShortcutChanged || quickTogglesChanged || clipboardChanged || recentChanged || closedChanged || textChanged)) RetryJustDeletedShortcut();
        if (!closedChanged && (shortcutChanged || dockChanged || scenesChanged || mediaShortcutChanged || quickTogglesChanged || clipboardChanged || recentChanged || deletedChanged || textChanged)) RetryJustClosedShortcut();
        if (!textChanged && (shortcutChanged || dockChanged || scenesChanged || mediaShortcutChanged || quickTogglesChanged || clipboardChanged || recentChanged || deletedChanged || closedChanged)) RetryTextWheelShortcut();
        if (inputLockChanged || shortcutChanged || dockChanged || scenesChanged || mediaShortcutChanged || quickTogglesChanged ||
            clipboardChanged || recentChanged || deletedChanged || closedChanged || textChanged) RetryInputLockShortcut();
        if (before.PasteAsFile != _settings.PasteAsFile)
            ApplyPasteAsFileShortcut();
        if (before.PeekEnabled != _settings.PeekEnabled) ApplyPeekShortcut();
        if (before.OfferTextSnippets != _settings.OfferTextSnippets || !before.TextSnippets.SequenceEqual(_settings.TextSnippets))
            ApplyTextSnippets();
        if (before.ResortAfterRename != _settings.ResortAfterRename) ApplyRenameResort();
        if (before.ContextMenu != _settings.ContextMenu)
        {
            if (AppPackage.IsPackaged) SaveNow();
            ApplyContextMenu();
        }
        if (before.TriggerKey != _settings.TriggerKey || before.ExtendedDragDetection != _settings.ExtendedDragDetection || before.WorkOnlyInExplorer != _settings.WorkOnlyInExplorer)
        {
            ApplyInteractionSettings();
            _tray?.SetTooltip(TrayTooltip);
        }
        Log.Detailed = _settings.DetailedLogging;
        ScheduleSave();
    }

    public bool SteadyClicksEnabled
    {
        get => _steadyClicks.Enabled;
        set => TrySetSteadyClicks(value);
    }

    private bool TrySetSteadyClicks(bool enabled)
    {
        try
        {
            _steadyClicks.SetEnabled(enabled);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("Could not change Steady clicks", ex);
            MessageBox.Show(_settingsWindow!, $"Windows could not change the drag settings.\n\n{ex.Message}",
                "Steady clicks", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    public bool LaunchAtStartup
    {
        get { try { return StartupRegistration.IsEnabled; } catch { return false; } }
        set
        {
            try { StartupRegistration.Set(value); Log.Info($"Launch at sign-in {(value ? "on" : "off")}"); }
            catch (Exception ex) { Log.Error("Could not change startup registration", ex); }
        }
    }

    public bool AccentFallbackActive => ThemeManager.Current.AccentFallbackActive;

    public IEnumerable<(string Category, string Detail)> Capabilities => _registry.Providers.SelectMany(p => p.DescribeCapabilities());

    public string VersionText =>
        $"Version {Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev"}";

    public string SettingsPath => _paths.SettingsFile;
    public string LogsPath => _paths.LogsDirectory;

    public string? LicensePath
    {
        get
        {
            string p = Path.Combine(AppContext.BaseDirectory, "LICENSE.txt");
            return File.Exists(p) ? p : null;
        }
    }

    public void PreviewWheel() => _interaction?.Preview();

    public void OpenPath(string path)
    {
        try
        {
            if (Directory.Exists(path) || File.Exists(path))
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            else if (Path.GetDirectoryName(path) is { } dir && Directory.Exists(dir))
                Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Error($"Could not open {path}", ex); }
    }

    public void ResetSettings()
    {
        if (!TrySetSteadyClicks(false)) return;
        var defaults = new AppSettings { OnboardingCompleted = _settings.OnboardingCompleted };
        if (!ShortcutMacro.IsAvailable) defaults.ShortcutMacros = _settings.ShortcutMacros;
        EndInputLock();
        _inputLockHotkey?.Dispose();
        _inputLockHotkey = null;
        ReleaseMacros();
        ReleaseDockShortcut();
        _scenesHotkey?.Dispose();
        _scenesHotkey = null;
        ReleaseMediaWheelShortcut();
        ReleaseQuickTogglesShortcut();
        ReleaseClipboardWheelShortcut();
        ReleaseRecentFilesShortcut();
        ReleaseJustDeletedShortcut();
        ReleaseJustClosedShortcut();
        ReleaseTextWheelShortcut();
        bool keptShortcut = !TryApplyHotkey(defaults.KeyboardShortcut, defaults.WheelShortcut) && KeyboardShortcutAvailable;
        if (keptShortcut)
            defaults.WheelShortcut = _settings.WheelShortcut;
        _settings = defaults;
        ApplyAppSleepRules();
        ApplyScreenCorners();
        CloseDock();
        RetryDockShortcut();
        CloseScenesPicker();
        CloseMediaWheel();
        CloseQuickToggles();
        CloseRecentFiles();
        CloseJustDeleted();
        CloseJustClosed();
        CloseTextWheel();
        StopClosedHistory();
        _recentOutputs.Clear();
        ApplyClipboardHistory();
        _sceneRun?.Cancel();
        RetryScenesShortcut();
        ApplyPasteAsFileShortcut();
        ApplyPeekShortcut();
        ApplyTextSnippets();
        ApplyRenameResort();
        ApplyContextMenu();
        ApplyAppearance();
        ApplyInteractionSettings();
        Log.Detailed = false;
        SaveNow();
        Log.Info("Settings reset to defaults");
        if (keptShortcut)
            _toasts?.ShowMessage(ToastKind.Info, "Kept your keyboard shortcut",
                $"{KeyCombo.Display(KeyCombo.DefaultWheel)} is unavailable. {ShortcutName} is still active.", ScreenInfo.CursorPosition);
    }

    // ------------------------------------------------------------------ Updates (Settings → About and the tray menu)

    public string UpdateStatusText
    {
        get
        {
            if (AppPackage.IsPackaged) return $"You have version {UpdateManager.Current}. The Microsoft Store keeps DocuFlow up to date.";
            if (_updates is null) return $"You have version {UpdateManager.Current}. No update channel is configured for this build.";
            string last = _settings.LastUpdateCheck is { } t ? $" · checked {Ago(t)}" : "";
            return _updates.State switch
            {
                UpdateState.Checking => "Checking GitHub for a newer version…",
                UpdateState.Ready when _updates.Available is { } r =>
                    $"DocuFlow {r.Version} is downloaded and installs by itself the next time you're not using DocuFlow.",
                UpdateState.Available or UpdateState.Downloading or UpdateState.Installing when _updates.Available is { } r =>
                    UpdateManager.IsInstalled ? $"DocuFlow {r.Version} is available. Installing takes a few seconds and keeps your settings."
                                              : $"DocuFlow {r.Version} is available. This is the portable copy, so download it from GitHub.",
                UpdateState.Failed => $"{_updates.Error}{last}",
                _ when _settings.LastUpdateCheck is null => $"You have version {UpdateManager.Current}. Not checked yet.",
                _ => $"You're up to date (version {UpdateManager.Current}){last}",
            };
        }
    }

    public string UpdateButtonText => AppPackage.IsPackaged ? "Open Store" : _updates?.State switch
    {
        UpdateState.Checking => "Checking…",
        UpdateState.Downloading => "Downloading…",
        UpdateState.Installing => "Installing…",
        UpdateState.Available => UpdateManager.IsInstalled ? "Install update" : "Download",
        UpdateState.Ready => "Install now",
        _ => "Check now",
    };

    public bool UpdateBusy => _updates?.State is UpdateState.Checking or UpdateState.Downloading or UpdateState.Installing;

    /// <summary>The Store version has no updater of its own: these open the Store's Downloads page.</summary>
    public bool StoreManagedUpdates => AppPackage.IsPackaged;
    public bool CanUpdate => StoreManagedUpdates || _updates is not null;
    public bool CanSetAutomaticInstall => _updates is not null && UpdateManager.IsInstalled;

    public void UpdateButtonClicked()
    {
        if (AppPackage.IsPackaged) { UpdateManager.OpenUrl("ms-windows-store://downloadsandupdates"); return; }
        if (_updates is null) return;
        if (_updates.State is UpdateState.Available or UpdateState.Ready) _ = _updates.InstallAsync();
        else _ = _updates.CheckAsync(manual: true);
    }

    private IReadOnlyList<DocuFlow.UI.Settings.WheelCategory>? _wheelCatalog;
    public IReadOnlyList<DocuFlow.UI.Settings.WheelCategory> WheelCatalog => _wheelCatalog ??= WheelCatalogBuilder.Build(_registry);

    public bool UpdateAvailable => _updates?.Available is not null;

    public string UpdateMenuText => _updates?.Available is { } r
        ? $"{(UpdateManager.IsInstalled ? "Install" : "Download")} DocuFlow {r.Version}"
        : "Check for updates";

    public void UpdateMenuClicked() => UpdateButtonClicked();

    /// <summary>
    /// DocuFlow is in use: the wheel is open, something is converting, or one of its windows (Settings, editor,
    /// guide, Float shelf, a picker…) is open. Automatic updates wait for none of these to be true.
    /// </summary>
    private bool IsInUse()
    {
        if (_interaction?.IsActive == true || (_jobs?.ActiveJobs ?? 0) > 0 || _runningMacros.Count > 0 || SceneIsRunning ||
            _restoreDeletedInProgress || _openingClosedTarget || _textDialogOpen || _textWheel is not null || _snippetPaste is not null) return true;
        foreach (Window w in Windows)
            if (w.IsVisible && w is not ToastWindow && w is not RadialWheel) return true;
        return false;
    }

    private static string Ago(DateTimeOffset t)
    {
        var d = DateTimeOffset.UtcNow - t;
        if (d < TimeSpan.FromMinutes(1)) return "just now";
        if (d < TimeSpan.FromHours(1)) return $"{(int)d.TotalMinutes} min ago";
        if (d < TimeSpan.FromDays(1)) return $"{(int)d.TotalHours} h ago";
        return t.ToLocalTime().ToString("d MMM");
    }

    private void ScheduleSave()
    {
        _saveDebounce ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _saveDebounce.Tick -= OnSaveTick;
        _saveDebounce.Tick += OnSaveTick;
        _saveDebounce.Stop();
        _saveDebounce.Start();
    }

    private void OnSaveTick(object? sender, EventArgs e)
    {
        _saveDebounce?.Stop();
        SaveNow();
    }

    private void SaveNow()
    {
        try { _store.Save(_settings); }
        catch (Exception ex) { Log.Error("Could not save settings", ex); }
    }
}
