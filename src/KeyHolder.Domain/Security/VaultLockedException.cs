namespace KeyHolder.Domain.Security;

/// <summary>
/// Thrown when vault data is read or written while the vault is locked.
/// </summary>
public sealed class VaultLockedException : InvalidOperationException
{
    public VaultLockedException()
        : base("The vault is locked.")
    {
    }

    public VaultLockedException(string message)
        : base(message)
    {
    }

    public VaultLockedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
