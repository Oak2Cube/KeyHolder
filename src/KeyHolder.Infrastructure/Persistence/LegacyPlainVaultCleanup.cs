namespace KeyHolder.Infrastructure.Persistence;

/// <summary>
/// Deletes the unencrypted Milestone 1 database (<c>working.sqlite</c> and its side files) at startup.
/// It held fake demo data only, and a migration cannot encrypt it because no master password exists yet (ADR 0015).
/// </summary>
public static class LegacyPlainVaultCleanup
{
    private static readonly string[] Suffixes = ["", "-wal", "-shm", "-journal"];

    /// <summary>
    /// Deletes the legacy files that exist. Nothing is written to logs.
    /// </summary>
    /// <returns><see langword="true"/> when the legacy database existed and every legacy file was deleted.</returns>
    public static bool Run(VaultPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var legacyPath = paths.LegacyPlainDatabasePath;
        var existed = File.Exists(legacyPath);
        var allDeleted = true;

        foreach (var suffix in Suffixes)
        {
            var path = legacyPath + suffix;
            if (!File.Exists(path))
            {
                continue;
            }

            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A locked fake-data file must not stop the app from starting; the next start tries again.
                allDeleted = false;
            }
        }

        return existed && allDeleted;
    }
}
