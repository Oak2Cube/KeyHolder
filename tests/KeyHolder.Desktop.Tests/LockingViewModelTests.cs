using KeyHolder.Domain.Entries;
using KeyHolder.Domain.Locking;

namespace KeyHolder.Desktop.Tests;

public sealed class LockingViewModelTests
{
    [Fact]
    public async Task ApplicationStartsLockedWithAnEmptyWorkspace()
    {
        var harness = await Harness.CreateAsync();

        Assert.True(harness.Shell.IsLocked);
        Assert.Empty(harness.Vault.Entries);
        Assert.Equal("Vault locked", harness.Shell.StatusText);
    }

    [Fact]
    public async Task UnlockLoadsTheEntries()
    {
        var harness = await Harness.CreateAsync();

        harness.UnlockWithPassword();

        Assert.True(harness.Shell.IsUnlocked);
        Assert.Equal(10, harness.Vault.Entries.Count);
        Assert.Equal("Vault unlocked.", harness.Shell.StatusText);
    }

    [Fact]
    public async Task UserLockForgetsEverythingTheScreenShowed()
    {
        var harness = await Harness.CreateAsync();
        harness.UnlockWithPassword();
        harness.Vault.SearchText = "bank";
        harness.Vault.SelectedEntry = harness.Vault.Entries.Single();
        harness.Secret.RevealPasswordCommand.Execute(null);
        harness.Vault.EditCommand.Execute(null);
        Assert.NotNull(harness.Vault.Editor);
        harness.Secret.CopyPasswordCommand.Execute(null);
        harness.Secret.RevealPasswordCommand.Execute(null);
        Assert.NotNull(harness.Clipboard.Text);
        Assert.True(harness.Secret.IsPasswordRevealed);

        harness.Shell.LockCommand.Execute(null);

        Assert.True(harness.Shell.IsLocked);
        Assert.Empty(harness.Vault.Entries);
        Assert.Empty(harness.Vault.DTagFilters);
        Assert.Null(harness.Vault.SelectedEntry);
        Assert.Null(harness.Vault.Editor);
        Assert.Equal(string.Empty, harness.Vault.SearchText);
        Assert.Equal(SecretPlaceholder.Value, harness.Secret.PasswordDisplay);
        Assert.Null(harness.Clipboard.Text);
        Assert.True(harness.Clipboard.ClearCalls > 0);
    }

    [Fact]
    public async Task IdleTimeoutLocksAndExplainsWhy()
    {
        var harness = await Harness.CreateAsync();
        harness.UnlockWithPassword();

        harness.Clock.Advance(TimeSpan.FromMinutes(5));
        harness.Policy.CheckIdle();

        Assert.True(harness.Shell.IsLocked);
        Assert.Empty(harness.Vault.Entries);
        Assert.Contains("idle", harness.Shell.StatusText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task WindowsSessionLockLocksAndExplainsWhy()
    {
        var harness = await Harness.CreateAsync();
        harness.UnlockWithPassword();

        harness.Policy.Lock(LockReason.SessionLock);

        Assert.True(harness.Shell.IsLocked);
        Assert.Contains("Windows", harness.Shell.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnlockAfterLockShowsTheEntriesAgainWithoutOldState()
    {
        var harness = await Harness.CreateAsync();
        harness.UnlockWithPassword();
        harness.Vault.SearchText = "bank";
        harness.Shell.LockCommand.Execute(null);

        harness.UnlockWithPassword();

        Assert.Equal(10, harness.Vault.Entries.Count);
        Assert.Equal(string.Empty, harness.Vault.SearchText);
        Assert.Null(harness.Vault.SelectedEntry);
    }

    [Fact]
    public async Task BannerSaysEncryptedButNotYetReviewed()
    {
        var harness = await Harness.CreateAsync();

        Assert.Equal("PROTOTYPE - encrypted, but not yet reviewed. Do not store real passwords.", harness.Shell.Banner);
    }

    [Fact]
    public async Task LockingAlsoLocksTheKeySession()
    {
        var harness = await Harness.CreateAsync();
        harness.UnlockWithPassword();
        Assert.True(harness.Session.IsUnlocked);
        var before = harness.Session.LockCalls;

        harness.Shell.LockCommand.Execute(null);

        Assert.False(harness.Session.IsUnlocked);
        Assert.Equal(before + 1, harness.Session.LockCalls);
    }

    [Fact]
    public async Task IdleLockAlsoLocksTheKeySession()
    {
        var harness = await Harness.CreateAsync();
        harness.UnlockWithPassword();

        harness.Clock.Advance(TimeSpan.FromMinutes(5));
        harness.Policy.CheckIdle();

        Assert.False(harness.Session.IsUnlocked);
    }

    [Fact]
    public async Task LockedScreenIsClearedAfterLocking()
    {
        var harness = await Harness.CreateAsync();
        harness.UnlockWithPassword();

        harness.Shell.LockCommand.Execute(null);

        Assert.Equal(string.Empty, harness.Locked.Password);
        Assert.Equal(string.Empty, harness.Locked.Confirmation);
        Assert.True(harness.Locked.IsUnlockMode);
    }
}