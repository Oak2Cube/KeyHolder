using System.Security.Cryptography;
using KeyHolder.Cryptography;

namespace KeyHolder.UnitTests;

public sealed class EnvelopeCipherTests
{
    private static readonly byte[] Key = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
    private static readonly Guid VaultA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid VaultB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid Entry1 = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Entry2 = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static EnvelopeContext Context(EnvelopeKind kind = EnvelopeKind.Secret) => new(VaultA, Entry1, kind);

    [Fact]
    public void SealThenOpenReturnsTheSameBytes()
    {
        var plaintext = "FAKE password \u00e9\u4e2d"u8.ToArray();

        var envelope = EnvelopeCipher.Seal(Key, Context(), plaintext);

        Assert.Equal(plaintext, EnvelopeCipher.Open(Key, Context(), envelope));
    }

    [Fact]
    public void EmptyPlaintextRoundTrips()
    {
        var envelope = EnvelopeCipher.Seal(Key, Context(), []);

        Assert.Equal(EnvelopeFormat.MinimumLength, envelope.Length);
        Assert.Empty(EnvelopeCipher.Open(Key, Context(), envelope));
    }

    [Fact]
    public void EnvelopeHasTheDocumentedLayout()
    {
        var envelope = EnvelopeCipher.Seal(Key, Context(), new byte[10]);

        Assert.Equal(EnvelopeFormat.FormatVersion, envelope[0]);
        Assert.Equal(EnvelopeFormat.AlgorithmAesGcm, envelope[1]);
        Assert.Equal(2 + 12 + 10 + 16, envelope.Length);
    }

    [Fact]
    public void EveryEnvelopeUsesANewNonce()
    {
        var nonces = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < 200; i++)
        {
            var envelope = EnvelopeCipher.Seal(Key, Context(), [1, 2, 3]);
            Assert.True(nonces.Add(Convert.ToHexString(envelope.AsSpan(2, 12))));
        }
    }

    [Fact]
    public void PlaintextIsNotVisibleInTheEnvelope()
    {
        var plaintext = "SENTINEL-FAKE-PASSWORD-1234567890"u8.ToArray();

        var envelope = EnvelopeCipher.Seal(Key, Context(), plaintext);

        Assert.Equal(-1, envelope.AsSpan().IndexOf(plaintext));
    }

    [Fact]
    public void AnySingleFlippedBitIsRejected()
    {
        var envelope = EnvelopeCipher.Seal(Key, Context(), "FAKE"u8);

        for (var index = 0; index < envelope.Length; index++)
        {
            var damaged = (byte[])envelope.Clone();
            damaged[index] ^= 0x01;

            var exception = Record.Exception(() => EnvelopeCipher.Open(Key, Context(), damaged));

            Assert.True(
                exception is EnvelopeAuthenticationException or CryptoFormatException,
                $"Flipping a bit at byte {index} was not rejected.");
        }
    }

    [Fact]
    public void WrongKeyIsRejected()
    {
        var envelope = EnvelopeCipher.Seal(Key, Context(), "FAKE"u8);
        var other = (byte[])Key.Clone();
        other[0] ^= 0xFF;

        Assert.Throws<EnvelopeAuthenticationException>(() => EnvelopeCipher.Open(other, Context(), envelope));
    }

    [Fact]
    public void EnvelopeMovedToAnotherEntryIsRejected()
    {
        var envelope = EnvelopeCipher.Seal(Key, Context(), "FAKE"u8);

        Assert.Throws<EnvelopeAuthenticationException>(
            () => EnvelopeCipher.Open(Key, new EnvelopeContext(VaultA, Entry2, EnvelopeKind.Secret), envelope));
    }

    [Fact]
    public void EnvelopeMovedToAnotherVaultIsRejected()
    {
        var envelope = EnvelopeCipher.Seal(Key, Context(), "FAKE"u8);

        Assert.Throws<EnvelopeAuthenticationException>(
            () => EnvelopeCipher.Open(Key, new EnvelopeContext(VaultB, Entry1, EnvelopeKind.Secret), envelope));
    }

    [Fact]
    public void EnvelopeOpenedAsAnotherKindIsRejected()
    {
        var envelope = EnvelopeCipher.Seal(Key, Context(EnvelopeKind.Secret), "FAKE"u8);

        foreach (var kind in new[] { EnvelopeKind.Metadata, EnvelopeKind.TagColors, EnvelopeKind.VaultKeyWrap })
        {
            Assert.Throws<EnvelopeAuthenticationException>(() => EnvelopeCipher.Open(Key, Context(kind), envelope));
        }
    }

    [Fact]
    public void EnvelopeOpenedUnderAnotherSchemaVersionIsRejected()
    {
        var envelope = EnvelopeCipher.Seal(Key, Context(), "FAKE"u8);

        Assert.Throws<EnvelopeAuthenticationException>(
            () => EnvelopeCipher.Open(Key, new EnvelopeContext(VaultA, Entry1, EnvelopeKind.Secret, 2), envelope));
    }

    [Fact]
    public void TruncatedEnvelopeIsAFormatError()
    {
        var envelope = EnvelopeCipher.Seal(Key, Context(), "FAKE"u8);

        Assert.Throws<CryptoFormatException>(() => EnvelopeCipher.Open(Key, Context(), envelope.AsSpan(0, 29)));
        Assert.Throws<CryptoFormatException>(() => EnvelopeCipher.Open(Key, Context(), []));

        // Cutting inside the ciphertext keeps a plausible length but fails authentication.
        Assert.Throws<EnvelopeAuthenticationException>(
            () => EnvelopeCipher.Open(Key, Context(), envelope.AsSpan(0, envelope.Length - 1)));
    }

    [Fact]
    public void UnknownVersionOrAlgorithmIsAFormatError()
    {
        var envelope = EnvelopeCipher.Seal(Key, Context(), "FAKE"u8);

        var version = (byte[])envelope.Clone();
        version[0] = 2;
        Assert.Throws<CryptoFormatException>(() => EnvelopeCipher.Open(Key, Context(), version));

        var algorithm = (byte[])envelope.Clone();
        algorithm[1] = 9;
        Assert.Throws<CryptoFormatException>(() => EnvelopeCipher.Open(Key, Context(), algorithm));
    }

    [Fact]
    public void OversizedEnvelopeIsAFormatError()
    {
        var huge = new byte[EnvelopeFormat.MaximumLength + 1];
        huge[0] = EnvelopeFormat.FormatVersion;
        huge[1] = EnvelopeFormat.AlgorithmAesGcm;

        Assert.Throws<CryptoFormatException>(() => EnvelopeCipher.Open(Key, Context(), huge));
    }

    [Fact]
    public void KeyOfTheWrongLengthIsRejected()
    {
        Assert.Throws<ArgumentException>(() => EnvelopeCipher.Seal(new byte[16], Context(), "FAKE"u8));
    }

    [Fact]
    public void AssociatedDataHasTheDocumentedLayout()
    {
        var data = new EnvelopeContext(VaultA, Entry1, EnvelopeKind.Secret, 1).ToAssociatedData();

        Assert.Equal(9 + 1 + 16 + 16 + 1 + 4, data.Length);
        Assert.Equal("KeyHolder"u8.ToArray(), data[..9]);
        Assert.Equal(1, data[9]);
        Assert.Equal(Convert.FromHexString("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"), data[10..26]);
        Assert.Equal(Convert.FromHexString("11111111111111111111111111111111"), data[26..42]);
        Assert.Equal((byte)EnvelopeKind.Secret, data[42]);
        Assert.Equal(new byte[] { 0, 0, 0, 1 }, data[43..47]);
    }

    [Fact]
    public void Rfc5869HkdfTestCaseThreeMatchesThePlatformImplementation()
    {
        // RFC 5869 appendix A.3: SHA-256, zero-length salt and info.
        var ikm = Convert.FromHexString("0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b");
        var expected = Convert.FromHexString(
            "8da4e775a563c18f715f802a063c5a31b8a11f5c5ee1879ec3454e5f3c738d2d9d201395faa4b61a96c8");

        var okm = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 42, salt: [], info: []);

        Assert.Equal(expected, okm);
    }
}
