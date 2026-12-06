using System.Globalization;

namespace KeyHolder.Cryptography;

/// <summary>
/// Argon2id cost settings stored in the vault header as text:
/// <c>argon2id;v=19;m=&lt;KiB&gt;;t=&lt;iterations&gt;;p=&lt;parallelism&gt;</c>.
/// Values read from a file are checked against fixed bounds before any key derivation runs.
/// </summary>
/// <param name="MemoryKiB">Memory in KiB.</param>
/// <param name="Iterations">Number of passes.</param>
/// <param name="Parallelism">Degree of parallelism.</param>
public sealed record KdfParameters(int MemoryKiB, int Iterations, int Parallelism)
{
    public const int MinimumMemoryKiB = 1024;
    public const int MaximumMemoryKiB = 1024 * 1024;
    public const int MinimumIterations = 1;
    public const int MaximumIterations = 16;
    public const int MinimumParallelism = 1;
    public const int MaximumParallelism = 16;

    /// <summary>The cost settings for new vaults: 64 MiB, 3 iterations, parallelism 2.</summary>
    public static KdfParameters Default { get; } = new(64 * 1024, 3, 2);

    /// <summary>Writes the header text form.</summary>
    public string ToHeaderText()
    {
        Validate();
        return string.Create(
            CultureInfo.InvariantCulture,
            $"argon2id;v=19;m={MemoryKiB};t={Iterations};p={Parallelism}");
    }

    /// <summary>Parses and validates the header text form.</summary>
    /// <exception cref="CryptoFormatException">The text is malformed or a value is out of bounds.</exception>
    public static KdfParameters Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new CryptoFormatException("The vault header has no key-derivation settings.");
        }

        var parts = text.Split(';');
        if (parts.Length != 5 || parts[0] != "argon2id" || parts[1] != "v=19")
        {
            throw new CryptoFormatException("The vault header key-derivation settings are not supported.");
        }

        var parameters = new KdfParameters(
            ReadValue(parts[2], "m="),
            ReadValue(parts[3], "t="),
            ReadValue(parts[4], "p="));

        parameters.Validate();
        return parameters;
    }

    /// <summary>Throws <see cref="CryptoFormatException"/> when a value is outside the allowed bounds.</summary>
    public void Validate()
    {
        if (MemoryKiB is < MinimumMemoryKiB or > MaximumMemoryKiB
            || Iterations is < MinimumIterations or > MaximumIterations
            || Parallelism is < MinimumParallelism or > MaximumParallelism)
        {
            throw new CryptoFormatException("The vault header key-derivation settings are outside the allowed range.");
        }
    }

    private static int ReadValue(string part, string prefix)
    {
        if (!part.StartsWith(prefix, StringComparison.Ordinal)
            || !int.TryParse(part.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
        {
            throw new CryptoFormatException("The vault header key-derivation settings are not supported.");
        }

        return value;
    }
}
