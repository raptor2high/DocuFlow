namespace DocuFlow.UI.Settings;

internal static class ConversionCapabilities
{
    public static IReadOnlyList<CapabilityRow> Rows { get; } =
    [
        new("Images", "PNG, JPG, WEBP, BMP, TIFF, GIF, JFIF, DDS, TGA, QOI, JP2 (convert between any of these)"),
        new("More images", "Opens DDS, TGA, EXR, HDR, PSD, PSB, QOI, JPEG 2000, PCX, SGI, Sun Raster, PICT, WBMP, XBM, XPM, PBM, PGM, PPM, PNM, PAM, PFM, DPX, Cineon, FITS, farbfeld, CUR"),
        new("PDF", "Images to PDF (one each, or combined) · PDF pages to PNG or JPG"),
        new("Drawings", "CorelDRAW (.cdr, .cmx) to PDF, SVG, PNG, JPG, WebP, TIFF, BMP · built in"),
        new("Documents", "Documents to PDF (and DOCX, XLSX, PPTX) · PDF to Word · using Word, Excel, PowerPoint"),
        new("Video", "MP4, WMV · extract audio · compress (720p, 1080p, 480p, half size) · remove audio (via Windows Media Foundation)"),
        new("Audio", "MP3, M4A, WAV, WMA, FLAC, OGG (also from WhatsApp, Telegram and Discord voice notes) · compress (128/96/64 kbps) · mono/stereo"),
        new("Video editing", "Snapshot (middle frame as PNG) · join videos into one MP4 · animated GIF to MP4"),
        new("Find the BPM", "the tempo of any song or video, worked out on this PC"),
        new("Image tools", "Compress (50/75/25%, under 1 MB/500 KB/200 KB), resize (50%, 1920/1280/800 px), rotate right, rotate left, flip horizontal, flip vertical, rotate 180°, grayscale"),
        new("Text in images", "Copy text (offline text recognition, in your Windows languages) · set as wallpaper"),
        new("Background", "Remove it, put the subject on white, blur it like portrait mode, or make a sticker, on this PC (upgrade)"),
        new("Search the web", "Find where a picture appears online with Google Lens, Bing or TinEye, in one click (upgrade)"),
        new("Archives", "Zip any files or folders · extract ZIP, TAR, TAR.GZ/TGZ, GZ"),
        new("Metadata", "Info for any file · edit details (photos, music, video, Office) · remove all (JPG, PNG, MP3, FLAC) · remove location (JPG, PNG, HEIC, AVIF, WebP, TIFF)"),
        new("File actions", "Copy path or name, show in folder, copy to / move to a folder, share, open Terminal (files and folders)"),
        new("Rename", "Rename many files at once: pattern, numbering, date, find and replace, letter case (license)"),
        new("Upscale", "Make pictures 2× or 4× bigger and sharper, on this PC (upgrade)"),
        new("Blur", "Hide faces, text and number plates in a photo, on this PC (upgrade)"),
        new("Watermark", "Your text on many photos or PDFs at once (upgrade)"),
        new("Social", "Fit a photo as a square post, a story or a YouTube thumbnail (upgrade)"),
        new("Design", "Auto-enhance, a colour palette, a Windows icon, or a collage of several pictures (upgrade)"),
        new("PDF extras", "Sign, protect with a password, remove a password, page numbers and watermarks (upgrade)"),
        new("Folders", "Shrink a whole folder: every photo, video and PDF inside made smaller, in a copy"),
        new("Documents", "Pull out every picture from Word, PowerPoint, Excel, OpenDocument and PDF files"),
        new("Audiobook", "PDF, Word or text → MP3, read aloud by a Windows voice, on your PC"),
        new("Photo filters", "12 film looks (Vivid, Golden hour, Teal & orange, Film 98, Moody, B&W cinema...), on many photos at once"),
        new("Night mode", "A dark copy of a PDF, easy on the eyes; colours keep their hue"),
        new("Colour tags", "Tag files red, orange, yellow, green, blue or grey; the colour shows in Peek and on the Recent files wheel"),
        new("Snooze", "Snooze a file until later, tomorrow, Monday or next week: it pops back up then"),
        new("Presets", "Your own Convert options: format, size and quality in one click (upgrade)"),
        new("Your actions", "Your own programs and commands on the wheel, with the dropped files (2 free, more with the upgrade)"),
        new("Print", "Photos and PDFs, through Windows’ print dialog (Actions)"),
        new("Lock", "Put a password on any file: PDFs stay PDFs, Office files stay Office files, everything else becomes a password ZIP (upgrade)"),
        new("Web pages", "Save a link as PDF (Windows’ web engine, or a browser like Chrome)"),
    ];
}
