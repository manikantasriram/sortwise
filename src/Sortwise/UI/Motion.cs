using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Sortwise.UI;

/// <summary>
/// Small motion system. Put Motion.Stagger="True" on a panel and its children glide in one after another
/// whenever the page is shown. Respects Windows "Animation effects" being switched off.
/// </summary>
public static class Motion
{
    public static readonly DependencyProperty StaggerProperty =
        DependencyProperty.RegisterAttached("Stagger", typeof(bool), typeof(Motion), new PropertyMetadata(false));

    public static bool GetStagger(DependencyObject o) => (bool)o.GetValue(StaggerProperty);
    public static void SetStagger(DependencyObject o, bool v) => o.SetValue(StaggerProperty, v);

    public static bool Enabled => SystemParameters.ClientAreaAnimation;

    public static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };
    public static readonly IEasingFunction Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.25 };

    /// <summary>Re-runs every staggered entrance inside <paramref name="root"/>.</summary>
    public static void PlayEntrance(DependencyObject root)
    {
        foreach (var panel in Descendants(root).OfType<Panel>().Where(GetStagger))
        {
            int i = 0;
            foreach (UIElement child in panel.Children)
            {
                if (child.Visibility != Visibility.Visible) continue;
                FadeUp(child, TimeSpan.FromMilliseconds(55 * i++));
            }
        }
    }

    public static void FadeUp(UIElement el, TimeSpan delay, double distance = 14)
    {
        if (!Enabled) { el.Opacity = 1; return; }
        var shift = el.RenderTransform as TranslateTransform;
        if (shift == null || shift.IsFrozen) { shift = new TranslateTransform(); el.RenderTransform = shift; }
        el.Opacity = 0;
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)) { BeginTime = delay, EasingFunction = Ease });
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(distance, 0, TimeSpan.FromMilliseconds(420)) { BeginTime = delay, EasingFunction = Ease });
    }

    /// <summary>Animates any double dependency property (ring fill, count-up, bar width).</summary>
    public static void To(DependencyObject target, DependencyProperty prop, double to, int ms = 900, int delayMs = 0)
    {
        if (target is not IAnimatable a) return;
        if (!Enabled) { target.SetValue(prop, to); return; }
        a.BeginAnimation(prop, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms))
        {
            BeginTime = TimeSpan.FromMilliseconds(delayMs), EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut },
        });
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            yield return c;
            foreach (var d in Descendants(c)) yield return d;
        }
    }
}
