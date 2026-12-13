using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DocuFlow.UI.Common;

internal static class PageEntrance
{
    internal static void Apply(UIElement page, TranslateTransform offset, bool animate)
    {
        page.BeginAnimation(UIElement.OpacityProperty, null);
        offset.BeginAnimation(TranslateTransform.YProperty, null);
        if (!animate || ThemeManager.Current.HighContrast || ThemeManager.Current.AnimationsSuppressed) return;

        var duration = TimeSpan.FromMilliseconds(300);
        var easeOut = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        page.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration)
        {
            EasingFunction = easeOut,
            FillBehavior = FillBehavior.Stop,
        });
        offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(26, 0, duration)
        {
            EasingFunction = easeOut,
            FillBehavior = FillBehavior.Stop,
        });
    }
}
