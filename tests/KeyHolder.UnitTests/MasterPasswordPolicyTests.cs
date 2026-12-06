using KeyHolder.Domain.Security;

namespace KeyHolder.UnitTests;

public sealed class MasterPasswordPolicyTests
{
    [Fact]
    public void AcceptsALongEnoughMatchingPassword()
    {
        Assert.Empty(MasterPasswordPolicy.Validate("twelve chars!", "twelve chars!"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("elevenchars")]
    public void RejectsMissingOrShortPasswords(string? password)
    {
        var errors = MasterPasswordPolicy.Validate(password, password);

        Assert.Contains(errors, e => e.Field == MasterPasswordPolicy.PasswordField);
    }

    [Fact]
    public void RejectsAMismatchedConfirmation()
    {
        var errors = MasterPasswordPolicy.Validate("twelve chars!", "twelve chars?");

        Assert.Contains(errors, e => e.Field == MasterPasswordPolicy.ConfirmationField);
    }

    [Fact]
    public void RejectsAPasswordLongerThanTheMaximum()
    {
        var tooLong = new string('a', MasterPasswordPolicy.MaximumLength + 1);

        Assert.NotEmpty(MasterPasswordPolicy.Validate(tooLong, tooLong));
    }

    [Fact]
    public void RejectsKeepingTheCurrentPassword()
    {
        var errors = MasterPasswordPolicy.Validate("twelve chars!", "twelve chars!", "twelve chars!");

        Assert.Contains(errors, e => e.Field == MasterPasswordPolicy.PasswordField);
    }

    [Fact]
    public void ErrorMessagesNeverContainThePassword()
    {
        const string Password = "secret-1";

        var exception = Assert.Throws<ArgumentException>(() => MasterPasswordPolicy.EnsureValid(Password));

        Assert.DoesNotContain(Password, exception.Message, StringComparison.Ordinal);
    }
}
