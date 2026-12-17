using System.Windows;
using System.Windows.Media;

namespace DecompDiff.App.Services;

internal static class ElementTree
{
    public static DependencyObject? Parent(DependencyObject node)
    {
        if (node is Visual or System.Windows.Media.Media3D.Visual3D)
        {
            return VisualTreeHelper.GetParent(node);
        }

        if (node is FrameworkContentElement content)
        {
            return content.Parent;
        }

        return LogicalTreeHelper.GetParent(node);
    }
}
