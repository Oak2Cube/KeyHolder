namespace KeyHolder.Desktop.Services;

/// <summary>A top-level window and the process that owns it.</summary>
/// <param name="Handle">The top-level window handle (HWND).</param>
/// <param name="ProcessId">The owning process id.</param>
public readonly record struct TargetWindow(nint Handle, int ProcessId);

/// <summary>
/// Windows integrity levels as their numeric RIDs, so levels compare with &lt;, ==, &gt;.
/// </summary>
public static class IntegrityLevels
{
    public const int Untrusted = 0x0000;
    public const int Low = 0x1000;
    public const int Medium = 0x2000;
    public const int High = 0x3000;
    public const int System = 0x4000;
}

/// <summary>Finds and re-checks top-level windows. Never changes focus.</summary>
public interface IForegroundWindowService
{
    /// <summary>
    /// The window that was active before KeyHolder: the first visible, non-minimized, top-level, non-tool window below
    /// KeyHolder in the window order that belongs to another process, or <see langword="null"/> when there is none.
    /// </summary>
    TargetWindow? FindPreviousWindow(nint ownWindow, int ownProcessId);

    /// <summary>The current foreground top-level window, or <see langword="null"/> when there is none.</summary>
    TargetWindow? GetForegroundWindow();
}

/// <summary>Reads the Windows integrity level of a process token.</summary>
public interface IProcessIntegrityService
{
    /// <summary>
    /// The integrity level (see <see cref="IntegrityLevels"/>) of the process, or <see langword="null"/>
    /// when the process or its token cannot be inspected.
    /// </summary>
    int? GetIntegrityLevel(int processId);
}

/// <summary>Sends Unicode keyboard input to the window that has focus.</summary>
public interface IKeyboardInputService
{
    /// <summary>
    /// Types the text once with Unicode key events (no virtual keys, no Tab or Enter). Never retries.
    /// </summary>
    TextInputResult SendUnicodeText(ReadOnlySpan<char> text);
}

/// <summary>How many input events Windows accepted compared with how many were requested.</summary>
public readonly record struct TextInputResult(int Sent, int Expected)
{
    public bool IsComplete => Expected > 0 && Sent == Expected;

    public bool IsNone => Sent == 0;
}

/// <summary>KeyHolder's own main window: its identity, minimizing, and restoring.</summary>
public interface IAppWindowController
{
    nint Handle { get; }

    int ProcessId { get; }

    /// <summary>Minimizes the window so the previous window gets focus back.</summary>
    void Minimize();

    /// <summary>Restores the window without forcing focus (no SetForegroundWindow).</summary>
    void Restore();
}

/// <summary>A delay that tests can replace.</summary>
public interface IDelayService
{
    Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken = default);
}