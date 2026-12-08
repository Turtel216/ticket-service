using Microsoft.EntityFrameworkCore;
using Ticketing.Application.Abstractions;
using Ticketing.Application.Common;
using Ticketing.Domain.Common;
using Ticketing.Domain.Users;

namespace Ticketing.Application.Auth.SeedAdmin;

/// <summary>
/// Creates the configured Admin unless the email already has an account, so it can run on every start.
/// A bad email or a short password is a failure: the configuration is wrong.
/// </summary>
public sealed class SeedAdminHandler(IAppDbContext db, IPasswordHasher passwords, TimeProvider time)
{
    public async Task<Result<AdminSeedOutcome>> Handle(SeedAdminCommand command, CancellationToken cancellationToken)
    {
        // Look first, so a normal restart neither hashes a password nor makes the database reject an insert.
        if (Email.Create(command.Email) is Result<Email>.Success(var email)
            && await db.Users.AnyAsync(u => u.Email == email, cancellationToken))
        {
            return AdminSeedOutcome.AlreadyExists;
        }

        var created = await UserAccounts.CreateAsync(
            db, passwords, command.Email, command.Password, UserRole.Admin, time.GetUtcNow(), cancellationToken);

        return created switch
        {
            Result<User>.Success => AdminSeedOutcome.Created,
            // Another instance seeded it between the lookup and the insert.
            Result<User>.Failure({ Code: ApplicationErrorCodes.EmailTaken }) => AdminSeedOutcome.AlreadyExists,
            Result<User>.Failure(var error) => error,
            _ => throw new System.Diagnostics.UnreachableException(),
        };
    }
}
