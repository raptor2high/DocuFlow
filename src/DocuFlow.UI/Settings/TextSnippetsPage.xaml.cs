using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DocuFlow.Infrastructure;
using DocuFlow.Windows.Shell;

namespace DocuFlow.UI.Settings;

internal partial class TextSnippetsPage : UserControl
{
    private sealed record SnippetIdea(string Shortcut, string Label, string Text = "");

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
    private int? _editing;
    private readonly SettingsViewModel _settings;
    private TextSnippet[] _saved = [];
    private TextSnippet? _practiceMatch;
    private bool _ready, _suggestionDismissed;

    public TextSnippetsPage(SettingsViewModel settings)
    {
        _settings = settings;
        InitializeComponent();
        DataContext = settings;
        SnippetPreviewSlot.Child = new LoopingDemo("Text snippets", "text-snippets-preview.mp4", 1004, 492, maxWidth: 502);
        AddTokenExamples(DateTime.Now);
        LoadSavedSnippets();
        Loaded += (_, _) => _settings.PropertyChanged += OnSettingsChanged;
        Unloaded += (_, _) => _settings.PropertyChanged -= OnSettingsChanged;
    }

    private void OnAddSnippet(object sender, RoutedEventArgs e) => OpenEditor(-1);

    private void LoadSavedSnippets()
    {
        _saved = _settings.TextSnippets.ToArray();
        _editing = null;
        _ready = true;
        RenderSnippets();
    }

    private void OnSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (!_saved.SequenceEqual(_settings.TextSnippets) &&
            (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SettingsViewModel.TextSnippets)))
            LoadSavedSnippets();
    }

    private void RenderSnippets(bool restoreFocus = false, int? focusIndex = null)
    {
        DraftRows.Children.Clear();
        bool empty = _saved.Length == 0 && _editing is null;
        EmptySnippets.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        SnippetCount.Text = _saved.Length == 0 ? "" : _saved.Length.ToString(CultureInfo.CurrentCulture);
        AddSnippet.IsEnabled = _editing is null;
        SaveProblem.Visibility = Visibility.Collapsed;
        for (int index = 0; index < _saved.Length; index++)
        {
            if (_editing == index) continue;
            int rowIndex = index;
            var snippet = _saved[index];
            var edit = ActionButton("Edit", $"Edit {snippet.Shortcut}", "Orbit.Button.Standard", () => OpenEditor(rowIndex));
            var remove = ActionButton("Remove", $"Remove {snippet.Shortcut}", "Orbit.Button.Subtle",
                () => Save(_saved.Where((_, index) => index != rowIndex).ToArray(), Math.Min(rowIndex, _saved.Length - 2)));
            edit.IsEnabled = remove.IsEnabled = _editing is null;
            var key = Text(snippet.Shortcut, "Orbit.Text.BodyStrong");
            key.FontFamily = CodeFont;
            var body = Text(snippet.Replacement.ReplaceLineEndings(" "), "Orbit.Text.Body");
            body.TextWrapping = TextWrapping.NoWrap;
            body.TextTrimming = TextTrimming.CharacterEllipsis;
            var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { key, body } };
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(remove, Dock.Right);
            DockPanel.SetDock(edit, Dock.Right);
            row.Children.Add(remove);
            row.Children.Add(edit);
            row.Children.Add(labels);
            DraftRows.Children.Add(row);
            if (focusIndex == index) edit.Focus();
        }
        if (restoreFocus && (focusIndex is null || focusIndex < 0)) AddSnippet.Focus();
        RefreshIdeas(empty);
        RefreshPractice();
    }

    private void OpenEditor(int index, SnippetIdea? idea = null)
    {
        if (_editing is not null) return;
        _editing = index;
        RenderSnippets();
        TextSnippet? original = index < 0 ? null : _saved[index];
        var (shortcutBox, shortcut) = CreateField("Shortcut, like @@", "Snippet shortcut", original?.Shortcut ?? idea?.Shortcut ?? "");
        shortcut.FontFamily = CodeFont;
        shortcut.MaxLength = TextSnippet.ShortcutLimit;
        shortcutBox.Margin = new Thickness(0, 0, 10, 0);

        var (expansionBox, expansion) = CreateField("Turns into…", "Snippet replacement text", original?.Replacement ?? idea?.Text ?? "");
        expansion.AcceptsReturn = true;
        expansion.MaxLength = TextSnippet.TextLimit;
        expansion.TextWrapping = TextWrapping.Wrap;
        expansion.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        expansion.MaxHeight = 112;

        var inputs = new Grid();
        inputs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 96, MaxWidth = 160 });
        inputs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3.8, GridUnitType.Star), MinWidth = 100 });
        Grid.SetColumn(expansionBox, 1);
        inputs.Children.Add(shortcutBox);
        inputs.Children.Add(expansionBox);

        void Cancel()
        {
            _editing = null;
            RenderSnippets(restoreFocus: true, focusIndex: index);
        }

        var error = Text("", "Orbit.Text.Caption");
        error.SetResourceReference(TextBlock.ForegroundProperty, "Orbit.Danger");
        error.Margin = new Thickness(2, 3, 0, 0);
        error.Visibility = Visibility.Collapsed;
        shortcut.TextChanged += ClearError;
        expansion.TextChanged += ClearError;
        var save = ActionButton("Save", "Save snippet", "Orbit.Button.Accent", Commit);
        var cancel = ActionButton("Cancel", "Cancel snippet edit", "Orbit.Button.Subtle", Cancel);
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 6, 0, 0), Children = { cancel, save },
        };
        var editor = new StackPanel { Margin = new Thickness(0, 0, 0, 8), Children = { inputs, error, actions } };
        editor.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None) { e.Handled = true; Cancel(); }
            else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Commit(); }
        };
        DraftRows.Children.Insert(index < 0 ? DraftRows.Children.Count : index, editor);
        FocusEditor(shortcut.Text.Length == 0 ? shortcut : expansion);

        void ClearError(object sender, TextChangedEventArgs e)
        {
            error.Visibility = Visibility.Collapsed;
            SaveProblem.Visibility = Visibility.Collapsed;
        }

        void Commit()
        {
            string key = shortcut.Text.Trim();
            var snippet = new TextSnippet(key, expansion.Text).Normalize();
            string? problem = key.Length == 0 ? "Type a shortcut."
                : !TextSnippet.IsShortcut(key) ? "Use letters, numbers, or punctuation without spaces."
                : _saved.Where((_, row) => row != index).Any(other => key.Equals(other.Shortcut, StringComparison.OrdinalIgnoreCase))
                    ? "Another snippet already uses this shortcut."
                : string.IsNullOrWhiteSpace(expansion.Text) ? "Type what this shortcut turns into."
                : snippet is null ? "Use plain text up to 4,096 characters." : null;
            if (problem is not null)
            {
                error.Text = problem;
                error.Visibility = Visibility.Visible;
                return;
            }
            int position = index < 0 ? _saved.Length : index;
            TextSnippet[] next = index < 0 ? [.. _saved, snippet!] : [.. _saved];
            next[position] = snippet!;
            Save(next, position);
        }
    }

    private void Save(TextSnippet[] snippets, int focusIndex)
    {
        var previous = _saved;
        _saved = snippets;
        if (!_settings.TrySaveTextSnippets(snippets))
        {
            _saved = previous;
            SaveProblem.Text = "DocuFlow couldn’t save your snippets. Try again.";
            SaveProblem.Visibility = Visibility.Visible;
            return;
        }
        _editing = null;
        _suggestionDismissed = false;
        RenderSnippets(restoreFocus: true, focusIndex: focusIndex);
    }

    private Button ActionButton(string text, string label, string style, Action action)
    {
        var button = Button(label, style);
        button.Content = text;
        button.Padding = new Thickness(10, 4, 10, 4);
        button.Margin = new Thickness(6, 0, 0, 0);
        button.Click += (_, _) => action();
        return button;
    }
    private void RefreshIdeas(bool empty)
    {
        var ideas = StarterIdeas.Where(idea => !_saved.Any(snippet =>
            idea.Shortcut.Equals(snippet.Shortcut, StringComparison.OrdinalIgnoreCase)))
            .Take(empty ? StarterIdeas.Length : 3).ToArray();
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
            button.IsEnabled = _editing is null;
            button.Click += (_, _) => OpenEditor(-1, idea);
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

    private void OnPracticeChanged(object sender, RoutedEventArgs e)
    {
        _suggestionDismissed = false;
        if (_ready) PracticeProblem.Visibility = Visibility.Collapsed;
        RefreshPractice();
    }

    private void RefreshPractice()
    {
        if (!_ready) return;
        PracticeHint.Text = _saved.Length == 0 ? "Add a snippet, then try it here"
            : $"Try it here by typing {_saved[0].Shortcut}";
        PracticeHint.Visibility = PracticeInput.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearPractice.Visibility = PracticeInput.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        _practiceMatch = PracticeInput.SelectionLength == 0 && OfferSnippets.IsChecked == true && !_suggestionDismissed
            ? TextSnippet.Match(_saved, PracticeInput.Text[..PracticeInput.CaretIndex]) : null;
        bool show = _practiceMatch is not null;
        PracticeSuggestion.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        PracticeSuggestionText.Text = (_practiceMatch?.Expand(DateTime.Now, () => "{clipboard}") ?? "").Trim().ReplaceLineEndings(" ");
    }

    private void OnPracticeKeyDown(object sender, KeyEventArgs e)
    {
        if (_practiceMatch is not { } snippet || Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            OnDismissSuggestion(sender, e);
            return;
        }
        if (e.Key != Key.Tab) return;
        e.Handled = true;
        string? text = snippet.Expand(DateTime.Now, SnippetTextTarget.ReadClipboardText);
        if (text is null)
        {
            PracticeProblem.Text = "Copy some text first, or use a shorter clipboard value.";
            PracticeProblem.Visibility = Visibility.Visible;
            return;
        }
        int start = PracticeInput.CaretIndex - snippet.Shortcut.Length;
        PracticeInput.BeginChange();
        try
        {
            PracticeInput.Select(start, snippet.Shortcut.Length);
            PracticeInput.SelectedText = text;
            PracticeInput.Select(start + text.Length, 0);
        }
        finally { PracticeInput.EndChange(); }
        _suggestionDismissed = true;
        RefreshPractice();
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
