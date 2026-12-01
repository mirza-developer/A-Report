using System.Windows;
using System.Windows.Media;

namespace AReport.Designer.Views;

/// <summary>Attached properties used by the icon-plus-label button styles (<c>Button.Tile</c>, <c>Button.Command</c>).</summary>
public static class Tile
{
    public static readonly DependencyProperty IconProperty = DependencyProperty.RegisterAttached(
        "Icon", typeof(Geometry), typeof(Tile), new PropertyMetadata(null));

    public static Geometry? GetIcon(DependencyObject element) => (Geometry?)element.GetValue(IconProperty);

    public static void SetIcon(DependencyObject element, Geometry? value) => element.SetValue(IconProperty, value);
}
