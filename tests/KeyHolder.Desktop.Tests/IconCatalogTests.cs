using KeyHolder.Desktop.Icons;
using KeyHolder.Domain.Entries;

namespace KeyHolder.Desktop.Tests;

public sealed class IconCatalogTests
{
    [Fact]
    public void EveryEntryIconHasAGeometry()
    {
        Assert.All(
            Enum.GetValues<EntryIcon>(),
            icon => Assert.NotNull(IconCatalog.GetGeometry(icon)));
    }

    [Fact]
    public void OptionsOmitTheDuplicateKeyIcon()
    {
        Assert.DoesNotContain(IconCatalog.Options, option => option.Icon == EntryIcon.Key);
        Assert.Contains(IconCatalog.Options, option => option.Icon == EntryIcon.Default);
        Assert.Equal("Key (default)", IconCatalog.Options.Single(option => option.Icon == EntryIcon.Default).Name);
        Assert.Equal(Enum.GetValues<EntryIcon>().Length - 1, IconCatalog.Options.Count);
    }

    [Fact]
    public void OptionForMapsKeyToTheDefaultPickerTile()
    {
        Assert.Equal(EntryIcon.Default, IconCatalog.OptionFor(EntryIcon.Key).Icon);
        Assert.Equal(EntryIcon.Mail, IconCatalog.OptionFor(EntryIcon.Mail).Icon);
    }

    [Fact]
    public void LetterIconsUseSingleLetterDisplayNames()
    {
        Assert.Equal("A", IconCatalog.OptionFor(EntryIcon.LetterA).Name);
        Assert.Equal("Z", IconCatalog.OptionFor(EntryIcon.LetterZ).Name);
        Assert.Equal(26, IconCatalog.Options.Count(option => option.Icon is >= EntryIcon.LetterA and <= EntryIcon.LetterZ));
    }

    [Theory]
    [InlineData("Bank", EntryIcon.LetterB)]
    [InlineData(" amazon", EntryIcon.LetterA)]
    [InlineData("123", EntryIcon.Default)]
    [InlineData("", EntryIcon.Default)]
    [InlineData(null, EntryIcon.Default)]
    public void SuggestFromTitleMapsLatinLettersToLetterIcons(string? title, EntryIcon expected)
    {
        Assert.Equal(expected, IconCatalog.SuggestFromTitle(title));
    }
}
