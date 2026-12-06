using KeyHolder.Desktop.Services.Native;

namespace KeyHolder.Desktop.Services;

/// <summary>Reads window order and the foreground window with Win32. Read-only: it never changes focus.</summary>
internal sealed class WindowsForegroundWindowService : IForegroundWindowService
{
    // A safety bound for the window-order walk.
    private const int MaximumWindowsToInspect = 2000;

    public TargetWindow? FindPreviousWindow(nint ownWindow, int ownProcessId)
    {
        var window = ownWindow == 0 ? NativeMethods.GetTopWindow(0) : NativeMethods.GetWindow(ownWindow, NativeMethods.GetWindowNext);

        for (var inspected = 0; window != 0 && inspected < MaximumWindowsToInspect; inspected++)
        {
            if (IsCandidate(window, ownProcessId, out var processId))
            {
                return new TargetWindow(window, processId);
            }

            window = NativeMethods.GetWindow(window, NativeMethods.GetWindowNext);
        }

        return null;
    }

    public TargetWindow? GetForegroundWindow()
    {
        var foreground = NativeMethods.GetForegroundWindow();
        if (foreground == 0)
        {
            return null;
        }

        var root = NativeMethods.GetAncestor(foreground, NativeMethods.GetAncestorRoot);
        var top = root != 0 ? root : foreground;

        return TryGetProcessId(top, out var processId) ? new TargetWindow(top, processId) : null;
    }

    private static bool IsCandidate(nint window, int ownProcessId, out int processId)
    {
        processId = 0;

        if (!NativeMethods.IsWindowVisible(window) || NativeMethods.IsIconic(window))
        {
            return false;
        }

        // Tool windows, owned windows (dialogs, popups), and cloaked windows (other virtual desktops,
        // suspended store apps) are not what the user was working in.
        if ((NativeMethods.GetWindowLong(window, NativeMethods.ExStyleIndex) & NativeMethods.ExStyleToolWindow) != 0
            || NativeMethods.GetWindow(window, NativeMethods.GetWindowOwner) != 0
            || IsCloaked(window))
        {
            return false;
        }

        if (!TryGetProcessId(window, out processId))
        {
            return false;
        }

        return processId != ownProcessId;
    }

    private static bool IsCloaked(nint window) =>
        NativeMethods.DwmGetWindowAttribute(window, NativeMethods.DwmCloaked, out var cloaked, sizeof(int)) == 0
        && cloaked != 0;

    private static bool TryGetProcessId(nint window, out int processId)
    {
        _ = NativeMethods.GetWindowThreadProcessId(window, out var id);
        processId = (int)id;
        return id != 0;
    }
}