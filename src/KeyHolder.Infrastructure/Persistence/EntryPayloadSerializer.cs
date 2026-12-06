using System.Text.Json;
using System.Text.Json.Serialization;
using KeyHolder.Cryptography;
using KeyHolder.Domain.Entries;
using KeyHolder.Domain.Tags;

namespace KeyHolder.Infrastructure.Persistence;

/// <summary>A decrypted metadata payload: the entry metadata plus the secret presence flags.</summary>
internal sealed record DecodedMetadata(EntryMetadata Metadata, bool HasPassword, bool HasNotes);

/// <summary>
/// Converts the plain-text payloads (docs/envelope-format.md section 5) to and from versioned UTF-8 JSON.
/// Readers reject unknown payload versions and unknown fields. The caller seals the bytes and zeroes them afterwards.
/// </summary>
internal static class EntryPayloadSerializer
{
    private const int PayloadVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
    };

    public static byte[] SerializeMetadata(EntryMetadata metadata, bool hasPassword, bool hasNotes) =>
        JsonSerializer.SerializeToUtf8Bytes(
            new MetadataPayload
            {
                Version = PayloadVersion,
                Title = metadata.Title,
                Username = metadata.Username,
                Email = metadata.Email,
                Url = metadata.Url,
                DTags = [.. metadata.DTags],
                STags = [.. metadata.STags],
                Importance = metadata.Importance,
                Icon = EntryIcons.ToStorageText(metadata.Icon),
                IconColor = TagColors.ToStorageText(metadata.IconColor),
                HasPassword = hasPassword,
                HasNotes = hasNotes,
            },
            Options);

    public static DecodedMetadata DeserializeMetadata(ReadOnlySpan<byte> payload)
    {
        var data = Read<MetadataPayload>(payload);
        if (data.Title is null || data.DTags is null || data.STags is null)
        {
            throw new CryptoFormatException("The entry data is incomplete.");
        }

        var metadata = new EntryMetadata(
            data.Title,
            data.Username,
            data.Email,
            data.Url,
            data.DTags,
            data.STags,
            data.Importance,
            EntryIcons.Parse(data.Icon),
            TagColors.Parse(data.IconColor));

        return new DecodedMetadata(metadata, data.HasPassword, data.HasNotes);
    }

    public static byte[] SerializeSecret(EntrySecret secret) =>
        JsonSerializer.SerializeToUtf8Bytes(
            new SecretPayload { Version = PayloadVersion, Password = secret.Password, Notes = secret.Notes },
            Options);

    public static EntrySecret DeserializeSecret(ReadOnlySpan<byte> payload)
    {
        var data = Read<SecretPayload>(payload);
        return new EntrySecret(data.Password, data.Notes);
    }

    public static byte[] SerializeTagColors(IEnumerable<TagColorAssignment> colors) =>
        JsonSerializer.SerializeToUtf8Bytes(
            new TagColorsPayload
            {
                Version = PayloadVersion,
                Colors =
                [
                    .. colors.Select(c => new TagColorItem
                    {
                        Kind = TagColors.ToKindCode(c.Kind),
                        Name = c.Name,
                        Color = TagColors.ToStorageText(c.Color),
                    }),
                ],
            },
            Options);

    public static IReadOnlyList<TagColorAssignment> DeserializeTagColors(ReadOnlySpan<byte> payload)
    {
        var data = Read<TagColorsPayload>(payload);
        var result = new List<TagColorAssignment>();

        foreach (var item in data.Colors ?? [])
        {
            if (item.Name is null || TagColors.ParseKindCode(item.Kind) is not { } kind)
            {
                throw new CryptoFormatException("The tag color data is damaged.");
            }

            result.Add(new TagColorAssignment(kind, item.Name, TagColors.Parse(item.Color)));
        }

        return result;
    }

    private static T Read<T>(ReadOnlySpan<byte> payload)
        where T : PayloadBase
    {
        T? value;
        try
        {
            value = JsonSerializer.Deserialize<T>(payload, Options);
        }
        catch (JsonException ex)
        {
            throw new CryptoFormatException("The protected data has an unsupported payload.", ex);
        }

        if (value is null || value.Version != PayloadVersion)
        {
            throw new CryptoFormatException("The protected data has an unsupported payload version.");
        }

        return value;
    }

    private abstract class PayloadBase
    {
        [JsonPropertyName("v")]
        public int Version { get; set; }
    }

    private sealed class MetadataPayload : PayloadBase
    {
        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("username")]
        public string? Username { get; set; }

        [JsonPropertyName("email")]
        public string? Email { get; set; }

        [JsonPropertyName("url")]
        public string? Url { get; set; }

        [JsonPropertyName("dTags")]
        public List<string>? DTags { get; set; }

        [JsonPropertyName("sTags")]
        public List<string>? STags { get; set; }

        [JsonPropertyName("importance")]
        public int? Importance { get; set; }

        [JsonPropertyName("icon")]
        public string? Icon { get; set; }

        [JsonPropertyName("iconColor")]
        public string? IconColor { get; set; }

        [JsonPropertyName("hasPassword")]
        public bool HasPassword { get; set; }

        [JsonPropertyName("hasNotes")]
        public bool HasNotes { get; set; }
    }

    private sealed class SecretPayload : PayloadBase
    {
        [JsonPropertyName("password")]
        public string? Password { get; set; }

        [JsonPropertyName("notes")]
        public string? Notes { get; set; }
    }

    private sealed class TagColorsPayload : PayloadBase
    {
        [JsonPropertyName("colors")]
        public List<TagColorItem>? Colors { get; set; }
    }

    private sealed class TagColorItem
    {
        [JsonPropertyName("kind")]
        public string? Kind { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("color")]
        public string? Color { get; set; }
    }
}
