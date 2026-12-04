using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocuFlow.Core;
using DocuFlow.Infrastructure;

namespace DocuFlow.App;

/// <summary>
/// Ctrl+Alt+Space with nothing selected (Settings → Shortcuts → Use the clipboard): copied files open the wheel as
/// they are; a copied image (a screenshot, a picture from a browser) is saved as a PNG first, and its results go to the
/// File Explorer folder in front, the desktop, or Pictures.
/// </summary>
public partial class App
{
    /// <summary>Files for the wheel from the clipboard, with where results should go (null: next to the files).</summary>
    private static async Task<(FileSet Files, string? OutputFolder, string? Label)?> FromClipboardAsync(string? folderInFront)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return ReadClipboardData(Clipboard.GetDataObject(), folderInFront, DateTime.Now);
            }
            catch (COMException) when (attempt < 4)
            {
                await Task.Delay(40 * attempt); // Another app can briefly have the clipboard open.
            }
        }
    }

    private static (FileSet Files, string? OutputFolder, string? Label)? ReadClipboardData(
        IDataObject? data, string? folderInFront, DateTime capturedAt)
    {
        if (data is null) return null;
        if (data.GetData(DataFormats.FileDrop, autoConvert: true) is string[] paths)
        {
            var files = new FileSet(paths.Where(p => Path.IsPathFullyQualified(p) && (File.Exists(p) || Directory.Exists(p))));
            if (!files.IsEmpty) return (files, null, null);
        }

        if (SaveClipboardImage(data, capturedAt) is not { } capture) return null;
        string target = folderInFront ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures, Environment.SpecialFolderOption.DoNotVerify);
        return (new FileSet([capture.Path]), target, $"Copied image · {capture.Width} × {capture.Height}");
    }

    private static (string Path, int Width, int Height)? SaveClipboardImage(IDataObject data, DateTime capturedAt)
    {
        if (ReadClipboardImage(data) is not { } image) return null;
        return (WriteClipboardCapture(capturedAt, image.Write), image.Width, image.Height);
    }

    private static (Action<Stream> Write, int Width, int Height)? ReadClipboardImage(IDataObject data)
    {
        // Browsers and Snipping Tool can supply a PNG directly, including its original transparency.
        if (data.GetData("PNG", autoConvert: false) is MemoryStream png)
        {
            byte[] bytes = png.ToArray();
            BitmapFrame? frame = null;
            try
            {
                using var source = new MemoryStream(bytes, writable: false);
                var decoder = new PngBitmapDecoder(source, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                frame = decoder.Frames.FirstOrDefault();
            }
            catch (Exception ex) when (ex is FileFormatException or NotSupportedException or ArgumentException or COMException)
            {
                Log.Info($"Clipboard PNG unreadable ({ex.Message}); using the bitmap");
            }
            if (frame is not null) return (output => output.Write(bytes), frame.PixelWidth, frame.PixelHeight);
        }
        if (data.GetData(DataFormats.Bitmap, autoConvert: true) is not BitmapSource image) return null;

        // A plain bitmap (Print Screen, older apps) often says "fully transparent" for every pixel by mistake.
        BitmapSource bitmap = HasAlpha(image) && !AllTransparent(image) ? image : new FormatConvertedBitmap(image, PixelFormats.Bgr24, null, 0);
        if (!bitmap.IsFrozen) bitmap = (BitmapSource)bitmap.GetCurrentValueAsFrozen();
        return (output =>
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            encoder.Save(output);
        }, image.PixelWidth, image.PixelHeight);
    }

    private static string WriteClipboardCapture(DateTime capturedAt, Action<Stream> write)
    {
        string folder = ClipboardCaptures.Folder!;
        Directory.CreateDirectory(folder);
        CleanOldCaptures(folder);
        string name = $"Copied image {capturedAt:yyyy-MM-dd HH.mm.ss}.png";
        return SafeOutput.Write(Path.Combine(folder, name), new OutputOptions(OutputLocation.Folder, folder),
            newExtension: null, suffix: null, write, validate: _ => null);
    }

    private static bool HasAlpha(BitmapSource image) => image.Format == PixelFormats.Bgra32 || image.Format == PixelFormats.Pbgra32;

    private static bool AllTransparent(BitmapSource image)
    {
        var bgra = image.Format == PixelFormats.Bgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        int stride = bgra.PixelWidth * 4;
        var px = new byte[stride * bgra.PixelHeight];
        bgra.CopyPixels(px, stride, 0);
        for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) return false;
        return true;
    }

    /// <summary>Captures are only stepping stones: anything older than a day goes.</summary>
    private static void CleanOldCaptures(string folder)
    {
        DateTime cutoff = DateTime.UtcNow.AddDays(-1);
        foreach (var f in Directory.EnumerateFiles(folder, "Copied image *.png"))
        {
            try { if (File.GetLastWriteTimeUtc(f) < cutoff) File.Delete(f); } catch { /* in use: next time */ }
        }
    }
}
