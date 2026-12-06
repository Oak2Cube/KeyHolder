using System.IO;

namespace KeyHolder.Desktop.Tests;

/// <summary>Checks the markup order the user sees, without starting WPF.</summary>
public sealed class VaultViewLayoutTests
{
    private static string ReadVaultViewXaml()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "KeyHolder.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return File.ReadAllText(Path.Combine(directory.FullName, "src", "KeyHolder.Desktop", "Views", "VaultView.xaml"));
    }

    [Fact]
    public void ChangeMasterPasswordButtonIsTheFirstToolAboveNewEntry()
    {
        var xaml = ReadVaultViewXaml();

        var change = xaml.IndexOf("Command=\"{Binding ChangePasswordCommand}\"", StringComparison.Ordinal);
        var newEntry = xaml.IndexOf("Command=\"{Binding NewCommand}\"", StringComparison.Ordinal);

        Assert.True(change >= 0, "The Change master password button is missing.");
        Assert.True(newEntry >= 0, "The + New entry button is missing.");
        Assert.True(change < newEntry, "Change master password must be above + New entry.");
        Assert.Contains("Content=\"Change master password\"", xaml, StringComparison.Ordinal);

        // Nothing else sits between the two buttons (checked below).
        var between = xaml[change..newEntry];
        Assert.Equal(2, between.Split("<Button", StringSplitOptions.None).Length);
    }

    [Fact]
    public void TransmitSitsNextToCopyInThePasswordRowWithTheExactTooltip()
    {
        var xaml = ReadVaultViewXaml();

        var copy = xaml.IndexOf("Command=\"{Binding Secret.CopyPasswordCommand}\"", StringComparison.Ordinal);
        var transmit = xaml.IndexOf("Command=\"{Binding Secret.TransmitPasswordCommand}\"", StringComparison.Ordinal);
        var copyNotes = xaml.IndexOf("Command=\"{Binding Secret.CopyNotesCommand}\"", StringComparison.Ordinal);

        Assert.True(copy >= 0 && transmit > copy, "Transmit must come right after Copy.");
        Assert.Equal(2, xaml[copy..transmit].Split("<Button", StringSplitOptions.None).Length);
        Assert.True(transmit < copyNotes, "Transmit belongs to the password row, not the notes row.");
        Assert.Contains(
            "ToolTip=\"Click in the password input field first, then press this button.\"",
            xaml,
            StringComparison.Ordinal);
        Assert.Equal(1, xaml.Split("TransmitPasswordCommand", StringSplitOptions.None).Length - 1);
    }
}