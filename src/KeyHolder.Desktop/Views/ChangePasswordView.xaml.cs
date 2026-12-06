using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace KeyHolder.Desktop.Views;

public partial class ChangePasswordView : UserControl
{
    public ChangePasswordView()
    {
        InitializeComponent();
    }

    private void OnLoaded(object sender, RoutedEventArgs e) =>
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, () => CurrentInput.Focus());
}
