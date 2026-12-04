using System.Runtime.InteropServices;
using Windows.Devices.Radios;

namespace DocuFlow.Windows.Shell;

public enum RadioAvailability { Missing, Disabled, Off, On, Mixed, Unknown }
public enum RadioChange { Applied, NoRadio, Denied, Unconfirmed }

public sealed class QuickRadios
{
    private bool _canChange;

    public async Task<(RadioAvailability Wifi, RadioAvailability Bluetooth)> ReadAsync(CancellationToken token)
    {
        try
        {
            var radios = await Radio.GetRadiosAsync().AsTask(token);
            return (ReadKind(radios, RadioKind.WiFi), ReadKind(radios, RadioKind.Bluetooth));
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
        {
            return (RadioAvailability.Unknown, RadioAvailability.Unknown);
        }
    }

    public async Task<RadioChange> SetAsync(RadioKind kind, bool on, CancellationToken token)
    {
        try
        {
            var radios = await Radio.GetRadiosAsync().AsTask(token);
            var targets = radios.Where(radio => radio.Kind == kind && radio.State is RadioState.On or RadioState.Off).ToArray();
            if (targets.Length == 0) return RadioChange.NoRadio;
            var requested = on ? RadioState.On : RadioState.Off;
            if (targets.All(radio => radio.State == requested)) return RadioChange.Applied;

            if (!_canChange)
                _canChange = await Radio.RequestAccessAsync().AsTask(token) == RadioAccessStatus.Allowed;
            if (!_canChange) return RadioChange.Denied;

            // Once the user confirms, finish the request even if Windows shows a consent dialog.
            // Skip already-correct adapters and report partial changes from the actual device states.
            bool denied = false;
            foreach (var radio in targets)
            {
                token.ThrowIfCancellationRequested();
                if (radio.State == requested) continue;
                if (await radio.SetStateAsync(requested).AsTask(token) != RadioAccessStatus.Allowed)
                    denied = true;
            }
            if (denied) _canChange = false;
            if (!denied)
            {
                for (int i = 0; i < 12; i++)
                {
                    if (targets.All(radio => radio.State == requested)) return RadioChange.Applied;
                    await Task.Delay(150, token);
                }
            }
            return denied ? RadioChange.Denied : RadioChange.Unconfirmed;
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
        {
            _canChange = false;
            return RadioChange.Denied;
        }
    }

    private static RadioAvailability ReadKind(IEnumerable<Radio> radios, RadioKind kind)
    {
        var states = radios.Where(radio => radio.Kind == kind).Select(radio => radio.State).ToArray();
        bool on = states.Contains(RadioState.On), off = states.Contains(RadioState.Off);
        if (on && off) return RadioAvailability.Mixed;
        if (on) return RadioAvailability.On;
        if (off) return RadioAvailability.Off;
        if (states.Length == 0) return RadioAvailability.Missing;
        return states.All(state => state == RadioState.Disabled) ? RadioAvailability.Disabled : RadioAvailability.Unknown;
    }
}
