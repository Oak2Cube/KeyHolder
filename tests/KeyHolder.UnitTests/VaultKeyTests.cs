using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;
using KeyHolder.Cryptography;

namespace KeyHolder.UnitTests;

public sealed class VaultKeyTests
{
    // Small and fast for tests. The real defaults are checked separately.
    private static readonly KdfParameters Fast = new(1024, 1, 1);
    private static readonly Guid VaultId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private const string Password = "correct horse battery staple";

    [Fact]
    public void Argon2idMatchesTheRfc9106TestVector()
    {
        // RFC 9106 section 5.3, with the secret and associated data.
        using var argon2 = new Argon2id(Enumerable.Repeat((byte)1, 32).ToArray())
        {
            Salt = Enumerable.Repeat((byte)2, 16).ToArray(),
            KnownSecret = Enumerable.Repeat((byte)3, 8).ToArray(),
            AssociatedData = Enumerable.Repeat((byte)4, 12).ToArray(),
            Iterations = 3,
            MemorySize = 32,
            DegreeOfParallelism = 4,
        };

        var tag = argon2.GetBytes(32);

        Assert.Equal(
            "0d640df58d78766c08c037a34a8b53c9d01ef0452d75b65eb52520e96b01e659",
            Convert.ToHexString(tag).ToLowerInvariant());
    }

    [Fact]
    public void DerivedKeyIsStableForTheSameInputsAndChangesWithEachInput()
    {
        var salt = new byte[16];
        var first = Argon2idKeyDerivation.DeriveKey(Password, salt, Fast);

        Assert.Equal(32, first.Length);
        Assert.Equal(first, Argon2idKeyDerivation.DeriveKey(Password, salt, Fast));
        Assert.NotEqual(first, Argon2idKeyDerivation.DeriveKey(Password + "x", salt, Fast));
        Assert.NotEqual(first, Argon2idKeyDerivation.DeriveKey(Password, Enumerable.Repeat((byte)1, 16).ToArray(), Fast));
        Assert.NotEqual(first, Argon2idKeyDerivation.DeriveKey(Password, salt, new KdfParameters(1024, 2, 1)));
    }

    [Fact]
    public void PasswordsThatDifferOnlyInUnicodeNormalizationGiveTheSameKey()
    {
        var salt = new byte[16];
        var composed = "caf\u00e9 password";
        var decomposed = "cafe\u0301 password";

        Assert.NotEqual(composed, decomposed);
        Assert.Equal(
            Argon2idKeyDerivation.DeriveKey(composed, salt, Fast),
            Argon2idKeyDerivation.DeriveKey(decomposed, salt, Fast));
    }

    [Fact]
    public void WrongSaltLengthIsAFormatError()
    {
        Assert.Throws<CryptoFormatException>(() => Argon2idKeyDerivation.DeriveKey(Password, new byte[8], Fast));
    }

    [Theory]
    [InlineData(1023, 1, 1)]
    [InlineData(1024 * 1024 + 1, 1, 1)]
    [InlineData(1024, 0, 1)]
    [InlineData(1024, 17, 1)]
    [InlineData(1024, 1, 0)]
    [InlineData(1024, 1, 17)]
    public void ParametersOutsideTheBoundsAreRejected(int memory, int iterations, int parallelism)
    {
        Assert.Throws<CryptoFormatException>(() => new KdfParameters(memory, iterations, parallelism).Validate());
    }

    [Fact]
    public void ParametersRoundTripThroughTheHeaderText()
    {
        var text = KdfParameters.Default.ToHeaderText();

        Assert.Equal("argon2id;v=19;m=65536;t=3;p=2", text);
        Assert.Equal(KdfParameters.Default, KdfParameters.Parse(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("argon2i;v=19;m=65536;t=3;p=2")]
    [InlineData("argon2id;v=16;m=65536;t=3;p=2")]
    [InlineData("argon2id;v=19;m=1;t=3;p=2")]
    [InlineData("argon2id;v=19;m=65536;t=3")]
    [InlineData("argon2id;v=19;m=abc;t=3;p=2")]
    public void MalformedHeaderTextIsRejected(string text)
    {
        Assert.Throws<CryptoFormatException>(() => KdfParameters.Parse(text));
    }

    [Fact]
    public void CreateThenUnlockGivesWorkingKeys()
    {
        var (header, created) = VaultKeyWrapper.CreateVault(Password, VaultId, Fast);
        using var scope = created;
        var envelope = created.SealSecret(VaultId, Guid.NewGuid(), "FAKE"u8);

        using var unlocked = VaultKeyWrapper.Unlock(Password, VaultId, header);

        Assert.Equal(Fast, header.Kdf);
        Assert.Equal(16, header.Salt.Length);
        Assert.NotNull(header.WrappedVaultKey);
        Assert.Equal(
            created.DeriveMetadataKeyForTests(),
            unlocked.DeriveMetadataKeyForTests());

        var entryId = Guid.NewGuid();
        var sealedByCreated = created.SealMetadata(VaultId, entryId, "title"u8);
        Assert.Equal("title"u8.ToArray(), unlocked.OpenMetadata(VaultId, entryId, sealedByCreated));
        Assert.NotEmpty(envelope);
    }

    [Fact]
    public void WrongPasswordIsRejected()
    {
        var (header, keys) = VaultKeyWrapper.CreateVault(Password, VaultId, Fast);
        keys.Dispose();

        Assert.Throws<EnvelopeAuthenticationException>(() => VaultKeyWrapper.Unlock("wrong password!", VaultId, header));
    }

    [Fact]
    public void HeaderMovedToAnotherVaultIsRejected()
    {
        var (header, keys) = VaultKeyWrapper.CreateVault(Password, VaultId, Fast);
        keys.Dispose();

        Assert.Throws<EnvelopeAuthenticationException>(() => VaultKeyWrapper.Unlock(Password, Guid.NewGuid(), header));
    }

    [Fact]
    public void DamagedWrappedKeyIsRejected()
    {
        var (header, keys) = VaultKeyWrapper.CreateVault(Password, VaultId, Fast);
        keys.Dispose();
        var damaged = (byte[])header.WrappedVaultKey.Clone();
        damaged[^1] ^= 1;

        Assert.Throws<EnvelopeAuthenticationException>(
            () => VaultKeyWrapper.Unlock(Password, VaultId, header with { WrappedVaultKey = damaged }));
    }

    [Fact]
    public void HeaderWithOutOfBoundsParametersIsRejectedBeforeAnyWork()
    {
        var (header, keys) = VaultKeyWrapper.CreateVault(Password, VaultId, Fast);
        keys.Dispose();
        var hostile = header with { Kdf = new KdfParameters(int.MaxValue, 1, 1) };

        Assert.Throws<CryptoFormatException>(() => VaultKeyWrapper.Unlock(Password, VaultId, hostile));
    }

    [Fact]
    public void RewrapKeepsTheVaultKeyButChangesPasswordAndSalt()
    {
        var (oldHeader, keys) = VaultKeyWrapper.CreateVault(Password, VaultId, Fast);
        using var scope = keys;
        var entryId = Guid.NewGuid();
        var secret = keys.SealSecret(VaultId, entryId, "FAKE-secret"u8);

        var newHeader = VaultKeyWrapper.Rewrap(keys, "a brand new password", VaultId, Fast);

        Assert.NotEqual(oldHeader.Salt, newHeader.Salt);
        Assert.NotEqual(oldHeader.WrappedVaultKey, newHeader.WrappedVaultKey);
        Assert.Throws<EnvelopeAuthenticationException>(() => VaultKeyWrapper.Unlock(Password, VaultId, newHeader));

        using var reopened = VaultKeyWrapper.Unlock("a brand new password", VaultId, newHeader);
        Assert.Equal("FAKE-secret"u8.ToArray(), reopened.OpenSecret(VaultId, entryId, secret));
    }

    [Fact]
    public void MetadataAndSecretKeysAreHkdfOutputsWithTheDocumentedInfoStrings()
    {
        var (_, keys) = VaultKeyWrapper.CreateVault(Password, VaultId, Fast);
        using var scope = keys;
        var vaultKey = keys.ExportVaultKey();

        var metadata = HKDF.DeriveKey(HashAlgorithmName.SHA256, vaultKey, 32, [], Encoding.ASCII.GetBytes("metadata-v1"));
        var secret = HKDF.DeriveKey(HashAlgorithmName.SHA256, vaultKey, 32, [], Encoding.ASCII.GetBytes("secrets-v1"));

        Assert.Equal(metadata, keys.DeriveMetadataKeyForTests());
        Assert.Equal(secret, keys.DeriveSecretKeyForTests());
        Assert.NotEqual(metadata, secret);
    }

    [Fact]
    public void MetadataEnvelopeCannotBeOpenedAsASecret()
    {
        var (_, keys) = VaultKeyWrapper.CreateVault(Password, VaultId, Fast);
        using var scope = keys;
        var entryId = Guid.NewGuid();
        var metadata = keys.SealMetadata(VaultId, entryId, "title"u8);

        Assert.Throws<EnvelopeAuthenticationException>(() => keys.OpenSecret(VaultId, entryId, metadata));
    }

    [Fact]
    public void SecretOpenCountOnlyCountsSecretOpens()
    {
        var (_, keys) = VaultKeyWrapper.CreateVault(Password, VaultId, Fast);
        using var scope = keys;
        var entryId = Guid.NewGuid();
        var metadata = keys.SealMetadata(VaultId, entryId, "title"u8);
        var secret = keys.SealSecret(VaultId, entryId, "x"u8);

        _ = keys.OpenMetadata(VaultId, entryId, metadata);
        Assert.Equal(0, keys.SecretOpenCount);

        _ = keys.OpenSecret(VaultId, entryId, secret);
        Assert.Equal(1, keys.SecretOpenCount);
    }

    [Fact]
    public void DisposedKeysRefuseToWork()
    {
        var (_, keys) = VaultKeyWrapper.CreateVault(Password, VaultId, Fast);
        keys.Dispose();

        Assert.Throws<ObjectDisposedException>(() => keys.SealMetadata(VaultId, Guid.NewGuid(), "x"u8));
        Assert.Throws<ObjectDisposedException>(() => keys.SealSecret(VaultId, Guid.NewGuid(), "x"u8));
    }
}
