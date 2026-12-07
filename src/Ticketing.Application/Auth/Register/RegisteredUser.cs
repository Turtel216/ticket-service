using Ticketing.Domain.Users;

namespace Ticketing.Application.Auth.Register;

/// <summary>The new account, with its email as stored, trimmed and lower-cased.</summary>
public sealed record RegisteredUser(Guid Id, string Email)
{
    public static RegisteredUser From(User user) => new(user.Id, user.Email.Value);
}
