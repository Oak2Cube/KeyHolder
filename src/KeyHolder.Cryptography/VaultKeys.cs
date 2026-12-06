using System.Security.Cryptography;
using System.Text;

namespace KeyHolder.Cryptography;

/// <summary>
/// The unlocked keys of one vault: the random vault key and the metadata key made from it with HKDF.
/// The secret key is derived for each secret action and zeroed right after, so callers never hold it.
/// Disposing zeroes the buffers (this reduces, but does not guarantee, how long keys stay in memory).
/// </summary>
public sealed class VaultKeys : IDisposable
{
    private static readonly byte[] MetadataInfo = Encoding.ASCII.GetBytes("metadata-v1");
    private static readonly byte[] SecretInfo = Encoding.ASCII.GetBytes("secrets-v1");

    private readonly byte[] _vaultKey;
    private readonly byte[] _metadataKey;
    private readonly Lock _gate = new();
    private int _secretOpenCount;
    private bool _disposed;

    internal VaultKeys(ReadOnlySpan<byte> vaultKey)
    {
        if (vaultKey.Length != EnvelopeFormat.KeyLength)
        {
            throw new ArgumentException("The vault key must be 32 bytes.", nameof(vaultKey));
        }

        _vaultKey = vaultKey.ToArray();
        _metadataKey = Derive(_vaultKey, MetadataInfo);
    }

    /// <summary>How many secret envelopes have been opened with these keys (a diagnostic counter used by tests).</summary>
    public int SecretOpenCount => Volatile.Read(ref _secretOpenCount);

    public byte[] SealMetadata(Guid vaultId, Guid entryId, ReadOnlySpan<byte> plaintext)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            return EnvelopeCipher.Seal(_metadataKey, new EnvelopeContext(vaultId, entryId, EnvelopeKind.Metadata), plaintext);
        }
    }

    public byte[] OpenMetadata(Guid vaultId, Guid entryId, ReadOnlySpan<byte> envelope)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            return EnvelopeCipher.Open(_metadataKey, new EnvelopeContext(vaultId, entryId, EnvelopeKind.Metadata), envelope);
        }
    }

    public byte[] SealTagColors(Guid vaultId, ReadOnlySpan<byte> plaintext)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            return EnvelopeCipher.Seal(_metadataKey, new EnvelopeContext(vaultId, Guid.Empty, EnvelopeKind.TagColors), plaintext);
        }
    }

    public byte[] OpenTagColors(Guid vaultId, ReadOnlySpan<byte> envelope)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            return EnvelopeCipher.Open(_metadataKey, new EnvelopeContext(vaultId, Guid.Empty, EnvelopeKind.TagColors), envelope);
        }
    }

    /// <summary>Seals a secret payload. The secret key exists only inside this call.</summary>
    public byte[] SealSecret(Guid vaultId, Guid entryId, ReadOnlySpan<byte> plaintext)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            var secretKey = Derive(_vaultKey, SecretInfo);
            try
            {
                return EnvelopeCipher.Seal(secretKey, new EnvelopeContext(vaultId, entryId, EnvelopeKind.Secret), plaintext);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(secretKey);
            }
        }
    }

    /// <summary>Opens one secret envelope. The secret key exists only inside this call.</summary>
    public byte[] OpenSecret(Guid vaultId, Guid entryId, ReadOnlySpan<byte> envelope)
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            var secretKey = Derive(_vaultKey, SecretInfo);
            try
            {
                _ = Interlocked.Increment(ref _secretOpenCount);
                return EnvelopeCipher.Open(secretKey, new EnvelopeContext(vaultId, entryId, EnvelopeKind.Secret), envelope);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(secretKey);
            }
        }
    }

    /// <summary>Returns a copy of the vault key for wrapping. Only the key wrapper in this assembly may use it.</summary>
    internal byte[] ExportVaultKey()
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            return (byte[])_vaultKey.Clone();
        }
    }

    internal byte[] DeriveMetadataKeyForTests() => (byte[])_metadataKey.Clone();

    internal byte[] DeriveSecretKeyForTests() => Derive(_vaultKey, SecretInfo);

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            CryptographicOperations.ZeroMemory(_vaultKey);
            CryptographicOperations.ZeroMemory(_metadataKey);
        }
    }

    private static byte[] Derive(byte[] vaultKey, byte[] info) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, vaultKey, EnvelopeFormat.KeyLength, salt: [], info: info);

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
