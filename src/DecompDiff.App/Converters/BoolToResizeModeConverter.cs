using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace DecompDiff.App.Converters;

public sealed class BoolToResizeModeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? ResizeMode.CanResize : ResizeMode.NoResize;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is ResizeMode.CanResize;
}
