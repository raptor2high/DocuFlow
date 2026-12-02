using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using DocuFlow.Windows.Interop;

namespace DocuFlow.Windows.Shell;

/// <summary>Owns the restore point for this user's Windows drag settings on this machine.</summary>
public sealed class SteadyClicks(string directory)
{
    private const int MinimumDistance = 16;
    private readonly string _restorePath = Path.Combine(directory, "steady-clicks.restore.json");
    public bool Enabled => File.Exists(_restorePath);

    private sealed record Thresholds
    {
        public required int Width { get; init; }
        public required int Height { get; init; }
    }

    public void SetEnabled(bool enabled)
    {
        bool hadBackup = Enabled;
        if (!enabled && !hadBackup) return;

        var current = new Thresholds
        {
            Width = Win32.GetSystemMetrics(Win32.SM_CXDRAG),
            Height = Win32.GetSystemMetrics(Win32.SM_CYDRAG),
        };
        var original = current;
        if (hadBackup)
        {
            original = JsonSerializer.Deserialize<Thresholds>(File.ReadAllText(_restorePath))
                ?? throw new InvalidDataException("The saved Windows drag settings could not be read.");
        }
        else
        {
            // Commit the restore point before either system-wide setting changes.
            Directory.CreateDirectory(directory);
            string temp = _restorePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(original));
            File.Move(temp, _restorePath);
        }

        int width = enabled ? WithTolerance(original.Width) : original.Width;
        int height = enabled ? WithTolerance(original.Height) : original.Height;
        bool widthChanged = false, heightChanged = false;
        try
        {
            if (current.Width != width)
            {
                Write(Win32.SPI_SETDRAGWIDTH, width);
                widthChanged = true;
            }
            if (current.Height != height)
            {
                Write(Win32.SPI_SETDRAGHEIGHT, height);
                heightChanged = true;
            }
            if (!enabled) File.Delete(_restorePath);
        }
        catch
        {
            // Keep the restore point if even rollback fails, so Off can be retried.
            if (heightChanged) Write(Win32.SPI_SETDRAGHEIGHT, current.Height);
            if (widthChanged) Write(Win32.SPI_SETDRAGWIDTH, current.Width);
            if (!hadBackup) File.Delete(_restorePath);
            throw;
        }
    }

    private static int WithTolerance(int value) =>
        value < 0 ? Math.Min(value, -MinimumDistance) : Math.Max(value, MinimumDistance);

    private static void Write(uint action, int value)
    {
        if (!Win32.SystemParametersInfo(action, unchecked((uint)value), IntPtr.Zero,
                Win32.SPIF_UPDATEINIFILE | Win32.SPIF_SENDCHANGE))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }
}
