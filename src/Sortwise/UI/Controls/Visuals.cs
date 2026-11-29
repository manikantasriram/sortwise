using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Sortwise.UI.Controls;

/// <summary>Circular progress ring drawn directly (cheap to animate). Value is 0..1.</summary>
public sealed class Ring : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(Ring),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StrokeWidthProperty = DependencyProperty.Register(nameof(StrokeWidth), typeof(double), typeof(Ring),
        new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(Ring),
        new FrameworkPropertyMetadata(Brushes.DodgerBlue, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(Brush), typeof(Ring),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromArgb(40, 128, 128, 128)), FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double StrokeWidth { get => (double)GetValue(StrokeWidthProperty); set => SetValue(StrokeWidthProperty, value); }
    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush Track { get => (Brush)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;
        double r = (size - StrokeWidth) / 2;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(null, new Pen(Track, StrokeWidth), c, r, r);

        double v = Math.Clamp(Value, 0, 0.9999);
        if (v <= 0.001) return;
        double angle = v * 360;
        Point P(double deg) { var rad = (deg - 90) * Math.PI / 180; return new Point(c.X + r * Math.Cos(rad), c.Y + r * Math.Sin(rad)); }
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(P(0), false, false);
            ctx.ArcTo(P(angle), new Size(r, r), 0, angle > 180, SweepDirection.Clockwise, true, false);
        }
        geo.Freeze();
        dc.DrawGeometry(null, new Pen(Fill, StrokeWidth) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, geo);
    }
}

/// <summary>TextBlock that counts up to its Value (animate Value with Motion.To).</summary>
public sealed class CountUp : TextBlock
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(CountUp),
        new PropertyMetadata(0.0, (d, _) => ((CountUp)d).Render()));

    public CountUp() => Loaded += (_, _) => Render(); // show "0" before any animation runs

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    /// <summary>Turns the in-flight number into text (e.g. bytes → "2.4 GB"). Defaults to a whole number.</summary>
    public Func<double, string>? Formatter { get; set; }

    private void Render() => Text = Formatter?.Invoke(Value) ?? Math.Round(Value).ToString("N0", CultureInfo.CurrentCulture);
}

/// <summary>Rounded bar whose fill fraction (0..1) can be animated. Vertical by default.</summary>
public sealed class Bar : FrameworkElement
{
    public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(nameof(Fraction), typeof(double), typeof(Bar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(Bar),
        new FrameworkPropertyMetadata(Brushes.DodgerBlue, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(Brush), typeof(Bar),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromArgb(28, 128, 128, 128)), FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty HorizontalProperty = DependencyProperty.Register(nameof(Horizontal), typeof(bool), typeof(Bar),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Fraction { get => (double)GetValue(FractionProperty); set => SetValue(FractionProperty, value); }
    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush Track { get => (Brush)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public bool Horizontal { get => (bool)GetValue(HorizontalProperty); set => SetValue(HorizontalProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double rad = Horizontal ? h / 2 : Math.Min(w / 2, 6);
        dc.DrawRoundedRectangle(Track, null, new Rect(0, 0, w, h), rad, rad);
        double f = Math.Clamp(Fraction, 0, 1);
        if (f <= 0.002) return;
        var rect = Horizontal
            ? new Rect(0, 0, Math.Max(h, w * f), h)
            : new Rect(0, h - Math.Max(w * 0.5, h * f), w, Math.Max(w * 0.5, h * f));
        dc.DrawRoundedRectangle(Fill, null, rect, rad, rad);
    }
}
