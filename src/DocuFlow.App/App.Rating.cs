using System.Windows;
using System.Windows.Threading;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Toasts;
using DocuFlow.Windows.Interop;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

/// <summary>
/// Asks for a rating once, ever: after the 10th job that produced a result, a few seconds after its notification.
/// The Store version opens the Store's own rating dialog; the GitHub version asks for a star instead.
/// </summary>
public partial class App
{
    private const int RatingAfterJobs = 10;

    private void OnSuccessfulJob() => Dispatcher.BeginInvoke(() =>
    {
        Update(s => s.SuccessfulJobs++);
        if (!CanRate || _settings.RatingAsked || _settings.SuccessfulJobs < RatingAfterJobs || _onboarding is not null) return;
        Update(s => s.RatingAsked = true);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Log.Info("Asking for a rating");
            if (AppPackage.IsPackaged)
                _toasts.ShowAction(ToastKind.Info, "Enjoying DocuFlow?", "A quick rating helps other people find it.",
                    "Rate", () => _ = RateAsync(), ScreenInfo.CursorPosition, TimeSpan.FromSeconds(15));
            else if (Distribution.GitHubPage is { } page)
                _toasts.ShowAction(ToastKind.Info, "Enjoying DocuFlow?", "A star on GitHub helps other people find it.",
                    "Star", () => UpdateManager.OpenUrl(page), ScreenInfo.CursorPosition, TimeSpan.FromSeconds(15));
        };
        timer.Start();
    });

    public bool CanRate => AppPackage.IsPackaged || Distribution.GitHubPage is not null;
    public string RateButtonText => AppPackage.IsPackaged ? "Rate" : "Star on GitHub";
    public string RateHint => AppPackage.IsPackaged
        ? "A quick rating in the Microsoft Store helps other people find DocuFlow."
        : "A star on GitHub helps other people find DocuFlow.";

    public void RateClicked()
    {
        if (!CanRate) return;
        Update(s => s.RatingAsked = true);
        if (AppPackage.IsPackaged) _ = RateAsync();
        else if (Distribution.GitHubPage is { } page) UpdateManager.OpenUrl(page);
    }

    private async Task RateAsync()
    {
        IntPtr owner = _messages?.Handle ?? IntPtr.Zero;
        if (!await AppPackage.RequestRatingAsync(owner) && Distribution.StoreProductId is { } id)
            UpdateManager.OpenUrl($"ms-windows-store://review/?ProductId={id}");
    }
}
