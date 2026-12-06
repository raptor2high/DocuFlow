using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private void InitializeWorkflowPreviews()
    {
        BuildKeysPage();
        BuildDockPage();
        BuildWheelsPreview();
        BuildEditorPreview();
        BuildScenesPage();
        AddWorkflowHeader(Peek, "Peek", "Preview selected items in File Explorer or on the desktop.");
        AddPeekSettings(Peek, keyCard: false);
    }

    private void AddPeekSettings(Panel page, bool keyCard)
    {
        var toggle = KeyToggle("Peek shortcut", planned: false);
        toggle.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(SettingsViewModel.PeekEnabled)) { Mode = BindingMode.TwoWay });
        const string description = "Preview text files, images, PDFs and media, or see details for other items.";
        if (keyCard)
        {
            var spaceLabel = WorkflowText("Space", "Orbit.Text.Body");
            spaceLabel.TextAlignment = TextAlignment.Center;
            AutomationProperties.SetHelpText(spaceLabel, "Built-in Peek shortcut for File Explorer and the desktop.");
            var space = new Border
            {
                Width = 152, MinHeight = 34, Padding = new Thickness(8, 3, 8, 3), CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1), Child = spaceLabel,
                ToolTip = "Press Space to open or close Peek in File Explorer or on the desktop.",
            };
            space.SetResourceReference(Border.BackgroundProperty, "Orbit.SurfaceAlt");
            space.SetResourceReference(Border.BorderBrushProperty, "Orbit.Stroke");
            spaceLabel.VerticalAlignment = VerticalAlignment.Center;
            var labels = AddKeyCard("\uE7B3", "Peek", description, KeyControls(space, toggle));
            var status = KeyStatus("");
            status.SetBinding(TextBlock.TextProperty, new Binding(nameof(SettingsViewModel.PeekShortcutStatus)));
            labels.Children.Add(status);
        }
        else
        {
            AddWorkflowRow(page, "\uE7B3", "Enable Peek", description, toggle);
            var status = WorkflowText("", "RowHint");
            status.Margin = new Thickness(4, 4, 0, 0);
            status.SetBinding(TextBlock.TextProperty, new Binding(nameof(SettingsViewModel.PeekShortcutStatus)));
            page.Children.Add(status);
        }
    }

    private void OnExploreProTools(object sender, RoutedEventArgs e) => ShowPage("Upgrade");

    private void BuildWheelsPreview()
    {
        AddWorkflowHeader(Wheels, "Wheels", "Open and manage DocuFlow’s wheels.");
        var open = WorkflowButton("Open Media wheel");
        open.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanOpenMediaWheel)));
        open.Click += (_, _) => _vm.OpenMediaWheel();
        AddWorkflowRow(Wheels, "\uE8D6", "Media wheel",
            "See what’s playing, control playback, and adjust Windows volume. Shuffle is available when the player supports it.", open);
        var status = WorkflowText("", "RowHint");
        status.Margin = new Thickness(4, 0, 0, 12);
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(SettingsViewModel.MediaWheelShortcutStatus)));
        Wheels.Children.Add(status);
        AddPlaylistPreview();
        var quickToggles = WorkflowButton("Open Quick toggles");
        quickToggles.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanOpenQuickToggles)));
        quickToggles.Click += (_, _) => _vm.OpenQuickToggles();
        AddWorkflowRow(Wheels, "\uE9E9", "Quick toggles", "Control Wi-Fi, Bluetooth, Windows dark mode, your default microphone, desktop icons, and Stay awake.", quickToggles);
        var quickStatus = WorkflowText("", "RowHint");
        quickStatus.Margin = new Thickness(4, 0, 0, 12);
        quickStatus.SetBinding(TextBlock.TextProperty, new Binding(nameof(SettingsViewModel.QuickTogglesShortcutStatus)));
        Wheels.Children.Add(quickStatus);
        var clipboard = WorkflowButton("Open Clipboard wheel");
        clipboard.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanOpenClipboardWheel)));
        clipboard.Click += (_, _) => _vm.OpenClipboardWheel();
        AddWorkflowRow(Wheels, "\uE77F", "Clipboard wheel", "Choose from up to eight recent text, image, and file copies. Open the wheel with its shortcut to paste directly into the app you’re using.", clipboard);
        var history = KeyToggle("Keep clipboard history for the Clipboard wheel", planned: false);
        history.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(SettingsViewModel.ClipboardHistoryEnabled)) { Mode = BindingMode.TwoWay });
        AddWorkflowRow(Wheels, "\uE8A5", "Clipboard history", "Keep copies in memory while DocuFlow runs. Turning history off clears DocuFlow’s saved copies.", history);
        var recent = WorkflowButton("Open Recent files");
        recent.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanOpenRecentFiles)));
        recent.Click += (_, _) => _vm.OpenRecentFiles();
        AddWorkflowRow(Wheels, "\uE823", "Recent files", "Open or drag to copy up to eight recent downloads and saves. Saved files follow your Windows recent-item preference.", recent);
        var deleted = WorkflowButton("Open Just deleted");
        deleted.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanOpenJustDeleted)));
        deleted.Click += (_, _) => _vm.OpenJustDeleted();
        AddWorkflowRow(Wheels, "\uE74D", "Just deleted", "Restore one of the eight most recent files or folders in the Recycle Bin to its original location.", deleted);
        var closed = WorkflowButton("Open Just closed");
        closed.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanOpenJustClosed)));
        closed.Click += (_, _) => _vm.OpenJustClosed();
        AddWorkflowRow(Wheels, "\uE7A7", "Just closed", "Reopen up to eight recently closed folders, saved documents, and app windows.", closed);
        var closedHistory = KeyToggle("Keep Just closed history", planned: false);
        closedHistory.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(SettingsViewModel.JustClosedHistoryEnabled)) { Mode = BindingMode.TwoWay });
        AddWorkflowRow(Wheels, "\uE81C", "Just closed history", "Keeps closures in memory. Turning it off, pausing, or quitting DocuFlow clears the list.", closedHistory);
        var text = WorkflowButton("Open Text wheel");
        text.SetBinding(IsEnabledProperty, new Binding(nameof(SettingsViewModel.CanOpenTextWheel)));
        text.Click += (_, _) => _vm.OpenTextWheel();
        AddWorkflowRow(Wheels, "\uE8D2", "Text wheel", "Paste or type text to open the wheel. Set up a selection shortcut in Keys.", text);
        var reminders = WorkflowButton("Manage reminders");
        reminders.Click += (_, _) => _vm.OpenTextReminders();
        AddWorkflowRow(Wheels, "\uEA8F", "Text reminders", "View, snooze, or remove reminders created with Text wheel.", reminders);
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
