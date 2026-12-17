using System.Windows;
using System.Windows.Controls;

namespace DecompDiff.App.Behaviors;

public static class ScrollIntoViewBehavior
{
    public static readonly DependencyProperty TokenProperty = DependencyProperty.RegisterAttached(
        "Token",
        typeof(int),
        typeof(ScrollIntoViewBehavior),
        new PropertyMetadata(0, OnTokenChanged));

    public static readonly DependencyProperty IndexProperty = DependencyProperty.RegisterAttached(
        "Index",
        typeof(int),
        typeof(ScrollIntoViewBehavior),
        new PropertyMetadata(-1));

    public static int GetToken(DependencyObject element) => (int)element.GetValue(TokenProperty);

    public static void SetToken(DependencyObject element, int value) => element.SetValue(TokenProperty, value);

    public static int GetIndex(DependencyObject element) => (int)element.GetValue(IndexProperty);

    public static void SetIndex(DependencyObject element, int value) => element.SetValue(IndexProperty, value);

    private static void OnTokenChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not ListBox listBox)
        {
            return;
        }

        listBox.Dispatcher.BeginInvoke(() =>
        {
            var index = GetIndex(listBox);
            if (index < 0 || index >= listBox.Items.Count)
            {
                return;
            }

            listBox.ScrollIntoView(listBox.Items[index]);
            listBox.UpdateLayout();
        }, System.Windows.Threading.DispatcherPriority.Background);
    }
}
