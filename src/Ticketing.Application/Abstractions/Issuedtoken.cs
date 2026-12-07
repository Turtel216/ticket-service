using System.Globalization;
using System.Text;

namespace Ticketing.Application.Abstractions;

/// <summary>A signed access token and the moment it stops being accepted.</summary>
public sealed record IssuedToken(string AccessToken, DateTimeOffset ExpiresAt)
{
    // A bearer token is a credential: keep it out of ToString, and so out of any log.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("ExpiresAt = ").Append(ExpiresAt.ToString("O", CultureInfo.InvariantCulture));
        return true;
    }
}
