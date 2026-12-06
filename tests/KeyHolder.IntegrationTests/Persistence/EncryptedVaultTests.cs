using System.Text;
using KeyHolder.Cryptography;
using KeyHolder.Domain.Entries;
using KeyHolder.Domain.Security;
using KeyHolder.Domain.Tags;
using KeyHolder.Infrastructure.FakeData;
using KeyHolder.Infrastructure.Persistence;
using KeyHolder.Domain.Locking;
using Microsoft.Data.Sqlite;

namespace KeyHolder.IntegrationTests.Persistence;

/// <summary>What the encrypted vault file contains, who can open it, and how the keys behave.</summary>
public sealed class EncryptedVaultTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly TempVault _vault = new();

    public void Dispose() => _vault.Dispose();

    private static VaultEntry Sentinel(string title = "SENTINEL-TITLE-ALPHA") =>
        VaultEntry.Create(
            new EntryMetadata(
                title,
                "SENTINEL-USER-BRAVO",
                "sentinel-charlie@example.test",
                "https://sentinel-delta.example.test",
                ["SENTINEL-DTAG-ECHO"],
                ["SENTINEL-STAG-FOXTROT"],
                5),
            new EntrySecret("SENTINEL-PASSWORD-GOLF", "SENTINEL-NOTES-HOTEL"),
            T0);

    [Fact]
    public async Task VaultFileContainsNoPlaintextFromEntriesTagsOrPassword()
    {
        var repository = _vault.CreateMigratedRepository();
        await repository.AddAsync(
            Sentinel(),
            [new TagColorAssignment(TagKind.Data, "SENTINEL-DTAG-ECHO", TagColor.Blue)]);

        var bytes = ReadAllVaultFileBytes();

        string[] sentinels =
        [
            "SENTINEL", "sentinel", "ALPHA", "BRAVO", "example.test", "ECHO", "FOXTROT", "GOLF", "HOTEL",
            TempVault.Password,
        ];

        foreach (var sentinel in sentinels)
        {
            Assert.False(Contains(bytes, Encoding.UTF8.GetBytes(sentinel)), $"Found plaintext '{sentinel}' in the vault file.");
            Assert.False(Contains(bytes, Encoding.Unicode.GetBytes(sentinel)), $"Found UTF-16 plaintext '{sentinel}' in the vault file.");
        }
    }

    [Fact]
    public async Task StoredEnvelopesStartWithTheFormatHeader()
    {
        var repository = _vault.CreateMigratedRepository();
        var entry = Sentinel();
        await repository.AddAsync(entry);

        var (metadata, secret) = ReadEnvelopes(entry.Id);

        Assert.Equal([EnvelopeFormat.FormatVersion, EnvelopeFormat.AlgorithmAesGcm], metadata[..2]);
        Assert.Equal([EnvelopeFormat.FormatVersion, EnvelopeFormat.AlgorithmAesGcm], secret[..2]);
    }

    [Fact]
    public async Task SwappedMetadataEnvelopesBetweenEntriesAreRejected()
    {
        var repository = _vault.CreateMigratedRepository();
        var first = Sentinel("First");
        var second = Sentinel("Second");
        await repository.AddAsync(first);
        await repository.AddAsync(second);

        var (firstMetadata, _) = ReadEnvelopes(first.Id);
        var (secondMetadata, _) = ReadEnvelopes(second.Id);
        WriteEnvelopes(first.Id, metadata: secondMetadata);
        WriteEnvelopes(second.Id, metadata: firstMetadata);

        await Assert.ThrowsAsync<EnvelopeAuthenticationException>(() => repository.GetSummaryAsync(first.Id));
    }

    [Fact]
    public async Task SwappedSecretEnvelopesBetweenEntriesAreRejected()
    {
        var repository = _vault.CreateMigratedRepository();
        var first = Sentinel("First");
        var second = Sentinel("Second");
        await repository.AddAsync(first);
        await repository.AddAsync(second);

        var (_, firstSecret) = ReadEnvelopes(first.Id);
        var (_, secondSecret) = ReadEnvelopes(second.Id);
        WriteEnvelopes(first.Id, secret: secondSecret);
        WriteEnvelopes(second.Id, secret: firstSecret);

        await Assert.ThrowsAsync<EnvelopeAuthenticationException>(() => repository.GetAsync(first.Id));
    }

    [Fact]
    public async Task SecretEnvelopeUsedAsMetadataIsRejected()
    {
        var repository = _vault.CreateMigratedRepository();
        var entry = Sentinel();
        await repository.AddAsync(entry);

        var (_, secret) = ReadEnvelopes(entry.Id);
        WriteEnvelopes(entry.Id, metadata: secret);

        await Assert.ThrowsAsync<EnvelopeAuthenticationException>(() => repository.GetSummaryAsync(entry.Id));
    }

    [Fact]
    public async Task FlippedBitInAnEnvelopeIsRejected()
    {
        var repository = _vault.CreateMigratedRepository();
        var entry = Sentinel();
        await repository.AddAsync(entry);

        var (_, secret) = ReadEnvelopes(entry.Id);
        secret[20] ^= 1;
        WriteEnvelopes(entry.Id, secret: secret);

        await Assert.ThrowsAsync<EnvelopeAuthenticationException>(() => repository.GetAsync(entry.Id));
        Assert.NotNull(await repository.GetSummaryAsync(entry.Id));
    }

    [Fact]
    public async Task ListingAndSearchingNeverOpenSecretEnvelopes()
    {
        var repository = _vault.CreateMigratedRepository();
        var session = _vault.LastSession!;
        var entry = Sentinel();
        await repository.AddAsync(entry);
        await repository.AddAsync(Sentinel("Another"));
        var before = session.RequireKeys().SecretOpenCount;

        var summaries = await repository.ListSummariesAsync();
        _ = await repository.GetSummaryAsync(entry.Id);
        await repository.UpdateAsync(entry.Id, new EntryMetadata("Renamed"), null, T0.AddDays(1));

        Assert.Equal(2, summaries.Count);
        Assert.Equal(before, session.RequireKeys().SecretOpenCount);
        Assert.True(summaries.All(s => s.HasPassword));
    }

    [Fact]
    public async Task OnlyReadingOneEntryOpensExactlyOneSecret()
    {
        var repository = _vault.CreateMigratedRepository();
        var session = _vault.LastSession!;
        var entry = Sentinel();
        await repository.AddAsync(entry);
        await repository.AddAsync(Sentinel("Another"));
        var before = session.RequireKeys().SecretOpenCount;

        var loaded = await repository.GetAsync(entry.Id);

        Assert.Equal("SENTINEL-PASSWORD-GOLF", loaded?.Secret.Password);
        Assert.Equal(before + 1, session.RequireKeys().SecretOpenCount);
    }

    [Fact]
    public async Task RepositoryCallsThrowWhileTheVaultIsLocked()
    {
        var repository = _vault.CreateMigratedRepository();
        var entry = Sentinel();
        await repository.AddAsync(entry);

        _vault.LastSession!.Lock();

        Assert.False(_vault.LastSession.IsUnlocked);
        await Assert.ThrowsAsync<VaultLockedException>(() => repository.ListSummariesAsync());
        await Assert.ThrowsAsync<VaultLockedException>(() => repository.GetAsync(entry.Id));
        await Assert.ThrowsAsync<VaultLockedException>(() => repository.AddAsync(Sentinel("Late")));
        await Assert.ThrowsAsync<VaultLockedException>(() => repository.DeleteAsync(entry.Id));
        await Assert.ThrowsAsync<VaultLockedException>(() => repository.ListTagColorsAsync());
    }

    [Fact]
    public async Task UnlockAgainAfterLockShowsTheSameEntries()
    {
        var repository = _vault.CreateMigratedRepository();
        var entry = Sentinel();
        await repository.AddAsync(entry);
        _vault.LastSession!.Lock();

        Assert.Equal(VaultUnlockResult.Unlocked, await _vault.LastSession.UnlockAsync(TempVault.Password));

        Assert.Equal("SENTINEL-PASSWORD-GOLF", (await repository.GetAsync(entry.Id))?.Secret.Password);
    }

    [Fact]
    public async Task WrongPasswordDoesNotUnlock()
    {
        _ = _vault.CreateMigratedRepository();
        var restarted = _vault.CreateSession();

        var result = await restarted.UnlockAsync("definitely the wrong one");

        Assert.Equal(VaultUnlockResult.WrongPassword, result);
        Assert.False(restarted.IsUnlocked);
    }

    [Fact]
    public async Task DamagedKdfParametersReportACorruptVault()
    {
        _ = _vault.CreateMigratedRepository();
        Execute("UPDATE vault SET kdf_parameters = 'argon2id;v=19;m=4294967295;t=1;p=1'");
        var restarted = _vault.CreateSession();

        Assert.Equal(VaultUnlockResult.Corrupt, await restarted.UnlockAsync(TempVault.Password));
        Assert.False(restarted.IsUnlocked);
    }

    [Fact]
    public async Task DamagedWrappedKeyDoesNotUnlock()
    {
        _ = _vault.CreateMigratedRepository();
        Execute("UPDATE vault SET wrapped_vault_key = zeroblob(60)");
        var restarted = _vault.CreateSession();

        var result = await restarted.UnlockAsync(TempVault.Password);

        Assert.NotEqual(VaultUnlockResult.Unlocked, result);
        Assert.False(restarted.IsUnlocked);
    }

    [Fact]
    public async Task VaultCanOnlyBeCreatedOnce()
    {
        _ = _vault.CreateMigratedRepository();
        var other = _vault.CreateSession();

        await Assert.ThrowsAsync<InvalidOperationException>(() => other.CreateAsync("another password!"));
    }

    [Fact]
    public async Task ShortPasswordIsRefusedAndNothingIsCreated()
    {
        new SchemaMigrator(_vault.CreateFactory()).Migrate();
        var session = _vault.CreateSession();

        await Assert.ThrowsAsync<ArgumentException>(() => session.CreateAsync("short"));

        Assert.False(session.IsCreated);
        Assert.False(session.IsUnlocked);
    }

    [Fact]
    public void LegacyPlainFilesAreDeletedAtStartup()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_vault.Paths.WorkingDatabasePath)!);
        var legacy = _vault.Paths.LegacyPlainDatabasePath;
        File.WriteAllText(legacy, "old fake data");
        File.WriteAllText(legacy + "-wal", "x");
        File.WriteAllText(legacy + "-shm", "x");

        var deleted = LegacyPlainVaultCleanup.Run(_vault.Paths);

        Assert.True(deleted);
        Assert.False(File.Exists(legacy));
        Assert.False(File.Exists(legacy + "-wal"));
        Assert.False(File.Exists(legacy + "-shm"));
    }

    [Fact]
    public void LegacyCleanupLeavesTheEncryptedVaultAloneAndIsHarmlessWithoutLegacyFiles()
    {
        _ = _vault.CreateMigratedRepository();

        var deleted = LegacyPlainVaultCleanup.Run(_vault.Paths);

        Assert.False(deleted);
        Assert.True(File.Exists(_vault.Paths.WorkingDatabasePath));
    }

    [Fact]
    public async Task DemoDataIsSeededOnceIntoTheNewVault()
    {
        var repository = _vault.CreateMigratedRepository();

        Assert.True(await new FakeDataSeeder(repository, new SystemClock()).SeedIfNeededAsync());
        Assert.False(await new FakeDataSeeder(repository, new SystemClock()).SeedIfNeededAsync());
        Assert.Equal(10, (await repository.ListSummariesAsync()).Count);
    }

    [Fact]
    public async Task ChangingThePasswordKeepsEveryEntryEnvelopeUntouched()
    {
        var repository = _vault.CreateMigratedRepository();
        var session = _vault.LastSession!;
        var entry = Sentinel();
        await repository.AddAsync(entry);
        var envelopesBefore = ReadEnvelopes(entry.Id);
        var headerBefore = ReadHeader();

        var result = await session.ChangePasswordAsync(TempVault.Password, "a different master password");

        Assert.Equal(ChangePasswordResult.Changed, result);
        var envelopesAfter = ReadEnvelopes(entry.Id);
        Assert.Equal(envelopesBefore.Metadata, envelopesAfter.Metadata);
        Assert.Equal(envelopesBefore.Secret, envelopesAfter.Secret);
        var headerAfter = ReadHeader();
        Assert.NotEqual(headerBefore.Salt, headerAfter.Salt);
        Assert.NotEqual(headerBefore.Wrapped, headerAfter.Wrapped);
        Assert.True(await ((IVaultStateStore)repository).GetLocalChangedSinceReplicaAsync());

        // After a restart only the new password opens the vault, and the entry reads back.
        var restarted = _vault.CreateSession();
        Assert.Equal(VaultUnlockResult.WrongPassword, await restarted.UnlockAsync(TempVault.Password));
        Assert.Equal(VaultUnlockResult.Unlocked, await restarted.UnlockAsync("a different master password"));
        var reopened = TempVault.CreateRepository(_vault.CreateFactory(), restarted);
        Assert.Equal("SENTINEL-PASSWORD-GOLF", (await reopened.GetAsync(entry.Id))?.Secret.Password);
    }

    [Fact]
    public async Task WrongCurrentPasswordChangesNothing()
    {
        _ = _vault.CreateMigratedRepository();
        var session = _vault.LastSession!;
        var headerBefore = ReadHeader();

        var result = await session.ChangePasswordAsync("not the current one", "a different master password");

        Assert.Equal(ChangePasswordResult.WrongCurrentPassword, result);
        Assert.Equal(headerBefore, ReadHeader());
    }

    [Fact]
    public async Task NewPasswordMustDifferAndBeLongEnough()
    {
        _ = _vault.CreateMigratedRepository();
        var session = _vault.LastSession!;

        await Assert.ThrowsAsync<ArgumentException>(() => session.ChangePasswordAsync(TempVault.Password, TempVault.Password));
        await Assert.ThrowsAsync<ArgumentException>(() => session.ChangePasswordAsync(TempVault.Password, "short"));
    }

    [Fact]
    public async Task ChangingThePasswordWhileLockedIsRefused()
    {
        _ = _vault.CreateMigratedRepository();
        var session = _vault.LastSession!;
        session.Lock();

        await Assert.ThrowsAsync<VaultLockedException>(
            () => session.ChangePasswordAsync(TempVault.Password, "a different master password"));
    }

    [Fact]
    public async Task FailedPasswordChangeRollsBackTheHeaderAndKeepsTheOldPassword()
    {
        var repository = _vault.CreateMigratedRepository();
        var session = _vault.LastSession!;
        await repository.AddAsync(Sentinel());
        var headerBefore = ReadHeader();

        Execute("""
            CREATE TRIGGER fail_dirty BEFORE UPDATE ON replica_state
            BEGIN
                SELECT RAISE(ABORT, 'injected failure');
            END;
            """);

        await Assert.ThrowsAsync<SqliteException>(
            () => session.ChangePasswordAsync(TempVault.Password, "a different master password"));

        Assert.Equal(headerBefore, ReadHeader());
        Execute("DROP TRIGGER fail_dirty");
        var restarted = _vault.CreateSession();
        Assert.Equal(VaultUnlockResult.Unlocked, await restarted.UnlockAsync(TempVault.Password));
    }

    [Fact]
    public async Task EachVaultGetsItsOwnKeysSoEnvelopesDoNotCrossVaults()
    {
        var first = _vault.CreateMigratedRepository();
        var entry = Sentinel();
        await first.AddAsync(entry);
        var (metadata, _) = ReadEnvelopes(entry.Id);

        using var other = new TempVault();
        var second = other.CreateMigratedRepository();
        await second.AddAsync(Sentinel("Other"));

        // Same password, different vault: the vault key is random, so the envelope never opens.
        var keys = other.LastSession!.RequireKeys();
        Assert.Throws<EnvelopeAuthenticationException>(
            () => keys.OpenMetadata(Guid.Parse(other.ReadVaultId()), entry.Id, metadata));
    }

    private byte[] ReadAllVaultFileBytes()
    {
        SqliteConnection.ClearAllPools();
        var all = new List<byte>();
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm", "-journal" })
        {
            var path = _vault.Paths.WorkingDatabasePath + suffix;
            if (!File.Exists(path))
            {
                continue;
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            all.AddRange(memory.ToArray());
        }

        return [.. all];
    }

    private static bool Contains(byte[] haystack, byte[] needle) => haystack.AsSpan().IndexOf(needle) >= 0;

    private (byte[] Metadata, byte[] Secret) ReadEnvelopes(Guid id)
    {
        using var connection = _vault.CreateFactory().Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT metadata_envelope, secret_envelope FROM entry WHERE id = $id";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        using var reader = command.ExecuteReader();
        Assert.True(reader.Read());
        return ((byte[])reader["metadata_envelope"], (byte[])reader["secret_envelope"]);
    }

    private void WriteEnvelopes(Guid id, byte[]? metadata = null, byte[]? secret = null)
    {
        using var connection = _vault.CreateFactory().Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE entry
            SET metadata_envelope = COALESCE($metadata, metadata_envelope),
                secret_envelope = COALESCE($secret, secret_envelope)
            WHERE id = $id
            """;
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        command.Parameters.AddWithValue("$metadata", (object?)metadata ?? DBNull.Value);
        command.Parameters.AddWithValue("$secret", (object?)secret ?? DBNull.Value);
        Assert.Equal(1, command.ExecuteNonQuery());
    }

    private HeaderSnapshot ReadHeader()
    {
        using var connection = _vault.CreateFactory().Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT kdf_parameters, salt, wrapped_vault_key FROM vault";
        using var reader = command.ExecuteReader();
        Assert.True(reader.Read());
        return new HeaderSnapshot(
            reader.GetString(0),
            Convert.ToHexString((byte[])reader["salt"]),
            Convert.ToHexString((byte[])reader["wrapped_vault_key"]));
    }

    private void Execute(string sql)
    {
        using var connection = _vault.CreateFactory().Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private sealed record HeaderSnapshot(string Kdf, string Salt, string Wrapped);
}
