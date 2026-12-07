using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DocuFlow.UI.Settings;

internal partial class TextSnippetsPage : UserControl
{
    private sealed record SnippetIdea(string Shortcut, string Label, string Text = "");
    private sealed record DraftRow(FrameworkElement View, TextBox Shortcut, TextBox Expansion, TextBlock Error);

    private static readonly SnippetIdea[] StarterIdeas =
    [
        new("@@", "your email"),
        new(";addr", "your address"),
        new(";ph", "your phone number"),
        new("omw", "On my way!", "On my way!"),
        new(";ty", "a thank-you", "Thanks for your help!"),
        new(";sig", "an email sign-off", "Best,\nYour name"),
    ];

    private static readonly FontFamily CodeFont = new("Consolas");
    private readonly List<DraftRow> _drafts = [];
    private bool _ready, _suggestionDismissed;

    public TextSnippetsPage()
    {
        InitializeComponent();
        SnippetPreviewSlot.Child = new LoopingDemo("Text snippets", "text-snippets-preview.mp4", 502, 246);
        _ready = true;
        AddTokenExamples(DateTime.Now);
        RefreshDrafts();
    }

    private void OnAddSnippet(object sender, RoutedEventArgs e) => AddDraft("", "");

    private void AddDraft(string key, string text)
    {
        var (shortcutBox, shortcut) = CreateField("Shortcut, like @@", "Snippet shortcut", key);
        shortcut.FontFamily = CodeFont;
        shortcutBox.Margin = new Thickness(0, 0, 10, 0);

        var (expansionBox, expansion) = CreateField("Turns into…", "Snippet replacement text", text);
        expansion.AcceptsReturn = true;
        expansion.TextWrapping = TextWrapping.Wrap;
        expansion.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        expansion.MaxHeight = 112;

        var remove = Button("Remove snippet", "Orbit.Button.Subtle");
        remove.Content = new TextBlock { Text = "\uE74D", Style = (Style)FindResource("Orbit.Glyph") };
        remove.Padding = new Thickness(7, 4, 7, 4);
        remove.Margin = new Thickness(5, 0, 0, 0);
        remove.ToolTip = "Remove snippet";

        var editor = new Grid();
        editor.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 96, MaxWidth = 160 });
        editor.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3.8, GridUnitType.Star), MinWidth = 100 });
        editor.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(expansionBox, 1);
        Grid.SetColumn(remove, 2);
        editor.Children.Add(shortcutBox);
        editor.Children.Add(expansionBox);
        editor.Children.Add(remove);

        var error = Text("", "Orbit.Text.Caption");
        error.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Danger");
        error.Margin = new Thickness(2, 3, 0, 0);
        var row = new StackPanel { Margin = new Thickness(0, 0, 0, 8), Children = { editor, error } };
        var draft = new DraftRow(row, shortcut, expansion, error);
        _drafts.Add(draft);
        DraftRows.Children.Add(row);

        shortcut.TextChanged += (_, _) => RefreshDrafts();
        expansion.TextChanged += (_, _) => RefreshDrafts();
        remove.Click += (_, _) =>
        {
            int index = _drafts.IndexOf(draft);
            _drafts.RemoveAt(index);
            DraftRows.Children.Remove(draft.View);
            RefreshDrafts();
            if (_drafts.Count == 0) AddSnippet.Focus();
            else _drafts[Math.Min(index, _drafts.Count - 1)].Shortcut.Focus();
        };
        RefreshDrafts();
        // Moving focus after the ideas have been rebuilt keeps keyboard entry in the new row.
        FocusEditor(key.Length == 0 ? shortcut : expansion);
    }

    private void RefreshDrafts()
    {
        bool empty = _drafts.Count == 0;
        EmptySnippets.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        SnippetCount.Text = empty ? "" : _drafts.Count.ToString(CultureInfo.CurrentCulture);
        foreach (var draft in _drafts)
        {
            string key = draft.Shortcut.Text.Trim();
            bool hasExpansion = !string.IsNullOrWhiteSpace(draft.Expansion.Text);
            string? error = key.Length == 0 ? hasExpansion ? "Type a shortcut." : null
                : _drafts.Any(other => other != draft && key.Equals(other.Shortcut.Text.Trim(), StringComparison.OrdinalIgnoreCase))
                    ? "Another snippet already uses this shortcut."
                    : hasExpansion ? null : "Type what this shortcut turns into.";
            draft.Error.Text = error ?? "";
            draft.Error.Visibility = error is null ? Visibility.Collapsed : Visibility.Visible;
        }

        RefreshIdeas(empty);
        RefreshPractice();
    }

    private void RefreshIdeas(bool empty)
    {
        var ideas = StarterIdeas.Where(idea => !_drafts.Any(draft =>
            idea.Shortcut.Equals(draft.Shortcut.Text.Trim(), StringComparison.OrdinalIgnoreCase)))
            .Take(empty ? StarterIdeas.Length : 3).ToArray();
        // Keep existing buttons and focus when changing just the replacement text.
        if (SnippetIdeas.HorizontalAlignment == (empty ? HorizontalAlignment.Center : HorizontalAlignment.Stretch) &&
            SnippetIdeas.Children.OfType<Button>().Select(button => button.Tag).SequenceEqual(ideas)) return;
        SnippetIdeas.Children.Clear();
        SnippetIdeas.HorizontalAlignment = empty ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        SnippetIdeas.MaxWidth = empty ? 435 : double.PositiveInfinity;
        if (!empty && ideas.Length != 0)
        {
            var label = Text("Ideas", "Orbit.Text.Caption");
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(0, 0, 8, 6);
            SnippetIdeas.Children.Add(label);
        }
        foreach (var idea in ideas)
        {
            var button = Button($"{idea.Shortcut} {idea.Label}", "Orbit.Button.Standard");
            var key = Text(idea.Shortcut, "Orbit.Text.BodyStrong");
            key.FontFamily = CodeFont;
            key.Margin = new Thickness(0, 0, 6, 0);
            button.Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Children = { key, Text(idea.Label, "Orbit.Text.Caption") },
            };
            button.Tag = idea;
            button.Margin = new Thickness(0, 0, 7, 6);
            button.Padding = new Thickness(9, 5, 9, 5);
            button.Click += (_, _) => AddDraft(idea.Shortcut, idea.Text);
            SnippetIdeas.Children.Add(button);
        }
    }

    private (Grid Container, TextBox Input) CreateField(string hint, string label, string value)
    {
        var field = new TextBox { Text = value, Style = (Style)FindResource("SnippetField") };
        AutomationProperties.SetName(field, label);
        var prompt = Text(hint, "Orbit.Text.Caption");
        prompt.Margin = new Thickness(10, 0, 8, 0);
        prompt.VerticalAlignment = VerticalAlignment.Center;
        prompt.IsHitTestVisible = false;
        prompt.TextTrimming = TextTrimming.CharacterEllipsis;
        void RefreshPrompt() => prompt.Visibility = field.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        field.TextChanged += (_, _) => RefreshPrompt();
        RefreshPrompt();
        return (new Grid { Children = { field, prompt } }, field);
    }

    private void AddTokenExamples(DateTime local)
    {
        string date = local.ToString("D", CultureInfo.CurrentCulture);
        string time = local.ToString("t", CultureInfo.CurrentCulture);
        foreach (var (token, example) in new[]
        {
            ("{date}", date), ("{time}", time), ("{day}", local.ToString("dddd", CultureInfo.CurrentCulture)),
            ("{clipboard}", "Your copied text"),
        })
        {
            var key = Text(token, "Orbit.Text.BodyStrong");
            key.FontFamily = CodeFont;
            var chip = new Border { Child = key, CornerRadius = new CornerRadius(4), Padding = new Thickness(7, 2, 7, 2) };
            chip.SetResourceReference(Border.BackgroundProperty, "Orbit.SurfaceAlt");
            var cell = new Border { Child = chip, Width = 115, Margin = new Thickness(0, 0, 6, 0) };
            chip.HorizontalAlignment = HorizontalAlignment.Left;
            var sample = Text($"→  {example}", "Orbit.Text.Body");
            sample.VerticalAlignment = VerticalAlignment.Center;
            TokenExamples.Children.Add(new DockPanel { Margin = new Thickness(0, 0, 0, 3), Children = { cell, sample } });
        }
        TokenExampleSentence.Text = $"“Sent on {{date}} at {{time}}” becomes “Sent on {date} at {time}”.";
    }

    private void OnOfferChanged(object sender, RoutedEventArgs e) => RefreshPractice();

    private void OnPracticeChanged(object sender, TextChangedEventArgs e)
    {
        _suggestionDismissed = false;
        RefreshPractice();
    }

    private void RefreshPractice()
    {
        if (!_ready) return;
        var complete = _drafts.Where(draft => draft.Error.Visibility == Visibility.Collapsed &&
            !string.IsNullOrWhiteSpace(draft.Expansion.Text)).ToArray();
        PracticeHint.Text = complete.Length == 0 ? "Add a snippet, then try it here"
            : $"Try it here by typing {complete[0].Shortcut.Text.Trim()}";
        PracticeHint.Visibility = PracticeInput.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearPractice.Visibility = PracticeInput.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        var match = complete.FirstOrDefault(draft => draft.Shortcut.Text.Trim().Equals(PracticeInput.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        bool show = OfferSnippets.IsChecked == true && !_suggestionDismissed && match is not null;
        PracticeSuggestion.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        PracticeSuggestionText.Text = show ? match!.Expansion.Text.Trim().ReplaceLineEndings(" ") : "";
    }

    private void OnDismissSuggestion(object sender, RoutedEventArgs e)
    {
        _suggestionDismissed = true;
        RefreshPractice();
        PracticeInput.Focus();
    }

    private void OnClearPractice(object sender, RoutedEventArgs e)
    {
        PracticeInput.Clear();
        PracticeInput.Focus();
    }

    private static void FocusEditor(TextBox field)
    {
        field.BringIntoView();
        Keyboard.Focus(field);
    }

    private TextBlock Text(string value, string style) => new()
    {
        Text = value, Style = (Style)FindResource(style), TextWrapping = TextWrapping.Wrap,
    };

    private Button Button(string label, string style)
    {
        var button = new Button { Style = (Style)FindResource(style), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(button, label);
        return button;
    }
}
