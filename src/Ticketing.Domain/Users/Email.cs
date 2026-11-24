using Ticketing.Domain.Common;

namespace Ticketing.Domain.Users;

/// <summary>
/// An email address, trimmed and lower-cased so the unique index treats
/// <c>Ann@Example.com</c> and <c>ann@example.com</c> as one account.
/// </summary>
public sealed record Email
{
    private const int MaxLength = 254;

    private Email(string value) => Value = value;

    public string Value { get; }

    public static Result<Email> Create(string email) =>
        email.Trim().ToLowerInvariant() is var normalized && IsWellFormed(normalized)
            ? new Email(normalized)
            : DomainError.Validation("Not a valid email address.");

    public override string ToString() => Value;

    // Deliberately loose: one '@', no whitespace, and a dotted domain. Delivery is the real test.
    private static bool IsWellFormed(string email) =>
        email.Length <= MaxLength
        && !email.Any(char.IsWhiteSpace)
        && email.Split('@') is [{ Length: > 0 }, { Length: > 2 } domain]
        && domain.Contains('.', StringComparison.Ordinal)
        && !domain.StartsWith('.')
        && !domain.EndsWith('.');
}
