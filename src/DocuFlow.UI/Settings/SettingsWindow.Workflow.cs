using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private sealed record WheelPreview(string Name, string Glyph, string Shortcut, string Description);

    private static readonly WheelPreview[] WheelPreviews =
    [
        new("Media wheel", "\uE8D6", "Ctrl+Alt+M", "Play, pause, skip tracks, and adjust volume. Show the current track with Spotify Like and Shuffle controls."),
        new("Quick toggles", "\uE9E9", "Ctrl+Alt+T", "Reach Wi-Fi, Bluetooth, dark mode, and the microphone from a wheel."),
        new("Clipboard wheel", "\uE77F", "Ctrl+Alt+V", "Paste from your eight most recent copied text, image, or file items."),
        new("Recent files", "\uE8B7", "Ctrl+Alt+R", "Open or drag out the last eight files you saved or downloaded."),
        new("Just deleted", "\uE74D", "Ctrl+Alt+Z", "Restore one of your last eight deleted files from the Recycle Bin."),
        new("Text wheel", "\uE8D2", "", "Insert reusable text from your snippets."),
    ];

    private void InitializeWorkflowPreviews()
    {
        BuildKeysPreview();
        BuildWheelsPreview();
        BuildEditorPreview();
        BuildScenesPreview();
    }

    private void OnExploreProTools(object sender, RoutedEventArgs e) => ShowPage("Upgrade");

    private void BuildKeysPreview()
    {
        AddWorkflowHeader(Keys, "Keys", "Find the current file wheel shortcut and preview the keys for planned tools.");
        AddWorkflowRow(Keys, "\uE777", "Reset all keys", "Restore the default assignments for all shortcuts.", WorkflowButton("Reset all keys", planned: true));
        var fileWheel = WorkflowButton("");
        fileWheel.SetBinding(ContentControl.ContentProperty, new Binding(nameof(SettingsViewModel.WheelShortcutText)));
        fileWheel.ToolTip = "Edit the file wheel shortcut in Shortcuts";
        fileWheel.Click += (_, _) => ShowPage("Shortcuts");
        var fileWheelHint = AddWorkflowRow(Keys, "\uE765", "File wheel", "", ShortcutControls("File wheel", fileWheel, planned: false));
        fileWheelHint.SetBinding(TextBlock.TextProperty, new Binding(nameof(SettingsViewModel.KeyboardShortcutHint)));

        AddWorkflowSection(Keys, "Planned shortcuts");
        AddWorkflowRow(Keys, "\uECA5", "Dock", "Open your pinned apps, websites, and folders.", ShortcutControls("Dock", WorkflowButton("Ctrl+Alt+D", planned: true)));
        AddWorkflowRow(Keys, "\uE7FC", "Scenes", "Choose a saved workspace.", ShortcutControls("Scenes", WorkflowButton("Ctrl+Alt+S", planned: true)));
        foreach (var wheel in WheelPreviews)
            AddWorkflowRow(Keys, wheel.Glyph, wheel.Name, wheel.Description, ShortcutControls(wheel.Name,
                WorkflowButton(wheel.Shortcut.Length == 0 ? "Unassigned" : wheel.Shortcut, planned: true)));
    }

    private void BuildWheelsPreview()
    {
        AddWorkflowHeader(Wheels, "Wheels", "Planned wheels for tasks beyond the existing file wheel.");
        foreach (var wheel in WheelPreviews)
        {
            AddWorkflowRow(Wheels, wheel.Glyph, wheel.Name, wheel.Description,
                ShortcutControls(wheel.Name, WorkflowButton(wheel.Shortcut.Length == 0 ? "Unassigned" : wheel.Shortcut, planned: true)));
            if (wheel == WheelPreviews[0]) AddPlaylistPreview();
        }
    }

    private void AddPlaylistPreview()
    {
        var playlists = new StackPanel();
        playlists.Children.Add(WorkflowText("Spotify playlists", "Orbit.Text.BodyStrong"));
        playlists.Children.Add(WorkflowText("Choose Liked Songs or add a playlist by link. Planned.", "RowHint"));
        var controls = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var likedSongs = WorkflowButton("Liked Songs", planned: true);
        likedSongs.Margin = new Thickness(0, 0, 8, 4);
        controls.Children.Add(likedSongs);
        var playlistLink = new TextBox
        {
            Text = "Paste a Spotify playlist link",
            Width = 208,
            IsEnabled = false,
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(0, 0, 8, 4),
        };
        playlistLink.SetResourceReference(Control.BackgroundProperty, "Orbit.SurfaceAlt");
        playlistLink.SetResourceReference(Control.BorderBrushProperty, "Orbit.Stroke");
        playlistLink.SetResourceReference(Control.ForegroundProperty, "Orbit.TextSecondary");
        AutomationProperties.SetName(playlistLink, "Spotify playlist link");
        controls.Children.Add(playlistLink);
        var addPlaylist = WorkflowButton("Add", planned: true);
        addPlaylist.Margin = new Thickness(0, 0, 0, 4);
        controls.Children.Add(addPlaylist);
        playlists.Children.Add(controls);
        var card = WorkflowCard(playlists);
        card.Margin = new Thickness(22, 0, 0, 14);
        Wheels.Children.Add(card);
    }

    private void BuildEditorPreview()
    {
        AddWorkflowHeader(EditorPage, "Editor", "Find the tools available through the file wheel and preview the standalone editor.");
        var example = new Image
        {
            Source = new BitmapImage(new Uri("pack://application:,,,/DocuFlow.UI;component/Assets/editor-preview.jpg")),
            MaxHeight = 300,
            Stretch = Stretch.Uniform,
        };
        AutomationProperties.SetName(example, "DocuFlow photo editor showing a crop grid");
        ToolTipService.SetToolTip(example, "Preview of the current DocuFlow photo editor");
        EditorPage.Children.Add(WorkflowCard(example));

        AddWorkflowSection(EditorPage, "Ways to open the editor");
        AddWorkflowRow(EditorPage, "\uE70F", "Open the standalone editor", "Open a file or drop it into the editor.", WorkflowButton("Open Editor", planned: true));
        AddWorkflowRow(EditorPage, "\uE8B7", "Edit from File Explorer", "Open the editor from the right-click menu.", WorkflowButton("Planned", planned: true));
        AddWorkflowRow(EditorPage, "\uE7F4", "Edit from the file wheel", "Drag a supported image, tap Shift to open the wheel, then choose Edit from Tools.");

        AddWorkflowSection(EditorPage, "Available from the file wheel");
        AddWorkflowRow(EditorPage, "\uE91B", "Crop and adjust photos", "Choose Edit on the image wheel to crop or change brightness, contrast, saturation, or warmth.");
        AddWorkflowRow(EditorPage, "\uE76D", "Mark up images", "Add text, arrows, boxes, or freehand lines. Cover or pixelate private areas.");
        AddWorkflowRow(EditorPage, "\uE8B2", "Trim video and audio", "Choose Trim on the file wheel to save a selected section.");

        AddWorkflowSection(EditorPage, "Planned editing tools");
        AddWorkflowRow(EditorPage, "\uE790", "Straighten and use Looks", "Level a photo and apply preset adjustments.");
        AddWorkflowRow(EditorPage, "\uE70F", "More markup tools", "Add circles and numbered steps, blur an area, or spotlight part of the image. Move, resize, or delete existing marks.");
        AddWorkflowRow(EditorPage, "\uE91F", "Remove the background", "Isolate the subject from the rest of the image.");
        AddWorkflowRow(EditorPage, "\uE2B1", "Draw pixel art", "Paint with adjustable opacity from 0–100%, fill areas, and pick colours from the image.");
        AddWorkflowRow(EditorPage, "\uE8C6", "Cut sections from a video", "Remove a section from within a clip.");
    }

    private void BuildScenesPreview()
    {
        AddWorkflowHeader(Scenes, "Scenes", "Save a workspace and bring it back later. Scene switching is planned.");
        AddWorkflowRow(Scenes, "\uE765", "Open the scene picker", "Choose a saved workspace from the Scenes wheel.", WorkflowButton("Ctrl+Alt+S", planned: true));

        AddWorkflowSection(Scenes, "Example scenes");
        var examples = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -8, 10) };
        foreach (var (title, glyph) in new[] { ("Gaming", "\uE7FC"), ("Work", "\uE821"), ("Study", "\uE7BE"), ("Chill", "\uE8D6") })
        {
            var preview = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var icon = WorkflowText(glyph, "RowGlyph");
            icon.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Accent");
            preview.Children.Add(icon);
            preview.Children.Add(WorkflowText(title, "Orbit.Text.BodyStrong"));
            var tile = WorkflowCard(preview);
            tile.Margin = new Thickness(0, 0, 8, 8);
            tile.MinHeight = 68;
            examples.Children.Add(tile);
        }
        Scenes.Children.Add(examples);
        AddWorkflowRow(Scenes, "\uE710", "Save your first scene", "Give a workspace a name so you can return to it later.",
            WorkflowButton("Create scene", planned: true));
    }

    private void AddWorkflowHeader(Panel page, string title, string description)
    {
        var heading = WorkflowText(title, "Orbit.Text.Subtitle");
        heading.Margin = new Thickness(2, 0, 0, 5);
        page.Children.Add(heading);
        var hint = WorkflowText(description, "RowHint");
        hint.Margin = new Thickness(2, 0, 0, 16);
        page.Children.Add(hint);
    }

    private void AddWorkflowSection(Panel page, string title) => page.Children.Add(WorkflowText(title, "Orbit.SectionHeader"));

    private TextBlock AddWorkflowRow(Panel page, string glyph, string title, string description, FrameworkElement? action = null)
    {
        var row = new DockPanel();
        row.Children.Add(WorkflowText(glyph, "RowGlyph"));
        if (action is not null)
        {
            DockPanel.SetDock(action, Dock.Right);
            action.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(action);
        }
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(WorkflowText(title, "RowTitle"));
        var hint = WorkflowText(description, "RowHint");
        hint.Margin = new Thickness(0, 2, 0, 0);
        labels.Children.Add(hint);
        row.Children.Add(labels);
        page.Children.Add(WorkflowCard(row));
        return hint;
    }

    private Border WorkflowCard(UIElement content) => new() { Style = (Style)FindResource("SettingsCard"), Child = content };

    private TextBlock WorkflowText(string text, string style) => new()
    {
        Text = text,
        Style = (Style)FindResource(style),
        TextWrapping = TextWrapping.Wrap,
    };

    private StackPanel ShortcutControls(string name, Button shortcut, bool planned = true)
    {
        var toggle = new CheckBox
        {
            Style = (Style)FindResource("Orbit.ToggleSwitch"),
            IsEnabled = !planned,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(9, 0, 0, 0),
        };
        AutomationProperties.SetName(toggle, $"{name} shortcut");
        if (planned)
        {
            toggle.ToolTip = "Planned shortcut";
            ToolTipService.SetShowOnDisabled(toggle, true);
        }
        else
        {
            toggle.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,
                new Binding(nameof(SettingsViewModel.KeyboardShortcut)));
        }
        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        controls.Children.Add(shortcut);
        controls.Children.Add(toggle);
        return controls;
    }

    private Button WorkflowButton(string text, bool planned = false)
    {
        var button = new Button
        {
            Content = text,
            Style = (Style)FindResource("Orbit.Button.Standard"),
            IsEnabled = !planned,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (planned)
        {
            button.ToolTip = "Planned feature";
            ToolTipService.SetShowOnDisabled(button, true);
        }
        return button;
    }
}
