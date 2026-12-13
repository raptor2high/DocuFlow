using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DocuFlow.UI.Editor;

public partial class EditorWorkspaceWindow
{
    private const int SplashFadeStart = 810;
    private const int SplashFadeDuration = 330;
    private Storyboard? _startupAnimation;

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (!LoadingScreen.IsVisible || _startupAnimation is not null) return;
        if (ThemeManager.Current.AnimationsSuppressed || ThemeManager.Current.HighContrast)
        {
            FinishStartup();
            return;
        }

        var intro = new Storyboard();
        AddStartupAnimation(intro, SplashLogo, new(OpacityProperty), 0, 1, 0, 380);
        AddStartupAnimation(intro, SplashLogo, TransformProperty(RotateTransform.AngleProperty), -82, 0, 0, 450);
        AddStartupAnimation(intro, SplashLogoScale, TransformProperty(ScaleTransform.ScaleXProperty), 0.76, 1, 0, 430);
        AddStartupAnimation(intro, SplashLogoScale, TransformProperty(ScaleTransform.ScaleYProperty), 0.76, 1, 0, 430);
        AddStartupAnimation(intro, SplashCaption, new(OpacityProperty), 0, 1, 150, 340);
        AddStartupAnimation(intro, LoadingProgress, new(RangeBase.ValueProperty), 0, 100, 230, 540, easeOut: false);
        AddStartupAnimation(intro, LoadingScreen, new(OpacityProperty), 1, 0, SplashFadeStart,
            SplashFadeDuration, easeOut: false);
        var releaseInput = new BooleanAnimationUsingKeyFrames();
        releaseInput.KeyFrames.Add(new DiscreteBooleanKeyFrame(true, TimeSpan.Zero));
        releaseInput.KeyFrames.Add(new DiscreteBooleanKeyFrame(false,
            TimeSpan.FromMilliseconds(SplashFadeStart + SplashFadeDuration)));
        Storyboard.SetTarget(releaseInput, LoadingScreen);
        Storyboard.SetTargetProperty(releaseInput, new PropertyPath(IsHitTestVisibleProperty));
        intro.Children.Add(releaseInput);

        Reveal(intro, MenuBar, 0, -8, 790, 270);
        Reveal(intro, NavigationPane, -12, 0, 800, 285);
        Reveal(intro, ReferencePane, 12, 0, 810, 285);
        Reveal(intro, HomeHeading, 0, 15, 885, 255);
        Reveal(intro, DropArea, 0, 18, 950, 275);
        Reveal(intro, CanvasHeading, 0, 12, 1015, 225);
        for (int i = 0; i < PresetCards.Items.Count; i++)
        {
            if (PresetCards.ItemContainerGenerator.ContainerFromIndex(i) is UIElement card)
                Reveal(intro, card, 0, 16, 1040 + i * 38, 230);
        }
        Reveal(intro, HomeRecent, 0, 12, 1290, 260);

        _startupAnimation = intro;
        intro.Completed += OnStartupAnimationCompleted;
        intro.Begin(this, HandoffBehavior.SnapshotAndReplace, isControllable: true);
        Workspace.Visibility = Visibility.Visible;
    }

    private void OnStartupAnimationCompleted(object? sender, EventArgs e) => FinishStartup();

    private void FinishStartup()
    {
        LoadingScreen.Visibility = Visibility.Collapsed;
        StopStartupAnimation();
        Workspace.Visibility = Visibility.Visible;
    }

    private void StopStartupAnimation()
    {
        if (_startupAnimation is not { } intro) return;
        intro.Completed -= OnStartupAnimationCompleted;
        intro.Remove(this);
        _startupAnimation = null;
    }

    private static void Reveal(Storyboard intro, UIElement element, double x, double y, int delay, int duration)
    {
        element.RenderTransform = new TranslateTransform();
        AddStartupAnimation(intro, element, new(OpacityProperty), 0, 1, delay, duration);
        if (x != 0) AddStartupAnimation(intro, element, TransformProperty(TranslateTransform.XProperty), x, 0, delay, duration);
        if (y != 0) AddStartupAnimation(intro, element, TransformProperty(TranslateTransform.YProperty), y, 0, delay, duration);
    }

    private static PropertyPath TransformProperty(DependencyProperty property) => new("(0).(1)", RenderTransformProperty, property);

    private static void AddStartupAnimation(Storyboard intro, UIElement target, PropertyPath property,
        double from, double to, int delay, int duration, bool easeOut = true)
    {
        var animation = new DoubleAnimationUsingKeyFrames();
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, TimeSpan.Zero));
        if (delay > 0) animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, TimeSpan.FromMilliseconds(delay)));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(to, TimeSpan.FromMilliseconds(delay + duration),
            easeOut ? new CubicEase { EasingMode = EasingMode.EaseOut } : null));
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        intro.Children.Add(animation);
    }
}
