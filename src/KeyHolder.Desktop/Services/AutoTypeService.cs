namespace KeyHolder.Desktop.Services;

/// <summary>The outcome of a Transmit attempt. Messages never contain the password.</summary>
public enum AutoTypeStatus
{
    Sent,
    NoTargetWindow,
    TargetNotInspectable,
    TargetHigherIntegrity,
    NoPassword,
    Canceled,
    TargetChanged,
    InputRejected,
    InputIncomplete,
    Failed,
}

/// <param name="Status">What happened.</param>
/// <param name="Message">A short explanation that is safe to show and log.</param>
public sealed record AutoTypeResult(AutoTypeStatus Status, string Message)
{
    public bool IsSuccess => Status == AutoTypeStatus.Sent;
}

/// <summary>Types one password into the previously active window, with guards (ADR 0014).</summary>
public interface IAutoTypeService
{
    /// <summary>
    /// Runs the Transmit flow. <paramref name="getPassword"/> is called only after the target passed the first checks,
    /// and <paramref name="stillAllowed"/> is checked again right before input so a lock or a changed selection
    /// during the delay stops the transmission.
    /// </summary>
    Task<AutoTypeResult> TransmitAsync(
        Func<Task<string?>> getPassword,
        Func<bool> stillAllowed,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// The ADR 0014 flow: remember the previous window, check its integrity level, unlock only the selected password,
/// minimize, wait 750 ms, re-verify window, process and integrity, then send the password once with Unicode input.
/// It never writes the clipboard, never sends Tab or Enter, never forces focus, and never retries.
/// </summary>
public sealed class AutoTypeService : IAutoTypeService
{
    /// <summary>The fixed wait after minimizing for the animation and focus restoration.</summary>
    public static readonly TimeSpan MinimizeDelay = TimeSpan.FromMilliseconds(750);

    public const string SentMessage = "Password sent to the previous window.";
    public const string NoTargetMessage = "No other window to type into. Click the password field in another app first, then press Transmit.";
    public const string NotInspectableMessage = "Nothing was typed: the other window's security level could not be checked.";
    public const string HigherIntegrityMessage = "Nothing was typed: the other window runs with higher privileges than KeyHolder, and Windows blocks input to it. Use Copy instead.";
    public const string NoPasswordMessage = "This entry has no password to transmit.";
    public const string CanceledMessage = "Transmit was canceled. Nothing was typed.";
    public const string TargetChangedMessage = "Nothing was typed: the active window changed.";
    public const string InputRejectedMessage = "Nothing was typed: Windows did not accept the input.";
    public const string InputIncompleteMessage = "Typing was interrupted and may be incomplete. It was not repeated; check the field.";
    public const string FailedMessage = "Transmit failed. Nothing more was typed.";

    private readonly IForegroundWindowService _windows;
    private readonly IProcessIntegrityService _integrity;
    private readonly IKeyboardInputService _keyboard;
    private readonly IAppWindowController _app;
    private readonly IDelayService _delay;

    public AutoTypeService(
        IForegroundWindowService windows,
        IProcessIntegrityService integrity,
        IKeyboardInputService keyboard,
        IAppWindowController app,
        IDelayService delay)
    {
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(integrity);
        ArgumentNullException.ThrowIfNull(keyboard);
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(delay);

        _windows = windows;
        _integrity = integrity;
        _keyboard = keyboard;
        _app = app;
        _delay = delay;
    }

    public async Task<AutoTypeResult> TransmitAsync(
        Func<Task<string?>> getPassword,
        Func<bool> stillAllowed,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(getPassword);
        ArgumentNullException.ThrowIfNull(stillAllowed);

        // 1. The previously active non-KeyHolder top-level window and its process.
        var target = _windows.FindPreviousWindow(_app.Handle, _app.ProcessId);
        if (target is not { } remembered)
        {
            return new AutoTypeResult(AutoTypeStatus.NoTargetWindow, NoTargetMessage);
        }

        // 2. Inspect before decrypting anything.
        var ownLevel = _integrity.GetIntegrityLevel(_app.ProcessId);
        var targetLevel = _integrity.GetIntegrityLevel(remembered.ProcessId);
        if (ownLevel is not { } own || targetLevel is not { } targetValue)
        {
            return new AutoTypeResult(AutoTypeStatus.TargetNotInspectable, NotInspectableMessage);
        }

        if (targetValue > own)
        {
            return new AutoTypeResult(AutoTypeStatus.TargetHigherIntegrity, HigherIntegrityMessage);
        }

        // 3. Unlock only the selected entry's password.
        string? password;
        try
        {
            password = await getPassword();
        }
        catch (OperationCanceledException)
        {
            return new AutoTypeResult(AutoTypeStatus.Canceled, CanceledMessage);
        }
        catch (Exception)
        {
            return new AutoTypeResult(AutoTypeStatus.Failed, FailedMessage);
        }

        if (string.IsNullOrEmpty(password))
        {
            return new AutoTypeResult(AutoTypeStatus.NoPassword, NoPasswordMessage);
        }

        var minimized = false;
        var restoreWindow = true;

        try
        {
            // 4. Minimize and wait for the animation and focus to settle.
            _app.Minimize();
            minimized = true;
            await _delay.DelayAsync(MinimizeDelay, cancellationToken);

            if (!stillAllowed())
            {
                return new AutoTypeResult(AutoTypeStatus.Canceled, CanceledMessage);
            }

            // 5. Same window handle, same process, equal-or-lower integrity.
            var current = _windows.GetForegroundWindow();
            if (current is not { } now || now != remembered)
            {
                return new AutoTypeResult(AutoTypeStatus.TargetChanged, TargetChangedMessage);
            }

            var recheck = _integrity.GetIntegrityLevel(now.ProcessId);
            if (recheck is not { } recheckValue || recheckValue > own)
            {
                return new AutoTypeResult(AutoTypeStatus.TargetChanged, TargetChangedMessage);
            }

            // 6. Send once. A zero or short count is never retried.
            var sent = _keyboard.SendUnicodeText(password);
            if (sent.IsComplete)
            {
                restoreWindow = false;
                return new AutoTypeResult(AutoTypeStatus.Sent, SentMessage);
            }

            return sent.IsNone
                ? new AutoTypeResult(AutoTypeStatus.InputRejected, InputRejectedMessage)
                : new AutoTypeResult(AutoTypeStatus.InputIncomplete, InputIncompleteMessage);
        }
        catch (OperationCanceledException)
        {
            return new AutoTypeResult(AutoTypeStatus.Canceled, CanceledMessage);
        }
        catch (Exception)
        {
            return new AutoTypeResult(AutoTypeStatus.Failed, FailedMessage);
        }
        finally
        {
            // 7. Temporary values go out of scope here; on any failure KeyHolder comes back with a message.
            password = null;
            if (minimized && restoreWindow)
            {
                _app.Restore();
            }
        }
    }
}