using System.Windows.Threading;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Settings;
using DocuFlow.Windows.Shell;

namespace DocuFlow.App;

/// <summary>"New in DocuFlow 0.7", once, a few seconds after the first start on 0.7 (not on a brand-new install's first run).</summary>
public partial class App
{
    private const string WhatsNewVersion = "0.7";

    private void ShowWhatsNewSoon()
    {
        if (AppPackage.IsPackaged || _settings.WhatsNewSeen == WhatsNewVersion || !_settings.OnboardingCompleted) return;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (_settings.WhatsNewSeen == WhatsNewVersion) return;
            Update(s => s.WhatsNewSeen = WhatsNewVersion);
            Log.Info("What's new in 0.7");
            Action? seeStore = StoreSwitch.StorePage is { } page
                ? () => UpdateManager.OpenUrl(page.Replace("cid=app_switch", "cid=app_whatsnew07"))
                : null;
            ShowInFront(new WhatsNewWindow(() => OpenSettings("Shortcuts"), seeStore));
        };
        timer.Start();
    }
}
