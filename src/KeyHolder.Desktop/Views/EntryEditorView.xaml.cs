using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KeyHolder.Desktop.Views;

public partial class EntryEditorView : UserControl
{
    public EntryEditorView()
    {
        InitializeComponent();
    }

    // When the editor opens, put the cursor into the title box.
    private void OnTitleLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox box)
        {
            box.Dispatcher.BeginInvoke(() => box.Focus(), System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    // When the add panel opens, put the cursor into the tag name box.
    private void OnTagNameVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is TextBox box && e.NewValue is true)
        {
            box.Dispatcher.BeginInvoke(() => box.Focus(), System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    // After a pick, the chosen icon moves to the front of the list; jump the scrollbar home so it stays in view.
    private void OnIconPickerSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ListBox list || list.SelectedItem is null)
        {
            return;
        }

        list.Dispatcher.BeginInvoke(
            () =>
            {
                if (FindScrollViewer(list) is { } scroll)
                {
                    scroll.ScrollToHome();
                }
            },
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer scroll)
        {
            return scroll;
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var found = FindScrollViewer(VisualTreeHelper.GetChild(root, i));
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }
}
