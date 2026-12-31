using System.Windows;
using System.Windows.Media;

namespace OptiGame.App.Controls;

/// <summary>This PC as a bar, with a faint line at the minimum and a solid one at recommended. All values are 0 to 1.</summary>
public sealed class GaugeBar : FrameworkElement
{
    static DependencyProperty Number(string name) => DependencyProperty.Register(name, typeof(double), typeof(GaugeBar),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    static DependencyProperty Paint(string name) => DependencyProperty.Register(name, typeof(Brush), typeof(GaugeBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ValueProperty = Number(nameof(Value));
    public static readonly DependencyProperty MinMarkProperty = Number(nameof(MinMark));
    public static readonly DependencyProperty RecMarkProperty = Number(nameof(RecMark));
    public static readonly DependencyProperty FillProperty = Paint(nameof(Fill));
    public static readonly DependencyProperty TrackProperty = Paint(nameof(Track));
    public static readonly DependencyProperty MarkProperty = Paint(nameof(Mark));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double MinMark { get => (double)GetValue(MinMarkProperty); set => SetValue(MinMarkProperty, value); }
    public double RecMark { get => (double)GetValue(RecMarkProperty); set => SetValue(RecMarkProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public Brush? Mark { get => (Brush?)GetValue(MarkProperty); set => SetValue(MarkProperty, value); }

    protected override Size MeasureOverride(Size available) => new(0, 22);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0) return;
        double bar = 14, top = (h - bar) / 2;
        // A transparent backing so the whole row answers the tooltip.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        dc.DrawRoundedRectangle(Track, null, new Rect(0, top, w, bar), 4, 4);
        if (Value > 0) dc.DrawRoundedRectangle(Fill, null, new Rect(0, top, Math.Max(4, Math.Min(1, Value) * w), bar), 4, 4);
        Line(dc, MinMark, w, h, 0.5);
        Line(dc, RecMark, w, h, 1);
    }

    void Line(DrawingContext dc, double at, double w, double h, double opacity)
    {
        if (double.IsNaN(at) || Mark is null) return;
        dc.PushOpacity(opacity);
        dc.DrawRectangle(Mark, null, new Rect(Math.Clamp(at * w - 1, 0, w - 2), 0, 2, h));
        dc.Pop();
    }
}
