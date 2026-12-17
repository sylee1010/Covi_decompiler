using System.Windows;
using System.Windows.Media;

namespace DecompDiff.App.Views;

public static class ButtonIcon
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.RegisterAttached(
        "Data",
        typeof(Geometry),
        typeof(ButtonIcon),
        new PropertyMetadata(null));

    public static void SetData(DependencyObject element, Geometry? value) => element.SetValue(DataProperty, value);

    public static Geometry? GetData(DependencyObject element) => (Geometry?)element.GetValue(DataProperty);

    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.RegisterAttached(
        "IsActive",
        typeof(bool),
        typeof(ButtonIcon),
        new FrameworkPropertyMetadata(false));

    public static void SetIsActive(DependencyObject element, bool value) => element.SetValue(IsActiveProperty, value);

    public static bool GetIsActive(DependencyObject element) => (bool)element.GetValue(IsActiveProperty);
}
