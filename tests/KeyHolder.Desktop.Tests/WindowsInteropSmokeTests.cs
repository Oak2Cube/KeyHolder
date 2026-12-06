using KeyHolder.Desktop.Services;

namespace KeyHolder.Desktop.Tests;

/// <summary>
/// Calls the real read-only Win32 services. Nothing here sends keyboard input or changes focus.
/// </summary>
public sealed class WindowsInteropSmokeTests
{
    [Fact]
    public void OwnProcessHasAReadableIntegrityLevel()
    {
        var level = new WindowsProcessIntegrityService().GetIntegrityLevel(Environment.ProcessId);

        Assert.NotNull(level);
        Assert.InRange(level.Value, IntegrityLevels.Untrusted, IntegrityLevels.System);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void InvalidProcessIdsAreNotInspectable(int processId)
    {
        Assert.Null(new WindowsProcessIntegrityService().GetIntegrityLevel(processId));
    }

    [Fact]
    public void MissingProcessIsNotInspectable()
    {
        Assert.Null(new WindowsProcessIntegrityService().GetIntegrityLevel(int.MaxValue));
    }

    [Fact]
    public void EmptyTextSendsNothing()
    {
        var result = new WindowsKeyboardInputService().SendUnicodeText([]);

        Assert.Equal(new TextInputResult(0, 0), result);
        Assert.False(result.IsComplete);
    }

    [Fact]
    public void WindowQueriesDoNotThrow()
    {
        var service = new WindowsForegroundWindowService();

        _ = service.GetForegroundWindow();
        var previous = service.FindPreviousWindow(0, Environment.ProcessId);

        if (previous is { } window)
        {
            Assert.NotEqual(Environment.ProcessId, window.ProcessId);
        }
    }
}
