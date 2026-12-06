using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace KeyHolder.Desktop.Views;

public partial class LockedView : UserControl
{
    public LockedView()
    {
        InitializeComponent();
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            // Put the cursor in the password box as soon as the locked screen appears.
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, () => PasswordInput.Focus());
        }
    }
}
