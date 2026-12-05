using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace DocuFlow.Windows.Shell;

public enum TextSelectionStatus { Found, Unavailable, TooLong, Protected, FocusChanged }
public readonly record struct TextSelectionResult(TextSelectionStatus Status, string? Text = null);

/// <summary>Reads the focused control's accessible text selection without sending input or touching the clipboard.</summary>
public static class TextSelection
{
    public const int Limit = 32768;

    public static TextSelectionResult Read(IntPtr window)
    {
        if (window == IntPtr.Zero || VsCodeSelection.ForegroundWindow != window) return new(TextSelectionStatus.FocusChanged);
        IntPtr nativeFocus = ExplorerSelection.FocusedChild(window);
        try
        {
            var focus = AutomationElement.FocusedElement;
            if (focus is null) return new(TextSelectionStatus.Unavailable);
            var walker = TreeWalker.RawViewWalker;
            var providers = new List<TextPattern>();
            AutomationElement? element = focus;
            for (int depth = 0; element is not null && depth < 28; depth++, element = walker.GetParent(element))
            {
                var current = element.Current;
                if (current.IsPassword) return new(TextSelectionStatus.Protected);
                if (current.ControlType == ControlType.Window && current.NativeWindowHandle != 0 &&
                    new IntPtr(current.NativeWindowHandle) != window) break;
                if (element.TryGetCurrentPattern(TextPattern.Pattern, out var candidate) && candidate is TextPattern pattern)
                    providers.Add(pattern);
                if (current.NativeWindowHandle != 0 && new IntPtr(current.NativeWindowHandle) == window) break;
            }

            foreach (var pattern in providers)
            {
                if (pattern.SupportedTextSelection == SupportedTextSelection.None) continue;
                var fragments = new List<string>();
                int remaining = Limit;
                foreach (var range in pattern.GetSelection())
                {
                    int allowance = remaining - (fragments.Count == 0 ? 0 : 1);
                    if (range.CompareEndpoints(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.End) == 0) continue;
                    if (allowance < 0) return new(TextSelectionStatus.TooLong);
                    string fragment = range.GetText(allowance + 1);
                    if (fragment.Length > allowance) return new(TextSelectionStatus.TooLong);
                    if (fragment.Length == 0) continue;
                    fragments.Add(fragment);
                    remaining = allowance - fragment.Length;
                }
                if (fragments.Count == 0) continue;
                if (VsCodeSelection.ForegroundWindow != window || ExplorerSelection.FocusedChild(window) != nativeFocus ||
                    !focus.Equals(AutomationElement.FocusedElement)) return new(TextSelectionStatus.FocusChanged);
                string text = string.Join('\n', fragments);
                if (!string.IsNullOrWhiteSpace(text)) return new(TextSelectionStatus.Found, text);
                break;
            }
            return new(TextSelectionStatus.Unavailable);
        }
        catch (Exception ex) when (ex is COMException or ElementNotAvailableException or InvalidOperationException or
            NotSupportedException or TimeoutException or ArgumentException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new(TextSelectionStatus.Unavailable);
        }
    }
}
