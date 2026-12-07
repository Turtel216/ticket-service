using Ticketing.Application.Abstractions;
using Ticketing.Domain.Common;
using Ticketing.Domain.Users;

namespace Ticketing.Application.Auth.Register;

/// <summary><c>POST /auth/register</c>: creates a Customer account.</summary>
public sealed class RegisterHandler(IAppDbContext db, IPasswordHasher passwords, TimeProvider time)
{
    public async Task<Result<RegisteredUser>> Handle(RegisterCommand command, CancellationToken cancellationToken) =>
        (await UserAccounts.CreateAsync(
            db, passwords, command.Email, command.Password, UserRole.Customer, time.GetUtcNow(), cancellationToken))
        .Map(RegisteredUser.From);
}
