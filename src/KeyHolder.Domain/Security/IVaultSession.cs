namespace KeyHolder.Domain.Security;

/// <summary>The outcome of an unlock attempt.</summary>
public enum VaultUnlockResult
{
    /// <summary>The vault is unlocked.</summary>
    Unlocked,

    /// <summary>The master password is wrong (or the protected header was changed). The UI shows one generic message.</summary>
    WrongPassword,

    /// <summary>The vault header is malformed or uses unsupported settings.</summary>
    Corrupt,
}

/// <summary>The outcome of a master-password change.</summary>
public enum ChangePasswordResult
{
    /// <summary>The vault key is now wrapped for the new password.</summary>
    Changed,

    /// <summary>The current password is wrong. Nothing was changed.</summary>
    WrongCurrentPassword,

    /// <summary>The vault header is malformed. Nothing was changed.</summary>
    Corrupt,
}

/// <summary>
/// The master-password session of the local vault. It owns the unlocked keys; no byte arrays or
/// crypto types are exposed. Argon2id is slow on purpose, so the async methods run it off the caller's thread.
/// </summary>
public interface IVaultSession
{
    /// <summary>Whether the vault has been created (a vault header exists).</summary>
    bool IsCreated { get; }

    /// <summary>Whether the vault keys are currently available.</summary>
    bool IsUnlocked { get; }

    /// <summary>
    /// Creates the vault for a new master password and leaves it unlocked.
    /// </summary>
    /// <exception cref="ArgumentException">The password does not meet <see cref="MasterPasswordPolicy"/>.</exception>
    /// <exception cref="InvalidOperationException">The vault already exists.</exception>
    Task CreateAsync(string password, CancellationToken cancellationToken = default);

    /// <summary>
    /// Unlocks the existing vault with the master password.
    /// </summary>
    /// <exception cref="InvalidOperationException">The vault has not been created.</exception>
    Task<VaultUnlockResult> UnlockAsync(string password, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks the current password, then wraps the same vault key for the new password under a new salt in one
    /// transaction. Entry data is not changed. The vault must be unlocked.
    /// </summary>
    /// <exception cref="ArgumentException">The new password does not meet <see cref="MasterPasswordPolicy"/>.</exception>
    /// <exception cref="VaultLockedException">The vault is locked.</exception>
    Task<ChangePasswordResult> ChangePasswordAsync(
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default);

    /// <summary>Drops and zeroes the vault keys. Safe to call when already locked.</summary>
    void Lock();
}
