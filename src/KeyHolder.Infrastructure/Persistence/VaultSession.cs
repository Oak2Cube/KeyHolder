using System.Globalization;
using KeyHolder.Cryptography;
using KeyHolder.Domain.Locking;
using KeyHolder.Domain.Security;
using Microsoft.Data.Sqlite;

namespace KeyHolder.Infrastructure.Persistence;

/// <summary>
/// The master-password session. It creates the vault header, unlocks the vault key, changes the
/// master password, and owns the unlocked <see cref="VaultKeys"/> until <see cref="Lock"/>.
/// Argon2id runs on a thread-pool thread so the UI stays responsive.
/// </summary>
public sealed class VaultSession : IVaultSession, IDisposable
{
    private readonly SqliteConnectionFactory _connections;
    private readonly IClock _clock;
    private readonly KdfParameters _kdf;
    private readonly Lock _gate = new();

    private VaultKeys? _keys;
    private Guid _vaultId;

    public VaultSession(SqliteConnectionFactory connections, IClock clock)
        : this(connections, clock, KdfParameters.Default)
    {
    }

    internal VaultSession(SqliteConnectionFactory connections, IClock clock, KdfParameters kdf)
    {
        ArgumentNullException.ThrowIfNull(connections);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(kdf);

        kdf.Validate();

        _connections = connections;
        _clock = clock;
        _kdf = kdf;
    }

    public bool IsCreated
    {
        get
        {
            using var connection = _connections.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1 FROM vault LIMIT 1";
            return command.ExecuteScalar() is not null;
        }
    }

    public bool IsUnlocked
    {
        get
        {
            lock (_gate)
            {
                return _keys is not null;
            }
        }
    }

    public async Task CreateAsync(string password, CancellationToken cancellationToken = default)
    {
        MasterPasswordPolicy.EnsureValid(password);

        if (IsCreated)
        {
            throw new InvalidOperationException("The vault already exists.");
        }

        var vaultId = Guid.NewGuid();
        var (header, keys) = await Task.Run(
            () => VaultKeyWrapper.CreateVault(password, vaultId, _kdf),
            cancellationToken);

        try
        {
            await using var connection = await _connections.OpenAsync(cancellationToken);
            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

            await using (var insert = connection.CreateCommand())
            {
                insert.Transaction = transaction;
                insert.CommandText = """
                    INSERT INTO vault (id, crypto_version, kdf_parameters, salt, wrapped_vault_key, created_at, updated_at)
                    VALUES ($id, $version, $kdf, $salt, $wrapped, $now, $now)
                    """;
                insert.Parameters.AddWithValue("$id", IdText(vaultId));
                insert.Parameters.AddWithValue("$version", EnvelopeFormat.FormatVersion);
                insert.Parameters.AddWithValue("$kdf", header.Kdf.ToHeaderText());
                insert.Parameters.AddWithValue("$salt", header.Salt);
                insert.Parameters.AddWithValue("$wrapped", header.WrappedVaultKey);
                insert.Parameters.AddWithValue("$now", TimeText(_clock.UtcNow));
                await insert.ExecuteNonQueryAsync(cancellationToken);
            }

            await using (var state = connection.CreateCommand())
            {
                state.Transaction = transaction;
                state.CommandText = "INSERT INTO replica_state (vault_id) VALUES ($id)";
                state.Parameters.AddWithValue("$id", IdText(vaultId));
                await state.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            keys.Dispose();
            throw;
        }

        SetKeys(keys, vaultId);
    }

    public async Task<VaultUnlockResult> UnlockAsync(string password, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(password);

        VaultHeader header;
        StoredHeader stored;
        try
        {
            stored = await ReadHeaderAsync(cancellationToken)
                ?? throw new InvalidOperationException("The vault has not been created.");
            header = new VaultHeader(KdfParameters.Parse(stored.KdfText), stored.Salt, stored.WrappedVaultKey);
        }
        catch (CryptoFormatException)
        {
            return VaultUnlockResult.Corrupt;
        }

        try
        {
            var keys = await Task.Run(
                () => VaultKeyWrapper.Unlock(password, stored.VaultId, header),
                cancellationToken);
            SetKeys(keys, stored.VaultId);
            return VaultUnlockResult.Unlocked;
        }
        catch (EnvelopeAuthenticationException)
        {
            return VaultUnlockResult.WrongPassword;
        }
        catch (CryptoFormatException)
        {
            return VaultUnlockResult.Corrupt;
        }
    }

    public async Task<ChangePasswordResult> ChangePasswordAsync(
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(currentPassword);
        MasterPasswordPolicy.EnsureValid(newPassword, currentPassword);

        var (keys, vaultId) = RequireKeysAndId();

        // Re-check the current password against the stored header before anything changes.
        try
        {
            var stored = await ReadHeaderAsync(cancellationToken)
                ?? throw new InvalidOperationException("The vault has not been created.");
            var header = new VaultHeader(KdfParameters.Parse(stored.KdfText), stored.Salt, stored.WrappedVaultKey);
            using var check = await Task.Run(
                () => VaultKeyWrapper.Unlock(currentPassword, vaultId, header),
                cancellationToken);
        }
        catch (EnvelopeAuthenticationException)
        {
            return ChangePasswordResult.WrongCurrentPassword;
        }
        catch (CryptoFormatException)
        {
            return ChangePasswordResult.Corrupt;
        }

        var newHeader = await Task.Run(
            () => VaultKeyWrapper.Rewrap(keys, newPassword, vaultId, _kdf),
            cancellationToken);

        await using var connection = await _connections.OpenAsync(cancellationToken);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);

        await using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction;
            update.CommandText = """
                UPDATE vault SET kdf_parameters = $kdf, salt = $salt, wrapped_vault_key = $wrapped, updated_at = $now
                WHERE id = $id
                """;
            update.Parameters.AddWithValue("$kdf", newHeader.Kdf.ToHeaderText());
            update.Parameters.AddWithValue("$salt", newHeader.Salt);
            update.Parameters.AddWithValue("$wrapped", newHeader.WrappedVaultKey);
            update.Parameters.AddWithValue("$now", TimeText(_clock.UtcNow));
            update.Parameters.AddWithValue("$id", IdText(vaultId));

            if (await update.ExecuteNonQueryAsync(cancellationToken) != 1)
            {
                throw new InvalidOperationException("The vault row is missing.");
            }
        }

        // The vault header changed, so the vault is now different from the last replica export.
        await using (var dirty = connection.CreateCommand())
        {
            dirty.Transaction = transaction;
            dirty.CommandText = "UPDATE replica_state SET local_changed_since_replica = 1";
            await dirty.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return ChangePasswordResult.Changed;
    }

    public void Lock()
    {
        VaultKeys? keys;
        lock (_gate)
        {
            keys = _keys;
            _keys = null;
            _vaultId = Guid.Empty;
        }

        keys?.Dispose();
    }

    public void Dispose() => Lock();

    /// <summary>The unlocked keys, or <see cref="VaultLockedException"/> when locked.</summary>
    internal VaultKeys RequireKeys() => RequireKeysAndId().Keys;

    internal Guid RequireVaultId() => RequireKeysAndId().VaultId;

    internal (VaultKeys Keys, Guid VaultId) RequireKeysAndId()
    {
        lock (_gate)
        {
            return _keys is { } keys ? (keys, _vaultId) : throw new VaultLockedException();
        }
    }

    private void SetKeys(VaultKeys keys, Guid vaultId)
    {
        VaultKeys? previous;
        lock (_gate)
        {
            previous = _keys;
            _keys = keys;
            _vaultId = vaultId;
        }

        previous?.Dispose();
    }

    private async Task<StoredHeader?> ReadHeaderAsync(CancellationToken cancellationToken)
    {
        await using var connection = await _connections.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, kdf_parameters, salt, wrapped_vault_key FROM vault LIMIT 1";

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        if (!Guid.TryParse(reader.GetString(0), out var vaultId))
        {
            throw new CryptoFormatException("The vault id is damaged.");
        }

        return new StoredHeader(vaultId, reader.GetString(1), (byte[])reader["salt"], (byte[])reader["wrapped_vault_key"]);
    }

    private static string IdText(Guid id) => id.ToString("D", CultureInfo.InvariantCulture);

    private static string TimeText(DateTimeOffset time) =>
        time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

#pragma warning disable CA1819 // Stored header bytes are plain values.
    private sealed record StoredHeader(Guid VaultId, string KdfText, byte[] Salt, byte[] WrappedVaultKey);
#pragma warning restore CA1819
}
