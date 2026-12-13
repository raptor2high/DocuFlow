using System.Windows;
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

        AddNumberedWorkflowList(Peek, "How it works",
        [
            "Select a file in File Explorer or on your desktop.",
            "Press Space to open the preview.",
            "Select several files and use the left and right arrows to browse them.",
            "Press Space or Esc to close Peek, or choose Open to open the item in its app.",
        ]);
        AddNumberedWorkflowList(Peek, "What it shows",
        [
            "Photos, including WebP and iPhone photos (HEIC) when Windows has the matching codec.",
            "Play or pause supported videos and music inside Peek.",
            "Browse PDF pages using the page controls.",
            "Read and copy plain text, notes and code.",
            "See a Windows icon and file details for folders and other file types.",
        ]);
    }
}
