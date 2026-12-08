using Ticketing.Domain.Common;

namespace Ticketing.Application.Common;

public static class ApplicationErrors
{
    /// <summary>
    /// An unknown ID, or a resource the caller does not own, both look the same, so IDs cannot be probed.
    /// </summary>
    public static DomainError NotFound { get; } = new(ApplicationErrorCodes.NotFound, "The resource does not exist.");

    /// <summary>Registration with an email that already has an account.</summary>
    public static DomainError EmailTaken { get; } = new(ApplicationErrorCodes.EmailTaken, "An account with this email already exists.");

    /// <summary>A failed login. One error for an unknown email and a wrong password, so accounts cannot be probed.</summary>
    public static DomainError InvalidCredentials { get; } =
        new(ApplicationErrorCodes.InvalidCredentials, "The email or password is incorrect.");
}
