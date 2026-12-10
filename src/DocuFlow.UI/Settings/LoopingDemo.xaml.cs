using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DocuFlow.UI.Settings;

internal partial class LoopingDemo : UserControl
{
    private readonly Uri _previewSource;

    public LoopingDemo(string name, string fileName, int width, int height, int maxWidth = 570)
    {
        _previewSource = new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", fileName));
        InitializeComponent();
        Frame.Width = width;
        Frame.Height = height;
        Viewport.MaxWidth = maxWidth;
        AutomationProperties.SetName(this, $"{name} demonstration");
        Unavailable.Text = $"The {name} preview couldn’t play.";
        Loaded += (_, _) => UpdatePlayback();
        IsVisibleChanged += (_, _) => UpdatePlayback();
    }

    private void UpdatePlayback()
    {
        if (!IsLoaded) return;
        if (!IsVisible)
        {
            Video.Close();
            Video.Source = null;
            return;
        }
        if (Video.Source is not null) return;

        Unavailable.Visibility = Visibility.Collapsed;
        Video.Source = _previewSource;
        Video.Play();
    }

    private void OnMediaEnded(object sender, RoutedEventArgs e)
    {
        if (!IsVisible || Video.Source is null) return;
        Video.Position = TimeSpan.Zero;
        Video.Play();
    }

    private void OnMediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        if (IsVisible && Video.Source is not null) Unavailable.Visibility = Visibility.Visible;
    }
}
