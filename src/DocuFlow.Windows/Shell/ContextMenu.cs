using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DocuFlow.Windows.Shell;

/// <summary>Manages the Explorer preference and hosts the COM server that opens the wheel.</summary>
public sealed class ContextMenu(Action<IReadOnlyList<string>> openSelection) : IDisposable
{
    private const string Clsid = "{B4A1C031-0F5E-462A-BD7C-48901D8B8D0E}";
    private static readonly Guid CommandClass = new(Clsid);
    // Matches the ExeServer class in build/msix/AppxManifest.xml and the call from ExplorerExtension.cpp.
    private static readonly Guid PackagedCommandClass = new("2E7A1EC0-0B70-47BD-986F-0F8188CDAB90");
    private const string DisabledMarker = "explorer-menu.disabled";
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
                StartServer(CommandClass);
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

    public string? ApplyPackaged(bool enabled)
    {
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "DocuFlow.Explorer.dll")))
            return "This package doesn’t include the File Explorer extension.";

        try
        {
            SetPackagedPreference(global::Windows.Storage.ApplicationData.Current.LocalFolder.Path, enabled);
            StartServer(PackagedCommandClass);
            NotifyExplorer();
            return null;
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException)
        {
            Diagnostics.Write($"Packaged right-click menu: {ex.Message}");
            return "Windows couldn’t update the File Explorer menu. Try toggling it again.";
        }
    }

    private static void SetPackagedPreference(string folder, bool enabled)
    {
        string marker = Path.Combine(folder, DisabledMarker);
        if (enabled) File.Delete(marker);
        else using (File.Create(marker)) { }
    }

    private void StartServer(Guid classId)
    {
        if (_cookie != 0) return;
        const uint localServer = 4, multipleUse = 1;
        int result = CoRegisterClassObject(in classId, new ExplorerCommand.Factory(openSelection, classId == PackagedCommandClass),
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
