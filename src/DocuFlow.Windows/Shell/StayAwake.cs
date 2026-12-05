using System.Runtime.InteropServices;

namespace DocuFlow.Windows.Shell;

/// <summary>Owns DocuFlow's idle sleep override. Call on the app's dispatcher thread.</summary>
public sealed class StayAwake : IDisposable
{
    private const uint Continuous = 0x80000000, SystemRequired = 0x1, DisplayRequired = 0x2;

    public bool IsEnabled { get; private set; }

    public bool TrySet(bool enabled)
    {
        if (IsEnabled == enabled) return true;
        uint flags = enabled ? Continuous | SystemRequired | DisplayRequired : Continuous;
        if (SetThreadExecutionState(flags) == 0) return false;
        IsEnabled = enabled;
        return true;
    }

    public void Dispose() => TrySet(false);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint SetThreadExecutionState(uint flags);
}
