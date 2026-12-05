using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DocuFlow.UI.TextWheel;

public sealed record TextReminder(Guid Id, DateTimeOffset Due, string Text);

public static class TextWheelDialogs
{
    public static string? EnterText(string prompt, int limit, Window? owner)
    {
        var (window, body) = Dialog("Text wheel", owner);
        var input = TextBox("", 132, "Text for the wheel");
        body.Children.Add(Label(prompt));
        body.Children.Add(input);
        var problem = Problem(body);
        var buttons = Buttons(body);
        buttons.Children.Add(CloseButton("Cancel"));
        var next = Button("Open wheel");
        next.IsDefault = true;
        buttons.Children.Add(next);
        next.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(input.Text)) { problem.Text = "Enter or paste some text."; return; }
            if (input.Text.Length > limit) { problem.Text = $"Use up to {limit:N0} characters."; return; }
            window.DialogResult = true;
        };
        window.Loaded += (_, _) => input.Focus();
        return window.ShowDialog() == true ? input.Text : null;
    }

    public static void ShowQr(BitmapSource image, Func<bool> copy, Func<bool> save, Window? owner)
    {
        var (window, body) = Dialog("Text wheel · QR code", owner, 390);
        var qr = new Image { Source = image, Stretch = Stretch.Uniform, Width = 288, Height = 288,
            HorizontalAlignment = HorizontalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(qr, BitmapScalingMode.NearestNeighbor);
        AutomationProperties.SetName(qr, "QR code for the selected text");
        body.Children.Add(qr);
        var status = Problem(body);
        var buttons = Buttons(body);
        var copyButton = Button("Copy image");
        copyButton.Click += (_, _) => status.Text = copy() ? "QR code copied." : "Couldn’t copy the image. Try again.";
        var saveButton = Button("Save PNG…");
        saveButton.Click += (_, _) => { if (save()) status.Text = "QR code saved."; };
        buttons.Children.Add(copyButton);
        buttons.Children.Add(saveButton);
        buttons.Children.Add(CloseButton());
        window.ShowDialog();
    }

    public static DateTimeOffset? ChooseReminder(string text, Window? owner)
    {
        var (window, body) = Dialog("Text wheel · Remind me", owner);
        var selection = TextBox(text, 90, "Reminder text");
        selection.IsReadOnly = true;
        body.Children.Add(selection);
        body.Children.Add(Label("Remind me in"));
        var durations = new ComboBox { MinHeight = 34, Margin = new Thickness(0, 2, 0, 6), SelectedIndex = 1 };
        AutomationProperties.SetName(durations, "Reminder delay");
        var choices = new[] { 5, 15, 60, 1440, 0 };
        foreach (string choice in new[] { "5 minutes", "15 minutes", "1 hour", "24 hours", "Custom delay…" })
            durations.Items.Add(choice);
        durations.SelectedIndex = 1;
        body.Children.Add(durations);
        var custom = new TextBox { Height = 34, Text = "", Visibility = Visibility.Collapsed, MaxLength = 5 };
        AutomationProperties.SetName(custom, "Custom delay in minutes, from 1 to 43,200");
        custom.ToolTip = "Minutes (1–43,200)";
        durations.SelectionChanged += (_, _) =>
        {
            custom.Visibility = durations.SelectedIndex == choices.Length - 1 ? Visibility.Visible : Visibility.Collapsed;
            if (custom.IsVisible) custom.Focus();
        };
        body.Children.Add(custom);
        body.Children.Add(Label("DocuFlow shows the reminder while it’s running, or the next time it opens."));
        var problem = Problem(body);
        var buttons = Buttons(body);
        buttons.Children.Add(CloseButton("Cancel"));
        var accept = Button("Set reminder");
        accept.IsDefault = true;
        buttons.Children.Add(accept);
        DateTimeOffset? result = null;
        accept.Click += (_, _) =>
        {
            int minutes = choices[durations.SelectedIndex];
            if (minutes == 0 && (!int.TryParse(custom.Text, NumberStyles.None, CultureInfo.CurrentCulture, out minutes) || minutes is < 1 or > 43200))
            {
                problem.Text = "Enter a delay between 1 and 43,200 minutes.";
                return;
            }
            result = DateTimeOffset.UtcNow.AddMinutes(minutes);
            window.DialogResult = true;
        };
        window.Loaded += (_, _) => durations.Focus();
        return window.ShowDialog() == true ? result : null;
    }

    public static void ShowReminders(Func<IReadOnlyList<TextReminder>> read, Func<Guid, DateTimeOffset?, bool> change,
        Guid? select, Window? owner)
    {
        var (window, body) = Dialog("Text wheel · Reminders", owner);
        var empty = Label("There are no text reminders.");
        var list = new ListBox { MaxHeight = 160, MinHeight = 74 };
        AutomationProperties.SetName(list, "Text reminders");
        var preview = TextBox("", 108, "Selected reminder text");
        preview.IsReadOnly = true;
        var problem = Label("");
        AutomationProperties.SetLiveSetting(problem, AutomationLiveSetting.Polite);
        body.Children.Add(empty);
        body.Children.Add(list);
        body.Children.Add(preview);
        body.Children.Add(problem);
        var buttons = Buttons(body);
        var snooze = Button("Snooze 10 min");
        var remove = Button("Remove");
        buttons.Children.Add(snooze);
        buttons.Children.Add(remove);
        buttons.Children.Add(CloseButton());

        TextReminder? Current() => (list.SelectedItem as ListBoxItem)?.Tag as TextReminder;
        void Load(Guid? id)
        {
            list.Items.Clear();
            foreach (var item in read().OrderBy(item => item.Due))
            {
                string time = item.Due <= DateTimeOffset.UtcNow ? "Due" : item.Due.ToLocalTime().ToString("g");
                var content = new TextBlock { Text = $"{time}   {Summary(item.Text)}", TextTrimming = TextTrimming.CharacterEllipsis };
                var row = new ListBoxItem { Content = content, Tag = item };
                list.Items.Add(row);
                if (item.Id == id) list.SelectedItem = row;
            }
            if (list.SelectedItem is null && list.Items.Count > 0) list.SelectedIndex = 0;
            empty.Visibility = list.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            list.Visibility = preview.Visibility = list.Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            snooze.IsEnabled = remove.IsEnabled = Current() is not null;
        }
        list.SelectionChanged += (_, _) =>
        {
            preview.Text = Current()?.Text ?? "";
            snooze.IsEnabled = remove.IsEnabled = Current() is not null;
            problem.Text = "";
        };
        void Update(DateTimeOffset? due)
        {
            if (Current() is not { } item) return;
            if (!change(item.Id, due)) { problem.Text = "Couldn’t save the change. Try again."; return; }
            Load(due is null ? null : item.Id);
        }
        snooze.Click += (_, _) => Update(DateTimeOffset.UtcNow.AddMinutes(10));
        remove.Click += (_, _) => Update(null);
        Load(select);
        if (list.IsVisible) window.Loaded += (_, _) => list.Focus();
        window.ShowDialog();
    }

    private static string Summary(string text)
    {
        string line = string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(14));
        return line.Length <= 75 ? line : line[..75] + "…";
    }

    private static (Window Window, StackPanel Body) Dialog(string title, Window? owner, double width = 440)
    {
        var body = new StackPanel { Margin = new Thickness(20) };
        var dialog = new Window { Title = title, Width = width, SizeToContent = SizeToContent.Height,
            MaxHeight = Math.Min(560, SystemParameters.WorkArea.Height), ResizeMode = ResizeMode.NoResize,
            Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            WindowStartupLocation = owner is { IsVisible: true } ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            ShowInTaskbar = owner is not { IsVisible: true } };
        if (owner is { IsVisible: true }) dialog.Owner = owner;
        dialog.SetResourceReference(Control.BackgroundProperty, "Orbit.SurfaceBase");
        dialog.SetResourceReference(Control.ForegroundProperty, "Orbit.TextPrimary");
        return (dialog, body);
    }

    private static TextBox TextBox(string text, double height, string name)
    {
        var box = new TextBox { Text = text, Height = height, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8), Margin = new Thickness(0, 4, 0, 6) };
        AutomationProperties.SetName(box, name);
        return box;
    }

    private static TextBlock Label(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4) };

    private static TextBlock Problem(Panel body)
    {
        var status = Label("");
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        body.Children.Add(status);
        return status;
    }

    private static StackPanel Buttons(Panel body)
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0) };
        body.Children.Add(buttons);
        return buttons;
    }

    private static Button Button(string label)
    {
        var button = new Button { Content = label, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(10, 5, 10, 5) };
        button.SetResourceReference(FrameworkElement.StyleProperty, "Orbit.Button.Standard");
        return button;
    }

    private static Button CloseButton(string label = "Close")
    {
        var button = Button(label);
        button.IsCancel = true;
        return button;
    }
}
