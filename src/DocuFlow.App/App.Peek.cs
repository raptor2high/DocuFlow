using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using DocuFlow.Infrastructure;
using DocuFlow.UI;
using DocuFlow.UI.Peek;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;
using Microsoft.Win32;

namespace DocuFlow.App;

public partial class App
{
    private ExplorerPeekShortcut? _peekShortcut;
    private PeekWindow? _peekWindow;
    private Task<IReadOnlyList<PeekItem>>? _peekLookup;
    private int _peekVersion;
    private bool _peekOpening;
    public string? PeekShortcutProblem { get; private set; }

    private void ApplyPeekShortcut()
    {
        PeekShortcutProblem = null;
        if (InputsSuspended || !_settings.PeekEnabled)
        {
            ClosePeek();
            _peekShortcut?.Dispose();
            _peekShortcut = null;
        }
        else if (_peekShortcut is null)
        {
            var shortcut = new ExplorerPeekShortcut(Dispatcher, OnPeekShortcut);
            if (shortcut.Start()) _peekShortcut = shortcut;
            else
            {
                shortcut.Dispose();
                PeekShortcutProblem = "Windows couldn’t start the Peek shortcut. Turn Peek off and back on to retry.";
            }
        }
        _settingsVm?.RefreshPeekShortcut();
    }

    private async void OnPeekShortcut(ExplorerPeekShortcut.Request request)
    {
        if (!AutomaticInputAllowed() || _peekShortcut is null || !_settings.PeekEnabled || _textDialogOpen ||
            _interaction?.IsActive == true || _detector?.IsArmed == true || !ExplorerSelection.IsPeekFocusCurrent(request))
            return;
        if (_peekWindow is not null || _peekOpening) { ClosePeek(); return; }
        if (_peekLookup is { IsCompleted: false }) return;
        int version = ++_peekVersion;
        _peekOpening = true;
        try
        {
            var lookup = Task.Run(() => ExplorerSelection.ReadPeekItemsAsync(request));
            _peekLookup = lookup;
            var items = await lookup.WaitAsync(TimeSpan.FromMilliseconds(800));
            if (items.Count == 0 || version != _peekVersion || !AutomaticInputAllowed() || !_settings.PeekEnabled ||
                !ExplorerSelection.IsPeekFocusCurrent(request)) return;
            var origin = ThemeManager.Current.AnimationsSuppressed ? null :
                await ExplorerSelection.FindPeekOriginAsync(request, items[0], items.Count == 1);
            if (version != _peekVersion || !AutomaticInputAllowed() || !_settings.PeekEnabled || !ExplorerSelection.IsPeekFocusCurrent(request)) return;
            ShowPeek(items, origin, request.Window);
        }
        catch (TimeoutException) { }
        finally { if (version == _peekVersion) _peekOpening = false; }
    }

    private void ShowPeek(IReadOnlyList<PeekItem> items, Win32.POINT? origin, IntPtr sourceWindow)
    {
        if (items.Count == 0 || Paused || !_settings.PeekEnabled) return;
        CloseDock();
        CloseScenesPicker();
        CloseMediaWheel();
        CloseQuickToggles();
        CloseClipboardWheel();
        CloseRecentFiles();
        CloseJustDeleted();
        CloseJustClosed();
        CloseTextWheel();
        var window = new PeekWindow(items, OpenPeekItem, RevealPeekItem, _shell.SetClipboardText, SavePeekNote);
        _peekWindow = window;
        window.Closed += (_, _) => { if (_peekWindow == window) _peekWindow = null; };
        window.Open(origin, sourceWindow);
    }

    private static bool OpenPeekItem(PeekItem item)
    {
        try
        {
            var start = new ProcessStartInfo { UseShellExecute = true };
            if (item.IsKnownSystemItem)
            {
                start.FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                start.ArgumentList.Add("shell:" + item.Path);
            }
            else
            {
                if (!Path.IsPathFullyQualified(item.Path)) return false;
                start.FileName = item.Path;
                start.Verb = "open";
            }
            using var launched = Process.Start(start);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return false;
        }
    }

    private static bool RevealPeekItem(PeekItem item)
    {
        try { return Path.IsPathFullyQualified(item.Path) && ShellIntegration.RevealFile(item.Path); }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    private static bool SavePeekNote(PeekItem item, Window owner)
    {
        var editor = new Window
        {
            Title = "Note · " + item.Name, Width = 480, Height = 290, Owner = owner, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        editor.SetResourceReference(Control.BackgroundProperty, "Orbit.SurfaceBase");
        var body = new DockPanel { Margin = new Thickness(16) };
        editor.Content = body;
        var save = new Button { Content = "Save note…", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        save.SetResourceReference(FrameworkElement.StyleProperty, "Orbit.Button.Accent");
        DockPanel.SetDock(save, Dock.Bottom);
        body.Children.Add(save);
        var note = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxLength = 32768 };
        System.Windows.Automation.AutomationProperties.SetName(note, "Note text");
        body.Children.Add(note);
        save.IsEnabled = false;
        note.TextChanged += (_, _) => save.IsEnabled = !string.IsNullOrWhiteSpace(note.Text);
        editor.Loaded += (_, _) => note.Focus();
        editor.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) editor.Close(); };
        save.Click += (_, _) =>
        {
            string safeName = string.Concat(item.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            var chooser = new SaveFileDialog { FileName = safeName + " notes.txt", DefaultExt = ".txt", Filter = "Text files (*.txt)|*.txt", OverwritePrompt = true };
            if (chooser.ShowDialog(editor) != true) return;
            try
            {
                WriteTextWheelFile(chooser.FileName, Encoding.UTF8.GetBytes(note.Text));
                editor.DialogResult = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                MessageBox.Show(editor, "Choose another location to save the note.", "Couldn’t save the note", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };
        return editor.ShowDialog() == true;
    }

    private void ClosePeek()
    {
        _peekVersion++;
        _peekOpening = false;
        _peekWindow?.Dismiss();
    }
}
