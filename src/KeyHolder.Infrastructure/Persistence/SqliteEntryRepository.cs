using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using KeyHolder.Cryptography;
using KeyHolder.Domain.Entries;
using KeyHolder.Domain.Security;
using KeyHolder.Domain.Tags;
using KeyHolder.Infrastructure.FakeData;
using Microsoft.Data.Sqlite;

namespace KeyHolder.Infrastructure.Persistence;

/// <summary>
/// SQLite storage for the encrypted vault. Every entry is two AES-GCM envelopes (docs/envelope-format.md).
/// All SQL is parameterized, and every successful change runs in one transaction that also sets
/// <c>replica_state.local_changed_since_replica</c>, so the dirty flag and the data never disagree.
/// Listing and reading summaries open only <c>metadata_envelope</c>; only <see cref="GetSecretAsync"/> and
/// <see cref="GetAsync"/> open <c>secret_envelope</c>, and only for the one requested entry.
/// Calls made while the vault is locked throw <see cref="VaultLockedException"/>.
/// </summary>
public sealed class SqliteEntryRepository : IEntryRepository, IVaultStateStore, IFakeDataStore, ITagColorStore
{
    private const string TagColorsKind = "tag-colors";

    private readonly SqliteConnectionFactory _connections;
    private readonly VaultSession _session;

    public SqliteEntryRepository(SqliteConnectionFactory connections, VaultSession session)
    {
        ArgumentNullException.ThrowIfNull(connections);
        ArgumentNullException.ThrowIfNull(session);

        _connections = connections;
        _session = session;
    }

    public Task<IReadOnlyList<EntrySummary>> ListSummariesAsync(CancellationToken cancellationToken = default) =>
        RunAsync(
            async (keys, vaultId) =>
            {
                await using var connection = await _connections.OpenAsync(cancellationToken);
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT id, metadata_envelope, created_at, updated_at FROM entry";

                var result = new List<EntrySummary>();
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    result.Add(ReadSummary(reader, keys, vaultId));
                }

                return (IReadOnlyList<EntrySummary>)result;
            });

    public Task<EntrySummary?> GetSummaryAsync(Guid id, CancellationToken cancellationToken = default) =>
        RunAsync(
            async (keys, vaultId) =>
            {
                await using var connection = await _connections.OpenAsync(cancellationToken);
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT id, metadata_envelope, created_at, updated_at FROM entry WHERE id = $id";
                command.Parameters.AddWithValue("$id", IdText(id));

                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                return await reader.ReadAsync(cancellationToken) ? ReadSummary(reader, keys, vaultId) : null;
            });

    public Task<EntrySecret?> GetSecretAsync(Guid id, CancellationToken cancellationToken = default) =>
        RunAsync(
            async (keys, vaultId) =>
            {
                await using var connection = await _connections.OpenAsync(cancellationToken);
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT secret_envelope FROM entry WHERE id = $id";
                command.Parameters.AddWithValue("$id", IdText(id));

                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                return await reader.ReadAsync(cancellationToken)
                    ? OpenSecret(keys, vaultId, id, reader.GetFieldValue<byte[]>(0))
                    : null;
            });

    public Task<VaultEntry?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        RunAsync(
            async (keys, vaultId) =>
            {
                await using var connection = await _connections.OpenAsync(cancellationToken);
                await using var command = connection.CreateCommand();
                command.CommandText = """
                    SELECT id, metadata_envelope, created_at, updated_at, secret_envelope
                    FROM entry WHERE id = $id
                    """;
                command.Parameters.AddWithValue("$id", IdText(id));

                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                if (!await reader.ReadAsync(cancellationToken))
                {
                    return null;
                }

                var summary = ReadSummary(reader, keys, vaultId);
                var secret = OpenSecret(keys, vaultId, id, reader.GetFieldValue<byte[]>(4));
                return new VaultEntry(summary.Id, summary.Metadata, secret, summary.CreatedAt, summary.UpdatedAt);
            });

    public Task<IReadOnlyList<TagColorAssignment>> ListTagColorsAsync(CancellationToken cancellationToken = default) =>
        RunAsync(
            async (keys, vaultId) =>
            {
                await using var connection = await _connections.OpenAsync(cancellationToken);
                var colors = await ReadTagColorsAsync(connection, null, keys, vaultId, cancellationToken);
                return (IReadOnlyList<TagColorAssignment>)[.. colors.Where(c => c.Color != TagColor.Default)];
            });

    public Task AddAsync(
        VaultEntry entry,
        IReadOnlyCollection<TagColorAssignment>? tagColors = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var metadata = EntryValidator.EnsureValid(entry.Metadata);
        var secret = EntryValidator.EnsureValid(entry.Secret);
        var colors = TagColorAssignments.Normalize(tagColors);

        return InTransactionAsync(
            async (connection, transaction, keys, vaultId) =>
            {
                await InsertEntryAsync(connection, transaction, keys, vaultId, entry, metadata, secret, cancellationToken);
                await SyncTagColorsAsync(connection, transaction, keys, vaultId, colors, cancellationToken);
                await MarkDirtyAsync(connection, transaction, cancellationToken);
                return true;
            },
            cancellationToken);
    }

    public Task<bool> UpdateAsync(
        Guid id,
        EntryMetadata metadata,
        EntrySecret? newSecret,
        DateTimeOffset now,
        IReadOnlyCollection<TagColorAssignment>? tagColors = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(metadata);

        var normalizedMetadata = EntryValidator.EnsureValid(metadata);
        var normalizedSecret = newSecret is null ? null : EntryValidator.EnsureValid(newSecret);
        var colors = TagColorAssignments.Normalize(tagColors);

        return InTransactionAsync(
            async (connection, transaction, keys, vaultId) =>
            {
                // The presence flags live in the metadata payload. A metadata-only edit keeps the stored flags
                // by reading the metadata envelope only; the secret envelope is neither opened nor re-sealed.
                var (hasPassword, hasNotes) = (false, false);
                var found = false;

                await using (var read = connection.CreateCommand())
                {
                    read.Transaction = transaction;
                    read.CommandText = "SELECT metadata_envelope FROM entry WHERE id = $id";
                    read.Parameters.AddWithValue("$id", IdText(id));

                    await using var reader = await read.ExecuteReaderAsync(cancellationToken);
                    if (await reader.ReadAsync(cancellationToken))
                    {
                        found = true;
                        var existing = OpenMetadata(keys, vaultId, id, reader.GetFieldValue<byte[]>(0));
                        (hasPassword, hasNotes) = (existing.HasPassword, existing.HasNotes);
                    }
                }

                if (!found)
                {
                    return false;
                }

                if (normalizedSecret is not null)
                {
                    hasPassword = !string.IsNullOrEmpty(normalizedSecret.Password);
                    hasNotes = !string.IsNullOrEmpty(normalizedSecret.Notes);
                }

                var metadataEnvelope = SealMetadata(keys, vaultId, id, normalizedMetadata, hasPassword, hasNotes);
                var secretEnvelope = normalizedSecret is null ? null : SealSecret(keys, vaultId, id, normalizedSecret);

                await using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = """
                    UPDATE entry SET
                        metadata_envelope = $metadata,
                        metadata_revision = metadata_revision + 1,
                        secret_envelope = CASE WHEN $replaceSecret = 1 THEN $secret ELSE secret_envelope END,
                        secret_revision = CASE WHEN $replaceSecret = 1 THEN secret_revision + 1 ELSE secret_revision END,
                        updated_at = $updated
                    WHERE id = $id
                    """;
                command.Parameters.AddWithValue("$metadata", metadataEnvelope);
                command.Parameters.AddWithValue("$replaceSecret", secretEnvelope is null ? 0 : 1);
                command.Parameters.AddWithValue("$secret", (object?)secretEnvelope ?? DBNull.Value);
                command.Parameters.AddWithValue("$updated", TimeText(now));
                command.Parameters.AddWithValue("$id", IdText(id));

                if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
                {
                    return false;
                }

                await SyncTagColorsAsync(connection, transaction, keys, vaultId, colors, cancellationToken);
                await MarkDirtyAsync(connection, transaction, cancellationToken);
                return true;
            },
            cancellationToken);
    }

    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        InTransactionAsync(
            async (connection, transaction, keys, vaultId) =>
            {
                await using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = "DELETE FROM entry WHERE id = $id";
                command.Parameters.AddWithValue("$id", IdText(id));

                if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
                {
                    return false;
                }

                await SyncTagColorsAsync(connection, transaction, keys, vaultId, [], cancellationToken);
                await MarkDirtyAsync(connection, transaction, cancellationToken);
                return true;
            },
            cancellationToken);

    public Task<bool> GetLocalChangedSinceReplicaAsync(CancellationToken cancellationToken = default) =>
        RunAsync(
            async (_, _) =>
            {
                await using var connection = await _connections.OpenAsync(cancellationToken);
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT local_changed_since_replica FROM replica_state LIMIT 1";

                var value = await command.ExecuteScalarAsync(cancellationToken);
                return value is not null && Convert.ToInt32(value, CultureInfo.InvariantCulture) != 0;
            });

    public Task<bool> SeedOnceAsync(
        IReadOnlyList<VaultEntry> entries,
        IReadOnlyCollection<TagColorAssignment>? tagColors = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var colors = TagColorAssignments.Normalize(tagColors);

        return InTransactionAsync(
            async (connection, transaction, keys, vaultId) =>
            {
                await using (var check = connection.CreateCommand())
                {
                    check.Transaction = transaction;
                    check.CommandText = "SELECT fake_data_seeded FROM vault WHERE id = $id";
                    check.Parameters.AddWithValue("$id", IdText(vaultId));

                    var seeded = await check.ExecuteScalarAsync(cancellationToken)
                        ?? throw new InvalidOperationException("The vault row is missing.");
                    if (Convert.ToInt32(seeded, CultureInfo.InvariantCulture) != 0)
                    {
                        return false;
                    }
                }

                foreach (var entry in entries)
                {
                    var metadata = EntryValidator.EnsureValid(entry.Metadata);
                    var secret = EntryValidator.EnsureValid(entry.Secret);
                    await InsertEntryAsync(connection, transaction, keys, vaultId, entry, metadata, secret, cancellationToken);
                }

                await SyncTagColorsAsync(connection, transaction, keys, vaultId, colors, cancellationToken);

                // Seeding is not a user change, so the dirty flag stays as it is.
                await using var mark = connection.CreateCommand();
                mark.Transaction = transaction;
                mark.CommandText = "UPDATE vault SET fake_data_seeded = 1 WHERE id = $id";
                mark.Parameters.AddWithValue("$id", IdText(vaultId));
                await mark.ExecuteNonQueryAsync(cancellationToken);

                return true;
            },
            cancellationToken);
    }

    private async Task<T> RunAsync<T>(Func<VaultKeys, Guid, Task<T>> work)
    {
        var (keys, vaultId) = _session.RequireKeysAndId();

        try
        {
            return await work(keys, vaultId);
        }
        catch (ObjectDisposedException ex)
        {
            // The keys were zeroed by a lock while this call was running.
            throw new VaultLockedException("The vault was locked.", ex);
        }
    }

    private Task<T> InTransactionAsync<T>(
        Func<SqliteConnection, SqliteTransaction, VaultKeys, Guid, Task<T>> work,
        CancellationToken cancellationToken) =>
        RunAsync(
            async (keys, vaultId) =>
            {
                await using var connection = await _connections.OpenAsync(cancellationToken);
                await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

                // Disposing an uncommitted transaction rolls it back, so any exception leaves no partial change.
                var result = await work(connection, transaction, keys, vaultId);
                await transaction.CommitAsync(cancellationToken);
                return result;
            });

    private static async Task InsertEntryAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        VaultKeys keys,
        Guid vaultId,
        VaultEntry entry,
        EntryMetadata metadata,
        EntrySecret secret,
        CancellationToken cancellationToken)
    {
        var metadataEnvelope = SealMetadata(
            keys,
            vaultId,
            entry.Id,
            metadata,
            !string.IsNullOrEmpty(secret.Password),
            !string.IsNullOrEmpty(secret.Notes));
        var secretEnvelope = SealSecret(keys, vaultId, entry.Id, secret);

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO entry (id, vault_id, metadata_envelope, secret_envelope, created_at, updated_at)
            VALUES ($id, $vaultId, $metadata, $secret, $created, $updated)
            """;
        command.Parameters.AddWithValue("$id", IdText(entry.Id));
        command.Parameters.AddWithValue("$vaultId", IdText(vaultId));
        command.Parameters.AddWithValue("$metadata", metadataEnvelope);
        command.Parameters.AddWithValue("$secret", secretEnvelope);
        command.Parameters.AddWithValue("$created", TimeText(entry.CreatedAt));
        command.Parameters.AddWithValue("$updated", TimeText(entry.UpdatedAt));

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Applies tag color changes to the encrypted tag-color blob and removes colors for tags no entry uses.
    /// Both steps work on decrypted metadata in memory; the blob is re-sealed only when its content changed.
    /// </summary>
    private static async Task SyncTagColorsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        VaultKeys keys,
        Guid vaultId,
        IReadOnlyList<TagColorAssignment> changes,
        CancellationToken cancellationToken)
    {
        var existing = await ReadTagColorsAsync(connection, transaction, keys, vaultId, cancellationToken);
        var map = existing.ToDictionary(c => (c.Kind, TagColors.KeyOf(c.Name)));

        foreach (var change in changes)
        {
            var key = (change.Kind, TagColors.KeyOf(change.Name));

            // Default means "no color", so the row is removed instead of storing a neutral color.
            if (change.Color == TagColor.Default)
            {
                _ = map.Remove(key);
            }
            else
            {
                map[key] = change;
            }
        }

        var used = await ReadUsedTagsAsync(connection, transaction, keys, vaultId, cancellationToken);
        foreach (var key in map.Keys.Where(k => !used.Contains(k)).ToList())
        {
            _ = map.Remove(key);
        }

        var updated = map
            .OrderBy(p => p.Key.Kind)
            .ThenBy(p => p.Key.Item2, StringComparer.Ordinal)
            .Select(p => p.Value)
            .ToList();

        var unchanged = updated.Count == existing.Count
            && updated.All(u => existing.Contains(u));
        if (unchanged)
        {
            return;
        }

        var plain = EntryPayloadSerializer.SerializeTagColors(updated);
        byte[] envelope;
        try
        {
            envelope = keys.SealTagColors(vaultId, plain);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO vault_blob (vault_id, kind, envelope, revision)
            VALUES ($vaultId, $kind, $envelope, 1)
            ON CONFLICT (vault_id, kind) DO UPDATE SET envelope = excluded.envelope, revision = revision + 1
            """;
        command.Parameters.AddWithValue("$vaultId", IdText(vaultId));
        command.Parameters.AddWithValue("$kind", TagColorsKind);
        command.Parameters.AddWithValue("$envelope", envelope);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<IReadOnlyList<TagColorAssignment>> ReadTagColorsAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        VaultKeys keys,
        Guid vaultId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT envelope FROM vault_blob WHERE vault_id = $vaultId AND kind = $kind";
        command.Parameters.AddWithValue("$vaultId", IdText(vaultId));
        command.Parameters.AddWithValue("$kind", TagColorsKind);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return [];
        }

        var plain = keys.OpenTagColors(vaultId, reader.GetFieldValue<byte[]>(0));
        try
        {
            return EntryPayloadSerializer.DeserializeTagColors(plain);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    private static async Task<HashSet<(TagKind Kind, string Key)>> ReadUsedTagsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        VaultKeys keys,
        Guid vaultId,
        CancellationToken cancellationToken)
    {
        var used = new HashSet<(TagKind Kind, string Key)>();

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT id, metadata_envelope FROM entry";

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var entryId = Guid.Parse(reader.GetString(0));
            var decoded = OpenMetadata(keys, vaultId, entryId, reader.GetFieldValue<byte[]>(1));

            foreach (var name in decoded.Metadata.DTags)
            {
                _ = used.Add((TagKind.Data, TagColors.KeyOf(name)));
            }

            foreach (var name in decoded.Metadata.STags)
            {
                _ = used.Add((TagKind.Security, TagColors.KeyOf(name)));
            }
        }

        return used;
    }

    private static async Task MarkDirtyAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE replica_state SET local_changed_since_replica = 1";
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static byte[] SealMetadata(
        VaultKeys keys,
        Guid vaultId,
        Guid entryId,
        EntryMetadata metadata,
        bool hasPassword,
        bool hasNotes)
    {
        var plain = EntryPayloadSerializer.SerializeMetadata(metadata, hasPassword, hasNotes);
        try
        {
            return keys.SealMetadata(vaultId, entryId, plain);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    private static byte[] SealSecret(VaultKeys keys, Guid vaultId, Guid entryId, EntrySecret secret)
    {
        var plain = EntryPayloadSerializer.SerializeSecret(secret);
        try
        {
            return keys.SealSecret(vaultId, entryId, plain);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    private static DecodedMetadata OpenMetadata(VaultKeys keys, Guid vaultId, Guid entryId, byte[] envelope)
    {
        var plain = keys.OpenMetadata(vaultId, entryId, envelope);
        try
        {
            return EntryPayloadSerializer.DeserializeMetadata(plain);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    private static EntrySecret OpenSecret(VaultKeys keys, Guid vaultId, Guid entryId, byte[] envelope)
    {
        var plain = keys.OpenSecret(vaultId, entryId, envelope);
        try
        {
            return EntryPayloadSerializer.DeserializeSecret(plain);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    private static EntrySummary ReadSummary(DbDataReader reader, VaultKeys keys, Guid vaultId)
    {
        var id = Guid.Parse(reader.GetString(0));
        var decoded = OpenMetadata(keys, vaultId, id, reader.GetFieldValue<byte[]>(1));

        return new EntrySummary(id, decoded.Metadata, ParseTime(reader.GetString(2)), ParseTime(reader.GetString(3)))
        {
            HasPassword = decoded.HasPassword,
            HasNotes = decoded.HasNotes,
        };
    }

    private static string IdText(Guid id) => id.ToString("D", CultureInfo.InvariantCulture);

    private static string TimeText(DateTimeOffset time) =>
        time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseTime(string text) =>
        DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
