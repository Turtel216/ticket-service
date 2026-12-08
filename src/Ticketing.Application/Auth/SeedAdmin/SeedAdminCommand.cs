using System.Text;

namespace Ticketing.Application.Auth.SeedAdmin;

/// <summary>The one Admin of a development stack, from configuration.</summary>
public sealed record SeedAdminCommand(string Email, string Password)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Email = ").Append(Email);
        return true;
    }
}
