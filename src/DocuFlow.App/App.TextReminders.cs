using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Threading;
using DocuFlow.Infrastructure;
using DocuFlow.UI.TextWheel;
using DocuFlow.UI.Toasts;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

public partial class App
{
    private const int TextReminderLimit = 50;
    private readonly List<TextReminder> _textReminders = [];
    private readonly HashSet<Guid> _notifiedTextReminders = [];
    private DispatcherTimer? _textReminderTimer;
    private bool _textRemindersReadable = true;

    private string TextReminderFile => Path.Combine(_paths.LocalDirectory, "text-reminders.dat");

    private void LoadTextReminders()
    {
        try
        {
            var file = new FileInfo(TextReminderFile);
            if (file.Exists)
            {
                if (file.Length > 12 * 1024 * 1024) throw new InvalidDataException();
                byte[] contents = ProtectedData.Unprotect(File.ReadAllBytes(file.FullName), null, DataProtectionScope.CurrentUser);
                try
                {
                    var records = JsonSerializer.Deserialize<TextReminder[]>(contents);
                    if (records is null || records.Length > TextReminderLimit || records.Any(item =>
                        item is null || item.Id == Guid.Empty || string.IsNullOrWhiteSpace(item.Text) || item.Text.Length > TextSelection.Limit) ||
                        records.Select(item => item.Id).Distinct().Count() != records.Length) throw new InvalidDataException();
                    _textReminders.AddRange(records);
                }
                finally { CryptographicOperations.ZeroMemory(contents); }
            }
            ScheduleTextReminderCheck();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            _textRemindersReadable = false;
            Log.Warn($"Could not open the text reminder store ({ex.GetType().Name})");
        }
    }

    private bool SaveTextReminders(TextReminder[] items)
    {
        if (!_textRemindersReadable) return false;
        try
        {
            Directory.CreateDirectory(_paths.LocalDirectory);
            byte[] contents = JsonSerializer.SerializeToUtf8Bytes(items);
            try { WriteTextWheelFile(TextReminderFile, ProtectedData.Protect(contents, null, DataProtectionScope.CurrentUser)); }
            finally { CryptographicOperations.ZeroMemory(contents); }
            _textReminders.Clear();
            _textReminders.AddRange(items);
            ScheduleTextReminderCheck();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            Log.Warn($"Could not save text reminders ({ex.GetType().Name})");
            return false;
        }
    }

    private bool AddTextReminder(string text, DateTimeOffset due) =>
        _textReminders.Count < TextReminderLimit && SaveTextReminders([.. _textReminders, new TextReminder(Guid.NewGuid(), due, text)]);

    private bool ChangeTextReminder(Guid id, DateTimeOffset? due)
    {
        if (_textReminders.FirstOrDefault(item => item.Id == id) is not { } existing) return false;
        var keep = _textReminders.Where(item => item.Id != id);
        if (due is { } next) keep = keep.Append(existing with { Due = next });
        if (!SaveTextReminders(keep.ToArray())) return false;
        _notifiedTextReminders.Remove(id);
        ScheduleTextReminderCheck();
        return true;
    }

    private void ScheduleTextReminderCheck()
    {
        if (!_textReminders.Any(item => !_notifiedTextReminders.Contains(item.Id)))
        {
            _textReminderTimer?.Stop();
            return;
        }
        if (_textReminderTimer is null)
        {
            _textReminderTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
            _textReminderTimer.Tick += (_, _) => CheckTextReminders();
        }
        _textReminderTimer.Start();
    }

    private void CheckTextReminders()
    {
        var current = DateTimeOffset.UtcNow;
        var due = _textReminders.Where(item => item.Due <= current && !_notifiedTextReminders.Contains(item.Id)).ToArray();
        if (due.Length == 0) return;
        if (_textDialogOpen) return;
        foreach (var reminder in due) _notifiedTextReminders.Add(reminder.Id);
        _toasts.ShowAction(ToastKind.Info, due.Length == 1 ? "Text reminder" : $"{due.Length} text reminders",
            due.Length == 1 ? "A saved reminder is due." : "Saved reminders are due.", "View", () => ShowTextReminders(due[0].Id),
            ScreenInfo.CursorPosition, TimeSpan.FromSeconds(30));
        ScheduleTextReminderCheck();
    }

    public void OpenTextReminders() => ShowTextReminders(null);

    private void ShowTextReminders(Guid? select)
    {
        if (_textDialogOpen) return;
        if (!_textRemindersReadable)
        {
            _toasts.ShowMessage(ToastKind.Error, "Couldn’t open text reminders", "The local reminder file couldn’t be read.", ScreenInfo.CursorPosition);
            return;
        }
        CloseTextWheel();
        _textDialogOpen = true;
        try { TextWheelDialogs.ShowReminders(() => _textReminders.ToArray(), ChangeTextReminder, select, ActiveSettingsOwner); }
        finally { _textDialogOpen = false; }
    }
}
