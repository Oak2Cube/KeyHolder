using System.ComponentModel;
using System.Windows.Input;
using KeyHolder.Desktop.Mvvm;
using KeyHolder.Desktop.Services;
using KeyHolder.Domain.Locking;
using KeyHolder.Domain.Security;

namespace KeyHolder.Desktop.ViewModels;

/// <summary>
/// The window shell: locked or unlocked state, the prototype banner, and the lock command.
/// Unlocking happens on the locked screen (<see cref="LockedViewModel"/>) with the master password.
/// </summary>
public sealed class MainWindowViewModel : ViewModelBase
{
    public const string PrototypeBanner =
        "PROTOTYPE - encrypted, but not yet reviewed. Do not store real passwords.";

    private readonly VaultLockPolicy _lockPolicy;
    private readonly IClipboardService _clipboard;
    private readonly IVaultSession _session;
    private string _lockStatus = "Vault locked";

    public MainWindowViewModel(
        VaultLockPolicy lockPolicy,
        VaultViewModel vault,
        IClipboardService clipboard,
        IVaultSession session,
        LockedViewModel locked)
    {
        ArgumentNullException.ThrowIfNull(lockPolicy);
        ArgumentNullException.ThrowIfNull(vault);
        ArgumentNullException.ThrowIfNull(clipboard);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(locked);

        _lockPolicy = lockPolicy;
        _clipboard = clipboard;
        _session = session;
        Vault = vault;
        Locked = locked;

        LockCommand = new RelayCommand(() => _lockPolicy.Lock(LockReason.User), () => !IsLocked);

        _lockPolicy.Unlocked += OnUnlocked;
        _lockPolicy.Locked += OnLocked;
        Vault.PropertyChanged += OnVaultPropertyChanged;
    }

    public VaultViewModel Vault { get; }

    /// <summary>The create-vault / unlock screen.</summary>
    public LockedViewModel Locked { get; }

    public ICommand LockCommand { get; }

    public string Banner { get; } = PrototypeBanner;

    public bool IsLocked => _lockPolicy.IsLocked;

    public bool IsUnlocked => !_lockPolicy.IsLocked;

    /// <summary>
    /// Text for the status bar.
    /// </summary>
    public string StatusText => IsLocked ? _lockStatus : Vault.StatusMessage;

    private async void OnUnlocked(object? sender, EventArgs e)
    {
        NotifyLockStateChanged();

        try
        {
            await Vault.LoadAsync();
            Vault.SetStatus("Vault unlocked.");
        }
        catch (Exception exception)
        {
            Vault.SetStatus($"Could not load the vault: {exception.Message}");
        }
    }

    private void OnLocked(object? sender, LockedEventArgs e)
    {
        // Order matters: forget everything the screen showed, then drop the keys, then show the locked screen.
        Vault.Clear();
        _clipboard.ClearIfOwned();
        _session.Lock();
        Locked.Refresh();

        _lockStatus = e.Reason switch
        {
            LockReason.Idle => "Vault locked after being idle.",
            LockReason.SessionLock => "Vault locked because Windows was locked.",
            _ => "Vault locked.",
        };

        NotifyLockStateChanged();
    }

    private void OnVaultPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(VaultViewModel.StatusMessage))
        {
            OnPropertyChanged(nameof(StatusText));
        }
    }

    private void NotifyLockStateChanged()
    {
        OnPropertyChanged(nameof(IsLocked));
        OnPropertyChanged(nameof(IsUnlocked));
        OnPropertyChanged(nameof(StatusText));
        CommandManager.InvalidateRequerySuggested();
    }
}
