using System.Security.Cryptography;

namespace KeyHolder.Cryptography;

/// <summary>
/// Creates a vault key, wraps it with a password-derived key, unlocks it again, and rewraps it for a new password.
/// Argon2id is slow on purpose; call these methods off the UI thread.
/// </summary>
public static class VaultKeyWrapper
{
    /// <summary>
    /// Makes a new random vault key and wraps it for <paramref name="password"/>.
    /// Dispose the returned keys when the vault locks.
    /// </summary>
    public static (VaultHeader Header, VaultKeys Keys) CreateVault(string password, Guid vaultId, KdfParameters? parameters = null)
    {
        var vaultKey = RandomNumberGenerator.GetBytes(EnvelopeFormat.KeyLength);

        try
        {
            var header = Wrap(vaultKey, password, vaultId, parameters ?? KdfParameters.Default);
            return (header, new VaultKeys(vaultKey));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(vaultKey);
        }
    }

    /// <summary>
    /// Unlocks the vault key with the master password.
    /// </summary>
    /// <exception cref="CryptoFormatException">The header is malformed or outside the allowed bounds.</exception>
    /// <exception cref="EnvelopeAuthenticationException">The password is wrong or the wrapped key was changed.</exception>
    public static VaultKeys Unlock(string password, Guid vaultId, VaultHeader header)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(header);

        header.Kdf.Validate();

        var passwordKey = Argon2idKeyDerivation.DeriveKey(password, header.Salt, header.Kdf);
        byte[]? vaultKey = null;

        try
        {
            vaultKey = EnvelopeCipher.Open(passwordKey, WrapContext(vaultId), header.WrappedVaultKey);

            if (vaultKey.Length != EnvelopeFormat.KeyLength)
            {
                throw new CryptoFormatException("The wrapped vault key has an invalid length.");
            }

            return new VaultKeys(vaultKey);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordKey);
            if (vaultKey is not null)
            {
                CryptographicOperations.ZeroMemory(vaultKey);
            }
        }
    }

    /// <summary>
    /// Wraps the same vault key for a new password under a new random salt.
    /// Entry envelopes do not change.
    /// </summary>
    public static VaultHeader Rewrap(VaultKeys keys, string newPassword, Guid vaultId, KdfParameters? parameters = null)
    {
        ArgumentNullException.ThrowIfNull(keys);

        var vaultKey = keys.ExportVaultKey();

        try
        {
            return Wrap(vaultKey, newPassword, vaultId, parameters ?? KdfParameters.Default);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(vaultKey);
        }
    }

    private static VaultHeader Wrap(byte[] vaultKey, string password, Guid vaultId, KdfParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(password);
        parameters.Validate();

        var salt = RandomNumberGenerator.GetBytes(Argon2idKeyDerivation.SaltLength);
        var passwordKey = Argon2idKeyDerivation.DeriveKey(password, salt, parameters);

        try
        {
            var wrapped = EnvelopeCipher.Seal(passwordKey, WrapContext(vaultId), vaultKey);
            return new VaultHeader(parameters, salt, wrapped);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordKey);
        }
    }

    private static EnvelopeContext WrapContext(Guid vaultId) =>
        new(vaultId, Guid.Empty, EnvelopeKind.VaultKeyWrap);
}
