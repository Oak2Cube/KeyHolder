using System.Security.Cryptography;

namespace KeyHolder.Cryptography;

/// <summary>
/// Seals and opens AES-256-GCM envelopes (docs/envelope-format.md).
/// Callers choose the key and context only: the algorithm, nonce, and layout are fixed here,
/// and every <see cref="Seal"/> uses a new random nonce.
/// </summary>
public static class EnvelopeCipher
{
    /// <summary>Encrypts <paramref name="plaintext"/> into a new envelope.</summary>
    public static byte[] Seal(ReadOnlySpan<byte> key, EnvelopeContext context, ReadOnlySpan<byte> plaintext)
    {
        EnsureKey(key);

        if (plaintext.Length > EnvelopeFormat.MaximumLength - EnvelopeFormat.MinimumLength)
        {
            throw new ArgumentException("The data is too large for one envelope.", nameof(plaintext));
        }

        var envelope = new byte[EnvelopeFormat.MinimumLength + plaintext.Length];
        envelope[0] = EnvelopeFormat.FormatVersion;
        envelope[1] = EnvelopeFormat.AlgorithmAesGcm;

        var nonce = envelope.AsSpan(2, EnvelopeFormat.NonceLength);
        RandomNumberGenerator.Fill(nonce);

        var ciphertext = envelope.AsSpan(EnvelopeFormat.HeaderLength, plaintext.Length);
        var tag = envelope.AsSpan(EnvelopeFormat.HeaderLength + plaintext.Length, EnvelopeFormat.TagLength);

        using var aes = new AesGcm(key, EnvelopeFormat.TagLength);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, context.ToAssociatedData());

        return envelope;
    }

    /// <summary>
    /// Decrypts an envelope. Throws <see cref="CryptoFormatException"/> for a malformed envelope and
    /// <see cref="EnvelopeAuthenticationException"/> when authentication fails.
    /// </summary>
    public static byte[] Open(ReadOnlySpan<byte> key, EnvelopeContext context, ReadOnlySpan<byte> envelope)
    {
        EnsureKey(key);

        if (envelope.Length < EnvelopeFormat.MinimumLength || envelope.Length > EnvelopeFormat.MaximumLength)
        {
            throw new CryptoFormatException("The protected data has an invalid length.");
        }

        if (envelope[0] != EnvelopeFormat.FormatVersion)
        {
            throw new CryptoFormatException("The protected data has an unsupported format version.");
        }

        if (envelope[1] != EnvelopeFormat.AlgorithmAesGcm)
        {
            throw new CryptoFormatException("The protected data uses an unsupported algorithm.");
        }

        var nonce = envelope.Slice(2, EnvelopeFormat.NonceLength);
        var cipherLength = envelope.Length - EnvelopeFormat.MinimumLength;
        var ciphertext = envelope.Slice(EnvelopeFormat.HeaderLength, cipherLength);
        var tag = envelope.Slice(EnvelopeFormat.HeaderLength + cipherLength, EnvelopeFormat.TagLength);

        var plaintext = new byte[cipherLength];

        try
        {
            using var aes = new AesGcm(key, EnvelopeFormat.TagLength);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, context.ToAssociatedData());
            return plaintext;
        }
        catch (CryptographicException ex)
        {
            CryptographicOperations.ZeroMemory(plaintext);
            throw new EnvelopeAuthenticationException("The protected data could not be authenticated.", ex);
        }
    }

    private static void EnsureKey(ReadOnlySpan<byte> key)
    {
        if (key.Length != EnvelopeFormat.KeyLength)
        {
            throw new ArgumentException("The key must be 32 bytes.", nameof(key));
        }
    }
}
