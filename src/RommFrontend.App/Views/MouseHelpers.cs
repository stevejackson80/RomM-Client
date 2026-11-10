using System.Windows;
using System.Windows.Controls;

namespace RommFrontend.App.Views;

internal static class MouseHelpers
{
    /// <summary>
    /// The data item under a click. WPF's own click-to-select requires the ListBoxItem to be focusable,
    /// but our items are deliberately not (selection is driven by the controller), so we do it ourselves.
    /// </summary>
    public static object? ItemAt(ListBox list, object originalSource) =>
        originalSource is DependencyObject d && ItemsControl.ContainerFromElement(list, d) is ListBoxItem c
            ? list.ItemContainerGenerator.ItemFromContainer(c)
            : null;
}
