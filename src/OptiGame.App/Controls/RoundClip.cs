using System.Windows;
using System.Windows.Media;

namespace OptiGame.App.Controls;

/// <summary>A Border rounds its own corners but not what is inside it. This clips the art to the same curve.</summary>
public static class RoundClip
{
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached("Radius", typeof(double), typeof(RoundClip),
        new PropertyMetadata(0.0, OnRadius));

    public static double GetRadius(DependencyObject o) => (double)o.GetValue(RadiusProperty);
    public static void SetRadius(DependencyObject o, double value) => o.SetValue(RadiusProperty, value);

    static void OnRadius(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is FrameworkElement element)
            element.SizeChanged += (_, s) => element.Clip = new RectangleGeometry(new Rect(s.NewSize), (double)e.NewValue, (double)e.NewValue);
    }
}
