using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DocuFlow.UI.Settings;

public partial class SettingsWindow
{
    private sealed record NavigationEntry(string Page, string Title, string Glyph, string SearchTerms = "")
    {
        public ImageSource? Icon { get; init; }
    }
    private sealed record NavigationGroup(string Title, NavigationEntry[] Entries);
    private sealed record PlannedFeature(string Description, string Setting, string Action);

    private static readonly NavigationGroup[] Groups =
    [
        new("General",
        [
            new("General", "General", "\uE713", "explorer steady clicks startup sign-in completion notifications output undo guide tour rate extra tools"),
            new("Appearance", "Appearance", "\uE790", "theme light dark accent glass wheel size"),
            new("Shortcuts", "Shortcuts", "\uE765", "hotkey gesture mouse wheel key file under pointer clipboard paste file right-click context menu rename re-sort macros"),
            new("Keys", "Keys", "\uE765", "keyboard key bindings reset all keys input lock sleep in these apps add an app excluded apps Quick toggles Just closed Just deleted Recent files Media wheel Clipboard wheel Text wheel Peek"),
        ]),
        new("Files",
        [
            new("Wheel", "Wheel", "\uE7F4", "convert tools actions menu"),
            new("Editor", "Editor", "\uE70F", "photo image markup edit crop looks straighten background pixel art video trim"),
            new("Conversions", "Conversions", "\uE8AB", "formats outputs where new files are saved choose folder JPG JPEG quality presets watch folders"),
            new("MyActions", "Your actions", "\uE945", "custom commands"),
        ]),
        new("Pro",
        [
            new("Dock", "Dock", "\uECA5", "launch app folder shortcut"),
            new("Wheels", "Wheels", "\uE9E9", "custom radial menus media spotify quick toggles clipboard recent files just deleted recycle bin just closed reopen history text wheel"),
            new("Scenes", "Scenes", "\uE7FC", "workspace presets"),
            new("Snippets", "Text snippets", "\uE8D2", "text expansion typing shortcuts snippets saved replies email address sign-off templates date time day clipboard practice"),
            new("Peek", "Peek", "\uE890", "preview file"),
            new("ScreenCorners", "Screen corners", "\uE740", "hot corners actions drag drop OneDrive USB copy move print share corner app"),
        ]),
        new("App",
        [
            new("Advanced", "Advanced", "\uE90F", "light mode slower PC performance graphics card GPU AI extended drag detection detailed logging sync folder settings code copy paste export import restore backups logs settings file reset usage stats privacy"),
            new("Upgrade", "Upgrade", "\uE8D7", "pro plans"),
            new("Support", "Buy me a coffee", "\uEB51", "support contribute"),
            new("About", "About", "\uE946", "licence license version support feedback copy details quit community Discord upgrade updates Store whats new privacy"),
        ]),
    ];

    private static readonly NavigationEntry Tutorials = new("Tutorials", "Tutorials", "\uE768", "guide lessons practice");
    private static readonly Dictionary<string, PlannedFeature> PlannedFeatures = new(StringComparer.Ordinal)
    {
        ["Upgrade"] = new("Manage access to DocuFlow Pro.", "DocuFlow Pro", "View plans"),
        ["Support"] = new("Help support the development of DocuFlow.", "Contribute to DocuFlow", "Contribute"),
        ["Tutorials"] = new("Browse guided lessons for DocuFlow.", "Tutorial library", "Browse tutorials"),
    };

    public static IReadOnlyList<string> PageNames { get; } = [.. Groups.SelectMany(group => group.Entries).Select(entry => entry.Page), Tutorials.Page];

    private readonly Dictionary<string, ListBoxItem> _navigationRows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ListBoxItem> _navigationHeaders = new(StringComparer.Ordinal);
    private string? _displayedPage;
    private readonly TranslateTransform _pageOffset = new();

    private void InitializeNavigation()
    {
        Pages.RenderTransform = _pageOffset;
        var style = (Style)FindResource("SettingsNavItem");
        var template = (DataTemplate)FindResource("SettingsNavEntry");
        var icons = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/DocuFlow.UI;component/Settings/SidebarIcons.xaml"),
        };
        TutorialsIcon.Source = (ImageSource)icons["SidebarIcon.Tutorials"];

        foreach (var group in Groups)
        {
            var heading = new TextBlock
            {
                Text = group.Title,
                Style = (Style)FindResource("Orbit.Text.Caption"),
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(10, 10, 0, 3),
            };
            var header = new ListBoxItem { Content = heading, IsEnabled = false, Focusable = false, Padding = new Thickness(0) };
            _navigationHeaders.Add(group.Title, header);
            Nav.Items.Add(header);

            foreach (var entry in group.Entries)
            {
                var row = new ListBoxItem
                {
                    Content = entry with { Icon = (ImageSource)icons[$"SidebarIcon.{entry.Page}"] },
                    Style = style,
                    ContentTemplate = template,
                };
                System.Windows.Automation.AutomationProperties.SetName(row, entry.Title);
                _navigationRows.Add(entry.Page, row);
                Nav.Items.Add(row);
            }
        }
        ShowPage("General");
    }

    public void ShowPage(string name)
    {
        if (name == Tutorials.Page)
        {
            Nav.SelectedItem = null;
            DisplayPage(Tutorials);
        }
        else if (_navigationRows.TryGetValue(name, out var row))
        {
            Nav.SelectedItem = row;
            Nav.ScrollIntoView(row);
        }
    }

    private void OnNavChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is ListBoxItem { Content: NavigationEntry entry }) DisplayPage(entry);
    }

    private void OnTutorials(object sender, RoutedEventArgs e) => ShowPage(Tutorials.Page);

    private void DisplayPage(NavigationEntry entry)
    {
        if (_displayedPage == entry.Page) return;
        if (_shortcutPicker is not null) FinishPickingShortcut();
        SettingHelpPopup.IsOpen = false;
        bool animate = IsLoaded && _displayedPage is not null;
        _displayedPage = entry.Page;
        string visible = entry.Page switch
        {
            "Editor" => nameof(EditorPage),
            "Dock" => nameof(DockPage),
            _ => entry.Page,
        };
        if (PlannedFeatures.TryGetValue(entry.Page, out var feature))
        {
            visible = nameof(FeaturePage);
            FeatureTitle.Text = entry.Title;
            FeatureHint.Text = feature.Description;
            FeatureGlyph.Text = entry.Glyph;
            FeatureRowTitle.Text = feature.Setting;
            FeatureAction.Content = feature.Action;
        }
        if (entry.Page == "Wheel") BuildWheelPage();
        if (entry.Page == "ScreenCorners") BuildScreenCornersPage();

        foreach (UIElement child in Pages.Children)
            child.Visibility = child is FrameworkElement element && element.Name == visible ? Visibility.Visible : Visibility.Collapsed;

        if (entry == Tutorials) TutorialsButton.SetResourceReference(BackgroundProperty, "Orbit.AccentSubtle");
        else TutorialsButton.ClearValue(BackgroundProperty);

        PageScroller.ScrollToTop();
        AnimatePageEntrance(animate);
    }

    private void AnimatePageEntrance(bool animate)
    {
        Pages.BeginAnimation(OpacityProperty, null);
        _pageOffset.BeginAnimation(TranslateTransform.YProperty, null);
        if (!animate || ThemeManager.Current.HighContrast || ThemeManager.Current.AnimationsSuppressed) return;

        var duration = TimeSpan.FromMilliseconds(300);
        var easeOut = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        Pages.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration)
        {
            EasingFunction = easeOut,
            FillBehavior = FillBehavior.Stop,
        });
        _pageOffset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(26, 0, duration)
        {
            EasingFunction = easeOut,
            FillBehavior = FillBehavior.Stop,
        });
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (_navigationRows.Count == 0 || sender is not TextBox search) return;

        string[] terms = search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool any = false;
        foreach (var group in Groups)
        {
            bool groupHasResults = false;
            foreach (var entry in group.Entries)
            {
                bool visible = Matches(entry, terms);
                _navigationRows[entry.Page].Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                groupHasResults |= visible;
            }
            _navigationHeaders[group.Title].Visibility = groupHasResults ? Visibility.Visible : Visibility.Collapsed;
            any |= groupHasResults;
        }

        bool tutorialsMatch = Matches(Tutorials, terms);
        TutorialsButton.Visibility = tutorialsMatch ? Visibility.Visible : Visibility.Collapsed;
        NoSearchResults.Visibility = any || tutorialsMatch ? Visibility.Collapsed : Visibility.Visible;
    }

    private static bool Matches(NavigationEntry entry, string[] terms) =>
        terms.All(term => entry.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                          entry.SearchTerms.Contains(term, StringComparison.OrdinalIgnoreCase));

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled || _shortcutPicker is not null) return;

        if (e.Key == Key.Escape && SettingHelpPopup.IsOpen)
        {
            SettingHelpPopup.IsOpen = false;
            e.Handled = true;
        }
        else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
        else if (SearchBox.IsKeyboardFocusWithin && e.Key == Key.Escape && SearchBox.Text.Length != 0)
        {
            SearchBox.Clear();
            e.Handled = true;
        }
        else if (SearchBox.IsKeyboardFocusWithin && e.Key == Key.Enter && SearchBox.Text.Length != 0)
        {
            var first = _navigationRows.Values.FirstOrDefault(row => row.Visibility == Visibility.Visible);
            if (first?.Content is NavigationEntry entry) ShowPage(entry.Page);
            else if (TutorialsButton.Visibility == Visibility.Visible) ShowPage(Tutorials.Page);
            e.Handled = true;
        }
    }
}
