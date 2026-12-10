using System.Net.Http.Headers;
using Ticketing.Domain.Users;

namespace Ticketing.IntegrationTests.Auth;

/// <summary>
/// A saved user who can log in with <see cref="AuthApi.Password" />, and a token the API accepts for them
/// </summary>
public sealed record TestUser(Guid Id, string Email, UserRole Role, string AccessToken)
{
    public AuthenticationHeaderValue Authorization => new("Bearer", AccessToken);
}


