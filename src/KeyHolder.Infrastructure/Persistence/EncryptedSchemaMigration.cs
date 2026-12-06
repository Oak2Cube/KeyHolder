using Microsoft.Data.Sqlite;

namespace KeyHolder.Infrastructure.Persistence;

/// <summary>
/// Schema version 1 of the encrypted vault (ADR 0015, docs/architecture.md section 5).
/// Entry fields live only inside <c>metadata_envelope</c> and <c>secret_envelope</c>.
/// The vault row is created later, when the user chooses a master password.
/// </summary>
internal sealed class EncryptedSchemaMigration : IMigration
{
    public int Version => 1;

    public void Apply(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var create = connection.CreateCommand();
        create.Transaction = transaction;
        create.CommandText = """
            CREATE TABLE vault (
                id                TEXT PRIMARY KEY NOT NULL,
                crypto_version    INTEGER NOT NULL,
                kdf_parameters    TEXT NOT NULL,
                salt              BLOB NOT NULL,
                wrapped_vault_key BLOB NOT NULL,
                fake_data_seeded  INTEGER NOT NULL DEFAULT 0,
                created_at        TEXT NOT NULL,
                updated_at        TEXT NOT NULL
            );

            CREATE TABLE entry (
                id                TEXT PRIMARY KEY NOT NULL,
                vault_id          TEXT NOT NULL REFERENCES vault (id),
                metadata_envelope BLOB NOT NULL,
                secret_envelope   BLOB NOT NULL,
                metadata_revision INTEGER NOT NULL DEFAULT 1,
                secret_revision   INTEGER NOT NULL DEFAULT 1,
                created_at        TEXT NOT NULL,
                updated_at        TEXT NOT NULL
            );

            CREATE INDEX ix_entry_vault ON entry (vault_id);

            CREATE TABLE vault_blob (
                vault_id TEXT NOT NULL REFERENCES vault (id),
                kind     TEXT NOT NULL CHECK (kind IN ('tag-colors')),
                envelope BLOB NOT NULL,
                revision INTEGER NOT NULL DEFAULT 1,
                PRIMARY KEY (vault_id, kind)
            );

            CREATE TABLE replica_state (
                vault_id                    TEXT PRIMARY KEY NOT NULL REFERENCES vault (id),
                replica_path                TEXT,
                last_exported_at            TEXT,
                local_changed_since_replica INTEGER NOT NULL DEFAULT 0
            );
            """;
        create.ExecuteNonQuery();
    }
}
