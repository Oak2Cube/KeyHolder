using System.IO;
using KeyHolder.Desktop.ViewModels;
using KeyHolder.Domain.Security;

namespace KeyHolder.Desktop.Tests;

public sealed class LockedViewModelTests
{
    private const string NewPassword = "a brand new password";

    [Fact]
    public async Task NoVaultMeansCreateMode()
    {
        var harness = await Harness.CreateAsync(seed: false, vaultCreated: false);

        Assert.True(harness.Locked.IsCreateMode);
        Assert.Equal("Create vault", harness.Locked.Heading);
        Assert.Equal("Create vault", harness.Locked.SubmitText);
    }

    [Fact]
    public async Task ExistingVaultMeansUnlockMode()
    {
        var harness = await Harness.CreateAsync();

        Assert.True(harness.Locked.IsUnlockMode);
        Assert.Equal("Unlock", harness.Locked.SubmitText);
    }

    [Fact]
    public void CreateModeWarnsThatThereIsNoRecovery()
    {
        Assert.Contains("no recovery", LockedViewModel.NoRecoveryWarning, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cannot be opened or recovered", LockedViewModel.NoRecoveryWarning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreatingTheVaultSeedsDemoEntriesAndUnlocks()
    {
        var harness = await Harness.CreateAsync(seed: false, vaultCreated: false);
        harness.Locked.Password = NewPassword;
        harness.Locked.Confirmation = NewPassword;

        harness.Locked.SubmitCommand.Execute(null);

        Assert.True(harness.Session.IsCreated);
        Assert.True(harness.Shell.IsUnlocked);
        Assert.Equal(10, harness.Vault.Entries.Count);
        Assert.Equal(string.Empty, harness.Locked.Password);
        Assert.Equal(string.Empty, harness.Locked.Confirmation);
    }

    [Fact]
    public async Task MismatchedConfirmationIsRefusedAndNothingIsCreated()
    {
        var harness = await Harness.CreateAsync(seed: false, vaultCreated: false);
        harness.Locked.Password = NewPassword;
        harness.Locked.Confirmation = NewPassword + "!";

        harness.Locked.SubmitCommand.Execute(null);

        Assert.False(harness.Session.IsCreated);
        Assert.True(harness.Shell.IsLocked);
        Assert.Contains("do not match", harness.Locked.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ShortPasswordIsRefusedWithoutEchoingIt()
    {
        var harness = await Harness.CreateAsync(seed: false, vaultCreated: false);
        harness.Locked.Password = "short";
        harness.Locked.Confirmation = "short";

        harness.Locked.SubmitCommand.Execute(null);

        Assert.False(harness.Session.IsCreated);
        Assert.Contains("at least", harness.Locked.ErrorMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("short", harness.Locked.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CorrectPasswordUnlocks()
    {
        var harness = await Harness.CreateAsync();

        harness.UnlockWithPassword();

        Assert.True(harness.Shell.IsUnlocked);
        Assert.Equal(10, harness.Vault.Entries.Count);
        Assert.Equal(string.Empty, harness.Locked.Password);
        Assert.False(harness.Locked.HasError);
    }

    [Fact]
    public async Task WrongPasswordStaysLockedAndShowsAGenericMessage()
    {
        var harness = await Harness.CreateAsync();

        harness.UnlockWithPassword("not the right one!!");

        Assert.True(harness.Shell.IsLocked);
        Assert.False(harness.Session.IsUnlocked);
        Assert.Equal(LockedViewModel.WrongPasswordMessage, harness.Locked.ErrorMessage);
        Assert.Empty(harness.Vault.Entries);
    }

    [Fact]
    public async Task DamagedVaultShowsADifferentMessage()
    {
        var harness = await Harness.CreateAsync();
        harness.Session.ForcedUnlockResult = VaultUnlockResult.Corrupt;

        harness.UnlockWithPassword();

        Assert.True(harness.Shell.IsLocked);
        Assert.Equal(LockedViewModel.CorruptVaultMessage, harness.Locked.ErrorMessage);
    }

    [Fact]
    public async Task EmptyPasswordCannotBeSubmitted()
    {
        var harness = await Harness.CreateAsync();

        Assert.False(harness.Locked.SubmitCommand.CanExecute(null));

        harness.Locked.Password = "x";
        Assert.True(harness.Locked.SubmitCommand.CanExecute(null));
    }

    [Fact]
    public async Task UnexpectedFailureKeepsTheKeysLockedAndShowsAMessage()
    {
        var harness = await Harness.CreateAsync();
        harness.Session.FailWith = new IOException("disk gone");

        harness.UnlockWithPassword();

        Assert.True(harness.Shell.IsLocked);
        Assert.False(harness.Session.IsUnlocked);
        Assert.Contains("disk gone", harness.Locked.ErrorMessage, StringComparison.Ordinal);
    }
}