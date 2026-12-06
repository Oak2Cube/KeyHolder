using KeyHolder.Desktop.Services;

namespace KeyHolder.Desktop.Tests;

/// <summary>Every ADR 0014 abort path, with fake window, token, keyboard, and delay services.</summary>
public sealed class AutoTypeServiceTests
{
    private const string Password = "FAKE-p@ss-\u00e9\u4e2d-9";
    private const int OwnProcess = 100;
    private static readonly TargetWindow Target = new(0x1000, 4242);

    private sealed class Rig
    {
        public List<string> Log { get; } = [];

        public TargetWindow? Previous { get; set; } = Target;

        public TargetWindow? Foreground { get; set; } = Target;

        public Func<int, int?> Integrity { get; set; } = _ => IntegrityLevels.Medium;

        public Func<string, TextInputResult> Keyboard { get; set; } = text => new TextInputResult(text.Length * 2, text.Length * 2);

        public Action? DuringDelay { get; set; }

        public Exception? KeyboardThrows { get; set; }

        public TimeSpan? LastDelay { get; private set; }

        public List<string> Typed { get; } = [];

        public int ProviderCalls { get; private set; }

        public int Minimized { get; private set; }

        public int Restored { get; private set; }

        public AutoTypeService Create() => new(
            new FakeWindows(this),
            new FakeIntegrity(this),
            new FakeKeyboard(this),
            new FakeApp(this),
            new FakeDelay(this));

        public Task<string?> Provide(string? password)
        {
            ProviderCalls++;
            Log.Add("password");
            return Task.FromResult(password);
        }

        private sealed class FakeWindows(Rig rig) : IForegroundWindowService
        {
            public TargetWindow? FindPreviousWindow(nint ownWindow, int ownProcessId)
            {
                rig.Log.Add("find");
                return rig.Previous;
            }

            public TargetWindow? GetForegroundWindow()
            {
                rig.Log.Add("foreground");
                return rig.Foreground;
            }
        }

        private sealed class FakeIntegrity(Rig rig) : IProcessIntegrityService
        {
            public int? GetIntegrityLevel(int processId)
            {
                rig.Log.Add($"integrity:{processId}");
                return rig.Integrity(processId);
            }
        }

        private sealed class FakeKeyboard(Rig rig) : IKeyboardInputService
        {
            public TextInputResult SendUnicodeText(ReadOnlySpan<char> text)
            {
                rig.Log.Add("send");
                var value = text.ToString();
                rig.Typed.Add(value);

                return rig.KeyboardThrows is { } error ? throw error : rig.Keyboard(value);
            }
        }

        private sealed class FakeApp(Rig rig) : IAppWindowController
        {
            public nint Handle => 0x77;

            public int ProcessId => OwnProcess;

            public void Minimize()
            {
                rig.Minimized++;
                rig.Log.Add("minimize");
            }

            public void Restore()
            {
                rig.Restored++;
                rig.Log.Add("restore");
            }
        }

        private sealed class FakeDelay(Rig rig) : IDelayService
        {
            public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                rig.LastDelay = delay;
                rig.Log.Add("delay");
                rig.DuringDelay?.Invoke();
                return Task.CompletedTask;
            }
        }
    }

    private static Task<AutoTypeResult> RunAsync(
        Rig rig,
        Func<bool>? allowed = null,
        string? password = Password,
        CancellationToken token = default) =>
        rig.Create().TransmitAsync(() => rig.Provide(password), allowed ?? (() => true), token);

    private static void AssertMessageIsSafe(AutoTypeResult result)
    {
        Assert.DoesNotContain("FAKE", result.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HappyPathFollowsTheDocumentedOrderAndTypesTheExactPasswordOnce()
    {
        var rig = new Rig();

        var result = await RunAsync(rig);

        Assert.Equal(AutoTypeStatus.Sent, result.Status);
        Assert.True(result.IsSuccess);
        Assert.Equal([Password], rig.Typed);
        Assert.Equal(
            ["find", $"integrity:{OwnProcess}", "integrity:4242", "password", "minimize", "delay", "foreground", "integrity:4242", "send"],
            rig.Log);
        Assert.Equal(0, rig.Restored);
        AssertMessageIsSafe(result);
    }

    [Fact]
    public async Task WaitsExactlySevenHundredFiftyMilliseconds()
    {
        var rig = new Rig();

        await RunAsync(rig);

        Assert.Equal(TimeSpan.FromMilliseconds(750), rig.LastDelay);
        Assert.Equal(TimeSpan.FromMilliseconds(750), AutoTypeService.MinimizeDelay);
    }

    [Fact]
    public async Task NoOtherWindowMeansNothingIsDecryptedOrMinimized()
    {
        var rig = new Rig { Previous = null };

        var result = await RunAsync(rig);

        Assert.Equal(AutoTypeStatus.NoTargetWindow, result.Status);
        Assert.Equal(0, rig.ProviderCalls);
        Assert.Equal(0, rig.Minimized);
        Assert.Empty(rig.Typed);
    }

    [Fact]
    public async Task UninspectableTargetAbortsBeforeDecrypting()
    {
        var rig = new Rig { Integrity = pid => pid == OwnProcess ? IntegrityLevels.Medium : null };

        var result = await RunAsync(rig);

        Assert.Equal(AutoTypeStatus.TargetNotInspectable, result.Status);
        Assert.Equal(0, rig.ProviderCalls);
        Assert.Equal(0, rig.Minimized);
        Assert.Empty(rig.Typed);
    }

    [Fact]
    public async Task UninspectableOwnProcessAbortsBeforeDecrypting()
    {
        var rig = new Rig { Integrity = pid => pid == OwnProcess ? null : IntegrityLevels.Medium };

        var result = await RunAsync(rig);

        Assert.Equal(AutoTypeStatus.TargetNotInspectable, result.Status);
        Assert.Equal(0, rig.ProviderCalls);
        Assert.Empty(rig.Typed);
    }

    [Theory]
    [InlineData(IntegrityLevels.High)]
    [InlineData(IntegrityLevels.System)]
    public async Task HigherIntegrityTargetAbortsBeforeDecrypting(int targetLevel)
    {
        var rig = new Rig { Integrity = pid => pid == OwnProcess ? IntegrityLevels.Medium : targetLevel };

        var result = await RunAsync(rig);

        Assert.Equal(AutoTypeStatus.TargetHigherIntegrity, result.Status);
        Assert.Equal(0, rig.ProviderCalls);
        Assert.Equal(0, rig.Minimized);
        Assert.Empty(rig.Typed);
        AssertMessageIsSafe(result);
    }

    [Theory]
    [InlineData(IntegrityLevels.Medium)]
    [InlineData(IntegrityLevels.Low)]
    [InlineData(IntegrityLevels.Untrusted)]
    public async Task EqualOrLowerIntegrityTargetReceivesThePassword(int targetLevel)
    {
        var rig = new Rig { Integrity = pid => pid == OwnProcess ? IntegrityLevels.Medium : targetLevel };

        var result = await RunAsync(rig);

        Assert.Equal(AutoTypeStatus.Sent, result.Status);
        Assert.Equal([Password], rig.Typed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task EntryWithoutAPasswordTypesNothingAndDoesNotMinimize(string? password)
    {
        var rig = new Rig();

        var result = await RunAsync(rig, password: password);

        Assert.Equal(AutoTypeStatus.NoPassword, result.Status);
        Assert.Equal(0, rig.Minimized);
        Assert.Empty(rig.Typed);
    }

    [Fact]
    public async Task ChangedWindowAfterTheDelayReceivesNothingAndKeyHolderComesBack()
    {
        var rig = new Rig();
        rig.DuringDelay = () => rig.Foreground = new TargetWindow(0x2000, 4242);

        var result = await RunAsync(rig);

        Assert.Equal(AutoTypeStatus.TargetChanged, result.Status);
        Assert.Empty(rig.Typed);
        Assert.Equal(1, rig.Restored);
        AssertMessageIsSafe(result);
    }

    [Fact]
    public async Task SameWindowHandleWithADifferentProcessReceivesNothing()
    {
        var rig = new Rig();
        rig.DuringDelay = () => rig.Foreground = new TargetWindow(Target.Handle, 9999);

        var result = await RunAsync(rig);

        Assert.Equal(AutoTypeStatus.TargetChanged, result.Status);
        Assert.Empty(rig.Typed);
        Assert.Equal(1, rig.Restored);
    }

    [Fact]
    public async Task NoForegroundWindowAfterTheDelayReceivesNothing()
    {
        var rig = new Rig();
        rig.DuringDelay = () => rig.Foreground = null;

        var result = await RunAsync(rig);

        Assert.Equal(AutoTypeStatus.TargetChanged, result.Status);
        Assert.Empty(rig.Typed);
        Assert.Equal(1, rig.Restored);
    }

    [Fact]
    public async Task IntegrityRisingAfterTheDelayReceivesNothing()
    {
        var rig = new Rig();
        var targetCalls = 0;
        rig.Integrity = pid => pid == OwnProcess
            ? IntegrityLevels.Medium
            : ++targetCalls == 1 ? IntegrityLevels.Medium : IntegrityLevels.High;

        var result = await RunAsync(rig);

        Assert.Equal(AutoTypeStatus.TargetChanged, result.Status);
        Assert.Empty(rig.Typed);
        Assert.Equal(1, rig.Restored);
    }

    [Fact]
    public async Task TokenQueryFailingOnTheSecondCheckReceivesNothing()
    {
        var rig = new Rig();
        var targetCalls = 0;
        rig.Integrity = pid => pid == OwnProcess
            ? IntegrityLevels.Medium
            : ++targetCalls == 1 ? IntegrityLevels.Medium : null;

        var result = await RunAsync(rig);

        Assert.Equal(AutoTypeStatus.TargetChanged, result.Status);
        Assert.Empty(rig.Typed);
        Assert.Equal(1, rig.Restored);
    }

    [Fact]
    public async Task ZeroAcceptedEventsIsNotRetried()
    {
        var rig = new Rig { Keyboard = _ => new TextInputResult(0, 20) };

        var result = await RunAsync(rig);

        Assert.Equal(AutoTypeStatus.InputRejected, result.Status);
        Assert.Single(rig.Typed);
        Assert.Equal(1, rig.Restored);
        AssertMessageIsSafe(result);
    }

    [Fact]
    public async Task PartialInputIsNotRetried()
    {
        var rig = new Rig { Keyboard = _ => new TextInputResult(7, 20) };

        var result = await RunAsync(rig);

        Assert.Equal(AutoTypeStatus.InputIncomplete, result.Status);
        Assert.Single(rig.Typed);
        Assert.Equal(1, rig.Restored);
        AssertMessageIsSafe(result);
    }

    [Fact]
    public async Task KeyboardFailureRestoresKeyHolderWithAGenericMessage()
    {
        var rig = new Rig { KeyboardThrows = new InvalidOperationException($"boom {Password}") };

        var result = await RunAsync(rig);

        Assert.Equal(AutoTypeStatus.Failed, result.Status);
        Assert.Equal(1, rig.Restored);
        Assert.DoesNotContain("boom", result.Message, StringComparison.Ordinal);
        AssertMessageIsSafe(result);
    }

    [Fact]
    public async Task LockOrSelectionChangeDuringTheDelayStopsTheTransmission()
    {
        var rig = new Rig();
        var allowed = true;
        rig.DuringDelay = () => allowed = false;

        var result = await RunAsync(rig, () => allowed);

        Assert.Equal(AutoTypeStatus.Canceled, result.Status);
        Assert.Empty(rig.Typed);
        Assert.Equal(1, rig.Restored);
    }

    [Fact]
    public async Task CancellationBeforeTheDelayStopsTheTransmission()
    {
        var rig = new Rig();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        var result = await RunAsync(rig, token: source.Token);

        Assert.Equal(AutoTypeStatus.Canceled, result.Status);
        Assert.Empty(rig.Typed);
        Assert.Equal(1, rig.Restored);
    }

    [Fact]
    public async Task FailureWhileReadingThePasswordDoesNotMinimize()
    {
        var rig = new Rig();

        var result = await rig.Create().TransmitAsync(
            () => throw new InvalidOperationException($"db {Password}"),
            () => true);

        Assert.Equal(AutoTypeStatus.Failed, result.Status);
        Assert.Equal(0, rig.Minimized);
        Assert.Empty(rig.Typed);
        AssertMessageIsSafe(result);
    }

    [Fact]
    public async Task OnlyTheExactPasswordIsTypedWithNoTabOrEnter()
    {
        var rig = new Rig();

        await RunAsync(rig);

        var typed = Assert.Single(rig.Typed);
        Assert.Equal(Password, typed);
        Assert.DoesNotContain('\t', typed);
        Assert.DoesNotContain('\r', typed);
        Assert.DoesNotContain('\n', typed);
    }

    [Fact]
    public void InputResultCountsAreInterpretedStrictly()
    {
        Assert.False(new TextInputResult(0, 0).IsComplete);
        Assert.True(new TextInputResult(4, 4).IsComplete);
        Assert.False(new TextInputResult(3, 4).IsComplete);
        Assert.True(new TextInputResult(0, 4).IsNone);
    }
}
