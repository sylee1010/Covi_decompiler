using System.Globalization;
using System.Windows.Data;
using DecompDiff.Core.Models;

namespace DecompDiff.App.Converters;

public sealed class FolderBadgeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is FolderFileStatus status ? FolderStatusMarks.Badge(status) : "";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
