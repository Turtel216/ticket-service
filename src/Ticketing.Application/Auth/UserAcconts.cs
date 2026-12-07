using Ticketing.Application.Abstractions;
using Ticketing.Application.Common;
using Ticketing.Domain.Common;
using Ticketing.Domain.Users;

namespace Ticketing.Application.Auth;

/// <summary>Account creation shared by sign-up and the admin seed, only the role differs.</summary>
internal static class UserAccounts
{
    /// <summary>
    /// Validates the email and password, hashes the password and saves the user. The unique index, not a
    /// prior lookup, decides whether the email is taken, so two parallel sign-ups cannot both succeed.
    /// </summary>
    public static async Task<Result<User>> CreateAsync(
        IAppDbContext db,
        IPasswordHasher passwords,
        string email,
        string password,
        UserRole role,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var created = NewUser(passwords, email, password, role, now);
        if (created is not Result<User>.Success(var user))
        {
            return created;
        }

        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintException e) when (e.Constraint == UniqueIndexes.UsersEmail)
        {
            return ApplicationErrors.EmailTaken;
        }

        return user;
    }

    // Validation first: an invalid request never pays for PBKDF2.
    private static Result<User> NewUser(
        IPasswordHasher passwords, string email, string password, UserRole role, DateTimeOffset now) =>
        Email.Create(email).Bind(address => User.CheckPassword(password)
            .Map(_ => User.Register(address, passwords.Hash(password), role, now)));
}
