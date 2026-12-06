using KeyHolder.Cryptography;
using KeyHolder.Domain.Locking;
using KeyHolder.Domain.Security;
using KeyHolder.Infrastructure.Persistence;

namespace KeyHolder.IntegrationTests.Persistence;

/// <summary>
/// A throwaway encrypted vault file in a temp folder, deleted on dispose.
/// Tests use small Argon2id settings so they stay fast; production defaults are checked elsewhere.
/// </summary>
internal sealed class TempVault : IDisposable
{
    public const string Password = "test master password";

    public static readonly KdfParameters FastKdf = new(1024, 1, 1);

    private readonly string _directory;

    public TempVault()
    {
        _directory = Path.Combine(Path.GetTempPath(), "KeyHolderTests", Guid.NewGuid().ToString("N"));
        Paths = VaultPaths.ForDirectory(_directory);
    }

    public VaultPaths Paths { get; }

    /// <summary>The session of the most recently created repository.</summary>
    public VaultSession? LastSession { get; private set; }

    /// <summary>
    /// Creates a new factory for the same file, like an app restart.
    /// </summary>
    public SqliteConnectionFactory CreateFactory() => new(Paths);

    public VaultSession CreateSession(SqliteConnectionFactory? factory = null) =>
        new(factory ?? CreateFactory(), new SystemClock(), FastKdf);

    public static SqliteEntryRepository CreateRepository(SqliteConnectionFactory factory, VaultSession session) =>
        new(factory, session);

    /// <summary>
    /// Migrates the file, then creates the vault with <see cref="Password"/> (first call) or unlocks it
    /// (later calls, like an app restart) and returns a repository over the unlocked session.
    /// </summary>
    public SqliteEntryRepository CreateMigratedRepository()
    {
        var factory = CreateFactory();
        new SchemaMigrator(factory).Migrate();

        var session = CreateSession(factory);
        LastSession = session;

        if (session.IsCreated)
        {
            var result = session.UnlockAsync(Password).GetAwaiter().GetResult();
            Assert.Equal(VaultUnlockResult.Unlocked, result);
        }
        else
        {
            session.CreateAsync(Password).GetAwaiter().GetResult();
        }

        return CreateRepository(factory, session);
    }

    public string ReadVaultId()
    {
        using var connection = CreateFactory().Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id FROM vault";
        return (string)command.ExecuteScalar()!;
    }

    public void Dispose()
    {
        LastSession?.Dispose();

        if (Directory.Exists(_directory))
        {
            // SQLite pooling can keep the file open briefly; clear pools first.
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(_directory, recursive: true);
        }
    }
}
