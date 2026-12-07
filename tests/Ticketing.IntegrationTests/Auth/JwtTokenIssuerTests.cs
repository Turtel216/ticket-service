using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Ticketing.Application.Abstractions;
using Ticketing.Domain.Users;
using Ticketing.Infrastructure.Auth;
using Ticketing.IntegrationTests.Persistence;
using static Ticketing.IntegrationTests.Persistence.Seeded;

namespace Ticketing.IntegrationTests.Auth;

/// <summary>Tokens the issuer mints pass the validation the API applies, for as long as they should.</summary>
public sealed class JwtTokenIssuerTests
{
    private static readonly JwtOptions _options = new()
    {
        Issuer = "ticketing-api",
        Audience = "ticketing-api",
        SigningKey = ApiFactory.SigningKey,
    };

    private readonly FakeTimeProvider _time = new(Now.AddMilliseconds(750));
    private readonly User _user = User.Register(
        Email.Create("ann@example.com").Value(), "hash", UserRole.Admin, Now);

    [Fact]
    public async Task A_token_carries_the_users_id_email_role_and_a_token_id()
    {
        var claims = (await ValidateAsync(Issue().AccessToken)).ClaimsIdentity;

        claims.FindFirst(JwtClaims.Subject)?.Value.ShouldBe(_user.Id.ToString());
        claims.FindFirst(JwtClaims.Email)?.Value.ShouldBe("ann@example.com");
        claims.FindFirst(JwtClaims.Role)?.Value.ShouldBe("Admin");
        claims.FindFirst(JwtClaims.TokenId)?.Value.ShouldNotBeNullOrEmpty();
        claims.Name.ShouldBe(_user.Id.ToString());
    }

    [Fact]
    public void A_token_lasts_sixty_minutes_from_the_whole_second_it_was_issued() =>
        Issue().ExpiresAt.ShouldBe(Now.AddMinutes(60));

    [Fact]
    public async Task Each_token_gets_its_own_token_id()
    {
        var first = await ValidateAsync(Issue().AccessToken);
        var second = await ValidateAsync(Issue().AccessToken);

        first.Claims[JwtClaims.TokenId].ShouldNotBe(second.Claims[JwtClaims.TokenId]);
    }

    [Fact]
    public void Printing_a_token_leaves_out_the_credential() =>
        Issue().ToString().ShouldNotContain(Issue().AccessToken);

    [Theory]
    [InlineData(60 * 60, true)]       // expired, but within the 30 s clock skew
    [InlineData(60 * 60 + 29, true)]
    [InlineData(60 * 60 + 30, false)]
    public async Task A_token_is_accepted_until_its_expiry_plus_the_clock_skew(int secondsLater, bool accepted)
    {
        var token = Issue().AccessToken;

        _time.SetUtcNow(Now.AddSeconds(secondsLater));

        (await ValidateAsync(token)).IsValid.ShouldBe(accepted);
    }

    [Fact]
    public async Task A_token_is_not_accepted_before_it_was_issued()
    {
        var earlier = new FakeTimeProvider(Now.AddMinutes(-1));

        (await ValidateAsync(Issue().AccessToken, earlier)).Exception.ShouldBeOfType<SecurityTokenInvalidLifetimeException>();
    }

    [Fact]
    public async Task A_token_signed_with_another_key_is_rejected()
    {
        var forged = new JwtTokenIssuer(
            Options.Create(new JwtOptions { Issuer = "ticketing-api", Audience = "ticketing-api", SigningKey = new string('x', 32) }),
            _time).Issue(_user);

        (await ValidateAsync(forged.AccessToken)).Exception.ShouldBeOfType<SecurityTokenSignatureKeyNotFoundException>();
    }

    [Theory]
    [InlineData("someone-else", "ticketing-api")]
    [InlineData("ticketing-api", "someone-else")]
    public async Task A_token_for_another_issuer_or_audience_is_rejected(string issuer, string audience)
    {
        var foreign = new JwtTokenIssuer(
            Options.Create(new JwtOptions { Issuer = issuer, Audience = audience, SigningKey = ApiFactory.SigningKey }),
            _time).Issue(_user);

        (await ValidateAsync(foreign.AccessToken)).IsValid.ShouldBeFalse();
    }

    private IssuedToken Issue() => new JwtTokenIssuer(Options.Create(_options), _time).Issue(_user);

    private Task<TokenValidationResult> ValidateAsync(string token, TimeProvider? clock = null) =>
        new JsonWebTokenHandler().ValidateTokenAsync(token, _options.ToValidationParameters(clock ?? _time));
}
