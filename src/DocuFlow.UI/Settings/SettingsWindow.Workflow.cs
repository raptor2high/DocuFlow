using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private void InitializeWorkflowPreviews()
    {
        BuildKeysPage();
        BuildDockPage();
        BuildWheelsPreview();
        BuildEditorPage();
        BuildScenesPage();
        Snippets.Children.Add(new TextSnippetsPage(_vm));
        BuildPeekPage();
        BuildAdvancedPage();
    }

    private void AddPeekSettings()
    {
        var toggle = KeyToggle("Peek shortcut", planned: false);
        toggle.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(SettingsViewModel.PeekEnabled)) { Mode = BindingMode.TwoWay });
        const string description = "Preview text files, images, PDFs and media, or see details for other items.";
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

    private void BuildEditorPage()
    {
        AddNumberedWorkflowList(EditorPage, "Three ways in",
        [
            "In File Explorer, right-click a picture or video, choose Open in DocuFlow, then pick Edit or Trim from the wheel.",
            "Drag a file and tap the wheel key (Shift by default). Choose Edit for a picture or Trim for a video.",
            "Open the Editor here to browse the new workspace. Opening a file directly in this workspace is planned.",
        ]);
        AddNumberedWorkflowList(EditorPage, "What it does",
        [
            "Pictures · Crop, adjust light and colour, and add text, arrows, boxes or pen strokes. Straightening, Looks, circles, numbered steps, blur and spotlight are planned.",
            "Drawings · Use Undo before saving. Moving, resizing and deleting individual marks are planned.",
            "Pixel art · Adjustable opacity, fill and a colour picker are planned.",
            "On-device AI · Background removal, magic eraser, upscaling and colourising old photos are planned for the Editor.",
            "Videos · Trim and save a selected range. Cutting out a section, mute, 2× speed, rotation, Reel 9:16, GIF, subtitles and still frames are planned for the Editor.",
            "Export · Save an edited copy and keep your original. An export size estimate is planned.",
        ]);
    }

    private void OnOpenEditor(object sender, RoutedEventArgs e) => _vm.OpenEditor();

    private void AddNumberedWorkflowList(Panel page, string title, string[] descriptions)
    {
        var heading = WorkflowText(title.ToUpperInvariant(), "Orbit.Text.Caption");
        heading.FontWeight = FontWeights.SemiBold;
        heading.Margin = new Thickness(2, 16, 0, 9);
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        page.Children.Add(heading);

        var items = new StackPanel();
        for (int i = 0; i < descriptions.Length; i++)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var number = WorkflowText((i + 1).ToString(), "Orbit.Text.BodyStrong");
            number.FontSize = 12;
            number.HorizontalAlignment = HorizontalAlignment.Center;
            number.VerticalAlignment = VerticalAlignment.Center;
            var badge = new Border
            {
                Width = 24, Height = 24, CornerRadius = new CornerRadius(12),
                Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top, Child = number,
            };
            badge.SetResourceReference(Border.BackgroundProperty, "Orbit.SurfaceAlt");
            row.Children.Add(badge);
            var text = WorkflowText(descriptions[i], "Orbit.Text.Body");
            text.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(text);
            items.Children.Add(row);
        }
        var card = WorkflowCard(items);
        card.Padding = new Thickness(18, 13, 18, 13);
        page.Children.Add(card);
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
