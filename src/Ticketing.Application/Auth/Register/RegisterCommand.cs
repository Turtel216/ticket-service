using System.ComponentModel.DataAnnotations;
using System.Text;

namespace Ticketing.Application.Auth.Register;

/// <summary>Sign-up as a Customer. The role is never taken from the request.</summary>
public sealed record RegisterCommand([Required] string Email, [Required] string Password)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Email = ").Append(Email);
        return true;
    }
}
