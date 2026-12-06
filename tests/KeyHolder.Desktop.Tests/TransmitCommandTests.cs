using KeyHolder.Desktop.Services;
using KeyHolder.Domain.Entries;

namespace KeyHolder.Desktop.Tests;

public sealed class TransmitCommandTests
{
    private const string Title = "Fake Bank";

    private static async Task<Harness> UnlockedWithSelectionAsync()
    {
        var harness = await Harness.CreateAsync();
        harness.UnlockWithPassword();
        await harness.SelectAsync(Title);
        return harness;
    }

    [Fact]
    public async Task TransmitPassesOnlyTheSelectedEntrysPasswordAndShowsTheResultMessage()
    {
        var harness = await UnlockedWithSelectionAsync();
        var expected = (await harness.Repository.GetSecretAsync(harness.Vault.SelectedEntry!.Id))!.Password;

        harness.Secret.TransmitPasswordCommand.Execute(null);

        Assert.Equal(1, harness.AutoType.Calls);
        Assert.False(string.IsNullOrEmpty(expected));
        Assert.Equal(expected, harness.AutoType.PasswordSeen);
        Assert.Equal(AutoTypeService.SentMessage, harness.Secret.Message);
    }

    [Fact]
    public async Task TransmitDoesNotTouchTheClipboardOrRevealThePassword()
    {
        var harness = await UnlockedWithSelectionAsync();

        harness.Secret.TransmitPasswordCommand.Execute(null);

        Assert.Null(harness.Clipboard.Text);
        Assert.Null(harness.Clipboard.ClearAfter);
        Assert.False(harness.Secret.IsPasswordRevealed);
        Assert.Equal(SecretPlaceholder.Value, harness.Secret.PasswordDisplay);
    }

    [Fact]
    public async Task FailureMessageFromTheServiceIsShownAsIs()
    {
        var harness = await UnlockedWithSelectionAsync();
        harness.AutoType.Result = new AutoTypeResult(AutoTypeStatus.TargetChanged, AutoTypeService.TargetChangedMessage);

        harness.Secret.TransmitPasswordCommand.Execute(null);

        Assert.Equal(AutoTypeService.TargetChangedMessage, harness.Secret.Message);
    }

    [Fact]
    public async Task TransmitIsUnavailableWithoutASelectedEntry()
    {
        var harness = await Harness.CreateAsync();
        harness.UnlockWithPassword();

        Assert.False(harness.Secret.TransmitPasswordCommand.CanExecute(null));

        await harness.SelectAsync(Title);
        Assert.True(harness.Secret.TransmitPasswordCommand.CanExecute(null));
    }

    [Fact]
    public async Task ChangingTheSelectionDuringTransmitStopsIt()
    {
        var harness = await UnlockedWithSelectionAsync();
        harness.AutoType.DuringTransmit = () =>
            harness.Vault.SelectedEntry = harness.Vault.Entries.First(entry => entry.Title != Title);

        harness.Secret.TransmitPasswordCommand.Execute(null);

        Assert.False(harness.AutoType.AllowedAtEnd);
    }

    [Fact]
    public async Task LockingDuringTransmitStopsIt()
    {
        var harness = await UnlockedWithSelectionAsync();
        harness.AutoType.DuringTransmit = () => harness.Shell.LockCommand.Execute(null);

        harness.Secret.TransmitPasswordCommand.Execute(null);

        Assert.False(harness.AutoType.AllowedAtEnd);
    }

    [Fact]
    public void MessagesAreFixedTextWithoutAnySecret()
    {
        string[] messages =
        [
            AutoTypeService.SentMessage, AutoTypeService.NoTargetMessage, AutoTypeService.NotInspectableMessage,
            AutoTypeService.HigherIntegrityMessage, AutoTypeService.NoPasswordMessage, AutoTypeService.CanceledMessage,
            AutoTypeService.TargetChangedMessage, AutoTypeService.InputRejectedMessage,
            AutoTypeService.InputIncompleteMessage, AutoTypeService.FailedMessage,
        ];

        Assert.All(messages, message => Assert.False(string.IsNullOrWhiteSpace(message)));
    }
}
