using KeyHolder.Domain.Entries;

namespace KeyHolder.Domain.Security;

/// <summary>
/// Rules for a new master password. The software cannot make a predictable password strong;
/// these rules only block empty, short, mismatched, or unchanged passwords.
/// </summary>
public static class MasterPasswordPolicy
{
    public const int MinimumLength = 12;
    public const int MaximumLength = 256;

    public const string PasswordField = "Password";
    public const string ConfirmationField = "Confirmation";

    /// <summary>
    /// Checks a new password and its confirmation. When <paramref name="currentPassword"/> is given,
    /// the new password must also differ from it.
    /// </summary>
    public static IReadOnlyList<ValidationError> Validate(
        string? newPassword,
        string? confirmation,
        string? currentPassword = null)
    {
        var errors = new List<ValidationError>();

        if (string.IsNullOrEmpty(newPassword))
        {
            errors.Add(new ValidationError(PasswordField, "Enter a master password."));
        }
        else if (newPassword.Length < MinimumLength)
        {
            errors.Add(new ValidationError(
                PasswordField,
                $"The master password must be at least {MinimumLength} characters."));
        }
        else if (newPassword.Length > MaximumLength)
        {
            errors.Add(new ValidationError(
                PasswordField,
                $"The master password can be at most {MaximumLength} characters."));
        }
        else if (currentPassword is not null && string.Equals(newPassword, currentPassword, StringComparison.Ordinal))
        {
            errors.Add(new ValidationError(PasswordField, "The new password must differ from the current one."));
        }

        if (!string.Equals(newPassword, confirmation, StringComparison.Ordinal))
        {
            errors.Add(new ValidationError(ConfirmationField, "The passwords do not match."));
        }

        return errors;
    }

    /// <summary>
    /// Throws <see cref="ArgumentException"/> when a new password is not acceptable.
    /// The message never contains the password.
    /// </summary>
    public static void EnsureValid(string? newPassword, string? currentPassword = null)
    {
        var errors = Validate(newPassword, newPassword, currentPassword);
        if (errors.Count > 0)
        {
            throw new ArgumentException(errors[0].Message, nameof(newPassword));
        }
    }
}
