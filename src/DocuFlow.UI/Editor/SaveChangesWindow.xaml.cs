using System.Windows;
using System.Windows.Automation;

namespace DocuFlow.UI.Editor;

internal partial class SaveChangesWindow : Window
{
    internal enum Choice { Cancel, Discard, Save }

    internal Choice Selection { get; private set; }

    internal SaveChangesWindow(Window owner, string documentName, bool hasOriginal)
    {
        InitializeComponent();
        Owner = owner;
        Heading.Text = $"Save your changes to {documentName}?";
        AutomationProperties.SetName(this, Heading.Text);
        Explanation.Text = hasOriginal
            ? "Closing without saving will discard your changes. Save creates an edited copy beside the original."
            : "Closing without saving will discard your changes. Save lets you choose where to save an edited copy.";
    }

    private void OnDiscard(object sender, RoutedEventArgs e)
    {
        Selection = Choice.Discard;
        DialogResult = true;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        Selection = Choice.Save;
        DialogResult = true;
    }
}
