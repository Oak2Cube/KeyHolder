using System.Globalization;
using System.Windows;
using System.Windows.Media;
using KeyHolder.Domain.Entries;

namespace KeyHolder.Desktop.Icons;

/// <summary>
/// One choice in the icon picker: the enum value, a short display name, and the frozen geometry.
/// </summary>
public sealed record EntryIconOption(EntryIcon Icon, string Name, Geometry Geometry);

/// <summary>
/// Built-in vector icons drawn on a 24×24 grid. Users cannot upload their own icons.
/// </summary>
public static class IconCatalog
{
    private static readonly Dictionary<EntryIcon, Geometry> Geometries = Build();

    /// <summary>
    /// Icons in picker order. <see cref="EntryIcon.Default"/> is shown as "Key (default)";
    /// the duplicate <see cref="EntryIcon.Key"/> value is omitted from the list.
    /// </summary>
    public static IReadOnlyList<EntryIconOption> Options { get; } =
        [.. Enum.GetValues<EntryIcon>()
            .Where(icon => icon != EntryIcon.Key)
            .Select(icon => new EntryIconOption(icon, DisplayName(icon), Geometries[icon]))];

    /// <summary>
    /// The frozen geometry for an icon. Unknown values use the default key.
    /// </summary>
    public static Geometry GetGeometry(EntryIcon icon) =>
        Geometries.TryGetValue(icon, out var geometry) ? geometry : Geometries[EntryIcon.Default];

    /// <summary>
    /// The picker option for a stored icon. <see cref="EntryIcon.Key"/> maps to Default
    /// so the list never needs a second key tile.
    /// </summary>
    public static EntryIconOption OptionFor(EntryIcon icon)
    {
        var pick = icon == EntryIcon.Key ? EntryIcon.Default : icon;
        return Options.FirstOrDefault(option => option.Icon == pick) ?? Options[0];
    }

    /// <summary>
    /// Default icon for a new entry from its title: a latin letter uses that letter icon;
    /// otherwise the key (<see cref="EntryIcon.Default"/>).
    /// </summary>
    public static EntryIcon SuggestFromTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return EntryIcon.Default;
        }

        var first = title.Trim()[0];
        if (!char.IsAsciiLetter(first))
        {
            return EntryIcon.Default;
        }

        var upper = char.ToUpperInvariant(first);
        return EntryIcon.LetterA + (upper - 'A');
    }

    private static string DisplayName(EntryIcon icon) => icon switch
    {
        EntryIcon.Default => "Key (default)",
        EntryIcon.Exclamation => "Exclamation",
        EntryIcon.Dumbbell => "Dumbbell",
        _ when icon is >= EntryIcon.LetterA and <= EntryIcon.LetterZ =>
            ((char)('A' + (icon - EntryIcon.LetterA))).ToString(),
        _ => icon.ToString(),
    };

    private static Dictionary<EntryIcon, Geometry> Build()
    {
        // Simple filled silhouettes on a 24×24 canvas. Default and Key share the same path.
        var key = Freeze("M7,14 A4,4 0 1 1 7,6 A4,4 0 1 1 7,14 M11,10 L21,10 L21,13 L18,13 L18,16 L15,16 L15,13 L11,13 Z");
        var map = new Dictionary<EntryIcon, Geometry>
        {
            [EntryIcon.Default] = key,
            [EntryIcon.Key] = key,
            [EntryIcon.Mail] = Freeze("M2,6 L22,6 L22,18 L2,18 Z M2,6 L12,13 L22,6"),
            [EntryIcon.Globe] = Freeze("M12,2 A10,10 0 1 0 12,22 A10,10 0 1 0 12,2"),
            [EntryIcon.Bank] = Freeze("M2,10 L12,4 L22,10 L22,12 L2,12 Z M4,12 L4,18 L6,18 L6,12 Z M10,12 L10,18 L14,18 L14,12 Z M18,12 L18,18 L20,18 L20,12 Z M2,18 L22,18 L22,20 L2,20 Z"),
            // Card: body, stripe cut, and contact dots (EvenOdd punches holes).
            [EntryIcon.Card] = Freeze(
                "M2,6 L22,6 L22,18 L2,18 Z " +
                "M3,9.2 L21,9.2 L21,10.8 L3,10.8 Z " +
                "M5,13.2 A1.3,1.3 0 1 0 5,15.8 A1.3,1.3 0 1 0 5,13.2 " +
                "M9,13.2 A1.3,1.3 0 1 0 9,15.8 A1.3,1.3 0 1 0 9,13.2 " +
                "M13,13.2 A1.3,1.3 0 1 0 13,15.8 A1.3,1.3 0 1 0 13,13.2"),
            [EntryIcon.Shield] = Freeze("M12,2 L20,5 L20,11 C20,16 16,20 12,22 C8,20 4,16 4,11 L4,5 Z"),
            // Lock: body + shackle; keyhole is an EvenOdd hole (circle + stem).
            [EntryIcon.Lock] = Freeze(
                "M7,10 L7,7 A5,5 0 0 1 17,7 L17,10 M5,10 L19,10 L19,20 L5,20 Z " +
                "M12,12.8 A1.7,1.7 0 1 0 12,16.2 A1.7,1.7 0 1 0 12,12.8 " +
                "M11.25,15.5 L12.75,15.5 L12.75,18.2 L11.25,18.2 Z"),
            [EntryIcon.User] = Freeze("M12,12 A4,4 0 1 0 12,4 A4,4 0 1 0 12,12 M4,20 C4,16 8,14 12,14 C16,14 20,16 20,20 L4,20"),
            // Phone: earpiece, home indicator, and screen lines.
            [EntryIcon.Phone] = Freeze(
                "M7,2 L17,2 L17,22 L7,22 Z " +
                "M9,4 L15,4 L15,5.2 L9,5.2 Z " +
                "M8.5,7.2 L15.5,7.2 L15.5,8 L8.5,8 Z " +
                "M8.5,9.2 L15.5,9.2 L15.5,10 L8.5,10 Z " +
                "M8.5,11.2 L15.5,11.2 L15.5,12 L8.5,12 Z " +
                "M8.5,13.2 L15.5,13.2 L15.5,14 L8.5,14 Z " +
                "M8.5,15.2 L13.5,15.2 L13.5,16 L8.5,16 Z " +
                "M9,18.8 L15,18.8 L15,20.1 L9,20.1 Z"),
            [EntryIcon.Cloud] = Freeze("M6,18 C3,18 2,16 2,14 C2,12 4,10 6,10 C6,7 8,5 12,5 C15,5 17,7 18,9 C20,9 22,11 22,13 C22,16 20,18 17,18 Z"),
            // Server: status LED dots as holes on each rack.
            [EntryIcon.Server] = Freeze(
                "M3,4 L21,4 L21,9 L3,9 Z M3,11 L21,11 L21,16 L3,16 Z M3,18 L21,18 L21,22 L3,22 Z " +
                "M6,5.3 A1.3,1.3 0 1 0 6,7.9 A1.3,1.3 0 1 0 6,5.3 " +
                "M6,12.3 A1.3,1.3 0 1 0 6,14.9 A1.3,1.3 0 1 0 6,12.3 " +
                "M6,18.8 A1.3,1.3 0 1 0 6,21.4 A1.3,1.3 0 1 0 6,18.8"),
            [EntryIcon.Wifi] = Freeze("M12,18 A1.5,1.5 0 1 0 12,21 A1.5,1.5 0 1 0 12,18 M5,14 C7,12 17,12 19,14 M2,10 C6,6 18,6 22,10 M8,16 C10,14.5 14,14.5 16,16"),
            // Gamepad: D-pad cutouts plus action-button dots.
            [EntryIcon.Game] = Freeze(
                "M4,10 C4,8 6,7 8,7 L16,7 C18,7 20,8 20,10 L21,15 C21,17 19,18 17,18 L15,18 L13,16 L11,16 L9,18 L7,18 C5,18 3,17 3,15 Z " +
                "M7.3,10.8 L8.7,10.8 L8.7,14.2 L7.3,14.2 Z M5.8,11.8 L10.2,11.8 L10.2,13.2 L5.8,13.2 Z " +
                "M15,10.8 A1.4,1.4 0 1 0 15,13.6 A1.4,1.4 0 1 0 15,10.8 " +
                "M17.6,12.6 A1.4,1.4 0 1 0 17.6,15.4 A1.4,1.4 0 1 0 17.6,12.6"),
            [EntryIcon.Cart] = Freeze("M3,4 L5,4 L7,14 L19,14 L21,6 L6,6 M8,18 A1.5,1.5 0 1 0 8,21 A1.5,1.5 0 1 0 8,18 M17,18 A1.5,1.5 0 1 0 17,21 A1.5,1.5 0 1 0 17,18"),
            // Work: briefcase with handle, seam, and clasp line as a hole.
            [EntryIcon.Work] = Freeze(
                "M8,7 L8,5 L16,5 L16,7 M3,7 L21,7 L21,19 L3,19 Z " +
                "M4,10.5 L20,10.5 L20,11.5 L4,11.5 Z " +
                "M11.3,11 L12.7,11 L12.7,15 L11.3,15 Z"),
            [EntryIcon.Home] = Freeze("M3,11 L12,3 L21,11 L21,20 L14,20 L14,14 L10,14 L10,20 L3,20 Z"),
            [EntryIcon.Health] = Freeze("M12,21 C12,21 3,15 3,9 C3,6 5,4 8,4 C10,4 11.5,5 12,6.5 C12.5,5 14,4 16,4 C19,4 21,6 21,9 C21,15 12,21 12,21"),
            [EntryIcon.Travel] = Freeze("M10,2 L14,2 L14,10 L22,14 L22,16 L14,14 L14,20 L17,22 L17,23 L12,21.5 L7,23 L7,22 L10,20 L10,14 L2,16 L2,14 L10,10 Z"),
            [EntryIcon.Social] = Freeze("M8,10 A3,3 0 1 0 8,4 A3,3 0 1 0 8,10 M16,11 A2.5,2.5 0 1 0 16,6 A2.5,2.5 0 1 0 16,11 M2,18 C2,15 5,13 8,13 C11,13 14,15 14,18 M13,18 C13,16 14.5,14.5 16,14.5 C18,14.5 20,16 20,18 L13,18 L2,18"),
            [EntryIcon.Code] = Freeze("M8,6 L3,12 L8,18 M16,6 L21,12 L16,18 M13,4 L11,20"),
            // Doc: folded corner plus several text lines as holes.
            [EntryIcon.Doc] = Freeze(
                "M6,2 L14,2 L18,6 L18,22 L6,22 Z M14,2 L14,6 L18,6 " +
                "M8,8.2 L16,8.2 L16,9.1 L8,9.1 Z " +
                "M8,10.4 L16,10.4 L16,11.3 L8,11.3 Z " +
                "M8,12.6 L16,12.6 L16,13.5 L8,13.5 Z " +
                "M8,14.8 L16,14.8 L16,15.7 L8,15.7 Z " +
                "M8,17 L16,17 L16,17.9 L8,17.9 Z " +
                "M8,19.2 L13,19.2 L13,20.1 L8,20.1 Z"),
            [EntryIcon.Camera] = Freeze("M4,7 L8,7 L9,5 L15,5 L16,7 L20,7 L20,19 L4,19 Z M12,10 A3.5,3.5 0 1 0 12,17 A3.5,3.5 0 1 0 12,10"),
            // NonZero so the self-intersecting star stays solid under EvenOdd Path fill.
            [EntryIcon.Star] = Freeze("F1 M12,2 L14.5,9 L22,9 L16,14 L18.5,21 L12,17 L5.5,21 L8,14 L2,9 L9.5,9 Z"),
            [EntryIcon.Folder] = Freeze("M2,6 L9,6 L11,8 L22,8 L22,20 L2,20 Z"),
            [EntryIcon.Exclamation] = Freeze(
                "M10.8,2 L13.2,2 L12.6,14.2 L11.4,14.2 Z M12,16.8 A1.9,1.9 0 1 0 12,20.6 A1.9,1.9 0 1 0 12,16.8"),
            [EntryIcon.Dumbbell] = Freeze(
                "M2.5,7.5 L6.5,7.5 L6.5,16.5 L2.5,16.5 Z M17.5,7.5 L21.5,7.5 L21.5,16.5 L17.5,16.5 Z " +
                "M6.5,10.5 L17.5,10.5 L17.5,13.5 L6.5,13.5 Z"),
        };

        for (var letter = EntryIcon.LetterA; letter <= EntryIcon.LetterZ; letter++)
        {
            map[letter] = LetterGeometry((char)('A' + (letter - EntryIcon.LetterA)));
        }

        if (map.Count != Enum.GetValues<EntryIcon>().Length)
        {
            throw new InvalidOperationException("IconCatalog is missing a geometry for at least one EntryIcon.");
        }

        return map;
    }

    private static Geometry Freeze(string pathData)
    {
        // F0 = EvenOdd so inner dots/lines punch holes through filled silhouettes.
        var data = pathData.StartsWith('F') ? pathData : "F0 " + pathData;
        var geometry = Geometry.Parse(data);
        geometry.Freeze();
        return geometry;
    }

    private static Geometry LetterGeometry(char letter)
    {
        var text = new FormattedText(
            letter.ToString(),
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            18,
            Brushes.Black,
            pixelsPerDip: 1.0);

        var origin = new Point((24 - text.Width) / 2, (24 - text.Height) / 2);
        var geometry = text.BuildGeometry(origin);
        if (geometry.CanFreeze)
        {
            geometry.Freeze();
        }

        return geometry;
    }
}
