using System.ComponentModel.DataAnnotations;
using System.Text;

namespace Ticketing.Application.Auth.Login;

public sealed record LoginCommand([Required] string Email, [Required] string Password)
{
    // Keep the password out of ToString, and so out of any log.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Email = ").Append(Email);
        return true;
    }
}
