using Ticketing.Domain.Common;
using Ticketing.Domain.Users;
using static Ticketing.Domain.Tests.TestData;

namespace Ticketing.Domain.Tests.Users;

public sealed class UserTests
{
    [Theory]
    [InlineData("ann@example.com", "ann@example.com")]
    [InlineData("  Ann.Lee@Example.COM ", "ann.lee@example.com")]
    [InlineData("a+tickets@mail.example.org", "a+tickets@mail.example.org")]
    public void Email_is_trimmed_and_lower_cased(string input, string expected) =>
        Email.Create(input).ShouldBeSuccess().Value.ShouldBe(expected);

    [Fact]
    public void Emails_differing_only_in_case_are_equal() =>
        Email.Create("ANN@example.com").ShouldBe(Email.Create("ann@EXAMPLE.com"));

    [Theory]
    [InlineData("")]
    [InlineData("ann")]
    [InlineData("@example.com")]
    [InlineData("ann@")]
    [InlineData("ann@@example.com")]
    [InlineData("ann@b@example.com")]
    [InlineData("ann lee@example.com")]
    [InlineData("ann@localhost")]
    [InlineData("ann@.example.com")]
    [InlineData("ann@example.com.")]
    public void Malformed_email_is_rejected(string input) =>
        Email.Create(input).ShouldBeFailure(ErrorCodes.ValidationFailed);

    [Fact]
    public void Email_longer_than_254_characters_is_rejected() =>
        Email.Create($"{new string('a', 243)}@example.com").ShouldBeFailure(ErrorCodes.ValidationFailed);

    [Fact]
    public void Email_prints_as_its_address() =>
        Email.Create("ann@example.com").ShouldBeSuccess().ToString().ShouldBe("ann@example.com");

    [Theory]
    [InlineData("123456789", false)]
    [InlineData("1234567890", true)]
    public void Password_needs_at_least_ten_characters(string password, bool accepted) =>
        User.CheckPassword(password).IsSuccess.ShouldBe(accepted);

    [Fact]
    public void Registered_user_keeps_the_hash_role_and_time()
    {
        var email = Email.Create("ann@example.com").ShouldBeSuccess();

        var user = User.Register(email, "hashed", UserRole.Customer, Now);

        (user.Email, user.PasswordHash, user.Role, user.CreatedAt, user.Id.Version)
            .ShouldBe((email, "hashed", UserRole.Customer, Now, 7));
    }

    [Fact]
    public void Registering_without_a_password_hash_throws() =>
        Should.Throw<ArgumentException>(() =>
            User.Register(Email.Create("ann@example.com").ShouldBeSuccess(), " ", UserRole.Admin, Now));
}
