namespace KeyHolder.Cryptography;

/// <summary>
/// What an envelope protects. The numeric value is part of the authenticated context
/// (see docs/envelope-format.md) and must never change in format version 1.
/// </summary>
public enum EnvelopeKind : byte
{
    Metadata = 1,
    Secret = 2,
    TagColors = 3,
    VaultKeyWrap = 4,
}
