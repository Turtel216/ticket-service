using Ticketing.Domain.Common;

namespace Ticketing.Domain.Users;

/// <summary>
/// An account. Holds only the password hash; hashing happens in Infrastructure
/// (<c>PasswordHasher&lt;User&gt;</c>), so no plain-text password reaches this type.
/// </summary>
public sealed class User
{
    public const int MinPasswordLength = 10;

    private User(Guid id, Email email, string passwordHash, UserRole role, DateTimeOffset createdAt)
    {
        Id = id;
        Email = email;
        PasswordHash = passwordHash;
        Role = role;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public Email Email { get; }

    public string PasswordHash { get; }

    public UserRole Role { get; }

    public DateTimeOffset CreatedAt { get; }

    /// <summary>The password rule is checked before the password is hashed.</summary>
    public static Result<Unit> CheckPassword(string password) =>
        password.Length >= MinPasswordLength
            ? Unit.Value
            : DomainError.Validation($"A password needs at least {MinPasswordLength} characters.");

    public static User Register(Email email, string passwordHash, UserRole role, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        return new User(Guid.CreateVersion7(now), email, passwordHash, role, now);
    }
}
