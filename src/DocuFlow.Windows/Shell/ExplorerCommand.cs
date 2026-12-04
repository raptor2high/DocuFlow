using System.Runtime.InteropServices;
using DocuFlow.Windows.Interop;

namespace DocuFlow.Windows.Shell;

/// <summary>COM contracts used by Explorer to transfer a file selection to the desktop app.</summary>
public static class ExplorerCommand
{
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    internal sealed class Factory(Action<IReadOnlyList<string>> openSelection, bool packaged = false) : IClassFactory
    {
        public int CreateInstance(IntPtr outer, in Guid iid, out IntPtr result)
        {
            result = IntPtr.Zero;
            if (outer != IntPtr.Zero) return unchecked((int)0x80040110); // CLASS_E_NOAGGREGATION
            return Query(new Command(openSelection, packaged), in iid, out result);
        }

        public void LockServer([MarshalAs(UnmanagedType.Bool)] bool locked) { }
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class Command(Action<IReadOnlyList<string>> openSelection, bool packaged) : IExecuteCommand, IObjectWithSelection
    {
        private IShellItemArray? _selection;
        private string? _paths;
        private bool _noShowUi;

        public void SetSelection(IShellItemArray selection) => _selection = selection;

        public int GetSelection(in Guid iid, out IntPtr result)
        {
            result = IntPtr.Zero;
            return _selection is not null ? Query(_selection, in iid, out result) : unchecked((int)0x80004005);
        }

        public void SetKeyState(uint keyState) { }
        public void SetParameters(string parameters) { if (packaged) _paths = parameters; }
        public void SetPosition(Win32.POINT position) { }
        public void SetShowWindow(int show) { }
        public void SetNoShowUI(bool noShowUi) => _noShowUi = noShowUi;
        public void SetDirectory(string directory) { }

        public void Execute()
        {
            if (_noShowUi) return;
            var files = (packaged ? (_paths ?? "").Split('"') : ReadSelection())
                .Where(Path.IsPathFullyQualified).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (files.Length != 0) openSelection(files);
        }

        private IEnumerable<string> ReadSelection()
        {
            if (_selection is not { } selection) yield break;
            selection.GetCount(out uint count);
            const uint SIGDN_FILESYSPATH = 0x80058000;
            for (uint i = 0; i < count; i++)
            {
                string path;
                try
                {
                    selection.GetItemAt(i, out var item);
                    item.GetDisplayName(SIGDN_FILESYSPATH, out path);
                }
                catch (COMException)
                {
                    // Virtual shell items such as This PC have no filesystem path.
                    continue;
                }
                yield return path;
            }
        }
    }

    private static int Query(object instance, in Guid iid, out IntPtr result)
    {
        IntPtr unknown = Marshal.GetIUnknownForObject(instance);
        try { return Marshal.QueryInterface(unknown, in iid, out result); }
        finally { Marshal.Release(unknown); }
    }

    [ComImport, Guid("00000001-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IClassFactory
    {
        [PreserveSig] int CreateInstance(IntPtr outer, in Guid iid, out IntPtr result);
        void LockServer([MarshalAs(UnmanagedType.Bool)] bool locked);
    }

    [ComImport, Guid("7F9185B0-CB92-43C5-80A9-92277A4F7B54"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IExecuteCommand
    {
        void SetKeyState(uint keyState);
        void SetParameters([MarshalAs(UnmanagedType.LPWStr)] string parameters);
        void SetPosition(Win32.POINT position);
        void SetShowWindow(int show);
        void SetNoShowUI([MarshalAs(UnmanagedType.Bool)] bool noShowUi);
        void SetDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);
        void Execute();
    }

    [ComImport, Guid("1C9CD5BB-98E9-4491-A60F-31AACC72B83C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IObjectWithSelection
    {
        void SetSelection(IShellItemArray selection);
        [PreserveSig] int GetSelection(in Guid iid, out IntPtr result);
    }

    [ComImport, Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItemArray
    {
        void BindToHandler(IntPtr bindContext, in Guid handler, in Guid iid, out IntPtr result);
        void GetPropertyStore(uint flags, in Guid iid, out IntPtr result);
        void GetPropertyDescriptionList(IntPtr propertyKey, in Guid iid, out IntPtr result);
        void GetAttributes(uint flags, uint mask, out uint attributes);
        void GetCount(out uint count);
        void GetItemAt(uint index, out IShellItem item);
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItem
    {
        void BindToHandler(IntPtr bindContext, in Guid handler, in Guid iid, out IntPtr result);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint type, [MarshalAs(UnmanagedType.LPWStr)] out string name);
    }
}
