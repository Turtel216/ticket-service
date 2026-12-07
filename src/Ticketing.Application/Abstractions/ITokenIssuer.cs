using Ticketing.Domain.Users;

namespace Ticketing.Application.Abstractions;

/// <summary>Mints the bearer token a user presents on later requests.</summary>
public interface ITokenIssuer
{
    IssuedToken Issue(User user);
}
