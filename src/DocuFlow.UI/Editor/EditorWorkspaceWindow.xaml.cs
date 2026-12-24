using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DocuFlow.UI.Common;

namespace DocuFlow.UI.Editor;

public partial class EditorWorkspaceWindow : Window
{
    private enum Page { Home, Recent, Help, Shortcuts }

    private readonly Action _openFeedback;
    private readonly Dictionary<HelpTopic, Expander> _helpRows = [];
    private readonly FrameworkElement[] _pages;

    public static readonly DependencyProperty PresetColumnsProperty =
        DependencyProperty.Register(nameof(PresetColumns), typeof(int), typeof(EditorWorkspaceWindow),
            new PropertyMetadata(4));

    public int PresetColumns => (int)GetValue(PresetColumnsProperty);

    public EditorWorkspaceWindow(Action openFeedback)
    {
        _openFeedback = openFeedback;
        InitializeComponent();

        _pages = [HomePage, RecentPage, HelpPage, ShortcutsPage];
        AddNavigation("Home", "\uE80F");
        AddNavigation("Recent", "\uE81C");
        AddNavigation("Help centre", "\uE897");
        AddNavigation("Keyboard shortcuts", "\uE765");
        Navigate(Page.Home);

        PresetCards.ItemsSource = Presets;
        BuildMenus();
        BuildReferencePane();
        BuildHelp();
        foreach (var group in ShortcutGroupsData)
        {
            var rows = new StackPanel();
            foreach (var shortcut in group.Shortcuts) rows.Children.Add(ShortcutRow(shortcut));
            AddGroup(ShortcutGroups, group.Title, rows);
        }

        SizeChanged += OnWorkspaceSizeChanged;
        ThemeManager.Current.Changed += OnThemeChanged;
    }

    protected override void OnClosed(EventArgs e)
    {
        _isClosed = true;
        StopStartupAnimation();
        ThemeManager.Current.Changed -= OnThemeChanged;
        base.OnClosed(e);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel) _activePicture?.FinishPendingAnnotation();
        if (!e.Cancel && _openPictures.Any(picture => picture.HasUnsavedChanges))
            e.Cancel = MessageBox.Show(this, "Close the Editor without saving your picture edits?",
                "Unsaved pictures", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) != MessageBoxResult.Yes;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled || _activePicture is null || Keyboard.Modifiers != ModifierKeys.None ||
            Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase) return;
        if (_activePicture.HandleAnnotationKey(e.Key) || _activePicture.HandleCropKey(e.Key)) e.Handled = true;
        else if (e.Key == Key.C)
            e.Handled = _activePicture.NavigateTo("Crop");
        else if (e.Key == Key.T)
        {
            _activePicture.SelectAnnotationMode("Text");
            e.Handled = true;
        }
        else if (e.Key is Key.A or Key.L)
        {
            _activePicture.SelectArrowMode(e.Key == Key.A ? "Arrow" : "Line");
            e.Handled = true;
        }
        else if (e.Key is Key.U or Key.O or Key.N)
        {
            _activePicture.SelectShapeMode(e.Key.ToString());
            e.Handled = true;
        }
        else if (e.Key == Key.OemBackslash)
        {
            _activePicture.ShowBefore(true);
            e.Handled = true;
        }
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        base.OnPreviewKeyUp(e);
        if (e.Key == Key.OemBackslash) _activePicture?.ShowBefore(false);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        _activePicture?.DismissToolPicker();
        _activePicture?.ShowBefore(false);
        base.OnDeactivated(e);
    }

    private void OnWorkspaceSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ReferencePane.Visibility = e.NewSize.Width >= 1200 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnPageSizeChanged(object sender, SizeChangedEventArgs e) =>
        SetValue(PresetColumnsProperty, e.NewSize.Width >= 576 ? 4 : 2);

    private void AddNavigation(string name, string glyph)
    {
        var row = new DockPanel();
        row.Children.Add(new TextBlock
        {
            Text = glyph, FontFamily = (System.Windows.Media.FontFamily)FindResource("Orbit.Font.Icons"),
            FontSize = 15, Margin = new Thickness(0, 0, 16.8, 0), VerticalAlignment = VerticalAlignment.Center,
        });
        row.Children.Add(new TextBlock { Text = name, FontSize = 13.6, VerticalAlignment = VerticalAlignment.Center });
        var item = new ListBoxItem { Content = row };
        AutomationProperties.SetName(item, name);
        Navigation.Items.Add(item);
    }

    private void Navigate(Page page)
    {
        if (_activePicture is not null) ShowPicture(null);
        Navigation.SelectedIndex = (int)page;
    }

    private void OnNavigationChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Navigation.SelectedIndex < 0) return;
        if (Navigation.SelectedIndex == (int)Page.Home)
            Greeting.Text = DateTime.Now.Hour switch
            {
                >= 5 and < 12 => "Good morning",
                >= 12 and < 18 => "Good afternoon",
                _ => "Good evening",
            };
        if (_startupAnimation is not null) FinishStartup();
        for (int i = 0; i < _pages.Length; i++)
            _pages[i].Visibility = i == Navigation.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
        PageScroll.ScrollToTop();
        PageEntrance.Apply(PageContent, PageOffset, Workspace.IsVisible);
    }

    private void OnThemeChanged()
    {
        if (ThemeManager.Current.HighContrast || ThemeManager.Current.AnimationsSuppressed)
        {
            if (_startupAnimation is not null) FinishStartup();
            PageEntrance.Apply(PageContent, PageOffset, animate: false);
        }
    }

    private void OnHome(object sender, RoutedEventArgs e) => Navigate(Page.Home);
    private void OnHelp(object sender, RoutedEventArgs e) => Navigate(Page.Help);
    private void OnShortcuts(object sender, RoutedEventArgs e) => Navigate(Page.Shortcuts);
    private void OnFeedback(object sender, RoutedEventArgs e) => _openFeedback();

    private void OpenTopic(HelpTopic topic)
    {
        Navigate(Page.Help);
        HelpSearch.Clear();
        var row = _helpRows[topic];
        row.IsExpanded = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (!HelpPage.IsVisible || !row.IsLoaded) return;
            row.Focus();
            row.BringIntoView();
        }));
    }

    private void BuildMenus()
    {
        foreach (var menu in Menus)
        {
            // Compact the Fluent menu's built-in padding without changing its submenu templates.
            var root = new MenuItem
            {
                Header = menu.Title, Padding = new Thickness(0),
                Margin = new Thickness(-2.4, -1.6, -2.4, -6.4),
                FontSize = 13.8,
            };
            root.SetResourceReference(ForegroundProperty, "Orbit.TextPrimary");
            foreach (var command in menu.Commands)
            {
                if (command is null)
                {
                    root.Items.Add(new Separator());
                    continue;
                }
                var item = new MenuItem
                {
                    Header = command.Label,
                    InputGestureText = command.Keys ?? "",
                    IsEnabled = command.Action is not null || ImageWorkspace.IsWorkspaceCommand(command.Label),
                };
                switch (command.Action)
                {
                    case MenuAction.Home: item.Click += OnHome; break;
                    case MenuAction.Help: item.Click += OnHelp; break;
                    case MenuAction.Shortcuts: item.Click += OnShortcuts; break;
                    case MenuAction.Feedback: item.Click += OnFeedback; break;
                    case MenuAction.Close: item.Click += (_, _) => Close(); break;
                    case MenuAction.OpenPicture: item.Click += OnOpenPicture; break;
                    case MenuAction.ClosePicture: item.Click += (_, _) => CloseActivePicture(); break;
                    default:
                        if (ImageWorkspace.IsWorkspaceCommand(command.Label))
                        {
                            root.SubmenuOpened += (_, _) => item.IsEnabled = _activePicture is not null;
                            item.Click += (_, _) => _activePicture?.NavigateTo(command.Label);
                        }
                        else AutomationProperties.SetHelpText(item, "Available in a future Editor update.");
                        break;
                }
                root.Items.Add(item);
            }
            WorkspaceMenu.Items.Add(root);
        }
        InputBindings.Add(new KeyBinding(new NavigationCommand(() => Navigate(Page.Home)), Key.N,
            ModifierKeys.Control | ModifierKeys.Shift));
        InputBindings.Add(new KeyBinding(new NavigationCommand(OpenPicture), Key.O, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new NavigationCommand(CloseActivePicture), Key.W, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new NavigationCommand(() => _activePicture?.NavigateTo("Undo")), Key.Z, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new NavigationCommand(() => _activePicture?.NavigateTo("Redo")), Key.Y, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new NavigationCommand(() => _activePicture?.NavigateTo("Redo")), Key.Z,
            ModifierKeys.Control | ModifierKeys.Shift));
        InputBindings.Add(new KeyBinding(new NavigationCommand(() => _activePicture?.NavigateTo("Save a copy")), Key.S, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new NavigationCommand(() => _activePicture?.NavigateTo("Export as…")), Key.S,
            ModifierKeys.Control | ModifierKeys.Shift));
    }

    private void BuildReferencePane()
    {
        foreach (var topic in HelpGroups.SelectMany(group => group.Topics)
                     .Where(topic => topic.QuickLinkOrder > 0).OrderBy(topic => topic.QuickLinkOrder))
        {
            var arrow = Text("\uE76C", "Orbit.Glyph");
            arrow.FontSize = 8;
            arrow.Margin = new Thickness(8, 0, 0, 0);
            arrow.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextSecondary");
            DockPanel.SetDock(arrow, Dock.Right);
            var content = new DockPanel();
            content.Children.Add(arrow);
            content.Children.Add(IconLabel(topic.Icon, topic.Title, topic.Summary));
            var button = new Button
            {
                Content = content,
                Style = (Style)FindResource("Orbit.Button.Subtle"),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(4, 6, 13, 6),
                MinHeight = 49.6,
            };
            AutomationProperties.SetName(button, topic.Title);
            button.Click += (_, _) => OpenTopic(topic);
            QuickHelp.Children.Add(button);
        }
        foreach (var shortcut in QuickKeys) QuickShortcuts.Children.Add(ShortcutRow(shortcut));
    }

    private void OnHelpSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (HelpTopics is not null) BuildHelp();
    }

    private void BuildHelp()
    {
        string query = HelpSearch.Text.Trim();
        HelpTopics.Children.Clear();
        _helpRows.Clear();
        foreach (var group in HelpGroups)
        {
            var rows = new StackPanel();
            foreach (var topic in group.Topics)
            {
                if (query.Length != 0 && !group.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                    && !topic.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                    && !topic.Summary.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                    && !topic.Detail.Contains(query, StringComparison.CurrentCultureIgnoreCase))
                    continue;

                var detail = Text(topic.Detail, "Orbit.Text.Caption");
                detail.Margin = new Thickness(31, 0, 8, 9);
                var row = new Expander
                {
                    Header = IconLabel(topic.Icon, topic.Title, topic.Summary),
                    Content = detail,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(8, 6, 8, 6),
                    Margin = new Thickness(0, 2, 0, 2),
                };
                AutomationProperties.SetName(row, topic.Title);
                row.SetResourceReference(ForegroundProperty, "Orbit.TextPrimary");
                rows.Children.Add(row);
                _helpRows.Add(topic, row);
            }
            if (rows.Children.Count > 0) AddGroup(HelpTopics, group.Title, rows);
        }
        if (_helpRows.Count == 0)
        {
            var empty = Text("No matching help topics.", "Orbit.Text.Body");
            empty.Margin = new Thickness(0, 12, 0, 0);
            HelpTopics.Children.Add(empty);
            return;
        }
        var feedback = new Button
        {
            Content = "Send feedback",
            Style = (Style)FindResource("Orbit.Button.Standard"),
            Margin = new Thickness(12, 0, 0, 0),
        };
        feedback.Click += OnFeedback;
        DockPanel.SetDock(feedback, Dock.Right);
        var prompt = Text("Still need help?", "Orbit.Text.BodyStrong");
        prompt.VerticalAlignment = VerticalAlignment.Center;
        var callout = new DockPanel();
        callout.Children.Add(feedback);
        callout.Children.Add(prompt);
        HelpTopics.Children.Add(new Border
        {
            Style = (Style)FindResource("WorkspaceCard"),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 16, 0, 0),
            Child = callout,
        });
    }

    private void AddGroup(Panel parent, string title, StackPanel rows)
    {
        var heading = Text(title, "WorkspaceLabel");
        heading.Margin = new Thickness(0, 16, 0, 6);
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        parent.Children.Add(heading);
        parent.Children.Add(new Border
        {
            Style = (Style)FindResource("WorkspaceCard"),
            Padding = new Thickness(8, 4, 8, 4),
            Child = rows,
        });
    }

    private DockPanel ShortcutRow(Shortcut shortcut)
    {
        var keyText = Text(shortcut.Keys, "Orbit.Text.Caption");
        keyText.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.TextPrimary");
        var key = new Border
        {
            Style = (Style)FindResource("WorkspaceCard"),
            Padding = new Thickness(8, 2.4, 8, 2.4),
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(5),
            Child = keyText,
        };
        key.SetResourceReference(BackgroundProperty, "Orbit.CardFillHover");
        DockPanel.SetDock(key, Dock.Right);
        var label = Text(shortcut.Label, "Orbit.Text.Caption");
        label.FontSize = 13;
        label.VerticalAlignment = VerticalAlignment.Center;
        var row = new DockPanel { Margin = new Thickness(4, 0, 4, 0), MinHeight = 33.6 };
        row.Children.Add(key);
        row.Children.Add(label);
        return row;
    }

    private DockPanel IconLabel(string glyph, string title, string summary)
    {
        var icon = Text(glyph, "Orbit.Glyph");
        icon.FontSize = 13;
        var chip = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(0, 0, 9.6, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = icon,
        };
        chip.SetResourceReference(BackgroundProperty, "Orbit.AccentSubtle");
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var heading = Text(title, "Orbit.Text.Body");
        heading.FontSize = 13;
        heading.LineHeight = 18;
        labels.Children.Add(heading);
        labels.Children.Add(Text(summary, "Orbit.Text.Caption"));
        var row = new DockPanel();
        row.Children.Add(chip);
        row.Children.Add(labels);
        return row;
    }

    private TextBlock Text(string value, string style) => new()
    {
        Text = value,
        Style = (Style)FindResource(style),
    };

    private sealed class NavigationCommand(Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }
}
