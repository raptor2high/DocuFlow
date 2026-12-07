using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private void BuildPeekPage()
    {
        AddWorkflowHeader(Peek, "Peek", "Select a file in File Explorer or on your desktop and press Space to see a larger preview.");
        Peek.Children.Add(new LoopingDemo("Peek", "peek-preview.mp4", 670, 356) { Margin = new Thickness(0, 14, 0, 25) });

        var toggle = KeyToggle("Peek with Space", planned: false);
        toggle.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(SettingsViewModel.PeekEnabled)) { Mode = BindingMode.TwoWay });
        var labels = AddKeyCard("\uE890", "Peek with Space",
            "Use Space in the File Explorer file list or on the desktop. While typing or renaming, Space works as usual.",
            toggle, page: Peek);
        var status = WorkflowText("", "RowHint");
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(SettingsViewModel.PeekShortcutNotice)));
        var noticeStyle = new Style(typeof(TextBlock), status.Style);
        var emptyNotice = new DataTrigger { Binding = new Binding(nameof(SettingsViewModel.PeekShortcutNotice)), Value = null };
        emptyNotice.Setters.Add(new Setter(VisibilityProperty, Visibility.Collapsed));
        noticeStyle.Triggers.Add(emptyNotice);
        status.Style = noticeStyle;
        labels.Children.Add(status);

        AddPeekList("How it works",
        [
            "Select a file in File Explorer or on your desktop.",
            "Press Space to open the preview.",
            "Select several files and use the left and right arrows to browse them.",
            "Press Space or Esc to close Peek, or choose Open to open the item in its app.",
        ]);
        AddPeekList("What it shows",
        [
            "Photos, including WebP and iPhone photos (HEIC) when Windows has the matching codec.",
            "Play or pause supported videos and music inside Peek.",
            "Browse PDF pages using the page controls.",
            "Read and copy plain text, notes and code.",
            "See a Windows icon and file details for folders and other file types.",
        ]);
    }

    private void AddPeekList(string title, string[] descriptions)
    {
        var heading = WorkflowText(title.ToUpperInvariant(), "Orbit.Text.Caption");
        heading.FontWeight = FontWeights.SemiBold;
        heading.Margin = new Thickness(2, 16, 0, 9);
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        Peek.Children.Add(heading);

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
        Peek.Children.Add(card);
    }
}
