using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace KeyHolder.Cryptography;

/// <summary>Turns the master password into the 32-byte password key with Argon2id.</summary>
public static class Argon2idKeyDerivation
{
    /// <summary>The salt length in bytes.</summary>
    public const int SaltLength = 16;

    /// <summary>
    /// Derives the password key. The password is normalized (Unicode NFC) and encoded as UTF-8.
    /// This is slow on purpose; call it off the UI thread.
    /// </summary>
    /// <exception cref="CryptoFormatException">The salt length or parameters are not valid.</exception>
    public static byte[] DeriveKey(string password, ReadOnlySpan<byte> salt, KdfParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(parameters);

        parameters.Validate();

        if (salt.Length != SaltLength)
        {
            throw new CryptoFormatException("The vault header salt has an invalid length.");
        }

        var passwordBytes = Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormC));

        try
        {
            using var argon2 = new Argon2id(passwordBytes)
            {
                Salt = salt.ToArray(),
                MemorySize = parameters.MemoryKiB,
                Iterations = parameters.Iterations,
                DegreeOfParallelism = parameters.Parallelism,
            };

            return argon2.GetBytes(EnvelopeFormat.KeyLength);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
        }
    }
}
