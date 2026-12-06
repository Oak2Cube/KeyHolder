using KeyHolder.Cryptography;
using KeyHolder.Desktop.Services;
using KeyHolder.Desktop.ViewModels;
using KeyHolder.Domain.Entries;
using KeyHolder.Domain.Locking;
using KeyHolder.Domain.Security;
using KeyHolder.Infrastructure.FakeData;
using KeyHolder.Infrastructure.InMemory;

namespace KeyHolder.Desktop.Tests;

internal sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; private set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public void Advance(TimeSpan amount) => UtcNow += amount;
}

internal sealed class FakeClipboard : IClipboardService
{
    public string? Text { get; private set; }

    public TimeSpan? ClearAfter { get; private set; }

    public int ClearCalls { get; private set; }

    public void SetSecret(string text, TimeSpan clearAfter)
    {
        Text = text;
        ClearAfter = clearAfter;
    }

    public void ClearIfOwned()
    {
        ClearCalls++;
        Text = null;
    }
}

internal sealed class FakeDialogs : IDialogService
{
    public bool Answer { get; set; } = true;

    public int Asked { get; private set; }

    public bool Confirm(string title, string message)
    {
        Asked++;
        return Answer;
    }
}

internal sealed class FakeAutoTypeService : IAutoTypeService
{
    public AutoTypeResult Result { get; set; } = new(AutoTypeStatus.Sent, AutoTypeService.SentMessage);

    public int Calls { get; private set; }

    public string? PasswordSeen { get; private set; }

    public bool? AllowedAtEnd { get; private set; }

    public Action? DuringTransmit { get; set; }

    public async Task<AutoTypeResult> TransmitAsync(
        Func<Task<string?>> getPassword,
        Func<bool> stillAllowed,
        CancellationToken cancellationToken = default)
    {
        Calls++;
        PasswordSeen = await getPassword();
        DuringTransmit?.Invoke();
        AllowedAtEnd = stillAllowed();
        return Result;
    }
}
/// <summary>
/// A master-password session without Argon2id: it remembers one password and reports the same results as the real one.
/// </summary>
internal sealed class FakeVaultSession : IVaultSession
{
    public string? Password { get; private set; }

    public bool IsCreated => Password is not null;

    public bool IsUnlocked { get; private set; }

    public int LockCalls { get; private set; }

    public VaultUnlockResult? ForcedUnlockResult { get; set; }

    public Exception? FailWith { get; set; }

    public Task CreateAsync(string password, CancellationToken cancellationToken = default)
    {
        if (FailWith is not null)
        {
            return Task.FromException(FailWith);
        }

        MasterPasswordPolicy.EnsureValid(password);
        Password = password;
        IsUnlocked = true;
        return Task.CompletedTask;
    }

    public Task<VaultUnlockResult> UnlockAsync(string password, CancellationToken cancellationToken = default)
    {
        if (FailWith is not null)
        {
            return Task.FromException<VaultUnlockResult>(FailWith);
        }

        if (ForcedUnlockResult is { } forced)
        {
            return Task.FromResult(forced);
        }

        if (!string.Equals(password, Password, StringComparison.Ordinal))
        {
            return Task.FromResult(VaultUnlockResult.WrongPassword);
        }

        IsUnlocked = true;
        return Task.FromResult(VaultUnlockResult.Unlocked);
    }

    public Task<ChangePasswordResult> ChangePasswordAsync(
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        if (!IsUnlocked)
        {
            throw new VaultLockedException();
        }

        if (!string.Equals(currentPassword, Password, StringComparison.Ordinal))
        {
            return Task.FromResult(ChangePasswordResult.WrongCurrentPassword);
        }

        MasterPasswordPolicy.EnsureValid(newPassword, currentPassword);
        Password = newPassword;
        return Task.FromResult(ChangePasswordResult.Changed);
    }

    public void Lock()
    {
        IsUnlocked = false;
        LockCalls++;
    }
}
/// <summary>
/// A complete view model graph over an in-memory repository holding the fake demo data.
/// </summary>
internal sealed class Harness
{
    private Harness()
    {
    }

    public FakeClock Clock { get; } = new();

    public FakeClipboard Clipboard { get; } = new();

    public FakeDialogs Dialogs { get; } = new();

    public const string Password = "correct master password";

    public FakeVaultSession Session { get; } = new();

    public FakeAutoTypeService AutoType { get; } = new();

    public InMemoryEntryRepository Repository { get; } = new();

    public VaultLockPolicy Policy { get; private set; } = null!;

    public SecretViewModel Secret { get; private set; } = null!;

    public VaultViewModel Vault { get; private set; } = null!;

    public LockedViewModel Locked { get; private set; } = null!;

    public MainWindowViewModel Shell { get; private set; } = null!;

    public static async Task<Harness> CreateAsync(bool seed = true, bool vaultCreated = true)
    {
        var harness = new Harness();
        if (vaultCreated)
        {
            await harness.Session.CreateAsync(Password);
            harness.Session.Lock();
        }

        if (seed)
        {
            await new FakeDataSeeder(harness.Repository, harness.Clock).SeedIfNeededAsync();
        }

        harness.Policy = new VaultLockPolicy(harness.Clock, TimeSpan.FromMinutes(5));
        harness.Secret = new SecretViewModel(harness.Repository, harness.Clipboard, harness.Clock, harness.AutoType);
        harness.Vault = new VaultViewModel(
            harness.Repository,
            harness.Repository,
            harness.Repository,
            harness.Clock,
            new PasswordGenerator(),
            harness.Dialogs,
            harness.Secret,
            harness.Session);
        harness.Locked = new LockedViewModel(harness.Session, harness.Policy, new FakeDataSeeder(harness.Repository, harness.Clock));
        harness.Shell = new MainWindowViewModel(harness.Policy, harness.Vault, harness.Clipboard, harness.Session, harness.Locked);
        return harness;
    }

    /// <summary>Types the master password on the locked screen and submits it, like the user does.</summary>
    public void UnlockWithPassword(string? password = null)
    {
        Locked.Password = password ?? Password;
        Locked.SubmitCommand.Execute(null);
    }

    public async Task<EntryListItemViewModel> SelectAsync(string title)
    {
        await Vault.LoadAsync();
        var item = Vault.Entries.Single(entry => entry.Title == title);
        Vault.SelectedEntry = item;
        return item;
    }
}
