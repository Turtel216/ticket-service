using Ticketing.Domain.Users;

namespace Ticketing.Api.Auth;

/// <summary>Authorization policies that route groups require.</summary>
internal static class AuthPolicies
{
    /// <summary>Event management: <c>POST /events</c>.</summary>
    public const string Admin = nameof(UserRole.Admin);

    /// <summary>Holds and bookings. An Admin is not a Customer and cannot buy seats.</summary>
    public const string Customer = nameof(UserRole.Customer);
}
