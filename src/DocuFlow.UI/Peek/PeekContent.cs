using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using DocuFlow.Windows.Shell;
using Windows.Data.Pdf;
using Windows.Storage.Streams;
using StorageFile = Windows.Storage.StorageFile;

namespace DocuFlow.UI.Peek;

internal sealed record PeekContent(string Details, BitmapSource? Image = null, string? Text = null,
    bool Media = false, uint Pages = 0, bool IconOnly = false, string? Message = null)
{
    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
        { ".jpg", ".jpeg", ".jpe", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".avif", ".ico", ".jxr", ".wdp" };
    private static readonly HashSet<string> TextFiles = new(StringComparer.OrdinalIgnoreCase)
        { ".txt", ".md", ".csv", ".tsv", ".log", ".ini", ".json", ".xml", ".yaml", ".yml", ".html", ".css", ".js", ".cs", ".py", ".sql", ".ps1", ".toml", ".srt", ".vtt", ".svg" };
    private static readonly HashSet<string> MediaFiles = new(StringComparer.OrdinalIgnoreCase)
        { ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm", ".mp3", ".wav", ".flac", ".m4a", ".wma", ".aac" };

    public static async Task<PeekContent> LoadAsync(PeekItem item, uint page, CancellationToken ct)
    {
        string details = item.Folder ? "Folder" : "File";
        try
        {
            if (!Path.IsPathFullyQualified(item.Path))
                return new("Windows item", item.IsKnownSystemItem ? PeekIcons.Get(item.Path, true) : null, IconOnly: true);

            ct.ThrowIfCancellationRequested();
            var attributes = File.GetAttributes(item.Path);
            bool folder = (attributes & FileAttributes.Directory) != 0;
            string extension = Path.GetExtension(item.Path);
            details = folder ? "Folder" : extension.Length == 0 ? "File" : extension[1..].ToUpperInvariant();
            if (!folder) details += $" · {FormatSize(new FileInfo(item.Path).Length)}";
            details += $" · Modified {File.GetLastWriteTime(item.Path):g}";
            const FileAttributes recallOnOpen = (FileAttributes)0x00040000, recallOnDataAccess = (FileAttributes)0x00400000;
            if ((attributes & (FileAttributes.Offline | recallOnOpen | recallOnDataAccess)) != 0)
                return new(details, IconOnly: true, Message: "This file is online only. Open it to download the content.");

            if (folder) return new(details, PeekIcons.Get(item.Path, false), IconOnly: true);
            if (Images.Contains(extension))
            {
                using var input = OpenRead(item.Path);
                return new(details, Decode(input, 1600));
            }
            if (TextFiles.Contains(extension))
            {
                using var input = OpenRead(item.Path);
                using var reader = new StreamReader(input, detectEncodingFromByteOrderMarks: true);
                var sample = new char[256 * 1024 + 1];
                int count = await reader.ReadBlockAsync(sample.AsMemory(), ct);
                if (sample.AsSpan(0, count).Contains('\0'))
                    return new(details, PeekIcons.Get(item.Path, false), IconOnly: true, Message: "This file doesn’t contain readable plain text.");
                return new(details, Text: new string(sample, 0, Math.Min(count, sample.Length - 1)),
                    Message: count == sample.Length ? "Showing the first 256 Ki characters." : null);
            }
            if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                var source = await StorageFile.GetFileFromPathAsync(item.Path).AsTask(ct);
                var pdf = await PdfDocument.LoadFromFileAsync(source).AsTask(ct);
                if (pdf.PageCount == 0) return new(details, IconOnly: true, Message: "This PDF has no pages.");
                using var current = pdf.GetPage(Math.Min(page, pdf.PageCount - 1));
                using var buffer = new InMemoryRandomAccessStream();
                double scale = 1500 / Math.Max(current.Size.Width, current.Size.Height);
                await current.RenderToStreamAsync(buffer, new PdfPageRenderOptions
                {
                    DestinationWidth = (uint)Math.Max(1, Math.Round(current.Size.Width * scale)),
                    DestinationHeight = (uint)Math.Max(1, Math.Round(current.Size.Height * scale)),
                }).AsTask(ct);
                buffer.Seek(0);
                using var input = buffer.AsStreamForRead();
                return new(details, Decode(input), Pages: pdf.PageCount);
            }
            if (MediaFiles.Contains(extension)) return new(details, Media: true);
            return new(details, PeekIcons.Get(item.Path, false), IconOnly: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or
            NotSupportedException or ArgumentException or FormatException or InvalidOperationException or System.Security.SecurityException)
        {
            return new(details, IconOnly: true, Message: "This item is unavailable or can’t be previewed. Try opening it in its app.");
        }
    }

    private static FileStream OpenRead(string path) => new(path, FileMode.Open, FileAccess.Read,
        FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan);

    private static BitmapSource Decode(Stream stream, int width = 0)
    {
        bool portrait = false;
        if (width > 0)
        {
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            portrait = frame.PixelHeight > frame.PixelWidth;
            width = Math.Min(width, Math.Max(frame.PixelHeight, frame.PixelWidth));
            stream.Position = 0;
        }
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.StreamSource = stream;
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        if (portrait) bitmap.DecodePixelHeight = width;
        else bitmap.DecodePixelWidth = width;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes.ToString("N0", CultureInfo.CurrentCulture)} B",
        < 1024 * 1024 => $"{bytes / 1024d:N1} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024d * 1024):N1} MB",
        _ => $"{bytes / (1024d * 1024 * 1024):N1} GB",
    };
}

internal static class PeekIcons
{
    public static BitmapSource? Get(string path, bool systemItem)
    {
        var info = new ShellFileInfo();
        const uint icon = 0x100, systemIndex = 0x4000, pidlFlag = 0x8;
        IntPtr id = IntPtr.Zero;
        try
        {
            bool found;
            uint size = (uint)Marshal.SizeOf<ShellFileInfo>();
            if (systemItem)
            {
                if (SHParseDisplayName(path, IntPtr.Zero, out id, 0, out _) < 0) return null;
                found = SHGetFileInfo(id, 0, ref info, size, systemIndex | pidlFlag) != IntPtr.Zero;
            }
            else found = SHGetFileInfo(path, 0, ref info, size, systemIndex) != IntPtr.Zero;
            if (!found) return null;

            var iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
            if (SHGetImageList(4, in iid, out IntPtr list) >= 0 && list != IntPtr.Zero)
            {
                try { info.Handle = ImageList_GetIcon(list, info.Index, 1); }
                finally { Marshal.Release(list); }
            }
            if (info.Handle == IntPtr.Zero)
            {
                if (systemItem) SHGetFileInfo(id, 0, ref info, size, icon | pidlFlag);
                else SHGetFileInfo(path, 0, ref info, size, icon);
            }
            if (info.Handle == IntPtr.Zero) return null;
            var bitmap = Imaging.CreateBitmapSourceFromHIcon(info.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            bitmap.Freeze();
            return bitmap;
        }
        finally
        {
            if (id != IntPtr.Zero) Marshal.FreeCoTaskMem(id);
            if (info.Handle != IntPtr.Zero) DestroyIcon(info.Handle);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileInfo
    {
        public IntPtr Handle;
        public int Index;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string Type;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SHGetFileInfo(string path, uint attr, ref ShellFileInfo info, uint size, uint flags);
    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW")] private static extern IntPtr SHGetFileInfo(IntPtr id, uint attr, ref ShellFileInfo info, uint size, uint flags);
    [DllImport("shell32.dll")] private static extern int SHGetImageList(int kind, in Guid iid, out IntPtr list);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHParseDisplayName(string name, IntPtr context, out IntPtr id, uint attributes, out uint mask);
    [DllImport("comctl32.dll")] private static extern IntPtr ImageList_GetIcon(IntPtr list, int index, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
}
