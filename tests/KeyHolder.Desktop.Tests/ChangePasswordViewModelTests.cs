using KeyHolder.Desktop.ViewModels;

namespace KeyHolder.Desktop.Tests;

public sealed class ChangePasswordViewModelTests
{
    private const string NewPassword = "a brand new password";

    private static async Task<(Harness Harness, ChangePasswordViewModel Form)> OpenFormAsync()
    {
        var harness = await Harness.CreateAsync();
        harness.UnlockWithPassword();
        harness.Vault.ChangePasswordCommand.Execute(null);
        return (harness, harness.Vault.PasswordChange!);
    }

    [Fact]
    public async Task ButtonOpensTheFormAndHidesTheEntryViews()
    {
        var (harness, form) = await OpenFormAsync();

        Assert.NotNull(form);
        Assert.True(harness.Vault.IsChangingPassword);
        Assert.False(harness.Vault.IsViewing);
        Assert.False(harness.Vault.ShowEmptyHint);
        Assert.False(harness.Vault.NewCommand.CanExecute(null));
        Assert.False(harness.Vault.ChangePasswordCommand.CanExecute(null));
    }

    [Fact]
    public async Task ButtonIsUnavailableWhileAnEntryIsBeingEdited()
    {
        var harness = await Harness.CreateAsync();
        harness.UnlockWithPassword();
        harness.Vault.NewCommand.Execute(null);

        Assert.False(harness.Vault.ChangePasswordCommand.CanExecute(null));
    }

    [Fact]
    public async Task SuccessfulChangeClosesTheFormAndUsesTheNewPasswordFromNowOn()
    {
        var (harness, form) = await OpenFormAsync();
        form.CurrentPassword = Harness.Password;
        form.NewPassword = NewPassword;
        form.Confirmation = NewPassword;

        form.SaveCommand.Execute(null);

        Assert.Equal(NewPassword, harness.Session.Password);
        Assert.Null(harness.Vault.PasswordChange);
        Assert.Equal("Master password changed.", harness.Vault.StatusMessage);
        Assert.Equal(string.Empty, form.CurrentPassword);
        Assert.Equal(string.Empty, form.NewPassword);
        Assert.Equal(string.Empty, form.Confirmation);
        Assert.Equal(10, harness.Vault.Entries.Count);
    }

    [Fact]
    public async Task WrongCurrentPasswordKeepsTheFormOpenWithAMessage()
    {
        var (harness, form) = await OpenFormAsync();
        form.CurrentPassword = "not the current one";
        form.NewPassword = NewPassword;
        form.Confirmation = NewPassword;

        form.SaveCommand.Execute(null);

        Assert.Same(form, harness.Vault.PasswordChange);
        Assert.Equal(ChangePasswordViewModel.WrongCurrentPasswordMessage, form.ErrorMessage);
        Assert.Equal(Harness.Password, harness.Session.Password);
    }

    [Fact]
    public async Task MissingCurrentPasswordIsReported()
    {
        var (_, form) = await OpenFormAsync();
        form.NewPassword = NewPassword;
        form.Confirmation = NewPassword;

        form.SaveCommand.Execute(null);

        Assert.Contains(ChangePasswordViewModel.MissingCurrentPasswordMessage, form.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MismatchShortAndUnchangedPasswordsAreRefusedBeforeTheSessionIsCalled()
    {
        var (harness, form) = await OpenFormAsync();
        form.CurrentPassword = Harness.Password;

        form.NewPassword = NewPassword;
        form.Confirmation = NewPassword + "x";
        form.SaveCommand.Execute(null);
        Assert.Contains("do not match", form.ErrorMessage, StringComparison.Ordinal);

        form.NewPassword = "short";
        form.Confirmation = "short";
        form.SaveCommand.Execute(null);
        Assert.Contains("at least", form.ErrorMessage, StringComparison.Ordinal);

        form.NewPassword = Harness.Password;
        form.Confirmation = Harness.Password;
        form.SaveCommand.Execute(null);
        Assert.Contains("differ", form.ErrorMessage, StringComparison.Ordinal);

        Assert.Equal(Harness.Password, harness.Session.Password);
        Assert.Same(form, harness.Vault.PasswordChange);
    }

    [Fact]
    public async Task CancelClosesTheFormAndClearsTypedPasswords()
    {
        var (harness, form) = await OpenFormAsync();
        form.CurrentPassword = Harness.Password;
        form.NewPassword = NewPassword;

        form.CancelCommand.Execute(null);

        Assert.Null(harness.Vault.PasswordChange);
        Assert.Equal(string.Empty, form.CurrentPassword);
        Assert.Equal(string.Empty, form.NewPassword);
        Assert.Equal("Master password not changed.", harness.Vault.StatusMessage);
        Assert.Equal(Harness.Password, harness.Session.Password);
    }

    [Fact]
    public async Task LockingDiscardsAnOpenForm()
    {
        var (harness, form) = await OpenFormAsync();
        form.CurrentPassword = Harness.Password;
        form.NewPassword = NewPassword;

        harness.Shell.LockCommand.Execute(null);

        Assert.Null(harness.Vault.PasswordChange);
        Assert.Equal(string.Empty, form.CurrentPassword);
        Assert.Equal(string.Empty, form.NewPassword);
    }

    [Fact]
    public async Task UnexpectedFailureShowsAMessageAndKeepsTheFormOpen()
    {
        var (harness, form) = await OpenFormAsync();
        harness.Session.Lock();
        form.CurrentPassword = Harness.Password;
        form.NewPassword = NewPassword;
        form.Confirmation = NewPassword;

        form.SaveCommand.Execute(null);

        Assert.Same(form, harness.Vault.PasswordChange);
        Assert.StartsWith("Could not change the master password", form.ErrorMessage, StringComparison.Ordinal);
    }
}