namespace Ticketing.Application.Common;

/// <summary>
/// Machine-readable error codes raised by use-case handlers rather than the domain.
/// </summary>
public static class ApplicationErrorCodes
{
    public const string NotFound = "not_found";
    public const string EmailTaken = "email_taken";
    public const string InvalidCredentials = "invalid_credentials";
}
