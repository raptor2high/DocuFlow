using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DocuFlow.Infrastructure;
using DocuFlow.UI.Common;
using DocuFlow.UI.Wheel;
using DocuFlow.Windows.Interop;

namespace DocuFlow.UI.TextWheel;

public enum TextWheelAction { CopyClean, Uppercase, Lowercase, TitleCase, Search, QrCode, SaveNote, Remind }

public sealed partial class TextWheelWindow : Window
{
    private sealed record Option(TextWheelAction Action, string Label, string Glyph, string Description, bool LetterGlyph = false);
    private static readonly Option[] Options =
    [
        new(TextWheelAction.CopyClean, "Copy clean", "\uE8C8", "Copy as plain text."),
        new(TextWheelAction.Uppercase, "UPPERCASE", "A↑", "Copy in uppercase.", true),
        new(TextWheelAction.Lowercase, "lowercase", "a↓", "Copy in lowercase.", true),
        new(TextWheelAction.TitleCase, "Title Case", "Aa", "Copy in title case.", true),
        new(TextWheelAction.Search, "Search", "\uE721", "Search Bing for this text."),
        new(TextWheelAction.QrCode, "QR code", "\uED14", "Make a scannable QR code."),
        new(TextWheelAction.SaveNote, "Save as\nnote", "\uE70B", "Save as a text file."),
        new(TextWheelAction.Remind, "Remind me", "\uEA8F", "Set a local reminder."),
    ];

    private readonly Button[] _buttons;
    private readonly Win32.POINT _anchor;
    private readonly Action<TextWheelAction> _run;
    private readonly ScaleTransform _openingScale = new(1, 1, WheelGeometry.Extent / 2, WheelGeometry.Extent / 2);
    private bool _closing, _closed;

    public TextWheelWindow(Win32.POINT anchor, WheelSize size, Action<TextWheelAction> run)
    {
        _anchor = anchor;
        _run = run;
        InitializeComponent();
        double extent = WheelGeometry.Extent;
        Face.Width = Face.Height = extent;
        Face.RenderTransform = _openingScale;
        Rim.Width = Rim.Height = WheelGeometry.Disc;
        // Eight labels need a little more room than the conversion wheel's shortest labels.
        Scale.Width = Scale.Height = extent * Math.Max(0.92, WheelGeometry.SizeFactor(size)) * WheelGeometry.Density(Options.Length);
        _buttons = Options.Select((option, index) => MakeWedge(option, index)).ToArray();
        SetHub(null);
        ApplyMaterial();
        ThemeManager.Current.Changed += ApplyMaterial;
        Deactivated += (_, _) => Dismiss();
        Closed += (_, _) => { _closed = true; ThemeManager.Current.Changed -= ApplyMaterial; };
    }

    private void ApplyMaterial()
    {
        bool highContrast = SystemParameters.HighContrast;
        Resources["TextWheel.Base"] = highContrast ? SystemColors.WindowBrush : new SolidColorBrush(ThemeManager.Token("WheelBase"));
        Resources["TextWheel.Segment"] = highContrast ? SystemColors.ControlBrush : new SolidColorBrush(ThemeManager.Token("WheelSegment"));
        Resources["TextWheel.Hub"] = highContrast ? SystemColors.WindowBrush : new SolidColorBrush(ThemeManager.Token("WheelHub"));
        Resources["TextWheel.Ink"] = highContrast ? SystemColors.WindowTextBrush : new SolidColorBrush(ThemeManager.Token("WheelSegmentText"));
        Resources["TextWheel.Rim"] = highContrast ? SystemColors.WindowTextBrush :
            new LinearGradientBrush(ThemeManager.Token("WheelRimTop"), ThemeManager.Token("WheelRimBottom"), 90);
        Resources["TextWheel.Focus"] = highContrast ? SystemColors.HighlightBrush : new SolidColorBrush(ThemeManager.Token("Accent"));
        Resources["TextWheel.OnFocus"] = highContrast ? SystemColors.HighlightTextBrush : new SolidColorBrush(ThemeManager.Token("OnAccent"));
        Resources["TextWheel.Pressed"] = highContrast ? SystemColors.HighlightBrush : new SolidColorBrush(ThemeManager.Token("AccentPressed"));
    }

    public void ShowWheel()
    {
        PointerPopup.Show(this, _anchor, () => WheelOpeningAnimation.Play(Face, _openingScale));
        Focus();
    }

    public void Dismiss()
    {
        if (!_closed && !_closing) Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _closing = true;
        base.OnClosing(e);
        _closing = !e.Cancel;
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        if (e.ChangedButton == MouseButton.Right ||
            e.ChangedButton == MouseButton.Left && !IsInsideWedge(e.OriginalSource as DependencyObject))
        {
            e.Handled = true;
            Dismiss();
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); return; }
        int current = Array.IndexOf(_buttons, Keyboard.FocusedElement);
        if (e.Key == Key.Enter && current >= 0)
        {
            e.Handled = true;
            ActivateOption(Options[current]);
            return;
        }
        if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End)) return;
        int target = e.Key switch
        {
            Key.Home => 0, Key.End => _buttons.Length - 1,
            Key.Left => current < 0 ? 6 : (current + _buttons.Length - 1) % _buttons.Length,
            Key.Right => current < 0 ? 2 : (current + 1) % _buttons.Length,
            Key.Up => current < 0 ? 0 : (current + _buttons.Length - 1) % _buttons.Length,
            _ => current < 0 ? 4 : (current + 1) % _buttons.Length,
        };
        _buttons[target].Focus();
        e.Handled = true;
    }

    private Button MakeWedge(Option option, int index)
    {
        double angle = WheelGeometry.MidAngle(index, Options.Length);
        double half = WheelGeometry.Step(Options.Length) / 2;
        var button = new Button
        {
            Style = (Style)FindResource("Wedge"),
            Tag = RadialWheel.Sector(angle - half, angle + half, WheelGeometry.Gap),
            Width = WheelGeometry.Extent, Height = WheelGeometry.Extent,
            TabIndex = index,
        };
        var labels = new Canvas();
        var stack = new StackPanel { Width = 64 };
        var symbol = new TextBlock { Text = option.Glyph, FontSize = 17, FontWeight = FontWeights.Medium, TextAlignment = TextAlignment.Center };
        symbol.SetResourceReference(TextBlock.FontFamilyProperty, option.LetterGlyph ? "Orbit.Font.Display" : "Orbit.Font.Icons");
        stack.Children.Add(symbol);
        stack.Children.Add(new TextBlock { Text = option.Label, TextAlignment = TextAlignment.Center, FontSize = 11,
            FontWeight = FontWeights.SemiBold, LineHeight = 13, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            Margin = new Thickness(0, 2, 0, 0) });
        double rad = angle * Math.PI / 180;
        Canvas.SetLeft(stack, WheelGeometry.Extent / 2 + WheelGeometry.LabelR * Math.Cos(rad) - stack.Width / 2);
        Canvas.SetTop(stack, WheelGeometry.Extent / 2 + WheelGeometry.LabelR * Math.Sin(rad) - (option.Label.Contains('\n') ? 23 : 17));
        labels.Children.Add(stack);
        button.Content = labels;
        AutomationProperties.SetName(button, option.Label.Replace('\n', ' '));
        AutomationProperties.SetHelpText(button, option.Description);
        button.MouseEnter += (_, _) => SetHub(option);
        button.MouseLeave += (_, _) => SetHub(FocusedOption());
        button.GotKeyboardFocus += (_, _) => SetHub(option);
        button.Click += (_, _) => ActivateOption(option);
        Wedges.Children.Add(button);
        return button;
    }

    private void ActivateOption(Option option)
    {
        if (_closing || _closed) return;
        Dismiss();
        _run(option.Action);
    }

    private Option? FocusedOption()
    {
        int index = Array.IndexOf(_buttons, Keyboard.FocusedElement);
        return index >= 0 ? Options[index] : null;
    }

    private void SetHub(Option? option)
    {
        CenterTitle.Text = option?.Label.Replace('\n', ' ') ?? "Text wheel";
        CenterDetail.Text = option?.Description ?? "Choose an action";
        UIElementAutomationPeer.CreatePeerForElement(CenterDetail)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private static bool IsInsideWedge(DependencyObject? source)
    {
        for (var current = source; current is Visual; current = VisualTreeHelper.GetParent(current))
            if (current is Button) return true;
        return false;
    }
}
