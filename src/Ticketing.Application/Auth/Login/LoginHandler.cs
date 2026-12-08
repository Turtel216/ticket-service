
using Microsoft.EntityFrameworkCore;
using Ticketing.Application.Abstractions;
using Ticketing.Application.Common;
using Ticketing.Domain.Common;
using Ticketing.Domain.Users;

namespace Ticketing.Application.Auth.Login;

/// <summary>
/// <c>POST /auth/login</c>: trades an email and password for an access token. Every failure is the
/// same <c>invalid_credentials</c>, in the same time, whether or not the account exists.
/// </summary>
public sealed class LoginHandler(IAppDbContext db, IPasswordHasher passwords, ITokenIssuer tokens)
{
    public async Task<Result<IssuedToken>> Handle(LoginCommand command, CancellationToken cancellationToken)
    {
        // A malformed email cannot belong to an account: treat it like an unknown one.
        var user = Email.Create(command.Email) is Result<Email>.Success(var email)
            ? await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Email == email, cancellationToken)
            : null;

        // Verify first, even without a user, so an unknown email costs a full hash check too.
        return passwords.Verify(user?.PasswordHash, command.Password) && user is not null
            ? tokens.Issue(user)
            : ApplicationErrors.InvalidCredentials;
    }
}

