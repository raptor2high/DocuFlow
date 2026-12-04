using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using DocuFlow.Core;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Toasts;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

public partial class App
{
    private static readonly string[] ShellFileClipboardFormats =
    [
        DataFormats.FileDrop, "Shell IDList Array", "FileGroupDescriptor", "FileGroupDescriptorW", "FileContents", "FileName", "FileNameW",
    ];
    private static readonly uint[] ShellFileClipboardIds =
        [15, .. ShellFileClipboardFormats.Skip(1).Select(Win32.RegisterClipboardFormat)]; // CF_HDROP and virtual files
    private static readonly uint[] PasteClipboardIds =
        [1, 2, 8, 13, 17, Win32.RegisterClipboardFormat("PNG")]; // Text, bitmap, DIB, Unicode text, DIBV5, PNG

    private ExplorerPasteShortcut? _pasteAsFileShortcut;
    private Task<string?>? _pasteFolderLookup;
    public string? PasteAsFileProblem { get; private set; }

    private void ApplyPasteAsFileShortcut()
    {
        PasteAsFileProblem = null;
        bool wheelUsesPaste = KeyboardShortcutAvailable &&
            KeyCombo.TryParse(_settings.WheelShortcut, out uint modifiers, out uint key) &&
            modifiers == KeyCombo.Control && key == 'V';
        if (!_settings.PasteAsFile || wheelUsesPaste)
        {
            _pasteAsFileShortcut?.Dispose();
            _pasteAsFileShortcut = null;
            if (_settings.PasteAsFile)
                PasteAsFileProblem = "Ctrl + V is assigned to the wheel. Choose a different wheel shortcut to use Paste as a file.";
            return;
        }
        if (_pasteAsFileShortcut is not null) return;

        var shortcut = new ExplorerPasteShortcut(Dispatcher, PasteAsFile);
        if (shortcut.Start()) _pasteAsFileShortcut = shortcut;
        else
        {
            shortcut.Dispose();
            PasteAsFileProblem = "Windows couldn't start Paste as a file. Turn it off and back on to retry.";
        }
    }

    private async void PasteAsFile(ExplorerPasteShortcut.Request request)
    {
        if (!CanPasteAsFile(request) || _pasteFolderLookup is { IsCompleted: false } ||
            ShellFileClipboardIds.Any(IsClipboardFormatAvailable) || !PasteClipboardIds.Any(IsClipboardFormatAvailable))
            return;

        var lookup = Task.Run(() => ExplorerSelection.ReadPasteFolderAsync(request));
        _pasteFolderLookup = lookup;
        string? folder;
        try { folder = await lookup.WaitAsync(TimeSpan.FromMilliseconds(750)); }
        catch (TimeoutException) { return; }

        if (folder is null || !CanPasteAsFile(request) || !ExplorerSelection.IsPasteFocusCurrent(request)) return;
        try
        {
            if (ReadPasteContent(Clipboard.GetDataObject()) is not { } content ||
                !CanPasteAsFile(request) || !ExplorerSelection.IsPasteFocusCurrent(request))
                return;

            DateTime now = DateTime.Now;
            string path = await Task.Run(() => WritePasteFile(folder, now, content.Name, content.Write));
            Log.Info($"Saved clipboard as a file {Log.Path(path)}");
            _toasts.ShowMessage(ToastKind.Success, "Pasted as a file", Path.GetFileName(path), ScreenInfo.CursorPosition);
        }
        catch (Exception ex)
        {
            Log.Warn($"Paste as a file failed: {ex.Message}");
            _toasts.ShowMessage(ToastKind.Error, "Couldn't paste as a file",
                "Check that the clipboard has an image or text and that you can write to this folder.", ScreenInfo.CursorPosition);
        }
    }

    private bool CanPasteAsFile(ExplorerPasteShortcut.Request request) =>
        !Paused && _pasteAsFileShortcut is not null && request.ClipboardSequence != 0 &&
        request.ClipboardSequence == ExplorerPasteShortcut.ClipboardSequence;

    private static (string Name, Action<Stream> Write)? ReadPasteContent(IDataObject? data)
    {
        if (data is null || ShellFileClipboardFormats.Any(format => data.GetDataPresent(format, autoConvert: false))) return null;
        if (ReadClipboardImage(data) is { } image) return ("Pasted image.png", image.Write);

        string? text = data.GetData(DataFormats.UnicodeText, autoConvert: true) as string ??
            data.GetData(DataFormats.Text, autoConvert: true) as string;
        if (string.IsNullOrEmpty(text)) return null;
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        return ("Pasted text.txt", output => output.Write(bytes));
    }

    private static string WritePasteFile(string folder, DateTime pastedAt, string name, Action<Stream> write)
    {
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("The Explorer folder is no longer available.");
        string fileName = $"{Path.GetFileNameWithoutExtension(name)} {pastedAt:yyyy-MM-dd HH.mm.ss}{Path.GetExtension(name)}";
        return SafeOutput.Write(Path.Combine(folder, fileName), new OutputOptions(), newExtension: null, suffix: null,
            write, validate: _ => null);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsClipboardFormatAvailable(uint format);
}
