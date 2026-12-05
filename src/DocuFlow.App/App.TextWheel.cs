using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media.Imaging;
using DocuFlow.Infrastructure;
using DocuFlow.UI.TextWheel;
using DocuFlow.UI.Toasts;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;
using Microsoft.Win32;
using QRCoder;
using QRCoder.Exceptions;

namespace DocuFlow.App;

public partial class App
{
    private IShortcut? _textWheelHotkey;
    private TextWheelWindow? _textWheel;
    private Task<TextSelectionResult>? _textSelectionProbe;
    private bool _textDialogOpen, _openingTextWheel;
    private int _textWheelRequest;

    private bool TextWheelHasShortcut => _settings.TextWheelShortcutEnabled;
    public bool TextWheelShortcutAvailable => !Paused && _textWheelHotkey?.Registered == true;

    public void RetryTextWheelShortcut() => TryApplyTextWheelShortcut(_settings.TextWheelShortcut);

    public bool TrySetTextWheelShortcut(string combo)
    {
        if (!KeyCombo.TryParseWheelShortcut(combo, out uint modifiers, out uint key)) return false;
        string normalized = KeyCombo.Format(modifiers, key);
        if (TextWheelHasShortcut &&
            ((_settings.KeyboardShortcut && normalized == _settings.WheelShortcut) ||
             (DockHasShortcut && normalized == _settings.DockShortcut) ||
             (ScenesHaveShortcut && normalized == _settings.ScenesShortcut) ||
             (MediaHasShortcut && normalized == _settings.MediaWheelShortcut) ||
             (QuickTogglesHaveShortcut && normalized == _settings.QuickTogglesShortcut) ||
             (ClipboardHasShortcut && normalized == _settings.ClipboardWheelShortcut) ||
             (RecentFilesHaveShortcut && normalized == _settings.RecentFilesShortcut) ||
             (JustDeletedHasShortcut && normalized == _settings.JustDeletedShortcut) ||
             (JustClosedHasShortcut && normalized == _settings.JustClosedShortcut))) return false;
        if (ShortcutMacro.IsAvailable && _settings.ShortcutMacros.Any(macro => macro.Enabled && macro.Shortcut == normalized)) return false;
        if (!TryApplyTextWheelShortcut(normalized)) return false;
        _settings.TextWheelShortcut = normalized;
        RetryDockShortcut();
        RetryScenesShortcut();
        RetryMediaWheelShortcut();
        RetryQuickTogglesShortcut();
        RetryClipboardWheelShortcut();
        RetryRecentFilesShortcut();
        RetryJustDeletedShortcut();
        RetryJustClosedShortcut();
        ScheduleSave();
        return true;
    }

    private bool TryApplyTextWheelShortcut(string combo) =>
        TryApplyLauncherShortcut(ref _textWheelHotkey, combo, TextWheelHasShortcut, OnTextWheelShortcut);

    private async void OnTextWheelShortcut()
    {
        if (_settingsWindow?.HandleRegisteredShortcut(_settings.TextWheelShortcut) == true) return;
        if (!TextWheelShortcutAvailable || !TextWheelHasShortcut || _readingSelection || _interaction?.IsActive == true || _textDialogOpen) return;
        if (_textWheel is not null || _openingTextWheel) { CloseTextWheel(); return; }

        var anchor = ScreenInfo.CursorPosition;
        IntPtr window = VsCodeSelection.ForegroundWindow;
        int request = ++_textWheelRequest;
        _openingTextWheel = true;
        var selection = new TextSelectionResult(TextSelectionStatus.Unavailable);
        try
        {
            if (_textSelectionProbe is not { IsCompleted: false })
            {
                _textSelectionProbe = Task.Run(() => TextSelection.Read(window));
                selection = await _textSelectionProbe.WaitAsync(TimeSpan.FromMilliseconds(900));
            }
        }
        catch (TimeoutException) { /* One stalled Windows accessibility provider must not stall the wheel. */ }
        finally { if (_textWheelRequest == request) _openingTextWheel = false; }

        if (_textWheelRequest != request || !AutomaticInputAllowed() || VsCodeSelection.ForegroundWindow != window ||
            selection.Status == TextSelectionStatus.FocusChanged) return;
        if (selection.Status == TextSelectionStatus.Found && selection.Text is { } text)
        {
            ShowTextWheel(text, anchor);
            return;
        }
        string prompt = selection.Status switch
        {
            TextSelectionStatus.Protected => "This field protects its text. Enter text from another source.",
            TextSelectionStatus.TooLong => $"Select up to {TextSelection.Limit:N0} characters or paste a shorter excerpt.",
            _ => "Select text in a supported app, or paste or type text here.",
        };
        EnterTextWheel(prompt, anchor);
    }

    public void OpenTextWheel() => EnterTextWheel("Paste or type the text you want to use.", ScreenInfo.CursorPosition);

    private void EnterTextWheel(string prompt, Win32.POINT anchor)
    {
        if (Paused || _textDialogOpen) return;
        if (_textWheel is not null || _openingTextWheel) { CloseTextWheel(); return; }
        _textDialogOpen = true;
        string? entered;
        try { entered = TextWheelDialogs.EnterText(prompt, TextSelection.Limit, ActiveSettingsOwner); }
        finally { _textDialogOpen = false; }
        if (!Paused && entered is not null) ShowTextWheel(entered, anchor);
    }

    private System.Windows.Window? ActiveSettingsOwner => _settingsWindow is { IsActive: true } ? _settingsWindow : null;

    private void ShowTextWheel(string text, Win32.POINT anchor)
    {
        if (Paused) return;
        CloseDock();
        CloseScenesPicker();
        CloseMediaWheel();
        CloseQuickToggles();
        CloseClipboardWheel();
        CloseRecentFiles();
        CloseJustDeleted();
        CloseJustClosed();
        _interaction?.CloseWheelOnPause();
        var wheel = new TextWheelWindow(anchor, _settings.WheelSize, action => RunTextWheelAction(action, text, anchor));
        _textWheel = wheel;
        wheel.Closed += (_, _) => _textWheel = null;
        wheel.ShowWheel();
    }

    private async void RunTextWheelAction(TextWheelAction action, string text, Win32.POINT anchor)
    {
        if (Paused || _textDialogOpen) return;
        _textDialogOpen = true;
        try
        {
            switch (action)
            {
                case TextWheelAction.Search:
                    if (SearchUri(text) is { } uri) _shell.OpenUrl(uri.AbsoluteUri);
                    else _toasts.ShowMessage(ToastKind.Warning, "Search needs a shorter selection", "Select up to 1,000 characters.", anchor);
                    break;
                case TextWheelAction.QrCode:
                    await ShowTextQrAsync(text, anchor);
                    break;
                case TextWheelAction.SaveNote:
                    if (SaveTextWheelFile(Encoding.UTF8.GetBytes(text), "DocuFlow note.txt", "Text files (*.txt)|*.txt", ".txt", anchor))
                        _toasts.ShowMessage(ToastKind.Success, "Note saved", "The text was saved as a UTF-8 file.", anchor);
                    break;
                case TextWheelAction.Remind:
                    if (TextWheelDialogs.ChooseReminder(text, ActiveSettingsOwner) is { } due && !Paused)
                    {
                        if (AddTextReminder(text, due))
                            _toasts.ShowMessage(ToastKind.Success, "Reminder set", due.ToLocalTime().ToString("g"), anchor);
                        else _toasts.ShowMessage(ToastKind.Error, "Couldn’t save the reminder",
                            "Check storage access or remove a reminder if the list already has 50.", anchor);
                    }
                    break;
                default:
                    _shell.SetClipboardText(FormatText(text, action, CultureInfo.CurrentCulture));
                    _toasts.ShowMessage(ToastKind.Success, "Text copied", "Paste with Ctrl + V.", anchor, TimeSpan.FromSeconds(3));
                    break;
            }
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or Win32Exception or
            InvalidOperationException or ArgumentException or System.Security.SecurityException)
        {
            Log.Warn($"Text wheel action could not finish ({ex.GetType().Name})");
            _toasts.ShowMessage(ToastKind.Error, "Couldn’t finish the text action", "Open the wheel to try again.", anchor);
        }
        finally { _textDialogOpen = false; }
    }

    private static string FormatText(string text, TextWheelAction action, CultureInfo culture) => action switch
    {
        TextWheelAction.Uppercase => text.ToUpper(culture),
        TextWheelAction.Lowercase => text.ToLower(culture),
        TextWheelAction.TitleCase => culture.TextInfo.ToTitleCase(text.ToLower(culture)),
        _ => text,
    };

    private static Uri? SearchUri(string text)
    {
        string query = text.Trim();
        return query.Length is > 0 and <= 1000
            ? new Uri("https://www.bing.com/search?q=" + Uri.EscapeDataString(query))
            : null;
    }

    private async Task ShowTextQrAsync(string text, Win32.POINT anchor)
    {
        byte[]? png = await Task.Run(() => GenerateTextQr(text));
        if (Paused) return;
        if (png is null)
        {
            _toasts.ShowMessage(ToastKind.Warning, "Text is too long for one QR code", "Select a shorter excerpt and try again.", anchor);
            return;
        }
        using var input = new MemoryStream(png);
        var image = BitmapFrame.Create(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        TextWheelDialogs.ShowQr(image, () =>
        {
            try { _shell.CopyImage(png); return true; }
            catch (COMException) { return false; }
        }, () => SaveTextWheelFile(png, "DocuFlow QR code.png", "PNG image (*.png)|*.png", ".png", anchor), ActiveSettingsOwner);
    }

    private static byte[]? GenerateTextQr(string text)
    {
        if (Encoding.UTF8.GetByteCount(text) > 2300) return null;
        try
        {
            using var data = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.M, forceUtf8: true,
                eciMode: QRCodeGenerator.EciMode.Utf8);
            using var render = new PngByteQRCode(data);
            return render.GetGraphic(6);
        }
        catch (DataTooLongException) { return null; }
    }

    private bool SaveTextWheelFile(byte[] bytes, string name, string filter, string extension, Win32.POINT anchor)
    {
        var save = new SaveFileDialog { FileName = name, DefaultExt = extension, Filter = filter, AddExtension = true,
            OverwritePrompt = true, InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
        var owner = System.Windows.Application.Current.Windows.OfType<System.Windows.Window>().FirstOrDefault(window => window.IsActive);
        if ((owner is null ? save.ShowDialog() : save.ShowDialog(owner)) != true) return false;
        try
        {
            WriteTextWheelFile(save.FileName, bytes);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _toasts.ShowMessage(ToastKind.Error, "Couldn’t save the file", "Choose another name or folder and try again.", anchor);
            return false;
        }
    }

    private static void WriteTextWheelFile(string destination, byte[] bytes)
    {
        string temp = Path.Combine(Path.GetDirectoryName(destination)!, $".docuflow-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write)) stream.Write(bytes);
            File.Move(temp, destination, overwrite: true);
        }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private void CloseTextWheel()
    {
        _textWheelRequest++;
        _openingTextWheel = false;
        _textWheel?.Dismiss();
    }

    private void ReleaseTextWheelShortcut()
    {
        _textWheelHotkey?.Dispose();
        _textWheelHotkey = null;
    }
}
