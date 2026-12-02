using DocuFlow.Core;
using DocuFlow.Infrastructure;
using DocuFlow.Jobs;
using DocuFlow.UI.Toasts;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

/// <summary>
/// Opens the configured support form or shows local support information. Diagnostic details are copied to the clipboard.
/// </summary>
public partial class App
{
    public bool HasSupportSite => Distribution.SupportUrl is not null;

    /// <param name="topic">"help", "bug", "purchase" or "feature": the form's tab.</param>
    /// <param name="from">Where in the app it was opened, for the developer ("about", "tray", "license", "error").</param>
    /// <param name="details">Copied to the clipboard, and the form says so.</param>
    public void OpenSupport(string topic, string from, string? details = null)
    {
        if (details is not null) _shell.SetClipboardText(details);
        if (Distribution.SupportUrl is not { } page)
        {
            if (details is null) OpenSettings("About");
            else _toasts.ShowMessage(ToastKind.Info, "Support details copied", "Paste them into a report when you're ready.", ScreenInfo.CursorPosition);
            return;
        }
        string url = $"{page}?topic={topic}&from={from}&v={Uri.EscapeDataString(UpdateManager.Current.ToString())}" +
            $"&edition={(AppPackage.IsPackaged ? "store" : "desktop")}&os={Environment.OSVersion.Version.Build}{(details is null ? "" : "&pasted=1")}";
        Log.Info($"Support form opened ({topic}, from {from})");
        UpdateManager.OpenUrl(url);
    }

    /// <summary>What to paste into a report: versions, the upgrade's state and the last problems in the log.</summary>
    public string SupportDetails()
    {
        var lines = new List<string>
        {
            $"DocuFlow {UpdateManager.Current} ({(AppPackage.IsPackaged ? "Microsoft Store" : "Desktop")})",
            $"Windows {Environment.OSVersion.Version}",
        };
        var log = RecentLog();
        var problems = log.Where(l => l.Contains(" WARN ") || l.Contains(" ERROR ") || l.Contains(" License: ")).TakeLast(15).ToList();
        if (problems.Count > 0) { lines.Add(""); lines.Add("Recent log:"); lines.AddRange(problems); }
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>A failed job, for its card's Report button: what was tried and why it failed.</summary>
    private string JobDetails(Job job)
    {
        var failures = job.Outcomes.Where(o => o.Status == OutcomeStatus.Failed).Take(5)
            .Select(o => $"{Path.GetExtension(o.Source)} file: {o.Message}");
        return $"Tried: {job.Operation.Label} ({job.Operation.Id}) on {job.Total} file(s){Environment.NewLine}" +
               string.Join(Environment.NewLine, failures) + Environment.NewLine + Environment.NewLine + SupportDetails();
    }

    /// <summary>Today's and yesterday's log lines, oldest first; empty when they can't be read.</summary>
    private List<string> RecentLog()
    {
        var lines = new List<string>();
        foreach (var day in new[] { DateTime.Now.AddDays(-1), DateTime.Now })
        {
            string file = Path.Combine(_paths.LogsDirectory, $"docuflow-{day:yyyyMMdd}.log");
            try
            {
                // The log is open for writing while DocuFlow runs.
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                while (reader.ReadLine() is { } line) lines.Add(line);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return lines;
    }
}
