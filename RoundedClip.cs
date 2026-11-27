using System.Windows;
using System.Windows.Media;

namespace PurgeX;

/// <summary>Recorte arredondado real; `ClipToBounds` do WPF é retangular e não basta para cantos redondos.</summary>
public static class RoundedClip
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(RoundedClip), new PropertyMetadata(false, OnChanged));

    public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);
    public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;

        if ((bool)e.NewValue)
        {
            element.Loaded += OnLoaded;
            element.SizeChanged += OnSizeChanged;
            Apply(element);
        }
        else
        {
            element.Loaded -= OnLoaded;
            element.SizeChanged -= OnSizeChanged;
            element.Clip = null;
        }
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element) Apply(element);
    }

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is FrameworkElement element) Apply(element);
    }

    private static void Apply(FrameworkElement element)
    {
        double width = element.ActualWidth;
        double height = element.ActualHeight;
        if (width <= 0 || height <= 0) return;

        double radius = 0;
        if (element is System.Windows.Controls.Border border)
        {
            var cr = border.CornerRadius;
            radius = Math.Min(Math.Min(cr.TopLeft, cr.TopRight), Math.Min(cr.BottomRight, cr.BottomLeft));
        }

        radius = Math.Min(radius, Math.Min(width, height) / 2.0);
        var geometry = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
        geometry.Freeze();
        element.Clip = geometry;
    }
}
