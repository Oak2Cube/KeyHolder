using System.Windows.Input;
using KeyHolder.Desktop.Mvvm;
using KeyHolder.Domain.Locking;
using KeyHolder.Domain.Security;
using KeyHolder.Infrastructure.FakeData;

namespace KeyHolder.Desktop.ViewModels;

/// <summary>
/// The locked screen. It has two modes: <b>Create vault</b> (no vault exists yet: master password twice)
/// and <b>Unlock</b> (master password once). A successful create or unlock unlocks the
/// <see cref="VaultLockPolicy"/>, which loads the workspace. There is no recovery key.
/// </summary>
public sealed class LockedViewModel : ViewModelBase
{
    public const string WrongPasswordMessage = "The master password is incorrect.";
    public const string CorruptVaultMessage = "The vault file is damaged or uses an unsupported format.";

    public const string NoRecoveryWarning =
        "There is no recovery key. If you forget this master password, the vault cannot be opened or recovered.";

    private readonly IVaultSession _session;
    private readonly VaultLockPolicy _lockPolicy;
    private readonly FakeDataSeeder _seeder;

    private bool _isCreateMode;
    private bool _isBusy;
    private string _password = string.Empty;
    private string _confirmation = string.Empty;
    private string _errorMessage = string.Empty;

    public LockedViewModel(IVaultSession session, VaultLockPolicy lockPolicy, FakeDataSeeder seeder)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(lockPolicy);
        ArgumentNullException.ThrowIfNull(seeder);

        _session = session;
        _lockPolicy = lockPolicy;
        _seeder = seeder;

        SubmitCommand = new AsyncRelayCommand(
            SubmitAsync,
            () => !IsBusy && _password.Length > 0,
            exception => ShowFailure(exception));

        Refresh();
    }

    public ICommand SubmitCommand { get; }

    /// <summary><see langword="true"/> while no vault exists and the master password is being chosen.</summary>
    public bool IsCreateMode
    {
        get => _isCreateMode;
        private set
        {
            if (SetProperty(ref _isCreateMode, value))
            {
                OnPropertyChanged(nameof(IsUnlockMode));
                OnPropertyChanged(nameof(Heading));
                OnPropertyChanged(nameof(Subtitle));
                OnPropertyChanged(nameof(SubmitText));
                OnPropertyChanged(nameof(BadgeText));
            }
        }
    }

    public bool IsUnlockMode => !IsCreateMode;

    public string BadgeText => IsCreateMode ? "NEW" : "LOCKED";

    public string Heading => IsCreateMode ? "Create vault" : "KeyHolder";

    public string Subtitle => IsCreateMode
        ? "Choose a master password for your new encrypted vault."
        : "Enter your master password to unlock the vault.";

    public string SubmitText => IsBusy
        ? "Working..."
        : IsCreateMode ? "Create vault" : "Unlock";

    public string Password
    {
        get => _password;
        set
        {
            if (SetProperty(ref _password, value ?? string.Empty))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string Confirmation
    {
        get => _confirmation;
        set => SetProperty(ref _confirmation, value ?? string.Empty);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(SubmitText));
                OnPropertyChanged(nameof(IsIdle));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool IsIdle => !IsBusy;

    public string ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => ErrorMessage.Length > 0;

    /// <summary>
    /// Chooses Create or Unlock mode from the stored vault and clears every typed value.
    /// Called at startup and whenever the vault locks.
    /// </summary>
    public void Refresh()
    {
        ClearFields();
        ErrorMessage = string.Empty;
        IsCreateMode = !_session.IsCreated;
    }

    private async Task SubmitAsync()
    {
        ErrorMessage = string.Empty;
        IsBusy = true;

        try
        {
            if (IsCreateMode)
            {
                var errors = MasterPasswordPolicy.Validate(Password, Confirmation);
                if (errors.Count > 0)
                {
                    ErrorMessage = string.Join(Environment.NewLine, errors.Select(e => e.Message).Distinct());
                    return;
                }

                await _session.CreateAsync(Password);
            }
            else
            {
                switch (await _session.UnlockAsync(Password))
                {
                    case VaultUnlockResult.WrongPassword:
                        ErrorMessage = WrongPasswordMessage;
                        return;
                    case VaultUnlockResult.Corrupt:
                        ErrorMessage = CorruptVaultMessage;
                        return;
                    case VaultUnlockResult.Unlocked:
                        break;
                    default:
                        throw new InvalidOperationException("Unknown unlock result.");
                }
            }

            // The demo entries are added once, right after the vault exists (and again, harmlessly, on any
            // later unlock if an earlier attempt was interrupted). The seeder is a no-op once it has run.
            await _seeder.SeedIfNeededAsync();

            ClearFields();
            _lockPolicy.Unlock();
        }
        catch
        {
            // Never leave the keys unlocked behind a locked screen.
            _session.Lock();
            Refresh();
            throw;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ShowFailure(Exception exception) =>
        ErrorMessage = $"Could not open the vault: {exception.Message}";

    private void ClearFields()
    {
        Password = string.Empty;
        Confirmation = string.Empty;
    }
}
