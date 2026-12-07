using Ticketing.Infrastructure.Auth;

namespace Ticketing.IntegrationTests.Auth;

public sealed class PasswordHasherTests
{
    private const string Password = "correct horse battery";

    private readonly PasswordHasher _hasher = new();

    [Fact]
    public void A_hash_is_salted_and_never_the_password()
    {
        var first = _hasher.Hash(Password);

        first.ShouldNotContain(Password);
        _hasher.Hash(Password).ShouldNotBe(first);
    }

    [Fact]
    public void The_right_password_verifies() =>
        _hasher.Verify(_hasher.Hash(Password), Password).ShouldBeTrue();

    [Fact]
    public void A_wrong_password_does_not_verify() =>
        _hasher.Verify(_hasher.Hash(Password), "wrong horse battery").ShouldBeFalse();

    [Fact]
    public void No_password_verifies_without_a_hash() =>
        _hasher.Verify(null, Password).ShouldBeFalse();
}
