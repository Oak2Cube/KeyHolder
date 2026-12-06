namespace KeyHolder.Cryptography;

/// <summary>
/// The non-secret key material stored in the vault row: KDF settings, salt, and the wrapped vault key.
/// </summary>
/// <param name="Kdf">The Argon2id cost settings.</param>
/// <param name="Salt">The 16-byte random salt.</param>
/// <param name="WrappedVaultKey">The vault key sealed as a <see cref="EnvelopeKind.VaultKeyWrap"/> envelope.</param>
#pragma warning disable CA1819 // Header bytes are plain stored values; callers do not mutate them.
public sealed record VaultHeader(KdfParameters Kdf, byte[] Salt, byte[] WrappedVaultKey);
#pragma warning restore CA1819
