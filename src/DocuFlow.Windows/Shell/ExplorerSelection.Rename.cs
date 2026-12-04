using System.Runtime.InteropServices;
using System.Windows.Threading;
using DocuFlow.Windows.Interop;

namespace DocuFlow.Windows.Shell;

public static partial class ExplorerSelection
{
    /// <summary>Reapplies the active Explorer view's sort after a relevant Shell rename notification.</summary>
    public sealed class RenameResort : IDisposable
    {
        private const int RenameMessage = 0x8000 + 0x52; // WM_APP + 'R'
        private const int RenameItem = 0x1, RenameFolder = 0x20000;
        private const int ShellLevel = 0x2, NewDelivery = 0x8000;
        private readonly MessageWindow _messages;
        private readonly Func<bool> _enabled;
        private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(240) };
        private readonly Dictionary<string, string> _pending = new(StringComparer.OrdinalIgnoreCase);
        private FolderViewLocation? _pendingView;
        private string? _pendingFolder;
        private DateTime _focusDeadlineUtc;
        private uint _registration;
        private bool _sorting;
        private volatile bool _disposed;

        public RenameResort(MessageWindow messages, Func<bool> enabled)
        {
            _messages = messages;
            _enabled = enabled;
            _settle.Tick += OnSettled;
        }

        public bool Start()
        {
            // Subscribe only to rename events emitted by the Shell, including its descendants.
            var entry = new NotifyEntry { Item = IntPtr.Zero, Recursive = true };
            _registration = SHChangeNotifyRegister(_messages.Handle, ShellLevel | NewDelivery, RenameItem | RenameFolder,
                RenameMessage, 1, in entry);
            if (_registration == 0) return false;
            _messages.Message += OnNotification;
            return true;
        }

        private bool OnNotification(int message, IntPtr wParam, IntPtr lParam)
        {
            if (message != RenameMessage) return false;
            if (_disposed || !_enabled() || ForegroundFolderView() is not { } view) return true;

            IntPtr change = SHChangeNotification_Lock(wParam, unchecked((uint)lParam.ToInt64()), out IntPtr items, out int events);
            if (change == IntPtr.Zero) return true;
            string? before, after;
            try
            {
                if (items == IntPtr.Zero || (events & (RenameItem | RenameFolder)) == 0) return true;
                before = FileSystemPath(Marshal.ReadIntPtr(items));
                after = FileSystemPath(Marshal.ReadIntPtr(items, IntPtr.Size));
            }
            finally { SHChangeNotification_Unlock(change); }

            if (before is null || after is null || string.Equals(before, after, StringComparison.Ordinal)) return true;
            string? folder = Path.GetDirectoryName(before);
            if (folder is null || !SamePath(folder, Path.GetDirectoryName(after))) return true; // Moves are not in-place renames.

            if (_pendingView is not { } previous || !SameTab(previous, view) || !SamePath(_pendingFolder, folder)) _pending.Clear();
            _pendingView = view;
            _pendingFolder = folder;
            _pending[before] = after;
            _focusDeadlineUtc = DateTime.UtcNow.AddSeconds(2);
            _settle.Stop();
            _settle.Start();
            return true;
        }

        private async void OnSettled(object? sender, EventArgs e)
        {
            if (_sorting) return;
            _settle.Stop();
            if (!_enabled() || _pendingView is not { } view || _pendingFolder is not { } folder || GetForegroundWindow() != view.Window)
            {
                ClearPending();
                return;
            }

            _sorting = true;
            try
            {
                // A rename notification can arrive while the inline editor still has focus.
                bool listFocused = await Task.Run(() => IsItemListFocused(view.ProcessId)).WaitAsync(TimeSpan.FromMilliseconds(600));
                if (_settle.IsEnabled) return; // A newer notification already scheduled the next check.
                if (!listFocused || ReadyView(view) is null)
                {
                    if (!_disposed && GetForegroundWindow() == view.Window && DateTime.UtcNow < _focusDeadlineUtc) _settle.Start();
                    else ClearPending();
                    return;
                }

                var renames = new Dictionary<string, string>(_pending, StringComparer.OrdinalIgnoreCase);
                ClearPending();
                if (_enabled()) await ReadOnShellThread(() => SortRenamedItems(view, folder, renames));
            }
            catch (Exception ex)
            {
                if (!_settle.IsEnabled) ClearPending();
                Diagnostics.Write($"Explorer rename re-sort: {ex.Message}");
            }
            finally { _sorting = false; }
        }

        private void ClearPending()
        {
            _pending.Clear();
            _pendingView = null;
            _pendingFolder = null;
        }

        private FolderViewLocation? ReadyView(FolderViewLocation source)
        {
            if (_disposed || ForegroundFolderView() is not { } current ||
                !SameTab(current, source))
                return null;
            return current;
        }

        private static bool SameTab(FolderViewLocation a, FolderViewLocation b) =>
            a.Window == b.Window && a.Tab == b.Tab && a.ProcessId == b.ProcessId;

        private bool SortRenamedItems(FolderViewLocation view, string folder, Dictionary<string, string> renames)
        {
            if (ReadyView(view) is null) return false;
            dynamic? browser = FindShellView(view.Window, view.WindowClass, view.Tab, requireExactTab: true, out _);
            if (browser is null || !SamePath((string?)browser.Document.Folder.Self.Path, folder)) return false;

            var selected = SelectedPaths((object)browser.Document);
            var renamed = renames.Values.ToHashSet(StringComparer.OrdinalIgnoreCase);
            // This must be a rename of the selection in this tab, not an unrelated folder change.
            if (!selected.Any(path => renames.ContainsKey(path) || renamed.Contains(path))) return false;
            if (ReadyView(view) is not { } ready || !SamePath((string?)browser.Document.Folder.Self.Path, folder) ||
                !ApplyCurrentSort((object)browser, ready.FolderView))
                return false;

            if (ReadyView(view) is not null && SamePath((string?)browser.Document.Folder.Self.Path, folder))
                RestoreSelection((object)browser.Document, selected, renames);
            Diagnostics.Write("Explorer rename re-sorted the active folder view");
            return true;
        }

        private static void RestoreSelection(object folderView, IReadOnlyList<string> original, Dictionary<string, string> renames)
        {
            var expected = original.Select(path => renames.GetValueOrDefault(path, path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var selected = SelectedPaths(folderView).ToHashSet(StringComparer.OrdinalIgnoreCase);
            // If Explorer already kept the selection, or the user selected something else, leave it as it is.
            if (expected.IsSubsetOf(selected) || selected.Except(expected).Except(original, StringComparer.OrdinalIgnoreCase).Any())
                return;

            dynamic view = folderView;
            const int select = 1, ensureVisible = 8;
            foreach (string path in expected.Except(selected))
            {
                dynamic? item = view.Folder.ParseName(Path.GetFileName(path));
                if (item is not null && SamePath((string?)item.Path, path))
                    view.SelectItem(item, select | ensureVisible);
            }
        }

        private static List<string> SelectedPaths(object folderView)
        {
            var selection = new List<string>();
            foreach (dynamic item in ((dynamic)folderView).SelectedItems())
                if (item.Path is string path && Path.IsPathFullyQualified(path)) selection.Add(path);
            return selection;
        }

        public void Dispose()
        {
            _disposed = true;
            _settle.Stop();
            ClearPending();
            _messages.Message -= OnNotification;
            if (_registration != 0) SHChangeNotifyDeregister(_registration);
            _registration = 0;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NotifyEntry
        {
            public IntPtr Item;
            [MarshalAs(UnmanagedType.Bool)] public bool Recursive;
        }

        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern uint SHChangeNotifyRegister(IntPtr window, int sources, int events, int message,
            int entryCount, in NotifyEntry entries);

        [DllImport("shell32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SHChangeNotifyDeregister(uint registration);

        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern IntPtr SHChangeNotification_Lock(IntPtr change, uint processId, out IntPtr items, out int events);

        [DllImport("shell32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SHChangeNotification_Unlock(IntPtr change);
    }

    private static FolderViewLocation? ForegroundFolderView()
    {
        var info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
        if (!GetGUIThreadInfo(0, ref info) || ClassOf(info.Active) != "CabinetWClass" ||
            GetFolderView(info.Focus) is not { } view || info.Active != view.Window)
            return null;
        return view;
    }

    private static bool SamePath(string? a, string? b) =>
        string.Equals(a is null ? null : Path.TrimEndingDirectorySeparator(a),
            b is null ? null : Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);

    private static unsafe string? FileSystemPath(IntPtr item)
    {
        if (item == IntPtr.Zero) return null;
        var buffer = new char[32768];
        fixed (char* path = buffer)
            if (!SHGetPathFromIDListEx(item, path, (uint)buffer.Length, 0)) return null;
        int length = Array.IndexOf(buffer, '\0');
        return length > 0 ? new string(buffer, 0, length) : null;
    }

    private static readonly Guid FolderView2Id = new("1AF3A467-214F-4298-908E-06B03E0B39F9");

    private static unsafe bool ApplyCurrentSort(object browser, IntPtr expectedView)
    {
        IntPtr shellBrowser = QueryShellBrowser(browser);
        if (shellBrowser == IntPtr.Zero) return false;
        IntPtr shellView = IntPtr.Zero, folderView = IntPtr.Zero;
        try
        {
            // IShellBrowser::QueryActiveShellView and IOleWindow::GetWindow identify the exact native view.
            var queryView = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)(*(IntPtr**)shellBrowser)[15];
            if (queryView(shellBrowser, &shellView) < 0 || shellView == IntPtr.Zero) return false;
            var getWindow = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)(*(IntPtr**)shellView)[3];
            IntPtr viewWindow;
            if (getWindow(shellView, &viewWindow) < 0 || viewWindow != expectedView) return false;
            if (Marshal.QueryInterface(shellView, in FolderView2Id, out folderView) < 0 || folderView == IntPtr.Zero) return false;

            // IFolderView2 keeps the existing columns, direction and grouping when the same sort is reapplied.
            var methods = *(IntPtr**)folderView;
            var countColumns = (delegate* unmanaged[Stdcall]<IntPtr, int*, int>)methods[26];
            var setColumns = (delegate* unmanaged[Stdcall]<IntPtr, SortColumn*, int, int>)methods[27];
            var getColumns = (delegate* unmanaged[Stdcall]<IntPtr, SortColumn*, int, int>)methods[28];
            int count;
            if (countColumns(folderView, &count) < 0 || count is < 1 or > 32) return false;
            SortColumn* columns = stackalloc SortColumn[count];
            return getColumns(folderView, columns, count) >= 0 && setColumns(folderView, columns, count) >= 0;
        }
        finally
        {
            if (folderView != IntPtr.Zero) Marshal.Release(folderView);
            if (shellView != IntPtr.Zero) Marshal.Release(shellView);
            Marshal.Release(shellBrowser);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SortColumn
    {
        public Guid Format;
        public uint PropertyId;
        public int Direction;
    }

    [DllImport("shell32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern unsafe bool SHGetPathFromIDListEx(IntPtr item, char* path, uint pathLength, uint options);
}
