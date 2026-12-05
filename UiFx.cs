using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WallNote;

/// <summary>Small helpers so every window opens, closes and reveals things the same smooth way.</summary>
public static class UiFx
{
    static readonly HashSet<Window> Closing = new();

    public static IEasingFunction Out => new CubicEase { EasingMode = EasingMode.EaseOut };
    public static IEasingFunction Soft => new BackEase { Amplitude = 0.28, EasingMode = EasingMode.EaseOut };

    static FrameworkElement? Root(Window w) => w.Content as FrameworkElement;

    /// <summary>Fade + gentle scale-up when a dialog opens. Call from the constructor.</summary>
    public static void AttachOpen(Window w)
    {
        w.Opacity = 0;
        w.Loaded += (_, _) =>
        {
            if (Root(w) is { } root)
            {
                root.RenderTransformOrigin = new Point(0.5, 0.5);
                var sc = new ScaleTransform(0.94, 0.94);
                root.RenderTransform = sc;
                var d = TimeSpan.FromMilliseconds(360);
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, d) { EasingFunction = Soft });
                sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, d) { EasingFunction = Soft });
            }
            w.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)) { EasingFunction = Out });
        };
    }

    /// <summary>Fade out (and shrink slightly), then close.</summary>
    public static void CloseAnimated(this Window w)
    {
        if (!Closing.Add(w)) return;

        if (Root(w)?.RenderTransform is ScaleTransform sc)
        {
            var d = TimeSpan.FromMilliseconds(180);
            sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.97, d) { EasingFunction = Out });
            sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.97, d) { EasingFunction = Out });
        }
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180)) { EasingFunction = Out };
        fade.Completed += (_, _) =>
        {
            Closing.Remove(w);
            w.Close();
        };
        w.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>Items rise and fade in one after another.</summary>
    public static void Stagger(IEnumerable<UIElement> items, int startMs = 140, int stepMs = 60)
    {
        int i = 0;
        foreach (var el in items)
        {
            var slide = new TranslateTransform(0, 18);
            el.RenderTransform = slide;
            el.Opacity = 0;
            var begin = TimeSpan.FromMilliseconds(startMs + i++ * stepMs);
            var d = TimeSpan.FromMilliseconds(420);
            el.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, d) { BeginTime = begin, EasingFunction = Out });
            slide.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(18, 0, d) { BeginTime = begin, EasingFunction = Out });
        }
    }
}
