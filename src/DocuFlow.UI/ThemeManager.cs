using System.Windows;
using System.Windows.Media;
using DocuFlow.Infrastructure;
using DocuFlow.Windows.Shell;

namespace DocuFlow.UI;

/// <summary>
/// Applies Light / Dark / System live, without restarting:
/// <list type="bullet">
/// <item>WPF Fluent <c>ThemeMode</c> for native controls, title bars and Mica (API marked experimental: isolated here);</item>
/// <item>DocuFlow token dictionaries (Tokens.Light/Dark.xaml), swapped in place, so every DynamicResource updates;</item>
/// <item>optional Windows accent, with a contrast guard that falls back to the DocuFlow accent.</item>
/// </list>
/// </summary>
public sealed class ThemeManager
{
    private static readonly Uri LightUri = new("pack://application:,,,/DocuFlow.UI;component/Themes/Tokens.Light.xaml");
    private static readonly Uri DarkUri = new("pack://application:,,,/DocuFlow.UI;component/Themes/Tokens.Dark.xaml");
    private static readonly Uri StylesUri = new("pack://application:,,,/DocuFlow.UI;component/Themes/Styles.xaml");

    private readonly ResourceDictionary _light = new() { Source = LightUri };
    private readonly ResourceDictionary _dark = new() { Source = DarkUri };
    private readonly ResourceDictionary _accentOverride = new();
    private ResourceDictionary? _activeTokens;
    private bool _suppressAnimations;

    public static ThemeManager Current { get; } = new();

    public bool IsDark { get; private set; }
    public bool AnimationsSuppressed => _suppressAnimations || !SystemParameters.ClientAreaAnimation;
    public bool GlassEnabled { get; private set; }
    public bool HighContrast => SystemParameters.HighContrast;

    /// <summary>True when no Windows accent shade fits the palette and contrast requirements.</summary>
    public bool AccentFallbackActive { get; private set; }

    public event Action? Changed;

    /// <summary>Installs the dictionaries into Application resources. Call once at startup.</summary>
    public void Initialize(Application app)
    {
        var merged = app.Resources.MergedDictionaries;
        merged.Add(new ResourceDictionary { Source = StylesUri });
        _activeTokens = _light;
        merged.Add(_activeTokens);
        merged.Add(_accentOverride);
    }

    public void Apply(AppTheme theme, bool useWindowsAccent, bool suppressAnimations = false, bool glassLook = true)
    {
        var app = Application.Current;
        IsDark = theme switch { AppTheme.Dark => true, AppTheme.Light => false, _ => SystemTheme.IsDark };
        _suppressAnimations = suppressAnimations;
        GlassEnabled = glassLook && !HighContrast && SystemTheme.TransparencyEffectsEnabled;

        app.ThemeMode = IsDark ? ThemeMode.Dark : ThemeMode.Light;

        var merged = app.Resources.MergedDictionaries;
        var next = IsDark ? _dark : _light;
        if (_activeTokens is not null && !ReferenceEquals(_activeTokens, next))
        {
            int index = merged.IndexOf(_activeTokens);
            if (index >= 0) merged[index] = next; else merged.Add(next);
        }
        _activeTokens = next;

        ApplyAccent(useWindowsAccent);
        Changed?.Invoke();
    }

    private void ApplyAccent(bool useWindowsAccent)
    {
        _accentOverride.Clear();
        AccentFallbackActive = false;
        if (!useWindowsAccent) return;

        // Use the shade of the accent Windows itself uses in this mode (lighter in dark mode, darker in light mode),
        // provided it fits the cool palette and stands out against the wheel segments (at least 3:1).
        var tokens = _activeTokens!;
        var segment = (Color)tokens["Orbit.C.WheelSegment"];
        if ((SystemTheme.AccentColor is { } baseAccent && IsOrangeOrAmber(baseAccent)) ||
            PickAccent(SystemTheme.AccentShades(IsDark), segment) is not { } accent)
        {
            AccentFallbackActive = true;
            return;
        }

        Color onAccent = Contrast(accent, Colors.Black) >= Contrast(accent, Colors.White) ? Colors.Black : Colors.White;
        Color hover = Shade(accent, IsDark ? 1.12 : 0.9);
        Color pressed = Shade(accent, IsDark ? 0.92 : 0.8);
        Color accentText = IsDark ? accent : Shade(accent, 0.85);
        Set("Accent", accent);
        Set("AccentHover", Contrast(hover, onAccent) >= 4.5 ? hover : accent);
        Set("AccentPressed", Contrast(pressed, onAccent) >= 4.5 ? pressed : accent);
        Set("OnAccent", onAccent);
        if (Contrast(accentText, (Color)tokens["Orbit.C.Surface"]) >= 4.5 &&
            Contrast(accentText, (Color)tokens["Orbit.C.SurfaceAlt"]) >= 4.5)
            Set("AccentText", accentText);
    }

    private void Set(string name, Color c)
    {
        _accentOverride[$"Orbit.C.{name}"] = c;
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        _accentOverride[$"Orbit.{name}"] = brush;
    }

    /// <summary>The first shade that fits the cool palette and contrasts with the wheel segment.</summary>
    public static Color? PickAccent(IReadOnlyList<Color> shades, Color segment)
    {
        foreach (var shade in shades)
        {
            if (!IsOrangeOrAmber(shade) && Contrast(shade, segment) >= 3.0) return shade;
        }
        return null;
    }

    private static bool IsOrangeOrAmber(Color colour)
    {
        int spread = colour.R - colour.B;
        if (spread < 12 || colour.R < colour.G || colour.G < colour.B) return false;
        double hue = 60.0 * (colour.G - colour.B) / spread;
        return hue is >= 12 and <= 58;
    }

    public static Color Token(string name) => (Color)Application.Current.FindResource($"Orbit.C.{name}");
    public static double Number(string name) => (double)Application.Current.FindResource($"Orbit.{name}");

    public static double Luminance(Color c)
    {
        static double Lin(byte v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    public static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static Color Shade(Color c, double f) => Color.FromRgb(
        (byte)Math.Clamp(c.R * f, 0, 255), (byte)Math.Clamp(c.G * f, 0, 255), (byte)Math.Clamp(c.B * f, 0, 255));
}
