namespace KeyHolder.Cryptography;

/// <summary>
/// Where an envelope belongs. It is not stored in the envelope; the reader rebuilds it
/// and AES-GCM rejects an envelope that was moved to another vault, entry, kind, or schema version.
/// </summary>
/// <param name="VaultId">The vault the envelope belongs to.</param>
/// <param name="EntryId">The entry the envelope belongs to, or <see cref="Guid.Empty"/> for vault-level envelopes.</param>
/// <param name="Kind">What the envelope protects.</param>
/// <param name="SchemaVersion">The storage schema version (1 in format version 1).</param>
public readonly record struct EnvelopeContext(Guid VaultId, Guid EntryId, EnvelopeKind Kind, int SchemaVersion = EnvelopeFormat.SchemaVersion)
{
    private static ReadOnlySpan<byte> Label => "KeyHolder"u8;

    /// <summary>Builds the associated data bytes defined in docs/envelope-format.md section 4.</summary>
    internal byte[] ToAssociatedData()
    {
        if (SchemaVersion < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(SchemaVersion), "The schema version cannot be negative.");
        }

        var data = new byte[Label.Length + 1 + 16 + 16 + 1 + 4];
        var span = data.AsSpan();

        Label.CopyTo(span);
        var offset = Label.Length;

        span[offset++] = EnvelopeFormat.FormatVersion;

        _ = VaultId.TryWriteBytes(span[offset..], bigEndian: true, out _);
        offset += 16;

        _ = EntryId.TryWriteBytes(span[offset..], bigEndian: true, out _);
        offset += 16;

        span[offset++] = (byte)Kind;

        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(span[offset..], (uint)SchemaVersion);

        return data;
    }
}
