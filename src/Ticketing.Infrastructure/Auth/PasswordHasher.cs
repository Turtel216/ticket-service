using Microsoft.AspNetCore.Identity;
using Ticketing.Application.Abstractions;
using Ticketing.Domain.Users;

namespace Ticketing.Infrastructure.Auth;

internal sealed class PasswordHasher : IPasswordHasher
{
    private static readonly PasswordHasher<User> _hasher = new();

    private static readonly Lazy<string> _decoy = new(static () => _hasher.HashPassword(null!, Guid.NewGuid().ToString()));

    public string Hash(string password) => _hasher.HashPassword(null!, password);

    public bool Verify(string? passwordHash, string password) =>
        _hasher.VerifyHashedPassword(null!, passwordHash ?? _decoy.Value, password) != PasswordVerificationResult.Failed
        && passwordHash is not null;
}
