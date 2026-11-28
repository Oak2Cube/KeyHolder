using System.Globalization;
using System.Windows.Media;
using KeyHolder.Desktop.Tags;
using KeyHolder.Domain.Entries;
using KeyHolder.Domain.Tags;

namespace KeyHolder.Desktop.ViewModels;

/// <summary>
/// Display wrapper for one entry in the list and the detail pane. It never holds secrets.
/// </summary>
public sealed class EntryListItemViewModel
{
    public EntryListItemViewModel(EntrySummary summary, TagCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(catalog);

        Summary = summary;
        DTagList = catalog.GetDisplays(TagKind.Data, summary.Metadata.DTags);
        STagList = catalog.GetDisplays(TagKind.Security, summary.Metadata.STags);
    }

    public EntrySummary Summary { get; }

    public Guid Id => Summary.Id;

    public string Title => Summary.Metadata.Title;

    /// <summary>
    /// Built-in icon for the list and details. Default is the key icon.
    /// </summary>
    public EntryIcon Icon => Summary.Metadata.Icon;

    /// <summary>
    /// Tint of <see cref="Icon"/> and the title text. Reuses the tag color palette.
    /// </summary>
    public TagColor IconColor => Summary.Metadata.IconColor;

    /// <summary>
    /// Brush for the title in the list and details (same as the icon tint).
    /// </summary>
    public Brush TitleBrush => TagColorPalette.GetBrush(IconColor);

    public string Username => Summary.Metadata.Username ?? string.Empty;

    public string Email => Summary.Metadata.Email ?? string.Empty;

    public string Url => Summary.Metadata.Url ?? string.Empty;

    /// <summary>
    /// The d-tags with their colors, shown in the list line and as chips in the detail pane.
    /// </summary>
    public IReadOnlyList<TagDisplay> DTagList { get; }

    /// <summary>
    /// The s-tags with their colors, shown as chips in the detail pane.
    /// </summary>
    public IReadOnlyList<TagDisplay> STagList { get; }

    public string ImportanceText =>
        Summary.Metadata.Importance?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;

    // The detail pane hides fields without a value (and tag groups without tags).
    public bool HasUsername => !string.IsNullOrWhiteSpace(Username);

    public bool HasEmail => !string.IsNullOrWhiteSpace(Email);

    public bool HasUrl => !string.IsNullOrWhiteSpace(Url);

    public bool HasDTags => Summary.Metadata.DTags.Count > 0;

    public bool HasSTags => Summary.Metadata.STags.Count > 0;

    public bool HasImportance => Summary.Metadata.Importance is not null;

    public bool HasPassword => Summary.HasPassword;

    public bool HasNotes => Summary.HasNotes;

    /// <summary>
    /// The Deep access level group is shown only when there is a password or notes.
    /// </summary>
    public bool HasSecretFields => HasPassword || HasNotes;

    public string UpdatedText => Summary.UpdatedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    public string CreatedText => Summary.CreatedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
}
