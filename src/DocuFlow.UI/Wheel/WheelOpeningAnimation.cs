using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DocuFlow.UI.Wheel;

internal static class WheelOpeningAnimation
{
    public static void Play(UIElement face, ScaleTransform scale)
    {
        bool reduceMotion = ThemeManager.Current.AnimationsSuppressed;
        if (!reduceMotion)
        {
            var bloom = new DoubleAnimation(0.4, 1, TimeSpan.FromMilliseconds(170))
            {
                EasingFunction = new BackEase { Amplitude = 0.3, EasingMode = EasingMode.EaseOut },
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, bloom);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, bloom);
        }
        face.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1,
            TimeSpan.FromMilliseconds(reduceMotion ? 80 : 110)));
    }
}
