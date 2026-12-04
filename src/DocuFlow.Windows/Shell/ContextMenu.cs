using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DocuFlow.Windows.Shell;

/// <summary>Registers the per-user classic Explorer command and hosts its out-of-process COM server.</summary>
public sealed class ContextMenu(Action<IReadOnlyList<string>> openSelection) : IDisposable
{
    private const string Clsid = "{B4A1C031-0F5E-462A-BD7C-48901D8B8D0E}";
    private static readonly Guid CommandClass = new(Clsid);
    public const string Verb = "DocuFlow";
    private const string VerbKey = @"Software\Classes\AllFilesystemObjects\shell\" + Verb;
    private const string ClassKey = @"Software\Classes\CLSID\" + Clsid;
    public const string StartupArgument = "--explorer-command";
    private uint _cookie;

    /// <summary>Returns a user-facing error if Explorer integration could not be changed.</summary>
    public string? Apply(bool enabled, string executable)
    {
        try
        {
            if (enabled)
            {
                if (!File.Exists(executable)) return "DocuFlow's executable could not be found. Try repairing the installation.";
                StartServer();
                Register(executable);
            }
            else
            {
                Dispose();
                Unregister();
            }

            NotifyExplorer();
            return null;
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Dispose();
            Diagnostics.Write($"Right-click menu: {ex.Message}");
            return enabled
                ? "Windows couldn't add the DocuFlow menu. Try turning it off and back on."
                : "Windows couldn't remove the Explorer entry. Restart DocuFlow to retry.";
        }
    }

    private void StartServer()
    {
        if (_cookie != 0) return;
        const uint localServer = 4, multipleUse = 1;
        int result = CoRegisterClassObject(in CommandClass, new ExplorerCommand.Factory(openSelection),
            localServer, multipleUse, out uint cookie);
        Marshal.ThrowExceptionForHR(result);
        _cookie = cookie;
    }

    private static void Register(string executable)
    {
        using (var clsid = Registry.CurrentUser.CreateSubKey(ClassKey))
        {
            clsid.SetValue("", "DocuFlow right-click menu");
            clsid.DeleteSubKeyTree("InprocServer32", throwOnMissingSubKey: false);
            using var server = clsid.CreateSubKey("LocalServer32");
            server.SetValue("", $"\"{executable}\" {StartupArgument}");
            server.SetValue("ServerExecutable", executable);
        }

        using var verb = Registry.CurrentUser.CreateSubKey(VerbKey);
        verb.DeleteValue("ExplorerCommandHandler", throwOnMissingValue: false);
        verb.SetValue("", "Open in DocuFlow");
        verb.SetValue("Icon", $"\"{executable}\",0");
        verb.SetValue("MultiSelectModel", "Player");
        verb.SetValue("NeverDefault", "");
        using var command = verb.CreateSubKey("command");
        command.SetValue("DelegateExecute", Clsid);
    }

    private static void Unregister()
    {
        Registry.CurrentUser.DeleteSubKeyTree(VerbKey, throwOnMissingSubKey: false);
        Registry.CurrentUser.DeleteSubKeyTree(ClassKey, throwOnMissingSubKey: false);
    }

    private static void NotifyExplorer() => SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);

    public void Dispose()
    {
        if (_cookie == 0) return;
        CoRevokeClassObject(_cookie);
        _cookie = 0;
    }

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoRegisterClassObject(in Guid clsid, [MarshalAs(UnmanagedType.Interface)] ExplorerCommand.IClassFactory factory,
        uint context, uint flags, out uint cookie);

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoRevokeClassObject(uint cookie);

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
