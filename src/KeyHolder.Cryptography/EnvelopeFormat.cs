namespace KeyHolder.Cryptography;

/// <summary>Constants of envelope format version 1 (docs/envelope-format.md).</summary>
public static class EnvelopeFormat
{
    /// <summary>The only supported envelope format version.</summary>
    public const byte FormatVersion = 1;

    /// <summary>The only supported algorithm id: AES-256-GCM.</summary>
    public const byte AlgorithmAesGcm = 1;

    /// <summary>The storage schema version that is part of the authenticated context.</summary>
    public const int SchemaVersion = 1;

    /// <summary>Key length in bytes for every key in the vault.</summary>
    public const int KeyLength = 32;

    internal const int NonceLength = 12;
    internal const int TagLength = 16;
    internal const int HeaderLength = 2 + NonceLength;
    internal const int MinimumLength = HeaderLength + TagLength;

    /// <summary>The largest envelope the parser accepts, in bytes.</summary>
    public const int MaximumLength = 1024 * 1024;
}
