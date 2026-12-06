using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace DocuFlow.UI.Settings;

public partial class PeekDemo : UserControl
{
    private static readonly Uri PreviewSource = new(Path.Combine(AppContext.BaseDirectory, "Assets", "peek-preview.mp4"));

    public PeekDemo()
    {
        InitializeComponent();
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
        Video.Source = PreviewSource;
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
