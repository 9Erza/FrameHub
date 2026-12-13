using System.Windows;
using System.Windows.Media;

namespace FrameHub.App.Helpers;

/// <summary>The line icon a themed button draws before its label.</summary>
public static class ButtonIcon
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.RegisterAttached(
        "Data", typeof(Geometry), typeof(ButtonIcon), new PropertyMetadata(null));

    public static Geometry? GetData(DependencyObject element) => (Geometry?)element.GetValue(DataProperty);
    public static void SetData(DependencyObject element, Geometry? value) => element.SetValue(DataProperty, value);
}
