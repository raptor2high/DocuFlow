namespace DocuFlow.UI.Editor;

public partial class EditorWorkspaceWindow
{
    private sealed record CanvasPreset(string Title, string Detail, int OutlineWidth, int OutlineHeight);

    private static readonly CanvasPreset[] Presets =
    [
        new("Instagram post", "1080 × 1080", 56, 56),
        new("Portrait post", "1080 × 1350", 45, 56),
        new("Story / Reel", "1080 × 1920", 31, 56),
        new("YouTube thumbnail", "1280 × 720", 56, 31),
        new("Wallpaper", "1920 × 1080", 56, 31),
        new("A4 page", "2480 × 3508", 39, 56),
        new("Pixel art…", "Up to 4,096", 56, 56),
        new("Custom size…", "You pick", 56, 39),
    ];

    private sealed record HelpTopic(string Icon, string Title, string Summary, string Detail, int QuickLinkOrder = 0);
    private sealed record HelpGroup(string Title, HelpTopic[] Topics);

    private static readonly HelpGroup[] HelpGroups =
    [
        new("Getting started",
        [
            new("\uE8E5", "Open a picture", "Browse or drop a picture",
                "Choose Open a picture or drop one from File Explorer to preview it in its own tab.", 1),
            new("\uE8A7", "Start from a size", "Pick a preset or set the dimensions",
                "The Home presets show common sizes for posts, thumbnails, and print. Custom size will let you set the width and height."),
            new("\uE71E", "Zoom and move around", "Get a closer look at the canvas",
                "Use Ctrl + mouse wheel to zoom. Drag in Move mode when zoomed in, or choose Fit to see the whole picture."),
        ]),
        new("Editing",
        [
            new("\uE7A8", "Crop and straighten", "Frame the part you want to keep",
                "Press C or choose Crop. Pick an aspect ratio, drag a frame, and adjust its edges or angle. Press Enter to apply or Esc to cancel."),
            new("\uE706", "Adjust light and colour", "Change the look of a photo",
                "The Adjust menu groups light and colour controls. Looks lists preset styles."),
            new("\uE8FD", "Simple picture mode", "A smaller set of photo tools",
                "Simple picture mode is planned as a way to reach common adjustments from one place."),
            new("\uE8D2", "Add text, arrows and boxes", "Point things out, write on it",
                "The standalone workspace will include annotations. Existing markup tools are available through Edit on the file wheel.", 4),
            new("\uE890", "Hide private details", "Cover sensitive parts of a photo",
                "The planned blur tools will help cover details such as faces and text before exporting a copy."),
            new("\uE713", "More drawing tools", "Circles, numbered steps, and spotlight",
                "The standalone workspace will group related marks and highlights in the drawing tools."),
            new("\uE70F", "Pixel art and transparency", "Set the opacity of individual pixels",
                "Pixel art is planned to support a colour picker, fill, and opacity from 0 to 100%."),
        ]),
        new("AI tools",
        [
            new("\uEB9F", "Remove a background", "One click, on your PC",
                "The planned tool will create a transparent background and can reuse the same subject mask to blur the background.", 2),
            new("\uE75C", "Erase with the magic eraser", "People, wires, spots",
                "The planned eraser will fill a selected area using the surrounding image.", 3),
            new("\uE8A3", "Upscale and colourise", "Restore or enlarge a photo",
                "Upscaling and adding colour to black-and-white photos are planned as separate tools that run locally."),
        ]),
        new("Saving",
        [
            new("\uE7A7", "Undo and history", "Step back through edits",
                "Use Ctrl + Z to undo a crop or Ctrl + Y to redo it. The History tab shows the crops applied to the picture."),
            new("\uE74E", "Save and export", "Save a copy of your edited picture",
                "Choose Export to select a format, size, and destination, or press Ctrl + S to save a copy next to the original.", 5),
        ]),
        new("Privacy and availability",
        [
            new("\uE72E", "Where edits happen", "Processing on your PC",
                "The new Editor is designed to process your photos and videos on your device."),
            new("\uE734", "Tool availability", "Crop, straighten, and export",
                "Open a picture or try the bundled sample to crop and save a copy. Other editing tools currently show previews of their controls."),
        ]),
        new("Video",
        [
            new("\uE714", "Edit a video", "Trim footage and change its format",
                "Trim is already available from the file wheel. More standalone tools are planned, including rotation, mute, speed, and vertical video."),
        ]),
    ];

    private sealed record Shortcut(string Label, string Keys);
    private sealed record ShortcutGroup(string Title, Shortcut[] Shortcuts);

    private static readonly Shortcut[] QuickKeys =
    [
        new("Open", "Ctrl + O"),
        new("Paste a picture", "Ctrl + V"),
        new("Undo", "Ctrl + Z"),
        new("See the before", "Hold \\"),
        new("Export as…", "Ctrl + Shift + S"),
    ];

    private static readonly ShortcutGroup[] ShortcutGroupsData =
    [
        new("Files and canvas",
        [
            new("New canvas", "Ctrl + N"),
            QuickKeys[0],
            QuickKeys[1],
            new("Paste as a new picture", "Ctrl + Shift + V"),
            new("Save a copy", "Ctrl + S"),
            QuickKeys[4],
            new("Copy picture", "Ctrl + Shift + C"),
            new("Close tab", "Ctrl + W"),
        ]),
        new("Editing",
        [
            QuickKeys[2],
            new("Redo", "Ctrl + Y"),
            new("Crop", "C"),
            new("Apply crop", "Enter"),
            new("Cancel crop", "Esc"),
            new("Rotate left", "Ctrl + ["),
            new("Rotate right", "Ctrl + ]"),
            QuickKeys[3],
        ]),
    ];

    private enum MenuAction { Home, Help, Shortcuts, Feedback, Close, OpenPicture, ClosePicture }
    private sealed record EditorMenuItem(string Label, string? Keys = null, MenuAction? Action = null);
    private sealed record EditorMenu(string Title, EditorMenuItem?[] Commands);

    private static readonly EditorMenu[] Menus =
    [
        new("_File",
        [
            new("Home", "Ctrl + Shift + N", MenuAction.Home),
            new("New canvas…", "Ctrl + N"),
            new("Open…", "Ctrl + O", MenuAction.OpenPicture),
            new("Paste as new picture", "Ctrl + Shift + V"),
            null,
            new("Save a copy", "Ctrl + S"),
            new("Export as…", "Ctrl + Shift + S"),
            new("Copy picture", "Ctrl + Shift + C"),
            new("Show in folder"),
            null,
            new("Close tab", "Ctrl + W", MenuAction.ClosePicture),
            new("Close Editor", "Alt + F4", MenuAction.Close),
        ]),
        new("_Edit",
        [
            new("Undo", "Ctrl + Z"),
            new("Redo", "Ctrl + Y"),
            null,
            new("Copy picture", "Ctrl + Shift + C"),
            new("Paste as new picture", "Ctrl + Shift + V"),
            new("Place an image…"),
            new("Paste over canvas"),
            null,
            new("Clear drawings"),
            new("Restore original"),
        ]),
        new("_Image",
        [
            new("Rotate left", "Ctrl + ["),
            new("Rotate right", "Ctrl + ]"),
            new("Flip horizontally"),
            new("Flip vertically"),
            null,
            new("Crop", "C"),
            new("Resize…"),
            new("Black and white"),
            new("Remove red eye"),
            new("Reduce size for email"),
            new("Simple picture mode"),
        ]),
        new("Ad_just",
        [
            new("Light and colour"),
            new("Auto-enhance"),
            new("Black and white"),
            null,
            new("Reset adjustments"),
        ]),
        new("_Looks",
        [
            new("Vivid"), new("Warm"), new("Cool"), new("Golden hour"),
            new("Teal and orange"), new("Fade"), new("Moody"), new("Film 98"),
            new("Instant"), new("Sepia"), new("Mono"), new("Black-and-white cinema"),
            null,
            new("Show Looks panel"),
        ]),
        new("_AI",
        [
            new("Remove background"), new("White background"), new("Blur background"), new("Make a sticker"),
            null,
            new("Magic eraser"), new("Upscale 2×"), new("Upscale 4×"), new("Blur faces"), new("Colourise a photo"),
            null,
            new("Show AI tools"),
        ]),
        new("_View",
        [
            new("Zoom in"), new("Zoom out"), new("Fit on screen"), new("Actual size"),
            null,
            new("Compare with original", "Hold \\"),
            new("Simple picture mode"),
            new("Adjustments panel"),
        ]),
        new("_Help",
        [
            new("Help centre", Action: MenuAction.Help),
            new("Keyboard shortcuts", Action: MenuAction.Shortcuts),
            new("Send feedback", Action: MenuAction.Feedback),
        ]),
    ];
}
