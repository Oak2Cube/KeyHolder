using System.Windows.Input;
using KeyHolder.Desktop.Mvvm;
using KeyHolder.Domain.Security;

namespace KeyHolder.Desktop.ViewModels;

/// <summary>Raised when the change-master-password form closes.</summary>
public sealed class PasswordChangeCompletedEventArgs(bool changed) : EventArgs
{
    /// <summary><see langword="true"/> when the master password was changed.</summary>
    public bool Changed { get; } = changed;
}

/// <summary>
/// The Change master password form: current, new, and confirm password. The current password is re-checked
/// with Argon2id before anything changes; the vault key is rewrapped and entries are not touched.
/// Typed values are cleared on cancel, success, and lock.
/// </summary>
public sealed class ChangePasswordViewModel : ViewModelBase
{
    public const string WrongCurrentPasswordMessage = "The current master password is incorrect.";
    public const string CorruptVaultMessage = "The vault file is damaged or uses an unsupported format.";
    public const string MissingCurrentPasswordMessage = "Enter your current master password.";

    private readonly IVaultSession _session;

    private string _currentPassword = string.Empty;
    private string _newPassword = string.Empty;
    private string _confirmation = string.Empty;
    private string _errorMessage = string.Empty;
    private bool _isBusy;

    public ChangePasswordViewModel(IVaultSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;

        SaveCommand = new AsyncRelayCommand(SaveAsync, () => !IsBusy, ShowFailure);
        CancelCommand = new RelayCommand(Cancel, () => !IsBusy);
    }

    /// <summary>Raised once, when the form closes after a successful change or a cancel.</summary>
    public event EventHandler<PasswordChangeCompletedEventArgs>? Completed;

    public ICommand SaveCommand { get; }

    public ICommand CancelCommand { get; }

    public string Heading { get; } = "Change master password";

    public string CurrentPassword
    {
        get => _currentPassword;
        set => SetProperty(ref _currentPassword, value ?? string.Empty);
    }

    public string NewPassword
    {
        get => _newPassword;
        set => SetProperty(ref _newPassword, value ?? string.Empty);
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
                OnPropertyChanged(nameof(SaveText));
                OnPropertyChanged(nameof(IsIdle));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool IsIdle => !IsBusy;

    public string SaveText => IsBusy ? "Working..." : "Change password";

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

    /// <summary>Clears every typed password. Called on cancel, success, and lock.</summary>
    public void Discard()
    {
        CurrentPassword = string.Empty;
        NewPassword = string.Empty;
        Confirmation = string.Empty;
        ErrorMessage = string.Empty;
    }

    private async Task SaveAsync()
    {
        ErrorMessage = string.Empty;

        var errors = new List<string>();
        if (CurrentPassword.Length == 0)
        {
            errors.Add(MissingCurrentPasswordMessage);
        }

        errors.AddRange(
            MasterPasswordPolicy.Validate(NewPassword, Confirmation, CurrentPassword.Length == 0 ? null : CurrentPassword)
                .Select(error => error.Message));

        if (errors.Count > 0)
        {
            ErrorMessage = string.Join(Environment.NewLine, errors.Distinct());
            return;
        }

        IsBusy = true;
        try
        {
            switch (await _session.ChangePasswordAsync(CurrentPassword, NewPassword))
            {
                case ChangePasswordResult.Changed:
                    Discard();
                    Completed?.Invoke(this, new PasswordChangeCompletedEventArgs(true));
                    break;
                case ChangePasswordResult.WrongCurrentPassword:
                    ErrorMessage = WrongCurrentPasswordMessage;
                    break;
                case ChangePasswordResult.Corrupt:
                    ErrorMessage = CorruptVaultMessage;
                    break;
                default:
                    throw new InvalidOperationException("Unknown change-password result.");
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Cancel()
    {
        Discard();
        Completed?.Invoke(this, new PasswordChangeCompletedEventArgs(false));
    }

    private void ShowFailure(Exception exception) =>
        ErrorMessage = $"Could not change the master password: {exception.Message}";
}
