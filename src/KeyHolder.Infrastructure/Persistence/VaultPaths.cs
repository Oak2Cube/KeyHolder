namespace KeyHolder.Infrastructure.Persistence;

/// <summary>
/// Where the working vault database lives.
/// </summary>
public sealed record VaultPaths(string WorkingDatabasePath)
{
    /// <summary>The encrypted vault file name (ADR 0015).</summary>
    public const string WorkingDatabaseFileName = "vault.sqlite";

    /// <summary>The unencrypted Milestone 1 file that is deleted at startup.</summary>
    public const string LegacyPlainDatabaseFileName = "working.sqlite";

    /// <summary>
    /// The old plaintext Milestone 1 database next to the encrypted vault.
    /// </summary>
    public string LegacyPlainDatabasePath =>
        Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(WorkingDatabasePath)) ?? string.Empty,
            LegacyPlainDatabaseFileName);

    /// <summary>
    /// <c>%LOCALAPPDATA%\KeyHolder\vault.sqlite</c>.
    /// </summary>
    public static VaultPaths Default() =>
        ForDirectory(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "KeyHolder"));

    public static VaultPaths ForDirectory(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        return new VaultPaths(Path.Combine(directory, WorkingDatabaseFileName));
    }
}
