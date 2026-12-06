using System.Windows;
using System.Windows.Interop;

namespace KeyHolder.Desktop.Services;

/// <summary>Minimizes and restores the WPF main window. Restoring never calls SetForegroundWindow.</summary>
internal sealed class WpfAppWindowController : IAppWindowController
{
    public nint Handle =>
        Application.Current?.MainWindow is { } window ? new WindowInteropHelper(window).Handle : 0;

    public int ProcessId => Environment.ProcessId;

    public void Minimize()
    {
        if (Application.Current?.MainWindow is { } window)
        {
            window.WindowState = WindowState.Minimized;
        }
    }

    public void Restore()
    {
        if (Application.Current?.MainWindow is { } window && window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }
    }
}